"""
V5 Phase 2B Full Character, Hero NPC, Modular Clothing & Hair/Beard Builder
===========================================================================
Reads Contract/AssetRequests.csv and exports 100% of ALL pending/missing
Assets/_Project/Art/Models/Characters/**/*.fbx using the V5 Art V2 sculpted
builders from build_v5_test_characters.py:
  - 10 remaining V5 Hero NPCs (6,000-9,000 tris, 34-bone Humanoid A-Pose rig,
    sculpted head/hair, thick layered outfit, handheld props, Vertex Color AO `Col`,
    6 Expression Shape Keys, Volume/BBox < 0.60)
  - 98 Modular Clothing pieces (30 Tops, 20 Bottoms, 10 Shoes, 12 Hats,
    8 Glasses, 8 Bags, 10 Accessories) skinned to the shared 34-bone rig + `Col` AO
  - 34 Modular Hair & Beard pieces (24 Hairstyles, 10 Beards) sculpted 3D locks
    skinned to `Head` on the shared 34-bone rig + `Col` AO

Preserves all already-ready Phase 2A/existing character FBXs on disk!

Run:
  "C:\\Program Files\\Blender Foundation\\Blender 5.3\\blender.exe" --background --python Pipeline/blender/build_characters.py
"""

import os
import sys
import csv
import math
import json
import bpy
from mathutils import Vector, Euler

THIS_DIR = os.path.dirname(os.path.abspath(__file__))
if THIS_DIR not in sys.path:
    sys.path.insert(0, THIS_DIR)

import build_v5_test_characters as v5c
from build_v5_test_characters import (
    PROJECT_ROOT,
    PALETTE_PATH,
    MAT_MATTE,
    MAT_PLASTIC,
    MAT_METAL,
    MAT_EMISSION,
    TaggedCharBuilder,
    reset_scene,
    create_standard_materials,
    get_humanoid_bone_defs,
    create_armature_from_defs,
    skin_mesh_to_armature,
    bake_vertex_color_ao_gradient,
    add_six_expression_shape_keys,
    add_sculpted_head_v2,
    add_layered_torso_base,
    add_sculpted_arms_and_hands_v2,
    add_sculpted_legs_and_shoes_v2,
    export_fbx_unity,
    inspect_current_scene,
    basis_from_dir,
)

# Extended V5 Palette entries (matching palette_main.png 16x16 grid)
EXTRA_PALETTE = {
    "skin_fair":        (0, 7),
    "skin_med":         (3, 7),
    "skin_deep":        (7, 7),
    "hair_blonde":      (5, 8),
    "hair_auburn":      (7, 8),
    "hair_gray":        (9, 8),
    "hair_white":       (0, 0),
    "safety_yellow":    (0, 5),
    "safety_orange":    (4, 5),
    "signal_red":       (15, 1),
    "crimson_velvet":   (14, 9),
    "olive_work":       (8, 3),
    "olive_dark":       (10, 3),
    "navy_peacoat":     (14, 3),
    "navy_suit":        (4, 9),
    "slate_suit":       (12, 0),
    "tan_trench":       (14, 2),
    "sand_duster":      (15, 2),
    "brown_cardigan":   (4, 2),
    "leather_bomber":   (8, 9),
    "denim_light":      (5, 9),
    "denim_dark":       (7, 9),
    "green_apron":      (2, 10),
    "white_lab":        (0, 0),
    "scrubs_teal":      (2, 3),
    "purple_boho":      (11, 1),
    "cyan_glow":        (7, 6),
    "amber_glow":       (1, 6),
    "red_glow":         (4, 6),
    "green_glow":       (9, 6),
    "copper":           (12, 4),
    "crate_blue":       (8, 5),
    "crate_green":      (10, 5),
    "cardboard":        (8, 2),
    "off_white":        (1, 0),
    "charcoal_mid":     (5, 0),
}
v5c.PALETTE.update(EXTRA_PALETTE)

COLOR_CYCLE = [
    "jacket_olive", "navy_peacoat", "crimson_velvet", "tan_trench", "leather_bomber",
    "shirt_teal", "brown_cardigan", "slate_suit", "denim_dark", "olive_work",
    "safety_orange", "purple_boho", "suit_charcoal", "sand_duster", "white_lab",
    "crate_blue", "green_apron", "navy_suit", "beanie_cuff", "off_white",
]
HAIR_COLORS = [
    "hair_dark", "hair_brown", "hair_brown_dark", "hair_blonde",
    "hair_auburn", "hair_silver", "hair_gray",
]


# ---------------------------------------------------------------------------
# Reusable Modular V2 Geometry Builders (used by BOTH Hero NPCs & Modular FBXs)
# ---------------------------------------------------------------------------
def add_hat_v2(b, style, color_key="navy_peacoat", accent_key="gold"):
    if style == "cap":
        cap_rings = [
            ((0.0, 0.004, 1.708), 0.122, 0.126, None),
            ((0.0, 0.006, 1.746), 0.118, 0.122, None),
            ((0.0, 0.008, 1.778), 0.088, 0.092, None),
            ((0.0, 0.008, 1.792), 0.036, 0.038, None),
        ]
        b.add_loft(cap_rings, segs=12, cap_start=True, cap_end=True,
                   mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head", part_tag="HAT", smooth_faces=True)
        b.add_box((0.0, -0.126, 1.714), (0.168, 0.105, 0.012), rot=(0.14, 0.0, 0.0),
                  bevel_width=0.004, bevel_segs=1, mat_idx=MAT_MATTE, color_key=accent_key,
                  bone_tag="Head", part_tag="HAT")
    elif style == "beanie":
        dome = [
            ((0.0, 0.006, 1.704), 0.124, 0.128, None),
            ((0.0, 0.010, 1.748), 0.118, 0.124, None),
            ((0.0, 0.018, 1.786), 0.092, 0.098, None),
            ((0.0, 0.024, 1.810), 0.042, 0.046, None),
        ]
        b.add_loft(dome, segs=12, cap_start=True, cap_end=True,
                   mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head", part_tag="HAT", smooth_faces=True)
        b.add_cylinder((0.0, 0.004, 1.712), 0.130, 0.034, segs=12, bevel_width=0.004, bevel_segs=1,
                       mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="Head", part_tag="HAT")
    elif style == "chef_toque":
        # Classic pleated tall white chef hat!
        band = [
            ((0.0, 0.004, 1.710), 0.122, 0.126, None),
            ((0.0, 0.004, 1.775), 0.128, 0.132, None),
        ]
        b.add_loft(band, segs=12, cap_start=True, cap_end=True,
                   mat_idx=MAT_MATTE, color_key="white_lab", bone_tag="Head", part_tag="HAT")
        puff = [
            ((0.0, 0.004, 1.770), 0.128, 0.132, None),
            ((0.0, 0.004, 1.835), 0.162, 0.166, None),
            ((0.0, 0.004, 1.905), 0.156, 0.160, None),
            ((0.0, 0.004, 1.945), 0.110, 0.114, None),
            ((0.0, 0.004, 1.960), 0.042, 0.044, None),
        ]
        b.add_loft(puff, segs=12, cap_start=True, cap_end=True,
                   mat_idx=MAT_MATTE, color_key="white_lab", bone_tag="Head", part_tag="HAT", smooth_faces=True)
    elif style == "bucket_hat":
        # Fisherman weathered bucket hat (Ong Bao)
        brim = [
            ((0.0, 0.002, 1.696), 0.188, 0.194, None),
            ((0.0, 0.004, 1.718), 0.134, 0.140, None),
            ((0.0, 0.006, 1.768), 0.122, 0.128, None),
            ((0.0, 0.006, 1.798), 0.098, 0.104, None),
        ]
        b.add_loft(brim, segs=12, cap_start=True, cap_end=True,
                   mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head", part_tag="HAT", smooth_faces=True)
        b.add_cylinder((0.0, 0.004, 1.730), 0.134, 0.020, segs=12, bevel_width=0.002, bevel_segs=1,
                       mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="Head", part_tag="HAT")
    elif style == "bandana":
        # Biker bandana wrapped around forehead with trailing tail
        b.add_cylinder((0.0, 0.004, 1.706), 0.124, 0.056, segs=12, bevel_width=0.004, bevel_segs=1,
                       mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head", part_tag="HAT")
        b.add_box((0.0, 0.128, 1.682), (0.044, 0.032, 0.085), rot=(0.25, 0.0, 0.0),
                  bevel_width=0.005, bevel_segs=1, taper_bottom=0.45,
                  mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head", part_tag="HAT")
    elif style == "fedora":
        tilt = Euler((0.10, 0.04, 0.0), 'XYZ').to_matrix()
        b.add_cylinder((0.0, -0.008, 1.718), 0.205, 0.014, segs=12, rot=tilt.to_euler(),
                       bevel_width=0.004, bevel_segs=1, mat_idx=MAT_MATTE, color_key=color_key,
                       bone_tag="Head", part_tag="HAT")
        b.add_cylinder((0.0, -0.002, 1.744), 0.128, 0.032, segs=12, rot=tilt.to_euler(),
                       bevel_width=0.0, mat_idx=MAT_MATTE, color_key=accent_key,
                       bone_tag="Head", part_tag="HAT")
        b.add_cylinder((0.0, 0.004, 1.792), 0.124, 0.088, segs=12, radius2=0.096, rot=tilt.to_euler(),
                       bevel_width=0.006, bevel_segs=1, mat_idx=MAT_MATTE, color_key=color_key,
                       bone_tag="Head", part_tag="HAT")
    elif style == "flat_cap":
        b.add_ellipsoid((0.0, 0.002, 1.755), 0.134, 0.148, 0.048, segs=12, rings=6,
                        mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head", part_tag="HAT")
        b.add_box((0.0, -0.132, 1.725), (0.145, 0.075, 0.012), rot=(0.18, 0.0, 0.0),
                  bevel_width=0.003, bevel_segs=1, mat_idx=MAT_MATTE, color_key=accent_key,
                  bone_tag="Head", part_tag="HAT")
    elif style == "hardhat":
        b.add_cylinder((0.0, 0.004, 1.756), 0.132, 0.082, segs=12, radius2=0.100,
                       bevel_width=0.008, bevel_segs=1, mat_idx=MAT_PLASTIC, color_key="safety_yellow",
                       bone_tag="Head", part_tag="HAT")
        b.add_cylinder((0.0, -0.010, 1.718), 0.156, 0.015, segs=12,
                       bevel_width=0.003, bevel_segs=1, mat_idx=MAT_PLASTIC, color_key="safety_yellow",
                       bone_tag="Head", part_tag="HAT")
        b.add_box((0.0, 0.002, 1.795), (0.036, 0.182, 0.022), bevel_width=0.004, bevel_segs=1,
                  mat_idx=MAT_PLASTIC, color_key="safety_yellow", bone_tag="Head", part_tag="HAT")
    else:
        # Beret / wide brim fallback
        b.add_ellipsoid((0.015, 0.010, 1.765), 0.142, 0.145, 0.042, segs=12, rings=6,
                        rot=(0.08, 0.18, 0.0), mat_idx=MAT_MATTE, color_key=color_key,
                        bone_tag="Head", part_tag="HAT")


def add_beard_v2(b, style, color_key="hair_dark"):
    if style == "full_beard":
        pts = [
            ((-0.086, -0.042, 1.612), 0.016, 0.018),
            ((-0.064, -0.095, 1.568), 0.024, 0.024),
            (( 0.000, -0.114, 1.532), 0.036, 0.032),
            (( 0.064, -0.095, 1.568), 0.024, 0.024),
            (( 0.086, -0.042, 1.612), 0.016, 0.018),
        ]
        b.add_hair_strand(pts, segs=6, mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head", part_tag="BEARD")
        b.add_box((0.0, -0.108, 1.545), (0.088, 0.056, 0.062), bevel_width=0.012, bevel_segs=1,
                  taper_bottom=0.65, mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head", part_tag="BEARD")
    elif style == "goatee":
        b.add_box((0.0, -0.112, 1.552), (0.052, 0.032, 0.048), bevel_width=0.008, bevel_segs=1,
                  taper_bottom=0.60, mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head", part_tag="BEARD")
    elif style == "mustache":
        for side, sx in (("L", 1.0), ("R", -1.0)):
            pts = [
                ((0.004 * sx, -0.118, 1.594), 0.007, 0.006),
                ((0.026 * sx, -0.115, 1.592), 0.009, 0.007),
                ((0.050 * sx, -0.102, 1.584), 0.006, 0.005),
            ]
            b.add_hair_strand(pts, segs=5, mat_idx=MAT_MATTE, color_key=color_key,
                              bone_tag="Head", part_tag=f"MUSTACHE_{side}")
    else:
        # Stubble / short trimmed beard
        pts = [
            ((-0.072, -0.052, 1.582), 0.012, 0.014),
            ((-0.048, -0.095, 1.556), 0.016, 0.016),
            (( 0.000, -0.110, 1.548), 0.020, 0.018),
            (( 0.048, -0.095, 1.556), 0.016, 0.016),
            (( 0.072, -0.052, 1.582), 0.012, 0.014),
        ]
        b.add_hair_strand(pts, segs=5, mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head", part_tag="BEARD")


def add_glasses_v2(b, style="round", frame_key="metal_silver", lens_key="glass_lens"):
    for sx in (1.0, -1.0):
        cx, cy, cz = 0.042 * sx, -0.126, 1.650
        if style == "square":
            b.add_box((cx, cy, cz), (0.048, 0.008, 0.032), bevel_width=0.003, bevel_segs=1,
                      mat_idx=MAT_PLASTIC, color_key=lens_key, bone_tag="Head", part_tag="GLASSES")
        else:
            b.add_cylinder((cx, cy, cz), 0.025, 0.006, segs=10,
                           rot=(math.pi / 2.0, 0.0, -0.10 * sx), bevel_width=0.001, bevel_segs=1,
                           mat_idx=MAT_METAL, color_key=frame_key, bone_tag="Head", part_tag="GLASSES")
            b.add_cylinder((cx, cy - 0.001, cz), 0.021, 0.007, segs=10,
                           rot=(math.pi / 2.0, 0.0, -0.10 * sx), bevel_width=0.0,
                           mat_idx=MAT_PLASTIC, color_key=lens_key, bone_tag="Head", part_tag="GLASSES")
        b.add_box((0.092 * sx, -0.058, 1.654), (0.006, 0.132, 0.006),
                  rot=(0.0, 0.0, 0.16 * sx), bevel_width=0.0015, bevel_segs=1,
                  mat_idx=MAT_METAL, color_key=frame_key, bone_tag="Head", part_tag="GLASSES")
    b.add_box((0.0, -0.128, 1.655), (0.032, 0.005, 0.005),
              bevel_width=0.0015, bevel_segs=1, mat_idx=MAT_METAL, color_key=frame_key,
              bone_tag="Head", part_tag="GLASSES")


def add_coat_or_jacket_shell(b, top_z=1.41, bot_z=0.94, color_key="jacket_olive",
                             lapel_key="jacket_trim", open_front=True, bone_tag="TORSO",
                             segs=12, hero_detail=False):
    rings = [
        ((0.0,  0.006, bot_z), 0.194 if bot_z > 0.85 else 0.242, 0.136 if bot_z > 0.85 else 0.166, None),
        ((0.0,  0.004, 0.96),  0.192, 0.134, None),
        ((0.0,  0.001, 1.14),  0.206, 0.142, None),
        ((0.0,  0.000, 1.30),  0.224, 0.148, None),
        ((0.0,  0.002, top_z), 0.218, 0.136, None),
    ]
    rings = [r for r in rings if r[0][2] >= bot_z - 1e-3]
    if open_front:
        b.add_open_shell_loft(rings, segs=segs, thickness=0.014,
                              arc_start=-0.32 * math.pi, arc_end=1.32 * math.pi,
                              mat_idx=MAT_MATTE, color_key=color_key,
                              bone_tag=bone_tag, part_tag="CLOTH", smooth_faces=True)
    else:
        b.add_loft(rings, segs=segs, cap_start=True, cap_end=True,
                   mat_idx=MAT_MATTE, color_key=color_key,
                   bone_tag=bone_tag, part_tag="CLOTH", smooth_faces=True)
    # Lapels
    for sx in (1.0, -1.0):
        b.add_box((0.095 * sx, -0.140, 1.315), (0.084, 0.022, 0.240),
                  rot=(0.05, 0.0, 0.20 * sx), bevel_width=0.005, bevel_segs=2 if hero_detail else 1,
                  taper_bottom=0.58, mat_idx=MAT_MATTE, color_key=lapel_key,
                  bone_tag="UpperChest", part_tag="CLOTH")
    if hero_detail:
        # Layered upturned collar shell + shoulder epaulettes + hip/chest pockets + buttons
        col_rings = [
            ((0.0, 0.010, 1.43), 0.134, 0.116, None),
            ((0.0, 0.012, 1.49), 0.144, 0.124, None),
            ((0.0, 0.014, 1.53), 0.150, 0.128, None),
        ]
        b.add_open_shell_loft(col_rings, segs=14, thickness=0.012,
                              arc_start=-0.26 * math.pi, arc_end=1.26 * math.pi,
                              mat_idx=MAT_MATTE, color_key=lapel_key,
                              bone_tag="UpperChest", part_tag="CLOTH")
        for sx in (1.0, -1.0):
            b.add_box((0.175 * sx, 0.002, 1.442), (0.110, 0.052, 0.016),
                      rot=(0.0, 0.12 * sx, 0.0), bevel_width=0.004, bevel_segs=2,
                      mat_idx=MAT_MATTE, color_key=lapel_key,
                      bone_tag=f"Shoulder.{'L' if sx > 0 else 'R'}", part_tag="CLOTH")
            b.add_box((0.132 * sx, -0.136, 1.075), (0.072, 0.018, 0.078),
                      rot=(0.0, 0.0, -0.18 * sx), bevel_width=0.004, bevel_segs=2,
                      mat_idx=MAT_MATTE, color_key=lapel_key, bone_tag="Spine", part_tag="CLOTH")
            b.add_box((0.124 * sx, -0.140, 1.285), (0.056, 0.014, 0.022),
                      rot=(0.0, 0.0, -0.18 * sx), bevel_width=0.003, bevel_segs=2,
                      mat_idx=MAT_MATTE, color_key=lapel_key, bone_tag="Chest", part_tag="CLOTH")
            for bz in (1.20, 1.12, 1.04):
                b.add_cylinder((0.056 * sx, -0.146, bz), 0.009, 0.007, segs=10,
                               rot=(math.pi / 2.0, 0.0, 0.0), bevel_width=0.002, bevel_segs=1,
                               mat_idx=MAT_METAL, color_key="metal_silver", bone_tag="Chest", part_tag="CLOTH")


def add_apron_v2(b, color_key="trench_dark", strap_key="belt_leather"):
    b.add_box((0.0, -0.138, 1.140), (0.270, 0.018, 0.480), bevel_width=0.004, bevel_segs=1,
              mat_idx=MAT_MATTE, color_key=color_key, bone_tag="TORSO", part_tag="CLOTH")
    b.add_box((0.0, -0.144, 0.780), (0.295, 0.018, 0.340), bevel_width=0.004, bevel_segs=1,
              mat_idx=MAT_MATTE, color_key=color_key, bone_tag="SKIRT", part_tag="CLOTH")
    b.add_box((0.0, -0.150, 1.045), (0.180, 0.016, 0.110), bevel_width=0.004, bevel_segs=1,
              mat_idx=MAT_MATTE, color_key=strap_key, bone_tag="Spine", part_tag="CLOTH")
    # Neck strap
    b.add_cylinder((0.0, 0.004, 1.448), 0.098, 0.018, segs=12, bevel_width=0.002, bevel_segs=1,
                   mat_idx=MAT_MATTE, color_key=strap_key, bone_tag="UpperChest", part_tag="CLOTH")


# ---------------------------------------------------------------------------
# 10 Remaining V5 Hero NPCs (6,000-9,000 tris, 34 bones, 6 Shape Keys, AO)
# ---------------------------------------------------------------------------
HERO_SPECS = {
    "NPC_Special_Hero_ChefLinh": {
        "skin": "skin_warm", "hair_style": "base_v2", "hair_key": "hair_dark",
        "shirt": "white_lab", "collar": "signal_red", "sleeve": "white_lab", "cuff": "white_lab",
        "pants": "suit_charcoal", "shoe": "shoe_dark", "sole": "shoe_sole",
        "hat": ("chef_toque", "white_lab", "signal_red"),
        "outfit": "chef", "prop": "ladle",
    },
    "NPC_Special_Hero_Danny": {
        "skin": "skin_light", "hair_style": "short_under_beanie", "hair_key": "hair_brown",
        "shirt": "shirt_teal", "collar": "off_white", "sleeve": "shirt_teal", "cuff": "shirt_collar",
        "pants": "pants_denim", "shoe": "shoe_dark", "sole": "shoe_sole",
        "hat": ("beanie", "beanie_cuff", "trench_dark"),
        "outfit": "hoodie_headphones", "prop": "coffee",
    },
    "NPC_Special_Hero_DrPriya": {
        "skin": "skin_tan", "hair_style": "base_v2", "hair_key": "hair_dark",
        "shirt": "scrubs_teal", "collar": "scrubs_teal", "sleeve": "white_lab", "cuff": "white_lab",
        "pants": "scrubs_teal", "shoe": "off_white", "sole": "shoe_sole",
        "glasses": ("round", "metal_silver", "eye_white"),
        "outfit": "labcoat", "prop": "clipboard",
    },
    "NPC_Special_Hero_Fiona": {
        "skin": "skin_fair", "hair_style": "base_v2", "hair_key": "hair_auburn",
        "shirt": "off_white", "collar": "purple_boho", "sleeve": "brown_cardigan", "cuff": "purple_boho",
        "pants": "denim_light", "shoe": "belt_leather", "sole": "shoe_sole",
        "glasses": ("square", "gold", "glass_lens"),
        "outfit": "boho_cardigan", "prop": "tote",
    },
    "NPC_Special_Hero_GreyBears": {
        "skin": "skin_tan", "hair_style": "short_under_beanie", "hair_key": "hair_gray",
        "shirt": "trench_inner", "collar": "metal_dark", "sleeve": "trench_inner", "cuff": "glove_leather",
        "pants": "denim_dark", "shoe": "trench_dark", "sole": "metal_dark",
        "hat": ("bandana", "signal_red", "metal_silver"), "beard": ("full_beard", "hair_gray"),
        "outfit": "biker_vest", "prop": "pipe", "chest_scale": 1.12,
    },
    "NPC_Special_Hero_Gus": {
        "skin": "skin_warm", "hair_style": "short_under_beanie", "hair_key": "hair_brown",
        "shirt": "signal_red", "collar": "belt_leather", "sleeve": "signal_red", "cuff": "signal_red",
        "pants": "denim_dark", "shoe": "belt_leather", "sole": "metal_dark",
        "hat": ("cap", "olive_work", "safety_yellow"), "beard": ("mustache", "hair_brown"),
        "outfit": "overalls", "prop": "thermos", "chest_scale": 1.08,
    },
    "NPC_Special_Hero_LuciaValdoro": {
        "skin": "skin_fair", "hair_style": "valdoro_slick", "hair_key": "hair_dark",
        "shirt": "crimson_velvet", "collar": "gold", "sleeve": "suit_charcoal", "cuff": "crimson_velvet",
        "pants": "suit_charcoal", "shoe": "crimson_velvet", "sole": "vest_dark",
        "outfit": "mafia_lady", "prop": "clutch", "dress_shoes": True,
    },
    "NPC_Special_Hero_MarcusFade": {
        "skin": "skin_deep", "hair_style": "base_v2", "hair_key": "hair_dark",
        "shirt": "off_white", "collar": "trench_dark", "sleeve": "off_white", "cuff": "trench_dark",
        "pants": "suit_charcoal", "shoe": "shoe_dark", "sole": "off_white",
        "beard": ("goatee", "hair_dark"),
        "outfit": "barber", "prop": "clipper",
    },
    "NPC_Special_Hero_MayorCalloway": {
        "skin": "skin_light", "hair_style": "valdoro_slick", "hair_key": "hair_silver",
        "shirt": "shirt_white", "collar": "shirt_white", "sleeve": "navy_suit", "cuff": "shirt_white",
        "pants": "navy_suit", "shoe": "vest_dark", "sole": "belt_leather",
        "outfit": "mayor_suit", "prop": "briefcase", "dress_shoes": True, "chest_scale": 1.08,
    },
    "NPC_Special_Hero_OngBao": {
        "skin": "skin_tan", "hair_style": "short_under_beanie", "hair_key": "hair_white",
        "shirt": "olive_work", "collar": "safety_yellow", "sleeve": "safety_yellow", "cuff": "olive_dark",
        "pants": "olive_dark", "shoe": "trench_dark", "sole": "metal_dark",
        "hat": ("bucket_hat", "safety_yellow", "olive_dark"), "beard": ("full_beard", "hair_white"),
        "outfit": "fisherman", "prop": "rod",
    },
}


def build_hero_npc_v2(asset_id, out_fbx):
    spec = HERO_SPECS[asset_id]
    reset_scene()
    mats = create_standard_materials()
    bone_defs = get_humanoid_bone_defs()
    bmap = {name: (Vector(h), Vector(t)) for name, _, h, t in bone_defs}
    arm_obj = create_armature_from_defs("Armature_Humanoid", bone_defs)

    b = TaggedCharBuilder()
    add_layered_torso_base(
        b,
        shirt_key=spec["shirt"],
        collar_key=spec["collar"],
        belt_key="belt_leather",
        buckle_key="gold" if spec.get("dress_shoes") else "metal_silver",
        chest_scale=spec.get("chest_scale", 1.02),
    )
    add_sculpted_arms_and_hands_v2(
        b, bone_defs,
        sleeve_key=spec["sleeve"],
        cuff_key=spec["cuff"],
        skin_key=spec["skin"],
        coat_sleeve=spec["outfit"] in ("labcoat", "mayor_suit", "mafia_lady", "fisherman", "boho_cardigan"),
        fingerless_gloves=spec["outfit"] == "biker_vest",
    )
    add_sculpted_legs_and_shoes_v2(
        b,
        pants_key=spec["pants"],
        cuff_key=spec["pants"],
        shoe_key=spec["shoe"],
        accent_key=spec["collar"],
        sole_key=spec["sole"],
        dress_shoes=spec.get("dress_shoes", False),
    )
    add_sculpted_head_v2(
        b,
        skin_key=spec["skin"],
        hair_style=spec["hair_style"],
        hair_key=spec["hair_key"],
    )

    if "hat" in spec:
        add_hat_v2(b, *spec["hat"])
    if "beard" in spec:
        add_beard_v2(b, *spec["beard"])
    if "glasses" in spec:
        add_glasses_v2(b, *spec["glasses"])

    # Signature Layered Outfits (Hero detail enabled so all 10 Heroes hit 6,000-9,000 tris!)
    outfit = spec["outfit"]
    if outfit == "chef":
        add_coat_or_jacket_shell(b, bot_z=0.88, color_key="white_lab", lapel_key="off_white", open_front=False, segs=16, hero_detail=True)
        add_apron_v2(b, color_key="off_white", strap_key="signal_red")
    elif outfit == "hoodie_headphones":
        add_coat_or_jacket_shell(b, bot_z=0.92, color_key="shirt_teal", lapel_key="shirt_collar", open_front=True, segs=16, hero_detail=True)
        # Neck headphones
        for sx in (1.0, -1.0):
            b.add_cylinder((0.105 * sx, -0.055, 1.465), 0.036, 0.024, segs=10,
                           rot=(0.0, math.pi / 2.0, 0.35 * sx), bevel_width=0.004,
                           mat_idx=MAT_PLASTIC, color_key="trench_dark", bone_tag="UpperChest", part_tag="PROP")
        b.add_cylinder((0.0, 0.015, 1.465), 0.105, 0.020, segs=12, bevel_width=0.003,
                       mat_idx=MAT_PLASTIC, color_key="beanie_cuff", bone_tag="UpperChest", part_tag="PROP")
    elif outfit == "labcoat":
        add_coat_or_jacket_shell(b, bot_z=0.58, color_key="white_lab", lapel_key="off_white", open_front=True, bone_tag="SKIRT", segs=16, hero_detail=True)
        # Stethoscope around neck
        st_pts = [
            ((-0.072, -0.135, 1.24), 0.006, 0.006),
            ((-0.088, -0.060, 1.44), 0.006, 0.006),
            (( 0.000,  0.085, 1.46), 0.006, 0.006),
            (( 0.088, -0.060, 1.44), 0.006, 0.006),
            (( 0.072, -0.135, 1.24), 0.006, 0.006),
        ]
        b.add_hair_strand(st_pts, segs=5, mat_idx=MAT_PLASTIC, color_key="trench_dark", bone_tag="UpperChest", part_tag="PROP")
        b.add_cylinder((0.072, -0.145, 1.225), 0.018, 0.008, segs=10, rot=(math.pi / 2.0, 0.0, 0.0),
                       bevel_width=0.002, mat_idx=MAT_METAL, color_key="metal_silver", bone_tag="Chest", part_tag="PROP")
    elif outfit == "boho_cardigan":
        add_coat_or_jacket_shell(b, bot_z=0.68, color_key="brown_cardigan", lapel_key="purple_boho", open_front=True, bone_tag="SKIRT", segs=16, hero_detail=True)
        # Chunky draped scarf
        b.add_cylinder((0.0, 0.002, 1.462), 0.118, 0.056, segs=12, bevel_width=0.008,
                       mat_idx=MAT_MATTE, color_key="purple_boho", bone_tag="UpperChest", part_tag="CLOTH")
        b.add_box((0.055, -0.145, 1.280), (0.068, 0.022, 0.280), rot=(0.05, 0.0, 0.12),
                  bevel_width=0.005, mat_idx=MAT_MATTE, color_key="purple_boho", bone_tag="Chest", part_tag="CLOTH")
    elif outfit == "biker_vest":
        add_coat_or_jacket_shell(b, bot_z=0.92, color_key="trench_dark", lapel_key="leather_bomber", open_front=True, segs=16, hero_detail=True)
        b.add_box((0.0, 0.148, 1.250), (0.195, 0.014, 0.220), bevel_width=0.004, bevel_segs=2,
                  mat_idx=MAT_MATTE, color_key="signal_red", bone_tag="Chest", part_tag="CLOTH")
    elif outfit == "overalls":
        add_coat_or_jacket_shell(b, bot_z=0.94, color_key="signal_red", lapel_key="belt_leather", open_front=True, segs=16, hero_detail=True)
        add_apron_v2(b, color_key="denim_dark", strap_key="denim_light")
        for sx in (1.0, -1.0):
            b.add_box((0.085 * sx, -0.132, 1.380), (0.034, 0.016, 0.180), bevel_width=0.003,
                      mat_idx=MAT_MATTE, color_key="denim_dark", bone_tag="UpperChest", part_tag="CLOTH")
    elif outfit == "mafia_lady":
        add_coat_or_jacket_shell(b, bot_z=0.58, color_key="suit_charcoal", lapel_key="crimson_velvet", open_front=True, bone_tag="SKIRT", segs=16, hero_detail=True)
        b.add_cylinder((0.0, 0.004, 1.465), 0.142, 0.068, segs=12, bevel_width=0.010,
                       mat_idx=MAT_MATTE, color_key="crimson_velvet", bone_tag="UpperChest", part_tag="CLOTH")
        b.add_cylinder((0.0, -0.136, 1.365), 0.018, 0.008, segs=10, rot=(math.pi / 2.0, 0.0, 0.0),
                       bevel_width=0.002, mat_idx=MAT_METAL, color_key="gold", bone_tag="UpperChest", part_tag="PROP")
    elif outfit == "barber":
        add_coat_or_jacket_shell(b, bot_z=0.94, color_key="off_white", lapel_key="trench_dark", open_front=True, segs=16, hero_detail=True)
        add_apron_v2(b, color_key="trench_dark", strap_key="gold")
        b.add_box((0.0, -0.125, 1.465), (0.068, 0.018, 0.028), bevel_width=0.004,
                  mat_idx=MAT_MATTE, color_key="signal_red", bone_tag="UpperChest", part_tag="CLOTH")
    elif outfit == "mayor_suit":
        add_coat_or_jacket_shell(b, bot_z=0.76, color_key="navy_suit", lapel_key="navy_peacoat", open_front=True, bone_tag="SKIRT", segs=16, hero_detail=True)
        b.add_box((0.0, -0.145, 1.370), (0.034, 0.012, 0.165), bevel_width=0.003,
                  mat_idx=MAT_MATTE, color_key="signal_red", bone_tag="UpperChest", part_tag="CLOTH")
        b.add_cylinder((0.115, -0.152, 1.335), 0.012, 0.006, segs=8, rot=(math.pi / 2.0, 0.0, 0.0),
                       bevel_width=0.001, mat_idx=MAT_METAL, color_key="gold", bone_tag="UpperChest", part_tag="CLOTH")
    elif outfit == "fisherman":
        add_coat_or_jacket_shell(b, bot_z=0.66, color_key="safety_yellow", lapel_key="olive_dark", open_front=False, bone_tag="SKIRT", segs=16, hero_detail=True)
        b.add_box((0.0, 0.118, 1.445), (0.210, 0.095, 0.088), bevel_width=0.014, bevel_segs=2,
                  mat_idx=MAT_MATTE, color_key="safety_yellow", bone_tag="UpperChest", part_tag="CLOTH")

    # Bone-Attached Signature Handheld Prop
    prop = spec["prop"]
    hl_h, hl_t = bmap["Hand.L"]
    hr_h, hr_t = bmap["Hand.R"]
    if prop == "ladle":
        p = (hr_h + hr_t) * 0.5 + Vector((-0.02, -0.05, 0.0))
        b.add_cylinder(p, 0.009, 0.30, segs=8, rot=(math.pi / 2.0, 0.0, 0.15), bevel_width=0.002,
                       mat_idx=MAT_METAL, color_key="metal_silver", bone_tag="Hand.R", part_tag="PROP")
        b.add_ellipsoid(p + Vector((-0.02, -0.15, 0.0)), 0.034, 0.034, 0.018, segs=10, rings=6,
                        mat_idx=MAT_METAL, color_key="metal_silver", bone_tag="Hand.R", part_tag="PROP")
    elif prop == "coffee":
        p = (hr_h + hr_t) * 0.5 + Vector((0.0, -0.055, 0.01))
        b.add_cylinder(p, 0.032, 0.115, segs=10, radius2=0.038, bevel_width=0.003,
                       mat_idx=MAT_MATTE, color_key="off_white", bone_tag="Hand.R", part_tag="PROP")
        b.add_cylinder(p + Vector((0.0, 0.0, 0.060)), 0.041, 0.014, segs=10, bevel_width=0.002,
                       mat_idx=MAT_PLASTIC, color_key="trench_dark", bone_tag="Hand.R", part_tag="PROP")
    elif prop == "clipboard":
        p = (hl_h + hl_t) * 0.5 + Vector((0.02, -0.06, 0.02))
        b.add_box(p, (0.016, 0.185, 0.245), rot=(0.15, 0.0, -0.25), bevel_width=0.004,
                  mat_idx=MAT_MATTE, color_key="brown_cardigan", bone_tag="Hand.L", part_tag="PROP")
        b.add_box(p + Vector((-0.008, -0.005, 0.0)), (0.006, 0.155, 0.205), rot=(0.15, 0.0, -0.25),
                  bevel_width=0.001, mat_idx=MAT_MATTE, color_key="white_lab", bone_tag="Hand.L", part_tag="PROP")
    elif prop == "tote":
        p = (hl_h + hl_t) * 0.5 + Vector((0.04, 0.0, -0.15))
        b.add_box(p, (0.095, 0.240, 0.240), bevel_width=0.012,
                  mat_idx=MAT_MATTE, color_key="purple_boho", bone_tag="Hand.L", part_tag="PROP")
    elif prop == "pipe":
        p = (hr_h + hr_t) * 0.5 + Vector((-0.01, -0.06, 0.0))
        b.add_cylinder(p, 0.014, 0.36, segs=10, rot=(math.pi / 2.0 + 0.18, 0.0, 0.15), bevel_width=0.002,
                       mat_idx=MAT_METAL, color_key="metal_dark", bone_tag="Hand.R", part_tag="PROP")
    elif prop == "thermos":
        p = (hr_h + hr_t) * 0.5 + Vector((0.0, -0.055, 0.0))
        b.add_cylinder(p, 0.040, 0.210, segs=10, bevel_width=0.004,
                       mat_idx=MAT_METAL, color_key="signal_red", bone_tag="Hand.R", part_tag="PROP")
        b.add_cylinder(p + Vector((0.0, 0.0, 0.115)), 0.036, 0.040, segs=10, bevel_width=0.003,
                       mat_idx=MAT_METAL, color_key="metal_silver", bone_tag="Hand.R", part_tag="PROP")
    elif prop == "clutch":
        p = (hl_h + hl_t) * 0.5 + Vector((0.0, -0.055, 0.0))
        b.add_box(p, (0.038, 0.175, 0.095), bevel_width=0.006,
                  mat_idx=MAT_PLASTIC, color_key="crimson_velvet", bone_tag="Hand.L", part_tag="PROP")
        b.add_box(p + Vector((0.0, -0.005, 0.048)), (0.040, 0.048, 0.014), bevel_width=0.002,
                  mat_idx=MAT_METAL, color_key="gold", bone_tag="Hand.L", part_tag="PROP")
    elif prop == "clipper":
        p = (hr_h + hr_t) * 0.5 + Vector((0.0, -0.055, 0.0))
        b.add_box(p, (0.036, 0.042, 0.135), rot=(0.25, 0.0, 0.0), bevel_width=0.005,
                  mat_idx=MAT_PLASTIC, color_key="trench_dark", bone_tag="Hand.R", part_tag="PROP")
        b.add_box(p + Vector((0.0, -0.02, 0.072)), (0.042, 0.012, 0.022), rot=(0.25, 0.0, 0.0),
                  bevel_width=0.002, mat_idx=MAT_METAL, color_key="metal_silver", bone_tag="Hand.R", part_tag="PROP")
    elif prop == "briefcase":
        p = (hr_h + hr_t) * 0.5 + Vector((-0.03, 0.0, -0.16))
        b.add_box(p, (0.088, 0.340, 0.250), bevel_width=0.008,
                  mat_idx=MAT_MATTE, color_key="belt_leather", bone_tag="Hand.R", part_tag="PROP")
        b.add_box(p + Vector((0.0, 0.0, 0.135)), (0.024, 0.105, 0.032), bevel_width=0.004,
                  mat_idx=MAT_METAL, color_key="gold", bone_tag="Hand.R", part_tag="PROP")
    elif prop == "rod":
        p = (hr_h + hr_t) * 0.5 + Vector((-0.02, -0.18, 0.12))
        b.add_cylinder(p, 0.008, 0.85, segs=8, radius2=0.003, rot=(math.pi / 2.0 - 0.55, 0.0, 0.12),
                       bevel_width=0.001, mat_idx=MAT_MATTE, color_key="brown_cardigan",
                       bone_tag="Hand.R", part_tag="PROP")

    mesh_obj, bone_tags, part_tags = b.build_mesh_object(f"{asset_id}_Mesh", mats)
    ao_stats = bake_vertex_color_ao_gradient(mesh_obj)
    sk_names = add_six_expression_shape_keys(mesh_obj, part_tags)
    skin_mesh_to_armature(mesh_obj, arm_obj, bone_tags, bone_defs)

    export_fbx_unity(out_fbx, include_anim=False, has_shape_keys=True)
    return inspect_current_scene(os.path.basename(out_fbx), out_fbx, ao_stats, sk_names)


# ---------------------------------------------------------------------------
# Modular Clothing & Hair/Beard Skinned Asset Builder (132 assets)
# ---------------------------------------------------------------------------
def build_modular_asset(asset_id, out_fbx):
    reset_scene()
    mats = create_standard_materials()
    bone_defs = get_humanoid_bone_defs()
    arm_obj = create_armature_from_defs("Armature_Humanoid", bone_defs)
    b = TaggedCharBuilder()

    # Parse kind and numeric index from asset_id (e.g. CHAR_Top_07 -> ("Top", 7))
    parts = asset_id.split("_")
    kind = parts[1]
    idx = int(parts[2])
    col1 = COLOR_CYCLE[(idx - 1) % len(COLOR_CYCLE)]
    col2 = COLOR_CYCLE[(idx + 5) % len(COLOR_CYCLE)]
    hcol = HAIR_COLORS[(idx - 1) % len(HAIR_COLORS)]

    if kind == "Top":
        open_front = (idx % 3 == 0)
        long_coat = (idx % 5 == 0)
        bot_z = 0.65 if long_coat else 0.93
        add_coat_or_jacket_shell(b, bot_z=bot_z, color_key=col1, lapel_key=col2,
                                 open_front=open_front, bone_tag="SKIRT" if long_coat else "TORSO")
        # Sleeves (short vs long)
        bmap = {name: (Vector(h), Vector(t)) for name, _, h, t in bone_defs}
        short_sl = (idx % 4 == 1)
        for side in ("L", "R"):
            ua_h, _ = bmap[f"UpperArm.{side}"]
            _, la_t = bmap[f"LowerArm.{side}"]
            arm_dir = (la_t - ua_h).normalized()
            rot = basis_from_dir(arm_dir)
            tot = (la_t - ua_h).length
            end_t = 0.42 if short_sl else 0.88
            s_rings = [
                (ua_h + arm_dir * (0.00 * tot), 0.080, 0.082, rot),
                (ua_h + arm_dir * (0.25 * tot), 0.068, 0.070, rot),
                (ua_h + arm_dir * (end_t * tot), 0.056 if short_sl else 0.048, 0.058 if short_sl else 0.050, rot),
            ]
            b.add_loft(s_rings, segs=10, cap_start=True, cap_end=True,
                       mat_idx=MAT_MATTE, color_key=col1, bone_tag=f"ARM.{side}", part_tag="CLOTH", smooth_faces=True)
            b.add_cylinder(ua_h + arm_dir * (end_t * tot), 0.058 if short_sl else 0.050, 0.024,
                           segs=10, rot=rot.to_euler(), bevel_width=0.003,
                           mat_idx=MAT_MATTE, color_key=col2, bone_tag=f"LowerArm.{side}" if not short_sl else f"UpperArm.{side}",
                           part_tag="CLOTH")

    elif kind == "Bottom":
        is_shorts = (idx % 4 == 0)
        is_cargo = (idx % 3 == 0)
        for side, sx in (("L", 1.0), ("R", -1.0)):
            lx = 0.105 * sx
            prof = [
                (0.95,  0.000, 0.094, 0.098),
                (0.84, -0.002, 0.084, 0.088),
                (0.68, -0.005, 0.076, 0.080),
                (0.52, -0.008, 0.070, 0.074),
            ]
            if not is_shorts:
                prof += [
                    (0.32, 0.002, 0.063, 0.066),
                    (0.12, 0.008, 0.056, 0.059),
                    (0.085, 0.008, 0.058, 0.060),
                ]
            rings = [((lx, y, z), rx, ry, None) for z, y, rx, ry in prof]
            b.add_loft(rings, segs=10, cap_start=True, cap_end=True,
                       mat_idx=MAT_MATTE, color_key=col1, bone_tag=f"LEG.{side}", part_tag="CLOTH", smooth_faces=True)
            if is_cargo:
                b.add_box((lx + 0.078 * sx, 0.0, 0.64), (0.024, 0.078, 0.105), bevel_width=0.004,
                          mat_idx=MAT_MATTE, color_key=col2, bone_tag=f"UpperLeg.{side}", part_tag="CLOTH")
        # Waistband
        b.add_cylinder((0.0, 0.0, 0.955), 0.172, 0.044, segs=12, bevel_width=0.004,
                       mat_idx=MAT_MATTE, color_key=col2, bone_tag="Hips", part_tag="CLOTH")

    elif kind == "Shoes":
        dress = (idx % 3 == 0)
        for side, sx in (("L", 1.0), ("R", -1.0)):
            lx = 0.105 * sx
            b.add_box((lx, -0.046, 0.056), (0.100, 0.212, 0.062 if not dress else 0.052),
                      bevel_width=0.009, taper_top=0.86,
                      mat_idx=MAT_PLASTIC if dress else MAT_MATTE, color_key=col1,
                      bone_tag=f"Foot.{side}", part_tag="SHOE")
            b.add_box((lx, -0.144, 0.042), (0.090, 0.074, 0.040), bevel_width=0.008,
                      taper_top=0.78, mat_idx=MAT_MATTE, color_key=col1,
                      bone_tag=f"Toes.{side}", part_tag="SHOE")
            b.add_box((lx, -0.058, 0.013), (0.106, 0.260, 0.026), bevel_width=0.004,
                      mat_idx=MAT_PLASTIC, color_key="shoe_sole" if not dress else "belt_leather",
                      bone_tag=f"Foot.{side}", part_tag="SHOE")

    elif kind == "Hat":
        styles = ["cap", "beanie", "fedora", "flat_cap", "bucket_hat", "hardhat",
                  "chef_toque", "bandana", "beret", "cap", "beanie", "fedora"]
        add_hat_v2(b, styles[(idx - 1) % len(styles)], color_key=col1, accent_key=col2)

    elif kind == "Glasses":
        add_glasses_v2(b, style="square" if idx % 2 == 0 else "round",
                       frame_key="gold" if idx % 3 == 0 else "metal_silver",
                       lens_key="glass_lens" if idx % 2 == 1 else "eye_white")

    elif kind == "Bag":
        if idx % 3 == 1:
            # Backpack on Chest/Spine
            b.add_box((0.0, 0.195, 1.210), (0.280, 0.135, 0.360), bevel_width=0.016,
                      taper_top=0.88, mat_idx=MAT_MATTE, color_key=col1, bone_tag="Chest", part_tag="PROP")
            b.add_box((0.0, 0.258, 1.130), (0.220, 0.048, 0.155), bevel_width=0.008,
                      mat_idx=MAT_MATTE, color_key=col2, bone_tag="Chest", part_tag="PROP")
        elif idx % 3 == 2:
            # Crossbody messenger satchel at hip
            b.add_box((0.215, 0.020, 0.920), (0.095, 0.240, 0.210), bevel_width=0.012,
                      mat_idx=MAT_MATTE, color_key=col1, bone_tag="Hips", part_tag="PROP")
            b.add_box((0.0, 0.0, 1.210), (0.360, 0.265, 0.026), rot=(0.0, 0.65, 0.0),
                      bevel_width=0.004, mat_idx=MAT_MATTE, color_key=col2, bone_tag="Chest", part_tag="PROP")
        else:
            # Duffel / sling bag
            b.add_cylinder((0.0, 0.210, 1.180), 0.105, 0.340, segs=12, rot=(0.0, math.pi / 2.0, 0.25),
                           bevel_width=0.012, mat_idx=MAT_MATTE, color_key=col1, bone_tag="Chest", part_tag="PROP")

    elif kind == "Accessory":
        if idx % 4 == 1:
            # Scarf
            b.add_cylinder((0.0, 0.004, 1.462), 0.118, 0.056, segs=12, bevel_width=0.008,
                           mat_idx=MAT_MATTE, color_key=col1, bone_tag="UpperChest", part_tag="CLOTH")
            b.add_box((0.055, -0.140, 1.290), (0.064, 0.020, 0.250), bevel_width=0.005,
                      mat_idx=MAT_MATTE, color_key=col2, bone_tag="Chest", part_tag="CLOTH")
        elif idx % 4 == 2:
            # Gold/Silver Chain Necklace
            pts = [
                ((-0.075, -0.050, 1.445), 0.007, 0.007),
                ((-0.045, -0.130, 1.365), 0.007, 0.007),
                (( 0.000, -0.145, 1.330), 0.009, 0.009),
                (( 0.045, -0.130, 1.365), 0.007, 0.007),
                (( 0.075, -0.050, 1.445), 0.007, 0.007),
            ]
            b.add_hair_strand(pts, segs=5, mat_idx=MAT_METAL, color_key="gold" if idx % 2 == 0 else "metal_silver",
                              bone_tag="UpperChest", part_tag="PROP")
        elif idx % 4 == 3:
            # Neck Headphones
            for sx in (1.0, -1.0):
                b.add_cylinder((0.105 * sx, -0.055, 1.465), 0.036, 0.024, segs=10,
                               rot=(0.0, math.pi / 2.0, 0.35 * sx), bevel_width=0.004,
                               mat_idx=MAT_PLASTIC, color_key=col1, bone_tag="UpperChest", part_tag="PROP")
            b.add_cylinder((0.0, 0.015, 1.465), 0.105, 0.018, segs=12, bevel_width=0.003,
                           mat_idx=MAT_PLASTIC, color_key=col2, bone_tag="UpperChest", part_tag="PROP")
        else:
            # Utility Belt + Pouch
            b.add_cylinder((0.0, 0.0, 0.962), 0.186, 0.052, segs=12, bevel_width=0.004,
                           mat_idx=MAT_MATTE, color_key="belt_leather", bone_tag="Hips", part_tag="CLOTH")
            b.add_box((0.195, -0.020, 0.920), (0.048, 0.092, 0.110), bevel_width=0.006,
                      mat_idx=MAT_MATTE, color_key=col1, bone_tag="Hips", part_tag="CLOTH")

    elif kind == "Hair":
        # 24 Distinct 3D Sculpted Hairstyles (multi-strand locks + sculpted cap)
        cap_rings = [
            ((0.0, 0.014, 1.665), 0.114, 0.116, None),
            ((0.0, 0.012, 1.712), 0.118, 0.122, None),
            ((0.0, 0.008, 1.752), 0.106, 0.112, None),
            ((0.0, 0.010, 1.778), 0.068, 0.074, None),
        ]
        b.add_open_shell_loft(cap_rings, segs=12, thickness=0.013,
                              arc_start=-0.28 * math.pi, arc_end=1.28 * math.pi,
                              mat_idx=MAT_MATTE, color_key=hcol, bone_tag="Head", part_tag="HAIR", smooth_faces=True)
        variant = idx % 6
        if variant == 0:  # Pompadour / crest
            for ox in (-0.045, 0.0, 0.045):
                pts = [((ox, -0.105, 1.735), 0.020, 0.016), ((ox, -0.02, 1.795), 0.026, 0.020),
                       ((ox, 0.095, 1.745), 0.022, 0.016)]
                b.add_hair_strand(pts, segs=5, mat_idx=MAT_MATTE, color_key=hcol, bone_tag="Head", part_tag="HAIR")
        elif variant == 1:  # Swept fringe
            for i, z0 in enumerate((1.725, 1.755, 1.775)):
                pts = [((-0.075, -0.075 + i * 0.03, z0), 0.018, 0.014),
                       ((0.005, -0.105 + i * 0.03, z0 + 0.018), 0.024, 0.017),
                       ((0.090, -0.055 + i * 0.03, z0 - 0.010), 0.016, 0.013)]
                b.add_hair_strand(pts, segs=5, mat_idx=MAT_MATTE, color_key=hcol, bone_tag="Head", part_tag="HAIR")
        elif variant == 2:  # Top bun / ponytail
            b.add_ellipsoid((0.0, 0.088, 1.798), 0.052, 0.052, 0.048, segs=10, rings=6,
                            mat_idx=MAT_MATTE, color_key=hcol, bone_tag="Head", part_tag="HAIR")
            b.add_cylinder((0.0, 0.068, 1.778), 0.038, 0.016, segs=10, rot=(0.55, 0.0, 0.0),
                           bevel_width=0.002, mat_idx=MAT_MATTE, color_key=col1, bone_tag="Head", part_tag="HAIR")
        elif variant == 3:  # Shoulder-length bob / waves
            for sx in (1.0, -1.0):
                for oy in (-0.03, 0.03, 0.08):
                    pts = [((0.105 * sx, oy, 1.735), 0.022, 0.020),
                           ((0.122 * sx, oy + 0.01, 1.645), 0.026, 0.022),
                           ((0.108 * sx, oy + 0.01, 1.545), 0.020, 0.016)]
                    b.add_hair_strand(pts, segs=5, mat_idx=MAT_MATTE, color_key=hcol, bone_tag="Head", part_tag="HAIR")
        elif variant == 4:  # Spiky / textured street locks
            for ox, oy in ((-0.05, -0.06), (0.0, -0.08), (0.05, -0.06), (-0.04, 0.02), (0.04, 0.02)):
                pts = [((ox, oy, 1.745), 0.022, 0.020), ((ox * 1.2, oy - 0.02, 1.805), 0.014, 0.014),
                       ((ox * 1.35, oy - 0.035, 1.832), 0.005, 0.005)]
                b.add_hair_strand(pts, segs=5, mat_idx=MAT_MATTE, color_key=hcol, bone_tag="Head", part_tag="HAIR")
        else:  # Rounded curly / afro volume
            for ox, oy, oz in ((0.0, 0.0, 1.785), (-0.075, 0.01, 1.755), (0.075, 0.01, 1.755),
                               (0.0, 0.085, 1.735), (0.0, -0.065, 1.762)):
                b.add_ellipsoid((ox, oy, oz), 0.078, 0.078, 0.062, segs=10, rings=6,
                                mat_idx=MAT_MATTE, color_key=hcol, bone_tag="Head", part_tag="HAIR")

    elif kind == "Beard":
        bstyles = ["stubble", "goatee", "full_beard", "mustache", "full_beard",
                   "goatee", "stubble", "mustache", "full_beard", "goatee"]
        add_beard_v2(b, bstyles[(idx - 1) % len(bstyles)], color_key=hcol)

    mesh_obj, bone_tags, _ = b.build_mesh_object(f"{asset_id}_Mesh", mats)
    bake_vertex_color_ao_gradient(mesh_obj, ao_radius=0.18, ao_strength=0.45)
    skin_mesh_to_armature(mesh_obj, arm_obj, bone_tags, bone_defs)
    export_fbx_unity(out_fbx, include_anim=False, has_shape_keys=False)
    return {
        "file": os.path.basename(out_fbx),
        "tris": len(mesh_obj.data.polygons) * 2,
        "bones": len(arm_obj.data.bones),
        "size_bytes": os.path.getsize(out_fbx),
    }


def main():
    if not os.path.exists(PALETTE_PATH):
        print(f"ERROR: Missing palette {PALETTE_PATH}")
        sys.exit(1)

    csv_path = os.path.join(PROJECT_ROOT, "Contract", "AssetRequests.csv")
    with open(csv_path, encoding="utf-8") as f:
        rows = list(csv.DictReader(f))

    char_rows = [r for r in rows if "Models/Characters/" in r["outputPath"].replace("\\", "/")]
    heroes_only = "--heroes-only" in sys.argv
    pending = [
        r for r in char_rows
        if (r["assetId"] in HERO_SPECS if heroes_only else (
            r["status"] != "ready" or not os.path.exists(os.path.join(PROJECT_ROOT, r["outputPath"]))
        ))
    ]

    print(f"Found {len(char_rows)} total Characters/ rows, {len(pending)} pending/missing to build.")
    hero_reports = []
    modular_count = 0

    for r in pending:
        aid = r["assetId"]
        out_fbx = os.path.join(PROJECT_ROOT, r["outputPath"])
        os.makedirs(os.path.dirname(out_fbx), exist_ok=True)
        if aid in HERO_SPECS:
            rep = build_hero_npc_v2(aid, out_fbx)
            hero_reports.append(rep)
            print(f"  [HERO] {aid}: {rep['tris']} tris, {rep['bones']} bones, {rep['shape_keys']} SK, vol={rep['vol_bbox_ratio']}")
        else:
            build_modular_asset(aid, out_fbx)
            modular_count += 1

    # Verify 100% of ALL 179 Characters/ rows exist on disk > 0 bytes
    missing = [
        r["outputPath"] for r in char_rows
        if not os.path.exists(os.path.join(PROJECT_ROOT, r["outputPath"]))
        or os.path.getsize(os.path.join(PROJECT_ROOT, r["outputPath"])) == 0
    ]
    print(f"\n=== V5 PHASE 2B CHARACTERS COMPLETE: {len(hero_reports)} Heroes + {modular_count} Modular Clothing/Hair ===")
    print(f"Total Characters/ verified on disk: {len(char_rows) - len(missing)}/{len(char_rows)} (missing={len(missing)})")
    if hero_reports:
        print(json.dumps(hero_reports, indent=2))
    assert len(missing) == 0, f"Missing character FBXs: {missing[:10]}"


if __name__ == "__main__":
    main()
