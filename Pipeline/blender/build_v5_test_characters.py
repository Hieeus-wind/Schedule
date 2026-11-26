"""
V5 Phase 2A Sculpted V2 Characters, Hero NPCs, FPS Arms & FPS Animations Builder
================================================================================
Blender 5.3 headless script implementing Art V2 ("Gọt Model" Anti-Boxy Standard):
  - Sculpted heads (defined jaw, cheekbones, nose bridge, recessed eye sockets,
    brow ridge, eyelids, lips, ears, 3D multi-strand sculpted hair volumes)
  - Thick separate layered clothing pieces sharing the 34-bone Unity Humanoid A-Pose rig
  - Normalize All + Limit Total = 4 bones/vert, zero unweighted vertices
  - Baked Vertex Color Gradient + Geometric Ambient Occlusion (`Col`)
  - 6 Expression Blend Shapes (Shape Keys):
      Expr_Neutral, Expr_Happy, Expr_Suspicious, Expr_Angry, Expr_Sleepy, Expr_Scared
  - Anti-Boxy Mesh Volume / BBox Volume < 0.60

Outputs:
  1. Assets/_Project/Art/Models/Characters/Base_NPC_V2.fbx (+ Pipeline/blender/Base_NPC_V2.blend)
  2. Assets/_Project/Art/Models/Characters/NPC_Special_HungMay_Fixer.fbx
  3. Assets/_Project/Art/Models/Characters/NPC_Special_DonValdoro.fbx
  4. Assets/_Project/Art/Models/Characters/FPS_Arms.fbx (with Vertex Color AO baked)
  5. Assets/_Project/Art/Animations/FPS_Phone_Raise.fbx (30 FPS, 12f with 2f overshoot, Baked NLA)
  6. Assets/_Project/Art/Animations/FPS_Interact_Knock.fbx (30 FPS, 24f, 3 knock beats, Baked NLA)

Run:
  "C:\\Program Files\\Blender Foundation\\Blender 5.3\\blender.exe" --background --python Pipeline/blender/build_v5_test_characters.py
"""

import os
import sys
import math
import json
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler
from mathutils.bvhtree import BVHTree

# ---------------------------------------------------------------------------
# Paths & Constants
# ---------------------------------------------------------------------------
PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
PALETTE_PATH = os.path.join(PROJECT_ROOT, "Assets", "_Project", "Art", "Materials", "palette_main.png")
CHARS_OUT_DIR = os.path.join(PROJECT_ROOT, "Assets", "_Project", "Art", "Models", "Characters")
ANIMS_OUT_DIR = os.path.join(PROJECT_ROOT, "Assets", "_Project", "Art", "Animations")
BASE_V2_BLEND_OUT = os.path.join(PROJECT_ROOT, "Pipeline", "blender", "Base_NPC_V2.blend")

# Palette 16x16 color cell map: name -> (col, row), row 0 = top of PNG
PALETTE = {
    # Skin tones (Row 7)
    "skin_light":       (1, 7),
    "skin_warm":        (2, 7),
    "skin_tan":         (4, 7),
    "skin_shadow":      (10, 7),
    "skin_lip":         (11, 7),
    "skin_scar":        (12, 7),
    # Eyes & Face (Row 8)
    "eye_white":        (10, 8),
    "eye_iris":         (11, 8),
    "eye_iris_dark":    (12, 8),
    "eye_highlight":    (0, 0),
    "brow_dark":        (1, 8),
    "stubble":          (8, 0),
    # Hair (Row 8)
    "hair_brown":       (2, 8),
    "hair_brown_dark":  (1, 8),
    "hair_dark":        (0, 8),
    "hair_silver":      (8, 8),
    # Clothing - Base NPC V2
    "jacket_olive":     (5, 3),
    "jacket_trim":      (7, 3),
    "shirt_cream":      (12, 9),
    "shirt_teal":       (2, 3),
    "shirt_collar":     (4, 3),
    "pants_denim":      (6, 9),
    "pants_cuff":       (7, 9),
    "belt_leather":     (11, 2),
    "shoe_dark":        (8, 0),
    "shoe_accent":      (4, 3),
    "shoe_sole":        (1, 0),
    # Clothing - Hung May Fixer (Mechanic Trench-Coat)
    "trench_dark":      (0, 9),
    "trench_lapel":     (1, 9),
    "trench_inner":     (9, 0),
    "work_shirt":       (13, 3),
    "beanie_dark":      (0, 9),
    "beanie_cuff":      (12, 1),
    "glass_lens":       (14, 8),
    "glove_leather":    (10, 2),
    "tool_pouch":       (11, 2),
    "phone_body":       (15, 5),
    "phone_screen":     (9, 6),
    "cig_paper":        (0, 0),
    "cig_filter":       (4, 5),
    "ember_glow":       (2, 6),
    # Clothing - Don Valdoro (Peaky Blinders / Mafia 3-Piece Pinstripe Suit)
    "suit_charcoal":    (1, 9),
    "suit_pinstripe":   (3, 9),
    "vest_dark":        (0, 9),
    "shirt_white":      (12, 9),
    "tie_crimson":      (14, 9),
    "pocket_crimson":   (14, 9),
    "cigar_brown":      (12, 2),
    "gold":             (9, 4),
    "metal_silver":     (2, 4),
    "metal_dark":       (6, 4),
    # FPS Arms
    "sleeve_hoodie":    (13, 3),
    "sleeve_cuff":      (15, 3),
    "watch_strap":      (15, 5),
    "watch_face":       (2, 4),
}

MAT_MATTE = 0
MAT_PLASTIC = 1
MAT_METAL = 2
MAT_EMISSION = 3

EXPRESSION_KEYS = [
    "Expr_Neutral",
    "Expr_Happy",
    "Expr_Suspicious",
    "Expr_Angry",
    "Expr_Sleepy",
    "Expr_Scared",
]


# ---------------------------------------------------------------------------
# Scene & Material Helpers (Blender 5.3 compatible + Vertex Color AO wired)
# ---------------------------------------------------------------------------
def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0
    scene.render.fps = 30
    scene.render.fps_base = 1.0
    return scene


def get_palette_image():
    if os.path.exists(PALETTE_PATH):
        img = bpy.data.images.load(PALETTE_PATH, check_existing=True)
    else:
        raise FileNotFoundError(f"Missing palette atlas: {PALETTE_PATH}")
    img.colorspace_settings.name = 'sRGB'
    return img


def create_standard_materials():
    """
    Creates the 4 standard V5 URP palette materials with Vertex Color AO (`Col`)
    multiplied into Base Color so both Blender previews and Unity URP shaders show AO.
    """
    img = get_palette_image()
    specs = [
        ("MAT_Palette_Matte",   0.85, 0.0, False),
        ("MAT_Palette_Plastic", 0.55, 0.0, False),
        ("MAT_Palette_Metal",   0.35, 0.8, False),
        ("MAT_Emission_Glow",   0.70, 0.0, True),
    ]
    mats = []
    for name, roughness, metallic, is_emit in specs:
        mat = bpy.data.materials.get(name)
        if mat is None:
            mat = bpy.data.materials.new(name=name)
        if mat.node_tree is None:
            mat.use_nodes = True
        nt = mat.node_tree
        nt.nodes.clear()

        out = nt.nodes.new("ShaderNodeOutputMaterial")
        out.location = (500, 0)

        bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
        bsdf.location = (200, 0)
        bsdf.inputs["Roughness"].default_value = roughness
        bsdf.inputs["Metallic"].default_value = metallic
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.35 if roughness > 0.7 else 0.5

        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.location = (-350, 120)
        tex.image = img
        tex.interpolation = 'Closest'
        tex.extension = 'CLIP'

        if not is_emit:
            vcol = nt.nodes.new("ShaderNodeVertexColor")
            vcol.location = (-350, -140)
            vcol.layer_name = "Col"

            mix = nt.nodes.new("ShaderNodeMix")
            mix.location = (-60, 40)
            mix.data_type = 'RGBA'
            mix.blend_type = 'MULTIPLY'
            mix.inputs["Factor"].default_value = 0.85
            nt.links.new(tex.outputs["Color"], mix.inputs["A"])
            nt.links.new(vcol.outputs["Color"], mix.inputs["B"])
            nt.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])
        else:
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
            if "Emission Color" in bsdf.inputs:
                nt.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = 2.5

        nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        mats.append(mat)
    return mats


def uv_for_cell(col, row):
    """Center 50% UV box inside cell (col, row) of 16x16 atlas (row 0 = top)."""
    u0 = (col + 0.25) / 16.0
    u1 = (col + 0.75) / 16.0
    v1 = 1.0 - (row + 0.25) / 16.0
    v0 = 1.0 - (row + 0.75) / 16.0
    return u0, u1, v0, v1


def assign_faces_uv_mat(bm, faces, uv_layer, mat_idx, color_key, smooth=False):
    col, row = PALETTE[color_key]
    u0, u1, v0, v1 = uv_for_cell(col, row)
    um = 0.5 * (u0 + u1)
    vm = 0.5 * (v0 + v1)
    corners = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
    for f in faces:
        f.material_index = mat_idx
        f.smooth = smooth
        for i, loop in enumerate(f.loops):
            if i < 4:
                loop[uv_layer].uv = corners[i]
            else:
                loop[uv_layer].uv = (um, vm)


# ---------------------------------------------------------------------------
# Vertex Color Gradient + Geometric AO Baker (Col, CORNER BYTE_COLOR)
# ---------------------------------------------------------------------------
def _fibonacci_hemisphere_dirs(n=14):
    dirs = []
    golden = math.pi * (3.0 - math.sqrt(5.0))
    for i in range(n):
        z = (i + 0.5) / n  # 0..1 hemisphere
        r = math.sqrt(max(0.0, 1.0 - z * z))
        theta = golden * i
        dirs.append(Vector((math.cos(theta) * r, math.sin(theta) * r, z)).normalized())
    return dirs


_HEMI_DIRS = _fibonacci_hemisphere_dirs(14)


def bake_vertex_color_ao_gradient(mesh_obj, attr_name="Col", ao_radius=0.22,
                                  ao_strength=0.48, grad_bottom=0.74, grad_top=1.00):
    """
    Bakes a subtle top-bright / bottom-dark vertical gradient + BVH geometric
    Ambient Occlusion + sky-normal bias into `Col` (CORNER BYTE_COLOR).
    Fast (~30-80ms per 7k-tri character) and 100% deterministic in headless Blender 5.3.
    """
    mesh = mesh_obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    bm.normal_update()

    bvh = BVHTree.FromBMesh(bm)

    zs = [v.co.z for v in bm.verts]
    z_min = min(zs) if zs else 0.0
    z_max = max(zs) if zs else 1.0
    z_span = max(z_max - z_min, 1e-4)

    vert_colors = []
    for v in bm.verts:
        n = v.normal.normalized() if v.normal.length > 1e-6 else Vector((0.0, 0.0, 1.0))
        # Local tangent frame around n
        ref = Vector((0.0, 0.0, 1.0)) if abs(n.z) < 0.9 else Vector((1.0, 0.0, 0.0))
        t1 = ref.cross(n).normalized()
        t2 = n.cross(t1).normalized()

        origin = v.co + n * 0.0045
        occ = 0.0
        w_sum = 0.0
        for hd in _HEMI_DIRS:
            ray_dir = (t1 * hd.x + t2 * hd.y + n * hd.z).normalized()
            weight = hd.z  # cosine weighting
            w_sum += weight
            hit_loc, _, _, hit_dist = bvh.ray_cast(origin, ray_dir, ao_radius)
            if hit_loc is not None and hit_dist is not None:
                occ += weight * (1.0 - min(1.0, hit_dist / ao_radius))

        ao_factor = 1.0 - ao_strength * (occ / max(w_sum, 1e-5))

        # Top-bright / bottom-dark vertical gradient
        z_norm = max(0.0, min(1.0, (v.co.z - z_min) / z_span))
        grad = grad_bottom + (grad_top - grad_bottom) * (z_norm ** 0.72)

        # Subtle upward sky bounce
        sky = 0.90 + 0.10 * max(0.0, n.z)

        val = max(0.36, min(1.0, grad * ao_factor * sky))
        # Tiny cool shift in crevices for stylized Schedule I warmth/depth
        shadow_amt = 1.0 - val
        r = max(0.0, min(1.0, val - 0.02 * shadow_amt))
        g = max(0.0, min(1.0, val - 0.005 * shadow_amt))
        b = max(0.0, min(1.0, val + 0.025 * shadow_amt))
        vert_colors.append((r, g, b, 1.0))

    bm.free()

    # Remove existing attribute if any
    if attr_name in mesh.color_attributes:
        mesh.color_attributes.remove(mesh.color_attributes[attr_name])
    col_attr = mesh.color_attributes.new(name=attr_name, type='BYTE_COLOR', domain='CORNER')
    mesh.color_attributes.active_color = col_attr
    mesh.color_attributes.render_color_index = mesh.color_attributes.find(attr_name)

    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            col_attr.data[li].color = vert_colors[vi]

    vals = [c[0] for c in vert_colors]
    return {
        "attr": attr_name,
        "min": round(min(vals), 3) if vals else 0.0,
        "max": round(max(vals), 3) if vals else 0.0,
        "avg": round(sum(vals) / max(len(vals), 1), 3),
    }


# ---------------------------------------------------------------------------
# Tagged BMesh Builder (tracks bone_tag + part_tag for clean skinning & Shape Keys)
# ---------------------------------------------------------------------------
class TaggedCharBuilder:
    def __init__(self):
        self.bm = bmesh.new()
        self.uv_layer = self.bm.loops.layers.uv.new("UVMap")
        self.tag_layer = self.bm.verts.layers.string.new("bone_tag")
        self.part_layer = self.bm.verts.layers.string.new("part_tag")

    def _tag_verts(self, verts, bone_tag, part_tag="BODY"):
        bb = bone_tag.encode("utf-8")
        pb = part_tag.encode("utf-8")
        for v in verts:
            v[self.tag_layer] = bb
            v[self.part_layer] = pb

    def add_loft(self, rings, segs=12, cap_start=True, cap_end=True,
                 mat_idx=MAT_MATTE, color_key="skin_warm", bone_tag="AUTO_BODY",
                 part_tag="BODY", smooth_faces=False, deform_fn=None):
        """
        rings: list of (center_vec, rx, ry, rot_mat_3x3_or_None)
        Optional deform_fn(v_co, ring_idx, seg_idx, ang) -> modified Vector.
        """
        ring_verts = []
        new_verts = []
        new_faces = []
        for r_idx, entry in enumerate(rings):
            center, rx, ry, rot = entry
            c = Vector(center)
            rv = []
            for i in range(segs):
                ang = (2.0 * math.pi * i) / segs
                local = Vector((math.cos(ang) * rx, math.sin(ang) * ry, 0.0))
                if rot is not None:
                    local = rot @ local
                pos = c + local
                if deform_fn is not None:
                    pos = deform_fn(pos, r_idx, i, ang)
                v = self.bm.verts.new(pos)
                rv.append(v)
                new_verts.append(v)
            ring_verts.append(rv)

        for r in range(len(ring_verts) - 1):
            r0 = ring_verts[r]
            r1 = ring_verts[r + 1]
            for i in range(segs):
                ni = (i + 1) % segs
                try:
                    f = self.bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))
                    new_faces.append(f)
                except ValueError:
                    pass

        if cap_start and len(ring_verts) > 0:
            try:
                f = self.bm.faces.new(list(reversed(ring_verts[0])))
                new_faces.append(f)
            except ValueError:
                pass
        if cap_end and len(ring_verts) > 0:
            try:
                f = self.bm.faces.new(ring_verts[-1])
                new_faces.append(f)
            except ValueError:
                pass

        self._tag_verts(new_verts, bone_tag, part_tag)
        assign_faces_uv_mat(self.bm, new_faces, self.uv_layer, mat_idx, color_key, smooth=smooth_faces)
        return new_verts, new_faces

    def add_open_shell_loft(self, rings, segs=14, thickness=0.012,
                            arc_start=0.0, arc_end=2.0 * math.pi,
                            mat_idx=MAT_MATTE, color_key="jacket_olive",
                            bone_tag="TORSO", part_tag="CLOTH", smooth_faces=False):
        """
        Builds a thick double-walled open clothing shell (e.g. open-front jacket,
        trench coat skirt with front opening, upturned collar) with real thickness
        so it is 100% manifold and visually thick from every angle.
        """
        is_closed_loop = abs((arc_end - arc_start) - 2.0 * math.pi) < 1e-3
        outer_rings = []
        inner_rings = []
        new_verts = []
        new_faces = []

        count = segs if is_closed_loop else segs + 1
        for center, rx, ry, rot in rings:
            c = Vector(center)
            o_rv = []
            i_rv = []
            for i in range(count):
                t = i / segs
                ang = arc_start + t * (arc_end - arc_start)
                ca, sa = math.cos(ang), math.sin(ang)
                lo = Vector((ca * rx, sa * ry, 0.0))
                li = Vector((ca * max(0.01, rx - thickness), sa * max(0.01, ry - thickness), 0.0))
                if rot is not None:
                    lo = rot @ lo
                    li = rot @ li
                vo = self.bm.verts.new(c + lo)
                vi = self.bm.verts.new(c + li)
                o_rv.append(vo)
                i_rv.append(vi)
                new_verts.extend((vo, vi))
            outer_rings.append(o_rv)
            inner_rings.append(i_rv)

        seg_iters = segs if is_closed_loop else segs
        for r in range(len(rings) - 1):
            o0, o1 = outer_rings[r], outer_rings[r + 1]
            i0, i1 = inner_rings[r], inner_rings[r + 1]
            for s in range(seg_iters):
                ns = (s + 1) % count
                try:
                    new_faces.append(self.bm.faces.new((o0[s], o0[ns], o1[ns], o1[s])))
                except ValueError:
                    pass
                try:
                    new_faces.append(self.bm.faces.new((i0[ns], i0[s], i1[s], i1[ns])))
                except ValueError:
                    pass

        # Cap bottom & top rims
        for s in range(seg_iters):
            ns = (s + 1) % count
            try:
                new_faces.append(self.bm.faces.new((outer_rings[0][ns], outer_rings[0][s],
                                                    inner_rings[0][s], inner_rings[0][ns])))
            except ValueError:
                pass
            try:
                new_faces.append(self.bm.faces.new((outer_rings[-1][s], outer_rings[-1][ns],
                                                    inner_rings[-1][ns], inner_rings[-1][s])))
            except ValueError:
                pass

        # Cap vertical front edges if open arc
        if not is_closed_loop:
            for r in range(len(rings) - 1):
                try:
                    new_faces.append(self.bm.faces.new((inner_rings[r][0], outer_rings[r][0],
                                                        outer_rings[r + 1][0], inner_rings[r + 1][0])))
                except ValueError:
                    pass
                try:
                    new_faces.append(self.bm.faces.new((outer_rings[r][-1], inner_rings[r][-1],
                                                        inner_rings[r + 1][-1], outer_rings[r + 1][-1])))
                except ValueError:
                    pass

        self._tag_verts(new_verts, bone_tag, part_tag)
        assign_faces_uv_mat(self.bm, new_faces, self.uv_layer, mat_idx, color_key, smooth=smooth_faces)
        return new_verts, new_faces

    def add_box(self, center, size, rot=(0.0, 0.0, 0.0), bevel_width=0.006,
                bevel_segs=1, mat_idx=MAT_MATTE, color_key="skin_warm",
                bone_tag="AUTO_BODY", part_tag="BODY", taper_top=1.0, taper_bottom=1.0,
                smooth_faces=False):
        tmp = bmesh.new()
        bmesh.ops.create_cube(tmp, size=1.0)
        sx, sy, sz = size
        for v in tmp.verts:
            t = taper_top if v.co.z > 0 else taper_bottom
            v.co.x *= sx * t
            v.co.y *= sy * t
            v.co.z *= sz
        if bevel_width > 0.0:
            bmesh.ops.bevel(
                tmp,
                geom=list(tmp.edges),
                offset=bevel_width,
                offset_type='OFFSET',
                segments=bevel_segs,
                profile=0.5,
                affect='EDGES',
                clamp_overlap=True,
            )
        rot_m = Euler(rot, 'XYZ').to_matrix().to_4x4()
        mat = Matrix.Translation(Vector(center)) @ rot_m
        bmesh.ops.transform(tmp, matrix=mat, verts=tmp.verts)
        return self._merge_tmp(tmp, mat_idx, color_key, bone_tag, part_tag, smooth_faces)

    def add_cylinder(self, center, radius, depth, segs=10, rot=(0.0, 0.0, 0.0),
                     bevel_width=0.004, bevel_segs=1, radius2=None,
                     mat_idx=MAT_MATTE, color_key="metal_silver",
                     bone_tag="AUTO_BODY", part_tag="BODY", smooth_faces=False):
        tmp = bmesh.new()
        r2 = radius if radius2 is None else radius2
        bmesh.ops.create_cone(
            tmp,
            cap_ends=True,
            cap_tris=False,
            segments=segs,
            radius1=radius,
            radius2=r2,
            depth=depth,
        )
        if bevel_width > 0.0:
            cap_edges = [e for e in tmp.edges if len(e.link_faces) == 2 and
                         abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-4]
            if cap_edges:
                bmesh.ops.bevel(
                    tmp,
                    geom=cap_edges,
                    offset=bevel_width,
                    offset_type='OFFSET',
                    segments=bevel_segs,
                    profile=0.5,
                    affect='EDGES',
                    clamp_overlap=True,
                )
        rot_m = Euler(rot, 'XYZ').to_matrix().to_4x4()
        mat = Matrix.Translation(Vector(center)) @ rot_m
        bmesh.ops.transform(tmp, matrix=mat, verts=tmp.verts)
        return self._merge_tmp(tmp, mat_idx, color_key, bone_tag, part_tag, smooth_faces)

    def add_ellipsoid(self, center, rx, ry, rz, segs=12, rings=7,
                      rot=(0.0, 0.0, 0.0), mat_idx=MAT_MATTE,
                      color_key="skin_warm", bone_tag="Head", part_tag="HEAD",
                      smooth_faces=True):
        tmp = bmesh.new()
        bmesh.ops.create_uvsphere(tmp, u_segments=segs, v_segments=rings, radius=1.0)
        for v in tmp.verts:
            v.co.x *= rx
            v.co.y *= ry
            v.co.z *= rz
        rot_m = Euler(rot, 'XYZ').to_matrix().to_4x4()
        mat = Matrix.Translation(Vector(center)) @ rot_m
        bmesh.ops.transform(tmp, matrix=mat, verts=tmp.verts)
        return self._merge_tmp(tmp, mat_idx, color_key, bone_tag, part_tag, smooth_faces)

    def add_hair_strand(self, points_radii, segs=6, mat_idx=MAT_MATTE,
                        color_key="hair_brown", bone_tag="Head", part_tag="HAIR"):
        """Sculpted 3D curved hair lock along a polyline of (Vector_pos, rx, ry)."""
        rings = []
        n = len(points_radii)
        for i, (pt, rx, ry) in enumerate(points_radii):
            p = Vector(pt)
            if i == 0:
                d = (Vector(points_radii[1][0]) - p).normalized()
            elif i == n - 1:
                d = (p - Vector(points_radii[i - 1][0])).normalized()
            else:
                d = (Vector(points_radii[i + 1][0]) - Vector(points_radii[i - 1][0])).normalized()
            rot = basis_from_dir(d)
            rings.append((p, rx, ry, rot))
        return self.add_loft(rings, segs=segs, cap_start=True, cap_end=True,
                             mat_idx=mat_idx, color_key=color_key, bone_tag=bone_tag,
                             part_tag=part_tag, smooth_faces=True)

    def _merge_tmp(self, tmp, mat_idx, color_key, bone_tag, part_tag, smooth_faces=False):
        vmap = {}
        new_verts = []
        new_faces = []
        for v in tmp.verts:
            nv = self.bm.verts.new(v.co)
            vmap[v.index] = nv
            new_verts.append(nv)
        for f in tmp.faces:
            try:
                nf = self.bm.faces.new([vmap[v.index] for v in f.verts])
                new_faces.append(nf)
            except ValueError:
                pass
        tmp.free()
        self._tag_verts(new_verts, bone_tag, part_tag)
        assign_faces_uv_mat(self.bm, new_faces, self.uv_layer, mat_idx, color_key, smooth=smooth_faces)
        return new_verts, new_faces

    def build_mesh_object(self, name, materials):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        bone_tags = []
        part_tags = []
        for v in self.bm.verts:
            bone_tags.append(v[self.tag_layer].decode("utf-8"))
            part_tags.append(v[self.part_layer].decode("utf-8"))
        self.bm.free()

        for mat in materials:
            mesh.materials.append(mat)
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        return obj, bone_tags, part_tags


# ---------------------------------------------------------------------------
# Humanoid Rig Definition (34 bones, Unity Humanoid A-Pose ~35 deg)
# ---------------------------------------------------------------------------
A_POSE_RAD = math.radians(35.0)
COS35 = math.cos(A_POSE_RAD)
SIN35 = math.sin(A_POSE_RAD)


def basis_from_dir(direction):
    z = Vector(direction).normalized()
    ref = Vector((0.0, 0.0, 1.0)) if abs(z.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    x = ref.cross(z).normalized()
    y = z.cross(x).normalized()
    return Matrix((x, y, z)).transposed()


def get_humanoid_bone_defs():
    """Returns exact 34-bone Unity Humanoid A-Pose skeleton (-Y forward, +Z up)."""
    bones = [
        ("Hips",       None,         (0.0, 0.0, 0.95),  (0.0, 0.0, 1.04)),
        ("Spine",      "Hips",       (0.0, 0.0, 1.04),  (0.0, 0.0, 1.16)),
        ("Chest",      "Spine",      (0.0, 0.0, 1.16),  (0.0, 0.0, 1.30)),
        ("UpperChest", "Chest",      (0.0, 0.0, 1.30),  (0.0, 0.0, 1.43)),
        ("Neck",       "UpperChest", (0.0, 0.0, 1.43),  (0.0, 0.0, 1.51)),
        ("Head",       "Neck",       (0.0, 0.0, 1.51),  (0.0, 0.0, 1.77)),
    ]

    for side, sx in (("L", 1.0), ("R", -1.0)):
        sh_head = Vector((0.05 * sx, 0.0, 1.39))
        sh_tail = Vector((0.20 * sx, 0.0, 1.40))
        arm_dir = Vector((COS35 * sx, -0.02, -SIN35)).normalized()
        ua_head = sh_tail
        ua_tail = ua_head + arm_dir * 0.27
        la_head = ua_tail
        la_tail = la_head + arm_dir * 0.25
        h_head = la_tail
        h_tail = h_head + arm_dir * 0.085

        fwd = Vector((0.0, -1.0, 0.0))
        up_hand = arm_dir.cross(fwd).normalized() * sx

        th1_h = h_head + arm_dir * 0.025 + fwd * 0.030 - up_hand * 0.008
        th1_t = th1_h + (arm_dir * 0.55 + fwd * 0.80).normalized() * 0.032
        th2_t = th1_t + (arm_dir * 0.65 + fwd * 0.70).normalized() * 0.026

        ix1_h = h_tail + fwd * 0.022
        ix1_t = ix1_h + arm_dir * 0.036
        ix2_t = ix1_t + arm_dir * 0.030

        fg1_h = h_tail - fwd * 0.012
        fg1_t = fg1_h + arm_dir * 0.038
        fg2_t = fg1_t + arm_dir * 0.032

        bones.extend([
            (f"Shoulder.{side}",  "UpperChest",       tuple(sh_head), tuple(sh_tail)),
            (f"UpperArm.{side}",  f"Shoulder.{side}", tuple(ua_head), tuple(ua_tail)),
            (f"LowerArm.{side}",  f"UpperArm.{side}", tuple(la_head), tuple(la_tail)),
            (f"Hand.{side}",      f"LowerArm.{side}", tuple(h_head),  tuple(h_tail)),
            (f"Thumb1.{side}",    f"Hand.{side}",     tuple(th1_h),   tuple(th1_t)),
            (f"Thumb2.{side}",    f"Thumb1.{side}",   tuple(th1_t),   tuple(th2_t)),
            (f"Index1.{side}",    f"Hand.{side}",     tuple(ix1_h),   tuple(ix1_t)),
            (f"Index2.{side}",    f"Index1.{side}",   tuple(ix1_t),   tuple(ix2_t)),
            (f"Fingers1.{side}",  f"Hand.{side}",     tuple(fg1_h),   tuple(fg1_t)),
            (f"Fingers2.{side}",  f"Fingers1.{side}", tuple(fg1_t),   tuple(fg2_t)),
        ])

    for side, sx in (("L", 1.0), ("R", -1.0)):
        lx = 0.105 * sx
        bones.extend([
            (f"UpperLeg.{side}", "Hips",             (lx, 0.0,   0.94), (lx, -0.01, 0.50)),
            (f"LowerLeg.{side}", f"UpperLeg.{side}", (lx, -0.01, 0.50), (lx, 0.01,  0.09)),
            (f"Foot.{side}",     f"LowerLeg.{side}", (lx, 0.01,  0.09), (lx, -0.10, 0.03)),
            (f"Toes.{side}",     f"Foot.{side}",     (lx, -0.10, 0.03), (lx, -0.18, 0.02)),
        ])

    return bones


def create_armature_from_defs(arm_name, bone_defs):
    arm_data = bpy.data.armatures.new(arm_name)
    arm_obj = bpy.data.objects.new(arm_name, arm_data)
    bpy.context.collection.objects.link(arm_obj)
    bpy.context.view_layer.objects.active = arm_obj
    arm_obj.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')

    ebones = {}
    for bname, parent_name, head, tail in bone_defs:
        eb = arm_data.edit_bones.new(bname)
        eb.head = Vector(head)
        eb.tail = Vector(tail)
        eb.use_deform = True
        if parent_name is not None:
            eb.parent = ebones[parent_name]
            if (eb.head - eb.parent.tail).length < 1e-4:
                eb.use_connect = True
        ebones[bname] = eb

    bpy.ops.object.mode_set(mode='OBJECT')
    return arm_obj


# ---------------------------------------------------------------------------
# Skinning Engine (Capsule-distance + Rigid Tags + Limit 4 + Normalize All)
# ---------------------------------------------------------------------------
def point_to_segment_dist(p, a, b):
    ab = b - a
    len_sq = ab.length_squared
    if len_sq < 1e-8:
        return (p - a).length
    t = max(0.0, min(1.0, (p - a).dot(ab) / len_sq))
    proj = a + ab * t
    return (p - proj).length


def skin_mesh_to_armature(mesh_obj, arm_obj, vert_tags, bone_defs, chain_map=None):
    mesh_obj.parent = arm_obj
    mod = mesh_obj.modifiers.new(name="Armature", type='ARMATURE')
    mod.object = arm_obj
    mod.use_vertex_groups = True

    bone_segs = {name: (Vector(h), Vector(t)) for name, _, h, t in bone_defs}
    bone_names = list(bone_segs.keys())

    if chain_map is None:
        chain_map = {
            "TORSO": ["Hips", "Spine", "Chest", "UpperChest", "Neck"],
            "SKIRT": ["Hips", "Spine", "UpperLeg.L", "UpperLeg.R"],
            "ARM.L": ["UpperChest", "Shoulder.L", "UpperArm.L", "LowerArm.L", "Hand.L"],
            "ARM.R": ["UpperChest", "Shoulder.R", "UpperArm.R", "LowerArm.R", "Hand.R"],
            "HAND.L": ["LowerArm.L", "Hand.L", "Thumb1.L", "Thumb2.L", "Index1.L", "Index2.L", "Fingers1.L", "Fingers2.L"],
            "HAND.R": ["LowerArm.R", "Hand.R", "Thumb1.R", "Thumb2.R", "Index1.R", "Index2.R", "Fingers1.R", "Fingers2.R"],
            "LEG.L": ["Hips", "UpperLeg.L", "LowerLeg.L", "Foot.L", "Toes.L"],
            "LEG.R": ["Hips", "UpperLeg.R", "LowerLeg.R", "Foot.R", "Toes.R"],
        }

    vgs = {bname: mesh_obj.vertex_groups.new(name=bname) for bname in bone_names}

    verts = mesh_obj.data.vertices
    for idx, v in enumerate(verts):
        tag = vert_tags[idx] if idx < len(vert_tags) else "AUTO_BODY"
        if tag in bone_segs:
            vgs[tag].add([idx], 1.0, 'REPLACE')
            continue

        candidates = [c for c in chain_map.get(tag, bone_names) if c in bone_segs]
        if not candidates:
            candidates = bone_names

        if tag.startswith("HAND"):
            sigma = 0.022
        elif tag == "SKIRT":
            sigma = 0.085
        elif tag.startswith("ARM") or tag.startswith("LEG"):
            sigma = 0.050
        else:
            sigma = 0.065

        p = v.co
        scored = []
        for bname in candidates:
            a, b = bone_segs[bname]
            d = point_to_segment_dist(p, a, b)
            w = math.exp(-((d / sigma) ** 2))
            scored.append((w, d, bname))

        scored.sort(key=lambda x: x[0], reverse=True)
        top = scored[:4]
        total_w = sum(x[0] for x in top)
        if total_w < 1e-8:
            nearest = min(scored, key=lambda x: x[1])[2]
            vgs[nearest].add([idx], 1.0, 'REPLACE')
        else:
            for w, _, bname in top:
                nw = w / total_w
                if nw > 1e-4:
                    vgs[bname].add([idx], nw, 'REPLACE')

    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active = mesh_obj
    mesh_obj.select_set(True)
    bpy.ops.object.vertex_group_limit_total(group_select_mode='ALL', limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode='ALL', lock_active=False)

    unweighted = sum(1 for v in mesh_obj.data.vertices if len(v.groups) == 0)
    max_w_count = max((len(v.groups) for v in mesh_obj.data.vertices), default=0)
    assert unweighted == 0, f"{mesh_obj.name} has {unweighted} unweighted vertices!"
    assert max_w_count <= 4, f"{mesh_obj.name} exceeds 4 bone weights/vert ({max_w_count})!"


# ---------------------------------------------------------------------------
# 6 Facial Expression Blend Shapes (Shape Keys)
# ---------------------------------------------------------------------------
def add_six_expression_shape_keys(mesh_obj, part_tags):
    """
    Adds Basis + 6 mandatory V5 facial expression Shape Keys:
      Expr_Neutral, Expr_Happy, Expr_Suspicious, Expr_Angry, Expr_Sleepy, Expr_Scared
    Deforms brows, eyelids, lips, cheeks, jaw, and mustache cleanly.
    """
    mesh_obj.shape_key_add(name="Basis", from_mix=False)
    base_cos = [v.co.copy() for v in mesh_obj.data.vertices]

    def _gauss(p, center, rx, ry, rz):
        dx = (p.x - center[0]) / rx
        dy = (p.y - center[1]) / ry
        dz = (p.z - center[2]) / rz
        return math.exp(-(dx * dx + dy * dy + dz * dz))

    for expr in EXPRESSION_KEYS:
        sk = mesh_obj.shape_key_add(name=expr, from_mix=False)
        sk.value = 0.0
        for idx, base in enumerate(base_cos):
            pt = part_tags[idx] if idx < len(part_tags) else "BODY"
            p = base.copy()
            x, y, z = base.x, base.y, base.z

            if expr == "Expr_Neutral":
                # Subtle micro-relaxed rest state so key delta is clean & valid
                if pt in ("BROW_L", "BROW_R"):
                    p.z += 0.0005

            elif expr == "Expr_Happy":
                if pt in ("BROW_L", "BROW_R"):
                    p.z += 0.006
                    p.y -= 0.001
                elif pt in ("EYELID_L_L", "EYELID_L_R"):
                    p.z += 0.0045
                    p.y -= 0.002
                elif pt == "LIP_UPPER":
                    corner = min(1.0, abs(x) / 0.026)
                    p.z += 0.002 + 0.008 * (corner ** 1.4)
                    p.y += 0.004 * corner
                elif pt == "LIP_LOWER":
                    corner = min(1.0, abs(x) / 0.026)
                    p.z += 0.001 + 0.007 * (corner ** 1.4)
                    p.y += 0.004 * corner
                elif pt in ("MUSTACHE_L", "MUSTACHE_R"):
                    corner = min(1.0, abs(x) / 0.035)
                    p.z += 0.005 * corner
                elif pt == "HEAD_SKIN":
                    # Cheek puff & subtle mouth corner lift on face mesh
                    w_cl = _gauss(base, (0.056, -0.098, 1.612), 0.035, 0.030, 0.028)
                    w_cr = _gauss(base, (-0.056, -0.098, 1.612), 0.035, 0.030, 0.028)
                    w_c = max(w_cl, w_cr)
                    p.y -= 0.0055 * w_c
                    p.z += 0.0045 * w_c

            elif expr == "Expr_Suspicious":
                if pt == "BROW_L":
                    # Left brow lowered & furrowed
                    inner = max(0.0, 1.0 - abs(x) / 0.062)
                    p.z -= 0.007 + 0.003 * inner
                    p.x -= 0.003
                elif pt == "BROW_R":
                    # Right brow cocked high
                    p.z += 0.007
                elif pt in ("EYELID_U_L", "EYELID_U_R"):
                    p.z -= 0.0055
                elif pt in ("EYELID_L_L", "EYELID_L_R"):
                    p.z += 0.0045
                elif pt in ("LIP_UPPER", "LIP_LOWER"):
                    # Asymmetric smirk/purse
                    p.x -= 0.004
                    p.z += 0.003 if x < 0 else -0.002
                    p.y -= 0.002

            elif expr == "Expr_Angry":
                if pt == "BROW_L":
                    inner = max(0.0, 1.0 - abs(x) / 0.068)
                    p.z -= 0.003 + 0.009 * inner
                    p.x -= 0.005 * inner
                    p.y -= 0.003 * inner
                elif pt == "BROW_R":
                    inner = max(0.0, 1.0 - abs(x) / 0.068)
                    p.z -= 0.003 + 0.009 * inner
                    p.x += 0.005 * inner
                    p.y -= 0.003 * inner
                elif pt in ("EYELID_U_L", "EYELID_U_R"):
                    p.z -= 0.0045
                elif pt in ("EYELID_L_L", "EYELID_L_R"):
                    p.z += 0.0025
                elif pt == "LIP_UPPER":
                    corner = min(1.0, abs(x) / 0.026)
                    p.z += 0.003 * (1.0 - corner) - 0.006 * corner
                    p.y -= 0.003
                elif pt == "LIP_LOWER":
                    corner = min(1.0, abs(x) / 0.026)
                    p.z -= 0.002 + 0.006 * corner
                elif pt in ("MUSTACHE_L", "MUSTACHE_R"):
                    p.z -= 0.003
                    p.y -= 0.002
                elif pt == "HEAD_SKIN":
                    w_jaw = _gauss(base, (0.0, -0.095, 1.555), 0.060, 0.040, 0.030)
                    p.y -= 0.004 * w_jaw

            elif expr == "Expr_Sleepy":
                if pt in ("BROW_L", "BROW_R"):
                    p.z -= 0.0045
                elif pt in ("EYELID_U_L", "EYELID_U_R"):
                    p.z -= 0.0095
                    p.y -= 0.001
                elif pt in ("EYELID_L_L", "EYELID_L_R"):
                    p.z += 0.002
                elif pt == "LIP_LOWER":
                    p.z -= 0.0045
                elif pt == "HEAD_SKIN":
                    w_chin = _gauss(base, (0.0, -0.095, 1.545), 0.055, 0.045, 0.032)
                    p.z -= 0.004 * w_chin

            elif expr == "Expr_Scared":
                if pt in ("BROW_L", "BROW_R"):
                    inner = max(0.0, 1.0 - abs(x) / 0.068)
                    p.z += 0.005 + 0.007 * inner
                    p.x += (-0.004 if x > 0 else 0.004) * inner
                elif pt in ("EYELID_U_L", "EYELID_U_R"):
                    p.z += 0.0045
                elif pt in ("EYELID_L_L", "EYELID_L_R"):
                    p.z -= 0.0025
                elif pt == "LIP_UPPER":
                    p.x *= 0.80
                    p.z += 0.003
                    p.y -= 0.002
                elif pt == "LIP_LOWER":
                    p.x *= 0.80
                    p.z -= 0.011
                    p.y -= 0.002
                elif pt == "HEAD_SKIN":
                    w_chin = _gauss(base, (0.0, -0.095, 1.548), 0.058, 0.045, 0.036)
                    p.z -= 0.009 * w_chin
                    p.y += 0.002 * w_chin

            sk.data[idx].co = p

    return [k.name for k in mesh_obj.data.shape_keys.key_blocks]


# ---------------------------------------------------------------------------
# Sculpted V2 Head Builder (Jaw, Cheekbones, Nose Bridge, Eye Sockets, 3D Hair)
# ---------------------------------------------------------------------------
def add_sculpted_head_v2(b, skin_key="skin_warm", hair_style="base_v2",
                         hair_key="hair_brown", iris_key="eye_iris",
                         add_mustache=False, add_stubble_scar=False,
                         add_round_glasses=False, add_beanie=False):
    """
    V5 Art V2 Sculpted Head (Z=1.50..1.78m):
    - 20x14 sculpted loft with carved eye sockets, zygomatic cheekbones, angular jaw & chin, brow ridge
    - Multi-part sculpted nose bridge/tip/nostrils, ears with helix & lobe
    - Separate eyes (sclera + iris + highlight), upper/lower sculpted eyelids, expressive eyebrows,
      and sculpted upper/lower lips tagged for 6 Shape Keys
    - 3D multi-strand sculpted hair volumes
    """
    head_rings = [
        ((0.0,  0.008, 1.495), 0.056, 0.056),  # 0: Neck base
        ((0.0,  0.004, 1.522), 0.053, 0.054),  # 1: Neck top
        ((0.0, -0.018, 1.534), 0.068, 0.080),  # 2: Under-jaw / chin base
        ((0.0, -0.016, 1.552), 0.084, 0.096),  # 3: Chin / lower jaw
        ((0.0, -0.012, 1.576), 0.096, 0.104),  # 4: Jaw angle / mouth level
        ((0.0, -0.010, 1.604), 0.105, 0.110),  # 5: Lower cheek
        ((0.0, -0.010, 1.628), 0.109, 0.113),  # 6: Cheekbones (zygomatic)
        ((0.0, -0.008, 1.652), 0.108, 0.114),  # 7: Eye socket level
        ((0.0, -0.012, 1.678), 0.111, 0.118),  # 8: Brow ridge
        ((0.0, -0.006, 1.704), 0.109, 0.116),  # 9: Lower forehead
        ((0.0, -0.001, 1.730), 0.103, 0.111),  # 10: Upper forehead
        ((0.0,  0.005, 1.752), 0.088, 0.096),  # 11: Cranium
        ((0.0,  0.008, 1.768), 0.062, 0.068),  # 12: Upper crown
        ((0.0,  0.009, 1.778), 0.028, 0.032),  # 13: Crown apex
    ]

    def sculpt_head_vert(pos, r_idx, seg_idx, ang):
        p = pos.copy()
        # Only sculpt front/side face region (y < 0.02)
        if p.y < 0.02:
            # 1. Recessed eye sockets at (±0.041, -0.105, 1.650)
            for sx in (1.0, -1.0):
                d_eye = ((p.x - 0.041 * sx) / 0.026) ** 2 + ((p.z - 1.650) / 0.018) ** 2
                if d_eye < 2.2:
                    p.y += 0.014 * math.exp(-d_eye * 1.4)

            # 2. Prominent cheekbones at (±0.066, -0.095, 1.616)
            for sx in (1.0, -1.0):
                d_chk = ((p.x - 0.066 * sx) / 0.030) ** 2 + ((p.z - 1.616) / 0.020) ** 2
                if d_chk < 2.4:
                    w = math.exp(-d_chk * 1.3)
                    p.x += 0.008 * sx * w
                    p.y -= 0.006 * w

            # 3. Brow ridge shelf at z=1.678
            d_brow = ((p.z - 1.678) / 0.014) ** 2 + (p.x / 0.072) ** 2
            if d_brow < 2.0:
                p.y -= 0.008 * math.exp(-d_brow * 1.2)

            # 4. Sculpted angular jawline & pointed chin
            if r_idx in (2, 3, 4):
                # Chin protrusion in center
                d_chin = (p.x / 0.036) ** 2 + ((p.z - 1.548) / 0.022) ** 2
                p.y -= 0.010 * math.exp(-d_chin * 1.2)
                # Slight hollow under cheekbone/jaw
                if abs(p.x) > 0.045 and r_idx == 4:
                    p.x *= 0.965
                # Taper chin width cleanly
                if r_idx == 2:
                    p.x *= 0.88

            # 5. Subtle philtrum / mouth recess
            d_mouth = (p.x / 0.034) ** 2 + ((p.z - 1.578) / 0.016) ** 2
            if d_mouth < 2.0:
                p.y += 0.004 * math.exp(-d_mouth * 1.5)
        return p

    rings = [(c, rx, ry, None) for c, rx, ry in head_rings]
    b.add_loft(rings, segs=16, cap_start=True, cap_end=True,
               mat_idx=MAT_MATTE, color_key=skin_key, bone_tag="Head",
               part_tag="HEAD_SKIN", smooth_faces=True, deform_fn=sculpt_head_vert)

    # Sculpted Ears (Outer rim + inner cup + earlobe)
    for sx in (1.0, -1.0):
        # Outer helix
        b.add_box((0.110 * sx, 0.006, 1.638), (0.020, 0.032, 0.056),
                  rot=(0.0, 0.08 * sx, -0.22 * sx), bevel_width=0.006, bevel_segs=1,
                  taper_bottom=0.78, mat_idx=MAT_MATTE, color_key=skin_key,
                  bone_tag="Head", part_tag="EAR", smooth_faces=True)
        # Inner concha shadow accent
        b.add_box((0.114 * sx, 0.001, 1.638), (0.010, 0.018, 0.032),
                  rot=(0.0, 0.08 * sx, -0.22 * sx), bevel_width=0.003, bevel_segs=1,
                  mat_idx=MAT_MATTE, color_key="skin_shadow",
                  bone_tag="Head", part_tag="EAR", smooth_faces=True)

    # Sculpted Nose (Bridge + Tip + Nostrils)
    nose_rings = [
        ((0.0, -0.114, 1.662), 0.011, 0.010, None),  # Bridge top (between eyes)
        ((0.0, -0.123, 1.638), 0.013, 0.014, None),  # Mid bridge
        ((0.0, -0.134, 1.616), 0.015, 0.016, None),  # Nose tip
        ((0.0, -0.122, 1.606), 0.012, 0.010, None),  # Under-nose septum
    ]
    b.add_loft(nose_rings, segs=8, cap_start=True, cap_end=True,
               mat_idx=MAT_MATTE, color_key=skin_key, bone_tag="Head",
               part_tag="NOSE", smooth_faces=True)
    # Nostril wings
    for sx in (1.0, -1.0):
        b.add_ellipsoid((0.013 * sx, -0.121, 1.613), 0.008, 0.009, 0.007,
                        segs=6, rings=4, mat_idx=MAT_MATTE, color_key=skin_key,
                        bone_tag="Head", part_tag="NOSE", smooth_faces=True)

    # Sculpted Upper & Lower Lips (multi-segment curved lofts for clean Smile/Frown/Scared!)
    lip_u_pts = [
        ((-0.025, -0.104, 1.581), 0.004, 0.005),
        ((-0.011, -0.113, 1.584), 0.006, 0.006),
        (( 0.000, -0.115, 1.583), 0.0055, 0.006),
        (( 0.011, -0.113, 1.584), 0.006, 0.006),
        (( 0.025, -0.104, 1.581), 0.004, 0.005),
    ]
    b.add_hair_strand(lip_u_pts, segs=5, mat_idx=MAT_MATTE, color_key="skin_lip",
                      bone_tag="Head", part_tag="LIP_UPPER")
    lip_l_pts = [
        ((-0.024, -0.104, 1.577), 0.004, 0.005),
        ((-0.010, -0.113, 1.574), 0.0065, 0.006),
        (( 0.000, -0.115, 1.573), 0.007, 0.0065),
        (( 0.010, -0.113, 1.574), 0.0065, 0.006),
        (( 0.024, -0.104, 1.577), 0.004, 0.005),
    ]
    b.add_hair_strand(lip_l_pts, segs=5, mat_idx=MAT_MATTE, color_key="skin_lip",
                      bone_tag="Head", part_tag="LIP_LOWER")

    # Separate Eyes (Sclera + Iris + Highlight) + Sculpted Upper & Lower Eyelids
    for side, sx in (("L", 1.0), ("R", -1.0)):
        ex = 0.041 * sx
        ey = -0.108
        ez = 1.650
        # Sclera
        b.add_ellipsoid((ex, ey, ez), 0.0165, 0.012, 0.0155, segs=10, rings=6,
                        mat_idx=MAT_PLASTIC, color_key="eye_white", bone_tag="Head",
                        part_tag=f"EYE_{side}", smooth_faces=True)
        # Iris
        b.add_ellipsoid((ex, ey - 0.009, ez), 0.009, 0.005, 0.009, segs=8, rings=5,
                        mat_idx=MAT_PLASTIC, color_key=iris_key, bone_tag="Head",
                        part_tag=f"EYE_{side}", smooth_faces=True)
        # Specular highlight
        b.add_ellipsoid((ex + 0.0035 * sx, ey - 0.013, ez + 0.0035), 0.0032, 0.0022, 0.0032,
                        segs=6, rings=4, mat_idx=MAT_EMISSION, color_key="eye_highlight",
                        bone_tag="Head", part_tag=f"EYE_{side}", smooth_faces=True)

        # Upper Eyelid Hood (moves smoothly for Sleepy/Suspicious/Angry/Scared)
        lid_u = [
            ((ex - 0.017 * sx, ey - 0.006, ez + 0.003), 0.004, 0.004),
            ((ex,              ey - 0.012, ez + 0.013), 0.0055, 0.006),
            ((ex + 0.017 * sx, ey - 0.004, ez + 0.004), 0.004, 0.004),
        ]
        b.add_hair_strand(lid_u, segs=5, mat_idx=MAT_MATTE, color_key=skin_key,
                          bone_tag="Head", part_tag=f"EYELID_U_{side}")
        # Lower Eyelid Rim
        lid_l = [
            ((ex - 0.016 * sx, ey - 0.005, ez - 0.004), 0.0035, 0.0035),
            ((ex,              ey - 0.010, ez - 0.012), 0.0045, 0.0045),
            ((ex + 0.016 * sx, ey - 0.003, ez - 0.005), 0.0035, 0.0035),
        ]
        b.add_hair_strand(lid_l, segs=5, mat_idx=MAT_MATTE, color_key=skin_key,
                          bone_tag="Head", part_tag=f"EYELID_L_{side}")

        # Expressive Sculpted Eyebrow (3-point curved brow)
        brow_pts = [
            ((0.020 * sx, -0.118, 1.674), 0.006, 0.006),
            ((0.044 * sx, -0.118, 1.679), 0.007, 0.007),
            ((0.066 * sx, -0.106, 1.673), 0.005, 0.005),
        ]
        b.add_hair_strand(brow_pts, segs=5, mat_idx=MAT_MATTE, color_key="brow_dark",
                          bone_tag="Head", part_tag=f"BROW_{side}")

    # --- 3D Sculpted Hair Volumes ---
    if hair_style == "base_v2":
        # Sculpted cap volume hugging cranium (exact ~1.78m height!)
        cap_rings = [
            ((0.0,  0.014, 1.662), 0.114, 0.116, None),
            ((0.0,  0.012, 1.708), 0.118, 0.122, None),
            ((0.0,  0.008, 1.744), 0.106, 0.112, None),
            ((0.0,  0.010, 1.768), 0.070, 0.076, None),
            ((0.0,  0.010, 1.776), 0.024, 0.028, None),
        ]
        b.add_open_shell_loft(cap_rings, segs=12, thickness=0.013,
                              arc_start=-0.30 * math.pi, arc_end=1.30 * math.pi,
                              mat_idx=MAT_MATTE, color_key=hair_key, bone_tag="Head",
                              part_tag="HAIR", smooth_faces=True)
        # Multi-strand swept top & front fringe locks (unmistakable 3D sculpted silhouette!)
        strand_defs = [
            # Front swept fringe locks
            [((-0.075, -0.088, 1.718), 0.017, 0.013), ((-0.020, -0.115, 1.736), 0.022, 0.016),
             ((0.045, -0.110, 1.724), 0.020, 0.015), ((0.095, -0.075, 1.702), 0.014, 0.011)],
            [((-0.060, -0.060, 1.750), 0.022, 0.016), ((0.005, -0.095, 1.762), 0.024, 0.017),
             ((0.068, -0.082, 1.745), 0.020, 0.015), ((0.108, -0.035, 1.712), 0.014, 0.011)],
            # Crown sweep strands
            [((-0.045, -0.015, 1.764), 0.024, 0.016), ((0.015, -0.030, 1.770), 0.024, 0.017),
             ((0.072,  0.010, 1.756), 0.022, 0.016), ((0.098,  0.065, 1.718), 0.016, 0.013)],
            [((-0.082,  0.015, 1.744), 0.020, 0.015), ((-0.035,  0.045, 1.764), 0.024, 0.017),
             ((0.025,  0.065, 1.756), 0.022, 0.016), ((0.075,  0.095, 1.710), 0.016, 0.013)],
            # Back layered locks
            [((0.000,  0.085, 1.738), 0.034, 0.018), ((0.000,  0.118, 1.686), 0.040, 0.020),
             ((0.000,  0.105, 1.622), 0.030, 0.015), ((0.000,  0.078, 1.575), 0.016, 0.010)],
        ]
        for spts in strand_defs:
            b.add_hair_strand(spts, segs=5, mat_idx=MAT_MATTE, color_key=hair_key,
                              bone_tag="Head", part_tag="HAIR")
        # Sideburns & temple locks
        for sx in (1.0, -1.0):
            sb_pts = [
                ((0.106 * sx, -0.008, 1.722), 0.015, 0.022),
                ((0.112 * sx, -0.012, 1.682), 0.014, 0.020),
                ((0.106 * sx, -0.016, 1.638), 0.010, 0.014),
            ]
            b.add_hair_strand(sb_pts, segs=5, mat_idx=MAT_MATTE, color_key=hair_key,
                              bone_tag="Head", part_tag="HAIR")

    elif hair_style == "valdoro_slick":
        # Aristocratic Peaky Blinders / Mafia Patriarch slicked-back sculpted pompadour + silver wings!
        cap_rings = [
            ((0.0,  0.016, 1.662), 0.114, 0.116, None),
            ((0.0,  0.014, 1.712), 0.118, 0.124, None),
            ((0.0,  0.012, 1.755), 0.110, 0.118, None),
            ((0.0,  0.016, 1.784), 0.074, 0.084, None),
        ]
        b.add_open_shell_loft(cap_rings, segs=12, thickness=0.014,
                              arc_start=-0.22 * math.pi, arc_end=1.22 * math.pi,
                              mat_idx=MAT_PLASTIC, color_key="hair_dark", bone_tag="Head",
                              part_tag="HAIR", smooth_faces=True)
        # 5 Swept-back sculpted pompadour ridges
        for ox, oz, rad in ((-0.055, -0.006, 0.020), (-0.028, 0.004, 0.024),
                            (0.000, 0.008, 0.026), (0.028, 0.004, 0.024), (0.055, -0.006, 0.020)):
            pts = [
                ((ox, -0.106, 1.732 + oz), rad * 0.72, rad * 0.58),
                ((ox * 0.95, -0.052, 1.785 + oz), rad * 1.05, rad * 0.85),
                ((ox * 0.92,  0.028, 1.792 + oz * 0.6), rad * 1.0, rad * 0.80),
                ((ox * 0.95,  0.102, 1.745 + oz * 0.4), rad * 0.85, rad * 0.65),
                ((ox * 0.90,  0.115, 1.665), rad * 0.68, rad * 0.50),
                ((ox * 0.78,  0.088, 1.590), rad * 0.45, rad * 0.35),
            ]
            b.add_hair_strand(pts, segs=5, mat_idx=MAT_PLASTIC, color_key="hair_dark",
                              bone_tag="Head", part_tag="HAIR")
        # Iconic Silver Temple Wings (swept back over ears)
        for sx in (1.0, -1.0):
            wing = [
                ((0.104 * sx, -0.055, 1.695), 0.014, 0.018),
                ((0.118 * sx,  0.005, 1.692), 0.017, 0.024),
                ((0.112 * sx,  0.068, 1.678), 0.015, 0.020),
                ((0.088 * sx,  0.105, 1.650), 0.012, 0.014),
            ]
            b.add_hair_strand(wing, segs=5, mat_idx=MAT_PLASTIC, color_key="hair_silver",
                              bone_tag="Head", part_tag="HAIR")
            sb = [
                ((0.108 * sx, -0.022, 1.662), 0.011, 0.014),
                ((0.104 * sx, -0.024, 1.622), 0.008, 0.010),
            ]
            b.add_hair_strand(sb, segs=5, mat_idx=MAT_MATTE, color_key="hair_dark",
                              bone_tag="Head", part_tag="HAIR")

    elif hair_style == "short_under_beanie":
        # Scruffy dark hair strands peeking out from under pulled-down mechanic beanie
        for ox in (-0.065, -0.032, 0.0, 0.032, 0.065):
            back_lock = [
                ((ox, 0.098, 1.690), 0.018, 0.014),
                ((ox * 0.95, 0.110, 1.638), 0.016, 0.012),
                ((ox * 0.85, 0.086, 1.592), 0.011, 0.008),
            ]
            b.add_hair_strand(back_lock, segs=5, mat_idx=MAT_MATTE, color_key="hair_dark",
                              bone_tag="Head", part_tag="HAIR")
        for sx in (1.0, -1.0):
            side_lock = [
                ((0.108 * sx, -0.018, 1.690), 0.014, 0.018),
                ((0.112 * sx, -0.022, 1.655), 0.012, 0.016),
                ((0.104 * sx, -0.025, 1.625), 0.009, 0.012),
            ]
            b.add_hair_strand(side_lock, segs=5, mat_idx=MAT_MATTE, color_key="hair_dark",
                              bone_tag="Head", part_tag="HAIR")

    # Pulled-Down Ribbed Mechanic Beanie / Cap (Hung May Fixer)
    if add_beanie:
        tilt = Euler((0.10, 0.04, 0.0), 'XYZ').to_matrix()
        dome_rings = [
            ((0.0,  0.004, 1.702), 0.122, 0.128, tilt),
            ((0.0,  0.008, 1.738), 0.120, 0.126, tilt),
            ((0.0,  0.016, 1.772), 0.106, 0.114, tilt),
            ((0.0,  0.026, 1.798), 0.076, 0.086, tilt),
            ((0.0,  0.036, 1.814), 0.036, 0.042, tilt),
        ]
        b.add_loft(dome_rings, segs=12, cap_start=True, cap_end=True,
                   mat_idx=MAT_MATTE, color_key="beanie_dark", bone_tag="Head",
                   part_tag="HAT", smooth_faces=True)
        cuff_rings = [
            ((0.0, -0.002, 1.688), 0.128, 0.135, tilt),
            ((0.0,  0.000, 1.710), 0.132, 0.138, tilt),
            ((0.0,  0.004, 1.730), 0.127, 0.134, tilt),
        ]
        b.add_loft(cuff_rings, segs=12, cap_start=True, cap_end=True,
                   mat_idx=MAT_MATTE, color_key="beanie_cuff", bone_tag="Head",
                   part_tag="HAT", smooth_faces=False)
        b.add_box((0.0, -0.145, 1.690), (0.148, 0.072, 0.012),
                  rot=(0.24, 0.04, 0.0), bevel_width=0.004, bevel_segs=1,
                  taper_top=0.88, mat_idx=MAT_MATTE, color_key="beanie_dark",
                  bone_tag="Head", part_tag="HAT")

    # Stubble & Diagonal Cheek Scar (Hung May Fixer)
    if add_stubble_scar:
        stub_pts = [
            ((-0.072, -0.052, 1.582), 0.012, 0.014),
            ((-0.048, -0.095, 1.556), 0.016, 0.016),
            (( 0.000, -0.110, 1.548), 0.020, 0.018),
            (( 0.048, -0.095, 1.556), 0.016, 0.016),
            (( 0.072, -0.052, 1.582), 0.012, 0.014),
        ]
        b.add_hair_strand(stub_pts, segs=5, mat_idx=MAT_MATTE, color_key="stubble",
                          bone_tag="Head", part_tag="HEAD_SKIN")
        b.add_box((0.058, -0.106, 1.612), (0.044, 0.007, 0.006),
                  rot=(0.0, 0.58, -0.28), bevel_width=0.002, bevel_segs=1,
                  mat_idx=MAT_MATTE, color_key="skin_scar", bone_tag="Head",
                  part_tag="HEAD_SKIN")

    # Aristocratic Trimmed Mustache (Don Valdoro)
    if add_mustache:
        for side, sx in (("L", 1.0), ("R", -1.0)):
            m_pts = [
                ((0.004 * sx, -0.118, 1.594), 0.007, 0.006),
                ((0.024 * sx, -0.115, 1.592), 0.0085, 0.007),
                ((0.046 * sx, -0.103, 1.586), 0.006, 0.005),
                ((0.058 * sx, -0.094, 1.589), 0.0035, 0.0035),
            ]
            b.add_hair_strand(m_pts, segs=5, mat_idx=MAT_MATTE, color_key="hair_dark",
                              bone_tag="Head", part_tag=f"MUSTACHE_{side}")

    # Round Wire-Frame Glasses (Hung May Fixer)
    if add_round_glasses:
        for sx in (1.0, -1.0):
            cx = 0.042 * sx
            cy = -0.126
            cz = 1.650
            n_seg = 10
            r_maj = 0.026
            r_min = 0.0032
            ring_pts = []
            for i in range(n_seg + 1):
                a = 2.0 * math.pi * i / n_seg
                px = cx + math.cos(a) * r_maj
                pz = cz + math.sin(a) * r_maj
                py = cy + abs(math.cos(a)) * 0.004
                ring_pts.append(((px, py, pz), r_min, r_min))
            b.add_hair_strand(ring_pts, segs=5, mat_idx=MAT_METAL, color_key="metal_silver",
                              bone_tag="Head", part_tag="GLASSES")
            b.add_cylinder((cx, cy + 0.001, cz), 0.023, 0.003, segs=10,
                           rot=(math.pi / 2.0, 0.0, -0.10 * sx), bevel_width=0.0,
                           mat_idx=MAT_PLASTIC, color_key="glass_lens",
                           bone_tag="Head", part_tag="GLASSES")
            b.add_box((0.092 * sx, -0.058, 1.654), (0.006, 0.132, 0.006),
                      rot=(0.0, 0.0, 0.16 * sx), bevel_width=0.0015, bevel_segs=1,
                      mat_idx=MAT_METAL, color_key="metal_dark",
                      bone_tag="Head", part_tag="GLASSES")
        b.add_box((0.0, -0.128, 1.655), (0.032, 0.005, 0.005),
                  bevel_width=0.0015, bevel_segs=1, mat_idx=MAT_METAL,
                  color_key="metal_silver", bone_tag="Head", part_tag="GLASSES")


# ---------------------------------------------------------------------------
# Layered Torso, Arms, Hands, Legs & Footwear Builders (Art V2)
# ---------------------------------------------------------------------------
def add_layered_torso_base(b, shirt_key="shirt_cream", collar_key="shirt_collar",
                           belt_key="belt_leather", buckle_key="metal_silver",
                           chest_scale=1.0):
    cs = chest_scale
    torso_rings = [
        ((0.0, 0.002, 0.90), 0.156, 0.108),  # Lower hip
        ((0.0, 0.000, 0.95), 0.162, 0.112),  # Hip center (belt)
        ((0.0, 0.000, 1.00), 0.155, 0.108),  # Waist 1
        ((0.0, 0.000, 1.05), 0.150, 0.104),  # Waist 2
        ((0.0, 0.000, 1.11), 0.160, 0.110),  # Waist 3
        ((0.0, -0.002, 1.19), 0.180 * cs, 0.122 * cs),  # Lower chest
        ((0.0, -0.004, 1.29), 0.198 * cs, 0.128 * cs),  # Mid chest
        ((0.0, -0.002, 1.37), 0.210 * cs, 0.124 * cs),  # Shoulders
        ((0.0,  0.000, 1.42), 0.194 * cs, 0.110 * cs),  # Shoulder slope
        ((0.0,  0.002, 1.46), 0.112, 0.084),  # Trapezius
        ((0.0,  0.004, 1.49), 0.066, 0.064),  # Collar base
    ]
    rings = [(c, rx, ry, None) for c, rx, ry in torso_rings]
    b.add_loft(rings, segs=12, cap_start=True, cap_end=True,
               mat_idx=MAT_MATTE, color_key=shirt_key, bone_tag="TORSO",
               part_tag="TORSO", smooth_faces=True)

    # Ribbed shirt collar ring
    b.add_cylinder((0.0, 0.003, 1.486), 0.076, 0.028, segs=12, bevel_width=0.004,
                   bevel_segs=1, mat_idx=MAT_MATTE, color_key=collar_key,
                   bone_tag="UpperChest", part_tag="CLOTH")

    # Thick Leather Belt + Beveled Metallic Buckle + Belt Loops
    b.add_cylinder((0.0, 0.0, 0.962), 0.168, 0.044, segs=12, bevel_width=0.004,
                   bevel_segs=1, mat_idx=MAT_MATTE, color_key=belt_key,
                   bone_tag="Hips", part_tag="CLOTH")
    b.add_box((0.0, -0.120, 0.962), (0.056, 0.022, 0.050), bevel_width=0.004,
              bevel_segs=1, mat_idx=MAT_METAL, color_key=buckle_key,
              bone_tag="Hips", part_tag="CLOTH")
    for sx in (1.0, -1.0):
        b.add_box((0.088 * sx, -0.106, 0.962), (0.016, 0.016, 0.054), bevel_width=0.003,
                  bevel_segs=1, mat_idx=MAT_MATTE, color_key=belt_key,
                  bone_tag="Hips", part_tag="CLOTH")


def add_sculpted_arms_and_hands_v2(b, bone_defs, sleeve_key="jacket_olive",
                                   cuff_key="jacket_trim", skin_key="skin_warm",
                                   coat_sleeve=True, fingerless_gloves=False,
                                   glove_key="glove_leather"):
    """
    A-Pose arms with sculpted fabric taper, separate thick cuffs, and
    articulated 3-block hands (optional fingerless mechanic gloves!).
    """
    bmap = {name: (Vector(h), Vector(t)) for name, _, h, t in bone_defs}

    for side, sx in (("L", 1.0), ("R", -1.0)):
        ua_h, ua_t = bmap[f"UpperArm.{side}"]
        la_h, la_t = bmap[f"LowerArm.{side}"]
        h_h, h_t = bmap[f"Hand.{side}"]
        arm_dir = (la_t - ua_h).normalized()
        rot = basis_from_dir(arm_dir)
        total_len = (la_t - ua_h).length

        arm_profile = [
            (0.00, 0.072, 0.074),
            (0.05, 0.069, 0.071),
            (0.11, 0.064, 0.066),
            (0.26, 0.058, 0.060),
            (0.43, 0.053, 0.055),  # Elbow 1
            (0.50, 0.051, 0.053),  # Elbow 2
            (0.57, 0.050, 0.052),  # Elbow 3
            (0.74, 0.045, 0.047),
            (0.87, 0.040, 0.042),  # Wrist 1
            (0.94, 0.037, 0.039),  # Wrist 2
            (1.00, 0.035, 0.037),  # Wrist 3
        ]

        if coat_sleeve:
            sleeve_end = 0.92
            s_rings = [(ua_h + arm_dir * (t * total_len), rx * 1.13, ry * 1.13, rot)
                       for t, rx, ry in arm_profile if t <= sleeve_end]
            s_rings.append((ua_h + arm_dir * (sleeve_end * total_len), 0.046, 0.048, rot))
            b.add_loft(s_rings, segs=10, cap_start=True, cap_end=True,
                       mat_idx=MAT_MATTE, color_key=sleeve_key, bone_tag=f"ARM.{side}",
                       part_tag="CLOTH", smooth_faces=True)
            cuff_pos = ua_h + arm_dir * (sleeve_end * total_len)
            b.add_cylinder(cuff_pos, 0.049, 0.036, segs=10, rot=rot.to_euler(),
                           bevel_width=0.004, bevel_segs=1, mat_idx=MAT_MATTE,
                           color_key=cuff_key, bone_tag=f"LowerArm.{side}", part_tag="CLOTH")
            w_rings = [
                (ua_h + arm_dir * (0.88 * total_len), 0.038, 0.040, rot),
                (ua_h + arm_dir * (0.95 * total_len), 0.036, 0.038, rot),
                (ua_h + arm_dir * (1.00 * total_len), 0.035, 0.037, rot),
            ]
            b.add_loft(w_rings, segs=10, cap_start=True, cap_end=True,
                       mat_idx=MAT_MATTE, color_key=skin_key, bone_tag=f"ARM.{side}",
                       part_tag="SKIN", smooth_faces=True)
        else:
            split = 0.78
            s_rings = [(ua_h + arm_dir * (t * total_len), rx * 1.08, ry * 1.08, rot)
                       for t, rx, ry in arm_profile if t <= split]
            s_rings.append((ua_h + arm_dir * (split * total_len), 0.049, 0.051, rot))
            b.add_loft(s_rings, segs=10, cap_start=True, cap_end=True,
                       mat_idx=MAT_MATTE, color_key=sleeve_key, bone_tag=f"ARM.{side}",
                       part_tag="CLOTH", smooth_faces=True)
            cuff_pos = ua_h + arm_dir * (split * total_len)
            b.add_cylinder(cuff_pos, 0.052, 0.028, segs=10, rot=rot.to_euler(),
                           bevel_width=0.004, bevel_segs=1, mat_idx=MAT_MATTE,
                           color_key=cuff_key, bone_tag=f"LowerArm.{side}", part_tag="CLOTH")
            skin_rings = [(ua_h + arm_dir * (split * total_len), 0.043, 0.045, rot)]
            skin_rings += [(ua_h + arm_dir * (t * total_len), rx, ry, rot)
                           for t, rx, ry in arm_profile if t > split]
            b.add_loft(skin_rings, segs=10, cap_start=True, cap_end=True,
                       mat_idx=MAT_MATTE, color_key=skin_key, bone_tag=f"ARM.{side}",
                       part_tag="SKIN", smooth_faces=True)

        # Palm (glove or skin)
        palm_key = glove_key if fingerless_gloves else skin_key
        hand_center = (h_h + h_t) * 0.5
        b.add_box(hand_center, (0.032, 0.072, 0.082), rot=rot.to_euler(),
                  bevel_width=0.006, bevel_segs=1, mat_idx=MAT_MATTE,
                  color_key=palm_key, bone_tag=f"HAND.{side}", part_tag="HAND")
        if fingerless_gloves:
            b.add_cylinder(h_h, 0.042, 0.024, segs=10, rot=rot.to_euler(),
                           bevel_width=0.003, bevel_segs=1, mat_idx=MAT_MATTE,
                           color_key=glove_key, bone_tag=f"Hand.{side}", part_tag="CLOTH")

        # Articulated 2-segment fingers
        for prefix, wx, wy in (
            ("Thumb",   0.022, 0.024),
            ("Index",   0.020, 0.022),
            ("Fingers", 0.022, 0.052),
        ):
            b1_h, b1_t = bmap[f"{prefix}1.{side}"]
            b2_h, b2_t = bmap[f"{prefix}2.{side}"]
            r1 = basis_from_dir(b1_t - b1_h).to_euler()
            r2 = basis_from_dir(b2_t - b2_h).to_euler()
            l1 = (b1_t - b1_h).length * 1.15
            l2 = (b2_t - b2_h).length * 1.15
            b.add_box((b1_h + b1_t) * 0.5, (wx, wy, l1), rot=r1,
                      bevel_width=0.004, bevel_segs=1, mat_idx=MAT_MATTE,
                      color_key=palm_key, bone_tag=f"{prefix}1.{side}", part_tag="HAND")
            b.add_box((b2_h + b2_t) * 0.5, (wx * 0.88, wy * 0.90, l2), rot=r2,
                      bevel_width=0.004, bevel_segs=1, mat_idx=MAT_MATTE,
                      color_key=skin_key, bone_tag=f"{prefix}2.{side}", part_tag="HAND")


def add_sculpted_legs_and_shoes_v2(b, pants_key="pants_denim", cuff_key="pants_cuff",
                                   shoe_key="shoe_dark", accent_key="shoe_accent",
                                   sole_key="shoe_sole", dress_shoes=False):
    """
    Sculpted trousers with hip/knee/ankle loops, rolled ankle cuffs,
    and chunky multi-part sneakers or polished dress oxfords grounded at Z=0.000m.
    """
    for side, sx in (("L", 1.0), ("R", -1.0)):
        lx = 0.105 * sx
        leg_profile = [
            (0.94,  0.000, 0.090, 0.094),
            (0.89,  0.000, 0.086, 0.090),
            (0.83, -0.002, 0.081, 0.085),
            (0.68, -0.005, 0.074, 0.077),
            (0.55, -0.008, 0.068, 0.071),
            (0.50, -0.010, 0.066, 0.069),
            (0.45, -0.006, 0.065, 0.068),
            (0.30,  0.002, 0.060, 0.062),
            (0.16,  0.006, 0.055, 0.057),
            (0.12,  0.008, 0.053, 0.055),
            (0.088, 0.008, 0.054, 0.056),
        ]
        rings = [((lx, y, z), rx, ry, None) for z, y, rx, ry in leg_profile]
        b.add_loft(rings, segs=10, cap_start=True, cap_end=True,
                   mat_idx=MAT_MATTE, color_key=pants_key, bone_tag=f"LEG.{side}",
                   part_tag="CLOTH", smooth_faces=True)

        # Separate thick trouser cuff rim at ankle
        b.add_cylinder((lx, 0.008, 0.092), 0.059, 0.026, segs=10, bevel_width=0.004,
                       bevel_segs=1, mat_idx=MAT_MATTE, color_key=cuff_key,
                       bone_tag=f"LowerLeg.{side}", part_tag="CLOTH")

        if dress_shoes:
            b.add_box((lx, -0.048, 0.054), (0.096, 0.210, 0.058), bevel_width=0.009,
                      bevel_segs=1, taper_top=0.84, mat_idx=MAT_PLASTIC,
                      color_key=shoe_key, bone_tag=f"Foot.{side}", part_tag="SHOE")
            b.add_box((lx, -0.148, 0.040), (0.082, 0.078, 0.036), bevel_width=0.008,
                      bevel_segs=1, taper_top=0.72, mat_idx=MAT_PLASTIC,
                      color_key=shoe_key, bone_tag=f"Toes.{side}", part_tag="SHOE")
            b.add_box((lx, -0.062, 0.011), (0.102, 0.264, 0.022), bevel_width=0.004,
                      bevel_segs=1, mat_idx=MAT_MATTE, color_key=sole_key,
                      bone_tag=f"Foot.{side}", part_tag="SHOE")
            b.add_box((lx, 0.028, 0.015), (0.098, 0.072, 0.030), bevel_width=0.003,
                      bevel_segs=1, mat_idx=MAT_MATTE, color_key=sole_key,
                      bone_tag=f"Foot.{side}", part_tag="SHOE")
        else:
            b.add_box((lx, -0.044, 0.058), (0.102, 0.212, 0.066), bevel_width=0.010,
                      bevel_segs=1, taper_top=0.88, mat_idx=MAT_MATTE,
                      color_key=shoe_key, bone_tag=f"Foot.{side}", part_tag="SHOE")
            b.add_box((lx, 0.038, 0.074), (0.106, 0.052, 0.044), bevel_width=0.006,
                      bevel_segs=1, mat_idx=MAT_MATTE, color_key=accent_key,
                      bone_tag=f"Foot.{side}", part_tag="SHOE")
            b.add_box((lx, -0.142, 0.044), (0.094, 0.074, 0.044), bevel_width=0.009,
                      bevel_segs=1, taper_top=0.80, mat_idx=MAT_MATTE,
                      color_key=shoe_key, bone_tag=f"Toes.{side}", part_tag="SHOE")
            b.add_box((lx, -0.088, 0.084), (0.056, 0.052, 0.018), rot=(0.45, 0.0, 0.0),
                      bevel_width=0.004, bevel_segs=1, mat_idx=MAT_MATTE,
                      color_key=accent_key, bone_tag=f"Foot.{side}", part_tag="SHOE")
            b.add_box((lx, -0.056, 0.014), (0.108, 0.260, 0.028), bevel_width=0.005,
                      bevel_segs=1, mat_idx=MAT_PLASTIC, color_key=sole_key,
                      bone_tag=f"Foot.{side}", part_tag="SHOE")


# ---------------------------------------------------------------------------
# Character 1: Base_NPC_V2.fbx (+ Pipeline/blender/Base_NPC_V2.blend)
# ---------------------------------------------------------------------------
def build_base_npc_v2():
    reset_scene()
    mats = create_standard_materials()
    bone_defs = get_humanoid_bone_defs()
    arm_obj = create_armature_from_defs("Armature_Humanoid", bone_defs)

    b = TaggedCharBuilder()
    # Inner cream shirt + belt
    add_layered_torso_base(b, shirt_key="shirt_cream", collar_key="shirt_collar",
                           belt_key="belt_leather", buckle_key="metal_silver")

    # Separate thick layered open-front bomber / casual jacket shell over shirt!
    jacket_rings = [
        ((0.0,  0.004, 0.94), 0.186, 0.130, None),  # Hem
        ((0.0,  0.002, 1.04), 0.180, 0.126, None),  # Waist
        ((0.0, -0.001, 1.18), 0.204, 0.140, None),  # Mid chest
        ((0.0, -0.002, 1.32), 0.220, 0.144, None),  # Upper chest
        ((0.0,  0.000, 1.41), 0.214, 0.132, None),  # Shoulder top
    ]
    # Open at the front (-Y is -pi/2), so wrap from -0.28*pi around back (+pi/2) to 1.28*pi
    b.add_open_shell_loft(jacket_rings, segs=12, thickness=0.014,
                          arc_start=-0.30 * math.pi, arc_end=1.30 * math.pi,
                          mat_idx=MAT_MATTE, color_key="jacket_olive",
                          bone_tag="TORSO", part_tag="CLOTH", smooth_faces=True)

    # Thick Jacket Collar (open front)
    jcol_rings = [
        ((0.0, 0.006, 1.43), 0.118, 0.104, None),
        ((0.0, 0.008, 1.49), 0.124, 0.108, None),
    ]
    b.add_open_shell_loft(jcol_rings, segs=10, thickness=0.012,
                          arc_start=-0.25 * math.pi, arc_end=1.25 * math.pi,
                          mat_idx=MAT_MATTE, color_key="jacket_trim",
                          bone_tag="UpperChest", part_tag="CLOTH", smooth_faces=False)

    # Jacket Front Zipper Trim & Chest Pockets
    for sx in (1.0, -1.0):
        b.add_box((0.072 * sx, -0.128, 1.175), (0.016, 0.014, 0.440),
                  bevel_width=0.003, bevel_segs=1, mat_idx=MAT_METAL,
                  color_key="metal_silver", bone_tag="TORSO", part_tag="CLOTH")
        b.add_box((0.122 * sx, -0.118, 1.275), (0.062, 0.016, 0.066),
                  rot=(0.0, 0.0, -0.22 * sx), bevel_width=0.004, bevel_segs=1,
                  mat_idx=MAT_MATTE, color_key="jacket_trim", bone_tag="Chest",
                  part_tag="CLOTH")
        # Pocket flap
        b.add_box((0.124 * sx, -0.124, 1.304), (0.064, 0.012, 0.018),
                  rot=(0.0, 0.0, -0.22 * sx), bevel_width=0.003, bevel_segs=1,
                  mat_idx=MAT_MATTE, color_key="jacket_olive", bone_tag="Chest",
                  part_tag="CLOTH")

    add_sculpted_arms_and_hands_v2(b, bone_defs, sleeve_key="jacket_olive",
                                   cuff_key="jacket_trim", skin_key="skin_warm",
                                   coat_sleeve=False)
    add_sculpted_legs_and_shoes_v2(b, pants_key="pants_denim", cuff_key="pants_cuff",
                                   shoe_key="shoe_dark", accent_key="shoe_accent",
                                   sole_key="shoe_sole")
    add_sculpted_head_v2(b, skin_key="skin_warm", hair_style="base_v2",
                         hair_key="hair_brown", iris_key="eye_iris")

    mesh_obj, bone_tags, part_tags = b.build_mesh_object("Base_NPC_V2_Mesh", mats)
    ao_stats = bake_vertex_color_ao_gradient(mesh_obj)
    sk_names = add_six_expression_shape_keys(mesh_obj, part_tags)
    skin_mesh_to_armature(mesh_obj, arm_obj, bone_tags, bone_defs)

    # Save Base_NPC_V2.blend for Phase 2B reuse
    os.makedirs(os.path.dirname(BASE_V2_BLEND_OUT), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BASE_V2_BLEND_OUT)

    os.makedirs(CHARS_OUT_DIR, exist_ok=True)
    out_fbx = os.path.join(CHARS_OUT_DIR, "Base_NPC_V2.fbx")
    export_fbx_unity(out_fbx, include_anim=False, has_shape_keys=True)
    return inspect_current_scene("Base_NPC_V2.fbx", out_fbx, ao_stats, sk_names)


# ---------------------------------------------------------------------------
# Character 2: NPC_Special_HungMay_Fixer.fbx (Hero NPC: Hùng Máy)
# ---------------------------------------------------------------------------
def build_hung_may_fixer():
    reset_scene()
    mats = create_standard_materials()
    bone_defs = get_humanoid_bone_defs()
    bmap = {name: (Vector(h), Vector(t)) for name, _, h, t in bone_defs}
    arm_obj = create_armature_from_defs("Armature_Humanoid", bone_defs)

    b = TaggedCharBuilder()
    # Dark mechanic under-shirt + heavy chest
    add_layered_torso_base(b, shirt_key="work_shirt", collar_key="trench_inner",
                           belt_key="belt_leather", buckle_key="metal_silver",
                           chest_scale=1.06)
    add_sculpted_arms_and_hands_v2(b, bone_defs, sleeve_key="trench_dark",
                                   cuff_key="trench_lapel", skin_key="skin_tan",
                                   coat_sleeve=True, fingerless_gloves=True,
                                   glove_key="glove_leather")
    add_sculpted_legs_and_shoes_v2(b, pants_key="trench_inner", cuff_key="trench_lapel",
                                   shoe_key="trench_dark", accent_key="metal_dark",
                                   sole_key="metal_dark")
    add_sculpted_head_v2(b, skin_key="skin_tan", hair_style="short_under_beanie",
                         hair_key="hair_dark", iris_key="eye_iris_dark",
                         add_stubble_scar=True, add_round_glasses=True,
                         add_beanie=True)

    # --- Layered Mechanic Trench-Coat (Upper Body + Flared Knee-Length Skirt) ---
    coat_upper = [
        ((0.0,  0.004, 0.96), 0.194, 0.136, None),
        ((0.0,  0.002, 1.12), 0.206, 0.144, None),
        ((0.0,  0.000, 1.28), 0.228, 0.152, None),
        ((0.0,  0.002, 1.40), 0.224, 0.140, None),
    ]
    b.add_open_shell_loft(coat_upper, segs=12, thickness=0.015,
                          arc_start=-0.34 * math.pi, arc_end=1.34 * math.pi,
                          mat_idx=MAT_MATTE, color_key="trench_dark",
                          bone_tag="TORSO", part_tag="CLOTH", smooth_faces=True)

    # Flared Knee-Length Trench Coat Skirt (open front walk slit!)
    coat_skirt = [
        ((0.0,  0.012, 0.42), 0.268, 0.184, None),
        ((0.0,  0.009, 0.56), 0.244, 0.168, None),
        ((0.0,  0.006, 0.70), 0.220, 0.154, None),
        ((0.0,  0.004, 0.84), 0.202, 0.142, None),
        ((0.0,  0.002, 0.96), 0.194, 0.136, None),
    ]
    b.add_open_shell_loft(coat_skirt, segs=12, thickness=0.014,
                          arc_start=-0.36 * math.pi, arc_end=1.36 * math.pi,
                          mat_idx=MAT_MATTE, color_key="trench_dark",
                          bone_tag="SKIRT", part_tag="CLOTH", smooth_faces=True)

    # Bold Upturned Storm Collar (iconic silhouette!)
    collar_rings = [
        ((0.0, 0.012, 1.43), 0.150, 0.128, None),
        ((0.0, 0.015, 1.50), 0.166, 0.138, None),
        ((0.0, 0.020, 1.57), 0.182, 0.146, None),
    ]
    b.add_open_shell_loft(collar_rings, segs=10, thickness=0.014,
                          arc_start=-0.28 * math.pi, arc_end=1.28 * math.pi,
                          mat_idx=MAT_MATTE, color_key="trench_lapel",
                          bone_tag="UpperChest", part_tag="CLOTH", smooth_faces=False)

    # Wide Asymmetric Coat Lapels, Shoulder Epaulettes & Double-Breasted Buttons
    for sx in (1.0, -1.0):
        b.add_box((0.098 * sx, -0.142, 1.320), (0.096, 0.024, 0.230),
                  rot=(0.08, 0.0, 0.24 * sx), bevel_width=0.005, bevel_segs=1,
                  taper_bottom=0.62, mat_idx=MAT_MATTE, color_key="trench_lapel",
                  bone_tag="UpperChest", part_tag="CLOTH")
        b.add_box((0.180 * sx, 0.002, 1.442), (0.118, 0.056, 0.018),
                  rot=(0.0, 0.14 * sx, 0.0), bevel_width=0.004, bevel_segs=1,
                  mat_idx=MAT_MATTE, color_key="trench_lapel",
                  bone_tag=f"Shoulder.{ 'L' if sx > 0 else 'R' }", part_tag="CLOTH")
        for bz in (1.21, 1.11, 1.02):
            b.add_cylinder((0.062 * sx, -0.144, bz), 0.011, 0.008, segs=8,
                           rot=(math.pi / 2.0, 0.0, 0.0), bevel_width=0.002,
                           bevel_segs=1, mat_idx=MAT_METAL, color_key="metal_dark",
                           bone_tag="Chest", part_tag="CLOTH")

    # Heavy Mechanic Tool Belt over Trench Coat + 3 Tool Pouches + Hanging Screwdriver
    b.add_cylinder((0.0, 0.002, 0.962), 0.204, 0.058, segs=12, bevel_width=0.005,
                   bevel_segs=1, mat_idx=MAT_MATTE, color_key="belt_leather",
                   bone_tag="Hips", part_tag="CLOTH")
    b.add_box((0.0, -0.150, 0.962), (0.072, 0.024, 0.062), bevel_width=0.005,
              bevel_segs=1, mat_idx=MAT_METAL, color_key="metal_silver",
              bone_tag="Hips", part_tag="CLOTH")
    # Side tool pouches
    for sx in (1.0, -1.0):
        b.add_box((0.198 * sx, -0.025, 0.918), (0.048, 0.095, 0.115),
                  rot=(0.0, 0.08 * sx, 0.0), bevel_width=0.006, bevel_segs=1,
                  mat_idx=MAT_MATTE, color_key="tool_pouch", bone_tag="Hips",
                  part_tag="CLOTH")
        b.add_box((0.206 * sx, -0.025, 0.968), (0.046, 0.098, 0.028),
                  bevel_width=0.004, bevel_segs=1, mat_idx=MAT_MATTE,
                  color_key="belt_leather", bone_tag="Hips", part_tag="CLOTH")
    # Hanging screwdriver handle in left pouch
    b.add_cylinder((0.208, -0.052, 0.992), 0.014, 0.075, segs=8,
                   rot=(0.15, 0.12, 0.0), bevel_width=0.003, bevel_segs=1,
                   mat_idx=MAT_PLASTIC, color_key="beanie_cuff", bone_tag="Hips",
                   part_tag="PROP")

    # --- Prop 1: Rugged Burner Phone attached to Hand.L ---
    hl_h, hl_t = bmap["Hand.L"]
    hl_dir = (hl_t - hl_h).normalized()
    hl_rot = basis_from_dir(hl_dir).to_euler()
    phone_pos = (hl_h + hl_t) * 0.5 + Vector((0.0, -0.052, 0.015))
    b.add_box(phone_pos, (0.022, 0.068, 0.136), rot=hl_rot, bevel_width=0.005,
              bevel_segs=1, mat_idx=MAT_PLASTIC, color_key="phone_body",
              bone_tag="Hand.L", part_tag="PROP")
    b.add_box(phone_pos + Vector((0.0, -0.010, 0.016)), (0.024, 0.052, 0.068),
              rot=hl_rot, bevel_width=0.002, bevel_segs=1, mat_idx=MAT_EMISSION,
              color_key="phone_screen", bone_tag="Hand.L", part_tag="PROP")
    b.add_cylinder(phone_pos + Vector((0.012, 0.022, 0.078)), 0.0055, 0.038,
                   segs=8, rot=hl_rot, bevel_width=0.001, bevel_segs=1,
                   mat_idx=MAT_PLASTIC, color_key="phone_body", bone_tag="Hand.L",
                   part_tag="PROP")

    # --- Prop 2: Stylized Mechanic Wrench + Lit Cigarette attached to Hand.R ---
    hr_h, hr_t = bmap["Hand.R"]
    hr_dir = (hr_t - hr_h).normalized()
    w_rot = (math.pi / 2.0 + 0.25, 0.15, 0.12)
    w_pos = (hr_h + hr_t) * 0.5 + Vector((-0.020, -0.055, -0.015))
    # Wrench shaft
    b.add_box(w_pos, (0.016, 0.010, 0.220), rot=w_rot, bevel_width=0.003,
              bevel_segs=1, mat_idx=MAT_METAL, color_key="metal_silver",
              bone_tag="Hand.R", part_tag="PROP")
    # Open-end wrench jaws at front tip
    jaw_base = w_pos + Vector((-0.015, -0.105, -0.026))
    b.add_box(jaw_base, (0.044, 0.012, 0.032), rot=w_rot, bevel_width=0.003,
              bevel_segs=1, mat_idx=MAT_METAL, color_key="metal_silver",
              bone_tag="Hand.R", part_tag="PROP")
    for jx in (-0.016, 0.016):
        b.add_box(jaw_base + Vector((jx, -0.022, -0.006)), (0.013, 0.012, 0.034),
                  rot=w_rot, bevel_width=0.002, bevel_segs=1, mat_idx=MAT_METAL,
                  color_key="metal_silver", bone_tag="Hand.R", part_tag="PROP")
    # Lit cigarette tucked in Hand.R fingers
    cig_pos = hr_t + Vector((0.010, -0.042, 0.010))
    cig_rot = (math.pi / 2.0 + 0.12, 0.0, 0.30)
    b.add_cylinder(cig_pos, 0.0052, 0.072, segs=8, rot=cig_rot, bevel_width=0.001,
                   bevel_segs=1, mat_idx=MAT_MATTE, color_key="cig_paper",
                   bone_tag="Hand.R", part_tag="PROP")
    b.add_cylinder(cig_pos + Vector((0.006, 0.026, 0.004)), 0.0055, 0.020, segs=8,
                   rot=cig_rot, bevel_width=0.001, bevel_segs=1, mat_idx=MAT_MATTE,
                   color_key="cig_filter", bone_tag="Hand.R", part_tag="PROP")
    b.add_cylinder(cig_pos + Vector((-0.008, -0.036, -0.005)), 0.0055, 0.010, segs=8,
                   rot=cig_rot, bevel_width=0.001, bevel_segs=1, mat_idx=MAT_EMISSION,
                   color_key="ember_glow", bone_tag="Hand.R", part_tag="PROP")

    mesh_obj, bone_tags, part_tags = b.build_mesh_object("NPC_Special_HungMay_Fixer_Mesh", mats)
    ao_stats = bake_vertex_color_ao_gradient(mesh_obj)
    sk_names = add_six_expression_shape_keys(mesh_obj, part_tags)
    skin_mesh_to_armature(mesh_obj, arm_obj, bone_tags, bone_defs)

    out_fbx = os.path.join(CHARS_OUT_DIR, "NPC_Special_HungMay_Fixer.fbx")
    export_fbx_unity(out_fbx, include_anim=False, has_shape_keys=True)
    return inspect_current_scene("NPC_Special_HungMay_Fixer.fbx", out_fbx, ao_stats, sk_names)


# ---------------------------------------------------------------------------
# Character 3: NPC_Special_DonValdoro.fbx (Hero NPC: Don Aurelio Valdoro)
# ---------------------------------------------------------------------------
def build_don_valdoro():
    reset_scene()
    mats = create_standard_materials()
    bone_defs = get_humanoid_bone_defs()
    bmap = {name: (Vector(h), Vector(t)) for name, _, h, t in bone_defs}
    arm_obj = create_armature_from_defs("Armature_Humanoid", bone_defs)

    b = TaggedCharBuilder()
    # Broad-shouldered aristocratic 3-piece suit base
    add_layered_torso_base(b, shirt_key="vest_dark", collar_key="shirt_white",
                           belt_key="belt_leather", buckle_key="gold",
                           chest_scale=1.09)
    add_sculpted_arms_and_hands_v2(b, bone_defs, sleeve_key="suit_charcoal",
                                   cuff_key="shirt_white", skin_key="skin_light",
                                   coat_sleeve=True)
    add_sculpted_legs_and_shoes_v2(b, pants_key="suit_charcoal", cuff_key="suit_charcoal",
                                   shoe_key="vest_dark", accent_key="belt_leather",
                                   sole_key="belt_leather", dress_shoes=True)
    add_sculpted_head_v2(b, skin_key="skin_light", hair_style="valdoro_slick",
                         hair_key="hair_dark", iris_key="eye_iris_dark",
                         add_mustache=True)

    # --- Layered 3-Piece Pinstripe Suit Jacket (Upper + Hip Tails, open front over waistcoat) ---
    suit_upper = [
        ((0.0,  0.004, 0.96), 0.194, 0.134, None),
        ((0.0,  0.002, 1.12), 0.208, 0.144, None),
        ((0.0,  0.000, 1.28), 0.232, 0.152, None),
        ((0.0,  0.002, 1.40), 0.228, 0.140, None),
    ]
    b.add_open_shell_loft(suit_upper, segs=12, thickness=0.015,
                          arc_start=-0.34 * math.pi, arc_end=1.34 * math.pi,
                          mat_idx=MAT_MATTE, color_key="suit_charcoal",
                          bone_tag="TORSO", part_tag="CLOTH", smooth_faces=True)

    suit_skirt = [
        ((0.0, 0.006, 0.74), 0.224, 0.154, None),
        ((0.0, 0.004, 0.85), 0.208, 0.144, None),
        ((0.0, 0.002, 0.96), 0.194, 0.134, None),
    ]
    b.add_open_shell_loft(suit_skirt, segs=12, thickness=0.013,
                          arc_start=-0.36 * math.pi, arc_end=1.36 * math.pi,
                          mat_idx=MAT_MATTE, color_key="suit_charcoal",
                          bone_tag="SKIRT", part_tag="CLOTH", smooth_faces=True)

    # Tailored Suit Jacket Collar
    scol_rings = [
        ((0.0, 0.008, 1.43), 0.126, 0.110, None),
        ((0.0, 0.010, 1.49), 0.132, 0.114, None),
    ]
    b.add_open_shell_loft(scol_rings, segs=10, thickness=0.012,
                          arc_start=-0.26 * math.pi, arc_end=1.26 * math.pi,
                          mat_idx=MAT_MATTE, color_key="suit_charcoal",
                          bone_tag="UpperChest", part_tag="CLOTH")

    # Waistcoat / Vest Front Panel + Gold Buttons + Draped Gold Pocket-Watch Chain
    b.add_box((0.0, -0.134, 1.148), (0.160, 0.024, 0.340), bevel_width=0.005,
              bevel_segs=1, mat_idx=MAT_MATTE, color_key="vest_dark",
              bone_tag="TORSO", part_tag="CLOTH")
    for bz in (1.25, 1.18, 1.11, 1.04):
        b.add_cylinder((0.0, -0.150, bz), 0.0085, 0.007, segs=8,
                       rot=(math.pi / 2.0, 0.0, 0.0), bevel_width=0.001,
                       bevel_segs=1, mat_idx=MAT_METAL, color_key="gold",
                       bone_tag="Chest", part_tag="CLOTH")
    # Draped 7-link gold waistcoat chain
    chain_pts = []
    for i in range(7):
        t = i / 6.0
        wx = 0.008 + t * 0.092
        wz = 1.115 - math.sin(t * math.pi) * 0.048
        wy = -0.152 - math.sin(t * math.pi) * 0.006
        chain_pts.append(((wx, wy, wz), 0.0045, 0.0045))
    b.add_hair_strand(chain_pts, segs=5, mat_idx=MAT_METAL, color_key="gold",
                      bone_tag="Spine", part_tag="CLOTH")

    # Crisp White Dress Shirt V-Front + Spread Collar + Crimson Silk Tie
    b.add_box((0.0, -0.132, 1.385), (0.120, 0.024, 0.135), bevel_width=0.004,
              bevel_segs=1, taper_bottom=0.45, mat_idx=MAT_MATTE,
              color_key="shirt_white", bone_tag="UpperChest", part_tag="CLOTH")
    for sx in (1.0, -1.0):
        b.add_box((0.064 * sx, -0.104, 1.472), (0.068, 0.050, 0.032),
                  rot=(0.14, -0.18 * sx, 0.34 * sx), bevel_width=0.004,
                  bevel_segs=1, mat_idx=MAT_MATTE, color_key="shirt_white",
                  bone_tag="UpperChest", part_tag="CLOTH")
    # Tie knot & blade
    b.add_box((0.0, -0.148, 1.448), (0.028, 0.016, 0.028), bevel_width=0.004,
              bevel_segs=1, taper_bottom=0.70, mat_idx=MAT_MATTE,
              color_key="tie_crimson", bone_tag="UpperChest", part_tag="CLOTH")
    b.add_box((0.0, -0.147, 1.372), (0.032, 0.012, 0.130), bevel_width=0.003,
              bevel_segs=1, taper_top=0.65, mat_idx=MAT_MATTE,
              color_key="tie_crimson", bone_tag="UpperChest", part_tag="CLOTH")

    # Wide Peaked Suit Lapels + Pinstripe Trim + Gold Cufflinks
    for sx in (1.0, -1.0):
        b.add_box((0.102 * sx, -0.145, 1.312), (0.092, 0.024, 0.295),
                  rot=(0.04, 0.0, 0.20 * sx), bevel_width=0.005, bevel_segs=1,
                  taper_bottom=0.52, mat_idx=MAT_MATTE, color_key="suit_charcoal",
                  bone_tag="UpperChest", part_tag="CLOTH")
        for px in (0.148, 0.186):
            b.add_box((px * sx, -0.126, 1.155), (0.007, 0.007, 0.415),
                      bevel_width=0.001, bevel_segs=1, mat_idx=MAT_MATTE,
                      color_key="suit_pinstripe", bone_tag="TORSO", part_tag="CLOTH")
        _, la_t = bmap[f"LowerArm.{ 'L' if sx > 0 else 'R' }"]
        b.add_box(la_t + Vector((0.0, 0.038, 0.016)), (0.014, 0.014, 0.014),
                  bevel_width=0.003, bevel_segs=1, mat_idx=MAT_METAL,
                  color_key="gold", bone_tag=f"LowerArm.{ 'L' if sx > 0 else 'R' }",
                  part_tag="CLOTH")

    # Crimson Pocket Square (unmistakable accent on left chest!)
    b.add_box((0.132, -0.148, 1.298), (0.054, 0.014, 0.018), bevel_width=0.003,
              bevel_segs=1, mat_idx=MAT_MATTE, color_key="suit_pinstripe",
              bone_tag="Chest", part_tag="CLOTH")
    b.add_box((0.132, -0.151, 1.322), (0.044, 0.012, 0.038),
              rot=(0.0, 0.20, 0.0), bevel_width=0.004, bevel_segs=1,
              taper_top=0.35, mat_idx=MAT_MATTE, color_key="pocket_crimson",
              bone_tag="Chest", part_tag="CLOTH")

    # --- Gold Signet Ring on Hand.R ---
    fg1_h, fg1_t = bmap["Fingers1.R"]
    ring_pos = (fg1_h + fg1_t) * 0.5
    b.add_cylinder(ring_pos, 0.016, 0.016, segs=10,
                   rot=basis_from_dir(fg1_t - fg1_h).to_euler(), bevel_width=0.003,
                   bevel_segs=1, mat_idx=MAT_METAL, color_key="gold",
                   bone_tag="Fingers1.R", part_tag="PROP")
    b.add_box(ring_pos + Vector((0.0, -0.015, 0.004)), (0.015, 0.008, 0.017),
              bevel_width=0.002, bevel_segs=1, mat_idx=MAT_METAL,
              color_key="gold", bone_tag="Fingers1.R", part_tag="PROP")

    # --- Thick Lit Cigar in Hand.R ---
    hr_h, hr_t = bmap["Hand.R"]
    cigar_pos = hr_t + Vector((-0.012, -0.052, -0.008))
    cigar_rot = (math.pi / 2.0 + 0.15, 0.0, 0.22)
    b.add_cylinder(cigar_pos, 0.011, 0.118, segs=10, rot=cigar_rot, bevel_width=0.002,
                   bevel_segs=1, mat_idx=MAT_MATTE, color_key="cigar_brown",
                   bone_tag="Hand.R", part_tag="PROP")
    b.add_cylinder(cigar_pos + Vector((0.005, 0.022, 0.004)), 0.0118, 0.015, segs=10,
                   rot=cigar_rot, bevel_width=0.001, bevel_segs=1, mat_idx=MAT_METAL,
                   color_key="gold", bone_tag="Hand.R", part_tag="PROP")
    b.add_cylinder(cigar_pos + Vector((-0.012, -0.057, -0.009)), 0.0112, 0.012, segs=10,
                   rot=cigar_rot, bevel_width=0.002, bevel_segs=1, mat_idx=MAT_EMISSION,
                   color_key="ember_glow", bone_tag="Hand.R", part_tag="PROP")

    mesh_obj, bone_tags, part_tags = b.build_mesh_object("NPC_Special_DonValdoro_Mesh", mats)
    ao_stats = bake_vertex_color_ao_gradient(mesh_obj)
    sk_names = add_six_expression_shape_keys(mesh_obj, part_tags)
    skin_mesh_to_armature(mesh_obj, arm_obj, bone_tags, bone_defs)

    out_fbx = os.path.join(CHARS_OUT_DIR, "NPC_Special_DonValdoro.fbx")
    export_fbx_unity(out_fbx, include_anim=False, has_shape_keys=True)
    return inspect_current_scene("NPC_Special_DonValdoro.fbx", out_fbx, ao_stats, sk_names)


# ---------------------------------------------------------------------------
# Character 4: FPS_Arms.fbx (~1,500 tris + Vertex Color AO + Sockets)
# ---------------------------------------------------------------------------
def get_fps_arm_bone_defs():
    bones = [
        ("Root", None, (0.0, 0.0, 0.0), (0.0, -0.10, 0.0)),
    ]
    for side, sx in (("L", 1.0), ("R", -1.0)):
        sh_h = Vector((0.08 * sx, 0.08, -0.22))
        sh_t = Vector((0.22 * sx, 0.06, -0.22))
        ua_h = sh_t
        ua_t = Vector((0.26 * sx, -0.14, -0.34))
        la_h = ua_t
        la_t = Vector((0.18 * sx, -0.40, -0.26))
        h_h = la_t
        h_dir = (la_t - la_h).normalized()
        h_t = h_h + h_dir * 0.085

        inward = Vector((-sx, 0.0, 0.0))
        up_v = Vector((0.0, 0.0, 1.0))

        th1_h = h_h + h_dir * 0.025 + inward * 0.028 + up_v * 0.010
        th1_t = th1_h + (h_dir * 0.70 + inward * 0.55 + up_v * 0.35).normalized() * 0.036
        th2_t = th1_t + (h_dir * 0.80 + inward * 0.35 + up_v * 0.25).normalized() * 0.030

        ix1_h = h_t + inward * 0.018 + up_v * 0.012
        ix1_t = ix1_h + (h_dir * 0.90 + up_v * 0.10).normalized() * 0.038
        ix2_t = ix1_t + (h_dir * 0.85 - up_v * 0.15).normalized() * 0.030

        fg1_h = h_t - inward * 0.014 - up_v * 0.004
        fg1_t = fg1_h + (h_dir * 0.88 - up_v * 0.10).normalized() * 0.040
        fg2_t = fg1_t + (h_dir * 0.75 - up_v * 0.30).normalized() * 0.032

        bones.extend([
            (f"Shoulder.{side}",  "Root",             tuple(sh_h),  tuple(sh_t)),
            (f"UpperArm.{side}",  f"Shoulder.{side}", tuple(ua_h),  tuple(ua_t)),
            (f"LowerArm.{side}",  f"UpperArm.{side}", tuple(la_h),  tuple(la_t)),
            (f"Hand.{side}",      f"LowerArm.{side}", tuple(h_h),   tuple(h_t)),
            (f"Thumb1.{side}",    f"Hand.{side}",     tuple(th1_h), tuple(th1_t)),
            (f"Thumb2.{side}",    f"Thumb1.{side}",   tuple(th1_t), tuple(th2_t)),
            (f"Index1.{side}",    f"Hand.{side}",     tuple(ix1_h), tuple(ix1_t)),
            (f"Index2.{side}",    f"Index1.{side}",   tuple(ix1_t), tuple(ix2_t)),
            (f"Fingers1.{side}",  f"Hand.{side}",     tuple(fg1_h), tuple(fg1_t)),
            (f"Fingers2.{side}",  f"Fingers1.{side}", tuple(fg1_t), tuple(fg2_t)),
        ])
    return bones


def build_fps_arms_scene():
    reset_scene()
    mats = create_standard_materials()
    bone_defs = get_fps_arm_bone_defs()
    bmap = {name: (Vector(h), Vector(t)) for name, _, h, t in bone_defs}
    arm_obj = create_armature_from_defs("Armature_FPS", bone_defs)

    b = TaggedCharBuilder()
    for side, sx in (("L", 1.0), ("R", -1.0)):
        ua_h, ua_t = bmap[f"UpperArm.{side}"]
        la_h, la_t = bmap[f"LowerArm.{side}"]
        h_h, h_t = bmap[f"Hand.{side}"]

        ua_dir = (ua_t - ua_h).normalized()
        la_dir = (la_t - la_h).normalized()
        rot_ua = basis_from_dir(ua_dir)
        rot_la = basis_from_dir(la_dir)

        ua_len = (ua_t - ua_h).length
        la_len = (la_t - la_h).length
        sleeve_rings = [
            (ua_h + ua_dir * (0.00 * ua_len), 0.072, 0.074, rot_ua),
            (ua_h + ua_dir * (0.45 * ua_len), 0.066, 0.068, rot_ua),
            (ua_h + ua_dir * (0.85 * ua_len), 0.062, 0.064, rot_ua),
            (ua_t,                            0.060, 0.062, rot_la),
            (la_h + la_dir * (0.14 * la_len), 0.058, 0.060, rot_la),
            (la_h + la_dir * (0.55 * la_len), 0.052, 0.054, rot_la),
            (la_h + la_dir * (0.76 * la_len), 0.048, 0.050, rot_la),
        ]
        b.add_loft(sleeve_rings, segs=10, cap_start=True, cap_end=True,
                   mat_idx=MAT_MATTE, color_key="sleeve_hoodie", bone_tag=f"ARM.{side}",
                   part_tag="CLOTH", smooth_faces=True)

        cuff_pos = la_h + la_dir * (0.76 * la_len)
        b.add_cylinder(cuff_pos, 0.050, 0.026, segs=10, rot=rot_la.to_euler(),
                       bevel_width=0.004, bevel_segs=1, mat_idx=MAT_MATTE,
                       color_key="sleeve_cuff", bone_tag=f"LowerArm.{side}", part_tag="CLOTH")

        wrist_rings = [
            (la_h + la_dir * (0.76 * la_len), 0.042, 0.044, rot_la),
            (la_h + la_dir * (0.86 * la_len), 0.039, 0.041, rot_la),
            (la_h + la_dir * (0.93 * la_len), 0.037, 0.039, rot_la),
            (la_t,                            0.036, 0.038, rot_la),
        ]
        b.add_loft(wrist_rings, segs=10, cap_start=True, cap_end=True,
                   mat_idx=MAT_MATTE, color_key="skin_warm", bone_tag=f"ARM.{side}",
                   part_tag="SKIN", smooth_faces=True)

        if side == "L":
            w_pos = la_h + la_dir * (0.88 * la_len)
            b.add_cylinder(w_pos, 0.044, 0.018, segs=10, rot=rot_la.to_euler(),
                           bevel_width=0.003, bevel_segs=1, mat_idx=MAT_PLASTIC,
                           color_key="watch_strap", bone_tag="LowerArm.L", part_tag="PROP")
            b.add_box(w_pos + Vector((0.0, 0.0, 0.042)), (0.028, 0.028, 0.010),
                      bevel_width=0.002, bevel_segs=1, mat_idx=MAT_METAL,
                      color_key="watch_face", bone_tag="LowerArm.L", part_tag="PROP")

        hand_center = (h_h + h_t) * 0.5
        b.add_box(hand_center, (0.034, 0.072, 0.084), rot=rot_la.to_euler(),
                  bevel_width=0.006, bevel_segs=1, mat_idx=MAT_MATTE,
                  color_key="skin_warm", bone_tag=f"HAND.{side}", part_tag="HAND")
        b.add_box(h_t + Vector((0.0, 0.0, 0.014)), (0.016, 0.068, 0.018),
                  rot=rot_la.to_euler(), bevel_width=0.004, bevel_segs=1,
                  mat_idx=MAT_MATTE, color_key="skin_warm", bone_tag=f"Hand.{side}",
                  part_tag="HAND")

        for prefix, wx, wy in (
            ("Thumb",   0.022, 0.024),
            ("Index",   0.020, 0.022),
            ("Fingers", 0.022, 0.052),
        ):
            b1_h, b1_t = bmap[f"{prefix}1.{side}"]
            b2_h, b2_t = bmap[f"{prefix}2.{side}"]
            r1 = basis_from_dir(b1_t - b1_h).to_euler()
            r2 = basis_from_dir(b2_t - b2_h).to_euler()
            b.add_box((b1_h + b1_t) * 0.5, (wx, wy, (b1_t - b1_h).length * 1.15),
                      rot=r1, bevel_width=0.004, bevel_segs=1, mat_idx=MAT_MATTE,
                      color_key="skin_warm", bone_tag=f"{prefix}1.{side}", part_tag="HAND")
            b.add_box((b2_h + b2_t) * 0.5, (wx * 0.90, wy * 0.92, (b2_t - b2_h).length * 1.15),
                      rot=r2, bevel_width=0.004, bevel_segs=1, mat_idx=MAT_MATTE,
                      color_key="skin_warm", bone_tag=f"{prefix}2.{side}", part_tag="HAND")

    mesh_obj, bone_tags, _ = b.build_mesh_object("FPS_Arms_Mesh", mats)
    ao_stats = bake_vertex_color_ao_gradient(mesh_obj, ao_radius=0.16, ao_strength=0.42)

    fps_chain_map = {
        "ARM.L": ["Shoulder.L", "UpperArm.L", "LowerArm.L", "Hand.L"],
        "ARM.R": ["Shoulder.R", "UpperArm.R", "LowerArm.R", "Hand.R"],
        "HAND.L": ["LowerArm.L", "Hand.L", "Thumb1.L", "Thumb2.L", "Index1.L", "Index2.L", "Fingers1.L", "Fingers2.L"],
        "HAND.R": ["LowerArm.R", "Hand.R", "Thumb1.R", "Thumb2.R", "Index1.R", "Index2.R", "Fingers1.R", "Fingers2.R"],
    }
    skin_mesh_to_armature(mesh_obj, arm_obj, bone_tags, bone_defs, chain_map=fps_chain_map)

    def add_bone_socket(socket_name, bone_name, world_pos):
        emp = bpy.data.objects.new(socket_name, None)
        emp.empty_display_type = 'ARROWS'
        emp.empty_display_size = 0.05
        bpy.context.collection.objects.link(emp)
        emp.parent = arm_obj
        emp.parent_type = 'BONE'
        emp.parent_bone = bone_name
        emp.matrix_world = Matrix.Translation(world_pos)
        return emp

    hl_h, hl_t = bmap["Hand.L"]
    hr_h, hr_t = bmap["Hand.R"]
    add_bone_socket("Socket_Phone_L", "Hand.L", (hl_h + hl_t) * 0.5 + Vector((-0.032, 0.0, 0.010)))
    add_bone_socket("Socket_Item_R",  "Hand.R", (hr_h + hr_t) * 0.5 + Vector((0.032, 0.0, 0.010)))

    return arm_obj, mesh_obj, ao_stats


def export_fps_arms():
    _, _, ao_stats = build_fps_arms_scene()
    out_fbx = os.path.join(CHARS_OUT_DIR, "FPS_Arms.fbx")
    export_fbx_unity(out_fbx, include_anim=False, has_shape_keys=False)
    return inspect_current_scene("FPS_Arms.fbx", out_fbx, ao_stats, [])


# ---------------------------------------------------------------------------
# FPS Animations (30 FPS, In-Place, Baked NLA, with Vertex Color AO Arms)
# ---------------------------------------------------------------------------
def smoothstep(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3.0 - 2.0 * t)


def bake_fps_animation(anim_name, frame_end, pose_fn, out_fbx):
    arm_obj, _, ao_stats = build_fps_arms_scene()
    scene = bpy.context.scene
    scene.render.fps = 30
    scene.frame_start = 1
    scene.frame_end = frame_end

    arm_obj.animation_data_create()
    action = bpy.data.actions.new(name=anim_name)
    arm_obj.animation_data.action = action

    for pb in arm_obj.pose.bones:
        pb.rotation_mode = 'XYZ'
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_euler = (0.0, 0.0, 0.0)

    for f in range(1, frame_end + 1):
        scene.frame_set(f)
        for pb in arm_obj.pose.bones:
            pb.location = (0.0, 0.0, 0.0)
            pb.rotation_euler = (0.0, 0.0, 0.0)
        pose_fn(f, arm_obj.pose.bones)
        for pb in arm_obj.pose.bones:
            pb.keyframe_insert(data_path="rotation_euler", frame=f)
            if pb.name == "Root":
                pb.keyframe_insert(data_path="location", frame=f)

    track = arm_obj.animation_data.nla_tracks.new()
    track.name = anim_name
    strip = track.strips.new(anim_name, 1, action)
    strip.frame_start = 1
    strip.frame_end = frame_end
    if hasattr(strip, "action_slot") and hasattr(arm_obj.animation_data, "action_slot"):
        if arm_obj.animation_data.action_slot is not None:
            strip.action_slot = arm_obj.animation_data.action_slot
    arm_obj.animation_data.action = None

    os.makedirs(os.path.dirname(out_fbx), exist_ok=True)
    export_fbx_unity(out_fbx, include_anim=True, has_shape_keys=False)
    return {
        "file": os.path.basename(out_fbx),
        "path": out_fbx,
        "fps": 30,
        "frames": frame_end,
        "nla_strip": strip.name,
        "bones": len(arm_obj.data.bones),
        "vertex_color_ao": ao_stats,
        "size_bytes": os.path.getsize(out_fbx),
    }


def export_anim_phone_raise():
    def pose_fn(f, pb):
        if f <= 9:
            t = (f - 1) / 8.0
            s = smoothstep(t) * 1.12
        elif f == 10:
            s = 1.08
        else:
            t = (f - 10) / 2.0
            s = 1.08 - 0.08 * smoothstep(t)

        ua_pitch = -0.55 + 0.95 * s
        la_pitch = 0.10 + 0.65 * s
        la_yaw = 0.25 * s
        hand_roll = -0.10 + 0.45 * s
        hand_pitch = -0.15 + 0.25 * s

        pb["UpperArm.L"].rotation_euler = (ua_pitch, 0.0, 0.15 * s)
        pb["LowerArm.L"].rotation_euler = (la_pitch, 0.0, la_yaw)
        pb["Hand.L"].rotation_euler = (hand_pitch, hand_roll, 0.10 * s)

        curl = 0.35 + 0.35 * min(1.0, s)
        pb["Thumb1.L"].rotation_euler = (0.25 * curl, 0.30 * curl, 0.0)
        pb["Thumb2.L"].rotation_euler = (0.35 * curl, 0.0, 0.0)
        pb["Index1.L"].rotation_euler = (0.65 * curl, 0.0, 0.0)
        pb["Index2.L"].rotation_euler = (0.75 * curl, 0.0, 0.0)
        pb["Fingers1.L"].rotation_euler = (0.80 * curl, 0.0, 0.0)
        pb["Fingers2.L"].rotation_euler = (0.90 * curl, 0.0, 0.0)

        pb["UpperArm.R"].rotation_euler = (-0.12 * s, 0.0, 0.0)

    out_fbx = os.path.join(ANIMS_OUT_DIR, "FPS_Phone_Raise.fbx")
    return bake_fps_animation("FPS_Phone_Raise", 12, pose_fn, out_fbx)


def export_anim_interact_knock():
    def pose_fn(f, pb):
        if f <= 4:
            raise_env = smoothstep((f - 1) / 3.0)
        elif f <= 19:
            raise_env = 1.0
        else:
            raise_env = 1.0 - smoothstep((f - 19) / 5.0)

        beat = 0.0
        for peak in (6.0, 12.0, 18.0):
            dist = abs(f - peak)
            if dist < 2.5:
                beat = max(beat, math.cos((dist / 2.5) * (math.pi / 2.0)) ** 2)

        windup = 0.0
        for wp in (4.0, 9.0, 15.0):
            dist = abs(f - wp)
            if dist < 2.0:
                windup = max(windup, math.cos((dist / 2.0) * (math.pi / 2.0)) ** 2)

        pb["UpperArm.R"].rotation_euler = (
            0.48 * raise_env + 0.14 * beat - 0.10 * windup,
            0.0,
            -0.18 * raise_env,
        )
        pb["LowerArm.R"].rotation_euler = (
            0.65 * raise_env - 0.38 * beat + 0.24 * windup,
            0.0,
            -0.12 * raise_env,
        )
        pb["Hand.R"].rotation_euler = (
            -0.12 * raise_env + 0.28 * beat - 0.15 * windup,
            -0.30 * raise_env,
            0.0,
        )

        fist = raise_env
        pb["Thumb1.R"].rotation_euler = (0.55 * fist, -0.45 * fist, 0.0)
        pb["Thumb2.R"].rotation_euler = (0.75 * fist, 0.0, 0.0)
        pb["Index1.R"].rotation_euler = (1.35 * fist, 0.0, 0.0)
        pb["Index2.R"].rotation_euler = (1.45 * fist, 0.0, 0.0)
        pb["Fingers1.R"].rotation_euler = (1.40 * fist, 0.0, 0.0)
        pb["Fingers2.R"].rotation_euler = (1.50 * fist, 0.0, 0.0)

        pb["UpperArm.L"].rotation_euler = (-0.06 * raise_env - 0.03 * beat, 0.0, 0.0)

    out_fbx = os.path.join(ANIMS_OUT_DIR, "FPS_Interact_Knock.fbx")
    return bake_fps_animation("FPS_Interact_Knock", 24, pose_fn, out_fbx)


# ---------------------------------------------------------------------------
# Unity FBX Exporter (Preserves Shape Keys + Armature + Vertex Colors!)
# ---------------------------------------------------------------------------
def export_fbx_unity(filepath, include_anim=False, has_shape_keys=False):
    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.object.select_all(action='SELECT')
    # CRITICAL: When Shape Keys are present, use_mesh_modifiers MUST be False
    # so Blender's FBX exporter preserves all Blend Shapes (Armature skinning
    # is still exported natively via vertex groups + armature deform!).
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        object_types={'ARMATURE', 'MESH', 'EMPTY'},
        use_mesh_modifiers=not has_shape_keys,
        mesh_smooth_type='FACE',
        colors_type='SRGB',
        add_leaf_bones=False,
        armature_nodetype='NULL',
        axis_forward='-Z',
        axis_up='Y',
        global_scale=1.0,
        apply_unit_scale=True,
        use_space_transform=True,
        apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=False,
        bake_anim=include_anim,
        bake_anim_use_all_bones=include_anim,
        bake_anim_use_nla_strips=include_anim,
        bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=include_anim,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0,
        path_mode='AUTO',
    )


def inspect_current_scene(label, fbx_path, ao_stats=None, sk_names=None):
    total_tris = 0
    total_vol = 0.0
    meshes = []
    bones = 0
    empties = []
    min_co = Vector((1e9, 1e9, 1e9))
    max_co = Vector((-1e9, -1e9, -1e9))

    for obj in bpy.data.objects:
        if obj.type == 'MESH':
            obj.data.calc_loop_triangles()
            total_tris += len(obj.data.loop_triangles)
            meshes.append(obj.name)
            bm = bmesh.new()
            bm.from_mesh(obj.data)
            bmesh.ops.transform(bm, matrix=obj.matrix_world, verts=bm.verts)
            total_vol += abs(bm.calc_volume(signed=True))
            bm.free()
            for v in obj.data.vertices:
                w = obj.matrix_world @ v.co
                min_co.x = min(min_co.x, w.x)
                min_co.y = min(min_co.y, w.y)
                min_co.z = min(min_co.z, w.z)
                max_co.x = max(max_co.x, w.x)
                max_co.y = max(max_co.y, w.y)
                max_co.z = max(max_co.z, w.z)
        elif obj.type == 'ARMATURE':
            bones += len(obj.data.bones)
        elif obj.type == 'EMPTY':
            empties.append(obj.name)

    dims = max_co - min_co
    bbox_vol = max(dims.x * dims.y * dims.z, 1e-6)
    vol_ratio = total_vol / bbox_vol

    return {
        "file": label,
        "path": fbx_path,
        "tris": total_tris,
        "bones": bones,
        "shape_keys": len(sk_names) - 1 if sk_names else 0,  # excluding Basis
        "shape_key_names": [k for k in (sk_names or []) if k != "Basis"],
        "vertex_color_ao": ao_stats,
        "vol_bbox_ratio": round(vol_ratio, 4),
        "meshes": meshes,
        "empties": empties,
        "bbox_min": [round(min_co.x, 3), round(min_co.y, 3), round(min_co.z, 3)],
        "bbox_max": [round(max_co.x, 3), round(max_co.y, 3), round(max_co.z, 3)],
        "height_m": round(dims.z, 3),
        "size_bytes": os.path.getsize(fbx_path),
    }


def verify_fbx_roundtrip(fbx_path, expected_bones, expected_shape_keys=0):
    """Imports exported FBX into a fresh Blender scene to prove Shape Keys, Armature & Col survive."""
    reset_scene()
    bpy.ops.import_scene.fbx(filepath=fbx_path)
    bones = 0
    sk_list = []
    has_vcol = False
    vcol_non_const = False
    tris = 0
    for obj in bpy.data.objects:
        if obj.type == 'ARMATURE':
            bones += len(obj.data.bones)
        elif obj.type == 'MESH':
            obj.data.calc_loop_triangles()
            tris += len(obj.data.loop_triangles)
            if obj.data.shape_keys:
                sk_list = [k.name for k in obj.data.shape_keys.key_blocks if k.name != "Basis"]
            if obj.data.color_attributes:
                has_vcol = True
                ca = obj.data.color_attributes[0]
                sample = [round(ca.data[i].color[0], 3) for i in range(0, len(ca.data), max(1, len(ca.data) // 64))]
                vcol_non_const = (max(sample) - min(sample)) > 0.02 if sample else False

    ok = (
        bones == expected_bones
        and len(sk_list) == expected_shape_keys
        and has_vcol
        and vcol_non_const
    )
    return {
        "file": os.path.basename(fbx_path),
        "roundtrip_ok": ok,
        "tris": tris,
        "bones": bones,
        "shape_keys": sk_list,
        "has_vcol": has_vcol,
        "vcol_non_const": vcol_non_const,
    }


def main():
    if not os.path.exists(PALETTE_PATH):
        print(f"ERROR: {PALETTE_PATH} does not exist yet!")
        sys.exit(1)

    report = []
    report.append(build_base_npc_v2())
    report.append(build_hung_may_fixer())
    report.append(build_don_valdoro())
    report.append(export_fps_arms())
    report.append(export_anim_phone_raise())
    report.append(export_anim_interact_knock())

    # Roundtrip verification on the 4 character/arms FBXs
    roundtrip = [
        verify_fbx_roundtrip(os.path.join(CHARS_OUT_DIR, "Base_NPC_V2.fbx"), 34, 6),
        verify_fbx_roundtrip(os.path.join(CHARS_OUT_DIR, "NPC_Special_HungMay_Fixer.fbx"), 34, 6),
        verify_fbx_roundtrip(os.path.join(CHARS_OUT_DIR, "NPC_Special_DonValdoro.fbx"), 34, 6),
        verify_fbx_roundtrip(os.path.join(CHARS_OUT_DIR, "FPS_Arms.fbx"), 21, 0),
    ]

    print("\n=== V5 PHASE 2A CHARACTERS & ANIMATIONS BUILD REPORT ===")
    print(json.dumps({"build": report, "roundtrip_verify": roundtrip}, indent=2))

    # Hard assertions on all V5 Art V2 gates
    for r in report[:3]:
        assert r["vol_bbox_ratio"] < 0.60, f"{r['file']} failed Volume/BBox < 0.60 ({r['vol_bbox_ratio']})"
        assert r["bones"] == 34, f"{r['file']} expected 34 bones, got {r['bones']}"
        assert r["shape_keys"] == 6, f"{r['file']} expected 6 shape keys, got {r['shape_keys']}"
    assert 5000 <= report[0]["tris"] <= 7500, f"Base_NPC_V2 tris {report[0]['tris']} out of 5000..7500!"
    assert 6000 <= report[1]["tris"] <= 9000, f"HungMay tris {report[1]['tris']} out of 6000..9000!"
    assert 6000 <= report[2]["tris"] <= 9000, f"DonValdoro tris {report[2]['tris']} out of 6000..9000!"
    for rt in roundtrip:
        assert rt["roundtrip_ok"], f"FBX roundtrip FAILED for {rt['file']}: {rt}"

    print("=== ALL V5 PHASE 2A CHARACTERS + Base_NPC_V2.blend VERIFIED & EXPORTED ===")


if __name__ == "__main__":
    main()
