"""
Reusable Blender 5.3 Python helper module for Schedule I-style low-poly assets.

Provides:
    - Scene reset & Metric 1.0 unit setup
    - Creation of the 5 standard materials referencing palette_main.png
    - UV Block Mapping strictly inside cell (col, row) of the 16x16 palette atlas
    - Planar 0..1 unflipped UV mapping for Phone Screen_Quad
    - Low-poly stylized beveling (1-2 segments, 0.005m-0.015m) + normal recalc
    - Mesh primitives, joining, origin placement, Empty sockets
    - Unity-compliant FBX export (-Z Forward, Y Up, FBX_SCALE_ALL, bake_space_transform=True)
"""

import math
import os
from contextlib import contextmanager
import bpy
import bmesh
from mathutils import Matrix, Vector, Euler

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
PALETTE_PATH = os.path.join(
    REPO_ROOT, "Assets", "_Project", "Art", "Materials", "palette_main.png"
)

MAT_NAMES = (
    "MAT_Palette_Matte",
    "MAT_Palette_Plastic",
    "MAT_Palette_Metal",
    "MAT_Emission_Glow",
    "MAT_Phone_Screen",
)

_bevel_segments = 1


@contextmanager
def bevel_profile(segments: int):
    global _bevel_segments
    previous = _bevel_segments
    _bevel_segments = segments
    try:
        yield
    finally:
        _bevel_segments = previous


def reset_scene():
    """Clear all objects and orphan data blocks; configure Metric 1.0 and 30 FPS."""
    if bpy.context.active_object and bpy.context.active_object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")

    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)

    for block_collection in (
        bpy.data.meshes,
        bpy.data.materials,
        bpy.data.images,
        bpy.data.armatures,
        bpy.data.cameras,
        bpy.data.lights,
        bpy.data.actions,
    ):
        for block in list(block_collection):
            if block.users == 0:
                block_collection.remove(block)

    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    scene.render.fps = 30
    scene.render.fps_base = 1.0


def _load_palette_image():
    """Load palette_main.png into Blender with sRGB color space."""
    if not os.path.exists(PALETTE_PATH):
        raise FileNotFoundError(
            f"Palette texture not found at {PALETTE_PATH}. Run palette_gen.py first."
        )
    img = bpy.data.images.get("palette_main.png")
    if img is None:
        img = bpy.data.images.load(PALETTE_PATH, check_existing=True)
    img.colorspace_settings.name = "sRGB"
    img.pack()
    return img


def _make_palette_material(name: str, img, roughness: float, metallic: float,
                           emission_strength: float = 0.0):
    """Create a Principled BSDF material wired to palette_main.png with Closest filtering."""
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out_node = nt.nodes.new("ShaderNodeOutputMaterial")
    out_node.location = (400, 0)

    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.location = (100, 0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.45

    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.location = (-250, 0)
    tex.image = img
    tex.interpolation = "Closest"
    tex.extension = "EXTEND"

    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])

    if emission_strength > 0.0:
        if "Emission Color" in bsdf.inputs:
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = emission_strength

    nt.links.new(bsdf.outputs["BSDF"], out_node.inputs["Surface"])
    return mat


def _make_phone_screen_material():
    """Create MAT_Phone_Screen ready for Unity RenderTexture / Canvas UI."""
    name = "MAT_Phone_Screen"
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out_node = nt.nodes.new("ShaderNodeOutputMaterial")
    out_node.location = (300, 0)

    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.location = (0, 0)
    bsdf.inputs["Base Color"].default_value = (0.07, 0.16, 0.22, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.15  # Unity Smoothness 0.85
    bsdf.inputs["Metallic"].default_value = 0.0
    if "Emission Color" in bsdf.inputs:
        bsdf.inputs["Emission Color"].default_value = (0.14, 0.34, 0.46, 1.0)
    if "Emission Strength" in bsdf.inputs:
        bsdf.inputs["Emission Strength"].default_value = 1.25

    nt.links.new(bsdf.outputs["BSDF"], out_node.inputs["Surface"])
    return mat


def get_or_create_materials():
    """Ensure all 5 standard materials exist and return a dict keyed by material name."""
    img = _load_palette_image()
    mats = {
        # Unity Smoothness = 1 - Roughness
        "MAT_Palette_Matte": _make_palette_material(
            "MAT_Palette_Matte", img, roughness=0.85, metallic=0.0
        ),
        "MAT_Palette_Plastic": _make_palette_material(
            "MAT_Palette_Plastic", img, roughness=0.55, metallic=0.0
        ),
        "MAT_Palette_Metal": _make_palette_material(
            "MAT_Palette_Metal", img, roughness=0.35, metallic=0.8
        ),
        "MAT_Emission_Glow": _make_palette_material(
            "MAT_Emission_Glow", img, roughness=0.70, metallic=0.0, emission_strength=2.2
        ),
        "MAT_Phone_Screen": _make_phone_screen_material(),
    }
    return mats


def ensure_material_slot(obj, mat_name: str) -> int:
    """Ensure obj has mat_name in its material slots and return the slot index."""
    mats = get_or_create_materials()
    mat = mats[mat_name]
    for idx, existing in enumerate(obj.data.materials):
        if existing and existing.name == mat.name:
            return idx
    obj.data.materials.append(mat)
    return len(obj.data.materials) - 1


def assign_palette_uv(obj, col: int, row: int, mat_name: str = None, face_indices=None):
    """
    Map face UVs strictly inside the center 50% of cell (col, row) of the 16x16 palette.

    col: 0..15 (left -> right)
    row: 0..15 (top -> bottom in PNG space; V is inverted automatically for Blender UV)
    """
    assert 0 <= col <= 15 and 0 <= row <= 15, f"Invalid palette cell ({col}, {row})"
    mesh = obj.data
    if not mesh.uv_layers:
        mesh.uv_layers.new(name="UVMap")
    uv_layer = mesh.uv_layers.active.data

    slot_idx = ensure_material_slot(obj, mat_name) if mat_name else None

    # Center 50% of cell (8px inset on all sides of 32x32 cell -> zero bleed)
    u0 = (col + 0.25) / 16.0
    u1 = (col + 0.75) / 16.0
    v0 = 1.0 - (row + 0.75) / 16.0
    v1 = 1.0 - (row + 0.25) / 16.0
    corners = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]

    target_set = set(face_indices) if face_indices is not None else None
    for poly in mesh.polygons:
        if target_set is not None and poly.index not in target_set:
            continue
        if slot_idx is not None:
            poly.material_index = slot_idx
        for i, loop_idx in enumerate(poly.loop_indices):
            uv_layer[loop_idx].uv = corners[i % 4]


def assign_planar_uv(obj, mat_name: str = "MAT_Phone_Screen",
                     u_axis: str = "X", v_axis: str = "Z",
                     flip_u: bool = False, flip_v: bool = False):
    """
    Assign clean upright 0..1 planar UVs (unflipped) for screens/decals.
    For a phone facing Blender -Y (Unity +Z):
        looking at the screen from -Y towards +Y:
        left-to-right on screen is +X -> -X? Wait:
        When facing -Y, camera at (0, -1, 0) looking toward (0, 0, 0) with +Z up:
        Camera's RIGHT is +X, Camera's UP is +Z!
        So u = normalized X (min_x -> 0, max_x -> 1), v = normalized Z (min_z -> 0, max_z -> 1).
    """
    mesh = obj.data
    if not mesh.uv_layers:
        mesh.uv_layers.new(name="UVMap")
    uv_layer = mesh.uv_layers.active.data

    slot_idx = ensure_material_slot(obj, mat_name) if mat_name else None

    axis_map = {"X": 0, "Y": 1, "Z": 2}
    ui = axis_map[u_axis.upper()]
    vi = axis_map[v_axis.upper()]

    coords = [v.co for v in mesh.vertices]
    u_vals = [c[ui] for c in coords]
    v_vals = [c[vi] for c in coords]
    u_min, u_max = min(u_vals), max(u_vals)
    v_min, v_max = min(v_vals), max(v_vals)
    u_span = max(u_max - u_min, 1e-6)
    v_span = max(v_max - v_min, 1e-6)

    for poly in mesh.polygons:
        if slot_idx is not None:
            poly.material_index = slot_idx
        for loop_idx in poly.loop_indices:
            co = mesh.vertices[mesh.loops[loop_idx].vertex_index].co
            u = (co[ui] - u_min) / u_span
            v = (co[vi] - v_min) / v_span
            if flip_u:
                u = 1.0 - u
            if flip_v:
                v = 1.0 - v
            uv_layer[loop_idx].uv = (u, v)


def recalc_normals(obj):
    """Recalculate outward face normals using bmesh to prevent inverted faces."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def set_flat_shading(obj):
    """Set crisp flat shading (Blender 5.3 safe, no use_auto_smooth)."""
    for poly in obj.data.polygons:
        poly.use_smooth = False


def set_smooth_shading(obj):
    """Set smooth shading on all faces."""
    for poly in obj.data.polygons:
        poly.use_smooth = True


def apply_bevel(obj, width: float = 0.008, segments: int = 1,
                angle_limit_deg: float = 30.0):
    """Apply clean Schedule I hard-surface bevel (1-2 segments, 0.005m-0.015m)."""
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    # Apply scale before bevel so bevel width is in exact meters
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)

    mod = obj.modifiers.new(name="Bevel", type="BEVEL")
    mod.width = width
    mod.segments = segments
    mod.limit_method = "ANGLE"
    mod.angle_limit = math.radians(angle_limit_deg)
    mod.use_clamp_overlap = True
    mod.harden_normals = False

    bpy.ops.object.modifier_apply(modifier=mod.name)
    recalc_normals(obj)
    set_flat_shading(obj)
    return obj


def make_box(name: str, size=(1.0, 1.0, 1.0), location=(0.0, 0.0, 0.0),
             rotation=(0.0, 0.0, 0.0), col: int = 0, row: int = 0,
             mat_name: str = "MAT_Palette_Matte",
             bevel_width: float = 0.008, bevel_segments: int | None = None):
    """Create a beveled box centered at location with exact meter dimensions."""
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)

    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    sx, sy, sz = size
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=bm.verts)
    bm.to_mesh(mesh)
    bm.free()

    obj.location = location
    obj.rotation_euler = rotation

    if bevel_width and bevel_width > 0.0:
        apply_bevel(obj, width=bevel_width, segments=_bevel_segments if bevel_segments is None else bevel_segments)
    else:
        recalc_normals(obj)
        set_flat_shading(obj)

    assign_palette_uv(obj, col, row, mat_name=mat_name)
    return obj


def make_cylinder(name: str, radius: float = 0.1, depth: float = 0.2,
                  vertices: int = 12, location=(0.0, 0.0, 0.0),
                  rotation=(0.0, 0.0, 0.0), col: int = 0, row: int = 0,
                  mat_name: str = "MAT_Palette_Metal",
                  bevel_width: float = 0.005, bevel_segments: int | None = None):
    """Create a stylized low-poly cylinder with optional cap bevel."""
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)

    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=vertices,
        radius1=radius,
        radius2=radius,
        depth=depth,
    )
    bm.to_mesh(mesh)
    bm.free()

    obj.location = location
    obj.rotation_euler = rotation

    if bevel_width and bevel_width > 0.0:
        apply_bevel(obj, width=bevel_width, segments=_bevel_segments if bevel_segments is None else bevel_segments,
                    angle_limit_deg=45.0)
    else:
        recalc_normals(obj)
        set_flat_shading(obj)

    assign_palette_uv(obj, col, row, mat_name=mat_name)
    return obj


def make_cone(name: str, radius1: float = 0.2, radius2: float = 0.08,
              depth: float = 0.2, vertices: int = 12,
              location=(0.0, 0.0, 0.0), rotation=(0.0, 0.0, 0.0),
              col: int = 0, row: int = 0, mat_name: str = "MAT_Palette_Metal",
              bevel_width: float = 0.005, bevel_segments: int | None = None):
    """Create a tapered cylinder / hopper cone."""
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)

    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=vertices,
        radius1=radius1,
        radius2=radius2,
        depth=depth,
    )
    bm.to_mesh(mesh)
    bm.free()

    obj.location = location
    obj.rotation_euler = rotation

    if bevel_width and bevel_width > 0.0:
        apply_bevel(obj, width=bevel_width, segments=_bevel_segments if bevel_segments is None else bevel_segments,
                    angle_limit_deg=45.0)
    else:
        recalc_normals(obj)
        set_flat_shading(obj)

    assign_palette_uv(obj, col, row, mat_name=mat_name)
    return obj


def join_objects(objs: list, new_name: str, origin_world=(0.0, 0.0, 0.0)):
    """Join a list of mesh objects into one object and set its pivot to origin_world."""
    assert len(objs) > 0, "join_objects requires at least one object"
    bpy.context.view_layer.update()
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    joined = bpy.context.view_layer.objects.active
    joined.name = new_name
    joined.data.name = new_name + "_Mesh"
    set_origin(joined, origin_world)
    recalc_normals(joined)
    return joined


def set_origin(obj, world_point=(0.0, 0.0, 0.0)):
    """Move object's origin to world_point while keeping all geometry fixed in world space."""
    bpy.context.view_layer.update()
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    # Bake current world matrix into mesh vertices, then offset by -world_point
    world_mat = obj.matrix_world.copy()
    target = Vector(world_point)
    offset_mat = Matrix.Translation(-target) @ world_mat
    obj.data.transform(offset_mat)
    obj.matrix_world = Matrix.Translation(target)
    obj.data.update()
    bpy.context.view_layer.update()


def create_empty(name: str, location=(0.0, 0.0, 0.0), rotation=(0.0, 0.0, 0.0),
                 parent=None, display_size: float = 0.12):
    """Create a named Empty transform (socket/anchor)."""
    empty = bpy.data.objects.new(name, None)
    empty.empty_display_type = "ARROWS"
    empty.empty_display_size = display_size
    bpy.context.collection.objects.link(empty)
    if parent is not None:
        bpy.context.view_layer.update()
        empty.parent = parent
        empty.location = location
        empty.rotation_euler = rotation
    else:
        empty.location = location
        empty.rotation_euler = rotation
    bpy.context.view_layer.update()
    return empty


def count_tris(obj) -> int:
    """Count triangulated polygons of a mesh object."""
    if obj.type != "MESH":
        return 0
    return sum(max(0, len(p.vertices) - 2) for p in obj.data.polygons)


def build_budgeted_model(row, build):
    """Try the allowed two-segment bevel when one segment leaves a model under budget."""
    minimum, maximum = map(int, row["triBudget"].split("-"))
    for segments in (1, 2):
        with bevel_profile(segments):
            build()
        count = sum(count_tris(obj) for obj in bpy.context.scene.objects
                    if not obj.name.startswith("UCX_"))
        if minimum <= count <= maximum:
            return count
        if count > maximum:
            break
    raise ValueError(f'{row["assetId"]}: {count} visual triangles outside {minimum}-{maximum}')


def inspect_scene(label: str = ""):
    """Print and return a summary dict of all objects in the current scene."""
    bpy.context.view_layer.update()
    total_tris = 0
    meshes = []
    empties = []
    min_v = Vector((1e9, 1e9, 1e9))
    max_v = Vector((-1e9, -1e9, -1e9))

    for obj in bpy.context.scene.objects:
        if obj.type == "MESH":
            t = count_tris(obj)
            if not obj.name.startswith("UCX_"):
                total_tris += t
            meshes.append((obj.name, t, tuple(round(c, 4) for c in obj.location)))
            for corner in obj.bound_box:
                wc = obj.matrix_world @ Vector(corner)
                min_v.x = min(min_v.x, wc.x)
                min_v.y = min(min_v.y, wc.y)
                min_v.z = min(min_v.z, wc.z)
                max_v.x = max(max_v.x, wc.x)
                max_v.y = max(max_v.y, wc.y)
                max_v.z = max(max_v.z, wc.z)
        elif obj.type == "EMPTY":
            empties.append((obj.name, tuple(round(c, 4) for c in obj.matrix_world.translation)))

    dims = (
        round(max_v.x - min_v.x, 4),
        round(max_v.y - min_v.y, 4),
        round(max_v.z - min_v.z, 4),
    )
    info = {
        "label": label,
        "total_tris": total_tris,
        "meshes": meshes,
        "empties": empties,
        "bbox_min": tuple(round(c, 4) for c in min_v),
        "bbox_max": tuple(round(c, 4) for c in max_v),
        "dims_m": dims,
    }
    print(
        f"[inspect] {label}: {total_tris} tris (excl. UCX) | "
        f"dims={dims}m | minZ={round(min_v.z, 4)} | "
        f"meshes={len(meshes)} | empties={len(empties)}"
    )
    return info


def export_fbx_unity(filepath: str, objects=None):
    """
    Export selected (or all) scene objects to FBX strictly matching .agent/rules.md:
        axis_forward='-Z', axis_up='Y', apply_unit_scale=True,
        use_space_transform=True, apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=True.
    """
    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")

    target_objs = list(objects) if objects is not None else list(bpy.context.scene.objects)
    for o in target_objs:
        o.select_set(True)
    if target_objs:
        bpy.context.view_layer.objects.active = target_objs[0]

    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        use_space_transform=True,
        bake_space_transform=True,
        object_types={"MESH", "EMPTY", "ARMATURE"},
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        axis_forward="-Z",
        axis_up="Y",
        add_leaf_bones=False,
        path_mode="AUTO",
        embed_textures=False,
    )
    size_bytes = os.path.getsize(filepath)
    print(f"[export_fbx] Wrote {filepath} ({size_bytes} bytes)")
    return filepath
