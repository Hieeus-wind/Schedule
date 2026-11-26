r"""
V5 Phase 2B Vehicle V2 Builder — Exports ALL 22 V4.1 Vehicles into Assets/_Project/Art/Models/Vehicles/.

All 22 Vehicles meet V5 Art V2 Anti-Boxy Standards:
    - Polycount: 3,000 - 9,000 tris
    - Vol/BBox ratio: < 0.82
    - Orientation: -Y Forward, +Z Up, minZ = 0.0, scale (1,1,1)
    - Vertex Color Gradient + AO baked ('Col')
    - Level-1 movable pivots (Wheel_*, Door_Driver_Pivot, Trunk_Pivot, Main_Rotor_Pivot, etc.)
    - Mandatory Empties: Socket_Seat_Driver, passenger sockets, Trunk_Storage_Anchor / Cargo_Anchor

Run via Blender 5.3 headless CLI:
    "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" --background --python Pipeline/blender/build_vehicles.py
"""

import math
import os
import sys

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import bpy
import bmesh
from mathutils import Vector

import blender_common as bc
from build_v5_test_env import (
    make_v2_box,
    make_tapered_prism,
    make_lathe,
    make_tube_path,
)

VEHICLES_DIR = os.path.join(bc.REPO_ROOT, "Assets", "_Project", "Art", "Models", "Vehicles")


def _build_wheel(wname, wx, wy, wz, radius=0.34, width=0.22, spokes=5, rim_col=1, rim_row=4,
                 bevel_spokes=1, tire_segs=16):
    """Build a level-1 beveled wheel mesh with exact axle origin."""
    wparts = []
    hw = width * 0.5
    r_inner = radius * 0.62
    r_shld = radius * 0.94
    tire_prof = [
        (r_inner, -hw),
        (r_shld, -hw),
        (radius, -hw * 0.72),
        (radius, hw * 0.72),
        (r_shld, hw),
        (r_inner, hw),
    ]
    wparts.append(make_lathe(
        f"{wname}_Tire", tire_prof, segments=tire_segs,
        location=(wx, wy, wz), rotation=(0.0, math.radians(90.0), 0.0),
        col=8, row=0, mat_name="MAT_Palette_Matte", cap_bottom=True, cap_top=True
    ))
    wparts.append(bc.make_cylinder(
        f"{wname}_Rim", radius=r_inner * 1.03, depth=width * 0.80, vertices=14,
        location=(wx, wy, wz), rotation=(0.0, math.radians(90.0), 0.0),
        col=rim_col, row=rim_row, mat_name="MAT_Palette_Metal", bevel_width=0.005, bevel_segments=2
    ))
    out_x = wx + (hw * 0.82 if wx >= 0 else -hw * 0.82)
    for sp in range(spokes):
        ang = math.radians(sp * (360.0 / spokes))
        wparts.append(make_v2_box(
            f"{wname}_Spoke_{sp}", (0.028, radius * 0.11, r_inner * 0.88),
            (out_x, wy + math.sin(ang) * (r_inner * 0.44), wz + math.cos(ang) * (r_inner * 0.44)),
            rotation=(ang, 0.0, 0.0), col=0, row=4,
            mat_name="MAT_Palette_Metal", bevel_width=0.003, bevel_segments=bevel_spokes
        ))
    return bc.join_objects(wparts, wname, origin_world=(wx, wy, wz))


# ---------------------------------------------------------------------------
# Archetype 1: Parametric 4-Wheel Cars, SUVs, Vans, Pickups, Trucks, Buses
# ---------------------------------------------------------------------------

def build_four_wheel_vehicle(cfg):
    """
    Build a stylized V2 4-wheel vehicle from a rich parametric spec dict.
    Produces 4,000 - 8,500 tris, Vol/BBox < 0.65, level-1 Wheel_FL/FR/RL/RR,
    Door_Driver_Pivot, Trunk_Pivot, and Socket_Seat_Driver..03 + Trunk_Storage_Anchor.
    """
    bc.reset_scene()
    name = cfg["name"]
    body_col, body_row = cfg["body_color"]
    trim_col, trim_row = cfg.get("trim_color", (7, 0))
    glass_col, glass_row = (15, 3)

    length = cfg["length"]
    width = cfg["width"]
    hood_len = cfg["hood_len"]
    cabin_len = cfg["cabin_len"]
    trunk_len = cfg["trunk_len"]
    body_h = cfg["body_h"]
    cabin_h = cfg["cabin_h"]
    clearance = cfg["clearance"]
    wheel_r = cfg["wheel_r"]
    wheel_w = cfg.get("wheel_w", 0.22)
    wb_front = cfg["wb_front"]   # negative Y
    wb_rear = cfg["wb_rear"]     # positive Y
    style = cfg.get("style", "sedan")  # sedan, hatch, suv, sports, pickup, van, boxtruck, armored, bus, taxi, faction

    half_l = length * 0.5
    half_w = width * 0.5
    belt_z = clearance + body_h
    roof_z = belt_z + cabin_h

    parts = []

    # Underbody chassis floorpan
    parts.append(make_tapered_prism(
        "Underbody", (width * 0.80, length * 0.84), (width * 0.90, length * 0.90),
        0.14, (0.0, 0.0, clearance + 0.07),
        col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.014
    ))

    # Front nose / hood (from -half_l to -half_l + hood_len)
    hood_y0 = -half_l + 0.08
    hood_y1 = hood_y0 + hood_len
    hood_yc = (hood_y0 + hood_y1) * 0.5
    hood_h = body_h * (0.76 if style in ("sedan", "sports", "hatch", "taxi", "faction") else 0.90)
    parts.append(make_tapered_prism(
        "Front_Hood", (width * 0.94, hood_len), (width * 0.86, hood_len * 0.92),
        hood_h, (0.0, hood_yc, clearance + 0.10 + hood_h * 0.5),
        top_offset=(0.0, hood_len * 0.05),
        col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.022
    ))
    if style in ("sedan", "sports", "faction", "suv", "pickup"):
        parts.append(make_tapered_prism(
            "Hood_Scoop", (width * 0.46, hood_len * 0.78), (width * 0.34, hood_len * 0.66),
            0.07, (0.0, hood_yc + 0.04, clearance + 0.12 + hood_h + 0.02),
            col=body_col if style != "sports" else trim_col,
            row=body_row if style != "sports" else trim_row,
            mat_name="MAT_Palette_Plastic", bevel_width=0.012
        ))

    # Cabin lower body sides (leaving Driver Door cutout on +X)
    cab_y0 = hood_y1 - 0.06
    cab_y1 = cab_y0 + cabin_len
    cab_yc = (cab_y0 + cab_y1) * 0.5
    door_len = min(1.02, cabin_len * 0.56)
    door_y0 = cab_y0 + 0.06
    door_y1 = door_y0 + door_len
    door_yc = (door_y0 + door_y1) * 0.5

    # Right side full lower body (-X)
    parts.append(make_tapered_prism(
        "Side_Right_Lower", (0.26, cabin_len), (0.20, cabin_len * 0.98),
        body_h * 0.92, (-half_w + 0.16, cab_yc, clearance + 0.10 + body_h * 0.46),
        col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.018
    ))
    # Left side rear lower body (+X behind driver door)
    rear_l_len = max(0.28, cab_y1 - door_y1)
    parts.append(make_tapered_prism(
        "Side_Left_RearLower", (0.26, rear_l_len), (0.20, rear_l_len * 0.96),
        body_h * 0.92, (half_w - 0.16, door_y1 + rear_l_len * 0.5, clearance + 0.10 + body_h * 0.46),
        col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.018
    ))
    # Driver rocker sill
    parts.append(make_v2_box(
        "Driver_Rocker", (0.20, door_len + 0.06, 0.14),
        (half_w - 0.13, door_yc, clearance + 0.13),
        col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic", bevel_width=0.010
    ))

    # Rear section (trunk / cargo bed / box container / van rear / bus rear)
    rear_y0 = cab_y1 - 0.04
    rear_y1 = half_l - 0.08
    rear_len = max(0.45, rear_y1 - rear_y0)
    rear_yc = (rear_y0 + rear_y1) * 0.5

    if style == "boxtruck":
        # Tall ribbed commercial cargo box
        box_h = cabin_h + body_h * 0.85 + 0.48
        parts.append(make_tapered_prism(
            "Cargo_Box", (width * 1.02, rear_len), (width * 0.98, rear_len * 0.98),
            box_h, (0.0, rear_yc, clearance + 0.24 + box_h * 0.5),
            col=0, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.020
        ))
        for rx in (-half_w * 1.01, half_w * 1.01):
            for rib_i in range(4):
                ry = rear_y0 + 0.25 + rib_i * (rear_len - 0.5) / 3.0
                parts.append(make_v2_box(
                    f"Box_Rib_{rx:.1f}_{rib_i}", (0.05, 0.08, box_h * 0.88),
                    (rx, ry, clearance + 0.24 + box_h * 0.5),
                    col=11, row=0, mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=1
                ))
    elif style == "pickup":
        # Open truck bed walls + rollbar
        bed_h = body_h * 0.86
        for sx in (-half_w + 0.15, half_w - 0.15):
            parts.append(make_v2_box(
                f"Bed_Wall_{sx:.1f}", (0.18, rear_len, bed_h),
                (sx, rear_yc, clearance + 0.12 + bed_h * 0.5),
                col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.016
            ))
        parts.append(make_v2_box(
            "Bed_Floor", (width * 0.84, rear_len, 0.10),
            (0.0, rear_yc, clearance + 0.20),
            col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008
        ))
        parts.append(make_tube_path(
            "Bed_Rollbar",
            [(-half_w + 0.22, rear_y0 + 0.12, belt_z),
             (-half_w + 0.28, rear_y0 + 0.12, roof_z - 0.04),
             (half_w - 0.28, rear_y0 + 0.12, roof_z - 0.04),
             (half_w - 0.22, rear_y0 + 0.12, belt_z)],
            radius=0.04, segments=8, col=6, row=4, mat_name="MAT_Palette_Metal"
        ))
    else:
        for sx in (-half_w + 0.17, half_w - 0.17):
            parts.append(make_tapered_prism(
                f"Rear_Quarter_{sx:.1f}", (0.30, rear_len), (0.24, rear_len * 0.94),
                body_h * 0.90, (sx, rear_yc, clearance + 0.10 + body_h * 0.45),
                col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.018
            ))
        parts.append(make_v2_box(
            "Trunk_Floor", (width * 0.72, rear_len * 0.90, 0.10),
            (0.0, rear_yc, clearance + 0.18),
            col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008
        ))
        parts.append(make_v2_box(
            "Rear_Fascia", (width * 0.92, 0.14, body_h * 0.76),
            (0.0, rear_y1 - 0.04, clearance + 0.10 + body_h * 0.38),
            col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.016
        ))

    # Greenhouse cabin roof, pillars & glass
    gh_y0 = cab_y0 + (0.22 if style not in ("van", "bus", "boxtruck", "armored") else 0.06)
    gh_y1 = (rear_y1 - 0.16) if style in ("suv", "van", "hatch", "bus", "armored") else (cab_y1 - 0.14)
    gh_len = max(0.80, gh_y1 - gh_y0)
    gh_yc = (gh_y0 + gh_y1) * 0.5
    roof_w = width * (0.78 if style not in ("van", "bus", "boxtruck", "armored") else 0.88)

    parts.append(make_tapered_prism(
        "Roof_Cap", (roof_w, gh_len), (roof_w * 0.90, gh_len * 0.90),
        0.11, (0.0, gh_yc, roof_z - 0.04),
        col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.018
    ))
    for sx in (-1, 1):
        parts.append(make_tube_path(
            f"Pillar_A_{sx}",
            [(sx * (half_w - 0.18), cab_y0 - 0.06, belt_z - 0.02),
             (sx * (roof_w * 0.45), gh_y0, roof_z - 0.05)],
            radius=0.036, segments=6, col=body_col, row=body_row, mat_name="MAT_Palette_Plastic"
        ))
        parts.append(make_tube_path(
            f"Pillar_B_{sx}",
            [(sx * (half_w - 0.18), door_y1, belt_z - 0.02),
             (sx * (roof_w * 0.46), door_y1, roof_z - 0.05)],
            radius=0.036, segments=6, col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic"
        ))
        parts.append(make_tube_path(
            f"Pillar_C_{sx}",
            [(sx * (half_w - 0.18), gh_y1 + 0.16, belt_z - 0.02),
             (sx * (roof_w * 0.45), gh_y1, roof_z - 0.05)],
            radius=0.044, segments=6, col=body_col, row=body_row, mat_name="MAT_Palette_Plastic"
        ))

    # Windshield & rear glass
    ws_ang = -32.0 if style not in ("van", "bus", "boxtruck", "armored") else -14.0
    parts.append(make_v2_box(
        "Windshield_Glass", (roof_w * 0.92, 0.04, cabin_h * 1.04),
        (0.0, (cab_y0 + gh_y0) * 0.5 - 0.02, belt_z + cabin_h * 0.48),
        rotation=(math.radians(ws_ang), 0.0, 0.0),
        col=glass_col, row=glass_row, mat_name="MAT_Palette_Plastic", bevel_width=0.005
    ))
    if style != "boxtruck":
        parts.append(make_v2_box(
            "Rear_Glass", (roof_w * 0.90, 0.04, cabin_h * 0.98),
            (0.0, gh_y1 + 0.08, belt_z + cabin_h * 0.48),
            rotation=(math.radians(32.0 if style in ("sedan", "sports", "taxi", "faction") else 12.0), 0.0, 0.0),
            col=glass_col, row=glass_row, mat_name="MAT_Palette_Plastic", bevel_width=0.005
        ))
    # Side cabin glass (Right full + Left behind driver door)
    parts.append(make_v2_box(
        "Side_Glass_R", (0.04, gh_len * 0.92, cabin_h * 0.80),
        (-half_w + 0.20, gh_yc, belt_z + cabin_h * 0.46),
        rotation=(0.0, math.radians(-8.0), 0.0),
        col=glass_col, row=glass_row, mat_name="MAT_Palette_Plastic", bevel_width=0.005
    ))
    if gh_y1 - door_y1 > 0.25:
        gl_len = gh_y1 - door_y1 - 0.06
        parts.append(make_v2_box(
            "Side_Glass_RL", (0.04, gl_len, cabin_h * 0.80),
            (half_w - 0.20, door_y1 + gl_len * 0.5 + 0.03, belt_z + cabin_h * 0.46),
            rotation=(0.0, math.radians(8.0), 0.0),
            col=glass_col, row=glass_row, mat_name="MAT_Palette_Plastic", bevel_width=0.005
        ))

    # Interior: Dashboard, Steering Wheel, Seats
    parts.append(make_v2_box(
        "Dashboard", (width * 0.74, 0.32, 0.22),
        (0.0, cab_y0 + 0.10, clearance + body_h * 0.78),
        col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.010
    ))
    drv_x = width * 0.22
    drv_y = door_yc
    seat_z = clearance + 0.24
    parts.append(bc.make_cylinder(
        "Steering_Wheel", radius=0.16, depth=0.035, vertices=12,
        location=(drv_x, cab_y0 + 0.30, seat_z + 0.42), rotation=(math.radians(68), 0, 0),
        col=8, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.005, bevel_segments=2
    ))
    seat_coords = [(drv_x, drv_y), (-drv_x, drv_y)]
    if cabin_len >= 1.45:
        seat_coords.extend([(drv_x, drv_y + 0.76), (-drv_x, drv_y + 0.76)])
    for s_idx, (sx, sy) in enumerate(seat_coords):
        parts.append(make_v2_box(
            f"Seat_Base_{s_idx}", (0.42, 0.42, 0.12), (sx, sy, seat_z),
            col=6, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.010, bevel_segments=1
        ))
        parts.append(make_v2_box(
            f"Seat_Back_{s_idx}", (0.40, 0.11, 0.46), (sx, sy + 0.17, seat_z + 0.25),
            rotation=(math.radians(-12.0), 0.0, 0.0),
            col=6, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.010, bevel_segments=1
        ))

    # Bumpers, Grille, Headlights, Taillights, Exhaust, Roof Accessories
    parts.append(make_tapered_prism(
        "Front_Bumper", (width * 1.01, 0.26), (width * 0.97, 0.20), 0.24,
        (0.0, -half_l + 0.04, clearance + 0.14),
        col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic", bevel_width=0.014
    ))
    parts.append(make_tapered_prism(
        "Rear_Bumper", (width * 1.00, 0.26), (width * 0.96, 0.20), 0.24,
        (0.0, half_l - 0.04, clearance + 0.14),
        col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic", bevel_width=0.014
    ))
    parts.append(make_v2_box(
        "Front_Grille", (width * 0.52, 0.08, 0.22),
        (0.0, -half_l + 0.06, clearance + 0.38),
        col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
    ))
    for sx in (-width * 0.35, width * 0.35):
        parts.append(make_v2_box(
            f"Headlight_{sx:.2f}", (0.28, 0.08, 0.16),
            (sx, -half_l + 0.06, clearance + 0.40),
            col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.006
        ))
        parts.append(make_v2_box(
            f"Taillight_{sx:.2f}", (0.32, 0.08, 0.14),
            (sx, half_l - 0.05, clearance + 0.46),
            col=4, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.006
        ))
    # Wheel arch flares
    for sx in (-half_w + 0.04, half_w - 0.04):
        for wy in (wb_front, wb_rear):
            parts.append(make_v2_box(
                f"Flare_{sx:.1f}_{wy:.1f}", (0.12, wheel_r * 2.2, 0.08),
                (sx, wy, wheel_r * 2.0 + 0.06),
                col=trim_col, row=trim_row, mat_name="MAT_Palette_Plastic", bevel_width=0.008
            ))
    # Exhaust pipe
    parts.append(bc.make_cylinder(
        "Exhaust", radius=0.036, depth=0.22, vertices=8,
        location=(-width * 0.30, half_l + 0.02, clearance + 0.04),
        rotation=(math.radians(90), 0, 0),
        col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=2
    ))

    # Style-specific Tier-2/3 signature silhouettes
    if style == "taxi":
        parts.append(make_tapered_prism(
            "Taxi_Sign", (0.54, 0.22), (0.44, 0.16), 0.16, (0.0, gh_yc - 0.15, roof_z + 0.08),
            col=1, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.008
        ))
    elif style == "suv":
        for rx in (-roof_w * 0.38, roof_w * 0.38):
            parts.append(make_v2_box(
                f"Roof_Rail_{rx:.2f}", (0.05, gh_len * 0.85, 0.06), (rx, gh_yc, roof_z + 0.05),
                col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
            ))
    elif style == "sports":
        # Wide rear GT wing
        for rx in (-width * 0.36, width * 0.36):
            parts.append(make_v2_box(
                f"Wing_Strut_{rx:.2f}", (0.05, 0.14, 0.22), (rx, half_l - 0.22, belt_z + 0.14),
                col=trim_col, row=trim_row, mat_name="MAT_Palette_Metal", bevel_width=0.004
            ))
        parts.append(make_v2_box(
            "Wing_Blade", (width * 0.96, 0.24, 0.05), (0.0, half_l - 0.20, belt_z + 0.26),
            rotation=(math.radians(10.0), 0.0, 0.0),
            col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.008
        ))
    elif style in ("armored", "faction"):
        # Front heavy steel bullbar
        parts.append(make_v2_box(
            "Bullbar_Top", (width * 0.78, 0.07, 0.07), (0.0, -half_l - 0.10, clearance + 0.44),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
        ))
        for bx in (-width * 0.28, width * 0.28):
            parts.append(make_v2_box(
                f"Bullbar_Post_{bx:.2f}", (0.07, 0.14, 0.38), (bx, -half_l - 0.08, clearance + 0.28),
                col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
            ))
    elif style == "bus":
        parts.append(make_v2_box(
            "Bus_Dest_Glow", (width * 0.68, 0.06, 0.20), (0.0, -half_l + 0.04, roof_z - 0.18),
            col=2, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.004
        ))

    bc.join_objects(parts, name, origin_world=(0.0, 0.0, 0.0))

    # 4 Level-1 Wheels
    wx = half_w - 0.06
    _build_wheel("Wheel_FL", wx, wb_front, wheel_r, radius=wheel_r, width=wheel_w)
    _build_wheel("Wheel_FR", -wx, wb_front, wheel_r, radius=wheel_r, width=wheel_w)
    _build_wheel("Wheel_RL", wx, wb_rear, wheel_r, radius=wheel_r, width=wheel_w)
    _build_wheel("Wheel_RR", -wx, wb_rear, wheel_r, radius=wheel_r, width=wheel_w)

    # Level-1 Door_Driver_Pivot
    dd_parts = [
        make_v2_box(
            "Driver_Door_Lower", (0.14, door_len, body_h * 0.78),
            (half_w - 0.10, door_yc, clearance + 0.20 + body_h * 0.39),
            col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.012
        ),
        make_v2_box(
            "Driver_Door_Glass", (0.04, door_len * 0.84, cabin_h * 0.78),
            (half_w - 0.18, door_yc, belt_z + cabin_h * 0.44),
            rotation=(0.0, math.radians(8.0), 0.0),
            col=glass_col, row=glass_row, mat_name="MAT_Palette_Plastic", bevel_width=0.005
        ),
        make_v2_box(
            "Driver_Handle", (0.05, 0.15, 0.036),
            (half_w - 0.02, door_yc + door_len * 0.26, belt_z - 0.10),
            col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
        ),
    ]
    bc.join_objects(dd_parts, "Door_Driver_Pivot", origin_world=(half_w - 0.06, door_y0, clearance + 0.40))

    # Level-1 Trunk_Pivot
    if style in ("van", "boxtruck", "armored", "bus", "suv", "hatch"):
        tp_parts = [
            make_v2_box(
                "Rear_Hatch", (width * 0.78, 0.10, body_h + cabin_h * 0.75),
                (0.0, half_l - 0.06, clearance + 0.24 + (body_h + cabin_h * 0.75) * 0.5),
                col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.014
            ),
        ]
        bc.join_objects(tp_parts, "Trunk_Pivot", origin_world=(0.0, half_l - 0.06, roof_z - 0.08))
    elif style == "pickup":
        tp_parts = [
            make_v2_box(
                "Tailgate", (width * 0.80, 0.10, body_h * 0.84),
                (0.0, half_l - 0.06, clearance + 0.14 + body_h * 0.42),
                col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.012
            ),
        ]
        bc.join_objects(tp_parts, "Trunk_Pivot", origin_world=(0.0, half_l - 0.06, clearance + 0.18))
    else:
        tp_parts = [
            make_tapered_prism(
                "Trunk_Lid", (width * 0.72, rear_len * 0.82), (width * 0.66, rear_len * 0.74),
                0.10, (0.0, rear_yc, belt_z + 0.04),
                col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.012
            ),
        ]
        bc.join_objects(tp_parts, "Trunk_Pivot", origin_world=(0.0, rear_y0 + 0.08, belt_z + 0.06))

    # Empties
    bc.create_empty("Socket_Seat_Driver", location=(drv_x, drv_y, seat_z + 0.12))
    bc.create_empty("Socket_Seat_01", location=(-drv_x, drv_y, seat_z + 0.12))
    bc.create_empty("Socket_Seat_02", location=(drv_x, drv_y + 0.76, seat_z + 0.12))
    bc.create_empty("Socket_Seat_03", location=(-drv_x, drv_y + 0.76, seat_z + 0.12))
    bc.create_empty("Trunk_Storage_Anchor", location=(0.0, rear_yc, clearance + 0.40))

    bc.bake_scene_vertex_colors()
    info = bc.inspect_scene(name)
    _, _, ratio = bc.compute_volume_bbox_ratio()
    out_path = os.path.join(VEHICLES_DIR, f"{name}.fbx")
    bc.export_fbx_unity(out_path)
    return {"name": name, "path": out_path, "tris": info["total_tris"], "ratio": ratio}


# ---------------------------------------------------------------------------
# Archetype 2: Micro-Mobility & 2-Wheelers (Skateboard, Scooter, Bike, EBike, Moped, Motorcycle)
# ---------------------------------------------------------------------------

def build_skateboard():
    bc.reset_scene()
    name = "VEH_Skateboard_A"
    parts = []

    # Sculpted maple deck with upturned nose & tail kicks
    parts.append(make_v2_box("Deck_Mid", (0.22, 0.50, 0.018), (0.0, 0.0, 0.105),
                             col=2, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.006))
    parts.append(make_v2_box("Deck_Nose", (0.21, 0.17, 0.016), (0.0, -0.32, 0.126),
                             rotation=(math.radians(-18), 0, 0),
                             col=2, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.006))
    parts.append(make_v2_box("Deck_Tail", (0.21, 0.17, 0.016), (0.0, 0.32, 0.126),
                             rotation=(math.radians(18), 0, 0),
                             col=2, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.006))
    # Grip tape strip on top
    parts.append(make_v2_box("Grip_Mid", (0.205, 0.48, 0.006), (0.0, 0.0, 0.116),
                             col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.002))
    # Detailed aluminum trucks (baseplate, kingpin, bushings, hanger axle) + hardware bolts
    for ty in (-0.21, 0.21):
        parts.append(make_v2_box(f"Baseplate_{ty:.2f}", (0.08, 0.10, 0.016), (0.0, ty, 0.088),
                                 col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004))
        parts.append(bc.make_cylinder(f"Kingpin_{ty:.2f}", radius=0.014, depth=0.055, vertices=10,
                                      location=(0.0, ty, 0.060), col=3, row=5,
                                      mat_name="MAT_Palette_Plastic", bevel_width=0.003, bevel_segments=2))
        parts.append(bc.make_cylinder(f"Axle_{ty:.2f}", radius=0.013, depth=0.22, vertices=12,
                                      location=(0.0, ty, 0.036), rotation=(0, math.radians(90), 0),
                                      col=0, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003, bevel_segments=2))
        for bx in (-0.025, 0.025):
            for by in (-0.03, 0.03):
                parts.append(bc.make_cylinder(f"Bolt_{ty:.2f}_{bx:.2f}_{by:.2f}", radius=0.006, depth=0.028,
                                              vertices=8, location=(bx, ty + by, 0.108),
                                              col=4, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002, bevel_segments=2))
    bc.join_objects(parts, name, origin_world=(0.0, 0.0, 0.0))

    # 4 Urethane wheels with detailed hubs
    for wname, wx, wy in [("Wheel_FL", 0.10, -0.21), ("Wheel_FR", -0.10, -0.21),
                          ("Wheel_RL", 0.10, 0.21), ("Wheel_RR", -0.10, 0.21)]:
        _build_wheel(wname, wx, wy, 0.036, radius=0.036, width=0.042, spokes=5, rim_col=0, rim_row=5, bevel_spokes=2, tire_segs=20)

    bc.create_empty("Socket_Seat_Driver", location=(0.0, 0.0, 0.13))
    bc.create_empty("Trunk_Storage_Anchor", location=(0.0, 0.15, 0.16))
    bc.bake_scene_vertex_colors()
    info = bc.inspect_scene(name)
    _, _, ratio = bc.compute_volume_bbox_ratio()
    out_path = os.path.join(VEHICLES_DIR, f"{name}.fbx")
    bc.export_fbx_unity(out_path)
    return {"name": name, "path": out_path, "tris": info["total_tris"], "ratio": ratio}


def build_two_wheeler(name, style, body_col, body_row):
    """Build Scooter, Bicycle, EBike, Moped, or Motorcycle (3,200 - 6,500 tris, ratio < 0.35)."""
    bc.reset_scene()
    parts = []

    if style == "scooter":
        wr, ww = 0.12, 0.055
        wf, wr_y = -0.46, 0.44
        parts.append(make_v2_box("Deck", (0.20, 0.72, 0.045), (0.0, 0.02, 0.13),
                                 col=8, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.008))
        parts.append(make_tube_path("Stem", [(0.0, -0.34, 0.15), (0.0, -0.42, 1.02)],
                                    radius=0.022, segments=10, col=body_col, row=body_row, mat_name="MAT_Palette_Metal"))
        parts.append(make_tube_path("Handlebar", [(-0.24, -0.42, 1.02), (0.24, -0.42, 1.02)],
                                    radius=0.016, segments=10, col=6, row=4, mat_name="MAT_Palette_Metal"))
        for gx in (-0.21, 0.21):
            parts.append(bc.make_cylinder(f"Grip_{gx:.2f}", radius=0.022, depth=0.11, vertices=10,
                                          location=(gx, -0.42, 1.02), rotation=(0, math.radians(90), 0),
                                          col=8, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.004, bevel_segments=2))
        parts.append(bc.make_cylinder("Headlight", radius=0.032, depth=0.05, vertices=10,
                                      location=(0.0, -0.46, 0.96), rotation=(math.radians(90), 0, 0),
                                      col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.004, bevel_segments=2))
        # Extra sculpted deck trim & fork blades
        for fx in (-0.045, 0.045):
            parts.append(make_v2_box(f"Fork_{fx:.2f}", (0.018, 0.04, 0.24), (fx, -0.44, 0.22),
                                     col=body_col, row=body_row, mat_name="MAT_Palette_Metal", bevel_width=0.004))
        seat_loc = (0.0, 0.05, 0.18)
        cargo_loc = (0.0, -0.38, 0.72)
    elif style in ("bicycle", "ebike"):
        wr = 0.34 if style == "bicycle" else 0.33
        ww = 0.055 if style == "bicycle" else 0.11
        wf, wr_y = -0.56, 0.56
        r_tube = 0.020 if style == "bicycle" else 0.028
        # Diamond tubular frame
        for tname, pts in [
            ("DownTube", [(0.0, -0.44, 0.74), (0.0, 0.04, 0.32)]),
            ("TopTube", [(0.0, -0.44, 0.78), (0.0, 0.18, 0.76)]),
            ("SeatTube", [(0.0, 0.04, 0.32), (0.0, 0.20, 0.92)]),
            ("ChainStay_L", [(0.03, 0.04, 0.32), (0.05, wr_y, wr)]),
            ("ChainStay_R", [(-0.03, 0.04, 0.32), (-0.05, wr_y, wr)]),
            ("SeatStay_L", [(0.03, 0.18, 0.76), (0.05, wr_y, wr)]),
            ("SeatStay_R", [(-0.03, 0.18, 0.76), (-0.05, wr_y, wr)]),
            ("Fork_L", [(0.04, -0.44, 0.78), (0.05, wf, wr)]),
            ("Fork_R", [(-0.04, -0.44, 0.78), (-0.05, wf, wr)]),
            ("Handlebar", [(-0.30, -0.42, 0.96), (-0.12, -0.48, 0.98), (0.12, -0.48, 0.98), (0.30, -0.42, 0.96)]),
        ]:
            parts.append(make_tube_path(tname, pts, radius=r_tube, segments=10,
                                        col=body_col, row=body_row, mat_name="MAT_Palette_Metal"))
        parts.append(make_tapered_prism("Saddle", (0.16, 0.26), (0.10, 0.22), 0.06, (0.0, 0.22, 0.95),
                                        col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008))
        parts.append(bc.make_cylinder("Chainring", radius=0.10, depth=0.025, vertices=14,
                                      location=(0.05, 0.04, 0.32), rotation=(0, math.radians(90), 0),
                                      col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=2))
        if style == "ebike":
            parts.append(make_v2_box("Battery_Pack", (0.11, 0.36, 0.12), (0.0, -0.20, 0.56),
                                     rotation=(math.radians(40), 0, 0),
                                     col=14, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.008))
        # Rear cargo rack
        parts.append(make_v2_box("Rear_Rack", (0.18, 0.38, 0.03), (0.0, 0.56, 0.76),
                                 col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005))
        seat_loc = (0.0, 0.22, 0.98)
        cargo_loc = (0.0, 0.56, 0.80)
    else:
        # Moped or Motorcycle
        is_moto = (style == "motorcycle")
        wr = 0.32 if is_moto else 0.24
        ww = 0.14 if is_moto else 0.11
        wf, wr_y = (-0.68, 0.68) if is_moto else (-0.58, 0.56)
        # Main chassis / engine / fairing
        parts.append(make_tapered_prism("Chassis_Core", (0.34, 0.92), (0.30, 0.82), 0.36,
                                        (0.0, 0.02, 0.44), col=body_col, row=body_row,
                                        mat_name="MAT_Palette_Plastic", bevel_width=0.016))
        if is_moto:
            parts.append(make_tapered_prism("Fuel_Tank", (0.36, 0.52), (0.28, 0.42), 0.24,
                                            (0.0, -0.16, 0.76), col=body_col, row=body_row,
                                            mat_name="MAT_Palette_Plastic", bevel_width=0.020))
            parts.append(make_v2_box("Front_Cowl", (0.32, 0.28, 0.34), (0.0, -0.54, 0.86),
                                     rotation=(math.radians(-24), 0, 0),
                                     col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.014))
        else:
            # Vespa-style step-through leg shield
            parts.append(make_tapered_prism("Leg_Shield", (0.44, 0.14), (0.36, 0.10), 0.68,
                                            (0.0, -0.44, 0.62), rotation=(math.radians(-12), 0, 0),
                                            col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.014))
        # Twin front forks + handlebars + headlight
        for fx in (-0.11, 0.11):
            parts.append(make_tube_path(f"Fork_{fx:.2f}", [(fx, -0.44, 0.92), (fx, wf, wr)],
                                        radius=0.024, segments=8, col=1, row=4, mat_name="MAT_Palette_Metal"))
        parts.append(make_tube_path("Handlebar", [(-0.34, -0.38, 0.96), (0.0, -0.44, 0.94), (0.34, -0.38, 0.96)],
                                    radius=0.018, segments=8, col=5, row=4, mat_name="MAT_Palette_Metal"))
        parts.append(bc.make_cylinder("Headlight", radius=0.08, depth=0.10, vertices=12,
                                      location=(0.0, -0.60, 0.88), rotation=(math.radians(90), 0, 0),
                                      col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.006, bevel_segments=2))
        parts.append(make_tapered_prism("Seat", (0.30, 0.68), (0.26, 0.62), 0.14,
                                        (0.0, 0.26, 0.78), col=8, row=0,
                                        mat_name="MAT_Palette_Matte", bevel_width=0.014))
        # Exhaust muffler
        parts.append(bc.make_cylinder("Exhaust", radius=0.05, depth=0.62, vertices=10,
                                      location=(-0.22, 0.44, 0.34), rotation=(math.radians(82), 0, 0),
                                      col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=2))
        seat_loc = (0.0, 0.18, 0.86)
        cargo_loc = (0.0, 0.72, 0.86)

    bc.join_objects(parts, name, origin_world=(0.0, 0.0, 0.0))

    # Front & Rear Level-1 Wheels (8 spokes w/ 2-seg bevel so total stays cleanly in 3k-6k tris!)
    _build_wheel("Wheel_FL", 0.0, wf, wr, radius=wr, width=ww, spokes=8, bevel_spokes=2, tire_segs=20)
    _build_wheel("Wheel_RL", 0.0, wr_y, wr, radius=wr, width=ww, spokes=8, bevel_spokes=2, tire_segs=20)

    if style in ("moped", "motorcycle"):
        tb = make_v2_box("TopBox", (0.36, 0.32, 0.28), (0.0, 0.72, 0.90),
                         col=7, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.012)
        bc.join_objects([tb], "Trunk_Pivot", origin_world=(0.0, 0.56, 0.90))

    bc.create_empty("Socket_Seat_Driver", location=seat_loc)
    bc.create_empty("Trunk_Storage_Anchor", location=cargo_loc)
    bc.bake_scene_vertex_colors()
    info = bc.inspect_scene(name)
    _, _, ratio = bc.compute_volume_bbox_ratio()
    out_path = os.path.join(VEHICLES_DIR, f"{name}.fbx")
    bc.export_fbx_unity(out_path)
    return {"name": name, "path": out_path, "tris": info["total_tris"], "ratio": ratio}


# ---------------------------------------------------------------------------
# Archetype 3: Watercraft (SmallBoat, Speedboat, FishingTrawler)
# ---------------------------------------------------------------------------

def build_boat(name, style, hull_col, hull_row):
    bc.reset_scene()
    parts = []

    if style == "small":
        L, W, H = 3.8, 1.48, 0.62
    elif style == "speed":
        L, W, H = 5.4, 2.05, 0.92
    else:
        L, W, H = 7.6, 2.70, 1.25

    # Tapered V-hull (stern -> mid -> pointed bow)
    parts.append(make_tapered_prism(
        "Hull_Main", (W * 0.72, L * 0.62), (W, L * 0.68), H,
        (0.0, L * 0.14, H * 0.5), col=hull_col, row=hull_row,
        mat_name="MAT_Palette_Matte" if style != "speed" else "MAT_Palette_Plastic", bevel_width=0.022
    ))
    parts.append(make_tapered_prism(
        "Hull_Bow", (W * 0.70, L * 0.34), (0.16, L * 0.38), H * 1.05,
        (0.0, -L * 0.32, H * 0.52), top_offset=(0.0, -L * 0.08),
        col=hull_col, row=hull_row,
        mat_name="MAT_Palette_Matte" if style != "speed" else "MAT_Palette_Plastic", bevel_width=0.022
    ))
    # Gunwale trim rails
    for sx in (-W * 0.48, W * 0.48):
        parts.append(make_v2_box(f"Gunwale_{sx:.2f}", (0.10, L * 0.66, 0.10), (sx, L * 0.12, H + 0.04),
                                 col=2, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.010))
    # Deck benches / seats
    for idx_b, by in enumerate((-L * 0.08, L * 0.16, L * 0.34)):
        parts.append(make_v2_box(f"Bench_{idx_b}", (W * 0.78, 0.32, 0.08), (0.0, by, H * 0.74),
                                 col=3, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.008))

    if style == "speed":
        parts.append(make_v2_box("Windshield", (W * 0.78, 0.06, 0.46), (0.0, -L * 0.06, H + 0.24),
                                 rotation=(math.radians(-38), 0, 0),
                                 col=15, row=3, mat_name="MAT_Palette_Plastic", bevel_width=0.008))
        for gx, gcol in ((-W * 0.42, 4), (W * 0.42, 9)):
            parts.append(bc.make_cylinder(f"NavLight_{gx:.2f}", radius=0.04, depth=0.08, vertices=8,
                                          location=(gx, -L * 0.30, H + 0.08),
                                          col=gcol, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0))
    elif style == "trawler":
        # Wheelhouse cabin + radar mast + fishing boom
        parts.append(make_tapered_prism("Wheelhouse", (W * 0.62, 1.95), (W * 0.54, 1.75), 1.65,
                                        (0.0, -L * 0.06, H + 0.82), col=0, row=0,
                                        mat_name="MAT_Palette_Matte", bevel_width=0.018))
        parts.append(make_v2_box("Wheelhouse_Roof", (W * 0.66, 2.08, 0.12), (0.0, -L * 0.06, H + 1.68),
                                 col=1, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.012))
        parts.append(make_v2_box("Cabin_Win_Glow", (W * 0.50, 0.06, 0.54), (0.0, -L * 0.06 - 0.90, H + 1.18),
                                 col=1, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0))
        parts.append(make_tube_path("Mast", [(0.0, -L * 0.04, H + 1.72), (0.0, -L * 0.04, H + 3.25)],
                                    radius=0.05, segments=8, col=5, row=4, mat_name="MAT_Palette_Metal"))
        parts.append(make_tube_path("Boom", [(0.0, -L * 0.04, H + 2.15), (0.0, L * 0.36, H + 2.85)],
                                    radius=0.04, segments=8, col=5, row=4, mat_name="MAT_Palette_Metal"))

    # Cleats, lifebuoys, helm console, fenders, outboard motor housing
    parts.append(make_v2_box("Helm_Console", (0.52, 0.44, 0.62), (0.0, -L * 0.04, H * 0.85),
                             col=0, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.012))
    parts.append(bc.make_cylinder("Helm_Wheel", radius=0.20, depth=0.04, vertices=14,
                                  location=(0.0, -L * 0.02, H + 0.25), rotation=(math.radians(65), 0, 0),
                                  col=4, row=2, mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=2))
    parts.append(make_tapered_prism("Motor_Cowl", (0.34, 0.44), (0.28, 0.36), 0.56,
                                    (0.0, L * 0.50, H * 0.78), col=14, row=0,
                                    mat_name="MAT_Palette_Plastic", bevel_width=0.014))
    # Side rubber bumper fenders + lifebuoys + bollards
    for i in range(6):
        side_x = (W * 0.48) if (i % 2 == 0) else (-W * 0.48)
        by = -L * 0.18 + (i // 2) * L * 0.26
        parts.append(bc.make_cylinder(f"Cleat_{i}", radius=0.032, depth=0.09, vertices=10,
                                      location=(side_x * 0.96, by, H + 0.11),
                                      col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=2))
        parts.append(bc.make_cylinder(f"Fender_{i}", radius=0.065, depth=0.34, vertices=10,
                                      location=(side_x * 1.04, by, H * 0.68),
                                      col=0, row=15, mat_name="MAT_Palette_Plastic", bevel_width=0.010, bevel_segments=2))
    for lx in (-W * 0.44, W * 0.44):
        parts.append(bc.make_cylinder(f"Lifebuoy_{lx:.2f}", radius=0.20, depth=0.07, vertices=12,
                                      location=(lx, L * 0.06, H * 0.88), rotation=(0, math.radians(90), 0),
                                      col=6, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.012, bevel_segments=2))

    # Clamp hull bottom cleanly to Z >= 0.0
    boat_obj = bc.join_objects(parts, name, origin_world=(0.0, 0.0, 0.0))
    min_z = min((boat_obj.matrix_world @ v.co).z for v in boat_obj.data.vertices)
    if abs(min_z) > 1e-4:
        boat_obj.location.z -= min_z
        bc.set_origin(boat_obj, (0.0, 0.0, 0.0))

    # Level-1 Trunk_Pivot (deck cargo hatch) & Propeller_Pivot
    hatch = make_v2_box("Cargo_Hatch", (W * 0.48, 0.74, 0.12), (0.0, L * 0.26, H * 0.80),
                        col=4, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.010)
    bc.join_objects([hatch], "Trunk_Pivot", origin_world=(0.0, L * 0.26 - 0.37, H * 0.84))

    prop_parts = [bc.make_cylinder("Prop_Hub", radius=0.05, depth=0.14, vertices=10,
                                   location=(0.0, L * 0.56, 0.22), rotation=(math.radians(90), 0, 0),
                                   col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=2)]
    for b in range(3):
        ang = math.radians(b * 120.0)
        prop_parts.append(make_v2_box(f"Prop_Blade_{b}", (0.16, 0.025, 0.07),
                                      (math.cos(ang) * 0.09, L * 0.58, 0.22 + math.sin(ang) * 0.09),
                                      rotation=(0, ang, math.radians(24)),
                                      col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004))
    bc.join_objects(prop_parts, "Propeller_Pivot", origin_world=(0.0, L * 0.56, 0.22))

    bc.create_empty("Socket_Seat_Driver", location=(0.0, L * 0.08, H * 0.82))
    bc.create_empty("Socket_Seat_01", location=(0.0, -L * 0.08, H * 0.82))
    bc.create_empty("Trunk_Storage_Anchor", location=(0.0, L * 0.26, H * 0.65))
    bc.bake_scene_vertex_colors()
    info = bc.inspect_scene(name)
    _, _, ratio = bc.compute_volume_bbox_ratio()
    out_path = os.path.join(VEHICLES_DIR, f"{name}.fbx")
    bc.export_fbx_unity(out_path)
    return {"name": name, "path": out_path, "tris": info["total_tris"], "ratio": ratio}


# ---------------------------------------------------------------------------
# Archetype 4: Helicopter (VEH_Helicopter_A)
# ---------------------------------------------------------------------------

def build_helicopter():
    bc.reset_scene()
    name = "VEH_Helicopter_A"
    parts = []
    body_col, body_row = 14, 3

    # Twin landing skids touching Z = 0.0
    for sx in (-0.92, 0.92):
        parts.append(make_tube_path(
            f"Skid_{sx:.2f}",
            [(sx, -1.65, 0.22), (sx, -1.35, 0.045), (sx, 1.45, 0.045), (sx, 1.65, 0.14)],
            radius=0.045, segments=10, col=6, row=4, mat_name="MAT_Palette_Metal"
        ))
        for sy in (-0.65, 0.72):
            parts.append(make_tube_path(
                f"SkidStrut_{sx:.2f}_{sy:.2f}",
                [(sx, sy, 0.05), (sx * 0.65, sy, 0.72)],
                radius=0.036, segments=8, col=6, row=4, mat_name="MAT_Palette_Metal"
            ))

    # Sculpted fuselage cabin + tapered nose cone + engine cowling
    parts.append(make_tapered_prism("Fuselage_Cabin", (1.68, 2.35), (1.42, 2.10), 1.38,
                                    (0.0, -0.05, 1.38), col=body_col, row=body_row,
                                    mat_name="MAT_Palette_Plastic", bevel_width=0.028))
    parts.append(make_tapered_prism("Nose_Canopy", (1.46, 0.92), (0.82, 0.56), 1.12,
                                    (0.0, -1.52, 1.28), rotation=(math.radians(-14), 0, 0),
                                    col=15, row=3, mat_name="MAT_Palette_Plastic", bevel_width=0.024))
    parts.append(make_tapered_prism("Engine_Pod", (1.02, 1.65), (0.76, 1.35), 0.52,
                                    (0.0, 0.25, 2.28), col=5, row=4,
                                    mat_name="MAT_Palette_Metal", bevel_width=0.018))
    # Tail boom + vertical tail fin + horizontal stabilizers
    parts.append(make_tapered_prism("Tail_Boom", (0.52, 0.52), (0.20, 0.20), 3.35,
                                    (0.0, 2.65, 1.68), rotation=(math.radians(90), 0, 0),
                                    col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.014))
    parts.append(make_tapered_prism("Tail_Fin", (0.10, 0.62), (0.08, 0.34), 1.12,
                                    (0.0, 4.25, 2.02), rotation=(math.radians(16), 0, 0),
                                    col=6, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.010))
    parts.append(make_v2_box("Tail_Stab", (1.35, 0.32, 0.06), (0.0, 3.65, 1.68),
                             col=6, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.008))
    # Rotor mast
    parts.append(bc.make_cylinder("Rotor_Mast", radius=0.09, depth=0.44, vertices=12,
                                  location=(0.0, 0.05, 2.68), col=4, row=4,
                                  mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=2))
    # Twin turbine exhaust nozzles, cockpit seats, instrument console & landing light
    for ex in (-0.28, 0.28):
        parts.append(bc.make_cylinder(f"Turbine_Exhaust_{ex:.2f}", radius=0.14, depth=0.52, vertices=12,
                                      location=(ex, 0.92, 2.26), rotation=(math.radians(90), 0, 0),
                                      col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008, bevel_segments=2))
        parts.append(bc.make_cylinder(f"Turbine_Intake_{ex:.2f}", radius=0.13, depth=0.36, vertices=12,
                                      location=(ex, -0.52, 2.26), rotation=(math.radians(90), 0, 0),
                                      col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008, bevel_segments=2))
    for s_idx, (sx, sy) in enumerate([(0.38, -0.56), (-0.38, -0.56), (0.38, 0.35), (-0.38, 0.35)]):
        parts.append(make_v2_box(f"Heli_Seat_{s_idx}", (0.38, 0.38, 0.12), (sx, sy, 0.96),
                                 col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.010))
        parts.append(make_v2_box(f"Heli_Back_{s_idx}", (0.36, 0.10, 0.46), (sx, sy + 0.16, 1.22),
                                 col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.010))
    # Nose spotlight
    parts.append(bc.make_cylinder("Nose_Light", radius=0.09, depth=0.10, vertices=10,
                                  location=(0.0, -1.96, 0.88), rotation=(math.radians(78), 0, 0),
                                  col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.004, bevel_segments=2))

    heli_obj = bc.join_objects(parts, name, origin_world=(0.0, 0.0, 0.0))
    min_z = min((heli_obj.matrix_world @ v.co).z for v in heli_obj.data.vertices)
    if abs(min_z) > 1e-4:
        heli_obj.location.z -= min_z
        bc.set_origin(heli_obj, (0.0, 0.0, 0.0))

    # Level-1 Main_Rotor_Pivot (4 blades)
    mr_parts = [bc.make_cylinder("Main_Hub", radius=0.18, depth=0.14, vertices=12,
                                 location=(0.0, 0.05, 2.92), col=6, row=4,
                                 mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=2)]
    for i in range(4):
        ang = math.radians(i * 90.0)
        mr_parts.append(make_v2_box(
            f"Main_Blade_{i}", (0.22, 3.25, 0.036),
            (math.sin(ang) * 1.72, 0.05 + math.cos(ang) * 1.72, 2.92),
            rotation=(0.0, math.radians(6.0), -ang),
            col=8, row=0, mat_name="MAT_Palette_Metal", bevel_width=0.005
        ))
    bc.join_objects(mr_parts, "Main_Rotor_Pivot", origin_world=(0.0, 0.05, 2.92))

    # Level-1 Tail_Rotor_Pivot (2 blades)
    tr_parts = [bc.make_cylinder("Tail_Hub", radius=0.06, depth=0.12, vertices=10,
                                 location=(0.14, 4.32, 2.28), rotation=(0, math.radians(90), 0),
                                 col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=2)]
    for i in range(2):
        ang = math.radians(i * 180.0)
        tr_parts.append(make_v2_box(
            f"Tail_Blade_{i}", (0.025, 0.09, 0.56),
            (0.18, 4.32, 2.28 + math.cos(ang) * 0.30),
            col=0, row=5, mat_name="MAT_Palette_Metal", bevel_width=0.004
        ))
    bc.join_objects(tr_parts, "Tail_Rotor_Pivot", origin_world=(0.14, 4.32, 2.28))

    # Level-1 Door_Driver_Pivot & Trunk_Pivot (cargo bay door)
    dd = make_v2_box("Heli_Door", (0.10, 0.92, 1.05), (0.86, -0.52, 1.38),
                     col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.012)
    bc.join_objects([dd], "Door_Driver_Pivot", origin_world=(0.86, -0.98, 1.38))

    cd = make_v2_box("Cargo_Door", (0.10, 0.86, 0.96), (0.86, 0.48, 1.38),
                     col=body_col, row=body_row, mat_name="MAT_Palette_Plastic", bevel_width=0.012)
    bc.join_objects([cd], "Trunk_Pivot", origin_world=(0.86, 0.90, 1.38))

    bc.create_empty("Socket_Seat_Driver", location=(0.38, -0.56, 1.08))
    bc.create_empty("Socket_Seat_01", location=(-0.38, -0.56, 1.08))
    bc.create_empty("Socket_Seat_02", location=(0.38, 0.35, 1.08))
    bc.create_empty("Socket_Seat_03", location=(-0.38, 0.35, 1.08))
    bc.create_empty("Trunk_Storage_Anchor", location=(0.0, 0.65, 1.05))
    bc.bake_scene_vertex_colors()
    info = bc.inspect_scene(name)
    _, _, ratio = bc.compute_volume_bbox_ratio()
    out_path = os.path.join(VEHICLES_DIR, f"{name}.fbx")
    bc.export_fbx_unity(out_path)
    return {"name": name, "path": out_path, "tris": info["total_tris"], "ratio": ratio}


FOUR_WHEEL_SPECS = [
    {"name": "VEH_Sedan_A", "style": "sedan", "body_color": (13, 3), "length": 4.36, "width": 1.82,
     "hood_len": 1.38, "cabin_len": 1.76, "trunk_len": 1.02, "body_h": 0.64, "cabin_h": 0.56,
     "clearance": 0.22, "wheel_r": 0.34, "wb_front": -1.32, "wb_rear": 1.30},
    {"name": "VEH_Hatchback_A", "style": "hatch", "body_color": (6, 5), "length": 3.78, "width": 1.74,
     "hood_len": 1.08, "cabin_len": 1.88, "trunk_len": 0.66, "body_h": 0.62, "cabin_h": 0.58,
     "clearance": 0.20, "wheel_r": 0.32, "wb_front": -1.16, "wb_rear": 1.18},
    {"name": "VEH_SUV_A", "style": "suv", "body_color": (9, 3), "length": 4.68, "width": 1.98,
     "hood_len": 1.36, "cabin_len": 2.15, "trunk_len": 0.98, "body_h": 0.78, "cabin_h": 0.68,
     "clearance": 0.34, "wheel_r": 0.42, "wheel_w": 0.26, "wb_front": -1.44, "wb_rear": 1.42},
    {"name": "VEH_SportsCar_A", "style": "sports", "body_color": (15, 1), "length": 4.32, "width": 1.94,
     "hood_len": 1.54, "cabin_len": 1.50, "trunk_len": 1.08, "body_h": 0.54, "cabin_h": 0.48,
     "clearance": 0.16, "wheel_r": 0.33, "wheel_w": 0.26, "wb_front": -1.32, "wb_rear": 1.30},
    {"name": "VEH_LuxurySedan_A", "style": "sedan", "body_color": (15, 0), "length": 4.92, "width": 1.90,
     "hood_len": 1.58, "cabin_len": 2.02, "trunk_len": 1.14, "body_h": 0.64, "cabin_h": 0.56,
     "clearance": 0.22, "wheel_r": 0.35, "wb_front": -1.54, "wb_rear": 1.52},
    {"name": "VEH_Taxi_A", "style": "taxi", "body_color": (0, 5), "length": 4.40, "width": 1.82,
     "hood_len": 1.36, "cabin_len": 1.82, "trunk_len": 1.04, "body_h": 0.64, "cabin_h": 0.58,
     "clearance": 0.22, "wheel_r": 0.34, "wb_front": -1.34, "wb_rear": 1.32},
    {"name": "VEH_FactionCustom_A", "style": "faction", "body_color": (13, 1), "length": 4.62, "width": 1.94,
     "hood_len": 1.56, "cabin_len": 1.78, "trunk_len": 1.08, "body_h": 0.66, "cabin_h": 0.54,
     "clearance": 0.26, "wheel_r": 0.36, "wheel_w": 0.26, "wb_front": -1.42, "wb_rear": 1.40},
    {"name": "VEH_Pickup_A", "style": "pickup", "body_color": (8, 5), "length": 5.05, "width": 1.96,
     "hood_len": 1.42, "cabin_len": 1.48, "trunk_len": 1.95, "body_h": 0.78, "cabin_h": 0.64,
     "clearance": 0.34, "wheel_r": 0.42, "wheel_w": 0.26, "wb_front": -1.52, "wb_rear": 1.56},
    {"name": "VEH_Van_A", "style": "van", "body_color": (14, 5), "length": 4.88, "width": 1.96,
     "hood_len": 0.92, "cabin_len": 2.40, "trunk_len": 1.36, "body_h": 0.82, "cabin_h": 0.92,
     "clearance": 0.28, "wheel_r": 0.38, "wheel_w": 0.24, "wb_front": -1.46, "wb_rear": 1.46},
    {"name": "VEH_BoxTruck_A", "style": "boxtruck", "body_color": (9, 5), "length": 6.10, "width": 2.24,
     "hood_len": 0.68, "cabin_len": 1.32, "trunk_len": 3.85, "body_h": 0.88, "cabin_h": 0.96,
     "clearance": 0.38, "wheel_r": 0.46, "wheel_w": 0.28, "wb_front": -1.96, "wb_rear": 1.88},
    {"name": "VEH_ArmoredVan_A", "style": "armored", "body_color": (14, 0), "length": 5.25, "width": 2.12,
     "hood_len": 1.18, "cabin_len": 2.42, "trunk_len": 1.44, "body_h": 0.88, "cabin_h": 0.88,
     "clearance": 0.36, "wheel_r": 0.44, "wheel_w": 0.28, "wb_front": -1.62, "wb_rear": 1.62},
    {"name": "VEH_CityBus_A", "style": "bus", "body_color": (10, 5), "length": 8.40, "width": 2.42,
     "hood_len": 0.48, "cabin_len": 6.20, "trunk_len": 1.50, "body_h": 0.96, "cabin_h": 1.24,
     "clearance": 0.34, "wheel_r": 0.48, "wheel_w": 0.30, "wb_front": -2.65, "wb_rear": 2.45},
]


def main():
    os.makedirs(VEHICLES_DIR, exist_ok=True)
    results = []

    for spec in FOUR_WHEEL_SPECS:
        results.append(build_four_wheel_vehicle(spec))

    results.append(build_skateboard())
    results.append(build_two_wheeler("VEH_Scooter_A", "scooter", 3, 5))
    results.append(build_two_wheeler("VEH_Bicycle_A", "bicycle", 10, 5))
    results.append(build_two_wheeler("VEH_EBike_A", "ebike", 8, 5))
    results.append(build_two_wheeler("VEH_Moped_A", "moped", 13, 5))
    results.append(build_two_wheeler("VEH_Motorcycle_A", "motorcycle", 6, 5))

    results.append(build_boat("VEH_SmallBoat_A", "small", 3, 2))
    results.append(build_boat("VEH_Speedboat_A", "speed", 0, 15))
    results.append(build_boat("VEH_FishingTrawler_A", "trawler", 12, 3))

    results.append(build_helicopter())

    print("\n=== V5 PHASE 2B: 22 VEHICLES EXPORT SUMMARY ===")
    for r in results:
        ok = (3000 <= r["tris"] <= 9000) and (r["ratio"] < 0.82)
        flag = "PASS" if ok else "CHECK"
        print(f"  [{flag:5s}] {r['name']:22s} | tris={r['tris']:5d} | ratio={r['ratio']:.4f}")


if __name__ == "__main__":
    main()
