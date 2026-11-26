"""
Phase 2B Full Character Roster Builder (37 CSV Characters)
==========================================================
Reads Contract/AssetRequests.csv, Assets/_Project/Data/special_npcs.json,
and Assets/_Project/Data/workers.json, and exports all remaining
Assets/_Project/Art/Models/Characters/*.fbx using the shared 34-bone
Unity Humanoid A-Pose rig from Phase 2A (build_test_characters.py).

Run:
  "C:\\Program Files\\Blender Foundation\\Blender 5.3\\blender.exe" --background --python Pipeline/blender/build_characters.py
"""

import os
import sys
import csv
import math
import json
import bpy
from mathutils import Vector

THIS_DIR = os.path.dirname(os.path.abspath(__file__))
if THIS_DIR not in sys.path:
    sys.path.insert(0, THIS_DIR)

import build_test_characters as btc
from build_test_characters import (
    PROJECT_ROOT,
    PALETTE_PATH,
    CHARS_OUT_DIR,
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
    export_fbx_unity,
    inspect_current_scene,
    basis_from_dir,
    add_stylized_head,
    add_stylized_torso,
    add_stylized_arms_and_hands,
    add_stylized_legs_and_shoes,
)

# Extend palette with additional Phase 2B clothing/accessory colors from palette_main.png
EXTRA_PALETTE = {
    "skin_fair":        (0, 7),
    "skin_med":         (3, 7),
    "skin_deep":        (7, 7),
    "hair_blonde":      (5, 8),
    "hair_auburn":      (7, 8),
    "hair_gray":        (9, 8),
    "safety_yellow":    (0, 5),
    "safety_orange":    (4, 5),
    "signal_red":       (15, 1),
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
btc.PALETTE.update(EXTRA_PALETTE)


# ---------------------------------------------------------------------------
# Modular Headwear, Eyewear, Outfits & Hand-Attached Props
# ---------------------------------------------------------------------------
def add_hat(b, style, color_key="navy_peacoat", accent_key="gold"):
    if style == "cap":
        b.add_cylinder((0.0, 0.005, 1.745), 0.122, 0.068, segs=12, radius2=0.102,
                       bevel_width=0.006, mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head")
        b.add_box((0.0, -0.115, 1.716), (0.170, 0.105, 0.014), rot=(0.12, 0.0, 0.0),
                  bevel_width=0.004, mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="Head")
    elif style == "cap_backwards":
        b.add_cylinder((0.0, 0.005, 1.745), 0.122, 0.068, segs=12, radius2=0.102,
                       bevel_width=0.006, mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head")
        b.add_box((0.0, 0.120, 1.716), (0.165, 0.100, 0.014), rot=(-0.10, 0.0, 0.0),
                  bevel_width=0.004, mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="Head")
    elif style == "beanie":
        b.add_cylinder((0.0, 0.008, 1.748), 0.124, 0.082, segs=12, radius2=0.095,
                       bevel_width=0.008, mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head")
        b.add_cylinder((0.0, 0.006, 1.712), 0.128, 0.032, segs=12,
                       bevel_width=0.004, mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="Head")
    elif style == "hardhat":
        b.add_cylinder((0.0, 0.004, 1.756), 0.132, 0.082, segs=12, radius2=0.102,
                       bevel_width=0.008, mat_idx=MAT_PLASTIC, color_key="safety_yellow", bone_tag="Head")
        b.add_cylinder((0.0, -0.010, 1.718), 0.156, 0.016, segs=12,
                       bevel_width=0.003, mat_idx=MAT_PLASTIC, color_key="safety_yellow", bone_tag="Head")
        b.add_box((0.0, 0.002, 1.796), (0.036, 0.185, 0.022), bevel_width=0.004,
                  mat_idx=MAT_PLASTIC, color_key="safety_yellow", bone_tag="Head")
    elif style == "captain_cap":
        b.add_cylinder((0.0, 0.006, 1.755), 0.124, 0.052, segs=12, radius2=0.145,
                       bevel_width=0.006, mat_idx=MAT_MATTE, color_key="navy_peacoat", bone_tag="Head")
        b.add_cylinder((0.0, 0.006, 1.728), 0.126, 0.026, segs=12,
                       bevel_width=0.0, mat_idx=MAT_METAL, color_key="gold", bone_tag="Head")
        b.add_box((0.0, -0.115, 1.715), (0.175, 0.100, 0.014), rot=(0.15, 0.0, 0.0),
                  bevel_width=0.003, mat_idx=MAT_PLASTIC, color_key="phone_body", bone_tag="Head")
        b.add_box((0.0, -0.128, 1.758), (0.036, 0.014, 0.034), bevel_width=0.003,
                  mat_idx=MAT_METAL, color_key="gold", bone_tag="Head")
    elif style == "vaquero":
        b.add_cylinder((0.0, 0.0, 1.725), 0.235, 0.016, segs=12,
                       bevel_width=0.004, mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head")
        b.add_cylinder((0.0, 0.0, 1.748), 0.128, 0.028, segs=12,
                       bevel_width=0.0, mat_idx=MAT_METAL, color_key=accent_key, bone_tag="Head")
        b.add_cylinder((0.0, 0.0, 1.798), 0.122, 0.095, segs=12, radius2=0.096,
                       bevel_width=0.006, mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head")
    elif style == "fedora":
        tilt = (0.12, 0.04, 0.0)
        b.add_cylinder((0.0, -0.010, 1.720), 0.210, 0.014, segs=12, rot=tilt,
                       bevel_width=0.004, mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head")
        b.add_cylinder((0.0, -0.004, 1.744), 0.128, 0.030, segs=12, rot=tilt,
                       bevel_width=0.0, mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="Head")
        b.add_cylinder((0.0, 0.002, 1.792), 0.124, 0.090, segs=12, radius2=0.096, rot=tilt,
                       bevel_width=0.006, mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head")
    elif style == "sunhat":
        b.add_cylinder((0.0, 0.0, 1.722), 0.220, 0.014, segs=12,
                       bevel_width=0.004, mat_idx=MAT_MATTE, color_key="sand_duster", bone_tag="Head")
        b.add_cylinder((0.0, 0.0, 1.765), 0.122, 0.072, segs=12, radius2=0.105,
                       bevel_width=0.006, mat_idx=MAT_MATTE, color_key="sand_duster", bone_tag="Head")


def add_eyewear(b, style, color_key="cyan_glow"):
    if style == "visor":
        b.add_box((0.0, -0.124, 1.650), (0.175, 0.022, 0.038), bevel_width=0.004,
                  mat_idx=MAT_EMISSION, color_key=color_key, bone_tag="Head")
        for sx in (1.0, -1.0):
            b.add_box((0.096 * sx, -0.055, 1.652), (0.010, 0.130, 0.012),
                      bevel_width=0.002, mat_idx=MAT_PLASTIC, color_key="phone_body", bone_tag="Head")
    elif style == "goggles_forehead":
        for sx in (1.0, -1.0):
            b.add_cylinder((0.048 * sx, -0.118, 1.710), 0.028, 0.024, segs=10,
                           rot=(math.pi / 2.0, 0.0, 0.0), bevel_width=0.003,
                           mat_idx=MAT_METAL, color_key="copper", bone_tag="Head")
            b.add_cylinder((0.048 * sx, -0.126, 1.710), 0.020, 0.012, segs=10,
                           rot=(math.pi / 2.0, 0.0, 0.0), bevel_width=0.0,
                           mat_idx=MAT_EMISSION, color_key=color_key, bone_tag="Head")
        b.add_cylinder((0.0, 0.0, 1.710), 0.116, 0.022, segs=12, bevel_width=0.0,
                       mat_idx=MAT_MATTE, color_key="belt_leather", bone_tag="Head")
    elif style == "glasses":
        for sx in (1.0, -1.0):
            b.add_box((0.044 * sx, -0.122, 1.648), (0.050, 0.010, 0.032), bevel_width=0.002,
                      mat_idx=MAT_METAL, color_key="metal_dark", bone_tag="Head")
        b.add_box((0.0, -0.124, 1.652), (0.030, 0.008, 0.007), bevel_width=0.0,
                  mat_idx=MAT_METAL, color_key="metal_dark", bone_tag="Head")
    elif style == "shades":
        for sx in (1.0, -1.0):
            b.add_box((0.045 * sx, -0.124, 1.648), (0.056, 0.012, 0.036), bevel_width=0.003,
                      mat_idx=MAT_PLASTIC, color_key="sunglass_lens", bone_tag="Head")
        b.add_box((0.0, -0.126, 1.654), (0.036, 0.008, 0.008), bevel_width=0.0,
                  mat_idx=MAT_METAL, color_key="gold", bone_tag="Head")
    elif style == "respirator":
        b.add_box((0.0, -0.124, 1.588), (0.088, 0.042, 0.052), bevel_width=0.006,
                  mat_idx=MAT_PLASTIC, color_key="charcoal_mid", bone_tag="Head")
        for sx in (1.0, -1.0):
            b.add_cylinder((0.044 * sx, -0.132, 1.582), 0.022, 0.022, segs=8,
                           rot=(math.pi / 2.0, 0.0, -0.3 * sx), bevel_width=0.002,
                           mat_idx=MAT_PLASTIC, color_key="safety_yellow", bone_tag="Head")


def add_beard(b, color_key="hair_dark"):
    b.add_box((0.0, -0.095, 1.556), (0.145, 0.082, 0.068), bevel_width=0.010,
              taper_bottom=0.72, mat_idx=MAT_MATTE, color_key=color_key, bone_tag="Head")


def add_outfit_overlay(b, style, primary_key, accent_key):
    if style == "apron":
        b.add_box((0.0, -0.138, 1.06), (0.295, 0.022, 0.56), bevel_width=0.005,
                  mat_idx=MAT_MATTE, color_key=primary_key, bone_tag="TORSO")
        b.add_box((0.0, -0.152, 1.02), (0.18, 0.016, 0.13), bevel_width=0.004,
                  mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="Spine")
    elif style == "hivis_vest":
        b.add_box((0.0, 0.0, 1.21), (0.42, 0.27, 0.42), bevel_width=0.010,
                  mat_idx=MAT_PLASTIC, color_key="safety_orange", bone_tag="TORSO")
        for sz in (1.08, 1.28):
            b.add_box((0.0, 0.0, sz), (0.43, 0.28, 0.035), bevel_width=0.003,
                      mat_idx=MAT_EMISSION, color_key="safety_yellow", bone_tag="TORSO")
    elif style == "tactical_vest":
        b.add_box((0.0, 0.0, 1.22), (0.43, 0.29, 0.40), bevel_width=0.010,
                  mat_idx=MAT_MATTE, color_key="trench_dark", bone_tag="TORSO")
        for px in (-0.10, 0.0, 0.10):
            b.add_box((px, -0.155, 1.12), (0.065, 0.032, 0.085), bevel_width=0.004,
                      mat_idx=MAT_MATTE, color_key="charcoal_mid", bone_tag="Spine")
    elif style == "overalls":
        for sx in (1.0, -1.0):
            b.add_box((0.095 * sx, -0.132, 1.28), (0.042, 0.018, 0.28), bevel_width=0.003,
                      mat_idx=MAT_MATTE, color_key=primary_key, bone_tag="TORSO")
        b.add_box((0.0, -0.135, 1.12), (0.26, 0.022, 0.24), bevel_width=0.005,
                  mat_idx=MAT_MATTE, color_key=primary_key, bone_tag="TORSO")
    elif style == "coat_long":
        coat_rings = [
            ((0.0, 0.008, 0.44), 0.252, 0.172, None),
            ((0.0, 0.005, 0.65), 0.222, 0.154, None),
            ((0.0, 0.002, 0.85), 0.194, 0.136, None),
            ((0.0, 0.000, 0.96), 0.186, 0.130, None),
        ]
        b.add_loft(coat_rings, segs=12, cap_start=False, cap_end=False,
                   mat_idx=MAT_MATTE, color_key=primary_key, bone_tag="SKIRT")
        # Upturned collar + lapels
        collar_rings = [
            ((0.0, 0.012, 1.44), 0.148, 0.126, None),
            ((0.0, 0.016, 1.54), 0.172, 0.138, None),
        ]
        b.add_loft(collar_rings, segs=10, cap_start=False, cap_end=False,
                   mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="UpperChest")
        for sx in (1.0, -1.0):
            b.add_box((0.090 * sx, -0.138, 1.32), (0.090, 0.024, 0.21),
                      rot=(0.08, 0.0, 0.20 * sx), bevel_width=0.005, taper_bottom=0.65,
                      mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="UpperChest")
    elif style == "jacket_suit":
        jacket_rings = [
            ((0.0, 0.004, 0.78), 0.212, 0.142, None),
            ((0.0, 0.002, 0.88), 0.202, 0.136, None),
            ((0.0, 0.000, 0.98), 0.194, 0.130, None),
        ]
        b.add_loft(jacket_rings, segs=12, cap_start=False, cap_end=False,
                   mat_idx=MAT_MATTE, color_key=primary_key, bone_tag="SKIRT")
        # Shirt V + tie
        b.add_box((0.0, -0.136, 1.36), (0.115, 0.024, 0.16), bevel_width=0.004,
                  taper_bottom=0.45, mat_idx=MAT_MATTE, color_key="shirt_white", bone_tag="UpperChest")
        b.add_box((0.0, -0.148, 1.24), (0.036, 0.014, 0.24), bevel_width=0.003,
                  taper_top=0.6, mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="Chest")
        for sx in (1.0, -1.0):
            b.add_box((0.095 * sx, -0.142, 1.31), (0.084, 0.024, 0.27),
                      rot=(0.04, 0.0, 0.18 * sx), bevel_width=0.005, taper_bottom=0.55,
                      mat_idx=MAT_MATTE, color_key=primary_key, bone_tag="UpperChest")
    elif style == "bomber":
        b.add_box((0.0, 0.0, 1.22), (0.45, 0.28, 0.44), bevel_width=0.012,
                  mat_idx=MAT_MATTE, color_key=primary_key, bone_tag="TORSO")
        b.add_cylinder((0.0, 0.0, 1.00), 0.182, 0.055, segs=12, bevel_width=0.004,
                       mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="Hips")
        # Gold chain
        for i in range(5):
            t = (i / 4.0) * 2.0 - 1.0
            b.add_box((t * 0.09, -0.150, 1.35 - (1.0 - t * t) * 0.10),
                      (0.026, 0.012, 0.016), bevel_width=0.0,
                      mat_idx=MAT_METAL, color_key="gold", bone_tag="UpperChest")
    elif style == "backpack":
        b.add_box((0.0, 0.165, 1.21), (0.28, 0.13, 0.36), bevel_width=0.012,
                  mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="Chest")
        for sx in (1.0, -1.0):
            b.add_box((0.125 * sx, -0.125, 1.24), (0.036, 0.020, 0.34), bevel_width=0.003,
                      mat_idx=MAT_MATTE, color_key=accent_key, bone_tag="Chest")
    elif style == "cardigan":
        b.add_box((0.0, -0.134, 1.35), (0.115, 0.024, 0.18), bevel_width=0.004,
                  taper_bottom=0.45, mat_idx=MAT_MATTE, color_key="shirt_white", bone_tag="UpperChest")
        for sx in (1.0, -1.0):
            b.add_box((0.095 * sx, -0.140, 1.18), (0.095, 0.024, 0.42), bevel_width=0.005,
                      mat_idx=MAT_MATTE, color_key=primary_key, bone_tag="TORSO")


def add_hand_prop(b, bmap, prop_type):
    hl_h, hl_t = bmap["Hand.L"]
    hr_h, hr_t = bmap["Hand.R"]
    hl_rot = basis_from_dir(hl_t - hl_h).to_euler()
    hr_rot = basis_from_dir(hr_t - hr_h).to_euler()

    if prop_type == "tablet_L":
        pos = (hl_h + hl_t) * 0.5 + Vector((0.0, -0.065, 0.020))
        b.add_box(pos, (0.018, 0.145, 0.195), rot=hl_rot, bevel_width=0.004,
                  mat_idx=MAT_PLASTIC, color_key="phone_body", bone_tag="Hand.L")
        b.add_box(pos + Vector((0.0, -0.010, 0.0)), (0.020, 0.115, 0.155), rot=hl_rot,
                  bevel_width=0.0, mat_idx=MAT_EMISSION, color_key="cyan_glow", bone_tag="Hand.L")
    elif prop_type == "briefcase_R":
        pos = hr_t + Vector((-0.02, -0.02, -0.18))
        b.add_box(pos, (0.095, 0.36, 0.26), bevel_width=0.008,
                  mat_idx=MAT_MATTE, color_key="belt_leather", bone_tag="Hand.R")
        b.add_box(pos + Vector((0.0, 0.0, 0.145)), (0.024, 0.11, 0.032), bevel_width=0.004,
                  mat_idx=MAT_METAL, color_key="gold", bone_tag="Hand.R")
    elif prop_type == "baton_R":
        pos = hr_t + Vector((-0.02, -0.12, 0.08))
        b.add_cylinder(pos, 0.020, 0.46, segs=8, radius2=0.028,
                       rot=(math.pi / 2.0 - 0.55, 0.0, 0.20), bevel_width=0.003,
                       mat_idx=MAT_MATTE, color_key="belt_leather", bone_tag="Hand.R")
    elif prop_type == "radio_R":
        pos = (hr_h + hr_t) * 0.5 + Vector((0.0, -0.055, 0.025))
        b.add_box(pos, (0.036, 0.068, 0.145), rot=hr_rot, bevel_width=0.005,
                  mat_idx=MAT_PLASTIC, color_key="phone_body", bone_tag="Hand.R")
        b.add_cylinder(pos + Vector((-0.015, 0.01, 0.10)), 0.006, 0.095, segs=6,
                       bevel_width=0.0, mat_idx=MAT_METAL, color_key="metal_silver", bone_tag="Hand.R")
        b.add_box(pos + Vector((0.0, -0.018, 0.035)), (0.038, 0.042, 0.032), rot=hr_rot,
                  bevel_width=0.0, mat_idx=MAT_EMISSION, color_key="amber_glow", bone_tag="Hand.R")
    elif prop_type == "coffee_dossier":
        # Coffee cup in Hand.R
        pos_r = hr_t + Vector((0.0, -0.045, 0.01))
        b.add_cylinder(pos_r, 0.030, 0.105, segs=10, radius2=0.038, bevel_width=0.003,
                       mat_idx=MAT_PLASTIC, color_key="off_white", bone_tag="Hand.R")
        b.add_cylinder(pos_r + Vector((0.0, 0.0, 0.056)), 0.040, 0.014, segs=10, bevel_width=0.002,
                       mat_idx=MAT_PLASTIC, color_key="phone_body", bone_tag="Hand.R")
        # Manila dossier in Hand.L
        pos_l = (hl_h + hl_t) * 0.5 + Vector((0.0, -0.060, 0.01))
        b.add_box(pos_l, (0.022, 0.18, 0.24), rot=hl_rot, bevel_width=0.003,
                  mat_idx=MAT_MATTE, color_key="cardboard", bone_tag="Hand.L")
    elif prop_type == "vial_R":
        pos = hr_t + Vector((0.0, -0.05, 0.02))
        b.add_cylinder(pos, 0.028, 0.125, segs=10, bevel_width=0.004,
                       mat_idx=MAT_EMISSION, color_key="green_glow", bone_tag="Hand.R")
        b.add_cylinder(pos + Vector((0.0, 0.0, 0.068)), 0.018, 0.024, segs=8, bevel_width=0.002,
                       mat_idx=MAT_METAL, color_key="metal_silver", bone_tag="Hand.R")
    elif prop_type == "clipboard_R":
        pos = (hr_h + hr_t) * 0.5 + Vector((0.0, -0.060, 0.02))
        b.add_box(pos, (0.016, 0.17, 0.23), rot=hr_rot, bevel_width=0.003,
                  mat_idx=MAT_MATTE, color_key="brown_cardigan", bone_tag="Hand.R")
        b.add_box(pos + Vector((0.0, -0.009, 0.0)), (0.017, 0.145, 0.195), rot=hr_rot,
                  bevel_width=0.0, mat_idx=MAT_MATTE, color_key="off_white", bone_tag="Hand.R")
    elif prop_type == "wrench_R":
        pos = hr_t + Vector((-0.02, -0.08, 0.02))
        b.add_box(pos, (0.022, 0.28, 0.036), rot=(0.2, 0.0, 0.25), bevel_width=0.004,
                  mat_idx=MAT_METAL, color_key="metal_silver", bone_tag="Hand.R")
    elif prop_type == "phone_L":
        pos = (hl_h + hl_t) * 0.5 + Vector((0.0, -0.052, 0.015))
        b.add_box(pos, (0.020, 0.066, 0.132), rot=hl_rot, bevel_width=0.004,
                  mat_idx=MAT_PLASTIC, color_key="phone_body", bone_tag="Hand.L")
        b.add_box(pos + Vector((0.0, -0.010, 0.010)), (0.022, 0.050, 0.078), rot=hl_rot,
                  bevel_width=0.0, mat_idx=MAT_EMISSION, color_key="green_glow", bone_tag="Hand.L")


# ---------------------------------------------------------------------------
# Generic Character Builder Driven by Recipe Dict
# ---------------------------------------------------------------------------
def build_character_from_recipe(asset_id, out_fbx, recipe):
    reset_scene()
    mats = create_standard_materials()
    bone_defs = get_humanoid_bone_defs()
    bmap = {name: (Vector(h), Vector(t)) for name, _, h, t in bone_defs}
    arm_obj = create_armature_from_defs("Armature_Humanoid", bone_defs)

    b = TaggedCharBuilder()
    skin = recipe.get("skin", "skin_warm")
    shirt = recipe.get("shirt", "shirt_teal")
    collar = recipe.get("collar", "shirt_collar")
    pants = recipe.get("pants", "pants_denim")
    shoe = recipe.get("shoe", "shoe_dark")
    sole = recipe.get("sole", "shoe_sole")
    belt = recipe.get("belt", "belt_leather")
    buckle = recipe.get("buckle", "metal_silver")

    add_stylized_torso(b, shirt_key=shirt, collar_key=collar, belt_key=belt,
                       buckle_key=buckle, chest_scale=recipe.get("chest_scale", 1.0))
    add_stylized_arms_and_hands(b, bone_defs,
                                sleeve_key=recipe.get("sleeve", shirt),
                                cuff_key=recipe.get("cuff", collar),
                                skin_key=skin,
                                short_sleeve=recipe.get("short_sleeve", False),
                                coat_sleeve=recipe.get("coat_sleeve", False))
    add_stylized_legs_and_shoes(b, pants_key=pants, shoe_key=shoe, sole_key=sole)

    # Head with custom hair color support
    old_hair = btc.PALETTE["hair_brown"]
    if "hair_color" in recipe:
        btc.PALETTE["hair_brown"] = btc.PALETTE[recipe["hair_color"]]
    add_stylized_head(
        b,
        skin_key=skin,
        hair_style=recipe.get("hair_style", "base"),
        add_eyebrows=True,
        add_mustache=recipe.get("mustache", False),
        add_stubble_scar=recipe.get("stubble_scar", False),
        add_sunglasses=recipe.get("sunglasses", False),
        add_fedora=recipe.get("fedora", False),
    )
    btc.PALETTE["hair_brown"] = old_hair

    if recipe.get("beard"):
        add_beard(b, recipe.get("beard_color", "hair_dark"))
    if recipe.get("hat"):
        add_hat(b, recipe["hat"], recipe.get("hat_color", shirt), recipe.get("hat_accent", "gold"))
    if recipe.get("eyewear"):
        add_eyewear(b, recipe["eyewear"], recipe.get("eyewear_color", "cyan_glow"))
    if recipe.get("overlay"):
        add_outfit_overlay(b, recipe["overlay"],
                           recipe.get("overlay_color", shirt),
                           recipe.get("overlay_accent", collar))
    if recipe.get("badge"):
        b.add_box((0.095, -0.145, 1.31), (0.038, 0.012, 0.044), bevel_width=0.003,
                  mat_idx=MAT_METAL, color_key="gold", bone_tag="Chest")
    if recipe.get("prop"):
        add_hand_prop(b, bmap, recipe["prop"])

    mesh_obj, tags = b.build_mesh_object(f"{asset_id}_Mesh", mats)
    skin_mesh_to_armature(mesh_obj, arm_obj, tags, bone_defs)

    export_fbx_unity(out_fbx, include_anim=False)
    return inspect_current_scene(os.path.basename(out_fbx), out_fbx)


# ---------------------------------------------------------------------------
# Recipes for Base, Special NPCs & 20 Modular Workers
# ---------------------------------------------------------------------------
SPECIAL_RECIPES = {
    "NPC_Base_Citizen": {
        "skin": "skin_warm", "shirt": "crate_blue", "collar": "off_white",
        "pants": "denim_light", "shoe": "shoe_dark", "hair_color": "hair_brown",
    },
    "NPC_Base_Shopkeeper": {
        "skin": "skin_light", "shirt": "off_white", "collar": "shirt_teal",
        "pants": "denim_dark", "short_sleeve": True, "overlay": "apron",
        "overlay_color": "green_apron", "overlay_accent": "olive_work",
        "hat": "cap", "hat_color": "green_apron", "hat_accent": "off_white",
        "badge": True,
    },
    "NPC_Special_Fence_Linh": {
        "skin": "skin_fair", "shirt": "trench_dark", "collar": "cyan_glow",
        "pants": "trench_inner", "coat_sleeve": True, "overlay": "bomber",
        "overlay_color": "trench_dark", "overlay_accent": "cyan_glow",
        "hair_style": "base", "hair_color": "hair_dark",
        "eyewear": "visor", "eyewear_color": "cyan_glow", "prop": "tablet_L",
    },
    "NPC_Special_Broker_Kane": {
        "skin": "skin_tan", "shirt": "olive_dark", "collar": "belt_leather",
        "pants": "denim_dark", "coat_sleeve": True, "chest_scale": 1.08,
        "overlay": "coat_long", "overlay_color": "olive_dark", "overlay_accent": "belt_leather",
        "hair_style": "short_under_hat", "beard": True, "beard_color": "hair_brown",
        "eyewear": "goggles_forehead", "eyewear_color": "amber_glow", "prop": "wrench_R",
    },
    "NPC_Special_Boss_Cartel": {
        "skin": "skin_tan", "shirt": "sand_duster", "collar": "belt_leather",
        "pants": "belt_leather", "buckle": "gold", "coat_sleeve": True, "chest_scale": 1.08,
        "overlay": "coat_long", "overlay_color": "sand_duster", "overlay_accent": "belt_leather",
        "hair_style": "short_under_hat", "mustache": True,
        "hat": "vaquero", "hat_color": "brown_cardigan", "hat_accent": "gold",
        "eyewear": "shades", "prop": "clipboard_R",
    },
    "NPC_Special_Boss_Street": {
        "skin": "skin_deep", "shirt": "leather_bomber", "sleeve": "safety_orange",
        "cuff": "trench_dark", "pants": "denim_dark", "chest_scale": 1.08,
        "overlay": "bomber", "overlay_color": "leather_bomber", "overlay_accent": "signal_red",
        "hair_style": "short_under_hat", "hat": "cap_backwards",
        "hat_color": "signal_red", "hat_accent": "phone_body",
        "eyewear": "shades", "prop": "baton_R",
    },
    "NPC_Special_Boss_Corp": {
        "skin": "skin_fair", "shirt": "slate_suit", "collar": "shirt_white",
        "pants": "slate_suit", "coat_sleeve": True, "buckle": "gold",
        "overlay": "jacket_suit", "overlay_color": "slate_suit", "overlay_accent": "navy_suit",
        "hair_style": "mafia_slick", "eyewear": "glasses", "prop": "briefcase_R",
    },
    "NPC_Special_Boss_Dock": {
        "skin": "skin_med", "shirt": "navy_peacoat", "collar": "navy_peacoat",
        "pants": "trench_dark", "coat_sleeve": True, "chest_scale": 1.10,
        "overlay": "coat_long", "overlay_color": "navy_peacoat", "overlay_accent": "navy_suit",
        "hair_style": "short_under_hat", "beard": True, "beard_color": "hair_gray",
        "hat": "captain_cap", "prop": "radio_R",
    },
    "NPC_Special_Boss_Cop": {
        "skin": "skin_warm", "shirt": "navy_suit", "collar": "shirt_white",
        "pants": "navy_peacoat", "coat_sleeve": True, "chest_scale": 1.06,
        "overlay": "jacket_suit", "overlay_color": "navy_suit", "overlay_accent": "trench_dark",
        "hair_style": "base", "hair_color": "hair_gray", "mustache": True,
        "eyewear": "shades", "badge": True, "prop": "coffee_dossier",
    },
    "NPC_Special_Boss_Syndicate": {
        "skin": "skin_fair", "shirt": "white_lab", "collar": "cyan_glow",
        "pants": "trench_dark", "coat_sleeve": True,
        "overlay": "coat_long", "overlay_color": "white_lab", "overlay_accent": "slate_suit",
        "hair_style": "mafia_slick",
        "eyewear": "goggles_forehead", "eyewear_color": "green_glow", "prop": "vial_R",
    },
    "NPC_Special_Story_Mentor": {
        "skin": "skin_warm", "shirt": "brown_cardigan", "collar": "shirt_white",
        "pants": "charcoal_mid", "overlay": "cardigan",
        "overlay_color": "brown_cardigan", "overlay_accent": "shirt_white",
        "hair_style": "base", "hair_color": "hair_gray",
        "beard": True, "beard_color": "hair_gray", "eyewear": "glasses", "prop": "phone_L",
    },
    "NPC_Special_Story_Lawyer": {
        "skin": "skin_light", "shirt": "navy_suit", "collar": "shirt_white",
        "pants": "navy_suit", "coat_sleeve": True,
        "overlay": "jacket_suit", "overlay_color": "navy_suit", "overlay_accent": "pocket_burgundy",
        "hair_style": "mafia_slick", "prop": "briefcase_R",
    },
    "NPC_Special_Story_Detective": {
        "skin": "skin_warm", "shirt": "tan_trench", "collar": "belt_leather",
        "pants": "charcoal_mid", "coat_sleeve": True,
        "overlay": "coat_long", "overlay_color": "tan_trench", "overlay_accent": "brown_cardigan",
        "hair_style": "short_under_hat", "hat": "fedora",
        "hat_color": "brown_cardigan", "hat_accent": "trench_dark",
        "badge": True, "prop": "coffee_dossier",
    },
    "NPC_Special_Story_Ally": {
        "skin": "skin_med", "shirt": "shirt_teal", "collar": "trench_dark",
        "pants": "denim_dark", "overlay": "backpack",
        "overlay_color": "shirt_teal", "overlay_accent": "trench_dark",
        "hair_style": "short_under_hat", "hat": "beanie",
        "hat_color": "pocket_burgundy", "hat_accent": "trench_dark", "prop": "phone_L",
    },
}

# 20 Modular Worker Outfit Recipes (matching workers.json visualVariants 01..20)
WORKER_SKINS = ["skin_light", "skin_warm", "skin_tan", "skin_deep"]
WORKER_HAIRS = ["hair_dark", "hair_brown", "hair_blonde", "hair_auburn", "hair_gray", "hair_brown"]

WORKER_STYLES = {
    "greenhouse_overalls": {"shirt": "off_white", "pants": "denim_light", "short_sleeve": True, "overlay": "overalls", "overlay_color": "green_apron", "hat": "sunhat"},
    "warehouse_vest":      {"shirt": "charcoal_mid", "pants": "denim_dark", "overlay": "hivis_vest", "hat": "cap", "hat_color": "navy_suit"},
    "lab_apron":           {"shirt": "white_lab", "pants": "charcoal_mid", "overlay": "apron", "overlay_color": "crate_blue", "overlay_accent": "white_lab", "eyewear": "goggles_forehead"},
    "courier_hoodie":      {"shirt": "crate_blue", "pants": "denim_dark", "overlay": "backpack", "overlay_accent": "phone_body", "hat": "cap", "hat_color": "crate_blue"},
    "mechanic_jumpsuit":   {"shirt": "navy_suit", "pants": "navy_suit", "belt": "belt_leather", "hat": "beanie", "hat_color": "charcoal_mid"},
    "janitor_uniform":     {"shirt": "shirt_teal", "pants": "charcoal_mid", "short_sleeve": True, "hat": "cap", "hat_color": "shirt_teal"},
    "security_bomber":     {"shirt": "trench_dark", "pants": "trench_inner", "overlay": "bomber", "overlay_color": "trench_dark", "overlay_accent": "charcoal_mid", "eyewear": "shades"},
    "street_windbreaker":  {"shirt": "signal_red", "sleeve": "off_white", "pants": "denim_dark", "hat": "beanie", "hat_color": "trench_dark"},
    "office_shirt":        {"shirt": "shirt_white", "collar": "shirt_white", "pants": "charcoal_mid", "eyewear": "glasses"},
    "foreman_hardhat":     {"shirt": "olive_work", "pants": "denim_dark", "overlay": "hivis_vest", "hat": "hardhat"},
    "trucker_flannel":     {"shirt": "pocket_burgundy", "collar": "trench_dark", "pants": "denim_light", "hat": "cap", "hat_color": "pocket_burgundy"},
    "cyber_hoodie":        {"shirt": "trench_dark", "collar": "cyan_glow", "pants": "trench_inner", "eyewear": "visor", "eyewear_color": "cyan_glow"},
    "broker_blazer":       {"shirt": "slate_suit", "pants": "trench_dark", "overlay": "jacket_suit", "overlay_color": "slate_suit", "overlay_accent": "pocket_burgundy", "eyewear": "shades"},
    "garden_gloves":       {"shirt": "olive_work", "pants": "brown_cardigan", "short_sleeve": True, "overlay": "apron", "overlay_color": "brown_cardigan", "overlay_accent": "olive_dark"},
    "packing_smock":       {"shirt": "crate_green", "pants": "charcoal_mid", "overlay": "apron", "overlay_color": "off_white", "overlay_accent": "crate_green"},
    "night_courier_pack":  {"shirt": "trench_dark", "pants": "trench_inner", "overlay": "backpack", "overlay_accent": "safety_orange", "hat": "beanie", "hat_color": "trench_dark"},
    "hazmat_lite":         {"shirt": "safety_yellow", "collar": "charcoal_mid", "pants": "safety_yellow", "eyewear": "respirator"},
    "dock_raincoat":       {"shirt": "safety_yellow", "pants": "navy_peacoat", "coat_sleeve": True, "hat": "beanie", "hat_color": "navy_peacoat"},
    "tactical_vest":       {"shirt": "olive_dark", "pants": "trench_dark", "overlay": "tactical_vest", "eyewear": "shades"},
    "casual_cap":          {"shirt": "brown_cardigan", "pants": "denim_light", "hat": "cap", "hat_color": "olive_work"},
}


def main():
    csv_path = os.path.join(PROJECT_ROOT, "Contract", "AssetRequests.csv")
    workers_json = os.path.join(PROJECT_ROOT, "Assets", "_Project", "Data", "workers.json")

    with open(workers_json, encoding="utf-8") as f:
        wdata = json.load(f)
    worker_style_by_id = {v["modelId"]: v["outfitStyle"] for v in wdata["visualVariants"]}

    with open(csv_path, encoding="utf-8") as f:
        rows = [r for r in csv.DictReader(f) if "Models/Characters/" in r["outputPath"]]

    os.makedirs(CHARS_OUT_DIR, exist_ok=True)
    report = []

    for idx, row in enumerate(rows):
        asset_id = row["assetId"]
        out_fbx = os.path.join(PROJECT_ROOT, row["outputPath"].replace("/", os.sep))

        if asset_id == "FPS_Arms":
            if not os.path.exists(out_fbx):
                report.append(btc.export_fps_arms())
            else:
                report.append({"file": os.path.basename(out_fbx), "status": "existing_phase2a", "size_bytes": os.path.getsize(out_fbx)})
            continue

        # Special Boss Mafia & Fixer Hung use our bespoke Phase 2A high-detail builders!
        if asset_id == "NPC_Special_Fixer_Hung":
            # Build using build_black_market_fixer logic targeting NPC_Special_Fixer_Hung.fbx
            src_info = btc.build_black_market_fixer()
            # Export directly to target path too
            export_fbx_unity(out_fbx, include_anim=False)
            src_info["file"] = os.path.basename(out_fbx)
            src_info["path"] = out_fbx
            src_info["size_bytes"] = os.path.getsize(out_fbx)
            report.append(src_info)
            continue

        if asset_id == "NPC_Special_Boss_Mafia":
            src_info = btc.build_mafia_boss()
            export_fbx_unity(out_fbx, include_anim=False)
            src_info["file"] = os.path.basename(out_fbx)
            src_info["path"] = out_fbx
            src_info["size_bytes"] = os.path.getsize(out_fbx)
            report.append(src_info)
            continue

        if asset_id in SPECIAL_RECIPES:
            info = build_character_from_recipe(asset_id, out_fbx, SPECIAL_RECIPES[asset_id])
            report.append(info)
            continue

        if asset_id in worker_style_by_id:
            w_num = int(asset_id.split("_")[-1])
            style_name = worker_style_by_id[asset_id]
            recipe = dict(WORKER_STYLES[style_name])
            recipe["skin"] = WORKER_SKINS[(w_num - 1) % len(WORKER_SKINS)]
            recipe["hair_color"] = WORKER_HAIRS[(w_num - 1) % len(WORKER_HAIRS)]
            if recipe.get("hat"):
                recipe["hair_style"] = "short_under_hat"
            info = build_character_from_recipe(asset_id, out_fbx, recipe)
            report.append(info)
            continue

        raise ValueError(f"Unhandled character assetId in CSV: {asset_id}")

    print(f"\n=== PHASE 2B CHARACTERS COMPLETE: {len(report)}/{len(rows)} ===")
    for item in report:
        print(f"  {item['file']:36s} | tris={item.get('tris','-'):>5} | bones={item.get('bones','-'):>2} | bytes={item['size_bytes']}")


if __name__ == "__main__":
    main()
