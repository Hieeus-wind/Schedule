"""Stage all Phase 2B model FBXs with quad faces and the original object/rig records.

Run from the project root:
  blender --background --python-exit-code 1 --python Pipeline/blender/convert_phase2b_to_quads.py -- --output Temp/Phase2BQuads/staged
"""

import argparse
from array import array
from collections import defaultdict, deque
import csv
from functools import lru_cache
import json
from pathlib import Path
import shutil
import sys

from io_scene_fbx import encode_bin, parse_fbx
from mathutils import Vector


def child(node, name):
    return next(item for item in node.elems if item.id == name)


def replace_array(node, values):
    node.props[0] = array(node.props[0].typecode, values)


def encode(node):
    # Blender's FBX writer keeps object IDs and property types from the parsed tree.
    methods = {
        "B": "bool", "C": "char", "Z": "int8", "Y": "int16", "I": "int32", "L": "int64",
        "F": "float32", "D": "float64", "R": "bytes", "S": "string",
        "i": "int32_array", "l": "int64_array", "f": "float32_array", "d": "float64_array",
        "b": "bool_array", "c": "byte_array",
    }
    result = encode_bin.FBXElem(node.id)
    for kind, value in zip(node.props_type, node.props):
        getattr(result, "add_" + methods[chr(kind)])(value)
    result.elems.extend(map(encode, node.elems))
    return result


def face_indices(indices):
    face = []
    for index in indices:
        face.append(index if index >= 0 else ~index)
        if index < 0:
            yield tuple(face)
            face = []
    if face:
        raise ValueError("FBX has an unterminated polygon")


def edges(corners):
    return zip(corners, corners[1:] + corners[:1])


def edge_key(a, b):
    return (a, b) if a < b else (b, a)


def choose_edge_splits(faces):
    """Pair odd faces along shortest available face paths; open edges can absorb an odd face."""
    uses = defaultdict(list)
    for number, face in enumerate(faces):
        for a, b in edges(face):
            uses[edge_key(a, b)].append(number)

    neighbors = defaultdict(list)
    for edge, incident in uses.items():
        if len(incident) == 1:
            neighbors[incident[0]].append((None, edge))
        elif len(incident) == 2 and incident[0] != incident[1]:
            a, b = incident
            neighbors[a].append((b, edge))
            neighbors[b].append((a, edge))

    odd = {number for number, face in enumerate(faces) if len(face) % 2}
    split = set()
    while odd:
        start = min(odd)
        odd.remove(start)
        queue = deque([start])
        previous = {start: (None, None)}
        endpoint = None
        while queue and endpoint is None:
            current = queue.popleft()
            for neighbor, edge in neighbors[current]:
                if neighbor is None or neighbor in odd:
                    endpoint = (current, edge, neighbor)
                    break
                if neighbor not in previous:
                    previous[neighbor] = (current, edge)
                    queue.append(neighbor)
        if endpoint is None:
            raise ValueError(f"Cannot pair odd face {start} across manifold edges")
        current, edge, partner = endpoint
        path = [edge]
        if partner is not None:
            odd.remove(partner)
        while current != start:
            current, edge = previous[current]
            path.append(edge)
        split.symmetric_difference_update(path)
    return split


def quad_ears(positions):
    """Find convex quad cuts without inserting vertices, where the perimeter permits them."""
    origin = positions[0]
    normal = sum(((a - origin).cross(b - origin) for a, b in edges(positions)), Vector())
    if normal.length_squared == 0:
        return None
    direction = normal.normalized()
    scale = max((a - b).length_squared for a, b in edges(positions))

    def area(indices):
        points = tuple(positions[index] for index in indices)
        return sum((a - origin).cross(b - origin).dot(direction) for a, b in edges(points))

    @lru_cache(maxsize=None)
    def solve(indices):
        scale_epsilon = scale * 1e-7
        for i in range(len(indices) if len(indices) > 4 else 1):
            ordered = indices[i:] + indices[:i]
            quad = ordered[:4]
            points = tuple(positions[index] for index in quad)
            turns = [(points[(j + 1) % 4] - point).cross(points[(j + 2) % 4] - point).dot(direction)
                     for j, point in enumerate(points)]
            if min(turns) < -scale_epsilon:
                continue
            # A shared midpoint may lie on a straight edge. Keep the outline, but
            # start the quad on the diagonal that gives two positive-area triangles.
            if min(turns[0], turns[2]) <= scale_epsilon:
                if min(turns[1], turns[3]) <= scale_epsilon:
                    continue
                quad = quad[1:] + quad[:1]
            if len(indices) == 4:
                return (quad,)
            rest = ordered[:1] + ordered[3:]
            if area(rest) <= scale_epsilon:
                continue
            remaining = solve(rest)
            if remaining is not None:
                return (quad,) + remaining
        return None

    return solve(tuple(range(len(positions))))


def average(items):
    return tuple(sum(values) / len(items) for values in zip(*items))


def remap_skin(clusters, additions):
    if not clusters or not additions:
        return
    weights = defaultdict(dict)
    for number, cluster in enumerate(clusters):
        for index, weight in zip(child(cluster, b"Indexes").props[0], child(cluster, b"Weights").props[0]):
            weights[index][number] = weight
    for index, sources in additions.items():
        blended = defaultdict(float)
        for source in sources:
            for group, weight in weights[source].items():
                blended[group] += weight / len(sources)
        strongest = sorted(blended.items(), key=lambda item: (-item[1], item[0]))[:4]
        total = sum(weight for _, weight in strongest)
        if total <= 0:
            raise ValueError(f"No skin weights available for new control point {index}")
        for group, weight in strongest:
            cluster = clusters[group]
            child(cluster, b"Indexes").props[0].append(index)
            child(cluster, b"Weights").props[0].append(weight / total)


def convert_mesh(geometry, clusters):
    index_node = child(geometry, b"PolygonVertexIndex")
    faces = list(face_indices(index_node.props[0]))
    if all(len(face) == 4 for face in faces):
        return len(faces), False

    vertex_node = child(geometry, b"Vertices")
    points = list(zip(*[iter(vertex_node.props[0])] * 3))
    split_edges = choose_edge_splits(faces)
    additions = {}

    def add_point(sources):
        index = len(points)
        points.append(average([points[source] for source in sources]))
        additions[index] = tuple(sources)
        return index

    split_points = {edge: add_point(edge) for edge in sorted(split_edges)}
    layers = []
    for layer_id, value_id, index_id, stride in (
        (b"LayerElementNormal", b"Normals", b"NormalsIndex", 3),
        (b"LayerElementUV", b"UV", b"UVIndex", 2),
    ):
        layer = child(geometry, layer_id)
        if (child(layer, b"MappingInformationType").props[0] != b"ByPolygonVertex"
                or child(layer, b"ReferenceInformationType").props[0] != b"IndexToDirect"):
            raise ValueError(f"Unsupported {layer_id!r} storage")
        data_node = child(layer, value_id)
        indices_node = child(layer, index_id)
        values = list(zip(*[iter(data_node.props[0])] * stride))
        layers.append((data_node, indices_node, values, {value: i for i, value in enumerate(values)}, []))

    new_indices = []
    new_edges = {}
    parent_faces = []
    offset = 0
    for parent, face in enumerate(faces):
        polygon = []
        for i, (a, b) in enumerate(edges(face)):
            at = offset + i
            polygon.append((a, (at,)))
            mid = split_points.get(edge_key(a, b))
            if mid is not None:
                polygon.append((mid, (at, offset + (i + 1) % len(face))))
        if len(polygon) % 2:
            raise ValueError(f"Face {parent} has odd perimeter after edge splitting")

        if len(polygon) == 4 and len(face) == 4:
            quads = ((0, 1, 2, 3),)
        else:
            quads = quad_ears(tuple(Vector(points[index]) for index, _ in polygon))
        if quads is None:
            # A split triangle cannot be partitioned into convex quads using only its perimeter.
            # Use an interior point and put any straight boundary corner on an internal seam.
            center = len(polygon)
            rotation = next((i for i, (_, loops) in enumerate(polygon) if len(loops) == 2), 0)
            ring = tuple((rotation + i) % center for i in range(center))
            quads = tuple((center, ring[i], ring[(i + 1) % center], ring[(i + 2) % center])
                          for i in range(0, center, 2))
            polygon.append((add_point(face), tuple(range(offset, offset + len(face)))))

        for quad in quads:
            corners = tuple(polygon[index] for index in quad)
            vertices = tuple(index for index, _ in corners)
            if len(set(vertices)) != 4:
                raise ValueError(f"Face {parent} produced repeated control points")
            if len({points[index] for index in vertices}) < 3:
                # A collapsed source face contributes no rendered surface.
                continue
            start = len(new_indices)
            for i, (a, b) in enumerate(edges(vertices)):
                new_edges.setdefault(edge_key(a, b), start + i)
            new_indices.extend((*vertices[:-1], ~vertices[-1]))
            parent_faces.append(parent)
            for _, indices_node, values, value_index, new_loop_indices in layers:
                old_loop_indices = indices_node.props[0]
                for _, samples in corners:
                    if len(samples) == 1:
                        new_loop_indices.append(old_loop_indices[samples[0]])
                    else:
                        blended = average([values[old_loop_indices[source]] for source in samples])
                        if blended not in value_index:
                            value_index[blended] = len(values)
                            values.append(blended)
                        new_loop_indices.append(value_index[blended])
        offset += len(face)

    replace_array(vertex_node, (value for point in points for value in point))
    replace_array(index_node, new_indices)
    replace_array(child(geometry, b"Edges"), new_edges.values())
    for data_node, indices_node, values, _, new_loop_indices in layers:
        replace_array(data_node, (value for item in values for value in item))
        replace_array(indices_node, new_loop_indices)
    for layer_id, data_id in (
        (b"LayerElementSmoothing", b"Smoothing"),
        (b"LayerElementMaterial", b"Materials"),
    ):
        layer = child(geometry, layer_id)
        mapping = child(layer, b"MappingInformationType").props[0]
        if mapping == b"ByPolygon":
            node = child(layer, data_id)
            original = node.props[0]
            replace_array(node, (original[parent] for parent in parent_faces))
        elif mapping != b"AllSame":
            raise ValueError(f"Unsupported {layer_id!r} storage: {mapping!r}")
    remap_skin(clusters, additions)
    return len(parent_faces), True


def convert_model(source, destination):
    root, version = parse_fbx.parse(str(source))
    objects = child(root, b"Objects")
    links = defaultdict(list)
    for link in child(root, b"Connections").elems:
        if link.props[0] == b"OO":
            links[link.props[2]].append(link.props[1])
    deformers = {node.props[0]: node for node in objects.elems if node.id == b"Deformer"}
    count, visible, changed = 0, 0, False
    for node in objects.elems:
        if node.id != b"Geometry" or node.props[2] != b"Mesh":
            continue
        clusters = []
        for skin_id in links[node.props[0]]:
            if skin_id not in deformers:
                continue
            if deformers[skin_id].props[2] != b"Skin":
                raise ValueError(f"Unsupported mesh deformer: {deformers[skin_id].props[2]!r}")
            for index in links[skin_id]:
                cluster = deformers.get(index)
                if cluster is not None and any(element.id == b"Indexes" for element in cluster.elems):
                    clusters.append(cluster)
        faces, edited = convert_mesh(node, clusters)
        count += faces
        name = node.props[1].split(b"\x00\x01")[0]
        if not name.startswith(b"UCX_"):
            visible += faces
        changed |= edited
    if not count:
        raise ValueError("No mesh faces found")
    destination.parent.mkdir(parents=True, exist_ok=True)
    if changed:
        encode_bin.write(str(destination), encode(root), version)
    else:
        shutil.copyfile(source, destination)
    return count, 2 * visible, changed


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    root = Path(__file__).resolve().parents[2]
    models = root / "Assets/_Project/Art/Models"
    output = args.output.resolve()
    if output.is_relative_to(models) or models.is_relative_to(output):
        raise ValueError("Stage conversion in a separate directory")
    with (root / "Contract/AssetRequests.csv").open(newline="", encoding="utf-8") as file:
        rows = {root / row["outputPath"]: row["triBudget"] for row in csv.DictReader(file)
                if row["assetType"] == "model_3d"}
    rows.update({path: "1000-4500" for path in (models / "Props").glob("VEH_*.fbx")})
    rows[models / "Props/PROP_ChargingDock.fbx"] = "300-1000"

    results = []
    for source, budget in sorted(rows.items()):
        relative = source.relative_to(models)
        try:
            count, triangles, changed = convert_model(source, output / relative)
        except Exception as error:
            raise RuntimeError(f"{relative}: {error}") from error
        results.append(dict(file=relative.as_posix(), quads=count, triangles=triangles,
                            budget=budget, changed=changed))
    (output / "conversion.json").write_text(json.dumps(results, indent=2) + "\n", encoding="utf-8")
    print(f"Staged {len(results)} FBXs, {sum(row['quads'] for row in results):,} quad faces.")


if __name__ == "__main__":
    main()
