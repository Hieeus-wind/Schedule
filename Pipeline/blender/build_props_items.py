"""
Phase 2B Props, Items, Phones, Charging Dock & Vehicles Builder (Blender 5.3).

Reads Contract/AssetRequests.csv and exports 100% of Assets/_Project/Art/Models/Props/*.fbx
(all 99 CSV rows) PLUS the Charging Dock and 7 Vehicles requested in Phase 2B.

Run with:
    "C:\\Program Files\\Blender Foundation\\Blender 5.3\\blender.exe" --background --python Pipeline/blender/build_props_items.py
"""

import csv
import math
import os
import sys
import bpy
import bmesh

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import blender_common as bc

CSV_PATH = os.path.join(bc.REPO_ROOT, "Contract", "AssetRequests.csv")
PROPS_DIR = os.path.join(bc.REPO_ROOT, "Assets", "_Project", "Art", "Models", "Props")


# ---------------------------------------------------------------------------
# Reusable stylized prop archetype builders
# ---------------------------------------------------------------------------

def _make_screen_quad(name, w_half, z_bot, z_top, y_front, parent):
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    bm = bmesh.new()
    v0 = bm.verts.new((-w_half, y_front, z_bot))
    v1 = bm.verts.new((w_half, y_front, z_bot))
    v2 = bm.verts.new((w_half, y_front, z_top))
    v3 = bm.verts.new((-w_half, y_front, z_top))
    bm.faces.new((v0, v1, v2, v3))
    bm.to_mesh(mesh)
    bm.free()
    bc.set_flat_shading(obj)
    bc.assign_planar_uv(obj, mat_name="MAT_Phone_Screen", u_axis="X", v_axis="Z")
    obj.parent = parent
    return obj


def build_smartphone(asset_id, tier=1, broken=False, refurb=False):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = []
    # Tier visual differentiation
    body_col = {1: (15, 5), 2: (13, 3), 3: (6, 4)}[tier]
    trim_col = {1: (14, 0), 2: (2, 4), 3: (9, 4)}[tier]
    if refurb:
        body_col = (3, 3)
        trim_col = (1, 4)
    if broken:
        body_col = (7, 0)
        trim_col = (8, 1)

    w = 0.076 + (tier - 1) * 0.003
    h = 0.154 + (tier - 1) * 0.005
    d = 0.012 if tier < 3 else 0.014

    parts.append(bc.make_box(
        "Chassis", size=(w, d, h), location=(0, 0, 0.008),
        col=body_col[0], row=body_col[1],
        mat_name="MAT_Palette_Metal" if tier == 3 else "MAT_Palette_Plastic",
        bevel_width=0.004, bevel_segments=2
    ))
    # Side bumper rails
    for sx in (-w / 2 - 0.001, w / 2 + 0.001):
        parts.append(bc.make_box(
            "Rail", size=(0.004, d + 0.0015, h - 0.008), location=(sx, 0, 0.008),
            col=trim_col[0], row=trim_col[1],
            mat_name="MAT_Palette_Metal" if tier >= 2 else "MAT_Palette_Matte",
            bevel_width=0.0015
        ))
    # Power & volume buttons
    parts.append(bc.make_box(
        "Btn_Pwr", size=(0.003, 0.004, 0.016), location=(w / 2 + 0.003, 0, 0.032),
        col=3, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.0008
    ))
    for vz in (0.044, 0.024):
        parts.append(bc.make_box(
            "Btn_Vol", size=(0.003, 0.004, 0.013), location=(-w / 2 - 0.003, 0, vz),
            col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0008
        ))
    # Rear camera island + 1/2/3 lenses
    cam_h = 0.024 + tier * 0.009
    parts.append(bc.make_box(
        "Cam_Bump", size=(0.026, 0.004, cam_h), location=(-0.018, d / 2 + 0.0015, 0.056),
        col=8, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.0015
    ))
    for i in range(tier):
        lz = 0.064 - i * 0.015
        parts.append(bc.make_cylinder(
            f"LensRing_{i}", radius=0.0068, depth=0.003, vertices=10,
            location=(-0.018, d / 2 + 0.0035, lz), rotation=(math.pi / 2, 0, 0),
            col=trim_col[0], row=trim_col[1], mat_name="MAT_Palette_Metal", bevel_width=0.0006
        ))
        parts.append(bc.make_cylinder(
            f"Lens_{i}", radius=0.0045, depth=0.002, vertices=8,
            location=(-0.018, d / 2 + 0.0045, lz), rotation=(math.pi / 2, 0, 0),
            col=14, row=8, mat_name="MAT_Palette_Plastic", bevel_width=0.0
        ))
    if broken:
        # Diagonal crack bar across screen front
        parts.append(bc.make_box(
            "Crack_Line", size=(0.055, 0.002, 0.003), location=(0.004, -d / 2 - 0.0014, 0.015),
            rotation=(0, math.radians(38), 0),
            col=10, row=15, mat_name="MAT_Palette_Matte", bevel_width=0.0
        ))

    body = bc.join_objects(parts, f"{asset_id}_Body", origin_world=(0, 0, 0))
    _make_screen_quad("Screen_Quad", w * 0.43, -h * 0.36, h * 0.46, -d / 2 - 0.0008, body)
    return body


def build_burner_phone(asset_id):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = []
    # Chunky candybar brick phone
    parts.append(bc.make_box(
        "Burner_Body", size=(0.054, 0.018, 0.128), location=(0, 0, 0.006),
        col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.004, bevel_segments=1
    ))
    # Stubby antenna nub on top right
    parts.append(bc.make_cylinder(
        "Antenna", radius=0.005, depth=0.024, vertices=8,
        location=(0.018, 0.002, 0.080),
        col=8, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.001
    ))
    # Earpiece speaker
    parts.append(bc.make_box(
        "Speaker", size=(0.018, 0.002, 0.004), location=(0, -0.0095, 0.062),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0005
    ))
    # D-Pad nav ring
    parts.append(bc.make_box(
        "Nav_Pad", size=(0.022, 0.003, 0.014), location=(0, -0.0095, 0.006),
        col=3, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.001
    ))
    # 12 raised T9 keypad buttons (3 cols x 4 rows)
    for r in range(4):
        for c in range(3):
            bx = (c - 1) * 0.014
            bz = -0.010 - r * 0.011
            parts.append(bc.make_box(
                f"Key_{r}_{c}", size=(0.0105, 0.0035, 0.0075),
                location=(bx, -0.0098, bz),
                col=2, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.001
            ))
    body = bc.join_objects(parts, f"{asset_id}_Body", origin_world=(0, 0, 0))
    _make_screen_quad("Screen_Quad", 0.020, 0.018, 0.054, -0.0096, body)
    return body


def build_charging_dock(asset_id):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = [
        bc.make_box("Dock_Base", size=(0.11, 0.10, 0.024), location=(0, 0, 0.012),
                    col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.005),
        bc.make_box("Dock_Backrest", size=(0.088, 0.018, 0.095), location=(0, 0.028, 0.062),
                    rotation=(math.radians(-16), 0, 0),
                    col=14, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.004),
        bc.make_box("Dock_FrontLip", size=(0.090, 0.016, 0.020), location=(0, -0.026, 0.030),
                    col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003),
        bc.make_box("USB_Pin", size=(0.012, 0.005, 0.012), location=(0, -0.004, 0.028),
                    col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.001),
    ]
    body = bc.join_objects(parts, f"{asset_id}_Body", origin_world=(0, 0, 0))
    led = bc.make_box("LED_Mesh", size=(0.028, 0.004, 0.006), location=(0, -0.050, 0.012),
                      col=9, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.001)
    bc.set_origin(led, (0, -0.050, 0.012))
    led.parent = body
    bc.create_empty("Dock_Slot_Point", location=(0, -0.004, 0.092), parent=body, display_size=0.06)
    return body


def build_pouch_bag(asset_id, main_col, accent_col, size=(0.13, 0.05, 0.17), mat="MAT_Palette_Plastic"):
    bc.reset_scene()
    bc.get_or_create_materials()
    w, d, h = size
    parts = [
        # Main plump pouch body
        bc.make_box("Pouch_Body", size=(w, d, h * 0.78), location=(0, 0, h * 0.39),
                    col=main_col[0], row=main_col[1], mat_name=mat, bevel_width=0.010, bevel_segments=2),
        # Tapered top zip collar
        bc.make_box("Zip_Header", size=(w * 0.96, d * 0.36, h * 0.22), location=(0, 0, h * 0.87),
                    col=main_col[0], row=main_col[1], mat_name=mat, bevel_width=0.003),
        # Zip seal strip
        bc.make_box("Zip_Line", size=(w * 0.98, d * 0.44, 0.008), location=(0, 0, h * 0.81),
                    col=accent_col[0], row=accent_col[1], mat_name="MAT_Palette_Plastic", bevel_width=0.002),
        # Front label patch
        bc.make_box("Front_Label", size=(w * 0.68, 0.006, h * 0.38), location=(0, -d / 2 - 0.001, h * 0.42),
                    col=accent_col[0], row=accent_col[1], mat_name="MAT_Palette_Matte", bevel_width=0.002),
    ]
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_jar_or_vial(asset_id, body_col, lid_col, label_col, radius=0.052, height=0.14):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = [
        bc.make_cylinder("Jar_Body", radius=radius, depth=height * 0.76, vertices=12,
                         location=(0, 0, height * 0.38),
                         col=body_col[0], row=body_col[1], mat_name="MAT_Palette_Plastic", bevel_width=0.006),
        bc.make_cylinder("Jar_Neck", radius=radius * 0.78, depth=height * 0.12, vertices=12,
                         location=(0, 0, height * 0.80),
                         col=body_col[0], row=body_col[1], mat_name="MAT_Palette_Plastic", bevel_width=0.003),
        bc.make_cylinder("Jar_Lid", radius=radius * 0.86, depth=height * 0.16, vertices=12,
                         location=(0, 0, height * 0.92),
                         col=lid_col[0], row=lid_col[1], mat_name="MAT_Palette_Metal", bevel_width=0.004),
        bc.make_cylinder("Jar_Label", radius=radius + 0.0025, depth=height * 0.38, vertices=12,
                         location=(0, 0, height * 0.40),
                         col=label_col[0], row=label_col[1], mat_name="MAT_Palette_Matte", bevel_width=0.001),
    ]
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_bottle(asset_id, glass_col, label_col, cap_col=(9, 4)):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = [
        bc.make_cylinder("Bottle_Base", radius=0.044, depth=0.16, vertices=12,
                         location=(0, 0, 0.08),
                         col=glass_col[0], row=glass_col[1], mat_name="MAT_Palette_Plastic", bevel_width=0.006),
        bc.make_cone("Bottle_Shoulder", radius1=0.044, radius2=0.018, depth=0.055, vertices=12,
                     location=(0, 0, 0.185),
                     col=glass_col[0], row=glass_col[1], mat_name="MAT_Palette_Plastic", bevel_width=0.003),
        bc.make_cylinder("Bottle_Neck", radius=0.017, depth=0.065, vertices=10,
                         location=(0, 0, 0.242),
                         col=glass_col[0], row=glass_col[1], mat_name="MAT_Palette_Plastic", bevel_width=0.002),
        bc.make_cylinder("Bottle_Cap", radius=0.020, depth=0.024, vertices=10,
                         location=(0, 0, 0.282),
                         col=cap_col[0], row=cap_col[1], mat_name="MAT_Palette_Metal", bevel_width=0.003),
        bc.make_cylinder("Bottle_Label", radius=0.0465, depth=0.075, vertices=12,
                         location=(0, 0, 0.095),
                         col=label_col[0], row=label_col[1], mat_name="MAT_Palette_Matte", bevel_width=0.001),
    ]
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_barrel(asset_id):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = [
        bc.make_cylinder("Barrel_Core", radius=0.15, depth=0.38, vertices=12,
                         location=(0, 0, 0.19), col=4, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.012),
        bc.make_cylinder("Hoop_Bot", radius=0.156, depth=0.024, vertices=12,
                         location=(0, 0, 0.07), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003),
        bc.make_cylinder("Hoop_Top", radius=0.156, depth=0.024, vertices=12,
                         location=(0, 0, 0.31), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003),
        bc.make_cylinder("Spigot", radius=0.016, depth=0.06, vertices=8,
                         location=(0, -0.165, 0.10), rotation=(math.pi / 2, 0, 0),
                         col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003),
    ]
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_can(asset_id, body_col, stripe_col):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = [
        bc.make_cylinder("Can_Body", radius=0.034, depth=0.125, vertices=12,
                         location=(0, 0, 0.0625),
                         col=body_col[0], row=body_col[1], mat_name="MAT_Palette_Metal", bevel_width=0.004),
        bc.make_cylinder("Can_Stripe", radius=0.0355, depth=0.038, vertices=12,
                         location=(0, 0, 0.070),
                         col=stripe_col[0], row=stripe_col[1], mat_name="MAT_Palette_Plastic", bevel_width=0.001),
        bc.make_cylinder("Can_Rim", radius=0.031, depth=0.008, vertices=12,
                         location=(0, 0, 0.127),
                         col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002),
        bc.make_box("Pull_Tab", size=(0.012, 0.020, 0.003), location=(0, -0.005, 0.132),
                    col=0, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0006),
    ]
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_can_case(asset_id):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = [
        bc.make_box("Tray", size=(0.24, 0.16, 0.055), location=(0, 0, 0.0275),
                    col=8, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.005),
    ]
    for ix in (-0.072, 0.0, 0.072):
        for iy in (-0.038, 0.038):
            parts.append(bc.make_cylinder(
                f"Can_{ix}_{iy}", radius=0.032, depth=0.12, vertices=10,
                location=(ix, iy, 0.075), col=8, row=5, mat_name="MAT_Palette_Metal", bevel_width=0.003
            ))
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_crystal_cluster(asset_id, crystal_col, glow=False):
    bc.reset_scene()
    bc.get_or_create_materials()
    mat = "MAT_Emission_Glow" if glow else "MAT_Palette_Plastic"
    parts = [
        bc.make_cylinder("Base_Rock", radius=0.075, depth=0.038, vertices=7,
                         location=(0, 0, 0.019), col=5, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.006),
        bc.make_cone("Spire_Main", radius1=0.036, radius2=0.004, depth=0.16, vertices=6,
                     location=(0, 0, 0.10), rotation=(math.radians(8), math.radians(-6), 0),
                     col=crystal_col[0], row=crystal_col[1], mat_name=mat, bevel_width=0.003),
        bc.make_cone("Spire_L", radius1=0.026, radius2=0.003, depth=0.115, vertices=6,
                     location=(-0.032, -0.012, 0.078), rotation=(math.radians(-14), math.radians(-24), 0.5),
                     col=crystal_col[0], row=crystal_col[1], mat_name=mat, bevel_width=0.002),
        bc.make_cone("Spire_R", radius1=0.024, radius2=0.003, depth=0.105, vertices=6,
                     location=(0.030, 0.016, 0.072), rotation=(math.radians(18), math.radians(22), -0.4),
                     col=crystal_col[0], row=crystal_col[1], mat_name=mat, bevel_width=0.002),
    ]
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_powder_tub(asset_id, powder_col, tub_col=(14, 5)):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = [
        bc.make_cylinder("Tub_Wall", radius=0.068, depth=0.095, vertices=12,
                         location=(0, 0, 0.0475), col=tub_col[0], row=tub_col[1],
                         mat_name="MAT_Palette_Plastic", bevel_width=0.005),
        bc.make_cone("Powder_Mound", radius1=0.060, radius2=0.018, depth=0.038, vertices=10,
                     location=(0, 0, 0.105), col=powder_col[0], row=powder_col[1],
                     mat_name="MAT_Palette_Matte", bevel_width=0.004),
        bc.make_cylinder("Tub_Band", radius=0.070, depth=0.034, vertices=12,
                         location=(0, 0, 0.048), col=powder_col[0], row=powder_col[1],
                         mat_name="MAT_Palette_Plastic", bevel_width=0.002),
    ]
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_blister_or_tablet(asset_id, pill_col, single_tablet=False):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = []
    if single_tablet:
        parts.append(bc.make_cylinder(
            "Tablet", radius=0.032, depth=0.018, vertices=18,
            location=(0, 0, 0.009), col=pill_col[0], row=pill_col[1],
            mat_name="MAT_Palette_Plastic", bevel_width=0.004
        ))
        parts.append(bc.make_box(
            "Score_Line", size=(0.048, 0.004, 0.003), location=(0, 0, 0.0185),
            col=4, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.0005
        ))
    else:
        parts.append(bc.make_box(
            "Foil_Card", size=(0.11, 0.075, 0.006), location=(0, 0, 0.003),
            col=14, row=13, mat_name="MAT_Palette_Metal", bevel_width=0.002
        ))
        for ix in (-0.032, 0.0, 0.032):
            for iy in (-0.018, 0.018):
                parts.append(bc.make_cylinder(
                    f"Pill_{ix}_{iy}", radius=0.011, depth=0.014, vertices=10,
                    location=(ix, iy, 0.011), col=pill_col[0], row=pill_col[1],
                    mat_name="MAT_Palette_Plastic", bevel_width=0.004
                ))
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_botanical_bundle(asset_id, leaf_col, accent_col):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = [
        bc.make_cylinder("Stem", radius=0.010, depth=0.14, vertices=8,
                         location=(0, 0, 0.07), col=13, row=10, mat_name="MAT_Palette_Matte", bevel_width=0.002),
    ]
    for i in range(6):
        ang = math.radians(i * 60.0)
        z = 0.065 + (i % 3) * 0.032
        parts.append(bc.make_box(
            f"Leaf_{i}", size=(0.095, 0.038, 0.012),
            location=(math.cos(ang) * 0.045, math.sin(ang) * 0.045, z),
            rotation=(math.radians(18), math.radians(-22), ang),
            col=leaf_col[0], row=leaf_col[1], mat_name="MAT_Palette_Matte", bevel_width=0.004
        ))
    parts.append(bc.make_cylinder(
        "Tie_Band", radius=0.016, depth=0.016, vertices=8,
        location=(0, 0, 0.042), col=accent_col[0], row=accent_col[1],
        mat_name="MAT_Palette_Matte", bevel_width=0.002
    ))
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_cigar_prop(asset_id, is_box=False, filled=True):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = []
    if is_box:
        parts.append(bc.make_box("Box_Base", size=(0.22, 0.15, 0.048), location=(0, 0, 0.024),
                                 col=4, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.005))
        parts.append(bc.make_box("Box_Lid", size=(0.225, 0.155, 0.014), location=(0, 0.015, 0.055),
                                 rotation=(math.radians(-18 if filled else 0), 0, 0),
                                 col=3, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.004))
        parts.append(bc.make_box("Clasp", size=(0.034, 0.012, 0.022), location=(0, -0.078, 0.034),
                                 col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002))
        if filled:
            for ix in (-0.068, -0.034, 0.0, 0.034, 0.068):
                parts.append(bc.make_cylinder(
                    f"Cigar_{ix}", radius=0.011, depth=0.125, vertices=8,
                    location=(ix, 0, 0.048), rotation=(math.pi / 2, 0, 0),
                    col=5, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.002
                ))
    else:
        parts.append(bc.make_cylinder("Cigar_Roll", radius=0.012, depth=0.15, vertices=10,
                                      location=(0, 0, 0.012), rotation=(math.pi / 2, 0, 0),
                                      col=5, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.003))
        parts.append(bc.make_cylinder("Cigar_Band", radius=0.0132, depth=0.022, vertices=10,
                                      location=(0, -0.025, 0.012), rotation=(math.pi / 2, 0, 0),
                                      col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.001))
        parts.append(bc.make_cylinder("Wrapper_Cap", radius=0.0122, depth=0.016, vertices=10,
                                      location=(0, 0.070, 0.012), rotation=(math.pi / 2, 0, 0),
                                      col=4, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.005))
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_box_or_envelope(asset_id, mode="shipping"):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = []
    if mode == "envelope":
        parts.append(bc.make_box("Env_Body", size=(0.22, 0.13, 0.016), location=(0, 0, 0.008),
                                 col=2, row=13, mat_name="MAT_Palette_Matte", bevel_width=0.003))
        parts.append(bc.make_box("Env_Flap", size=(0.21, 0.06, 0.006), location=(0, 0.028, 0.018),
                                 col=3, row=13, mat_name="MAT_Palette_Matte", bevel_width=0.002))
        parts.append(bc.make_cylinder("Wax_Seal", radius=0.016, depth=0.006, vertices=10,
                                      location=(0, -0.002, 0.021), col=5, row=13,
                                      mat_name="MAT_Palette_Plastic", bevel_width=0.001))
        parts.append(bc.make_box("Cash_Edge", size=(0.14, 0.06, 0.008), location=(0.04, 0.045, 0.011),
                                 col=0, row=13, mat_name="MAT_Palette_Matte", bevel_width=0.001))
    elif mode == "apparel":
        parts.append(bc.make_box("Box", size=(0.34, 0.26, 0.10), location=(0, 0, 0.05),
                                 col=14, row=5, mat_name="MAT_Palette_Matte", bevel_width=0.006))
        parts.append(bc.make_box("Ribbon_X", size=(0.35, 0.03, 0.106), location=(0, 0, 0.05),
                                 col=12, row=1, mat_name="MAT_Palette_Plastic", bevel_width=0.002))
        parts.append(bc.make_box("Ribbon_Y", size=(0.03, 0.27, 0.106), location=(0, 0, 0.05),
                                 col=12, row=1, mat_name="MAT_Palette_Plastic", bevel_width=0.002))
    else:
        parts.append(bc.make_box("Carton", size=(0.36, 0.28, 0.26), location=(0, 0, 0.13),
                                 col=8, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.008))
        parts.append(bc.make_box("Tape_Top", size=(0.368, 0.055, 0.006), location=(0, 0, 0.262),
                                 col=8, row=13, mat_name="MAT_Palette_Plastic", bevel_width=0.001))
        parts.append(bc.make_box("Label", size=(0.11, 0.004, 0.08), location=(0.08, -0.142, 0.17),
                                 col=4, row=13, mat_name="MAT_Palette_Matte", bevel_width=0.001))
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_tool_prop(asset_id, kind):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = []
    if kind == "watering_can":
        parts.append(bc.make_cylinder("Tank", radius=0.11, depth=0.22, vertices=12,
                                      location=(0, 0, 0.11), col=10, row=5, mat_name="MAT_Palette_Metal", bevel_width=0.008))
        parts.append(bc.make_cylinder("Spout", radius=0.018, depth=0.24, vertices=8,
                                      location=(0, -0.17, 0.15), rotation=(math.radians(52), 0, 0),
                                      col=10, row=5, mat_name="MAT_Palette_Metal", bevel_width=0.003))
        parts.append(bc.make_cone("Rose_Head", radius1=0.020, radius2=0.044, depth=0.045, vertices=10,
                                  location=(0, -0.27, 0.23), rotation=(math.radians(52), 0, 0),
                                  col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003))
        parts.append(bc.make_box("Top_Handle", size=(0.024, 0.20, 0.022), location=(0, 0.02, 0.27),
                                 col=11, row=5, mat_name="MAT_Palette_Metal", bevel_width=0.005))
        parts.append(bc.make_box("Rear_Handle", size=(0.024, 0.024, 0.18), location=(0, 0.14, 0.17),
                                 col=11, row=5, mat_name="MAT_Palette_Metal", bevel_width=0.005))
    elif kind == "shears":
        for ang, col in ((14, (3, 5)), (-14, (3, 5))):
            parts.append(bc.make_box(f"Handle_{ang}", size=(0.022, 0.12, 0.014),
                                     location=(math.sin(math.radians(ang)) * 0.04, 0.06, 0.01),
                                     rotation=(0, 0, math.radians(ang)),
                                     col=col[0], row=col[1], mat_name="MAT_Palette_Plastic", bevel_width=0.003))
            parts.append(bc.make_box(f"Blade_{ang}", size=(0.016, 0.09, 0.008),
                                     location=(-math.sin(math.radians(ang)) * 0.02, -0.055, 0.01),
                                     rotation=(0, 0, math.radians(-ang * 0.7)),
                                     col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002))
        parts.append(bc.make_cylinder("Pivot_Bolt", radius=0.010, depth=0.018, vertices=8,
                                      location=(0, -0.005, 0.01), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002))
    elif kind == "scale":
        parts.append(bc.make_box("Scale_Body", size=(0.14, 0.18, 0.026), location=(0, 0, 0.013),
                                 col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.004))
        parts.append(bc.make_box("Weigh_Pan", size=(0.11, 0.11, 0.008), location=(0, 0.02, 0.030),
                                 col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002))
        parts.append(bc.make_box("LCD", size=(0.075, 0.026, 0.004), location=(0, -0.065, 0.027),
                                 col=8, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.001))
    elif kind == "duct_tape":
        parts.append(bc.make_cylinder("Tape_Outer", radius=0.062, depth=0.052, vertices=14,
                                      location=(0, 0, 0.026), col=2, row=4, mat_name="MAT_Palette_Plastic", bevel_width=0.004))
        parts.append(bc.make_cylinder("Tape_Core", radius=0.036, depth=0.054, vertices=12,
                                      location=(0, 0, 0.026), col=8, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.002))
    elif kind == "fishing_rod":
        parts.append(bc.make_cylinder("Grip", radius=0.016, depth=0.28, vertices=8,
                                      location=(0, 0.14, 0.02), rotation=(math.pi / 2, 0, 0),
                                      col=2, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.003))
        parts.append(bc.make_cone("Rod_Blank", radius1=0.011, radius2=0.003, depth=1.15, vertices=8,
                                  location=(0, -0.58, 0.02), rotation=(math.pi / 2, 0, 0),
                                  col=13, row=3, mat_name="MAT_Palette_Plastic", bevel_width=0.001))
        parts.append(bc.make_cylinder("Reel", radius=0.034, depth=0.042, vertices=10,
                                      location=(0, -0.02, -0.025), rotation=(0, math.pi / 2, 0),
                                      col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004))
    elif kind == "solder_kit":
        parts.append(bc.make_box("Station", size=(0.14, 0.12, 0.08), location=(0, 0, 0.04),
                                 col=8, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.006))
        parts.append(bc.make_cylinder("Iron_Handle", radius=0.012, depth=0.14, vertices=8,
                                      location=(0.11, 0, 0.05), rotation=(math.radians(65), 0, 0),
                                      col=3, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.002))
        parts.append(bc.make_cone("Iron_Tip", radius1=0.006, radius2=0.0015, depth=0.08, vertices=8,
                                  location=(0.11, -0.095, 0.095), rotation=(math.radians(65), 0, 0),
                                  col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.001))
        parts.append(bc.make_cylinder("Temperature_Knob", radius=0.017, depth=0.020, vertices=8,
                                      location=(0.035, -0.067, 0.046), rotation=(math.pi / 2, 0, 0),
                                      col=6, row=4, mat_name="MAT_Palette_Plastic", bevel_width=0.005))
    elif kind == "fuel_can":
        parts.append(bc.make_box("Can_Main", size=(0.28, 0.16, 0.34), location=(0, 0, 0.17),
                                 col=6, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.012))
        parts.append(bc.make_box("Can_Handle", size=(0.14, 0.04, 0.04), location=(-0.03, 0, 0.36),
                                 col=7, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.005))
        parts.append(bc.make_cylinder("Spout", radius=0.022, depth=0.09, vertices=8,
                                      location=(0.10, 0, 0.37), rotation=(0, math.radians(-28), 0),
                                      col=0, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.003))
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_console_or_chip(asset_id, kind):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = []
    if kind == "chip":
        parts.append(bc.make_box("PCB", size=(0.065, 0.065, 0.006), location=(0, 0, 0.003),
                                 col=11, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.001))
        parts.append(bc.make_box("Die", size=(0.038, 0.038, 0.008), location=(0, 0, 0.008),
                                 col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002))
        for i in range(-2, 3):
            parts.append(bc.make_box(f"Pin_{i}", size=(0.005, 0.074, 0.003), location=(i * 0.011, 0, 0.002),
                                     col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.0005))
    else:
        col = (6, 0) if kind == "broken" else (15, 5)
        led_col = (4, 6) if kind == "broken" else (8, 6)
        parts.append(bc.make_box("Console_Main", size=(0.30, 0.24, 0.075), location=(0, 0, 0.0375),
                                 col=col[0], row=col[1], mat_name="MAT_Palette_Plastic", bevel_width=0.006))
        parts.append(bc.make_box("Top_Trim", size=(0.28, 0.11, 0.012), location=(0, -0.05, 0.078),
                                 col=14, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.003))
        parts.append(bc.make_box("Power_LED", size=(0.06, 0.006, 0.008), location=(0.09, -0.122, 0.045),
                                 col=led_col[0], row=led_col[1], mat_name="MAT_Emission_Glow", bevel_width=0.001))
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_antique(asset_id, state):
    bc.reset_scene()
    bc.get_or_create_materials()
    col = {"damaged": (11, 4), "replica": (10, 4), "restored": (8, 4)}[state]
    tilt = math.radians(14) if state == "damaged" else 0.0
    parts = [
        bc.make_cylinder("Foot", radius=0.065, depth=0.028, vertices=10,
                         location=(0, 0, 0.014), col=col[0], row=col[1], mat_name="MAT_Palette_Metal", bevel_width=0.004),
        bc.make_cylinder("Stem", radius=0.022, depth=0.10, vertices=8,
                         location=(0, 0, 0.075), col=col[0], row=col[1], mat_name="MAT_Palette_Metal", bevel_width=0.003),
        bc.make_cone("Cup", radius1=0.032, radius2=0.078, depth=0.12, vertices=10,
                     location=(0, 0, 0.175), rotation=(tilt, 0, 0),
                     col=col[0], row=col[1], mat_name="MAT_Palette_Metal", bevel_width=0.005),
    ]
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_fish_or_shell(asset_id, body_col, fin_col, is_shell=False):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = []
    if is_shell:
        parts.append(bc.make_cylinder("Shell_Bot", radius=0.075, depth=0.024, vertices=10,
                                      location=(0, 0, 0.012), col=10, row=13, mat_name="MAT_Palette_Plastic", bevel_width=0.004))
        parts.append(bc.make_cylinder("Shell_Top", radius=0.075, depth=0.022, vertices=10,
                                      location=(0, 0.04, 0.068), rotation=(math.radians(-42), 0, 0),
                                      col=9, row=13, mat_name="MAT_Palette_Plastic", bevel_width=0.004))
        parts.append(bc.make_cylinder("Pearl", radius=0.022, depth=0.038, vertices=10,
                                      location=(0, -0.01, 0.034), col=0, row=15, mat_name="MAT_Palette_Plastic", bevel_width=0.008))
    else:
        parts.append(bc.make_box("Fish_Body", size=(0.055, 0.24, 0.085), location=(0, 0, 0.048),
                                 col=body_col[0], row=body_col[1], mat_name="MAT_Palette_Plastic", bevel_width=0.014, bevel_segments=2))
        parts.append(bc.make_cone("Tail", radius1=0.048, radius2=0.008, depth=0.085, vertices=6,
                                  location=(0, 0.15, 0.048), rotation=(math.pi / 2, 0, 0),
                                  col=fin_col[0], row=fin_col[1], mat_name="MAT_Palette_Plastic", bevel_width=0.003))
        parts.append(bc.make_box("Dorsal", size=(0.012, 0.09, 0.038), location=(0, 0.01, 0.10),
                                 col=fin_col[0], row=fin_col[1], mat_name="MAT_Palette_Plastic", bevel_width=0.003))
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_signal_lamp(asset_id, glow_col):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = [
        bc.make_cylinder("Base", radius=0.078, depth=0.045, vertices=12,
                         location=(0, 0, 0.0225), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005),
        bc.make_cylinder("Dome", radius=0.058, depth=0.11, vertices=12,
                         location=(0, 0, 0.098), col=glow_col[0], row=glow_col[1],
                         mat_name="MAT_Emission_Glow", bevel_width=0.008),
        bc.make_cylinder("Cap", radius=0.068, depth=0.026, vertices=12,
                         location=(0, 0, 0.162), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004),
    ]
    for i in range(4):
        ang = math.radians(i * 90 + 45)
        parts.append(bc.make_cylinder(
            f"Cage_{i}", radius=0.006, depth=0.125, vertices=6,
            location=(math.cos(ang) * 0.064, math.sin(ang) * 0.064, 0.10),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.001
        ))
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_fabric_or_tag(asset_id, col, mode="garment"):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = []
    if mode == "roll":
        parts.append(bc.make_cylinder("Fabric_Cyl", radius=0.068, depth=0.38, vertices=12,
                                      location=(0, 0, 0.068), rotation=(0, math.pi / 2, 0),
                                      col=col[0], row=col[1], mat_name="MAT_Palette_Matte", bevel_width=0.006))
        parts.append(bc.make_cylinder("Wood_Core", radius=0.022, depth=0.43, vertices=8,
                                      location=(0, 0, 0.068), rotation=(0, math.pi / 2, 0),
                                      col=2, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.003))
        parts.append(bc.make_box("Loose_Fabric_Edge", (0.35, 0.085, 0.018), (0, -0.045, 0.121),
                                 rotation=(math.radians(34), 0, 0), col=col[0], row=col[1],
                                 mat_name="MAT_Palette_Matte", bevel_width=0.005))
    elif mode == "tag":
        parts.append(bc.make_box("Tag_Card", size=(0.075, 0.12, 0.006), location=(0, 0, 0.003),
                                 col=col[0], row=col[1], mat_name="MAT_Palette_Matte", bevel_width=0.002))
        parts.append(bc.make_cylinder("Eyelet", radius=0.009, depth=0.008, vertices=8,
                                      location=(0, 0.044, 0.004), col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.001))
        face_material = "MAT_Palette_Metal" if asset_id == "PROP_GoldLeaf" else "MAT_Palette_Matte"
        parts.append(bc.make_box("Inset_Face", (0.052, 0.062, 0.012), (0, -0.010, 0.008),
                                 col=col[0] + 1, row=col[1], mat_name=face_material, bevel_width=0.005))
    else:
        parts.append(bc.make_box("Fold_Bot", size=(0.28, 0.22, 0.042), location=(0, 0, 0.021),
                                 col=col[0], row=col[1], mat_name="MAT_Palette_Matte", bevel_width=0.008))
        parts.append(bc.make_box("Fold_Top", size=(0.25, 0.19, 0.034), location=(0, 0, 0.056),
                                 col=col[0], row=col[1], mat_name="MAT_Palette_Matte", bevel_width=0.008))
        parts.append(bc.make_box("Folded_Hem", (0.21, 0.024, 0.018), (0, -0.081, 0.069),
                                 col=col[0], row=col[1], mat_name="MAT_Palette_Matte", bevel_width=0.005))
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


def build_loot_container(asset_id, kind):
    bc.reset_scene()
    bc.get_or_create_materials()
    parts = []
    if kind == "alley_bag":
        parts.append(bc.make_cylinder("Bag_Base", radius=0.22, depth=0.38, vertices=10,
                                      location=(0, 0, 0.19), col=8, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.015))
        parts.append(bc.make_cone("Bag_Neck", radius1=0.14, radius2=0.04, depth=0.14, vertices=8,
                                  location=(0, 0, 0.43), col=9, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.006))
        parts.append(bc.make_box("Bag_Knot", (0.11, 0.060, 0.045), (0.018, 0, 0.51),
                                 rotation=(0, 0, math.radians(25)), col=9, row=0,
                                 mat_name="MAT_Palette_Plastic", bevel_width=0.006))
    elif kind == "dumpster":
        parts.append(bc.make_box("Body", size=(1.25, 0.85, 0.95), location=(0, 0, 0.475),
                                 col=9, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.012))
        parts.append(bc.make_box("Lid", size=(1.28, 0.88, 0.10), location=(0, 0, 1.00),
                                 rotation=(math.radians(8), 0, 0), col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.010))
        for x in (-0.42, 0.42):
            parts.append(bc.make_box(f"Front_Rib_{x}", (0.09, 0.042, 0.70), (x, -0.433, 0.49),
                                     col=8, row=3, mat_name="MAT_Palette_Metal", bevel_width=0.007))
    elif kind == "filing_cabinet":
        parts.append(bc.make_box("Cab", size=(0.48, 0.60, 1.28), location=(0, 0, 0.64),
                                 col=12, row=0, mat_name="MAT_Palette_Metal", bevel_width=0.008))
        for i in range(3):
            z = 0.24 + i * 0.40
            parts.append(bc.make_box(f"Drawer_{i}", size=(0.42, 0.03, 0.34), location=(0, -0.305, z),
                                     col=11, row=0, mat_name="MAT_Palette_Metal", bevel_width=0.005))
            parts.append(bc.make_box(f"Handle_{i}", size=(0.12, 0.025, 0.024), location=(0, -0.328, z + 0.06),
                                     col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003))
    elif kind == "toolbox":
        parts.append(bc.make_box("Box", size=(0.48, 0.24, 0.22), location=(0, 0, 0.11),
                                 col=7, row=5, mat_name="MAT_Palette_Metal", bevel_width=0.008))
        parts.append(bc.make_box("Handle", size=(0.18, 0.028, 0.032), location=(0, 0, 0.25),
                                 col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004))
        for x in (-0.15, 0.15):
            parts.append(bc.make_box(f"Latch_{x}", (0.042, 0.018, 0.056), (x, -0.124, 0.176),
                                     col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005))
    elif kind == "pallet":
        for ix in (-0.42, 0.0, 0.42):
            parts.append(bc.make_box(f"Runner_{ix}", size=(0.10, 0.90, 0.10), location=(ix, 0, 0.05),
                                     col=3, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.005))
        parts.append(bc.make_box("Deck", size=(1.0, 0.92, 0.03), location=(0, 0, 0.115),
                                 col=2, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.005))
        parts.append(bc.make_box("Cargo_A", size=(0.44, 0.40, 0.38), location=(-0.22, 0, 0.32),
                                 col=8, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.008))
        parts.append(bc.make_box("Cargo_B", size=(0.42, 0.44, 0.30), location=(0.24, 0.04, 0.28),
                                 col=8, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.008))
    else:
        # Chest, Crate, DockContainer, FreightCar, SewerStash
        cfg = {
            "dock_container": ((1.40, 0.85, 0.92), (13, 3), "MAT_Palette_Metal"),
            "freight_car": ((1.35, 0.82, 0.88), (2, 1), "MAT_Palette_Metal"),
            "old_chest": ((0.76, 0.46, 0.46), (5, 2), "MAT_Palette_Matte"),
            "sewer_stash": ((0.54, 0.36, 0.32), (9, 3), "MAT_Palette_Metal"),
            "warehouse_crate": ((0.84, 0.84, 0.84), (3, 2), "MAT_Palette_Matte"),
        }[kind]
        sz, col, mat = cfg
        parts.append(bc.make_box("Main", size=sz, location=(0, 0, sz[2] / 2),
                                 col=col[0], row=col[1], mat_name=mat, bevel_width=0.012))
        parts.append(bc.make_box("Trim_Top", size=(sz[0] + 0.03, sz[1] + 0.03, 0.06),
                                 location=(0, 0, sz[2] - 0.04), col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006))
        parts.append(bc.make_box("Clasp", size=(0.08, 0.04, 0.10),
                                 location=(0, -sz[1] / 2 - 0.015, sz[2] * 0.62), col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004))
    return bc.join_objects(parts, asset_id, origin_world=(0, 0, 0))


# ---------------------------------------------------------------------------
# Vehicles (Phase 2B: Skateboard, Scooter, Bike, Motorcycle, Car, Van, Truck)
# ---------------------------------------------------------------------------
def _rear_cargo_case(size, center, col, row, material):
    w, d, h = size
    _, y, z = center
    wall = 0.018
    panels = [
        ("Cargo_Floor", (w, d, wall), (0, y, z - (h - wall) / 2)),
    ]
    for side in (-1, 1):
        panels.extend([
            (f"Cargo_Side_{side}", (wall, d, h), (side * (w - wall) / 2, y, z)),
            (f"Cargo_End_{side}", (w - 2 * wall, wall, h), (0, y + side * (d - wall) / 2, z)),
        ])
    return [bc.make_box(name, dims, pos, col=col, row=row, mat_name=material, bevel_width=0.005)
            for name, dims, pos in panels]


def build_vehicle(asset_id, kind):
    bc.reset_scene()
    bc.get_or_create_materials()
    body_parts = []
    wheels = []  # (name, pos, radius, width)
    trunk_spec = None
    cargo_pos = None

    if kind == "skateboard":
        body_parts.append(bc.make_box("Deck", size=(0.22, 0.82, 0.018), location=(0, 0, 0.085),
                                      col=3, row=5, mat_name="MAT_Palette_Matte", bevel_width=0.005))
        body_parts.append(bc.make_box("GripTape", size=(0.20, 0.78, 0.004), location=(0, 0, 0.096),
                                      col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.001))
        for wy in (-0.26, 0.26):
            body_parts.append(bc.make_box(f"Truck_{wy}", size=(0.18, 0.04, 0.045), location=(0, wy, 0.055),
                                          col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004))
        wheels = [
            ("Wheel_FL", (-0.10, -0.26, 0.032), 0.032, 0.034),
            ("Wheel_FR", (0.10, -0.26, 0.032), 0.032, 0.034),
            ("Wheel_RL", (-0.10, 0.26, 0.032), 0.032, 0.034),
            ("Wheel_RR", (0.10, 0.26, 0.032), 0.032, 0.034),
        ]
    elif kind == "scooter":
        body_parts.append(bc.make_box("Deck", size=(0.18, 0.66, 0.04), location=(0, 0.02, 0.11),
                                      col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.008))
        body_parts.append(bc.make_cylinder("Stem", radius=0.022, depth=0.92, vertices=8,
                                           location=(0, -0.28, 0.56), rotation=(math.radians(10), 0, 0),
                                           col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003))
        body_parts.append(bc.make_cylinder("Handlebar", radius=0.018, depth=0.46, vertices=8,
                                           location=(0, -0.35, 1.00), rotation=(0, math.pi / 2, 0),
                                           col=6, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.004))
        wheels = [
            ("Wheel_FL", (0, -0.32, 0.10), 0.10, 0.05),
            ("Wheel_RL", (0, 0.34, 0.10), 0.10, 0.05),
        ]
        body_parts.extend(_rear_cargo_case((0.22, 0.23, 0.17), (0, 0.34, 0.29),
                                           15, 5, "MAT_Palette_Plastic"))
        trunk_spec = ((0.23, 0.24, 0.03), (0, 0.34, 0.382), (0, 0.225, 0.382), (6, 5))
        cargo_pos = (0, 0.34, 0.32)
    elif kind == "bike":
        body_parts.append(bc.make_box("Frame_Top", size=(0.04, 0.62, 0.045), location=(0, 0, 0.78),
                                      col=8, row=5, mat_name="MAT_Palette_Metal", bevel_width=0.006))
        body_parts.append(bc.make_box("Frame_Down", size=(0.045, 0.72, 0.045), location=(0, -0.04, 0.56),
                                      rotation=(math.radians(32), 0, 0), col=8, row=5, mat_name="MAT_Palette_Metal", bevel_width=0.006))
        body_parts.append(bc.make_box("Seat", size=(0.14, 0.24, 0.055), location=(0, 0.24, 0.90),
                                      col=12, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.010))
        body_parts.append(bc.make_cylinder("Handlebar", radius=0.018, depth=0.58, vertices=8,
                                           location=(0, -0.38, 0.96), rotation=(0, math.pi / 2, 0),
                                           col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003))
        wheels = [
            ("Wheel_FL", (0, -0.52, 0.33), 0.33, 0.055),
            ("Wheel_RL", (0, 0.52, 0.33), 0.33, 0.055),
        ]
        body_parts.extend(_rear_cargo_case((0.26, 0.29, 0.19), (0, 0.53, 0.76),
                                           5, 4, "MAT_Palette_Metal"))
        trunk_spec = ((0.27, 0.30, 0.03), (0, 0.53, 0.865), (0, 0.385, 0.865), (8, 5))
        cargo_pos = (0, 0.53, 0.79)
    elif kind == "motorcycle":
        body_parts.append(bc.make_box("Engine_Block", size=(0.34, 0.62, 0.38), location=(0, 0.02, 0.44),
                                      col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.012))
        body_parts.append(bc.make_box("Tank", size=(0.32, 0.46, 0.22), location=(0, -0.14, 0.76),
                                      col=6, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.015))
        body_parts.append(bc.make_box("Seat", size=(0.28, 0.56, 0.12), location=(0, 0.32, 0.74),
                                      col=12, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.012))
        body_parts.append(bc.make_cylinder("Headlight", radius=0.08, depth=0.08, vertices=10,
                                           location=(0, -0.52, 0.84), rotation=(math.pi / 2, 0, 0),
                                           col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.005))
        wheels = [
            ("Wheel_FL", (0, -0.66, 0.32), 0.32, 0.12),
            ("Wheel_RL", (0, 0.66, 0.32), 0.32, 0.15),
        ]
        body_parts.extend(_rear_cargo_case((0.34, 0.32, 0.22), (0, 0.72, 0.81),
                                           15, 5, "MAT_Palette_Plastic"))
        trunk_spec = ((0.35, 0.33, 0.045), (0, 0.72, 0.941), (0, 0.56, 0.941), (6, 5))
        cargo_pos = (0, 0.72, 0.85)
    elif kind == "car":
        body_parts.append(bc.make_box("Chassis", size=(1.76, 4.10, 0.64), location=(0, 0, 0.62),
                                      col=3, row=3, mat_name="MAT_Palette_Plastic", bevel_width=0.015))
        body_parts.append(bc.make_box("Cabin", size=(1.58, 1.95, 0.58), location=(0, 0.15, 1.20),
                                      col=3, row=3, mat_name="MAT_Palette_Plastic", bevel_width=0.015))
        body_parts.append(bc.make_box("Windshield", size=(1.48, 0.06, 0.46), location=(0, -0.82, 1.18),
                                      rotation=(math.radians(-22), 0, 0), col=15, row=8, mat_name="MAT_Palette_Plastic", bevel_width=0.006))
        for hx in (-0.62, 0.62):
            body_parts.append(bc.make_box(f"Headlight_{hx}", size=(0.28, 0.06, 0.14), location=(hx, -2.06, 0.72),
                                          col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.004))
        wheels = [
            ("Wheel_FL", (-0.88, -1.25, 0.34), 0.34, 0.22),
            ("Wheel_FR", (0.88, -1.25, 0.34), 0.34, 0.22),
            ("Wheel_RL", (-0.88, 1.25, 0.34), 0.34, 0.22),
            ("Wheel_RR", (0.88, 1.25, 0.34), 0.34, 0.22),
        ]
        trunk_spec = ((1.54, 0.85, 0.08), (0, 1.58, 0.96), (0, 1.15, 0.96), (3, 3))
        cargo_pos = (0, 1.62, 0.66)
    elif kind == "van":
        body_parts.append(bc.make_box("Lower_Body", size=(1.96, 4.60, 0.84), location=(0, 0, 0.72),
                                      col=14, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.015))
        body_parts.append(bc.make_box("Cargo_Box", size=(1.92, 3.30, 1.10), location=(0, 0.55, 1.62),
                                      col=14, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.015))
        body_parts.append(bc.make_box("Cab_Top", size=(1.86, 1.15, 0.92), location=(0, -1.45, 1.52),
                                      col=14, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.015))
        for hx in (-0.70, 0.70):
            body_parts.append(bc.make_box(f"Headlight_{hx}", size=(0.30, 0.06, 0.16), location=(hx, -2.31, 0.78),
                                          col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.004))
        wheels = [
            ("Wheel_FL", (-0.98, -1.42, 0.38), 0.38, 0.24),
            ("Wheel_FR", (0.98, -1.42, 0.38), 0.38, 0.24),
            ("Wheel_RL", (-0.98, 1.38, 0.38), 0.38, 0.24),
            ("Wheel_RR", (0.98, 1.38, 0.38), 0.38, 0.24),
        ]
        trunk_spec = ((1.76, 0.10, 1.65), (0, 2.28, 1.25), (0, 2.28, 2.08), (13, 3))
        cargo_pos = (0, 1.35, 0.75)
    else:  # delivery_truck
        body_parts.append(bc.make_box("Frame", size=(2.05, 5.40, 0.42), location=(0, 0, 0.62),
                                      col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.012))
        body_parts.append(bc.make_box("Cab", size=(2.02, 1.55, 1.55), location=(0, -1.85, 1.55),
                                      col=3, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.015))
        body_parts.append(bc.make_box("Box_Cargo", size=(2.18, 3.65, 2.05), location=(0, 0.85, 1.85),
                                      col=1, row=0, mat_name="MAT_Palette_Metal", bevel_width=0.015))
        for hx in (-0.75, 0.75):
            body_parts.append(bc.make_box(f"Headlight_{hx}", size=(0.30, 0.06, 0.16), location=(hx, -2.64, 0.96),
                                          col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.004))
        wheels = [
            ("Wheel_FL", (-1.04, -1.75, 0.44), 0.44, 0.28),
            ("Wheel_FR", (1.04, -1.75, 0.44), 0.44, 0.28),
            ("Wheel_RL", (-1.04, 1.45, 0.44), 0.44, 0.30),
            ("Wheel_RR", (1.04, 1.45, 0.44), 0.44, 0.30),
        ]
        trunk_spec = ((2.02, 0.10, 1.85), (0, 2.70, 1.82), (0, 2.70, 2.74), (2, 4))
        cargo_pos = (0, 1.60, 0.92)

    root = bc.join_objects(body_parts, f"{asset_id}_Body", origin_world=(0, 0, 0))

    # Independent wheel sub-meshes pivoted at wheel centers (level-1 children!)
    for wname, wpos, wrad, wwid in wheels:
        tire = bc.make_cylinder(
            wname + "_Tire", radius=wrad, depth=wwid, vertices=12,
            location=wpos, rotation=(0, math.pi / 2, 0),
            col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=min(0.008, wrad * 0.15)
        )
        rim = bc.make_cylinder(
            wname + "_Rim", radius=wrad * 0.56, depth=wwid + 0.01, vertices=8,
            location=wpos, rotation=(0, math.pi / 2, 0),
            col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
        )
        wobj = bc.join_objects([tire, rim], wname, origin_world=wpos)
        wobj.parent = root
        wobj.matrix_parent_inverse = root.matrix_world.inverted()

    if trunk_spec is not None:
        tsz, tpos, tpivot, tcol = trunk_spec
        tobj = bc.make_box("Trunk_Pivot", size=tsz, location=tpos,
                           col=tcol[0], row=tcol[1], mat_name="MAT_Palette_Metal", bevel_width=0.010)
        bc.set_origin(tobj, tpivot)
        tobj.parent = root
        tobj.matrix_parent_inverse = root.matrix_world.inverted()

    if cargo_pos is not None:
        bc.create_empty("Cargo_Anchor", location=cargo_pos, parent=root, display_size=0.25)

    return root


# ---------------------------------------------------------------------------
# Dispatch table mapping all 99 CSV Props -> tailored stylized builders
# ---------------------------------------------------------------------------
def build_prop_by_id(asset_id: str):
    # Phones
    if asset_id == "PROP_PhoneT1":
        return build_smartphone(asset_id, tier=1)
    if asset_id == "PROP_PhoneT2":
        return build_smartphone(asset_id, tier=2)
    if asset_id == "PROP_PhoneT3":
        return build_smartphone(asset_id, tier=3)
    if asset_id == "PROP_BrokenPhone":
        return build_smartphone(asset_id, tier=1, broken=True)
    if asset_id == "PROP_RefurbishedPhone":
        return build_smartphone(asset_id, tier=2, refurb=True)
    if asset_id == "PROP_BurnerPhone":
        return build_burner_phone(asset_id)

    # Electronics & Tools
    if asset_id == "PROP_BrokenConsole":
        return build_console_or_chip(asset_id, "broken")
    if asset_id == "PROP_RefurbishedConsole":
        return build_console_or_chip(asset_id, "refurb")
    if asset_id == "PROP_MicroChip":
        return build_console_or_chip(asset_id, "chip")
    if asset_id == "PROP_DigitalScale":
        return build_tool_prop(asset_id, "scale")
    if asset_id == "PROP_WateringCan":
        return build_tool_prop(asset_id, "watering_can")
    if asset_id == "PROP_PruningShears":
        return build_tool_prop(asset_id, "shears")
    if asset_id == "PROP_DuctTape":
        return build_tool_prop(asset_id, "duct_tape")
    if asset_id == "PROP_FishingRod":
        return build_tool_prop(asset_id, "fishing_rod")
    if asset_id == "PROP_SolderKit":
        return build_tool_prop(asset_id, "solder_kit")
    if asset_id == "PROP_FuelCanister":
        return build_tool_prop(asset_id, "fuel_can")

    # Envelopes, Boxes, Garments, Tags
    if asset_id == "PROP_CashEnvelope":
        return build_box_or_envelope(asset_id, "envelope")
    if asset_id == "PROP_ShippingBox":
        return build_box_or_envelope(asset_id, "shipping")
    if asset_id == "PROP_BoxedApparel":
        return build_box_or_envelope(asset_id, "apparel")
    if asset_id == "PROP_StitchedGarment":
        return build_fabric_or_tag(asset_id, (5, 9), "garment")
    if asset_id == "PROP_CleaningRag":
        return build_fabric_or_tag(asset_id, (10, 11), "garment")
    if asset_id == "PROP_FabricRoll":
        return build_fabric_or_tag(asset_id, (14, 9), "roll")
    if asset_id == "PROP_FakeTag":
        return build_fabric_or_tag(asset_id, (4, 13), "tag")
    if asset_id == "PROP_GoldLeaf":
        return build_fabric_or_tag(asset_id, (8, 4), "tag")

    # Cigars
    if asset_id == "PROP_HandRolledCigar":
        return build_cigar_prop(asset_id, is_box=False)
    if asset_id == "PROP_CigarBox":
        return build_cigar_prop(asset_id, is_box=True, filled=True)
    if asset_id == "PROP_CigarBoxEmpty":
        return build_cigar_prop(asset_id, is_box=True, filled=False)

    # Antiques
    if asset_id == "PROP_DamagedAntique":
        return build_antique(asset_id, "damaged")
    if asset_id == "PROP_ReplicaAntique":
        return build_antique(asset_id, "replica")
    if asset_id == "PROP_RestoredAntique":
        return build_antique(asset_id, "restored")

    # Fish & Pearl
    if asset_id == "PROP_CommonFish":
        return build_fish_or_shell(asset_id, (12, 3), (2, 4))
    if asset_id == "PROP_RareFish":
        return build_fish_or_shell(asset_id, (9, 4), (3, 5))
    if asset_id == "PROP_ExoticFish":
        return build_fish_or_shell(asset_id, (5, 14), (8, 14))
    if asset_id == "PROP_PearlShell":
        return build_fish_or_shell(asset_id, (10, 13), (0, 15), is_shell=True)

    # Signal Lamps
    lamp_colors = {
        "PROP_Signal_Lamp_Amber": (1, 6),
        "PROP_Signal_Lamp_Blue": (7, 6),
        "PROP_Signal_Lamp_Green": (9, 6),
        "PROP_Signal_Lamp_Red": (4, 6),
        "PROP_Signal_Lamp_Violet": (6, 6),
    }
    if asset_id in lamp_colors:
        return build_signal_lamp(asset_id, lamp_colors[asset_id])

    # Loot Containers
    loot_map = {
        "PROP_Loot_AlleyBag": "alley_bag",
        "PROP_Loot_DockContainer": "dock_container",
        "PROP_Loot_Dumpster": "dumpster",
        "PROP_Loot_FilingCabinet": "filing_cabinet",
        "PROP_Loot_FreightCar": "freight_car",
        "PROP_Loot_GarageToolbox": "toolbox",
        "PROP_Loot_OldChest": "old_chest",
        "PROP_Loot_SewerStash": "sewer_stash",
        "PROP_Loot_SitePallet": "pallet",
        "PROP_Loot_WarehouseCrate": "warehouse_crate",
    }
    if asset_id in loot_map:
        return build_loot_container(asset_id, loot_map[asset_id])

    # Bottles, Cans, Barrel
    if asset_id == "PROP_BarrelAgedSpirit":
        return build_barrel(asset_id)
    if asset_id == "PROP_EmptyBottle":
        return build_bottle(asset_id, (10, 13), (4, 13), (2, 4))
    if asset_id == "PROP_BottledSpirit":
        return build_bottle(asset_id, (13, 13), (4, 13), (9, 4))
    if asset_id == "PROP_DistilledSpirit":
        return build_bottle(asset_id, (9, 13), (0, 13), (8, 4))
    if asset_id == "PROP_EmptyCan":
        return build_can(asset_id, (2, 4), (3, 4))
    if asset_id == "PROP_EnergyDrinkCan":
        return build_can(asset_id, (8, 5), (0, 5))
    if asset_id == "PROP_EnergyDrinkCase":
        return build_can_case(asset_id)

    # Crystals
    if asset_id == "PROP_RawCrystal":
        return build_crystal_cluster(asset_id, (1, 14), glow=False)
    if asset_id == "PROP_PureCrystal":
        return build_crystal_cluster(asset_id, (2, 14), glow=True)
    if asset_id == "PROP_CrystalPrecursor":
        return build_crystal_cluster(asset_id, (12, 14), glow=False)

    # Tablets / Blisters
    if asset_id == "PROP_PressedTablet":
        return build_blister_or_tablet(asset_id, (5, 14), single_tablet=True)
    if asset_id == "PROP_BlisterPack":
        return build_blister_or_tablet(asset_id, (4, 14), single_tablet=False)
    if asset_id == "PROP_BlisterSheet":
        return build_blister_or_tablet(asset_id, (1, 14), single_tablet=False)

    # Botanicals
    bot_map = {
        "PROP_RawVerdis": ((1, 10), (8, 2)),
        "PROP_DriedVerdis": ((6, 10), (9, 2)),
        "PROP_CuredVerdis": ((3, 10), (9, 4)),
        "PROP_MixedVerdis": ((8, 14), (3, 14)),
        "PROP_CuredLeaf": ((7, 10), (4, 2)),
        "PROP_CigarWrapper": ((3, 2), (9, 4)),
    }
    if asset_id in bot_map:
        return build_botanical_bundle(asset_id, *bot_map[asset_id])

    # Pouches / Bags
    pouch_map = {
        "PROP_BaggedVerdis": ((1, 10), (4, 13), (0.14, 0.055, 0.18)),
        "PROP_BaggiePack": ((10, 13), (6, 13), (0.12, 0.04, 0.15)),
        "PROP_PackedPowder": ((0, 14), (2, 14), (0.13, 0.05, 0.17)),
        "PROP_PackedCrystal": ((1, 14), (3, 14), (0.13, 0.05, 0.17)),
        "PROP_FilletPack": ((14, 5), (5, 13), (0.18, 0.045, 0.14)),
        "PROP_VerdisSeeds": ((8, 2), (1, 10), (0.11, 0.035, 0.15)),
        "PROP_FishingBait": ((12, 10), (3, 5), (0.12, 0.05, 0.14)),
        "PROP_PottingSoil": ((10, 10), (2, 10), (0.28, 0.12, 0.36)),
        "PROP_GrowthFertilizer": ((3, 10), (0, 5), (0.24, 0.10, 0.32)),
        "PROP_GrainMash": ((14, 2), (2, 2), (0.22, 0.10, 0.30)),
    }
    if asset_id in pouch_map:
        mc, ac, sz = pouch_map[asset_id]
        return build_pouch_bag(asset_id, mc, ac, size=sz)

    # Powders / Tubs
    powder_map = {
        "PROP_RawMineralPowder": (0, 14),
        "PROP_RefinedPowder": (13, 14),
        "PROP_FrostPowder": (1, 14),
        "PROP_NeonDust": (4, 14),
        "PROP_CaffeineBlend": (6, 14),
        "PROP_EmberSpice": (14, 14),
        "PROP_CitrusZest": (7, 14),
        "PROP_TabletBinder": (10, 14),
        "PROP_ColorDyePellet": (3, 14),
    }
    if asset_id in powder_map:
        return build_powder_tub(asset_id, powder_map[asset_id])

    # Jars / Liquids / Oils / Extracts
    jar_map = {
        "PROP_GlassJar": ((10, 13), (2, 4), (4, 13)),
        "PROP_JarredVerdis": ((2, 10), (9, 4), (4, 13)),
        "PROP_HoneyGlaze": ((11, 14), (9, 4), (7, 14)),
        "PROP_FlavorSyrup": ((5, 14), (14, 5), (4, 13)),
        "PROP_VelvetOil": ((15, 14), (9, 4), (12, 1)),
        "PROP_WoodVarnish": ((4, 2), (5, 4), (0, 5)),
        "PROP_FabricDye": ((3, 14), (15, 5), (4, 14)),
        "PROP_FilterSolvent": ((2, 14), (1, 4), (6, 13)),
        "PROP_ChiliExtract": ((14, 14), (6, 5), (0, 5)),
        "PROP_MintEssence": ((8, 14), (1, 4), (9, 14)),
        "PROP_YeastCulture": ((10, 14), (2, 2), (4, 13)),
        "PROP_ThermalCatalyst": ((6, 14), (5, 4), (4, 6)),
    }
    if asset_id in jar_map:
        bc_col, lc, lab = jar_map[asset_id]
        return build_jar_or_vial(asset_id, bc_col, lc, lab)

    # Fallback stylized crate/jar if any new ID appears
    return build_jar_or_vial(asset_id, (9, 13), (2, 4), (4, 13))


def main():
    with open(CSV_PATH, encoding="utf-8") as f:
        rows = [r for r in csv.DictReader(f) if "Models/Props/" in r["outputPath"]]

    exported = 0
    for r in rows:
        asset_id = r["assetId"]
        out_path = os.path.join(bc.REPO_ROOT, r["outputPath"])
        bc.build_budgeted_model(r, lambda: build_prop_by_id(asset_id))
        bc.export_fbx_unity(out_path)
        exported += 1

    # Bonus Phase 2B items explicitly requested in #26: Charging Dock + 7 Vehicles
    bonus_items = [
        ("PROP_ChargingDock", lambda: build_charging_dock("PROP_ChargingDock")),
        ("VEH_Skateboard", lambda: build_vehicle("VEH_Skateboard", "skateboard")),
        ("VEH_Scooter", lambda: build_vehicle("VEH_Scooter", "scooter")),
        ("VEH_Bike", lambda: build_vehicle("VEH_Bike", "bike")),
        ("VEH_Motorcycle", lambda: build_vehicle("VEH_Motorcycle", "motorcycle")),
        ("VEH_Car", lambda: build_vehicle("VEH_Car", "car")),
        ("VEH_Van", lambda: build_vehicle("VEH_Van", "van")),
        ("VEH_DeliveryTruck", lambda: build_vehicle("VEH_DeliveryTruck", "delivery_truck")),
    ]
    for name, fn in bonus_items:
        out_path = os.path.join(PROPS_DIR, f"{name}.fbx")
        if name.startswith("VEH_"):
            bc.build_budgeted_model({"assetId": name, "triBudget": "1000-4500"}, fn)
        else:
            fn()
        bc.export_fbx_unity(out_path)
        exported += 1

    print(f"\n[build_props_items] SUCCESS: Exported {exported} FBX files ({len(rows)} CSV Props + {len(bonus_items)} Dock/Vehicles).")


if __name__ == "__main__":
    main()
