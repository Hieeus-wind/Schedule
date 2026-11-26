r"""
V5 Phase 2B Pending Props Builder — Tool_WateringCan_T2.fbx & Tool_WateringCan_T3.fbx.
Preserves Tool_WateringCan_T1.fbx (which passed Phase 2A Art Gate).

Run via Blender 5.3 headless CLI:
    "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" --background --python Pipeline/blender/build_v5_props_extras.py
"""

import math
import os
import sys

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import blender_common as bc
from build_v5_test_env import make_v2_box, make_lathe, make_tube_path

PROPS_DIR = os.path.join(bc.REPO_ROOT, "Assets", "_Project", "Art", "Models", "Props")


def build_watering_can_tier(tier: int):
    bc.reset_scene()
    name = f"Tool_WateringCan_T{tier}"
    parts = []

    if tier == 2:
        # T2: Vintage Copper/Brass Pressurized Garden Watering Can (larger belly, top+rear handles)
        body_col, body_row = 12, 4
        trim_col, trim_row = 9, 4
        body_prof = [
            (0.128, 0.000),
            (0.136, 0.014),
            (0.130, 0.025),
            (0.138, 0.140),
            (0.112, 0.265),
            (0.120, 0.278),
            (0.108, 0.280),
            (0.102, 0.180),
        ]
        spout_pts = [(0.0, -0.105, 0.072), (0.0, -0.230, 0.168), (0.0, -0.355, 0.272)]
        rose_loc = (0.0, -0.378, 0.292)
        rose_r2 = 0.062
        water_z = 0.230
    else:
        # T3: Industrial Brushed-Steel/Teal Precision Sprayer Can w/ wide bar rose & collar
        body_col, body_row = 1, 4
        trim_col, trim_row = 8, 5
        body_prof = [
            (0.135, 0.000),
            (0.145, 0.016),
            (0.138, 0.030),
            (0.132, 0.155),
            (0.122, 0.285),
            (0.132, 0.298),
            (0.118, 0.300),
            (0.110, 0.190),
        ]
        spout_pts = [(0.0, -0.112, 0.080), (0.0, -0.255, 0.182), (0.0, -0.395, 0.290)]
        rose_loc = (0.0, -0.418, 0.310)
        rose_r2 = 0.070
        water_z = 0.245

    parts.append(make_lathe(
        "Can_Body", body_prof, segments=12, scale_xy=(0.88, 1.08),
        col=body_col, row=body_row, mat_name="MAT_Palette_Metal", cap_bottom=True, cap_top=False
    ))
    parts.append(make_v2_box(
        "Splash_Guard", (0.185, 0.125, 0.014), (0.0, -0.062, body_prof[-2][1]),
        col=trim_col, row=trim_row, mat_name="MAT_Palette_Metal", bevel_width=0.004
    ))
    parts.append(make_tube_path(
        "Spout_Tube", spout_pts, radius=0.022, segments=8,
        col=body_col, row=body_row, mat_name="MAT_Palette_Metal"
    ))
    parts.append(make_tube_path(
        "Spout_Strut", [(0.0, -0.115, 0.235), (0.0, -0.275, 0.215)],
        radius=0.008, segments=6, col=trim_col, row=trim_row, mat_name="MAT_Palette_Metal"
    ))
    parts.append(bc.make_cone(
        "Rose_Head", radius1=0.024, radius2=rose_r2, depth=0.068, vertices=10,
        location=rose_loc, rotation=(math.radians(50.0), 0.0, 0.0),
        col=trim_col, row=trim_row, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=2
    ))
    handle_pts = [
        (0.0, -0.085, body_prof[-2][1]),
        (0.0, -0.025, body_prof[-2][1] + 0.095),
        (0.0, 0.095, body_prof[-2][1] + 0.098),
        (0.0, 0.210, body_prof[-2][1] + 0.020),
        (0.0, 0.232, 0.180),
        (0.0, 0.185, 0.082),
        (0.0, 0.125, 0.056),
    ]
    parts.append(make_tube_path(
        "Handle_Loop", handle_pts, radius=0.012, segments=6,
        col=trim_col, row=trim_row, mat_name="MAT_Palette_Metal"
    ))

    bc.join_objects(parts, name, origin_world=(0.0, 0.0, 0.0))

    water_mesh = bc.make_cylinder(
        "Water_Level_Mesh", radius=0.094, depth=0.014, vertices=10,
        location=(0.0, 0.01, water_z), col=1, row=14,
        mat_name="MAT_Palette_Plastic", bevel_width=0.0
    )
    water_mesh.scale = (0.86, 1.04, 1.0)
    bc.set_origin(water_mesh, (0.0, 0.01, water_z))

    bc.create_empty("Grip_Anchor", location=(0.0, 0.220, 0.200))
    bc.create_empty("Spout_Tip_Anchor", location=(rose_loc[0], rose_loc[1] - 0.03, rose_loc[2] + 0.02))

    bc.bake_scene_vertex_colors()
    info = bc.inspect_scene(name)
    _, _, ratio = bc.compute_volume_bbox_ratio()
    out_path = os.path.join(PROPS_DIR, f"{name}.fbx")
    bc.export_fbx_unity(out_path)
    print(f"  [V2 Prop] {name}: tris={info['total_tris']} | ratio={ratio}")
    return {"name": name, "path": out_path, "tris": info["total_tris"], "ratio": ratio}


def main():
    build_watering_can_tier(2)
    build_watering_can_tier(3)


if __name__ == "__main__":
    main()
