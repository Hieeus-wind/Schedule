"""
Phase 2B Buildings & NPCHomeDoor Builder (Blender 5.3).

Reads Contract/AssetRequests.csv (all rows targeting Assets/_Project/Art/Models/Buildings/)
and builds ALL 43 building/door FBX files:
    - 5 Mobile Black Market Locations (BLD_BM_*) with secret signal lamp (MAT_Emission_Glow)
    - 7 Faction HQs (BLD_Faction_*) with distinct architecture & crests
    - 10 Residential NPC Houses (BLD_Res_*)
    - 17 Legal Shopfronts (BLD_Shop_*) with distinct awnings, signage & interior counter
    - 3 Supplier Buildings (BLD_Supplier_*)
    - 1 Standalone NPCHomeDoor module (NPCHomeDoor.fbx)

CRITICAL BLENDER 5.3 FBX RULE (#19):
    ALL sub-meshes (Door_Frame, Door_Pivot, Peephole_Slide, Door_Number_Plate,
    Window_Glow_Mesh) and Empties (Doorstep_Anchor, Player_Knock_Anchor, DropBox_Mount)
    MUST be level-1 children of the root Building_Facade (NEVER level-2 grandchildren)
    so bake_space_transform=True never double-swaps axes.

Run with:
    "C:\\Program Files\\Blender Foundation\\Blender 5.3\\blender.exe" --background --python Pipeline/blender/build_buildings_doors.py
"""

import csv
import math
import os
import sys
import time
import bmesh
import bpy

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import blender_common as bc


def _parent_level1(child, root):
    """Attach child directly to root (level-1) preserving world transform."""
    bpy.context.view_layer.update()
    child.parent = root
    child.matrix_parent_inverse = root.matrix_world.inverted()
    bpy.context.view_layer.update()


# ---------------------------------------------------------------------------
# Per-Building Architectural Presets
# ---------------------------------------------------------------------------
# Format: (wall_col, wall_row, wall_mat, trim_col, trim_row, accent_col, accent_row,
#          door_col, door_row, door_mat, glow_col, glow_row, style_tag)
BUILDING_PRESETS = {
    # --- 5 Black Market Locations ---
    "BLD_BM_AbandonedFactory": (5, 0, "MAT_Palette_Matte", 6, 4, 0, 5, 5, 4, "MAT_Palette_Metal", 4, 6, "blackmarket"),
    "BLD_BM_BarBackdoor": (3, 1, "MAT_Palette_Matte", 7, 0, 4, 6, 6, 4, "MAT_Palette_Metal", 5, 6, "blackmarket"),
    "BLD_BM_NightDockWarehouse": (14, 3, "MAT_Palette_Metal", 5, 4, 3, 5, 4, 4, "MAT_Palette_Metal", 8, 6, "blackmarket"),
    "BLD_BM_ParkingGarage": (3, 0, "MAT_Palette_Matte", 6, 0, 0, 5, 5, 4, "MAT_Palette_Metal", 2, 6, "blackmarket"),
    "BLD_BM_SewerEntrance": (6, 0, "MAT_Palette_Matte", 4, 0, 9, 3, 6, 4, "MAT_Palette_Metal", 9, 6, "blackmarket"),

    # --- 7 Faction HQs ---
    "BLD_Faction_AlchemistGuild": (14, 0, "MAT_Palette_Matte", 12, 5, 6, 6, 6, 4, "MAT_Palette_Metal", 6, 6, "faction_alchemist"),
    "BLD_Faction_CorporateSyndicate": (11, 0, "MAT_Palette_Metal", 14, 3, 8, 5, 3, 4, "MAT_Palette_Metal", 7, 6, "faction_corp"),
    "BLD_Faction_CorruptPolice": (2, 0, "MAT_Palette_Matte", 14, 3, 9, 5, 5, 4, "MAT_Palette_Metal", 7, 6, "faction_police"),
    "BLD_Faction_DockPirates": (4, 2, "MAT_Palette_Matte", 13, 3, 10, 4, 5, 2, "MAT_Palette_Matte", 2, 6, "faction_dock"),
    "BLD_Faction_ItalianMafia": (13, 1, "MAT_Palette_Matte", 9, 4, 12, 1, 6, 2, "MAT_Palette_Matte", 1, 6, "faction_mafia"),
    "BLD_Faction_MexicoCartel": (1, 11, "MAT_Palette_Matte", 1, 1, 3, 5, 4, 2, "MAT_Palette_Matte", 2, 6, "faction_cartel"),
    "BLD_Faction_StreetGang": (2, 1, "MAT_Palette_Matte", 8, 0, 6, 5, 5, 4, "MAT_Palette_Metal", 3, 6, "faction_gang"),

    # --- 10 Residential Houses ---
    "BLD_Res_Apartment": (2, 1, "MAT_Palette_Matte", 1, 0, 14, 11, 4, 2, "MAT_Palette_Matte", 1, 6, "res_walkup"),
    "BLD_Res_Bungalow": (6, 11, "MAT_Palette_Matte", 0, 11, 3, 3, 3, 2, "MAT_Palette_Matte", 0, 6, "res_bungalow"),
    "BLD_Res_Loft": (3, 1, "MAT_Palette_Matte", 6, 4, 5, 4, 5, 4, "MAT_Palette_Metal", 1, 6, "res_loft"),
    "BLD_Res_Motel": (0, 11, "MAT_Palette_Matte", 2, 3, 5, 5, 2, 3, "MAT_Palette_Plastic", 2, 6, "res_motel"),
    "BLD_Res_MotelUnit": (1, 11, "MAT_Palette_Matte", 3, 3, 4, 5, 3, 3, "MAT_Palette_Plastic", 1, 6, "res_motel"),
    "BLD_Res_Penthouse": (0, 0, "MAT_Palette_Matte", 9, 4, 15, 0, 6, 2, "MAT_Palette_Matte", 0, 6, "res_penthouse"),
    "BLD_Res_Townhouse": (10, 1, "MAT_Palette_Matte", 1, 0, 14, 11, 13, 3, "MAT_Palette_Matte", 1, 6, "res_townhouse"),
    "BLD_Res_Trailer": (10, 0, "MAT_Palette_Metal", 2, 3, 1, 1, 1, 4, "MAT_Palette_Metal", 1, 6, "res_trailer"),
    "BLD_Res_Villa": (0, 11, "MAT_Palette_Matte", 1, 1, 9, 4, 4, 2, "MAT_Palette_Matte", 0, 6, "res_villa"),
    "BLD_Res_Walkup": (1, 1, "MAT_Palette_Matte", 2, 0, 13, 11, 5, 2, "MAT_Palette_Matte", 1, 6, "res_walkup"),

    # --- 17 Legal Shopfronts ---
    "BLD_Shop_AutoParts": (11, 0, "MAT_Palette_Matte", 6, 5, 0, 5, 5, 4, "MAT_Palette_Metal", 12, 6, "shop"),
    "BLD_Shop_ElectronicsShop": (14, 0, "MAT_Palette_Plastic", 8, 5, 7, 6, 3, 4, "MAT_Palette_Metal", 7, 6, "shop"),
    "BLD_Shop_FabricTailor": (4, 11, "MAT_Palette_Matte", 13, 5, 9, 4, 4, 2, "MAT_Palette_Matte", 0, 6, "shop"),
    "BLD_Shop_FishMarket": (8, 11, "MAT_Palette_Matte", 8, 5, 1, 3, 3, 3, "MAT_Palette_Matte", 12, 6, "shop"),
    "BLD_Shop_FurnitureStore": (1, 11, "MAT_Palette_Matte", 4, 2, 1, 2, 3, 2, "MAT_Palette_Matte", 0, 6, "shop"),
    "BLD_Shop_GardenCenter": (6, 11, "MAT_Palette_Matte", 10, 5, 1, 10, 3, 2, "MAT_Palette_Matte", 10, 6, "shop"),
    "BLD_Shop_HardwareStore": (2, 0, "MAT_Palette_Matte", 3, 5, 0, 5, 5, 4, "MAT_Palette_Metal", 1, 6, "shop"),
    "BLD_Shop_LiquorStore": (3, 1, "MAT_Palette_Matte", 12, 1, 9, 4, 5, 2, "MAT_Palette_Matte", 2, 6, "shop"),
    "BLD_Shop_MarinaSupply": (9, 11, "MAT_Palette_Matte", 13, 3, 0, 5, 14, 3, "MAT_Palette_Metal", 8, 6, "shop"),
    "BLD_Shop_OfficeSupply": (0, 0, "MAT_Palette_Matte", 9, 5, 12, 0, 3, 4, "MAT_Palette_Metal", 12, 6, "shop"),
    "BLD_Shop_PackagingSupply": (2, 2, "MAT_Palette_Matte", 4, 2, 0, 5, 4, 4, "MAT_Palette_Metal", 1, 6, "shop"),
    "BLD_Shop_PawnShop": (10, 11, "MAT_Palette_Matte", 1, 5, 12, 5, 6, 4, "MAT_Palette_Metal", 11, 6, "shop"),
    "BLD_Shop_PharmacyAdditives": (0, 15, "MAT_Palette_Matte", 10, 5, 11, 5, 2, 4, "MAT_Palette_Metal", 9, 6, "shop"),
    "BLD_Shop_PrintShop": (1, 0, "MAT_Palette_Matte", 12, 5, 8, 5, 4, 4, "MAT_Palette_Metal", 8, 6, "shop"),
    "BLD_Shop_Supermarket": (0, 11, "MAT_Palette_Matte", 6, 5, 10, 5, 2, 4, "MAT_Palette_Metal", 0, 6, "shop"),
    "BLD_Shop_ThriftAntique": (5, 11, "MAT_Palette_Matte", 10, 4, 4, 2, 4, 2, "MAT_Palette_Matte", 1, 6, "shop"),
    "BLD_Shop_ToolRental": (3, 0, "MAT_Palette_Matte", 0, 5, 4, 5, 5, 4, "MAT_Palette_Metal", 2, 6, "shop"),

    # --- 3 Supplier Buildings ---
    "BLD_Supplier_Farmer": (2, 1, "MAT_Palette_Matte", 3, 2, 10, 5, 4, 2, "MAT_Palette_Matte", 1, 6, "supplier_farm"),
    "BLD_Supplier_Industrial": (12, 0, "MAT_Palette_Metal", 5, 4, 0, 5, 5, 4, "MAT_Palette_Metal", 2, 6, "supplier_ind"),
    "BLD_Supplier_Underground": (6, 0, "MAT_Palette_Matte", 6, 4, 9, 6, 6, 4, "MAT_Palette_Metal", 9, 6, "blackmarket"),

    # --- Standalone NPCHomeDoor ---
    "NPCHomeDoor": (2, 1, "MAT_Palette_Matte", 1, 0, 14, 11, 4, 2, "MAT_Palette_Matte", 1, 6, "standalone_door"),
}


def _split_bevel_caps_into_quads(obj):
    """Split the convex, even-sided caps of the beveled cylinders without moving vertices."""
    mesh = bmesh.new()
    try:
        mesh.from_mesh(obj.data)
        uv_layers = tuple(mesh.loops.layers.uv.values())
        for face in tuple(mesh.faces):
            size = len(face.verts)
            if size == 4:
                continue
            if size < 6 or size % 2:
                raise ValueError(f"{obj.name}: expected an even-sided bevel cap, found {size} sides")

            vertices = tuple(face.verts)
            material_index = face.material_index
            smooth = face.smooth
            uvs = {loop.vert: [loop[layer].uv.copy() for layer in uv_layers] for loop in face.loops}
            mesh.faces.remove(face)
            for index in range(1, size - 2, 2):
                quad = mesh.faces.new((vertices[0], *vertices[index:index + 3]))
                quad.material_index = material_index
                quad.smooth = smooth
                for loop in quad.loops:
                    for layer, uv in zip(uv_layers, uvs[loop.vert]):
                        loop[layer].uv = uv
        mesh.normal_update()
        mesh.to_mesh(obj.data)
        obj.data.update()
    finally:
        mesh.free()


def build_building_asset(asset_id: str, out_path: str):
    if asset_id == "BLD_BM_AbandonedFactory":
        with bc.bevel_profile(2):
            return _build_building_asset(asset_id, out_path, all_quads=True)
    return _build_building_asset(asset_id, out_path)


def _build_building_asset(asset_id: str, out_path: str, all_quads=False):
    bc.reset_scene()
    bc.get_or_create_materials()

    preset = BUILDING_PRESETS.get(
        asset_id,
        (2, 1, "MAT_Palette_Matte", 1, 0, 14, 11, 4, 2, "MAT_Palette_Matte", 1, 6, "res_walkup"),
    )
    (wc, wr, wm, tc, tr, ac, ar, dc, dr, dm, gc, gr, style_tag) = preset

    is_standalone = style_tag == "standalone_door"
    is_shop = style_tag == "shop"
    is_bm = style_tag == "blackmarket"
    is_faction = style_tag.startswith("faction_")
    is_trailer = style_tag == "res_trailer"
    is_pitched = style_tag in ("res_bungalow", "res_villa", "supplier_farm")

    W = 2.40 if is_standalone else (5.20 if (is_shop or is_faction) else (4.60 if is_trailer else 4.40))
    H = 2.95 if is_standalone else (4.30 if is_faction else (4.00 if is_shop else (3.10 if is_trailer else 3.80)))
    stoop_h = 0.08 if is_shop else (0.32 if is_trailer else 0.18)
    wall_y_front = -0.35
    wall_depth = 0.65 if is_standalone else 0.90
    wall_yc = wall_y_front + wall_depth / 2.0

    # Doorway opening is centered at x = 0.0 (width 1.04m: x = -0.52..+0.52)
    # Window is on the right side (for standalone, compact side transom window)
    win_cx = 0.86 if is_standalone else (W * 0.30)
    win_w = 0.42 if is_standalone else (1.55 if is_shop else 0.98)
    win_h = 0.95 if is_standalone else (1.55 if is_shop else 1.12)
    win_cz = 1.75 if not is_shop else 1.65

    facade_parts = []

    # 1. Foundation plinth left & right of doorway + back floor
    left_w = (W / 2.0) - 0.52
    left_cx = -0.52 - left_w / 2.0
    right_w = (W / 2.0) - 0.52
    right_cx = 0.52 + right_w / 2.0
    found_h = 0.42 if not is_shop else 0.24

    facade_parts.append(bc.make_box(
        "Foundation_L", size=(left_w, wall_depth + 0.06, found_h),
        location=(left_cx, wall_yc - 0.02, found_h / 2.0),
        col=3, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.010
    ))
    facade_parts.append(bc.make_box(
        "Foundation_R", size=(right_w, wall_depth + 0.06, found_h),
        location=(right_cx, wall_yc - 0.02, found_h / 2.0),
        col=3, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.010
    ))
    facade_parts.append(bc.make_box(
        "Foundation_Back", size=(1.10, 0.45, found_h),
        location=(0.0, wall_yc + 0.18, found_h / 2.0),
        col=4, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008
    ))

    # 2. Main structural walls (Left solid, Door header, Right around window, Backing walls)
    wall_top_z = H - 0.28
    wall_h = wall_top_z - found_h
    wall_cz = found_h + wall_h / 2.0

    # Left wall
    facade_parts.append(bc.make_box(
        "Wall_Left", size=(left_w, wall_depth, wall_h),
        location=(left_cx, wall_yc, wall_cz),
        col=wc, row=wr, mat_name=wm, bevel_width=0.010
    ))
    # Header above door (door opening z = stoop_h .. stoop_h + 2.12)
    door_top_z = stoop_h + 2.14
    hdr_h = max(0.25, wall_top_z - door_top_z)
    facade_parts.append(bc.make_box(
        "Wall_DoorHeader", size=(1.04, wall_depth, hdr_h),
        location=(0.0, wall_yc, door_top_z + hdr_h / 2.0),
        col=wc, row=wr, mat_name=wm, bevel_width=0.010
    ))
    # Backing wall behind doorway
    facade_parts.append(bc.make_box(
        "Alcove_Back", size=(1.12, 0.14, 2.25),
        location=(0.0, wall_y_front + wall_depth - 0.07, 1.15),
        col=5, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008
    ))

    # Right wall piers around window
    win_l = win_cx - win_w / 2.0
    win_r = win_cx + win_w / 2.0
    win_b = win_cz - win_h / 2.0
    win_t = win_cz + win_h / 2.0

    pier_mid_w = max(0.14, win_l - 0.52)
    facade_parts.append(bc.make_box(
        "Wall_PierMid", size=(pier_mid_w, wall_depth, wall_h),
        location=(0.52 + pier_mid_w / 2.0, wall_yc, wall_cz),
        col=wc, row=wr, mat_name=wm, bevel_width=0.010
    ))
    pier_far_w = max(0.14, (W / 2.0) - win_r)
    facade_parts.append(bc.make_box(
        "Wall_PierFarR", size=(pier_far_w, wall_depth, wall_h),
        location=(W / 2.0 - pier_far_w / 2.0, wall_yc, wall_cz),
        col=wc, row=wr, mat_name=wm, bevel_width=0.010
    ))
    under_h = max(0.15, win_b - found_h)
    facade_parts.append(bc.make_box(
        "Wall_UnderWin", size=(win_w, wall_depth, under_h),
        location=(win_cx, wall_yc, found_h + under_h / 2.0),
        col=wc, row=wr, mat_name=wm, bevel_width=0.010
    ))
    over_h = max(0.15, wall_top_z - win_t)
    facade_parts.append(bc.make_box(
        "Wall_OverWin", size=(win_w, wall_depth, over_h),
        location=(win_cx, wall_yc, win_t + over_h / 2.0),
        col=wc, row=wr, mat_name=wm, bevel_width=0.010
    ))
    facade_parts.append(bc.make_box(
        "Win_Back", size=(win_w + 0.08, 0.14, win_h + 0.08),
        location=(win_cx, wall_y_front + wall_depth - 0.07, win_cz),
        col=6, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008
    ))

    # Window sill, lintel & mullions
    facade_parts.append(bc.make_box(
        "Win_Sill", size=(win_w + 0.14, 0.18, 0.08),
        location=(win_cx, wall_y_front - 0.05, win_b - 0.02),
        col=tc, row=tr, mat_name="MAT_Palette_Matte", bevel_width=0.006
    ))
    facade_parts.append(bc.make_box(
        "Win_Lintel", size=(win_w + 0.14, 0.16, 0.10),
        location=(win_cx, wall_y_front - 0.04, win_t + 0.04),
        col=tc, row=tr, mat_name="MAT_Palette_Matte", bevel_width=0.006
    ))
    facade_parts.append(bc.make_box(
        "Win_Mullion_V", size=(0.045, 0.05, win_h),
        location=(win_cx, wall_y_front + 0.05, win_cz),
        col=ac, row=ar, mat_name="MAT_Palette_Matte", bevel_width=0.003
    ))
    facade_parts.append(bc.make_box(
        "Win_Mullion_H", size=(win_w, 0.05, 0.045),
        location=(win_cx, wall_y_front + 0.05, win_cz + 0.04),
        col=ac, row=ar, mat_name="MAT_Palette_Matte", bevel_width=0.003
    ))

    # 3. Roofline / Cornice / Architectural Silhouette per Category
    if is_pitched:
        # Gable pitched roof overhang
        for sx, rot in ((-1, 22.0), (1, -22.0)):
            facade_parts.append(bc.make_box(
                f"Roof_Slope_{sx}", size=(W * 0.58, wall_depth + 0.55, 0.12),
                location=(sx * W * 0.25, wall_yc - 0.15, H + 0.18),
                rotation=(0.0, math.radians(rot), 0.0),
                col=tc, row=tr, mat_name="MAT_Palette_Matte", bevel_width=0.010
            ))
    else:
        # Flat chunky cornice parapet
        facade_parts.append(bc.make_box(
            "Cornice_Base", size=(W + 0.10, wall_depth + 0.16, 0.16),
            location=(0.0, wall_yc - 0.06, wall_top_z + 0.08),
            col=tc, row=tr, mat_name="MAT_Palette_Matte", bevel_width=0.010
        ))
        facade_parts.append(bc.make_box(
            "Cornice_Cap", size=(W + 0.20, wall_depth + 0.28, 0.14),
            location=(0.0, wall_yc - 0.12, wall_top_z + 0.22),
            col=ac, row=ar, mat_name="MAT_Palette_Matte", bevel_width=0.010
        ))

    # 4. Stoop & Entry Steps
    facade_parts.append(bc.make_box(
        "Stoop_Landing", size=(1.44, 0.72, stoop_h),
        location=(0.0, -0.70, stoop_h / 2.0),
        col=3, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008
    ))
    if stoop_h >= 0.15:
        facade_parts.append(bc.make_box(
            "Stoop_Step", size=(1.44, 0.34, stoop_h / 2.0),
            location=(0.0, -1.20, stoop_h / 4.0),
            col=2, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008
        ))

    # 5. Category-Specific Signature Details
    if is_shop:
        # Shopfront striped awning + glowing fascia sign + interior counter
        facade_parts.append(bc.make_box(
            "Shop_Sign_Box", size=(W * 0.84, 0.20, 0.56),
            location=(0.0, wall_y_front - 0.10, wall_top_z - 0.36),
            col=tc, row=tr, mat_name="MAT_Palette_Plastic", bevel_width=0.010
        ))
        facade_parts.append(bc.make_box(
            "Shop_Sign_Glow", size=(W * 0.74, 0.03, 0.36),
            location=(0.0, wall_y_front - 0.21, wall_top_z - 0.36),
            col=gc, row=gr, mat_name="MAT_Emission_Glow", bevel_width=0.003
        ))
        facade_parts.append(bc.make_box(
            "Shop_Awning", size=(W * 0.90, 0.88, 0.10),
            location=(0.0, wall_y_front - 0.44, 2.74),
            rotation=(math.radians(18.0), 0.0, 0.0),
            col=ac, row=ar, mat_name="MAT_Palette_Matte", bevel_width=0.008
        ))
        # Interior display counter behind window
        facade_parts.append(bc.make_box(
            "Interior_Counter", size=(win_w * 0.92, 0.44, 0.92),
            location=(win_cx, wall_yc + 0.05, 0.46),
            col=3, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.006
        ))
    elif is_bm:
        # Secret Black Market Signal Lamp (MAT_Emission_Glow) + steel security bars + hazard trim
        facade_parts.append(bc.make_box(
            "BM_Signal_Housing", size=(0.18, 0.16, 0.26),
            location=(0.76, wall_y_front - 0.08, 2.38),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
        ))
        facade_parts.append(bc.make_cylinder(
            "BM_Signal_Lamp", radius=0.065, depth=0.06, vertices=10,
            location=(0.76, wall_y_front - 0.17, 2.38), rotation=(math.pi / 2, 0.0, 0.0),
            col=gc, row=gr, mat_name="MAT_Emission_Glow", bevel_width=0.003
        ))
        # Steel security bars over window
        for bx in (-0.30, -0.10, 0.10, 0.30):
            facade_parts.append(bc.make_cylinder(
                f"Sec_Bar_{bx}", radius=0.016, depth=win_h, vertices=6,
                location=(win_cx + bx, wall_y_front - 0.02, win_cz),
                col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002
            ))
        # Industrial pipe + overhang
        facade_parts.append(bc.make_box(
            "BM_Canopy", size=(1.56, 0.56, 0.10),
            location=(0.0, wall_y_front - 0.26, 2.52),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
        ))
    elif is_faction:
        # Faction HQ columns + Crest Shield Emblem + Glowing Crest Light
        for sx in (-W * 0.42, -0.68, 0.68, W * 0.42):
            facade_parts.append(bc.make_box(
                f"HQ_Pilaster_{sx}", size=(0.24, 0.22, wall_h),
                location=(sx, wall_y_front - 0.06, wall_cz),
                col=tc, row=tr, mat_name="MAT_Palette_Matte", bevel_width=0.010
            ))
        # Faction Crest Medallion above door
        facade_parts.append(bc.make_cylinder(
            "Faction_Crest_Base", radius=0.38, depth=0.10, vertices=8,
            location=(0.0, wall_y_front - 0.08, wall_top_z - 0.52),
            rotation=(math.pi / 2, 0.0, 0.0),
            col=ac, row=ar, mat_name="MAT_Palette_Metal", bevel_width=0.008
        ))
        facade_parts.append(bc.make_cylinder(
            "Faction_Crest_Glow", radius=0.22, depth=0.04, vertices=8,
            location=(0.0, wall_y_front - 0.14, wall_top_z - 0.52),
            rotation=(math.pi / 2, 0.0, 0.0),
            col=gc, row=gr, mat_name="MAT_Emission_Glow", bevel_width=0.0
        ))
        facade_parts.append(bc.make_box(
            "HQ_Canopy", size=(1.76, 0.72, 0.14),
            location=(0.0, wall_y_front - 0.34, 2.54),
            col=tc, row=tr, mat_name="MAT_Palette_Metal", bevel_width=0.010
        ))
    else:
        # Residential / Supplier / Standalone porch lantern & door canopy
        facade_parts.append(bc.make_box(
            "Door_Canopy", size=(1.46, 0.52, 0.10),
            location=(0.0, wall_y_front - 0.24, door_top_z + 0.16),
            col=ac, row=ar, mat_name="MAT_Palette_Matte", bevel_width=0.008
        ))
        facade_parts.append(bc.make_box(
            "Porch_Lantern", size=(0.10, 0.10, 0.14),
            location=(0.66, wall_y_front - 0.10, 2.04),
            col=gc, row=gr, mat_name="MAT_Emission_Glow", bevel_width=0.004
        ))

    if is_standalone:
        building_details = {
            "Alcove_Back", "Cornice_Base", "Cornice_Cap", "Door_Canopy", "Porch_Lantern",
            "Win_Sill", "Win_Lintel", "Win_Mullion_V", "Win_Mullion_H",
        }
        for part in facade_parts[:]:
            if part.name in building_details:
                facade_parts.remove(part)
                bpy.data.objects.remove(part, do_unlink=True)
    building_obj = bc.join_objects(facade_parts, "Building_Facade", origin_world=(0.0, 0.0, 0.0))

    # --- Level-1 Child 1: Door_Frame ---
    frame_y = -0.24
    frame_parts = [
        bc.make_box("Jamb_L", size=(0.09, 0.24, 2.12), location=(-0.50, frame_y, stoop_h + 1.06),
                    col=ac, row=ar, mat_name="MAT_Palette_Matte", bevel_width=0.006),
        bc.make_box("Jamb_R", size=(0.09, 0.24, 2.12), location=(0.50, frame_y, stoop_h + 1.06),
                    col=ac, row=ar, mat_name="MAT_Palette_Matte", bevel_width=0.006),
        bc.make_box("Frame_Top", size=(1.12, 0.26, 0.11), location=(0.0, frame_y, stoop_h + 2.12),
                    col=ac, row=ar, mat_name="MAT_Palette_Matte", bevel_width=0.006),
        bc.make_box("Threshold", size=(1.04, 0.26, 0.035), location=(0.0, frame_y, stoop_h + 0.0175),
                    col=4, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004),
    ]
    door_frame_obj = bc.join_objects(frame_parts, "Door_Frame", origin_world=(0.0, 0.0, 0.0))
    _parent_level1(door_frame_obj, building_obj)

    # --- Level-1 Child 2: Door_Pivot (pivoted at left hinge edge) ---
    hinge_x = -0.452
    hinge_y = -0.27
    door_w = 0.904
    door_h = 2.02
    door_cz = stoop_h + 0.035 + door_h / 2.0
    door_cx = hinge_x + door_w / 2.0

    door_parts = [
        bc.make_box("Door_Leaf", size=(door_w, 0.055, door_h),
                    location=(door_cx, hinge_y + 0.0275, door_cz),
                    col=dc, row=dr, mat_name=dm, bevel_width=0.006),
        bc.make_box("Door_Panel_Top", size=(0.64, 0.016, 0.66),
                    location=(door_cx, hinge_y - 0.005, stoop_h + 1.54),
                    col=dc, row=dr, mat_name=dm, bevel_width=0.005),
        bc.make_box("Door_Panel_Bot", size=(0.64, 0.016, 0.62),
                    location=(door_cx, hinge_y - 0.005, stoop_h + 0.56),
                    col=dc, row=dr, mat_name=dm, bevel_width=0.005),
        bc.make_box("Door_Kickplate", size=(door_w - 0.04, 0.010, 0.15),
                    location=(door_cx, hinge_y - 0.003, stoop_h + 0.11),
                    col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003),
        bc.make_cylinder("Doorknob", radius=0.030, depth=0.048, vertices=10,
                         location=(hinge_x + door_w - 0.10, hinge_y - 0.035, stoop_h + 0.96),
                         rotation=(math.pi / 2, 0.0, 0.0),
                         col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004),
        # Peephole frame recess at z = 1.55m
        bc.make_box("Peephole_Frame", size=(0.18, 0.016, 0.085),
                    location=(door_cx, hinge_y - 0.008, 1.55),
                    col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003),
    ]
    door_pivot_obj = bc.join_objects(door_parts, "Door_Pivot", origin_world=(hinge_x, hinge_y, door_cz))
    _parent_level1(door_pivot_obj, building_obj)

    # --- Level-1 Child 3: Peephole_Slide (at exact z = 1.55m eye height!) ---
    peep_parts = [
        bc.make_box("Peephole_Plate", size=(0.14, 0.012, 0.058),
                    location=(door_cx, hinge_y - 0.018, 1.55),
                    col=3, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003),
        bc.make_box("Peephole_Tab", size=(0.022, 0.018, 0.036),
                    location=(door_cx + 0.052, hinge_y - 0.026, 1.55),
                    col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003),
    ]
    peephole_obj = bc.join_objects(peep_parts, "Peephole_Slide", origin_world=(door_cx, hinge_y - 0.018, 1.55))
    _parent_level1(peephole_obj, building_obj)

    # --- Level-1 Child 4: Door_Number_Plate ---
    plate_pos = (-0.70, wall_y_front - 0.016, 1.72)
    plate_parts = [
        bc.make_box("Plate_Back", size=(0.20, 0.018, 0.11), location=plate_pos,
                    col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004),
        bc.make_box("Plate_Face", size=(0.165, 0.012, 0.078),
                    location=(plate_pos[0], plate_pos[1] - 0.008, plate_pos[2]),
                    col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003),
    ]
    plate_obj = bc.join_objects(plate_parts, "Door_Number_Plate", origin_world=plate_pos)
    _parent_level1(plate_obj, building_obj)

    # --- Level-1 Child 5: Window_Glow_Mesh (MAT_Emission_Glow) ---
    win_glow = bc.make_box(
        "Window_Glow_Mesh", size=(win_w - 0.04, 0.024, win_h - 0.04),
        location=(win_cx, wall_y_front + 0.12, win_cz),
        col=gc, row=gr, mat_name="MAT_Emission_Glow", bevel_width=0.0
    )
    bc.set_origin(win_glow, (win_cx, wall_y_front + 0.12, win_cz))
    _parent_level1(win_glow, building_obj)

    # --- Level-1 Empty Anchors ---
    bc.create_empty("Doorstep_Anchor", location=(0.0, -0.76, stoop_h), parent=building_obj, display_size=0.22)
    bc.create_empty("Player_Knock_Anchor", location=(0.0, -1.55, 0.0), parent=building_obj, display_size=0.22)
    bc.create_empty("DropBox_Mount", location=(-0.98, wall_y_front - 0.02, 1.15), parent=building_obj, display_size=0.18)

    if all_quads:
        for obj in bpy.context.scene.objects:
            if obj.type == "MESH":
                _split_bevel_caps_into_quads(obj)

    info = bc.inspect_scene(asset_id)
    bc.export_fbx_unity(out_path)
    return info


def build_all_buildings():
    t0 = time.time()
    csv_path = os.path.join(bc.REPO_ROOT, "Contract", "AssetRequests.csv")
    with open(csv_path, newline="", encoding="utf-8") as f:
        rows = [
            r for r in csv.DictReader(f)
            if "Models/Buildings/" in r["outputPath"].replace("\\", "/")
        ]

    print(f"[build_buildings_doors] Starting build for {len(rows)} building FBXs...")
    built = 0
    skipped = 0
    tri_min, tri_max = 10**9, 0

    for idx, row in enumerate(rows, 1):
        asset_id = row["assetId"]
        out_path = os.path.join(bc.REPO_ROOT, row["outputPath"])

        if asset_id == "House_ApartmentModule_A" and os.path.exists(out_path) and os.path.getsize(out_path) > 0:
            skipped += 1
            continue

        info = build_building_asset(asset_id, out_path)
        tri_min = min(tri_min, info["total_tris"])
        tri_max = max(tri_max, info["total_tris"])
        built += 1

    elapsed = time.time() - t0
    print(
        f"\n[build_buildings_doors] COMPLETE: built={built}, skipped={skipped}, total={len(rows)} | "
        f"tris range={tri_min}..{tri_max} | time={elapsed:.1f}s"
    )


if __name__ == "__main__":
    build_all_buildings()
