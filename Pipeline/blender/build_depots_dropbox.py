"""
Phase 2B Depots (8 types) & Drop Boxes (T1-T3) Builder (Blender 5.3).

Reads Contract/AssetRequests.csv and exports 100% of Assets/_Project/Art/Models/Depots/*.fbx
(all 11 rows: 8 Depot types + DropBox_T1..T3).

Every asset follows #19 rule:
    - Pivot at bottom-center (0, 0, 0), minZ == 0.0
    - Articulated Door_Pivot / Lid_Pivot / Drawer_Pivot as level-1 child of Base
    - Empty Loot_Anchor centered inside storage cavity
    - Simplified UCX_<AssetId> convex hull collider

Run with:
    "C:\\Program Files\\Blender Foundation\\Blender 5.3\\blender.exe" --background --python Pipeline/blender/build_depots_dropbox.py
"""

import csv
import math
import os
import sys
import bpy

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import blender_common as bc

CSV_PATH = os.path.join(bc.REPO_ROOT, "Contract", "AssetRequests.csv")


def _add_ucx(asset_id, size, center):
    ucx = bc.make_box(
        f"UCX_{asset_id}", size=size, location=center,
        col=4, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.0
    )
    bc.set_origin(ucx, (0, 0, 0))
    return ucx


def _finish_depot(base_parts, movable_parts, movable_name, movable_pivot,
                  loot_pos, ucx_size, ucx_center, asset_id):
    base = bc.join_objects(base_parts, "Base", origin_world=(0, 0, 0))
    mov = bc.join_objects(movable_parts, movable_name, origin_world=movable_pivot)
    mov.parent = base
    mov.matrix_parent_inverse = base.matrix_world.inverted()
    bc.create_empty("Loot_Anchor", location=loot_pos, parent=base, display_size=0.14)
    _add_ucx(asset_id, ucx_size, ucx_center)
    bpy.context.view_layer.update()
    return base


def build_station_locker(asset_id):
    bc.reset_scene()
    bc.get_or_create_materials()
    W, D, H = 0.56, 0.52, 1.80
    t = 0.026
    base_parts = [
        bc.make_box("Plinth", (W - 0.01, D - 0.02, 0.10), (0, 0.005, 0.05), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_box("Bot", (W, D, t), (0, 0, 0.10 + t / 2), col=4, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_box("Top", (W, D, t), (0, 0, 1.72 - t / 2), col=4, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_box("Left", (t, D, 1.62), (-W / 2 + t / 2, 0, 0.91), col=4, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_box("Right", (t, D, 1.62), (W / 2 - t / 2, 0, 0.91), col=4, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_box("Back", (W - 2 * t, t, 1.56), (0, D / 2 - t / 2, 0.91), col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005),
        bc.make_box("Cap", (W + 0.02, D + 0.02, 0.08), (0, 0, 1.76), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.010),
        bc.make_box("Shelf", (W - 2 * t - 0.01, D - 0.06, 0.022), (0, 0.015, 0.90), col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005),
        bc.make_box("Stripe", (W - 0.06, 0.012, 0.024), (0, -D / 2 - 0.014, 1.755), col=0, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.004),
    ]
    hx, hy = -W / 2 + t + 0.002, -D / 2 - 0.008
    door_parts = [
        bc.make_box("Door", (0.50, 0.024, 1.56), (0, hy + 0.01, 0.91), col=3, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_box("Handle", (0.020, 0.024, 0.12), (0.18, hy - 0.024, 1.02), col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004),
        bc.make_cylinder("Keyhole", 0.015, 0.014, 10, (0.18, hy - 0.016, 1.12), (math.pi / 2, 0, 0), col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002),
    ]
    for i in range(4):
        door_parts.append(bc.make_box(f"Louver_{i}", (0.30, 0.014, 0.014), (0, hy - 0.006, 1.40 + i * 0.032), (math.radians(28), 0, 0), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002))
    return _finish_depot(base_parts, door_parts, "Door_Pivot", (hx, hy, 0.91), (0, 0, 0.92), (W, D, H), (0, 0, H / 2), asset_id)


def build_loose_brick(asset_id):
    bc.reset_scene()
    bc.get_or_create_materials()
    # Weathered urban brick wall section (0.84 W x 0.36 D x 1.00 H) with recessed stash cavity
    base_parts = [
        bc.make_box("Wall_Bot", (0.84, 0.36, 0.42), (0, 0, 0.21), col=2, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.008),
        bc.make_box("Wall_Top", (0.84, 0.36, 0.40), (0, 0, 0.80), col=2, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.008),
        bc.make_box("Wall_L", (0.28, 0.36, 0.18), (-0.28, 0, 0.51), col=3, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.008),
        bc.make_box("Wall_R", (0.28, 0.36, 0.18), (0.28, 0, 0.51), col=3, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.008),
        bc.make_box("Wall_Back", (0.30, 0.10, 0.20), (0, 0.13, 0.51), col=5, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.005),
        bc.make_box("Cap_Stone", (0.88, 0.40, 0.06), (0, 0, 1.03), col=3, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008),
    ]
    # Loose brick lid that slides out toward -Y
    mov_parts = [
        bc.make_box("Loose_Brick_Face", (0.26, 0.12, 0.16), (0, -0.12, 0.51), col=1, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.008),
        bc.make_box("Chalk_Mark", (0.06, 0.006, 0.014), (0.05, -0.182, 0.52), col=0, row=15, mat_name="MAT_Palette_Matte", bevel_width=0.001),
    ]
    return _finish_depot(base_parts, mov_parts, "Door_Pivot", (0, -0.12, 0.51), (0, 0.01, 0.48), (0.88, 0.40, 1.06), (0, 0, 0.53), asset_id)


def build_park_bin(asset_id):
    bc.reset_scene()
    bc.get_or_create_materials()
    base_parts = [
        bc.make_cylinder("Base_Ring", 0.30, 0.06, 12, (0, 0, 0.03), col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_cylinder("Inner_Liner", 0.24, 0.78, 12, (0, 0, 0.45), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005),
        bc.make_cylinder("Top_Ring", 0.30, 0.05, 12, (0, 0, 0.84), col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005),
    ]
    # Vertical wooden/olive park slats around perimeter
    for i in range(10):
        ang = math.radians(i * 36.0)
        base_parts.append(bc.make_box(
            f"Slat_{i}", (0.09, 0.025, 0.76),
            (math.cos(ang) * 0.285, math.sin(ang) * 0.285, 0.45),
            (0, 0, ang + math.pi / 2),
            col=9, row=3, mat_name="MAT_Palette_Matte", bevel_width=0.004
        ))
    # Hinged domed lid pivoted at rear edge (0, +0.28, 0.87)
    lid_parts = [
        bc.make_cone("Dome_Lid", 0.31, 0.18, 0.18, 12, (0, 0, 0.96), col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_box("Trash_Flap", (0.20, 0.02, 0.09), (0, -0.22, 0.95), (math.radians(-24), 0, 0), col=4, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004),
    ]
    return _finish_depot(base_parts, lid_parts, "Lid_Pivot", (0, 0.28, 0.87), (0, 0, 0.56), (0.62, 0.62, 1.06), (0, 0, 0.53), asset_id)


def build_abandoned_trunk(asset_id):
    bc.reset_scene()
    bc.get_or_create_materials()
    # Rusted rear car trunk stash section on cinder blocks
    base_parts = [
        bc.make_box("Block_L", (0.24, 0.34, 0.22), (-0.56, 0, 0.11), col=4, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008),
        bc.make_box("Block_R", (0.24, 0.34, 0.22), (0.56, 0, 0.11), col=4, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008),
        bc.make_box("Trunk_Floor", (1.56, 0.96, 0.08), (0, 0, 0.26), col=7, row=1, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Wall_L", (0.08, 0.96, 0.44), (-0.74, 0, 0.52), col=8, row=1, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Wall_R", (0.08, 0.96, 0.44), (0.74, 0, 0.52), col=8, row=1, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Wall_Back", (1.56, 0.08, 0.44), (0, 0.44, 0.52), col=7, row=1, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Rear_Bumper", (1.64, 0.14, 0.14), (0, -0.50, 0.34), col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.010),
        bc.make_box("TailLight_L", (0.26, 0.05, 0.12), (-0.56, -0.49, 0.56), col=15, row=1, mat_name="MAT_Palette_Plastic", bevel_width=0.005),
        bc.make_box("TailLight_R", (0.26, 0.05, 0.12), (0.56, -0.49, 0.56), col=15, row=1, mat_name="MAT_Palette_Plastic", bevel_width=0.005),
    ]
    lid_parts = [
        bc.make_box("Trunk_Lid", (1.46, 0.92, 0.06), (0, -0.02, 0.76), col=8, row=1, mat_name="MAT_Palette_Metal", bevel_width=0.010),
        bc.make_box("Key_Badge", (0.10, 0.02, 0.06), (0, -0.48, 0.72), col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003),
    ]
    return _finish_depot(base_parts, lid_parts, "Lid_Pivot", (0, 0.44, 0.76), (0, 0, 0.38), (1.64, 1.12, 0.82), (0, 0, 0.41), asset_id)


def build_front_counter(asset_id):
    bc.reset_scene()
    bc.get_or_create_materials()
    # Front-shop counter with recessed under-counter drop drawer
    base_parts = [
        bc.make_box("Counter_L", (0.42, 0.70, 0.92), (-0.48, 0, 0.46), col=4, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.008),
        bc.make_box("Counter_R", (0.42, 0.70, 0.92), (0.48, 0, 0.46), col=4, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.008),
        bc.make_box("Counter_Back", (0.56, 0.10, 0.92), (0, 0.30, 0.46), col=5, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.008),
        bc.make_box("Counter_Bot", (0.56, 0.70, 0.48), (0, 0, 0.24), col=4, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.008),
        bc.make_box("Counter_Top", (1.44, 0.78, 0.07), (0, 0, 0.955), col=1, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.010),
        bc.make_box("Register_Base", (0.30, 0.26, 0.12), (-0.42, -0.05, 1.05), col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.006),
    ]
    drawer_parts = [
        bc.make_box("Drawer_Box", (0.50, 0.56, 0.28), (0, -0.04, 0.66), col=3, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.006),
        bc.make_box("Drawer_Face", (0.54, 0.03, 0.34), (0, -0.34, 0.68), col=2, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.006),
        bc.make_box("Drawer_Pull", (0.16, 0.03, 0.028), (0, -0.37, 0.72), col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004),
    ]
    return _finish_depot(base_parts, drawer_parts, "Door_Pivot", (0, -0.34, 0.68), (0, -0.04, 0.68), (1.44, 0.78, 1.12), (0, 0, 0.56), asset_id)


def build_sewer_manhole(asset_id):
    bc.reset_scene()
    bc.get_or_create_materials()
    base_parts = [
        bc.make_cylinder("Concrete_Curb", 0.56, 0.10, 14, (0, 0, 0.05), col=4, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.010),
        bc.make_cylinder("Iron_Collar", 0.44, 0.12, 14, (0, 0, 0.07), col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_cylinder("Dark_Shaft", 0.36, 0.04, 12, (0, 0, 0.08), col=9, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.0),
    ]
    lid_parts = [
        bc.make_cylinder("Manhole_Lid", 0.40, 0.045, 14, (0, 0, 0.145), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_box("Rib_X", (0.64, 0.04, 0.014), (0, 0, 0.172), col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002),
        bc.make_box("Rib_Y", (0.04, 0.64, 0.014), (0, 0, 0.172), col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002),
        bc.make_box("Lift_Tab", (0.10, 0.034, 0.022), (0.13, -0.18, 0.175),
                    col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005),
    ]
    return _finish_depot(base_parts, lid_parts, "Lid_Pivot", (0, 0.40, 0.145), (0, 0, 0.10), (1.12, 1.12, 0.18), (0, 0, 0.09), asset_id)


def build_custom_safe(asset_id):
    bc.reset_scene()
    bc.get_or_create_materials()
    W, D, H = 0.62, 0.56, 0.72
    t = 0.055
    base_parts = [
        bc.make_box("Bot", (W, D, t), (0, 0, t / 2), col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Top", (W, D, t), (0, 0, H - t / 2), col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Left", (t, D, H), (-W / 2 + t / 2, 0, H / 2), col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Right", (t, D, H), (W / 2 - t / 2, 0, H / 2), col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Back", (W - 2 * t, t, H - 2 * t), (0, D / 2 - t / 2, H / 2), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006),
    ]
    hx, hy = -W / 2 + t, -D / 2 - 0.01
    door_parts = [
        bc.make_box("Safe_Door", (W - 2 * t - 0.01, 0.05, H - 2 * t - 0.01), (0, hy + 0.025, H / 2), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_cylinder("Wheel_Hub", 0.075, 0.035, 10, (0.06, hy - 0.025, H / 2), (math.pi / 2, 0, 0), col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005),
        bc.make_box("Keypad", (0.11, 0.02, 0.14), (-0.11, hy - 0.012, H / 2 + 0.08), col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.003),
        bc.make_box("Safe_LED", (0.04, 0.01, 0.014), (-0.11, hy - 0.022, H / 2 + 0.13), col=9, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.001),
    ]
    return _finish_depot(base_parts, door_parts, "Door_Pivot", (hx, hy, H / 2), (0, 0, 0.16), (W, D, H), (0, 0, H / 2), asset_id)


def build_faction_crate(asset_id):
    bc.reset_scene()
    bc.get_or_create_materials()
    W, D, H = 0.96, 0.62, 0.56
    t = 0.045
    base_parts = [
        bc.make_box("Bot", (W, D, t), (0, 0, t / 2), col=9, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Front", (W, t, H - 0.08), (0, -D / 2 + t / 2, (H - 0.08) / 2), col=9, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Back", (W, t, H - 0.08), (0, D / 2 - t / 2, (H - 0.08) / 2), col=9, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Left", (t, D, H - 0.08), (-W / 2 + t / 2, 0, (H - 0.08) / 2), col=9, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Right", (t, D, H - 0.08), (W / 2 - t / 2, 0, (H - 0.08) / 2), col=9, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Stencil_Stripe", (0.52, 0.01, 0.08), (0, -D / 2 - 0.005, 0.24), col=0, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.002),
    ]
    lid_parts = [
        bc.make_box("Crate_Lid", (W + 0.03, D + 0.03, 0.08), (0, 0, H - 0.04), col=10, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Latch_L", (0.06, 0.02, 0.09), (-0.28, -D / 2 - 0.018, H - 0.06), col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003),
        bc.make_box("Latch_R", (0.06, 0.02, 0.09), (0.28, -D / 2 - 0.018, H - 0.06), col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003),
    ]
    return _finish_depot(base_parts, lid_parts, "Lid_Pivot", (0, D / 2, H - 0.08), (0, 0, 0.16), (W + 0.03, D + 0.03, H), (0, 0, H / 2), asset_id)


def build_dropbox(asset_id, tier=1):
    bc.reset_scene()
    bc.get_or_create_materials()
    W, D, H = (0.38, 0.28, 0.46) if tier == 1 else ((0.44, 0.34, 0.54) if tier == 2 else (0.50, 0.38, 0.62))
    body_col = {1: (8, 1), 2: (5, 4), 3: (6, 4)}[tier]
    accent_col = {1: (4, 4), 2: (0, 5), 3: (8, 6)}[tier]
    t = 0.028

    base_parts = [
        bc.make_box("Bot", (W, D, t), (0, 0, t / 2), col=body_col[0], row=body_col[1], mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_box("Top", (W + 0.02, D + 0.04, t + 0.02), (0, -0.01, H - t / 2), col=body_col[0], row=body_col[1], mat_name="MAT_Palette_Metal", bevel_width=0.008),
        bc.make_box("Left", (t, D, H), (-W / 2 + t / 2, 0, H / 2), col=body_col[0], row=body_col[1], mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_box("Right", (t, D, H), (W / 2 - t / 2, 0, H / 2), col=body_col[0], row=body_col[1], mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_box("Back", (W - 2 * t, t, H - 2 * t), (0, D / 2 - t / 2, H / 2), col=body_col[0], row=body_col[1], mat_name="MAT_Palette_Metal", bevel_width=0.005),
    ]
    hx, hy = -W / 2 + t, -D / 2 - 0.005
    door_parts = [
        bc.make_box("Front_Door", (W - 2 * t - 0.008, 0.024, H - 2 * t - 0.02), (0, hy + 0.012, H / 2), col=body_col[0], row=body_col[1], mat_name="MAT_Palette_Metal", bevel_width=0.006),
        bc.make_box("Slot_Flap", (W * 0.65, 0.018, 0.055), (0, hy - 0.008, H * 0.78), col=accent_col[0], row=accent_col[1],
                    mat_name="MAT_Emission_Glow" if tier == 3 else "MAT_Palette_Metal", bevel_width=0.004),
    ]
    if tier == 1:
        door_parts.append(bc.make_box("Padlock_Hasp", (0.04, 0.022, 0.06), (W * 0.30, hy - 0.010, H * 0.45), col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003))
    elif tier == 2:
        door_parts.append(bc.make_box("Keypad", (0.09, 0.018, 0.12), (W * 0.24, hy - 0.010, H * 0.48), col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.003))
        door_parts.append(bc.make_box("LED", (0.03, 0.008, 0.012), (W * 0.24, hy - 0.020, H * 0.56), col=1, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.001))
    else:
        door_parts.append(bc.make_box("Bio_Scanner", (0.14, 0.022, 0.14), (0, hy - 0.012, H * 0.45), col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.004))
        door_parts.append(bc.make_box("Scan_Bar", (0.10, 0.008, 0.022), (0, hy - 0.024, H * 0.45), col=8, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.002))

    return _finish_depot(base_parts, door_parts, "Door_Pivot", (hx, hy, H / 2), (0, 0, 0.12), (W + 0.02, D + 0.04, H), (0, 0, H / 2), asset_id)


BUILDERS = {
    "DPT_Station_Locker": build_station_locker,
    "DPT_Loose_Brick": build_loose_brick,
    "DPT_Park_Bin": build_park_bin,
    "DPT_Abandoned_Trunk": build_abandoned_trunk,
    "DPT_Front_Counter": build_front_counter,
    "DPT_Sewer_Manhole": build_sewer_manhole,
    "DPT_Custom_Safe": build_custom_safe,
    "DPT_Faction_Crate": build_faction_crate,
    "DropBox_T1": lambda aid: build_dropbox(aid, tier=1),
    "DropBox_T2": lambda aid: build_dropbox(aid, tier=2),
    "DropBox_T3": lambda aid: build_dropbox(aid, tier=3),
}


def main():
    with open(CSV_PATH, encoding="utf-8") as f:
        rows = [r for r in csv.DictReader(f) if "Models/Depots/" in r["outputPath"]]

    exported = 0
    for r in rows:
        asset_id = r["assetId"]
        out_path = os.path.join(bc.REPO_ROOT, r["outputPath"])
        fn = BUILDERS.get(asset_id, build_faction_crate)
        bc.build_budgeted_model(r, lambda: fn(asset_id))
        bc.export_fbx_unity(out_path)
        exported += 1

    print(f"\n[build_depots_dropbox] SUCCESS: Exported {exported} Depot/DropBox FBX files.")


if __name__ == "__main__":
    main()
