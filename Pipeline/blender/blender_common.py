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
TRIM_PATH = os.path.join(
    REPO_ROOT, "Assets", "_Project", "Art", "Materials", "trim_urban_v2.png"
)

MAT_NAMES = (
    "MAT_Palette_Matte",
    "MAT_Palette_Plastic",
    "MAT_Palette_Metal",
    "MAT_Trim_Urban",
    "MAT_Emission_Glow",
    "MAT_Phone_Screen",
)

# Normalized (u0, v0, u1, v1) regions in Blender UV space for trim_urban_v2.png (1024x1024)
TRIM_REGIONS = {
    "brick": (0.02, 0.76, 0.98, 0.99),
    "wood": (0.02, 0.57, 0.98, 0.74),
    "metal": (0.02, 0.445, 0.98, 0.555),
    "metal_rivet": (0.02, 0.382, 0.98, 0.435),
    "cornice": (0.02, 0.332, 0.98, 0.370),
    "stone_trim": (0.02, 0.270, 0.98, 0.324),
    "door_trim": (0.02, 0.192, 0.98, 0.262),
    "hazard": (0.01, 0.01, 0.24, 0.175),
    "vents": (0.26, 0.01, 0.49, 0.175),
    "sign_plate": (0.51, 0.01, 0.74, 0.175),
    "brass_trim": (0.76, 0.01, 0.99, 0.175),
}

_bevel_segments = 2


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


def _load_trim_image():
    """Load trim_urban_v2.png into Blender with sRGB color space."""
    if not os.path.exists(TRIM_PATH):
        raise FileNotFoundError(
            f"Trim texture not found at {TRIM_PATH}. Run palette_trim_gen.py first."
        )
    img = bpy.data.images.get("trim_urban_v2.png")
    if img is None:
        img = bpy.data.images.load(TRIM_PATH, check_existing=True)
    img.colorspace_settings.name = "sRGB"
    img.pack()
    return img


def _wire_vertex_color_multiply(nt, tex_color_socket, bsdf_base_socket, factor: float = 0.55):
    """Multiply Vertex Color ('Col') into texture Base Color for AO/gradient in Blender & previews."""
    vcol = nt.nodes.new("ShaderNodeVertexColor")
    vcol.location = (-250, -240)
    vcol.layer_name = "Col"

    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.clamp_result = True
    mix.location = (-40, 0)
    mix.inputs["Factor"].default_value = factor

    nt.links.new(tex_color_socket, mix.inputs[6])   # A (Color)
    nt.links.new(vcol.outputs["Color"], mix.inputs[7])  # B (Color)
    nt.links.new(mix.outputs[2], bsdf_base_socket)  # Result (Color)


def _make_palette_material(name: str, img, roughness: float, metallic: float,
                           emission_strength: float = 0.0, use_vertex_color: bool = True):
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
    bsdf.location = (140, 0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.45

    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.location = (-280, 40)
    tex.image = img
    tex.interpolation = "Closest"
    tex.extension = "EXTEND"

    if use_vertex_color and emission_strength == 0.0:
        _wire_vertex_color_multiply(nt, tex.outputs["Color"], bsdf.inputs["Base Color"], factor=0.55)
    else:
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])

    if emission_strength > 0.0:
        if "Emission Color" in bsdf.inputs:
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = emission_strength

    nt.links.new(bsdf.outputs["BSDF"], out_node.inputs["Surface"])
    return mat


def _make_trim_material(img):
    """Create MAT_Trim_Urban wired to trim_urban_v2.png + Vertex Color AO (Unity Smoothness 0.30)."""
    name = "MAT_Trim_Urban"
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out_node = nt.nodes.new("ShaderNodeOutputMaterial")
    out_node.location = (400, 0)

    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.location = (140, 0)
    bsdf.inputs["Roughness"].default_value = 0.70  # Unity Smoothness 0.30
    bsdf.inputs["Metallic"].default_value = 0.0
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.40

    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.location = (-280, 40)
    tex.image = img
    tex.interpolation = "Linear"
    tex.extension = "REPEAT"

    _wire_vertex_color_multiply(nt, tex.outputs["Color"], bsdf.inputs["Base Color"], factor=0.55)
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
    """Ensure all 6 standard V2 materials exist and return a dict keyed by material name."""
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
            "MAT_Emission_Glow", img, roughness=0.70, metallic=0.0,
            emission_strength=2.2, use_vertex_color=False
        ),
        "MAT_Phone_Screen": _make_phone_screen_material(),
    }
    if os.path.exists(TRIM_PATH):
        mats["MAT_Trim_Urban"] = _make_trim_material(_load_trim_image())
    else:
        mats["MAT_Trim_Urban"] = mats["MAT_Palette_Matte"]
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


def assign_trim_uv(obj, region_name: str, mat_name: str = "MAT_Trim_Urban",
                   tile_u: float = 1.0, face_indices=None):
    """
    Box-project faces of obj onto a named band of trim_urban_v2.png.
    Horizontal face spans map along U (scaled by tile_u), vertical spans map along V.
    """
    assert region_name in TRIM_REGIONS, f"Unknown trim region '{region_name}'"
    u0, v0, u1, v1 = TRIM_REGIONS[region_name]
    u_span = u1 - u0
    v_span = v1 - v0

    mesh = obj.data
    if not mesh.uv_layers:
        mesh.uv_layers.new(name="UVMap")
    uv_layer = mesh.uv_layers.active.data
    slot_idx = ensure_material_slot(obj, mat_name) if mat_name else None

    target_set = set(face_indices) if face_indices is not None else None
    for poly in mesh.polygons:
        if target_set is not None and poly.index not in target_set:
            continue
        if slot_idx is not None:
            poly.material_index = slot_idx

        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        coords = [mesh.vertices[mesh.loops[li].vertex_index].co for li in poly.loop_indices]
        if az >= ax and az >= ay:
            us = [c.x for c in coords]
            vs = [c.y for c in coords]
        elif ax >= ay:
            us = [c.y for c in coords]
            vs = [c.z for c in coords]
        else:
            us = [c.x for c in coords]
            vs = [c.z for c in coords]

        umin, umax = min(us), max(us)
        vmin, vmax = min(vs), max(vs)
        du = max(umax - umin, 1e-5)
        dv = max(vmax - vmin, 1e-5)

        for idx_l, loop_idx in enumerate(poly.loop_indices):
            tu = ((us[idx_l] - umin) / du) * tile_u
            tv = (vs[idx_l] - vmin) / dv
            # Wrap U cleanly inside the region if tile_u <= 1, or let REPEAT wrap for full-width bands
            if u0 <= 0.05 and u1 >= 0.95:
                u_val = u0 + tu * u_span
            else:
                u_val = u0 + min(max(tu, 0.0), 1.0) * u_span
            v_val = v0 + min(max(tv, 0.0), 1.0) * v_span
            uv_layer[loop_idx].uv = (u_val, v_val)


def apply_bevel_v2(obj, width: float = 0.008, segments: int = 2,
                   angle_limit_deg: float = 30.0):
    """V2 Anti-Boxy Soft-Box Bevel (2-3 segments, 0.005m-0.015m) + clean normals."""
    segs = max(2, min(3, int(segments)))
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)

    mod = obj.modifiers.new(name="Bevel_V2", type="BEVEL")
    mod.width = width
    mod.segments = segs
    mod.limit_method = "ANGLE"
    mod.angle_limit = math.radians(angle_limit_deg)
    mod.use_clamp_overlap = True
    mod.harden_normals = False

    bpy.ops.object.modifier_apply(modifier=mod.name)
    recalc_normals(obj)
    # Soft-box shading: flat on large planar faces, smooth on small bevel strips
    for poly in obj.data.polygons:
        poly.use_smooth = (poly.area < 0.0025)
    return obj


def bake_vertex_color_ao_gradient(
    obj,
    layer_name: str = "Col",
    bottom_tint: float = 0.62,
    top_tint: float = 1.06,
    ao_strength: float = 0.34,
    wind_mask: bool = False,
):
    """
    Bake V2 Vertex Color Gradient (bright top, darker bottom) + geometric crevice AO
    into BYTE_COLOR attribute `layer_name` ('Col') on domain 'CORNER'.
    If wind_mask=True (for plants/crops), Alpha encodes normalized height (0 at root -> 1 at tips).
    """
    if obj.type != "MESH" or len(obj.data.vertices) == 0:
        return obj

    mesh = obj.data
    bpy.context.view_layer.update()
    world_mat = obj.matrix_world
    normal_mat = world_mat.to_3x3().inverted_safe().transposed()

    # World Z range for vertical gradient
    zs = [(world_mat @ v.co).z for v in mesh.vertices]
    z_min = min(zs)
    z_max = max(zs)
    z_span = max(z_max - z_min, 1e-4)

    # Compute fast geometric crevice AO + underside shading per vertex via bmesh
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.verts.ensure_lookup_table()
    bm.normal_update()

    vert_rgba = []
    for v in bm.verts:
        wpos = world_mat @ v.co
        wnorm = (normal_mat @ v.normal).normalized() if v.normal.length > 1e-6 else Vector((0, 0, 1))
        tz = max(0.0, min(1.0, (wpos.z - z_min) / z_span))

        # 1. Vertical gradient (darker bottom, brighter top)
        grad = bottom_tint + (top_tint - bottom_tint) * (tz ** 0.75)

        # 2. Geometric crevice concavity from connected edges
        concavity = 0.0
        n_edges = len(v.link_edges)
        if n_edges > 0:
            dot_sum = 0.0
            for e in v.link_edges:
                other = e.other_vert(v)
                dvec = other.co - v.co
                if dvec.length > 1e-6:
                    dot_sum += dvec.normalized().dot(v.normal)
            # Positive dot_sum means neighbors rise above tangent plane -> concave crevice
            concavity = max(0.0, min(1.0, (dot_sum / n_edges) * 1.4))

        # 3. Underside & ground-contact AO
        underside = max(0.0, -wnorm.z) * 0.45
        ground_ao = (1.0 - min(1.0, tz / 0.18)) * 0.22 if z_span > 0.08 else 0.0

        ao_factor = max(0.35, 1.0 - ao_strength * (concavity * 0.9 + underside + ground_ao))
        # Subtle warm-top / cool-bottom tint for stylized Schedule I richness
        val = max(0.28, min(1.0, grad * ao_factor))
        r = max(0.25, min(1.0, val * (0.97 + 0.05 * tz)))
        g = max(0.25, min(1.0, val * (0.98 + 0.03 * tz)))
        b = max(0.25, min(1.0, val * (1.02 - 0.04 * tz)))
        a = tz if wind_mask else 1.0
        vert_rgba.append((r, g, b, a))

    bm.free()

    # Remove existing attribute of same name if wrong type/domain, else reuse
    attr = mesh.color_attributes.get(layer_name)
    if attr is not None and (attr.domain != "CORNER" or attr.data_type != "BYTE_COLOR"):
        mesh.color_attributes.remove(attr)
        attr = None
    if attr is None:
        attr = mesh.color_attributes.new(name=layer_name, type="BYTE_COLOR", domain="CORNER")

    mesh.color_attributes.active_color = attr
    mesh.color_attributes.render_color_index = list(mesh.color_attributes).index(attr)

    data = attr.data
    for poly in mesh.polygons:
        for loop_idx in poly.loop_indices:
            v_idx = mesh.loops[loop_idx].vertex_index
            data[loop_idx].color = vert_rgba[v_idx]

    mesh.update()
    return obj


def bake_scene_vertex_colors(objs=None, layer_name: str = "Col", wind_mask: bool = False):
    """Bake Vertex Color Gradient + AO across all non-UCX mesh objects in the scene."""
    target_objs = list(objs) if objs is not None else list(bpy.context.scene.objects)
    for obj in target_objs:
        if obj.type == "MESH" and not obj.name.startswith("UCX_"):
            bake_vertex_color_ao_gradient(obj, layer_name=layer_name, wind_mask=wind_mask)


def compute_volume_bbox_ratio(objs=None, exclude_prefixes=("UCX_", "Foyer")) -> tuple:
    """
    Compute (mesh_volume, bbox_volume, ratio) across the given mesh objects.
    Uses bmesh signed volume (abs) summed across objects divided by combined world AABB volume.
    """
    bpy.context.view_layer.update()
    target_objs = list(objs) if objs is not None else list(bpy.context.scene.objects)
    min_v = Vector((1e9, 1e9, 1e9))
    max_v = Vector((-1e9, -1e9, -1e9))
    total_vol = 0.0
    found = False

    for obj in target_objs:
        if obj.type != "MESH":
            continue
        if any(obj.name.startswith(p) for p in exclude_prefixes):
            continue
        found = True
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        bm.transform(obj.matrix_world)
        total_vol += abs(bm.calc_volume(signed=True))
        bm.free()

        for corner in obj.bound_box:
            wc = obj.matrix_world @ Vector(corner)
            min_v.x = min(min_v.x, wc.x)
            min_v.y = min(min_v.y, wc.y)
            min_v.z = min(min_v.z, wc.z)
            max_v.x = max(max_v.x, wc.x)
            max_v.y = max(max_v.y, wc.y)
            max_v.z = max(max_v.z, wc.z)

    if not found:
        return (0.0, 0.0, 0.0)
    dx = max(max_v.x - min_v.x, 1e-5)
    dy = max(max_v.y - min_v.y, 1e-5)
    dz = max(max_v.z - min_v.z, 1e-5)
    bbox_vol = dx * dy * dz
    ratio = total_vol / bbox_vol
    return (round(total_vol, 5), round(bbox_vol, 5), round(ratio, 4))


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
