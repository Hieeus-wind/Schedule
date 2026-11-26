r"""
V5 Phase 2A Test Batch Environment, HouseKit v2, Plants/Tools & Vehicle V2 Builder.

Builds & exports 7 V2 Anti-Boxy ("Got Model") FBXs into Assets/_Project/Art/Models/:
    1. Buildings/HouseKit_v2_OldTown_A.fbx  (3,000 - 12,000 tris, ratio < 0.82)
    2. Buildings/DoorUnit_Wood_A.fbx        (detached door + 1.5m Foyer, ratio < 0.82)
    3. Machines/MCH_Pot_Small.fbx           (400 - 1,800 tris, ratio < 0.82)
    4. Machines/Plant_Verdis_Stages.fbx     (5 growth stages, 3D leaves, wind mask, ratio < 0.60)
    5. Props/Tool_WateringCan_T1.fbx        (300 - 900 tris + Water_Level_Mesh, ratio < 0.82)
    6. Machines/MCH_MixingStation_T2.fbx    (2,000 - 6,000 tris + Mixer_Blade_Pivot + 4 sockets)
    7. Props/VEH_Sedan_A.fbx                (3,000 - 9,000 tris + 4 wheels + Door/Trunk pivots + 5 sockets)

Run via Blender 5.3 headless CLI:
    "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" --background --python Pipeline/blender/build_v5_test_env.py
"""

import math
import os
import sys

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

import blender_common as bc

MODELS_ROOT = os.path.join(bc.REPO_ROOT, "Assets", "_Project", "Art", "Models")


# ---------------------------------------------------------------------------
# Reusable V2 Sculpted Geometry Helpers (Tapered, Chamfered, Curved, 2-seg Bevel)
# ---------------------------------------------------------------------------

def make_v2_box(name, size, location=(0, 0, 0), rotation=(0, 0, 0),
                col=0, row=0, mat_name="MAT_Palette_Matte",
                bevel_width=0.010, bevel_segments=2, trim_region=None, tile_u=1.0):
    """Beveled V2 box with 2-segment soft-box bevel and optional trim sheet UV."""
    obj = bc.make_box(
        name, size=size, location=location, rotation=rotation,
        col=col, row=row, mat_name=mat_name,
        bevel_width=bevel_width, bevel_segments=bevel_segments,
    )
    if trim_region:
        bc.assign_trim_uv(obj, trim_region, mat_name="MAT_Trim_Urban", tile_u=tile_u)
    return obj


def make_tapered_prism(name, bottom_size, top_size, height, location=(0, 0, 0),
                       rotation=(0, 0, 0), top_offset=(0.0, 0.0),
                       col=0, row=0, mat_name="MAT_Palette_Matte",
                       bevel_width=0.012, bevel_segments=2, trim_region=None, tile_u=1.0):
    """Create a tapered 8-vertex frustum/prism centered at Z=0..height (offset by location)."""
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)

    bx, by = bottom_size[0] * 0.5, bottom_size[1] * 0.5
    tx, ty = top_size[0] * 0.5, top_size[1] * 0.5
    ox, oy = top_offset
    hz = height * 0.5

    bm = bmesh.new()
    v0 = bm.verts.new((-bx, -by, -hz))
    v1 = bm.verts.new((bx, -by, -hz))
    v2 = bm.verts.new((bx, by, -hz))
    v3 = bm.verts.new((-bx, by, -hz))
    v4 = bm.verts.new((-tx + ox, -ty + oy, hz))
    v5 = bm.verts.new((tx + ox, -ty + oy, hz))
    v6 = bm.verts.new((tx + ox, ty + oy, hz))
    v7 = bm.verts.new((-tx + ox, ty + oy, hz))

    bm.faces.new((v3, v2, v1, v0))
    bm.faces.new((v4, v5, v6, v7))
    bm.faces.new((v0, v1, v5, v4))
    bm.faces.new((v1, v2, v6, v5))
    bm.faces.new((v2, v3, v7, v6))
    bm.faces.new((v3, v0, v4, v7))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()

    obj.location = location
    obj.rotation_euler = rotation
    if bevel_width and bevel_width > 0:
        bc.apply_bevel_v2(obj, width=bevel_width, segments=bevel_segments)
    else:
        bc.recalc_normals(obj)
        bc.set_flat_shading(obj)

    if trim_region:
        bc.assign_trim_uv(obj, trim_region, mat_name="MAT_Trim_Urban", tile_u=tile_u)
    else:
        bc.assign_palette_uv(obj, col, row, mat_name=mat_name)
    return obj


def make_lathe(name, profile_rz, segments=14, location=(0, 0, 0), rotation=(0, 0, 0),
               col=0, row=0, mat_name="MAT_Palette_Matte",
               cap_bottom=True, cap_top=True, scale_xy=(1.0, 1.0)):
    """Create a revolved (lathe) low-poly mesh from [(radius, z), ...] profile points."""
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)

    bm = bmesh.new()
    rings = []
    sx, sy = scale_xy
    for r, z in profile_rz:
        ring = []
        for i in range(segments):
            ang = 2.0 * math.pi * i / segments
            ring.append(bm.verts.new((r * math.cos(ang) * sx, r * math.sin(ang) * sy, z)))
        rings.append(ring)

    for k in range(len(rings) - 1):
        r0, r1 = rings[k], rings[k + 1]
        for i in range(segments):
            ni = (i + 1) % segments
            bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))

    if cap_bottom and profile_rz[0][0] > 1e-4:
        bm.faces.new(list(reversed(rings[0])))
    if cap_top and profile_rz[-1][0] > 1e-4:
        bm.faces.new(rings[-1])

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()

    obj.location = location
    obj.rotation_euler = rotation
    bc.recalc_normals(obj)
    bc.set_flat_shading(obj)
    bc.assign_palette_uv(obj, col, row, mat_name=mat_name)
    return obj


def make_tube_path(name, points, radius=0.02, segments=8,
                   col=0, row=0, mat_name="MAT_Palette_Metal", cap_ends=True):
    """Sweep a circular cross-section along a 3D polyline."""
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)

    pts = [Vector(p) for p in points]
    bm = bmesh.new()
    rings = []
    for idx, p in enumerate(pts):
        if idx == 0:
            tangent = (pts[1] - pts[0]).normalized()
        elif idx == len(pts) - 1:
            tangent = (pts[-1] - pts[-2]).normalized()
        else:
            t1 = (pts[idx] - pts[idx - 1]).normalized()
            t2 = (pts[idx + 1] - pts[idx]).normalized()
            tangent = (t1 + t2).normalized()
            if tangent.length < 1e-5:
                tangent = t1

        ref = Vector((0, 0, 1)) if abs(tangent.z) < 0.92 else Vector((1, 0, 0))
        binorm = tangent.cross(ref).normalized()
        norm = binorm.cross(tangent).normalized()

        ring = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            offset = (math.cos(ang) * norm + math.sin(ang) * binorm) * radius
            ring.append(bm.verts.new(p + offset))
        rings.append(ring)

    for k in range(len(rings) - 1):
        r0, r1 = rings[k], rings[k + 1]
        for s in range(segments):
            ns = (s + 1) % segments
            bm.faces.new((r0[s], r0[ns], r1[ns], r1[s]))

    if cap_ends:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()

    bc.recalc_normals(obj)
    bc.set_flat_shading(obj)
    bc.assign_palette_uv(obj, col, row, mat_name=mat_name)
    return obj


def make_curved_leaf_3d(name, length=0.18, width=0.065, thickness=0.008,
                        droop=0.04, curl=0.025, origin=(0, 0, 0),
                        yaw_deg=0.0, pitch_deg=30.0, roll_deg=0.0,
                        col=1, row=10, mat_name="MAT_Palette_Matte"):
    """
    Create a true 3D curved low-poly stylized leaf (NO alpha card!).
    Diamond cross-section along 3 length segments (base -> mid1 -> mid2 -> tip).
    """
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)

    bm = bmesh.new()
    # Profile stations along local -Y (forward out of stem)
    # (frac_len, half_width_frac, half_thick_frac, z_curve)
    stations = [
        (0.00, 0.14, 0.70, 0.0),
        (0.32, 0.95, 1.00, curl),
        (0.70, 0.78, 0.65, curl * 0.5 - droop * 0.55),
    ]
    rings = []
    for fl, hw, ht, zc in stations:
        y = -fl * length
        w = hw * (width * 0.5)
        t = ht * (thickness * 0.5)
        # 4-vert diamond cross-section (top, right, bottom, left)
        v_top = bm.verts.new((0.0, y, zc + t))
        v_rgt = bm.verts.new((w, y, zc))
        v_bot = bm.verts.new((0.0, y, zc - t))
        v_lft = bm.verts.new((-w, y, zc))
        rings.append((v_top, v_rgt, v_bot, v_lft))

    # Tip vertex
    v_tip = bm.verts.new((0.0, -length, -droop))
    # Stem base cap
    bm.faces.new((rings[0][0], rings[0][3], rings[0][2], rings[0][1]))

    for k in range(len(rings) - 1):
        r0, r1 = rings[k], rings[k + 1]
        for i in range(4):
            ni = (i + 1) % 4
            bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))

    last = rings[-1]
    for i in range(4):
        ni = (i + 1) % 4
        bm.faces.new((last[i], last[ni], v_tip))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()

    obj.location = origin
    obj.rotation_euler = (
        math.radians(pitch_deg),
        math.radians(roll_deg),
        math.radians(yaw_deg),
    )
    bc.recalc_normals(obj)
    bc.set_flat_shading(obj)
    bc.assign_palette_uv(obj, col, row, mat_name=mat_name)
    return obj


# ---------------------------------------------------------------------------
# 1. HouseKit_v2_OldTown_A.fbx
# ---------------------------------------------------------------------------

def build_housekit_oldtown_a():
    bc.reset_scene()
    parts = []
    glow_parts = []

    # Overall footprint: W = 5.4m (X: -2.7..2.7), D = 4.4m (Y: -2.2..2.2)
    # Pre-cut doorway opening at front center: X in [-0.66, +0.66], Z in [0.0, 2.58]

    # --- Tier 1: Stepped Stone Foundation Plinth (split around doorway) ---
    parts.append(make_v2_box(
        "Plinth_Left", (2.06, 4.54, 0.44), (-1.71, 0.0, 0.22),
        bevel_width=0.015, trim_region="stone_trim", tile_u=2.0
    ))
    parts.append(make_v2_box(
        "Plinth_Right", (2.06, 4.54, 0.44), (1.71, 0.0, 0.22),
        bevel_width=0.015, trim_region="stone_trim", tile_u=2.0
    ))
    # Rear plinth connecting behind doorway foyer
    parts.append(make_v2_box(
        "Plinth_Rear", (1.36, 2.60, 0.44), (0.0, 0.96, 0.22),
        bevel_width=0.012, trim_region="stone_trim", tile_u=1.0
    ))

    # --- Tier 1: Ground Floor Masonry (split around 1.32m x 2.58m doorway cutout) ---
    # Left wing
    parts.append(make_v2_box(
        "Wall_1F_Left", (2.02, 4.40, 2.96), (-1.67, 0.0, 1.92),
        bevel_width=0.014, trim_region="brick", tile_u=2.0
    ))
    # Right wing
    parts.append(make_v2_box(
        "Wall_1F_Right", (2.02, 4.40, 2.96), (1.67, 0.0, 1.92),
        bevel_width=0.014, trim_region="brick", tile_u=2.0
    ))
    # Header above doorway cutout (Z = 2.58 .. 3.40)
    parts.append(make_v2_box(
        "Wall_1F_DoorHeader", (1.34, 4.40, 0.82), (0.0, 0.0, 2.99),
        bevel_width=0.012, trim_region="brick", tile_u=1.0
    ))
    # Rear wall behind foyer space (Y = +0.50 .. +2.20, leaves 1.7m deep open recess for Foyer!)
    parts.append(make_v2_box(
        "Wall_1F_BackBehindFoyer", (1.34, 1.80, 2.14), (0.0, 1.30, 1.51),
        bevel_width=0.012, trim_region="brick", tile_u=1.0
    ))

    # --- Tier 1: Second Floor Tapered Body (subtle Old Town setback) ---
    parts.append(make_tapered_prism(
        "Wall_2F_Body", (5.36, 4.38), (5.16, 4.22), 3.10, (0.0, 0.0, 4.95),
        bevel_width=0.015, trim_region="brick", tile_u=3.0
    ))

    # --- Tier 1: Pitched Gable Roof + Wide Eaves Overhang ---
    # Build sculpted dual-slope roof with fascia boards
    roof_len_x = 6.08
    slope_len = 2.95
    roof_angle = math.radians(34.0)
    # Front roof slope
    parts.append(make_v2_box(
        "Roof_Slope_Front", (roof_len_x, slope_len, 0.16),
        (0.0, -1.16, 7.36), rotation=(roof_angle, 0.0, 0.0),
        col=14, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.014
    ))
    # Rear roof slope
    parts.append(make_v2_box(
        "Roof_Slope_Rear", (roof_len_x, slope_len, 0.16),
        (0.0, 1.16, 7.36), rotation=(-roof_angle, 0.0, 0.0),
        col=14, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.014
    ))
    # Roof ridge cap
    parts.append(make_v2_box(
        "Roof_Ridge", (roof_len_x + 0.08, 0.26, 0.18), (0.0, 0.0, 8.20),
        col=13, row=0, mat_name="MAT_Palette_Metal", bevel_width=0.012
    ))
    # Gable triangles (left & right end walls under roof)
    for sx_sign, tag in ((-1, "L"), (1, "R")):
        parts.append(make_tapered_prism(
            f"Gable_{tag}", (0.28, 4.20), (0.28, 0.20), 1.68,
            (sx_sign * 2.48, 0.0, 7.30), bevel_width=0.012,
            trim_region="brick", tile_u=2.0
        ))

    # --- Tier 1: Tall Sculpted Brick Chimney + Terracotta Flue Pots ---
    parts.append(make_tapered_prism(
        "Chimney_Stack", (0.76, 0.72), (0.64, 0.62), 2.05, (1.72, 0.72, 8.25),
        bevel_width=0.012, trim_region="brick", tile_u=1.0
    ))
    parts.append(make_v2_box(
        "Chimney_Crown", (0.80, 0.78, 0.14), (1.72, 0.72, 9.30),
        bevel_width=0.012, trim_region="stone_trim", tile_u=1.0
    ))
    for cx_off in (-0.16, 0.16):
        parts.append(bc.make_cone(
            f"Chimney_Pot_{cx_off:.2f}", radius1=0.11, radius2=0.085, depth=0.34,
            vertices=10, location=(1.72 + cx_off, 0.72, 9.52),
            col=2, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.006, bevel_segments=2
        ))

    # --- Tier 2: Architectural Cornice Bands & Corner Quoins ---
    parts.append(make_v2_box(
        "Cornice_Mid", (5.64, 4.66, 0.22), (0.0, 0.0, 3.44),
        bevel_width=0.012, trim_region="cornice", tile_u=4.0
    ))
    parts.append(make_v2_box(
        "Cornice_Top", (5.56, 4.58, 0.24), (0.0, 0.0, 6.50),
        bevel_width=0.012, trim_region="cornice", tile_u=4.0
    ))
    # Corner stone quoins on front 1F & 2F corners
    for cx in (-2.68, 2.68):
        for idx_q in range(6):
            qz = 0.85 + idx_q * 0.92
            qw = 0.28 if idx_q % 2 == 0 else 0.18
            parts.append(make_v2_box(
                f"Quoin_{cx:.1f}_{idx_q}", (qw, 0.20, 0.36),
                (cx, -2.20, qz), bevel_width=0.008, bevel_segments=2,
                trim_region="stone_trim", tile_u=0.5
            ))

    # --- Tier 2: Doorway Surround, Canopy Awning & Entry Steps ---
    parts.append(make_v2_box(
        "Door_Canopy", (1.84, 0.92, 0.12), (0.0, -2.58, 2.74),
        rotation=(math.radians(10.0), 0.0, 0.0),
        col=14, row=0, mat_name="MAT_Palette_Metal", bevel_width=0.010
    ))
    for bx in (-0.78, 0.78):
        parts.append(make_v2_box(
            f"Canopy_Bracket_{bx:.1f}", (0.08, 0.72, 0.10), (bx, -2.50, 2.48),
            rotation=(math.radians(32.0), 0.0, 0.0),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
        ))
    # Entry stone doorstep outside doorway
    parts.append(make_v2_box(
        "Entry_Step", (1.62, 0.56, 0.14), (0.0, -2.44, 0.07),
        bevel_width=0.010, trim_region="stone_trim", tile_u=1.0
    ))

    # --- Tier 2: 2F Cantilevered Old-Town Balcony & Wrought-Iron Railing ---
    parts.append(make_v2_box(
        "Balcony_Slab", (2.60, 0.96, 0.16), (0.0, -2.56, 3.54),
        bevel_width=0.012, trim_region="stone_trim", tile_u=2.0
    ))
    for bx in (-1.05, 0.0, 1.05):
        parts.append(make_tapered_prism(
            f"Balcony_Corbel_{bx:.1f}", (0.16, 0.24), (0.20, 0.72), 0.34,
            (bx, -2.42, 3.30), top_offset=(0.0, -0.18),
            bevel_width=0.008, trim_region="stone_trim", tile_u=0.5
        ))
    # Wrought-iron top & bottom rails
    parts.append(make_v2_box(
        "Rail_Front_Top", (2.52, 0.05, 0.05), (0.0, -3.00, 4.52),
        col=7, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))
    parts.append(make_v2_box(
        "Rail_Front_Bot", (2.52, 0.04, 0.04), (0.0, -3.00, 3.72),
        col=7, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
    ))
    for side_x in (-1.24, 1.24):
        parts.append(make_v2_box(
            f"Rail_Side_Top_{side_x:.1f}", (0.05, 0.90, 0.05), (side_x, -2.56, 4.52),
            col=7, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
        ))
        parts.append(make_v2_box(
            f"Rail_Post_{side_x:.1f}", (0.07, 0.07, 0.94), (side_x, -3.00, 4.08),
            col=7, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
        ))
    # Vertical iron pickets
    for i in range(11):
        px = -1.04 + i * 0.208
        parts.append(bc.make_cylinder(
            f"Rail_Picket_{i}", radius=0.014, depth=0.80, vertices=6,
            location=(px, -3.00, 4.12), col=7, row=4,
            mat_name="MAT_Palette_Metal", bevel_width=0.0
        ))

    # --- Tier 2: Framed Windows (2 on 1F, 2 tall on 2F, 1 front dormer) ---
    def add_window(wx, wy, wz, ww, wh, shutters=True, label="Win"):
        # Frame header & sill
        parts.append(make_v2_box(
            f"{label}_Sill", (ww + 0.22, 0.24, 0.10), (wx, wy - 0.06, wz - wh * 0.5 - 0.05),
            bevel_width=0.008, trim_region="stone_trim", tile_u=1.0
        ))
        parts.append(make_v2_box(
            f"{label}_Lintel", (ww + 0.24, 0.20, 0.14), (wx, wy - 0.04, wz + wh * 0.5 + 0.07),
            bevel_width=0.008, trim_region="stone_trim", tile_u=1.0
        ))
        # Outer frame stiles
        for sx_s in (-1, 1):
            parts.append(make_v2_box(
                f"{label}_Stile_{sx_s}", (0.09, 0.14, wh), (wx + sx_s * (ww * 0.5), wy - 0.02, wz),
                bevel_width=0.006, trim_region="door_trim", tile_u=0.5
            ))
        # Center cross mullions
        parts.append(make_v2_box(
            f"{label}_MulV", (0.045, 0.07, wh - 0.04), (wx, wy - 0.03, wz),
            col=14, row=11, mat_name="MAT_Palette_Matte", bevel_width=0.004
        ))
        parts.append(make_v2_box(
            f"{label}_MulH", (ww - 0.04, 0.07, 0.045), (wx, wy - 0.03, wz + 0.06),
            col=14, row=11, mat_name="MAT_Palette_Matte", bevel_width=0.004
        ))
        # Glowing interior window pane
        glow_parts.append(make_v2_box(
            f"{label}_Glow", (ww - 0.08, 0.04, wh - 0.08), (wx, wy + 0.02, wz),
            col=1, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0
        ))
        if shutters:
            for sx_s in (-1, 1):
                parts.append(make_v2_box(
                    f"{label}_Shutter_{sx_s}", (ww * 0.42, 0.05, wh - 0.04),
                    (wx + sx_s * (ww * 0.74), wy - 0.05, wz),
                    bevel_width=0.006, trim_region="door_trim", tile_u=0.5
                ))

    add_window(-1.72, -2.20, 1.85, 0.92, 1.24, shutters=True, label="Win_1F_L")
    add_window(1.72, -2.20, 1.85, 0.92, 1.24, shutters=True, label="Win_1F_R")
    add_window(-1.58, -2.18, 4.95, 0.92, 1.48, shutters=True, label="Win_2F_L")
    add_window(0.0, -2.18, 4.86, 1.18, 1.92, shutters=False, label="Win_2F_Balc")
    add_window(1.58, -2.18, 4.95, 0.92, 1.48, shutters=True, label="Win_2F_R")

    # Roof front dormer window
    parts.append(make_v2_box(
        "Dormer_Box", (1.28, 1.05, 1.02), (-1.15, -1.48, 7.28),
        bevel_width=0.010, trim_region="wood", tile_u=1.0
    ))
    parts.append(make_tapered_prism(
        "Dormer_Roof", (1.48, 1.24), (0.18, 1.20), 0.46, (-1.15, -1.52, 8.00),
        col=14, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.010
    ))
    add_window(-1.15, -2.00, 7.28, 0.78, 0.76, shutters=False, label="Win_Dormer")

    # --- Tier 3: Micro Details (AC Unit, Rainwater Downspout, Lantern, Sign) ---
    # Wall-mounted AC outdoor unit on front-left below 2F window
    parts.append(make_v2_box(
        "AC_Unit_Body", (0.76, 0.34, 0.54), (-2.08, -2.38, 3.04),
        bevel_width=0.010, trim_region="vents", tile_u=1.0
    ))
    parts.append(bc.make_cylinder(
        "AC_Fan_Ring", radius=0.19, depth=0.06, vertices=12,
        location=(-2.18, -2.55, 3.04), rotation=(math.radians(90), 0, 0),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005, bevel_segments=2
    ))
    for bx in (-2.34, -1.82):
        parts.append(make_v2_box(
            f"AC_Bracket_{bx:.2f}", (0.05, 0.36, 0.05), (bx, -2.36, 2.74),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
        ))
    # Copper AC conduit pipe
    parts.append(make_tube_path(
        "AC_Pipe", [(-1.70, -2.32, 2.95), (-1.58, -2.32, 2.95), (-1.58, -2.22, 3.22)],
        radius=0.022, segments=6, col=13, row=4, mat_name="MAT_Palette_Metal"
    ))

    # Rainwater downspout along right-front corner
    parts.append(make_tube_path(
        "Downspout_Pipe",
        [(2.76, -2.28, 6.45), (2.76, -2.28, 0.35), (2.76, -2.42, 0.14)],
        radius=0.045, segments=8, col=5, row=4, mat_name="MAT_Palette_Metal"
    ))
    for cz in (1.2, 3.2, 5.2):
        parts.append(bc.make_cylinder(
            f"Pipe_Collar_{cz:.1f}", radius=0.062, depth=0.06, vertices=8,
            location=(2.76, -2.28, cz), col=6, row=4,
            mat_name="MAT_Palette_Metal", bevel_width=0.0
        ))

    # Vintage street sign plaque
    parts.append(make_v2_box(
        "Street_Sign_Plaque", (0.58, 0.04, 0.24), (-2.18, -2.23, 2.66),
        bevel_width=0.005, trim_region="sign_plate", tile_u=1.0
    ))

    # Join main architecture + keep Window_Glow_Mesh separate for night emissive toggle
    main_obj = bc.join_objects(parts, "HouseKit_v2_OldTown_A", origin_world=(0.0, 0.0, 0.0))
    glow_obj = bc.join_objects(glow_parts, "Window_Glow_Mesh", origin_world=(0.0, 0.0, 0.0))
    bc.create_empty("DoorUnit_Mount", location=(0.0, -2.20, 0.0))

    bc.bake_scene_vertex_colors()
    info = bc.inspect_scene("HouseKit_v2_OldTown_A")
    vol, bvol, ratio = bc.compute_volume_bbox_ratio()
    print(f"  [V2 Ratio] HouseKit_v2_OldTown_A: vol={vol} / bbox={bvol} -> ratio={ratio}")

    out_path = os.path.join(MODELS_ROOT, "Buildings", "HouseKit_v2_OldTown_A.fbx")
    bc.export_fbx_unity(out_path)
    return {"name": "HouseKit_v2_OldTown_A", "path": out_path, "tris": info["total_tris"], "ratio": ratio}


# ---------------------------------------------------------------------------
# 2. DoorUnit_Wood_A.fbx (Detached Knockable DoorUnit + 1.5m Dark Foyer)
# ---------------------------------------------------------------------------

def build_door_unit_wood_a():
    bc.reset_scene()

    # Door opening: W = 1.32m, H = 2.58m. Front face sits at Y = 0.0 (facing -Y).
    # Keep movable parts as top-level objects (level-1 children in Unity prefab) for Blender 5.3 FBX!

    # --- 1. Door_Frame (Jambs, Lintel, Threshold, Doorbell, Doormat, Porch Light) ---
    frame_parts = []
    # Left & right sculpted jambs
    for sx in (-0.57, 0.57):
        frame_parts.append(make_v2_box(
            f"Jamb_{sx:.2f}", (0.16, 0.24, 2.56), (sx, 0.04, 1.28),
            bevel_width=0.008, trim_region="door_trim", tile_u=1.0
        ))
    # Mid transom bar (between door top at 2.18m and transom glow at 2.22..2.50m)
    frame_parts.append(make_v2_box(
        "Transom_Bar", (1.30, 0.24, 0.08), (0.0, 0.04, 2.20),
        bevel_width=0.008, trim_region="door_trim", tile_u=1.0
    ))
    # Heavy sculpted header cornice
    frame_parts.append(make_v2_box(
        "Header_Cornice", (1.44, 0.30, 0.14), (0.0, 0.02, 2.58),
        bevel_width=0.010, trim_region="cornice", tile_u=1.5
    ))
    # Threshold plate
    frame_parts.append(make_v2_box(
        "Threshold", (1.28, 0.28, 0.03), (0.0, 0.02, 0.015),
        col=4, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
    ))
    # Doorbell plate & glowing button on right jamb
    frame_parts.append(make_v2_box(
        "Doorbell_Plate", (0.06, 0.02, 0.11), (0.58, -0.09, 1.28),
        col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
    ))
    frame_parts.append(bc.make_cylinder(
        "Doorbell_Btn", radius=0.014, depth=0.018, vertices=8,
        location=(0.58, -0.105, 1.28), rotation=(math.radians(90), 0, 0),
        col=1, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0
    ))
    # Doormat in front of door
    frame_parts.append(make_v2_box(
        "Doormat", (0.86, 0.48, 0.022), (0.0, -0.44, 0.011),
        col=4, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.005
    ))
    # Porch lantern bracket above lintel
    frame_parts.append(make_v2_box(
        "PorchLight_Base", (0.12, 0.08, 0.16), (0.0, -0.14, 2.74),
        col=7, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))
    frame_parts.append(make_tapered_prism(
        "PorchLight_Hood", (0.24, 0.24), (0.10, 0.10), 0.12, (0.0, -0.24, 2.80),
        col=7, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))
    door_frame = bc.join_objects(frame_parts, "Door_Frame", origin_world=(0.0, 0.0, 0.0))

    # --- 2. Door_Pivot (Origin at left hinge (-0.48, -0.02, 0.0) for 0->85 deg swing!) ---
    door_parts = []
    # Main hardwood leaf (0.96m wide x 2.14m tall x 0.06m thick)
    door_parts.append(make_v2_box(
        "Door_Leaf", (0.96, 0.055, 2.14), (0.0, 0.0, 1.10),
        bevel_width=0.007, trim_region="wood", tile_u=1.0
    ))
    # 4 raised stylized molding panels
    for px in (-0.22, 0.22):
        for pz, ph in ((0.64, 0.62), (1.58, 0.72)):
            door_parts.append(make_v2_box(
                f"Panel_{px:.2f}_{pz:.2f}", (0.32, 0.072, ph), (px, 0.0, pz),
                col=5, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.006
            ))
    # Brass kickplate at bottom
    door_parts.append(make_v2_box(
        "Kickplate", (0.90, 0.068, 0.18), (0.0, 0.0, 0.14),
        col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
    ))
    # Brass lever handle & lock escutcheon on right side (X = +0.38)
    door_parts.append(make_v2_box(
        "Handle_Plate", (0.055, 0.085, 0.20), (0.39, 0.0, 1.02),
        col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
    ))
    for side_y in (-0.075, 0.075):
        door_parts.append(make_v2_box(
            f"Handle_Lever_{side_y:.2f}", (0.13, 0.025, 0.028), (0.34, side_y, 1.04),
            col=8, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
        ))
    # Peephole bezel frame at Z = 1.55m
    door_parts.append(make_v2_box(
        "Peephole_Bezel", (0.18, 0.076, 0.10), (0.0, 0.0, 1.55),
        col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))
    door_pivot = bc.join_objects(door_parts, "Door_Pivot", origin_world=(-0.48, -0.02, 0.0))

    # --- 3. Peephole_Slide (Movable sliding hatch at Z = 1.55m!) ---
    peep_parts = [
        make_v2_box(
            "Peep_Plate", (0.14, 0.016, 0.068), (0.0, -0.048, 1.55),
            col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
        ),
        make_v2_box(
            "Peep_Grip", (0.024, 0.028, 0.048), (0.045, -0.062, 1.55),
            col=8, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
        ),
    ]
    peep_slide = bc.join_objects(peep_parts, "Peephole_Slide", origin_world=(0.0, -0.048, 1.55))

    # --- 4. Door_Number_Plate ---
    num_plate = make_v2_box(
        "Door_Number_Plate", (0.20, 0.022, 0.11), (0.0, -0.042, 1.88),
        bevel_width=0.004, trim_region="sign_plate", tile_u=1.0
    )
    bc.set_origin(num_plate, (0.0, -0.042, 1.88))

    # --- 5. Window_Glow_Mesh (Transom window + porch bulb glow) ---
    glow_parts = [
        make_v2_box(
            "Transom_Glow", (0.98, 0.04, 0.24), (0.0, 0.04, 2.38),
            col=1, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0
        ),
        bc.make_cylinder(
            "Porch_Bulb", radius=0.05, depth=0.10, vertices=8,
            location=(0.0, -0.24, 2.70), col=0, row=6,
            mat_name="MAT_Emission_Glow", bevel_width=0.0
        ),
    ]
    win_glow = bc.join_objects(glow_parts, "Window_Glow_Mesh", origin_world=(0.0, 0.0, 0.0))

    # --- 6. Mandatory 1.5m Deep Dark Foyer Box behind door (open front at Y = +0.08) ---
    foyer_parts = [
        # Floor
        make_v2_box("Foyer_Floor", (1.26, 1.50, 0.06), (0.0, 0.83, 0.03),
                    col=9, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.004),
        # Ceiling
        make_v2_box("Foyer_Ceil", (1.26, 1.50, 0.06), (0.0, 0.83, 2.55),
                    col=9, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.004),
        # Back wall
        make_v2_box("Foyer_Back", (1.26, 0.06, 2.58), (0.0, 1.55, 1.29),
                    col=9, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.004),
        # Left wall
        make_v2_box("Foyer_Left", (0.06, 1.50, 2.58), (-0.60, 0.83, 1.29),
                    col=9, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.004),
        # Right wall
        make_v2_box("Foyer_Right", (0.06, 1.50, 2.58), (0.60, 0.83, 1.29),
                    col=9, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.004),
    ]
    foyer = bc.join_objects(foyer_parts, "Foyer", origin_world=(0.0, 0.0, 0.0))

    # --- 7. Mandatory Sockets/Anchors ---
    bc.create_empty("Doorstep_Anchor", location=(0.0, -0.65, 0.0))
    bc.create_empty("Player_Knock_Anchor", location=(0.0, -1.05, 0.0))
    bc.create_empty("DropBox_Mount", location=(0.76, -0.10, 0.95))

    bc.bake_scene_vertex_colors()
    info = bc.inspect_scene("DoorUnit_Wood_A")
    vol, bvol, ratio = bc.compute_volume_bbox_ratio()
    print(f"  [V2 Ratio] DoorUnit_Wood_A: vol={vol} / bbox={bvol} -> ratio={ratio}")

    out_path = os.path.join(MODELS_ROOT, "Buildings", "DoorUnit_Wood_A.fbx")
    bc.export_fbx_unity(out_path)
    return {"name": "DoorUnit_Wood_A", "path": out_path, "tris": info["total_tris"], "ratio": ratio}


# ---------------------------------------------------------------------------
# 3. MCH_Pot_Small.fbx
# ---------------------------------------------------------------------------

def build_mch_pot_small():
    bc.reset_scene()

    # Tapered stylized terracotta pot with rolled rim, ribbed mid-band, saucer & 3 feet
    pot_profile = [
        (0.115, 0.025),  # base
        (0.125, 0.045),
        (0.145, 0.120),
        (0.152, 0.130),  # decorative mid rib
        (0.150, 0.142),
        (0.168, 0.245),
        (0.188, 0.258),  # thick rolled collar lip
        (0.192, 0.290),
        (0.182, 0.305),
        (0.162, 0.305),  # inner lip
        (0.154, 0.250),  # inner wall down to soil
    ]
    pot_parts = [
        make_lathe("Pot_Shell", pot_profile, segments=16, col=6, row=1, mat_name="MAT_Palette_Matte",
                   cap_bottom=True, cap_top=False),
    ]
    # Drainage saucer underneath
    saucer_profile = [
        (0.138, 0.000),
        (0.158, 0.008),
        (0.166, 0.036),
        (0.156, 0.040),
        (0.146, 0.016),
    ]
    pot_parts.append(
        make_lathe("Pot_Saucer", saucer_profile, segments=16, col=7, row=1, mat_name="MAT_Palette_Matte",
                   cap_bottom=True, cap_top=True)
    )
    # 3 small ceramic feet lifting pot off saucer
    for i in range(3):
        ang = math.radians(i * 120.0 + 30.0)
        pot_parts.append(make_v2_box(
            f"Pot_Foot_{i}", (0.04, 0.04, 0.026),
            (math.cos(ang) * 0.10, math.sin(ang) * 0.10, 0.022),
            rotation=(0, 0, ang), col=8, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.004
        ))

    pot_obj = bc.join_objects(pot_parts, "MCH_Pot_Small", origin_world=(0.0, 0.0, 0.0))

    # Separate moisture-reactive curved soil mound
    soil_profile = [
        (0.156, 0.245),
        (0.135, 0.264),
        (0.080, 0.278),
        (0.012, 0.284),
    ]
    soil_obj = make_lathe(
        "Soil_Mesh", soil_profile, segments=14, col=11, row=10,
        mat_name="MAT_Palette_Matte", cap_bottom=True, cap_top=True
    )
    bc.set_origin(soil_obj, (0.0, 0.0, 0.0))

    bc.create_empty("Plant_Socket", location=(0.0, 0.0, 0.28))
    bc.create_empty("Water_Target_Anchor", location=(0.0, 0.0, 0.31))

    bc.bake_scene_vertex_colors()
    info = bc.inspect_scene("MCH_Pot_Small")
    vol, bvol, ratio = bc.compute_volume_bbox_ratio()
    print(f"  [V2 Ratio] MCH_Pot_Small: vol={vol} / bbox={bvol} -> ratio={ratio}")

    out_path = os.path.join(MODELS_ROOT, "Machines", "MCH_Pot_Small.fbx")
    bc.export_fbx_unity(out_path)
    return {"name": "MCH_Pot_Small", "path": out_path, "tris": info["total_tris"], "ratio": ratio}


# ---------------------------------------------------------------------------
# 4. Plant_Verdis_Stages.fbx (4 Growth Stages + Wilted, 3D Curved Leaves, Wind Mask)
# ---------------------------------------------------------------------------

def build_plant_verdis_stages():
    bc.reset_scene()

    def build_stage(stage_name, height, stem_r, tiers, bud_count=0, wilted=False):
        parts = []
        # Gently curved organic main stem
        lean_x = 0.035 if wilted else 0.012
        lean_y = -0.055 if wilted else -0.008
        stem_pts = [
            (0.0, 0.0, 0.0),
            (0.0, 0.0, height * 0.16),
            (lean_x * 0.4, lean_y * 0.4, height * 0.45),
            (lean_x * 0.9, lean_y * 0.8, height * 0.75),
            (lean_x * 1.4, lean_y * 1.3, height * (0.86 if wilted else 1.0)),
        ]
        stem_col = 12 if wilted else 4
        parts.append(make_tube_path(
            f"{stage_name}_Stem", stem_pts, radius=stem_r, segments=6,
            col=stem_col, row=10, mat_name="MAT_Palette_Matte"
        ))

        for t_idx, (z_frac, n_leaves, l_len, l_wid, pitch_deg, droop) in enumerate(tiers):
            z_pos = height * z_frac
            cx = lean_x * z_frac
            cy = lean_y * z_frac
            angle_offset = t_idx * 42.0
            for i in range(n_leaves):
                yaw = angle_offset + (360.0 / n_leaves) * i
                col_leaf = (13 if (i % 2 == 0) else 15) if wilted else (0 if t_idx >= len(tiers) - 1 else (1 if i % 2 == 0 else 2))
                parts.append(make_curved_leaf_3d(
                    f"{stage_name}_L_{t_idx}_{i}",
                    length=l_len, width=l_wid, thickness=0.009,
                    droop=droop, curl=(0.008 if wilted else 0.022),
                    origin=(cx, cy, z_pos),
                    yaw_deg=yaw, pitch_deg=pitch_deg, roll_deg=(8.0 if i % 2 == 0 else -8.0),
                    col=col_leaf, row=10, mat_name="MAT_Palette_Matte"
                ))

        # Fictional luminous Verdis top crystal-buds for Mature stage
        if bud_count > 0:
            for b in range(bud_count):
                ang = math.radians(b * (360.0 / bud_count))
                rad = 0.045 if b > 0 else 0.0
                bz = height * (0.96 if b == 0 else 0.80)
                parts.append(bc.make_cone(
                    f"{stage_name}_Bud_{b}", radius1=0.028, radius2=0.006, depth=0.075,
                    vertices=6,
                    location=(lean_x + math.cos(ang) * rad, lean_y + math.sin(ang) * rad, bz),
                    rotation=(math.radians(14 if b > 0 else 0), 0, ang),
                    col=6, row=10, mat_name="MAT_Palette_Matte", bevel_width=0.0
                ))

        stage_obj = bc.join_objects(parts, stage_name, origin_world=(0.0, 0.0, 0.0))
        bc.bake_vertex_color_ao_gradient(stage_obj, wind_mask=True)
        return stage_obj

    # Stage0_Seedling
    s0 = build_stage("Stage0_Seedling", height=0.14, stem_r=0.008, tiers=[
        (0.55, 2, 0.075, 0.038, 18.0, 0.015),
        (0.95, 2, 0.065, 0.032, 28.0, 0.010),
    ])
    # Stage1_Sprout
    s1 = build_stage("Stage1_Sprout", height=0.28, stem_r=0.011, tiers=[
        (0.40, 3, 0.125, 0.054, 15.0, 0.025),
        (0.72, 3, 0.115, 0.050, 24.0, 0.020),
        (0.96, 2, 0.085, 0.038, 36.0, 0.012),
    ])
    # Stage2_Vegetative
    s2 = build_stage("Stage2_Vegetative", height=0.48, stem_r=0.015, tiers=[
        (0.32, 4, 0.19, 0.072, 10.0, 0.042),
        (0.60, 4, 0.175, 0.068, 20.0, 0.035),
        (0.84, 4, 0.145, 0.056, 30.0, 0.024),
        (0.98, 2, 0.10, 0.042, 42.0, 0.015),
    ])
    # Stage3_Mature
    s3 = build_stage("Stage3_Mature", height=0.68, stem_r=0.019, tiers=[
        (0.26, 5, 0.24, 0.088, 6.0, 0.058),
        (0.50, 5, 0.23, 0.084, 16.0, 0.048),
        (0.72, 5, 0.19, 0.072, 26.0, 0.036),
        (0.90, 4, 0.14, 0.055, 36.0, 0.022),
    ], bud_count=5)
    # Stage_Wilted
    sw = build_stage("Stage_Wilted", height=0.42, stem_r=0.014, tiers=[
        (0.35, 4, 0.17, 0.058, -28.0, 0.095),
        (0.65, 4, 0.15, 0.052, -36.0, 0.105),
        (0.88, 3, 0.12, 0.044, -44.0, 0.090),
    ], wilted=True)

    info = bc.inspect_scene("Plant_Verdis_Stages")
    vol, bvol, ratio = bc.compute_volume_bbox_ratio()
    # Also report per-stage ratios
    for st in (s0, s1, s2, s3, sw):
        _, _, sr = bc.compute_volume_bbox_ratio([st])
        print(f"    - {st.name}: {bc.count_tris(st)} tris, ratio={sr}")
    print(f"  [V2 Ratio] Plant_Verdis_Stages combined: vol={vol} / bbox={bvol} -> ratio={ratio}")

    out_path = os.path.join(MODELS_ROOT, "Machines", "Plant_Verdis_Stages.fbx")
    bc.export_fbx_unity(out_path)
    return {"name": "Plant_Verdis_Stages", "path": out_path, "tris": info["total_tris"], "ratio": ratio}


# ---------------------------------------------------------------------------
# 5. Tool_WateringCan_T1.fbx
# ---------------------------------------------------------------------------

def build_tool_watering_can_t1():
    bc.reset_scene()

    parts = []
    # Tapered oval/cylindrical watering can body with rolled base & splash guard
    body_profile = [
        (0.115, 0.000),
        (0.122, 0.012),  # rolled foot ring
        (0.116, 0.020),
        (0.106, 0.135),
        (0.098, 0.245),  # tapered waist -> shoulder
        (0.106, 0.256),  # top rim lip
        (0.096, 0.258),
        (0.090, 0.170),  # inner wall cavity
    ]
    parts.append(make_lathe(
        "Can_Body", body_profile, segments=12, scale_xy=(0.86, 1.06),
        col=2, row=3, mat_name="MAT_Palette_Metal", cap_bottom=True, cap_top=False
    ))
    # Front half splash-guard lid
    parts.append(make_v2_box(
        "Splash_Guard", (0.165, 0.11, 0.012), (0.0, -0.055, 0.254),
        col=3, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.004
    ))

    # Long tapered angled spout extending toward -Y (forward)
    spout_pts = [
        (0.0, -0.088, 0.065),
        (0.0, -0.195, 0.150),
        (0.0, -0.305, 0.245),
    ]
    parts.append(make_tube_path(
        "Spout_Tube", spout_pts, radius=0.020, segments=8,
        col=2, row=3, mat_name="MAT_Palette_Metal"
    ))
    # Spout reinforcement strut
    parts.append(make_tube_path(
        "Spout_Strut", [(0.0, -0.100, 0.215), (0.0, -0.235, 0.195)],
        radius=0.007, segments=6, col=4, row=4, mat_name="MAT_Palette_Metal"
    ))
    # Flared brass rose head at tip of spout
    parts.append(bc.make_cone(
        "Rose_Head", radius1=0.022, radius2=0.054, depth=0.062, vertices=10,
        location=(0.0, -0.326, 0.264), rotation=(math.radians(50.0), 0.0, 0.0),
        col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=2
    ))

    # Curved ergonomic rear + top carry handle
    handle_pts = [
        (0.0, -0.075, 0.256),
        (0.0, -0.020, 0.338),
        (0.0, 0.085, 0.342),
        (0.0, 0.185, 0.275),
        (0.0, 0.205, 0.165),
        (0.0, 0.165, 0.075),
        (0.0, 0.112, 0.052),
    ]
    parts.append(make_tube_path(
        "Handle_Loop", handle_pts, radius=0.011, segments=6,
        col=4, row=4, mat_name="MAT_Palette_Metal"
    ))

    can_obj = bc.join_objects(parts, "Tool_WateringCan_T1", origin_world=(0.0, 0.0, 0.0))

    # Separate internal Water_Level_Mesh inside the can (scaled/moved by Unity script)
    water_mesh = bc.make_cylinder(
        "Water_Level_Mesh", radius=0.082, depth=0.014, vertices=10,
        location=(0.0, 0.01, 0.215), col=1, row=14,
        mat_name="MAT_Palette_Plastic", bevel_width=0.0
    )
    water_mesh.scale = (0.86, 1.04, 1.0)
    bc.set_origin(water_mesh, (0.0, 0.01, 0.215))

    bc.create_empty("Grip_Anchor", location=(0.0, 0.195, 0.185))
    bc.create_empty("Spout_Tip_Anchor", location=(0.0, -0.355, 0.285))

    bc.bake_scene_vertex_colors()
    info = bc.inspect_scene("Tool_WateringCan_T1")
    vol, bvol, ratio = bc.compute_volume_bbox_ratio()
    print(f"  [V2 Ratio] Tool_WateringCan_T1: vol={vol} / bbox={bvol} -> ratio={ratio}")

    out_path = os.path.join(MODELS_ROOT, "Props", "Tool_WateringCan_T1.fbx")
    bc.export_fbx_unity(out_path)
    return {"name": "Tool_WateringCan_T1", "path": out_path, "tris": info["total_tris"], "ratio": ratio}


# ---------------------------------------------------------------------------
# 6. MCH_MixingStation_T2.fbx
# ---------------------------------------------------------------------------

def build_mch_mixing_station_t2():
    bc.reset_scene()

    parts = []

    # --- Tier 1: Tapered Heavy Industrial A-Frame Chassis ---
    # 4 splayed tubular/beveled legs with rubber feet
    leg_corners = [(-0.48, -0.38), (0.48, -0.38), (0.48, 0.38), (-0.48, 0.38)]
    for i, (lx, ly) in enumerate(leg_corners):
        # Rubber foot pad
        parts.append(bc.make_cylinder(
            f"Foot_{i}", radius=0.055, depth=0.04, vertices=10,
            location=(lx, ly, 0.02), col=8, row=0,
            mat_name="MAT_Palette_Plastic", bevel_width=0.005, bevel_segments=2
        ))
        # Tapered leg leaning slightly inward toward deck at Z = 0.78
        top_x = lx * 0.84
        top_y = ly * 0.84
        parts.append(make_tube_path(
            f"Leg_{i}", [(lx, ly, 0.03), (top_x, top_y, 0.78)],
            radius=0.034, segments=8, col=5, row=4, mat_name="MAT_Palette_Metal"
        ))

    # Lower cross-braces & hazard-striped catch tray
    parts.append(make_v2_box(
        "Lower_Tray", (0.86, 0.66, 0.05), (0.0, 0.0, 0.24),
        bevel_width=0.008, trim_region="hazard", tile_u=2.0
    ))
    # Upper work deck (tapered chamfered steel table)
    parts.append(make_tapered_prism(
        "Upper_Deck", (0.94, 0.74), (0.88, 0.68), 0.09, (0.0, 0.0, 0.80),
        bevel_width=0.010, trim_region="metal_rivet", tile_u=2.0
    ))

    # --- Tier 1: Cylindrical Stainless Mixing Vat + Bolted Flanges ---
    vat_profile = [
        (0.24, 0.84),
        (0.29, 0.89),
        (0.31, 0.96),
        (0.31, 1.32),
        (0.34, 1.35),  # bolted flange ring
        (0.34, 1.39),
        (0.30, 1.40),
        (0.27, 1.39),  # inner vat cavity
        (0.27, 0.92),
    ]
    parts.append(make_lathe(
        "Mixing_Vat", vat_profile, segments=18, col=1, row=4,
        mat_name="MAT_Palette_Metal", cap_bottom=True, cap_top=False
    ))
    # Flange bolts around rim
    for i in range(8):
        ang = math.radians(i * 45.0)
        parts.append(bc.make_cylinder(
            f"Flange_Bolt_{i}", radius=0.015, depth=0.035, vertices=6,
            location=(math.cos(ang) * 0.322, math.sin(ang) * 0.322, 1.40),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0
        ))

    # --- Tier 2: Flared Conical Feed Hopper + Support Arch ---
    hopper_profile = [
        (0.11, 1.42),
        (0.13, 1.48),
        (0.24, 1.72),
        (0.26, 1.75),  # rolled hopper lip
        (0.24, 1.76),
        (0.10, 1.46),
    ]
    parts.append(make_lathe(
        "Feed_Hopper", hopper_profile, segments=16, location=(-0.14, 0.04, 0.0),
        col=2, row=4, mat_name="MAT_Palette_Metal", cap_bottom=False, cap_top=False
    ))
    # Hopper steel support arch
    parts.append(make_tube_path(
        "Hopper_Arch",
        [(-0.36, 0.04, 0.84), (-0.36, 0.04, 1.58), (-0.28, 0.04, 1.62)],
        radius=0.022, segments=8, col=5, row=4, mat_name="MAT_Palette_Metal"
    ))

    # --- Tier 2: Side Drive Motor with Cooling Fins + Belt Guard ---
    parts.append(bc.make_cylinder(
        "Motor_Housing", radius=0.125, depth=0.28, vertices=14,
        location=(0.36, 0.10, 1.06), rotation=(0, math.radians(90), 0),
        col=13, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.008, bevel_segments=2
    ))
    for f_idx in range(5):
        parts.append(bc.make_cylinder(
            f"Motor_Fin_{f_idx}", radius=0.142, depth=0.016, vertices=14,
            location=(0.27 + f_idx * 0.044, 0.10, 1.06), rotation=(0, math.radians(90), 0),
            col=14, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.0
        ))
    # Front Discharge Chute
    parts.append(make_tapered_prism(
        "Discharge_Chute", (0.20, 0.24), (0.14, 0.16), 0.26, (0.0, -0.34, 0.72),
        rotation=(math.radians(38.0), 0.0, 0.0),
        col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
    ))

    # --- Tier 3: Curved Industrial Pipes, Pressure Gauge & Angled Control Panel ---
    parts.append(make_tube_path(
        "Side_Pipe_L",
        [(-0.29, -0.05, 1.18), (-0.44, -0.05, 1.18), (-0.44, 0.22, 1.18), (-0.44, 0.22, 0.84)],
        radius=0.024, segments=8, col=13, row=4, mat_name="MAT_Palette_Metal"
    ))
    # Pressure Gauge on riser
    parts.append(make_tube_path(
        "Gauge_Stem", [(-0.29, -0.14, 1.24), (-0.38, -0.22, 1.38)],
        radius=0.012, segments=6, col=9, row=4, mat_name="MAT_Palette_Metal"
    ))
    parts.append(bc.make_cylinder(
        "Gauge_Body", radius=0.068, depth=0.042, vertices=12,
        location=(-0.40, -0.24, 1.42), rotation=(math.radians(78), 0, math.radians(-22)),
        col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005, bevel_segments=2
    ))
    parts.append(bc.make_cylinder(
        "Gauge_Face", radius=0.056, depth=0.008, vertices=12,
        location=(-0.408, -0.262, 1.424), rotation=(math.radians(78), 0, math.radians(-22)),
        col=0, row=15, mat_name="MAT_Palette_Plastic", bevel_width=0.0
    ))

    # Angled Control Panel mounted on front-right
    parts.append(make_tube_path(
        "Panel_Arm", [(0.34, -0.26, 0.82), (0.44, -0.34, 1.12)],
        radius=0.020, segments=6, col=6, row=4, mat_name="MAT_Palette_Metal"
    ))
    parts.append(make_v2_box(
        "Control_Box", (0.28, 0.14, 0.24), (0.45, -0.36, 1.20),
        rotation=(math.radians(-22.0), 0.0, math.radians(-14.0)),
        col=14, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.008
    ))
    # Tactile buttons & glowing LED on control box
    for b_idx, (bx_off, bcol, brow, bmat) in enumerate([
        (-0.07, 10, 5, "MAT_Palette_Plastic"),  # green start
        (0.00, 0, 5, "MAT_Palette_Plastic"),    # yellow mode
        (0.07, 6, 5, "MAT_Palette_Plastic"),    # red stop
    ]):
        parts.append(bc.make_cylinder(
            f"Ctrl_Btn_{b_idx}", radius=0.018, depth=0.022, vertices=8,
            location=(0.45 + bx_off, -0.43, 1.18), rotation=(math.radians(68), 0, 0),
            col=bcol, row=brow, mat_name=bmat, bevel_width=0.003, bevel_segments=2
        ))
    parts.append(make_v2_box(
        "Ctrl_Screen_Glow", (0.18, 0.016, 0.07), (0.45, -0.415, 1.27),
        rotation=(math.radians(-22.0), 0.0, math.radians(-14.0)),
        col=8, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0
    ))
    # Rear power junction box
    parts.append(make_v2_box(
        "Power_Box", (0.18, 0.10, 0.20), (0.0, 0.40, 0.56),
        col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.007
    ))

    chassis = bc.join_objects(parts, "MCH_MixingStation_T2", origin_world=(0.0, 0.0, 0.0))

    # --- Level-1 Movable Sub-mesh: Mixer_Blade_Pivot ---
    blade_parts = [
        bc.make_cylinder(
            "Mixer_Shaft", radius=0.026, depth=0.52, vertices=10,
            location=(0.0, 0.0, 1.16), col=0, row=4,
            mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=2
        ),
        bc.make_cylinder(
            "Mixer_Hub", radius=0.055, depth=0.07, vertices=10,
            location=(0.0, 0.0, 1.06), col=3, row=4,
            mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=2
        ),
    ]
    for i in range(3):
        ang = math.radians(i * 120.0)
        bx = math.cos(ang) * 0.135
        by = math.sin(ang) * 0.135
        blade_parts.append(make_v2_box(
            f"Mixer_Blade_{i}", (0.19, 0.024, 0.09), (bx, by, 1.06),
            rotation=(math.radians(26.0), 0.0, ang),
            col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
        ))
    blade_pivot = bc.join_objects(blade_parts, "Mixer_Blade_Pivot", origin_world=(0.0, 0.0, 1.06))

    # --- 4 Mandatory Empties ---
    bc.create_empty("Input_Socket_01", location=(-0.14, 0.04, 1.78))
    bc.create_empty("Output_Socket_01", location=(0.0, -0.44, 0.62))
    bc.create_empty("Worker_Stand_Anchor", location=(0.0, -0.95, 0.0))
    bc.create_empty("Power_Socket", location=(0.0, 0.46, 0.56))

    bc.bake_scene_vertex_colors()
    info = bc.inspect_scene("MCH_MixingStation_T2")
    vol, bvol, ratio = bc.compute_volume_bbox_ratio()
    print(f"  [V2 Ratio] MCH_MixingStation_T2: vol={vol} / bbox={bvol} -> ratio={ratio}")

    out_path = os.path.join(MODELS_ROOT, "Machines", "MCH_MixingStation_T2.fbx")
    bc.export_fbx_unity(out_path)
    return {"name": "MCH_MixingStation_T2", "path": out_path, "tris": info["total_tris"], "ratio": ratio}


# ---------------------------------------------------------------------------
# 7. VEH_Sedan_A.fbx (Schedule I Stylized Low-Poly Sedan)
# ---------------------------------------------------------------------------

def build_veh_sedan_a():
    bc.reset_scene()

    # Orientation: Facing -Y Forward, +Z Up.
    # Left (Driver side) = +X, Right (Passenger side) = -X.
    # Length: 4.36m (Y: -2.18..+2.18), Width: 1.82m (X: -0.91..+0.91), Height: 1.46m (Z: 0..1.46)
    body_col, body_row = 13, 3   # Stylized industrial blue-teal paint
    trim_col, trim_row = 7, 0    # Charcoal trim
    glass_col, glass_row = 15, 3 # Dark tinted cabin glass

    parts = []

    # --- Tier 1: Sculpted Lower Chassis & Rocker Floorpan (ground clearance Z=0.22) ---
    parts.append(make_tapered_prism(
        "Underbody_Floor", (1.46, 3.60), (1.64, 3.86), 0.16, (0.0, 0.0, 0.30),
        col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.015
    ))

    # --- Tier 1: Sloped Front Hood & Fenders (Y = -2.12 .. -0.62) ---
    parts.append(make_tapered_prism(
        "Front_Hood_Main", (1.72, 1.48), (1.58, 1.38), 0.44, (0.0, -1.36, 0.62),
        top_offset=(0.0, 0.08), col=body_col, row=body_row,
        mat_name="MAT_Palette_Plastic", bevel_width=0.024
    ))
    # Subtle raised hood power bulge
    parts.append(make_tapered_prism(
        "Hood_Bulge", (0.96, 1.24), (0.78, 1.12), 0.07, (0.0, -1.30, 0.86),
        col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.014
    ))

    # --- Tier 1: Mid Cabin Body (Right side + Rear Left quarter + Cabin tub, leaving Driver Door cutout at +X) ---
    # Right side lower body (-X, passenger side)
    parts.append(make_tapered_prism(
        "Side_Right_Body", (0.28, 1.92), (0.22, 1.88), 0.56, (-0.75, 0.16, 0.66),
        col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.018
    ))
    # Left side rear door & quarter panel (+X, behind driver door Y = +0.44..+1.34)
    parts.append(make_tapered_prism(
        "Side_Left_RearBody", (0.28, 0.96), (0.22, 0.92), 0.56, (0.75, 0.88, 0.66),
        col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.018
    ))
    # Driver rocker sill beneath Door_Driver_Pivot
    parts.append(make_v2_box(
        "Driver_Rocker_Sill", (0.22, 1.06, 0.14), (0.78, -0.06, 0.36),
        col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic", bevel_width=0.012
    ))

    # --- Tier 1: Rear Quarter Fenders & Trunk Bay Tub (Y = +1.18 .. +2.10) ---
    for sx in (-0.72, 0.72):
        parts.append(make_tapered_prism(
            f"Rear_Fender_{sx:.1f}", (0.34, 0.98), (0.26, 0.90), 0.54, (sx, 1.62, 0.67),
            col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.020
        ))
    # Rear lower trunk lip & interior trunk floor
    parts.append(make_v2_box(
        "Trunk_Floor", (1.28, 0.88, 0.10), (0.0, 1.64, 0.44),
        col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008
    ))
    parts.append(make_v2_box(
        "Rear_Fascia", (1.66, 0.14, 0.44), (0.0, 2.06, 0.62),
        col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.018
    ))

    # --- Tier 1: Tapered Greenhouse Cabin Roof, Pillars & Windshield ---
    parts.append(make_tapered_prism(
        "Roof_Cap", (1.38, 1.56), (1.24, 1.38), 0.11, (0.0, 0.24, 1.40),
        col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.020
    ))
    # A-pillars (raked windshield posts)
    for sx in (-1, 1):
        parts.append(make_tube_path(
            f"Pillar_A_{sx}", [(sx * 0.72, -0.66, 0.88), (sx * 0.61, -0.34, 1.38)],
            radius=0.036, segments=6, col=body_col, row=body_row, mat_name="MAT_Palette_Plastic"
        ))
        parts.append(make_tube_path(
            f"Pillar_B_{sx}", [(sx * 0.72, 0.34, 0.88), (sx * 0.63, 0.34, 1.38)],
            radius=0.036, segments=6, col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic"
        ))
        parts.append(make_tube_path(
            f"Pillar_C_{sx}", [(sx * 0.72, 1.32, 0.90), (sx * 0.61, 0.92, 1.38)],
            radius=0.044, segments=6, col=body_col, row=body_row, mat_name="MAT_Palette_Plastic"
        ))
    # Front windshield & rear window glass
    parts.append(make_v2_box(
        "Windshield_Glass", (1.26, 0.04, 0.58), (0.0, -0.50, 1.13),
        rotation=(math.radians(-34.0), 0.0, 0.0),
        col=glass_col, row=glass_row, mat_name="MAT_Palette_Plastic", bevel_width=0.006
    ))
    parts.append(make_v2_box(
        "Rear_Glass", (1.24, 0.04, 0.60), (0.0, 1.12, 1.14),
        rotation=(math.radians(38.0), 0.0, 0.0),
        col=glass_col, row=glass_row, mat_name="MAT_Palette_Plastic", bevel_width=0.006
    ))
    # Right side cabin glass + Rear-left cabin glass (driver window is on Door_Driver_Pivot!)
    parts.append(make_v2_box(
        "Side_Glass_R", (0.04, 1.48, 0.44), (-0.68, 0.30, 1.13),
        rotation=(0.0, math.radians(-11.0), 0.0),
        col=glass_col, row=glass_row, mat_name="MAT_Palette_Plastic", bevel_width=0.005
    ))
    parts.append(make_v2_box(
        "Side_Glass_RL", (0.04, 0.64, 0.44), (0.68, 0.72, 1.13),
        rotation=(0.0, math.radians(11.0), 0.0),
        col=glass_col, row=glass_row, mat_name="MAT_Palette_Plastic", bevel_width=0.005
    ))

    # --- Tier 2: Cabin Interior (Dashboard, Steering Wheel, 4 Seats) ---
    parts.append(make_v2_box(
        "Dashboard", (1.36, 0.34, 0.24), (0.0, -0.56, 0.76),
        col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.012
    ))
    # Steering wheel on driver (+X) side
    parts.append(bc.make_cylinder(
        "Steering_Column", radius=0.032, depth=0.22, vertices=8,
        location=(0.40, -0.42, 0.82), rotation=(math.radians(68), 0, 0),
        col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0
    ))
    parts.append(bc.make_cylinder(
        "Steering_Wheel", radius=0.16, depth=0.035, vertices=12,
        location=(0.40, -0.32, 0.86), rotation=(math.radians(68), 0, 0),
        col=8, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.006, bevel_segments=2
    ))
    # 4 stylized bucket seats
    for s_idx, (sx, sy) in enumerate([(0.40, -0.06), (-0.40, -0.06), (0.40, 0.68), (-0.40, 0.68)]):
        parts.append(make_v2_box(
            f"Seat_Base_{s_idx}", (0.44, 0.44, 0.12), (sx, sy, 0.44),
            col=6, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.014
        ))
        parts.append(make_v2_box(
            f"Seat_Back_{s_idx}", (0.42, 0.12, 0.48), (sx, sy + 0.18, 0.70),
            rotation=(math.radians(-12.0), 0.0, 0.0),
            col=6, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.014
        ))

    # --- Tier 2: Sculpted Front & Rear Bumpers, Grille, Fender Flares ---
    parts.append(make_tapered_prism(
        "Front_Bumper", (1.82, 0.28), (1.76, 0.22), 0.24, (0.0, -2.10, 0.36),
        col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic", bevel_width=0.016
    ))
    parts.append(make_tapered_prism(
        "Rear_Bumper", (1.80, 0.28), (1.74, 0.22), 0.24, (0.0, 2.10, 0.36),
        col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic", bevel_width=0.016
    ))
    # Chrome front grille + slats
    parts.append(make_v2_box(
        "Front_Grille_Frame", (0.94, 0.08, 0.22), (0.0, -2.10, 0.62),
        col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
    ))
    for gz in (0.57, 0.62, 0.67):
        parts.append(make_v2_box(
            f"Grille_Bar_{gz:.2f}", (0.86, 0.09, 0.018), (0.0, -2.12, gz),
            col=8, row=0, mat_name="MAT_Palette_Metal", bevel_width=0.003
        ))
    # Wheel arch fender flares
    for sx in (-0.86, 0.86):
        for wy in (-1.32, 1.30):
            parts.append(make_v2_box(
                f"Fender_Flare_{sx:.1f}_{wy:.1f}", (0.12, 0.76, 0.08), (sx, wy, 0.74),
                col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic", bevel_width=0.008
            ))

    # --- Tier 3: Headlights, Taillights, Mirrors, License Plates, Exhaust ---
    for sx in (-0.64, 0.64):
        # Headlights (emissive warm white)
        parts.append(make_v2_box(
            f"Headlight_{sx:.1f}", (0.30, 0.08, 0.16), (sx, -2.09, 0.64),
            col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.008
        ))
        # Amber turn signals
        parts.append(make_v2_box(
            f"TurnSig_{sx:.1f}", (0.10, 0.08, 0.10), (sx * 1.24, -2.07, 0.62),
            col=2, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.005
        ))
        # Red taillights
        parts.append(make_v2_box(
            f"Taillight_{sx:.1f}", (0.36, 0.08, 0.14), (sx, 2.11, 0.72),
            col=4, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.008
        ))
    # Right side mirror (driver mirror is on Door_Driver_Pivot!)
    parts.append(make_v2_box(
        "Mirror_R_Stalk", (0.12, 0.04, 0.04), (-0.84, -0.44, 0.94),
        col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic", bevel_width=0.004
    ))
    parts.append(make_v2_box(
        "Mirror_R_Housing", (0.14, 0.09, 0.10), (-0.94, -0.43, 0.96),
        col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.008
    ))
    # Front & rear license plates
    parts.append(make_v2_box(
        "Plate_Front", (0.34, 0.02, 0.14), (0.0, -2.24, 0.36),
        col=0, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.003
    ))
    parts.append(make_v2_box(
        "Plate_Rear", (0.34, 0.02, 0.14), (0.0, 2.14, 0.56),
        col=0, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.003
    ))
    # Chrome exhaust pipe
    parts.append(bc.make_cylinder(
        "Exhaust_Pipe", radius=0.036, depth=0.22, vertices=8,
        location=(-0.54, 2.18, 0.24), rotation=(math.radians(90), 0, 0),
        col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=2
    ))

    chassis = bc.join_objects(parts, "VEH_Sedan_A", origin_world=(0.0, 0.0, 0.0))

    # --- Level-1 Movable Sub-meshes: 4 Separate Wheels (Wheel_FL/FR/RL/RR) ---
    def build_wheel(wname, wx, wy):
        wz = 0.34
        wparts = []
        # Beveled tire cylinder (axle along X)
        tire_prof = [
            (0.21, -0.115),
            (0.32, -0.115),
            (0.34, -0.085),
            (0.34, 0.085),
            (0.32, 0.115),
            (0.21, 0.115),
        ]
        wparts.append(make_lathe(
            f"{wname}_Tire", tire_prof, segments=16,
            location=(wx, wy, wz), rotation=(0.0, math.radians(90.0), 0.0),
            col=8, row=0, mat_name="MAT_Palette_Matte", cap_bottom=True, cap_top=True
        ))
        # Recessed alloy rim & hubcap
        wparts.append(bc.make_cylinder(
            f"{wname}_Rim", radius=0.215, depth=0.18, vertices=14,
            location=(wx, wy, wz), rotation=(0.0, math.radians(90.0), 0.0),
            col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=2
        ))
        # 5 stylized alloy spokes on outer face
        out_x = wx + (0.095 if wx > 0 else -0.095)
        for sp in range(5):
            ang = math.radians(sp * 72.0)
            wparts.append(make_v2_box(
                f"{wname}_Spoke_{sp}", (0.03, 0.038, 0.18),
                (out_x, wy + math.sin(ang) * 0.09, wz + math.cos(ang) * 0.09),
                rotation=(ang, 0.0, 0.0), col=0, row=4,
                mat_name="MAT_Palette_Metal", bevel_width=0.003, bevel_segments=1
            ))
        return bc.join_objects(wparts, wname, origin_world=(wx, wy, wz))

    build_wheel("Wheel_FL", 0.82, -1.32)
    build_wheel("Wheel_FR", -0.82, -1.32)
    build_wheel("Wheel_RL", 0.82, 1.30)
    build_wheel("Wheel_RR", -0.82, 1.30)

    # --- Level-1 Movable Sub-mesh: Door_Driver_Pivot (Left / +X side, hinge at front edge) ---
    dd_parts = [
        make_v2_box(
            "Driver_Door_Lower", (0.14, 0.98, 0.50), (0.80, -0.07, 0.68),
            col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.014
        ),
        make_v2_box(
            "Driver_Door_Glass", (0.04, 0.84, 0.42), (0.71, -0.04, 1.13),
            rotation=(0.0, math.radians(11.0), 0.0),
            col=glass_col, row=glass_row, mat_name="MAT_Palette_Plastic", bevel_width=0.005
        ),
        make_v2_box(
            "Driver_Door_Handle", (0.05, 0.16, 0.038), (0.88, 0.24, 0.82),
            col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
        ),
        # Driver side mirror attached to driver door
        make_v2_box(
            "Mirror_L_Stalk", (0.12, 0.04, 0.04), (0.86, -0.44, 0.94),
            col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic", bevel_width=0.004
        ),
        make_v2_box(
            "Mirror_L_Housing", (0.14, 0.09, 0.10), (0.96, -0.43, 0.96),
            col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.008
        ),
    ]
    bc.join_objects(dd_parts, "Door_Driver_Pivot", origin_world=(0.84, -0.56, 0.68))

    # --- Level-1 Movable Sub-mesh: Trunk_Pivot (hinge at front edge of rear deck) ---
    trunk_parts = [
        make_tapered_prism(
            "Trunk_Lid", (1.28, 0.72), (1.18, 0.64), 0.10, (0.0, 1.72, 0.92),
            col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.014
        ),
        # Subtle ducktail spoiler lip
        make_v2_box(
            "Trunk_Spoiler", (1.24, 0.12, 0.06), (0.0, 2.04, 0.98),
            col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic", bevel_width=0.008
        ),
    ]
    bc.join_objects(trunk_parts, "Trunk_Pivot", origin_world=(0.0, 1.38, 0.94))

    # --- 5 Mandatory Empties ---
    bc.create_empty("Socket_Seat_Driver", location=(0.40, -0.08, 0.56))
    bc.create_empty("Socket_Seat_01", location=(-0.40, -0.08, 0.56))
    bc.create_empty("Socket_Seat_02", location=(0.40, 0.68, 0.56))
    bc.create_empty("Socket_Seat_03", location=(-0.40, 0.68, 0.56))
    bc.create_empty("Trunk_Storage_Anchor", location=(0.0, 1.72, 0.62))

    bc.bake_scene_vertex_colors()
    info = bc.inspect_scene("VEH_Sedan_A")
    vol, bvol, ratio = bc.compute_volume_bbox_ratio()
    print(f"  [V2 Ratio] VEH_Sedan_A: vol={vol} / bbox={bvol} -> ratio={ratio}")

    out_path = os.path.join(MODELS_ROOT, "Props", "VEH_Sedan_A.fbx")
    bc.export_fbx_unity(out_path)
    return {"name": "VEH_Sedan_A", "path": out_path, "tris": info["total_tris"], "ratio": ratio}


def main():
    results = [
        build_housekit_oldtown_a(),
        build_door_unit_wood_a(),
        build_mch_pot_small(),
        build_plant_verdis_stages(),
        build_tool_watering_can_t1(),
        build_mch_mixing_station_t2(),
        build_veh_sedan_a(),
    ]
    print("\n=== V5 PHASE 2A ENV/PROPS/VEHICLES BUILD SUMMARY ===")
    for r in results:
        print(f"  {r['name']:28s} | tris={r['tris']:6d} | ratio={r['ratio']:.4f} | {r['path']}")


if __name__ == "__main__":
    main()
