"""
Phase 2A Test Batch Environment, Prop & Machine Builder (Blender 5.3).

Generates and exports 4 Unity-ready FBX assets:
    1. Assets/_Project/Art/Models/Props/Phone_Tier1.fbx
    2. Assets/_Project/Art/Models/Depots/Depot_StationLocker.fbx
    3. Assets/_Project/Art/Models/Buildings/House_ApartmentModule_A.fbx
    4. Assets/_Project/Art/Models/Machines/MCH_MixingStation_T2.fbx

Run with:
    "C:\\Program Files\\Blender Foundation\\Blender 5.3\\blender.exe" --background --python Pipeline/blender/build_test_batch_env.py
"""

import json
import math
import os
import sys
import bpy
import bmesh
from mathutils import Matrix

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import blender_common as bc


# ---------------------------------------------------------------------------
# 1. Phone_Tier1.fbx (300 - 1,000 tris)
# ---------------------------------------------------------------------------
def build_phone_tier1():
    bc.reset_scene()
    bc.get_or_create_materials()

    parts = []

    # Main stylized chunky phone body (width=0.076, depth=0.012, height=0.154)
    # Pivot will be at palm grip center (0, 0, 0)
    body = bc.make_box(
        "Phone_Chassis",
        size=(0.076, 0.012, 0.154),
        location=(0.0, 0.0, 0.008),
        col=15, row=5,  # Matte black plastic
        mat_name="MAT_Palette_Plastic",
        bevel_width=0.004, bevel_segments=2,
    )
    parts.append(body)

    # Protective rubberized bumper rails (left, right, top, bottom) for chunky silhouette
    bumper_l = bc.make_box(
        "Bumper_L", size=(0.005, 0.0135, 0.146), location=(-0.0385, 0.0, 0.008),
        col=14, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.0018, bevel_segments=1
    )
    bumper_r = bc.make_box(
        "Bumper_R", size=(0.005, 0.0135, 0.146), location=(0.0385, 0.0, 0.008),
        col=14, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.0018, bevel_segments=1
    )
    bumper_t = bc.make_box(
        "Bumper_T", size=(0.076, 0.0135, 0.005), location=(0.0, 0.0, 0.085),
        col=14, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.0018, bevel_segments=1
    )
    bumper_b = bc.make_box(
        "Bumper_B", size=(0.076, 0.0135, 0.005), location=(0.0, 0.0, -0.069),
        col=14, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.0018, bevel_segments=1
    )
    parts.extend([bumper_l, bumper_r, bumper_t, bumper_b])

    # Side buttons: Power (+X), Volume Up/Down (-X)
    btn_power = bc.make_box(
        "Btn_Power", size=(0.0035, 0.004, 0.016), location=(0.0415, 0.0, 0.032),
        col=3, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.0008, bevel_segments=1
    )
    btn_vol_up = bc.make_box(
        "Btn_VolUp", size=(0.0035, 0.004, 0.014), location=(-0.0415, 0.0, 0.044),
        col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0008, bevel_segments=1
    )
    btn_vol_dn = bc.make_box(
        "Btn_VolDn", size=(0.0035, 0.004, 0.014), location=(-0.0415, 0.0, 0.025),
        col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0008, bevel_segments=1
    )
    parts.extend([btn_power, btn_vol_up, btn_vol_dn])

    # Front earpiece speaker slot & selfie camera dot (facing -Y)
    earpiece = bc.make_box(
        "Earpiece", size=(0.018, 0.002, 0.003), location=(0.0, -0.0062, 0.077),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0005, bevel_segments=1
    )
    selfie_cam = bc.make_cylinder(
        "Selfie_Cam", radius=0.0025, depth=0.0015, vertices=8,
        location=(-0.018, -0.0062, 0.077), rotation=(math.pi / 2, 0.0, 0.0),
        col=14, row=8, mat_name="MAT_Palette_Plastic", bevel_width=0.0
    )
    # Home bar / chin bezel accent
    chin_bar = bc.make_box(
        "Chin_Bar", size=(0.022, 0.0018, 0.0032), location=(0.0, -0.0062, -0.060),
        col=3, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0005, bevel_segments=1
    )
    parts.extend([earpiece, selfie_cam, chin_bar])

    # Bottom USB-C port bezel
    usb_port = bc.make_box(
        "USB_Port", size=(0.012, 0.0045, 0.0025), location=(0.0, 0.0, -0.0715),
        col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0005, bevel_segments=1
    )
    parts.append(usb_port)

    # Rear stylized accent band & grip ribs (+Y side)
    back_stripe = bc.make_box(
        "Back_Stripe", size=(0.068, 0.0018, 0.022), location=(0.0, 0.0062, -0.026),
        col=3, row=3, mat_name="MAT_Palette_Plastic", bevel_width=0.0006, bevel_segments=1
    )
    parts.append(back_stripe)

    # Rear single camera bump + metallic ring + dark lens + flash LED (+Y side)
    cam_island = bc.make_box(
        "Cam_Island", size=(0.024, 0.004, 0.032), location=(-0.018, 0.0072, 0.056),
        col=8, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.0018, bevel_segments=1
    )
    cam_ring = bc.make_cylinder(
        "Cam_Ring", radius=0.0085, depth=0.0035, vertices=12,
        location=(-0.018, 0.0092, 0.061), rotation=(math.pi / 2, 0.0, 0.0),
        col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0008, bevel_segments=1
    )
    cam_lens = bc.make_cylinder(
        "Cam_Lens", radius=0.0058, depth=0.002, vertices=10,
        location=(-0.018, 0.0105, 0.061), rotation=(math.pi / 2, 0.0, 0.0),
        col=14, row=8, mat_name="MAT_Palette_Plastic", bevel_width=0.0
    )
    cam_flash = bc.make_cylinder(
        "Cam_Flash", radius=0.0028, depth=0.002, vertices=8,
        location=(-0.018, 0.0092, 0.046), rotation=(math.pi / 2, 0.0, 0.0),
        col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0
    )
    parts.extend([cam_island, cam_ring, cam_lens, cam_flash])

    phone_body = bc.join_objects(parts, "Phone_Tier1_Body", origin_world=(0.0, 0.0, 0.0))

    # Separate Screen_Quad with clean unflipped planar 0..1 UV facing -Y
    screen_mesh = bpy.data.meshes.new("Screen_Quad_Mesh")
    screen_obj = bpy.data.objects.new("Screen_Quad", screen_mesh)
    bpy.context.collection.objects.link(screen_obj)

    w_half = 0.0325
    z_bot = -0.054
    z_top = 0.071
    y_front = -0.0068  # slightly proud of body front (-0.006) to prevent z-fighting

    bm = bmesh.new()
    # Counter-clockwise when viewed from -Y -> normal points to (0, -1, 0)
    v0 = bm.verts.new((-w_half, y_front, z_bot))
    v1 = bm.verts.new((w_half, y_front, z_bot))
    v2 = bm.verts.new((w_half, y_front, z_top))
    v3 = bm.verts.new((-w_half, y_front, z_top))
    bm.faces.new((v0, v1, v2, v3))
    bm.to_mesh(screen_mesh)
    bm.free()

    bc.set_flat_shading(screen_obj)
    bc.assign_planar_uv(screen_obj, mat_name="MAT_Phone_Screen", u_axis="X", v_axis="Z",
                        flip_u=False, flip_v=False)
    screen_obj.parent = phone_body

    info = bc.inspect_scene("Phone_Tier1")
    out_path = os.path.join(
        bc.REPO_ROOT, "Assets", "_Project", "Art", "Models", "Props", "Phone_Tier1.fbx"
    )
    bc.export_fbx_unity(out_path)
    return info, out_path


# ---------------------------------------------------------------------------
# 2. Depot_StationLocker.fbx (800 - 3,500 tris)
# ---------------------------------------------------------------------------
def build_depot_station_locker():
    bc.reset_scene()
    bc.get_or_create_materials()

    # Locker dimensions: 0.56 W x 0.52 D x 1.80 H, front at y = -0.26, bottom at z = 0.0
    W, D, H = 0.56, 0.52, 1.80
    wall_t = 0.026
    plinth_h = 0.10
    top_cap_z = 1.72

    base_parts = []

    # Heavy dark-steel plinth base
    plinth = bc.make_box(
        "Plinth", size=(W - 0.01, D - 0.02, plinth_h), location=(0.0, 0.005, plinth_h / 2.0),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=1
    )
    base_parts.append(plinth)

    # Hollow cabinet shell (bottom, top, left, right, back)
    shell_h = top_cap_z - plinth_h
    shell_cz = plinth_h + shell_h / 2.0

    # Bottom floor panel
    base_parts.append(bc.make_box(
        "Shell_Bottom", size=(W, D, wall_t), location=(0.0, 0.0, plinth_h + wall_t / 2.0),
        col=4, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=1
    ))
    # Top panel
    base_parts.append(bc.make_box(
        "Shell_Top", size=(W, D, wall_t), location=(0.0, 0.0, top_cap_z - wall_t / 2.0),
        col=4, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=1
    ))
    # Left & Right walls
    base_parts.append(bc.make_box(
        "Shell_Left", size=(wall_t, D, shell_h), location=(-W / 2.0 + wall_t / 2.0, 0.0, shell_cz),
        col=4, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=1
    ))
    base_parts.append(bc.make_box(
        "Shell_Right", size=(wall_t, D, shell_h), location=(W / 2.0 - wall_t / 2.0, 0.0, shell_cz),
        col=4, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=1
    ))
    # Back wall
    base_parts.append(bc.make_box(
        "Shell_Back", size=(W - 2 * wall_t, wall_t, shell_h - 2 * wall_t),
        location=(0.0, D / 2.0 - wall_t / 2.0, shell_cz),
        col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005, bevel_segments=1
    ))

    # Sloped top dust-cap cornice
    cap = bc.make_box(
        "Top_Cap", size=(W + 0.02, D + 0.02, 0.075), location=(0.0, 0.0, top_cap_z + 0.0375),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.010, bevel_segments=1
    )
    base_parts.append(cap)

    # Interior galvanized shelves (main loot shelf at z=0.90, upper parcel shelf at z=1.38)
    inner_w = W - 2 * wall_t - 0.004
    inner_d = D - wall_t - 0.04
    for idx, sz in enumerate((0.90, 1.38)):
        base_parts.append(bc.make_box(
            f"Shelf_{idx}", size=(inner_w, inner_d, 0.022),
            location=(0.0, 0.015, sz),
            col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005, bevel_segments=1
        ))

    # Side vertical bumper trim strips & bolts
    for sx in (-W / 2.0 - 0.004, W / 2.0 + 0.004):
        base_parts.append(bc.make_box(
            "Side_Trim", size=(0.012, 0.045, shell_h - 0.06),
            location=(sx, -D / 2.0 + 0.035, shell_cz),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=1
        ))

    # Recessed front door stop lip (top & right & bottom)
    base_parts.append(bc.make_box(
        "Frame_Header", size=(W + 0.01, 0.028, 0.045),
        location=(0.0, -D / 2.0 - 0.004, top_cap_z - 0.022),
        col=5, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.005, bevel_segments=1
    ))
    # Yellow station header stripe
    base_parts.append(bc.make_box(
        "Station_Stripe", size=(W - 0.06, 0.012, 0.024),
        location=(0.0, -D / 2.0 - 0.014, top_cap_z + 0.035),
        col=0, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.004, bevel_segments=1
    ))

    base_obj = bc.join_objects(base_parts, "Base", origin_world=(0.0, 0.0, 0.0))

    # --- Articulated Door_Pivot (pivoted EXACTLY at left hinge edge) ---
    hinge_x = -W / 2.0 + wall_t + 0.002   # -0.252
    hinge_y = -D / 2.0 - 0.008            # -0.268
    door_w = W - 2 * wall_t - 0.008       # 0.500
    door_h = shell_h - 2 * wall_t - 0.010 # 1.558
    door_cz = shell_cz
    door_cx = hinge_x + door_w / 2.0

    door_parts = []
    # Main door panel
    door_parts.append(bc.make_box(
        "Door_Panel", size=(door_w, 0.024, door_h),
        location=(door_cx, hinge_y + 0.010, door_cz),
        col=3, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=1
    ))
    # Outer raised frame ribs on door front
    door_parts.append(bc.make_box(
        "Door_Frame_L", size=(0.028, 0.010, door_h - 0.04),
        location=(hinge_x + 0.022, hinge_y - 0.003, door_cz),
        col=4, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.003, bevel_segments=1
    ))
    door_parts.append(bc.make_box(
        "Door_Frame_R", size=(0.028, 0.010, door_h - 0.04),
        location=(hinge_x + door_w - 0.022, hinge_y - 0.003, door_cz),
        col=4, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.003, bevel_segments=1
    ))

    # Vent louvers (5 upper + 5 lower angled metal slats)
    for group_z in (1.44, 0.34):
        for i in range(5):
            lz = group_z + (i - 2) * 0.032
            door_parts.append(bc.make_box(
                f"Louver_{group_z}_{i}", size=(0.30, 0.014, 0.014),
                location=(door_cx, hinge_y - 0.006, lz),
                rotation=(math.radians(28.0), 0.0, 0.0),
                col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002, bevel_segments=1
            ))

    # Station locker number badge plate
    door_parts.append(bc.make_box(
        "Number_Badge_Frame", size=(0.14, 0.010, 0.065),
        location=(door_cx, hinge_y - 0.006, 1.58),
        col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003, bevel_segments=1
    ))
    door_parts.append(bc.make_box(
        "Number_Badge_Plate", size=(0.115, 0.008, 0.045),
        location=(door_cx, hinge_y - 0.010, 1.58),
        col=0, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.002, bevel_segments=1
    ))

    # Recessed handle housing, pull handle & keyhole cylinder on right side
    handle_x = hinge_x + door_w - 0.068
    handle_z = 1.04
    door_parts.append(bc.make_box(
        "Handle_Plate", size=(0.068, 0.014, 0.19),
        location=(handle_x, hinge_y - 0.006, handle_z),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=1
    ))
    # Pull handle bar + standoffs
    door_parts.append(bc.make_box(
        "Handle_Bar", size=(0.018, 0.018, 0.11),
        location=(handle_x, hinge_y - 0.034, handle_z - 0.025),
        col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=1
    ))
    for sz_off in (-0.065, 0.015):
        door_parts.append(bc.make_box(
            "Handle_Mount", size=(0.018, 0.028, 0.018),
            location=(handle_x, hinge_y - 0.020, handle_z + sz_off),
            col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003, bevel_segments=1
        ))
    # Brass keyhole cylinder
    door_parts.append(bc.make_cylinder(
        "Keyhole_Cyl", radius=0.015, depth=0.014, vertices=10,
        location=(handle_x, hinge_y - 0.016, handle_z + 0.058),
        rotation=(math.pi / 2, 0.0, 0.0),
        col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002, bevel_segments=1
    ))

    # 3 Hinge barrels centered directly on hinge axis (hinge_x, hinge_y)
    for hz in (0.34, 0.91, 1.48):
        door_parts.append(bc.make_cylinder(
            f"Hinge_{hz}", radius=0.011, depth=0.065, vertices=8,
            location=(hinge_x, hinge_y, hz),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002, bevel_segments=1
        ))

    door_obj = bc.join_objects(door_parts, "Door_Pivot", origin_world=(hinge_x, hinge_y, door_cz))
    door_obj.parent = base_obj
    door_obj.matrix_parent_inverse = base_obj.matrix_world.inverted()

    # Empty Loot_Anchor centered inside compartment right above main shelf (z=0.90 + 0.011)
    bc.create_empty("Loot_Anchor", location=(0.0, 0.0, 0.92), parent=base_obj, display_size=0.14)

    # Simplified convex collider UCX_Depot_StationLocker
    ucx = bc.make_box(
        "UCX_Depot_StationLocker",
        size=(W, D, H),
        location=(0.0, 0.0, H / 2.0),
        col=4, row=0, mat_name="MAT_Palette_Matte",
        bevel_width=0.0,
    )
    bc.set_origin(ucx, (0.0, 0.0, 0.0))

    info = bc.inspect_scene("Depot_StationLocker")
    out_path = os.path.join(
        bc.REPO_ROOT, "Assets", "_Project", "Art", "Models", "Depots", "Depot_StationLocker.fbx"
    )
    bc.export_fbx_unity(out_path)
    return info, out_path


# ---------------------------------------------------------------------------
# 3. House_ApartmentModule_A.fbx (Complete NPCHomeDoor Apartment Facade)
# ---------------------------------------------------------------------------
def build_house_apartment_module_a():
    bc.reset_scene()
    bc.get_or_create_materials()

    # Facade module: Width 4.40m, Depth 1.30m (main wall y = -0.35..+0.45), Height 3.80m
    # Front wall face is at y = -0.35m; Door sits in recessed alcove at y = -0.22m.
    # Stoop platform is at z = 0.18m (2 crisp steps of 0.09m).
    W = 4.40
    H = 3.80
    stoop_h = 0.18
    wall_y_front = -0.35
    wall_depth = 0.80
    wall_yc = wall_y_front + wall_depth / 2.0  # +0.05

    facade_parts = []

    # 1. Concrete foundation plinth across base (split around doorway opening)
    facade_parts.append(bc.make_box(
        "Foundation_L", size=(1.68, wall_depth + 0.06, 0.44),
        location=(-1.36, wall_yc - 0.02, 0.22),
        col=3, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.010, bevel_segments=1
    ))
    facade_parts.append(bc.make_box(
        "Foundation_R", size=(1.68, wall_depth + 0.06, 0.44),
        location=(1.36, wall_yc - 0.02, 0.22),
        col=3, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.010, bevel_segments=1
    ))
    facade_parts.append(bc.make_box(
        "Foundation_Back", size=(1.10, 0.45, 0.44),
        location=(0.0, 0.22, 0.22),
        col=4, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008, bevel_segments=1
    ))

    # 2. Brick wall sections (warm Schedule I brick reds)
    # Left solid brick wall (x = -2.20 .. -0.52, z = 0.44 .. 3.48)
    facade_parts.append(bc.make_box(
        "Brick_Wall_L", size=(1.68, wall_depth, 3.04),
        location=(-1.36, wall_yc, 1.96),
        col=2, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.010, bevel_segments=1
    ))
    # Header brick wall above door (x = -0.52 .. +0.52, z = 2.30 .. 3.48)
    facade_parts.append(bc.make_box(
        "Brick_Wall_DoorHeader", size=(1.04, wall_depth, 1.18),
        location=(0.0, wall_yc, 2.89),
        col=2, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.010, bevel_segments=1
    ))
    # Rear backing wall behind door alcove (so module isn't open to void)
    facade_parts.append(bc.make_box(
        "Alcove_Back_Wall", size=(1.08, 0.16, 2.12),
        location=(0.0, 0.37, 1.24),
        col=5, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008, bevel_segments=1
    ))

    # Right brick wall around window opening (window x = +0.86 .. +1.84, z = 1.26 .. 2.38)
    # Pier between door and window (x = +0.52 .. +0.86)
    facade_parts.append(bc.make_box(
        "Brick_Pier_Mid", size=(0.34, wall_depth, 3.04),
        location=(0.69, wall_yc, 1.96),
        col=2, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.010, bevel_segments=1
    ))
    # Far right pier (x = +1.84 .. +2.20)
    facade_parts.append(bc.make_box(
        "Brick_Pier_FarR", size=(0.36, wall_depth, 3.04),
        location=(2.02, wall_yc, 1.96),
        col=2, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.010, bevel_segments=1
    ))
    # Below window (x = +0.86 .. +1.84, z = 0.44 .. 1.26)
    facade_parts.append(bc.make_box(
        "Brick_Under_Win", size=(0.98, wall_depth, 0.82),
        location=(1.35, wall_yc, 0.85),
        col=2, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.010, bevel_segments=1
    ))
    # Above window (x = +0.86 .. +1.84, z = 2.38 .. 3.48)
    facade_parts.append(bc.make_box(
        "Brick_Over_Win", size=(0.98, wall_depth, 1.10),
        location=(1.35, wall_yc, 2.93),
        col=2, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.010, bevel_segments=1
    ))
    # Window recess backing wall
    facade_parts.append(bc.make_box(
        "Win_Back_Wall", size=(1.04, 0.16, 1.20),
        location=(1.35, 0.37, 1.82),
        col=6, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008, bevel_segments=1
    ))

    # 3. Architectural accents: Corner brick quoins, concrete belt course, chunky cornice
    for qz in (0.70, 1.15, 1.60, 2.05, 2.50, 2.95):
        for qx in (-2.16, 2.16):
            facade_parts.append(bc.make_box(
                f"Quoin_{qx}_{qz}", size=(0.14, 0.10, 0.22),
                location=(qx, wall_y_front - 0.02, qz),
                col=3, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.008, bevel_segments=1
            ))

    # Concrete belt course above foundation
    facade_parts.append(bc.make_box(
        "Belt_L", size=(1.74, 0.12, 0.08), location=(-1.36, wall_y_front - 0.02, 0.46),
        col=1, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008, bevel_segments=1
    ))
    facade_parts.append(bc.make_box(
        "Belt_R", size=(1.74, 0.12, 0.08), location=(1.36, wall_y_front - 0.02, 0.46),
        col=1, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008, bevel_segments=1
    ))

    # Upper roofline cornice + projecting lip + dentil blocks
    facade_parts.append(bc.make_box(
        "Cornice_Base", size=(W + 0.08, wall_depth + 0.14, 0.16),
        location=(0.0, wall_yc - 0.05, 3.56),
        col=2, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.012, bevel_segments=1
    ))
    facade_parts.append(bc.make_box(
        "Cornice_Top", size=(W + 0.18, wall_depth + 0.28, 0.16),
        location=(0.0, wall_yc - 0.12, 3.72),
        col=1, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.012, bevel_segments=1
    ))
    for i in range(-5, 6):
        facade_parts.append(bc.make_box(
            f"Dentil_{i}", size=(0.14, 0.12, 0.10),
            location=(i * 0.38, wall_y_front - 0.10, 3.44),
            col=2, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.006, bevel_segments=1
        ))

    # 4. Window trim: stone sill, stone lintel, frame & mullions
    win_cx, win_cz = 1.35, 1.82
    facade_parts.append(bc.make_box(
        "Win_Sill", size=(1.14, 0.18, 0.09), location=(win_cx, wall_y_front - 0.05, 1.24),
        col=1, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008, bevel_segments=1
    ))
    facade_parts.append(bc.make_box(
        "Win_Lintel", size=(1.14, 0.16, 0.12), location=(win_cx, wall_y_front - 0.04, 2.42),
        col=1, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008, bevel_segments=1
    ))
    # Dark wood/metal window outer casing + cross mullions
    facade_parts.append(bc.make_box(
        "Win_Mullion_V", size=(0.045, 0.05, 1.10), location=(win_cx, wall_y_front + 0.06, win_cz),
        col=14, row=11, mat_name="MAT_Palette_Matte", bevel_width=0.004, bevel_segments=1
    ))
    facade_parts.append(bc.make_box(
        "Win_Mullion_H", size=(0.98, 0.05, 0.045), location=(win_cx, wall_y_front + 0.06, win_cz + 0.05),
        col=14, row=11, mat_name="MAT_Palette_Matte", bevel_width=0.004, bevel_segments=1
    ))

    # 5. Concrete stoop stairs & iron handrails
    # Top landing (z=0.0..0.18, y=-0.35..-1.05)
    facade_parts.append(bc.make_box(
        "Stoop_Landing", size=(1.46, 0.72, stoop_h),
        location=(0.0, -0.70, stoop_h / 2.0),
        col=3, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.010, bevel_segments=1
    ))
    # Lower step (z=0.0..0.09, y=-1.05..-1.35)
    facade_parts.append(bc.make_box(
        "Stoop_Step1", size=(1.46, 0.34, stoop_h / 2.0),
        location=(0.0, -1.20, stoop_h / 4.0),
        col=2, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008, bevel_segments=1
    ))
    # Iron handrails on left and right of stoop
    for sx in (-0.68, 0.68):
        facade_parts.append(bc.make_cylinder(
            f"Rail_Post_Back_{sx}", radius=0.020, depth=0.86, vertices=8,
            location=(sx, -0.48, stoop_h + 0.43),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
        ))
        facade_parts.append(bc.make_cylinder(
            f"Rail_Post_Front_{sx}", radius=0.020, depth=0.86, vertices=8,
            location=(sx, -1.26, 0.09 + 0.43),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
        ))
        facade_parts.append(bc.make_box(
            f"Rail_Bar_{sx}", size=(0.042, 0.84, 0.036),
            location=(sx, -0.87, 0.99),
            rotation=(math.radians(7.0), 0.0, 0.0),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005, bevel_segments=1
        ))

    # 6. Porch wall lantern + exterior drainpipe
    facade_parts.append(bc.make_box(
        "Lantern_Mount", size=(0.09, 0.09, 0.14), location=(0.68, wall_y_front - 0.04, 2.08),
        col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005, bevel_segments=1
    ))
    facade_parts.append(bc.make_box(
        "Lantern_Glow", size=(0.095, 0.095, 0.14), location=(0.68, wall_y_front - 0.12, 2.04),
        col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.005, bevel_segments=1
    ))
    facade_parts.append(bc.make_box(
        "Lantern_Cap", size=(0.14, 0.14, 0.045), location=(0.68, wall_y_front - 0.12, 2.13),
        col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005, bevel_segments=1
    ))

    # Exterior vertical drainpipe on far left
    facade_parts.append(bc.make_cylinder(
        "Drainpipe", radius=0.042, depth=3.45, vertices=10,
        location=(-1.96, wall_y_front - 0.055, 1.74),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
    ))
    for bz in (0.75, 1.85, 2.95):
        facade_parts.append(bc.make_box(
            f"Pipe_Bracket_{bz}", size=(0.13, 0.09, 0.035),
            location=(-1.96, wall_y_front - 0.045, bz),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
        ))

    # Door overhang canopy
    facade_parts.append(bc.make_box(
        "Door_Canopy", size=(1.50, 0.56, 0.11), location=(0.0, wall_y_front - 0.26, 2.48),
        col=14, row=11, mat_name="MAT_Palette_Matte", bevel_width=0.010, bevel_segments=1
    ))

    building_obj = bc.join_objects(facade_parts, "Building_Facade", origin_world=(0.0, 0.0, 0.0))

    # --- Door_Frame (separate static mesh) ---
    frame_parts = []
    frame_y = -0.24
    # Left jamb, Right jamb, Header, Threshold
    frame_parts.append(bc.make_box(
        "Jamb_L", size=(0.09, 0.24, 2.12), location=(-0.50, frame_y, stoop_h + 1.06),
        col=14, row=11, mat_name="MAT_Palette_Matte", bevel_width=0.008, bevel_segments=1
    ))
    frame_parts.append(bc.make_box(
        "Jamb_R", size=(0.09, 0.24, 2.12), location=(0.50, frame_y, stoop_h + 1.06),
        col=14, row=11, mat_name="MAT_Palette_Matte", bevel_width=0.008, bevel_segments=1
    ))
    frame_parts.append(bc.make_box(
        "Frame_Top", size=(1.12, 0.26, 0.11), location=(0.0, frame_y, stoop_h + 2.12),
        col=14, row=11, mat_name="MAT_Palette_Matte", bevel_width=0.008, bevel_segments=1
    ))
    frame_parts.append(bc.make_box(
        "Threshold", size=(1.04, 0.26, 0.035), location=(0.0, frame_y, stoop_h + 0.0175),
        col=4, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005, bevel_segments=1
    ))
    door_frame_obj = bc.join_objects(frame_parts, "Door_Frame", origin_world=(0.0, 0.0, 0.0))
    door_frame_obj.parent = building_obj

    # --- Door_Pivot (pivoted at left hinge edge for 0->85 deg clean swing) ---
    hinge_x = -0.452
    hinge_y = -0.27
    door_w = 0.904
    door_h = 2.02
    door_cz = stoop_h + 0.035 + door_h / 2.0  # 1.225
    door_cx = hinge_x + door_w / 2.0          # 0.0

    door_parts = []
    # Main wooden/painted apartment door leaf
    door_parts.append(bc.make_box(
        "Door_Leaf", size=(door_w, 0.055, door_h),
        location=(door_cx, hinge_y + 0.0275, door_cz),
        col=4, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.007, bevel_segments=1
    ))
    # Stylized upper & lower raised moldings
    door_parts.append(bc.make_box(
        "Door_Panel_Top", size=(0.64, 0.018, 0.68),
        location=(door_cx, hinge_y - 0.005, 1.72),
        col=5, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.006, bevel_segments=1
    ))
    door_parts.append(bc.make_box(
        "Door_Panel_Bot", size=(0.64, 0.018, 0.64),
        location=(door_cx, hinge_y - 0.005, 0.72),
        col=5, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.006, bevel_segments=1
    ))
    # Brass bottom kickplate
    door_parts.append(bc.make_box(
        "Door_Kickplate", size=(door_w - 0.04, 0.010, 0.16),
        location=(door_cx, hinge_y - 0.003, stoop_h + 0.12),
        col=10, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003, bevel_segments=1
    ))
    # Brass doorknob + deadbolt plate on right side
    knob_x = hinge_x + door_w - 0.10
    door_parts.append(bc.make_box(
        "Lock_Backplate", size=(0.065, 0.014, 0.22),
        location=(knob_x, hinge_y - 0.007, 1.15),
        col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=1
    ))
    door_parts.append(bc.make_cylinder(
        "Doorknob_Stem", radius=0.014, depth=0.045, vertices=8,
        location=(knob_x, hinge_y - 0.028, 1.10), rotation=(math.pi / 2, 0.0, 0.0),
        col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002
    ))
    door_parts.append(bc.make_cylinder(
        "Doorknob_Head", radius=0.030, depth=0.028, vertices=10,
        location=(knob_x, hinge_y - 0.055, 1.10), rotation=(math.pi / 2, 0.0, 0.0),
        col=8, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))
    door_parts.append(bc.make_cylinder(
        "Deadbolt_Cyl", radius=0.018, depth=0.016, vertices=8,
        location=(knob_x, hinge_y - 0.018, 1.21), rotation=(math.pi / 2, 0.0, 0.0),
        col=10, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002
    ))
    # Peephole dark recess frame on door at z = 1.55m
    door_parts.append(bc.make_box(
        "Peephole_Frame", size=(0.18, 0.016, 0.085),
        location=(door_cx, hinge_y - 0.008, 1.55),
        col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=1
    ))
    # 3 Hinges along hinge axis
    for hz in (0.50, 1.22, 1.94):
        door_parts.append(bc.make_cylinder(
            f"Door_Hinge_{hz}", radius=0.012, depth=0.08, vertices=8,
            location=(hinge_x, hinge_y, hz),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002
        ))

    door_pivot_obj = bc.join_objects(
        door_parts, "Door_Pivot", origin_world=(hinge_x, hinge_y, door_cz)
    )
    door_pivot_obj.parent = building_obj
    door_pivot_obj.matrix_parent_inverse = building_obj.matrix_world.inverted()

    # --- Peephole_Slide (separate sliding metal shutter at 1.55m eye height) ---
    peep_parts = [
        bc.make_box(
            "Peephole_Plate", size=(0.14, 0.012, 0.058),
            location=(door_cx, hinge_y - 0.018, 1.55),
            col=3, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003, bevel_segments=1
        ),
        bc.make_box(
            "Peephole_Tab", size=(0.022, 0.018, 0.036),
            location=(door_cx + 0.052, hinge_y - 0.026, 1.55),
            col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003, bevel_segments=1
        ),
    ]
    peephole_obj = bc.join_objects(
        peep_parts, "Peephole_Slide", origin_world=(door_cx, hinge_y - 0.018, 1.55)
    )
    # Parent directly to building_obj (level-1 child) to avoid Blender FBX
    # bake_space_transform=True double-axis-swap bug on level-2 grandchildren.
    peephole_obj.parent = building_obj
    peephole_obj.matrix_parent_inverse = building_obj.matrix_world.inverted()
    bpy.context.view_layer.update()

    # --- Door_Number_Plate (separate mesh mounted next to door) ---
    plate_pos = (-0.72, wall_y_front - 0.016, 1.72)
    plate_parts = [
        bc.make_box(
            "Plate_Back", size=(0.20, 0.018, 0.11), location=plate_pos,
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=1
        ),
        bc.make_box(
            "Plate_Face", size=(0.165, 0.012, 0.078),
            location=(plate_pos[0], plate_pos[1] - 0.008, plate_pos[2]),
            col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003, bevel_segments=1
        ),
    ]
    plate_obj = bc.join_objects(plate_parts, "Door_Number_Plate", origin_world=plate_pos)
    plate_obj.parent = building_obj
    plate_obj.matrix_parent_inverse = building_obj.matrix_world.inverted()

    # --- Window_Glow_Mesh (separate mesh with MAT_Emission_Glow) ---
    win_glow = bc.make_box(
        "Window_Glow_Mesh", size=(0.94, 0.024, 1.08),
        location=(win_cx, wall_y_front + 0.12, win_cz),
        col=1, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0
    )
    bc.set_origin(win_glow, (win_cx, wall_y_front + 0.12, win_cz))
    win_glow.parent = building_obj
    win_glow.matrix_parent_inverse = building_obj.matrix_world.inverted()

    # --- Required Empty Anchors ---
    bc.create_empty("Doorstep_Anchor", location=(0.0, -0.76, stoop_h), parent=building_obj, display_size=0.22)
    bc.create_empty("Player_Knock_Anchor", location=(0.0, -1.55, 0.0), parent=building_obj, display_size=0.22)
    bc.create_empty("DropBox_Mount", location=(-1.12, wall_y_front - 0.02, 1.15), parent=building_obj, display_size=0.18)

    info = bc.inspect_scene("House_ApartmentModule_A")
    out_path = os.path.join(
        bc.REPO_ROOT, "Assets", "_Project", "Art", "Models", "Buildings", "House_ApartmentModule_A.fbx"
    )
    bc.export_fbx_unity(out_path)
    return info, out_path


# ---------------------------------------------------------------------------
# 4. MCH_MixingStation_T2.fbx (500 - 3,000 tris)
# ---------------------------------------------------------------------------
def build_mch_mixing_station_t2():
    bc.reset_scene()
    bc.get_or_create_materials()

    # Industrial T2 Mixing Station: ~1.36m W x 0.88m D x 1.54m H, pivot bottom-center (0,0,0)
    parts = []

    # 1. Heavy steel tubular frame & leveling feet
    frame_w, frame_d, table_z = 1.12, 0.74, 0.68
    leg_positions = [
        (-frame_w / 2.0 + 0.05, -frame_d / 2.0 + 0.05),
        (frame_w / 2.0 - 0.05, -frame_d / 2.0 + 0.05),
        (-frame_w / 2.0 + 0.05, frame_d / 2.0 - 0.05),
        (frame_w / 2.0 - 0.05, frame_d / 2.0 - 0.05),
    ]
    for i, (lx, ly) in enumerate(leg_positions):
        # Rubber foot
        parts.append(bc.make_cylinder(
            f"Foot_{i}", radius=0.042, depth=0.035, vertices=8,
            location=(lx, ly, 0.0175),
            col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.004
        ))
        # Vertical steel leg
        parts.append(bc.make_box(
            f"Leg_{i}", size=(0.065, 0.065, table_z - 0.03),
            location=(lx, ly, 0.035 + (table_z - 0.03) / 2.0),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=1
        ))

    # Lower cross-shelf & main work deck
    parts.append(bc.make_box(
        "Lower_Shelf", size=(frame_w - 0.06, frame_d - 0.06, 0.035),
        location=(0.0, 0.0, 0.22),
        col=4, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006, bevel_segments=1
    ))
    parts.append(bc.make_box(
        "Main_Deck", size=(frame_w + 0.06, frame_d + 0.06, 0.065),
        location=(0.0, 0.0, table_z),
        col=4, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.008, bevel_segments=1
    ))
    # Safety yellow bumper stripe along front deck edge
    parts.append(bc.make_box(
        "Front_Safety_Bar", size=(frame_w + 0.02, 0.024, 0.042),
        location=(0.0, -frame_d / 2.0 - 0.036, table_z),
        col=0, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.005, bevel_segments=1
    ))

    # 2. Under-deck electric drive motor & cooling fins
    parts.append(bc.make_cylinder(
        "Drive_Motor", radius=0.145, depth=0.34, vertices=12,
        location=(-0.05, 0.02, 0.40), rotation=(0.0, math.pi / 2, 0.0),
        col=13, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.008
    ))
    parts.append(bc.make_cylinder(
        "Motor_Gearbox", radius=0.11, depth=0.22, vertices=10,
        location=(0.0, 0.02, 0.56),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
    ))

    # 3. Central stainless-steel mixing drum (hollow open-top look via rim + inner bowl)
    drum_cx, drum_cy = -0.02, 0.02
    drum_z_base = table_z + 0.032
    # Outer drum cylinder
    parts.append(bc.make_cylinder(
        "Drum_Body", radius=0.29, depth=0.46, vertices=16,
        location=(drum_cx, drum_cy, drum_z_base + 0.23),
        col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.010
    ))
    # Dark recessed interior cavity disk near top so blades read clearly
    parts.append(bc.make_cylinder(
        "Drum_Inner_Dark", radius=0.255, depth=0.02, vertices=16,
        location=(drum_cx, drum_cy, drum_z_base + 0.455),
        col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0
    ))
    # Heavy top flange ring (made of 8 segments or raised collar)
    parts.append(bc.make_cylinder(
        "Drum_Rim_Top", radius=0.315, depth=0.045, vertices=16,
        location=(drum_cx, drum_cy, drum_z_base + 0.455),
        col=3, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
    ))
    # Clamp reinforcement bands around drum
    for bz in (drum_z_base + 0.14, drum_z_base + 0.34):
        parts.append(bc.make_cylinder(
            f"Drum_Band_{bz}", radius=0.302, depth=0.032, vertices=16,
            location=(drum_cx, drum_cy, bz),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
        ))
    # Front viewing porthole bezel + glowing cyan interior indicator
    parts.append(bc.make_cylinder(
        "Porthole_Bezel", radius=0.095, depth=0.036, vertices=12,
        location=(drum_cx, drum_cy - 0.285, drum_z_base + 0.24),
        rotation=(math.pi / 2, 0.0, 0.0),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))
    parts.append(bc.make_cylinder(
        "Porthole_Glass", radius=0.072, depth=0.016, vertices=12,
        location=(drum_cx, drum_cy - 0.300, drum_z_base + 0.24),
        rotation=(math.pi / 2, 0.0, 0.0),
        col=8, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0
    ))

    # 4. Left-side overhead ingredient hopper & feed chute
    parts.append(bc.make_box(
        "Hopper_Post", size=(0.06, 0.06, 0.68),
        location=(-0.44, 0.14, table_z + 0.34),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
    ))
    parts.append(bc.make_cone(
        "Hopper_Funnel", radius1=0.085, radius2=0.22, depth=0.28, vertices=10,
        location=(-0.42, 0.02, 1.36),
        col=3, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.008
    ))
    parts.append(bc.make_cylinder(
        "Hopper_Feed_Pipe", radius=0.065, depth=0.34, vertices=10,
        location=(-0.31, 0.02, 1.18), rotation=(0.0, math.radians(-52.0), 0.0),
        col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))

    # 5. Right-side output discharge chute & catch tray
    parts.append(bc.make_box(
        "Output_Chute", size=(0.28, 0.16, 0.10),
        location=(0.38, 0.02, table_z + 0.13),
        rotation=(0.0, math.radians(18.0), 0.0),
        col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
    ))
    parts.append(bc.make_box(
        "Output_Tray", size=(0.30, 0.32, 0.045),
        location=(0.54, 0.02, table_z + 0.02),
        col=3, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
    ))

    # 6. Front-right angled industrial control panel with dials, E-stop & LEDs
    ctrl_x, ctrl_y, ctrl_z = 0.42, -0.34, 1.04
    parts.append(bc.make_box(
        "Ctrl_Stand", size=(0.07, 0.07, 0.36),
        location=(ctrl_x, ctrl_y + 0.04, table_z + 0.18),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))
    parts.append(bc.make_box(
        "Ctrl_Box", size=(0.32, 0.14, 0.28),
        location=(ctrl_x, ctrl_y, ctrl_z),
        rotation=(math.radians(-22.0), 0.0, 0.0),
        col=14, row=3, mat_name="MAT_Palette_Plastic", bevel_width=0.008, bevel_segments=1
    ))
    # 3 Rotary Dials
    for idx, dx in enumerate((-0.09, -0.02, 0.05)):
        parts.append(bc.make_cylinder(
            f"Dial_{idx}", radius=0.022, depth=0.028, vertices=8,
            location=(ctrl_x + dx, ctrl_y - 0.078, ctrl_z - 0.03),
            rotation=(math.radians(68.0), 0.0, 0.0),
            col=15 if idx != 1 else 0, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.003
        ))
    # Emergency Stop button (red)
    parts.append(bc.make_cylinder(
        "EStop_Btn", radius=0.026, depth=0.032, vertices=10,
        location=(ctrl_x + 0.10, ctrl_y - 0.082, ctrl_z + 0.055),
        rotation=(math.radians(68.0), 0.0, 0.0),
        col=6, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.004
    ))
    # Status LEDs (green + amber glow)
    parts.append(bc.make_cylinder(
        "LED_Active", radius=0.013, depth=0.016, vertices=8,
        location=(ctrl_x - 0.09, ctrl_y - 0.092, ctrl_z + 0.068),
        rotation=(math.radians(68.0), 0.0, 0.0),
        col=9, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0
    ))
    parts.append(bc.make_cylinder(
        "LED_Warn", radius=0.013, depth=0.016, vertices=8,
        location=(ctrl_x - 0.045, ctrl_y - 0.092, ctrl_z + 0.068),
        rotation=(math.radians(68.0), 0.0, 0.0),
        col=1, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0
    ))

    # 7. Rear power junction box
    parts.append(bc.make_box(
        "Power_Box", size=(0.18, 0.12, 0.22),
        location=(0.44, frame_d / 2.0 + 0.03, 0.44),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
    ))
    parts.append(bc.make_cylinder(
        "Power_Plug", radius=0.028, depth=0.05, vertices=8,
        location=(0.44, frame_d / 2.0 + 0.10, 0.44),
        rotation=(math.pi / 2, 0.0, 0.0),
        col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.003
    ))

    machine_obj = bc.join_objects(parts, "MCH_MixingStation_T2_Body", origin_world=(0.0, 0.0, 0.0))

    # --- Spinning Mixer_Blade_Pivot (centered on drum vertical axis) ---
    blade_pivot_pos = (drum_cx, drum_cy, drum_z_base + 0.46)
    blade_parts = []
    # Central shaft & top cap nut
    blade_parts.append(bc.make_cylinder(
        "Blade_Shaft", radius=0.032, depth=0.22, vertices=10,
        location=(drum_cx, drum_cy, drum_z_base + 0.50),
        col=0, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
    ))
    blade_parts.append(bc.make_cylinder(
        "Blade_CapNut", radius=0.048, depth=0.038, vertices=6,
        location=(drum_cx, drum_cy, drum_z_base + 0.61),
        col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
    ))
    # 3 angled industrial agitator paddles spaced 120 deg apart
    for i in range(3):
        ang = math.radians(i * 120.0)
        px = drum_cx + math.cos(ang) * 0.125
        py = drum_cy + math.sin(ang) * 0.125
        blade_parts.append(bc.make_box(
            f"Mixer_Blade_{i}", size=(0.20, 0.024, 0.085),
            location=(px, py, drum_z_base + 0.51),
            rotation=(math.radians(22.0), 0.0, ang),
            col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004, bevel_segments=1
        ))

    blade_obj = bc.join_objects(blade_parts, "Mixer_Blade_Pivot", origin_world=blade_pivot_pos)
    blade_obj.parent = machine_obj
    blade_obj.matrix_parent_inverse = machine_obj.matrix_world.inverted()

    # --- Required Empty Sockets ---
    bc.create_empty("Input_Socket_01", location=(-0.42, 0.02, 1.52), parent=machine_obj, display_size=0.14)
    bc.create_empty("Output_Socket_01", location=(0.54, 0.02, table_z + 0.08), parent=machine_obj, display_size=0.14)
    bc.create_empty("Worker_Stand_Anchor", location=(0.0, -0.95, 0.0), parent=machine_obj, display_size=0.20)
    bc.create_empty("Power_Socket", location=(0.44, frame_d / 2.0 + 0.13, 0.44), parent=machine_obj, display_size=0.12)

    info = bc.inspect_scene("MCH_MixingStation_T2")
    out_path = os.path.join(
        bc.REPO_ROOT, "Assets", "_Project", "Art", "Models", "Machines", "MCH_MixingStation_T2.fbx"
    )
    bc.export_fbx_unity(out_path)
    return info, out_path


def main():
    results = []
    for builder in (
        build_phone_tier1,
        build_depot_station_locker,
        build_house_apartment_module_a,
        build_mch_mixing_station_t2,
    ):
        info, path = builder()
        info["output_path"] = path
        results.append(info)

    print("\n=== PHASE 2A ENVIRONMENT TEST BATCH SUMMARY ===")
    print(json.dumps(results, indent=2))


if __name__ == "__main__":
    main()
