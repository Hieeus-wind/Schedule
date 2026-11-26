"""
Phase 2B Production Machine Builder (Blender 5.3).

Reads Contract/AssetRequests.csv (all rows targeting Assets/_Project/Art/Models/Machines/)
and Assets/_Project/Data/machines.json, then builds and exports ALL 108 machine FBX files
using 12 modular Chassis Templates x Tier Upgrades (T1-T4) + sub-type specializations.

CRITICAL BLENDER 5.3 FBX RULE (#19):
    ALL movable sub-meshes (Mixer_Blade_Pivot, Press_Piston_Pivot, Cam_Head_Pivot,
    Door_Pivot, Wheel_*, Trunk_Pivot, Fan_Blade_Pivot, Arm_Pivot) and Empties MUST be
    level-1 children of the root mesh (NEVER level-2 grandchildren) so
    bake_space_transform=True never double-swaps axes.

Run with:
    "C:\\Program Files\\Blender Foundation\\Blender 5.3\\blender.exe" --background --python Pipeline/blender/build_machines.py
"""

import csv
import json
import math
import os
import sys
import time
import bpy

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import blender_common as bc


# ---------------------------------------------------------------------------
# Tier Visual Style Definitions (T1 -> T4)
# ---------------------------------------------------------------------------
# Each tier returns (frame_col, frame_row, frame_mat, body_col, body_row, body_mat,
#                    accent_col, accent_row, accent_mat, glow_col, glow_row)
TIER_STYLES = {
    1: {
        "frame": (5, 2, "MAT_Palette_Matte"),      # Weathered wood / dark brown
        "body": (5, 4, "MAT_Palette_Metal"),       # Old dark iron
        "panel": (3, 2, "MAT_Palette_Matte"),      # Warm wood plank
        "accent": (7, 1, "MAT_Palette_Matte"),     # Rusty terracotta
        "trim": (6, 4, "MAT_Palette_Metal"),       # Dark iron trim
        "glow": (1, 6, "MAT_Emission_Glow"),       # Warm amber pilot light
    },
    2: {
        "frame": (5, 4, "MAT_Palette_Metal"),      # Structural dark steel
        "body": (3, 3, "MAT_Palette_Metal"),       # Industrial painted teal-blue
        "panel": (13, 3, "MAT_Palette_Plastic"),   # Industrial blue-slate casing
        "accent": (0, 5, "MAT_Palette_Plastic"),   # Safety yellow
        "trim": (4, 4, "MAT_Palette_Metal"),       # Painted steel trim
        "glow": (9, 6, "MAT_Emission_Glow"),       # Status green LED
    },
    3: {
        "frame": (3, 4, "MAT_Palette_Metal"),      # Heavy steel frame
        "body": (1, 4, "MAT_Palette_Metal"),       # Brushed stainless steel
        "panel": (2, 4, "MAT_Palette_Metal"),      # Satin steel paneling
        "accent": (12, 4, "MAT_Palette_Metal"),    # Copper / brass gauges & pipes
        "trim": (8, 5, "MAT_Palette_Plastic"),     # Industrial blue stripe
        "glow": (8, 6, "MAT_Emission_Glow"),       # Bright cyan LED
    },
    4: {
        "frame": (6, 4, "MAT_Palette_Metal"),      # Carbon-slate heavy frame
        "body": (0, 4, "MAT_Palette_Metal"),       # Polished alloy / chrome
        "panel": (14, 0, "MAT_Palette_Plastic"),   # High-tech dark slate housing
        "accent": (10, 5, "MAT_Palette_Plastic"),  # Tech emerald accent
        "trim": (1, 4, "MAT_Palette_Metal"),       # Chrome rail
        "glow": (7, 6, "MAT_Emission_Glow"),       # Electric blue/cyan telemetry
    },
}


def _name_seed(model_id: str) -> int:
    """Deterministic small integer hash for subtle per-model variation."""
    h = 0
    for ch in model_id:
        h = (h * 31 + ord(ch)) & 0xFFFF
    return h


def _parent_level1(child, root):
    """Attach child as a level-1 child of root preserving world transform."""
    bpy.context.view_layer.update()
    child.parent = root
    child.matrix_parent_inverse = root.matrix_world.inverted()
    bpy.context.view_layer.update()


def _add_tier_upgrades(parts: list, tier: int, w: float, d: float, top_z: float,
                       style: dict, front_y: float = None):
    """Add recognizable Tier 2/3/4 modular upgrades (pipes, gauges, LED screen, sensors)."""
    if front_y is None:
        front_y = -d / 2.0
    fc, fr, fm = style["frame"]
    ac, ar, am = style["accent"]
    gc, gr, gm = style["glow"]

    # T2+: Safety bumper bar & basic status beacon
    if tier >= 2:
        parts.append(bc.make_box(
            "Tier_SafetyBar", size=(w * 0.92, 0.028, 0.036),
            location=(0.0, front_y - 0.015, min(top_z * 0.45, 0.65)),
            col=ac, row=ar, mat_name=am, bevel_width=0.005
        ))
        parts.append(bc.make_cylinder(
            "Tier_StatusLED", radius=0.018, depth=0.025, vertices=8,
            location=(w * 0.36, front_y - 0.018, min(top_z - 0.08, 1.25)),
            rotation=(math.pi / 2, 0.0, 0.0),
            col=gc, row=gr, mat_name=gm, bevel_width=0.0
        ))

    # T3+: Side copper/steel manifold pipes + analog pressure gauge dial
    if tier >= 3:
        px = w * 0.48 + 0.03
        parts.append(bc.make_cylinder(
            "Tier_Pipe_V", radius=0.024, depth=max(0.35, top_z * 0.55), vertices=8,
            location=(px, 0.05, top_z * 0.48),
            col=12, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
        ))
        parts.append(bc.make_cylinder(
            "Tier_Gauge_Rim", radius=0.052, depth=0.028, vertices=10,
            location=(px + 0.01, -d * 0.25, top_z * 0.72),
            rotation=(math.pi / 2, 0.0, 0.0),
            col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
        ))
        parts.append(bc.make_cylinder(
            "Tier_Gauge_Face", radius=0.038, depth=0.012, vertices=10,
            location=(px + 0.01, -d * 0.25 - 0.015, top_z * 0.72),
            rotation=(math.pi / 2, 0.0, 0.0),
            col=0, row=15, mat_name="MAT_Palette_Plastic", bevel_width=0.0
        ))

    # T4: Telemetry LED screen housing + overhead sensor bar + glowing trim
    if tier >= 4:
        scr_x = -w * 0.32
        scr_z = min(top_z + 0.14, 1.65)
        parts.append(bc.make_box(
            "T4_Screen_Post", size=(0.04, 0.04, 0.22),
            location=(scr_x, front_y + 0.05, scr_z - 0.12),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
        ))
        parts.append(bc.make_box(
            "T4_Screen_Bezel", size=(0.28, 0.045, 0.18),
            location=(scr_x, front_y + 0.02, scr_z + 0.02),
            rotation=(math.radians(-18.0), 0.0, 0.0),
            col=14, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.006
        ))
        parts.append(bc.make_box(
            "T4_Screen_Glow", size=(0.23, 0.015, 0.13),
            location=(scr_x, front_y - 0.003, scr_z + 0.02),
            rotation=(math.radians(-18.0), 0.0, 0.0),
            col=gc, row=gr, mat_name=gm, bevel_width=0.0
        ))
        # Top sensor antenna
        parts.append(bc.make_cylinder(
            "T4_Sensor_Dome", radius=0.042, depth=0.04, vertices=10,
            location=(w * 0.34, 0.0, top_z + 0.03),
            col=8, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.003
        ))


def _add_standard_legs(parts: list, w: float, d: float, table_z: float, style: dict):
    """Build 4 chunky beveled legs with rubber feet."""
    fc, fr, fm = style["frame"]
    for i, (sx, sy) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1))):
        lx = sx * (w / 2.0 - 0.055)
        ly = sy * (d / 2.0 - 0.055)
        parts.append(bc.make_cylinder(
            f"Foot_{i}", radius=0.038, depth=0.032, vertices=8,
            location=(lx, ly, 0.016),
            col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.003
        ))
        parts.append(bc.make_box(
            f"Leg_{i}", size=(0.06, 0.06, max(0.10, table_z - 0.03)),
            location=(lx, ly, 0.032 + (table_z - 0.03) / 2.0),
            col=fc, row=fr, mat_name=fm, bevel_width=0.006
        ))


def _add_power_box(parts: list, x: float, y: float, z: float):
    """Rear electrical junction box and plug."""
    parts.append(bc.make_box(
        "Power_Box", size=(0.15, 0.09, 0.18),
        location=(x, y, z),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))
    parts.append(bc.make_cylinder(
        "Power_Plug", radius=0.024, depth=0.045, vertices=8,
        location=(x, y + 0.055, z), rotation=(math.pi / 2, 0.0, 0.0),
        col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.003
    ))


def _add_standard_sockets(root, in_pos, out_pos, stand_pos, pwr_pos):
    """Create the 4 required machine Empty sockets as level-1 children of root."""
    bc.create_empty("Input_Socket_01", location=in_pos, parent=root, display_size=0.14)
    bc.create_empty("Output_Socket_01", location=out_pos, parent=root, display_size=0.14)
    bc.create_empty("Worker_Stand_Anchor", location=stand_pos, parent=root, display_size=0.20)
    bc.create_empty("Power_Socket", location=pwr_pos, parent=root, display_size=0.12)


# ---------------------------------------------------------------------------
# 1. CHASSIS_GROW_POT
# ---------------------------------------------------------------------------
def build_chassis_grow_pot(m: dict, style: dict):
    mid = m["modelId"]
    tier = m["tier"]
    parts = []
    bc_c, bc_r, bc_m = style["body"]
    pc, pr, pm = style["panel"]
    ac, ar, am = style["accent"]

    if "HydroTray8" in mid or tier == 4:
        # 8-site hydroponic flood tray on steel stand
        w, d, tz = 1.60, 0.96, 0.62
        _add_standard_legs(parts, w, d, tz, style)
        parts.append(bc.make_box(
            "Reservoir_Tank", size=(1.10, 0.68, 0.32), location=(0.0, 0.0, 0.20),
            col=14, row=3, mat_name="MAT_Palette_Plastic", bevel_width=0.010
        ))
        parts.append(bc.make_box(
            "Hydro_Tray", size=(w, d, 0.14), location=(0.0, 0.0, tz + 0.07),
            col=0, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
        ))
        for ix in range(4):
            for iy in range(2):
                px = -0.54 + ix * 0.36
                py = -0.22 + iy * 0.44
                parts.append(bc.make_cylinder(
                    f"NetPot_{ix}_{iy}", radius=0.10, depth=0.08, vertices=10,
                    location=(px, py, tz + 0.16),
                    col=15, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.004
                ))
                parts.append(bc.make_cone(
                    f"Sprout_{ix}_{iy}", radius1=0.07, radius2=0.01, depth=0.14, vertices=6,
                    location=(px, py, tz + 0.25),
                    col=1, row=10, mat_name="MAT_Palette_Matte", bevel_width=0.0
                ))
        _add_tier_upgrades(parts, tier, w, d, tz + 0.18, style)
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        _add_standard_sockets(root, (-w / 2.0, 0.0, tz + 0.14), (w / 2.0, 0.0, tz + 0.14),
                              (0.0, -d / 2.0 - 0.55, 0.0), (w / 2.0, d / 2.0, 0.25))
    elif "PlantBed4" in mid or tier == 3:
        # 4-slot raised galvanized plant bed
        w, d, tz = 1.24, 0.88, 0.52
        _add_standard_legs(parts, w, d, tz, style)
        parts.append(bc.make_box(
            "Bed_Frame", size=(w, d, 0.28), location=(0.0, 0.0, tz + 0.14),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.010
        ))
        parts.append(bc.make_box(
            "Soil_Slab", size=(w - 0.08, d - 0.08, 0.04), location=(0.0, 0.0, tz + 0.27),
            col=11, row=10, mat_name="MAT_Palette_Matte", bevel_width=0.004
        ))
        for ix in (-0.30, 0.30):
            for iy in (-0.20, 0.20):
                parts.append(bc.make_cone(
                    f"Verdis_Plant_{ix}_{iy}", radius1=0.12, radius2=0.02, depth=0.24, vertices=7,
                    location=(ix, iy, tz + 0.38),
                    col=2, row=10, mat_name="MAT_Palette_Matte", bevel_width=0.0
                ))
        _add_tier_upgrades(parts, tier, w, d, tz + 0.28, style)
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        _add_standard_sockets(root, (-w / 2.0, 0.0, tz + 0.20), (w / 2.0, 0.0, tz + 0.20),
                              (0.0, -d / 2.0 - 0.55, 0.0), (w / 2.0, d / 2.0, 0.25))
    else:
        # T1 Terracotta/Plastic GrowPot or T2 FabricAirPot
        is_fabric = "Fabric" in mid or tier == 2
        pot_col = (15, 5, "MAT_Palette_Matte") if is_fabric else (6, 1, "MAT_Palette_Matte")
        parts.append(bc.make_cylinder(
            "Saucer", radius=0.25, depth=0.045, vertices=12, location=(0.0, 0.0, 0.0225),
            col=5, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.004
        ))
        parts.append(bc.make_cone(
            "Pot_Body", radius1=0.19, radius2=0.24, depth=0.38, vertices=12,
            location=(0.0, 0.0, 0.23),
            col=pot_col[0], row=pot_col[1], mat_name=pot_col[2], bevel_width=0.006
        ))
        parts.append(bc.make_cylinder(
            "Pot_Rim", radius=0.255, depth=0.045, vertices=12, location=(0.0, 0.0, 0.41),
            col=ac if is_fabric else 7, row=ar if is_fabric else 1,
            mat_name=am if is_fabric else "MAT_Palette_Matte", bevel_width=0.005
        ))
        parts.append(bc.make_cylinder(
            "Soil_Top", radius=0.22, depth=0.03, vertices=12, location=(0.0, 0.0, 0.40),
            col=11, row=10, mat_name="MAT_Palette_Matte", bevel_width=0.0
        ))
        # Side handles for fabric air pot
        if is_fabric:
            for sx in (-0.25, 0.25):
                parts.append(bc.make_box(
                    f"Handle_{sx}", size=(0.03, 0.09, 0.08), location=(sx, 0.0, 0.34),
                    col=0, row=5, mat_name="MAT_Palette_Matte", bevel_width=0.004
                ))
        else:
            parts.append(bc.make_box(
                "Pot_Label", size=(0.10, 0.025, 0.050), location=(0.0, -0.226, 0.24),
                rotation=(math.radians(7), 0, 0), col=8, row=2,
                mat_name="MAT_Palette_Matte", bevel_width=0.005
            ))
        # Small fictional Verdis seedling
        parts.append(bc.make_cone(
            "Verdis_Sprout", radius1=0.09, radius2=0.015, depth=0.18, vertices=7,
            location=(0.0, 0.0, 0.50),
            col=1, row=10, mat_name="MAT_Palette_Matte", bevel_width=0.0
        ))
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        _add_standard_sockets(root, (0.0, 0.0, 0.48), (0.0, 0.0, 0.52),
                              (0.0, -0.65, 0.0), (0.24, 0.0, 0.12))
    return root


# ---------------------------------------------------------------------------
# 2. CHASSIS_GROW_LIGHT (Lights, Grow Tents, Greenhouses)
# ---------------------------------------------------------------------------
def build_chassis_grow_light(m: dict, style: dict):
    mid = m["modelId"]
    tier = m["tier"]
    parts = []
    fc, fr, fm = style["frame"]
    bc_c, bc_r, bc_m = style["body"]
    gc, gr, gm = style["glow"]

    if "Tent" in mid or "Greenhouse" in mid:
        # Enclosed Grow Tent or Greenhouse Pod
        is_gh = "Greenhouse" in mid
        w = 1.65 if is_gh else 1.25
        d = 1.35 if is_gh else 1.15
        h = 2.15 if is_gh else 1.95
        wall_col = (10, 13, "MAT_Palette_Plastic") if is_gh else (14, 0, "MAT_Palette_Matte")
        # Corner frame posts
        for i, (sx, sy) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1))):
            parts.append(bc.make_box(
                f"Post_{i}", size=(0.06, 0.06, h),
                location=(sx * (w / 2.0 - 0.03), sy * (d / 2.0 - 0.03), h / 2.0),
                col=fc, row=fr, mat_name=fm, bevel_width=0.005
            ))
        # Base tray
        parts.append(bc.make_box(
            "Base_Tray", size=(w, d, 0.10), location=(0.0, 0.0, 0.05),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
        ))
        # Back, Left, Right, Top panels (front has open/window viewing doorway)
        parts.append(bc.make_box(
            "Wall_Back", size=(w - 0.04, 0.04, h - 0.12), location=(0.0, d / 2.0 - 0.02, h / 2.0 + 0.04),
            col=wall_col[0], row=wall_col[1], mat_name=wall_col[2], bevel_width=0.006
        ))
        for sx in (-1, 1):
            parts.append(bc.make_box(
                f"Wall_Side_{sx}", size=(0.04, d - 0.06, h - 0.12),
                location=(sx * (w / 2.0 - 0.02), 0.0, h / 2.0 + 0.04),
                col=wall_col[0], row=wall_col[1], mat_name=wall_col[2], bevel_width=0.006
            ))
        parts.append(bc.make_box(
            "Roof_Cap", size=(w + 0.04, d + 0.04, 0.08), location=(0.0, 0.0, h - 0.02),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.008
        ))
        # Interior grow light bar
        parts.append(bc.make_box(
            "Inner_LightBar", size=(w * 0.72, 0.24, 0.045), location=(0.0, 0.0, h - 0.16),
            col=6 if tier >= 3 else 0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.003
        ))
        # Top exhaust duct port
        parts.append(bc.make_cylinder(
            "Exhaust_Duct", radius=0.11, depth=0.18, vertices=10,
            location=(w * 0.28, d * 0.2, h + 0.08),
            col=3, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
        ))
        _add_tier_upgrades(parts, tier, w, d, h, style)
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        _add_standard_sockets(root, (-w / 2.0, 0.0, 0.5), (w / 2.0, 0.0, 0.5),
                              (0.0, -d / 2.0 - 0.65, 0.0), (w / 2.0, d / 2.0, 0.35))
    else:
        # Standing Overhead Grow Light Frame (Halogen / Fluorescent / FullSpecLED / QuantumLED)
        w = 0.78 + 0.14 * tier
        d = 0.58 + 0.06 * tier
        h = 1.68 + 0.06 * tier
        # Weighted H-base + side uprights
        for sx in (-w / 2.0, w / 2.0):
            parts.append(bc.make_box(
                f"Base_Foot_{sx}", size=(0.08, d, 0.045), location=(sx, 0.0, 0.0225),
                col=fc, row=fr, mat_name=fm, bevel_width=0.005
            ))
            parts.append(bc.make_cylinder(
                f"Stand_Post_{sx}", radius=0.024, depth=h, vertices=8,
                location=(sx, 0.0, h / 2.0),
                col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.003
            ))
        parts.append(bc.make_box(
            "Cross_Bar", size=(w, 0.04, 0.04), location=(0.0, d / 2.0 - 0.05, 0.10),
            col=fc, row=fr, mat_name=fm, bevel_width=0.004
        ))
        # Lamp hood & emitter panel
        parts.append(bc.make_box(
            "Lamp_Hood", size=(w - 0.06, d * 0.62, 0.09), location=(0.0, 0.0, h - 0.06),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.008
        ))
        glow_col = 0 if tier == 1 else (12 if tier == 2 else (6 if tier == 3 else 5))
        parts.append(bc.make_box(
            "Lamp_Emitter", size=(w - 0.14, d * 0.48, 0.022), location=(0.0, 0.0, h - 0.115),
            col=glow_col, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0
        ))
        # Ballast box on right post
        parts.append(bc.make_box(
            "Ballast_Box", size=(0.14, 0.12, 0.22), location=(w / 2.0 + 0.07, 0.0, 0.95),
            col=style["panel"][0], row=style["panel"][1], mat_name=style["panel"][2], bevel_width=0.006
        ))
        _add_tier_upgrades(parts, tier, w, d, h, style)
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        _add_standard_sockets(root, (-w / 2.0, 0.0, 0.5), (w / 2.0, 0.0, 0.5),
                              (0.0, -d / 2.0 - 0.55, 0.0), (w / 2.0 + 0.14, 0.0, 0.95))
    return root


# ---------------------------------------------------------------------------
# 3. CHASSIS_CLIMATE_UNIT (Fans, Sprinklers, Carbon Filters, Pumps, Scrubbers)
# ---------------------------------------------------------------------------
def build_chassis_climate_unit(m: dict, style: dict):
    mid = m["modelId"]
    tier = m["tier"]
    parts = []
    bc_c, bc_r, bc_m = style["body"]
    pc, pr, pm = style["panel"]
    ac, ar, am = style["accent"]

    w = 0.55 + 0.16 * tier
    d = 0.52 + 0.12 * tier
    h = 0.78 + 0.22 * tier

    # Heavy skid base
    parts.append(bc.make_box(
        "Skid_Base", size=(w + 0.06, d + 0.06, 0.08), location=(0.0, 0.0, 0.04),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
    ))

    has_fan = any(k in mid for k in ("Fan", "Filter", "Extractor", "Scrubber", "Neutralizer"))
    if "Sprinkler" in mid or "Mist" in mid or "Pump" in mid:
        # Tank + manifold rail + pressure nozzles
        parts.append(bc.make_cylinder(
            "Fluid_Tank", radius=w * 0.34, depth=h * 0.72, vertices=12,
            location=(-w * 0.14, 0.0, 0.08 + h * 0.36),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.008
        ))
        parts.append(bc.make_box(
            "Pump_Motor", size=(w * 0.34, d * 0.45, h * 0.42),
            location=(w * 0.26, 0.0, 0.08 + h * 0.21),
            col=pc, row=pr, mat_name=pm, bevel_width=0.006
        ))
        # Overhead mist rail
        parts.append(bc.make_cylinder(
            "Mist_Rail", radius=0.025, depth=w * 0.9, vertices=8,
            location=(0.0, -d * 0.2, h + 0.06), rotation=(0.0, math.pi / 2, 0.0),
            col=12, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
        ))
        for nx in (-w * 0.3, 0.0, w * 0.3):
            parts.append(bc.make_cone(
                f"Nozzle_{nx}", radius1=0.022, radius2=0.008, depth=0.06, vertices=8,
                location=(nx, -d * 0.2, h + 0.01),
                col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002
            ))
    else:
        # Cylindrical canister / HVAC blower housing
        parts.append(bc.make_box(
            "Climate_Housing", size=(w, d, h * 0.78), location=(0.0, 0.0, 0.08 + h * 0.39),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.010
        ))
        # Front intake shroud ring
        parts.append(bc.make_cylinder(
            "Intake_Shroud", radius=min(w, h) * 0.32, depth=0.10, vertices=14,
            location=(0.0, -d / 2.0 - 0.04, 0.08 + h * 0.42),
            rotation=(math.pi / 2, 0.0, 0.0),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
        ))
        # Top filter canister / exhaust stack
        parts.append(bc.make_cylinder(
            "Exhaust_Stack", radius=w * 0.22, depth=0.28, vertices=12,
            location=(0.0, 0.05, 0.08 + h * 0.78 + 0.12),
            col=ac, row=ar, mat_name=am, bevel_width=0.006
        ))

    _add_power_box(parts, w * 0.35, d / 2.0 + 0.03, 0.32)
    _add_tier_upgrades(parts, tier, w, d, h + 0.12, style)
    root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))

    if has_fan:
        # Animated level-1 Fan_Blade_Pivot
        fan_z = 0.08 + h * 0.42
        fan_y = -d / 2.0 - 0.06
        fparts = [
            bc.make_cylinder(
                "Fan_Hub", radius=0.045, depth=0.04, vertices=10,
                location=(0.0, fan_y, fan_z), rotation=(math.pi / 2, 0.0, 0.0),
                col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
            )
        ]
        blade_len = min(w, h) * 0.24
        for i in range(4):
            ang = math.radians(i * 90.0)
            bx = math.cos(ang) * (blade_len * 0.55)
            bz = fan_z + math.sin(ang) * (blade_len * 0.55)
            fparts.append(bc.make_box(
                f"Fan_Blade_{i}", size=(blade_len, 0.014, 0.055),
                location=(bx, fan_y, bz), rotation=(math.radians(18.0), -ang, 0.0),
                col=ac, row=ar, mat_name=am, bevel_width=0.002
            ))
        fan_obj = bc.join_objects(fparts, "Fan_Blade_Pivot", origin_world=(0.0, fan_y, fan_z))
        _parent_level1(fan_obj, root)

    _add_standard_sockets(root, (-w / 2.0 - 0.05, 0.0, h * 0.5), (w / 2.0 + 0.05, 0.0, h * 0.5),
                          (0.0, -d / 2.0 - 0.65, 0.0), (w * 0.35, d / 2.0 + 0.10, 0.32))
    return root


# ---------------------------------------------------------------------------
# 4. CHASSIS_WORKBENCH (Prep Tables, Rolling, Fillet, Sewing, Soldering, Packing)
# ---------------------------------------------------------------------------
def build_chassis_workbench(m: dict, style: dict):
    mid = m["modelId"]
    tier = m["tier"]
    parts = []
    bc_c, bc_r, bc_m = style["body"]
    pc, pr, pm = style["panel"]
    ac, ar, am = style["accent"]

    w = 1.38 + 0.14 * (tier - 1)
    d = 0.76
    tz = 0.84

    _add_standard_legs(parts, w, d, tz, style)
    # Lower storage shelf
    parts.append(bc.make_box(
        "Lower_Shelf", size=(w - 0.10, d - 0.10, 0.032), location=(0.0, 0.0, 0.24),
        col=pc, row=pr, mat_name=pm, bevel_width=0.005
    ))
    # Main tabletop slab
    parts.append(bc.make_box(
        "Table_Top", size=(w + 0.04, d + 0.04, 0.065), location=(0.0, 0.0, tz),
        col=bc_c if tier >= 2 else 2, row=bc_r if tier >= 2 else 2,
        mat_name=bc_m if tier >= 2 else "MAT_Palette_Matte", bevel_width=0.008
    ))
    # Rear pegboard / backsplash riser
    parts.append(bc.make_box(
        "Back_Riser", size=(w, 0.055, 0.48), location=(0.0, d / 2.0 - 0.02, tz + 0.26),
        col=pc, row=pr, mat_name=pm, bevel_width=0.006
    ))
    # Overhead task light bar
    parts.append(bc.make_box(
        "Task_Lamp", size=(w * 0.68, 0.08, 0.035), location=(0.0, d / 2.0 - 0.14, tz + 0.52),
        col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.003
    ))

    # Specialized benchtop tools based on modelId
    if "Sewing" in mid or "Embroidery" in mid:
        parts.append(bc.make_box(
            "Sewing_Base", size=(0.44, 0.24, 0.07), location=(-0.10, 0.0, tz + 0.065),
            col=14, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.006
        ))
        parts.append(bc.make_box(
            "Sewing_Arm", size=(0.38, 0.12, 0.24), location=(-0.06, 0.02, tz + 0.20),
            col=8, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.008
        ))
        parts.append(bc.make_cylinder(
            "Spool", radius=0.035, depth=0.09, vertices=10, location=(0.10, 0.04, tz + 0.36),
            col=6, row=5, mat_name="MAT_Palette_Matte", bevel_width=0.003
        ))
    elif "Soldering" in mid or "Reflow" in mid:
        parts.append(bc.make_box(
            "Solder_Unit", size=(0.34, 0.24, 0.18), location=(-0.26, 0.06, tz + 0.12),
            col=8, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.006
        ))
        parts.append(bc.make_box(
            "PCB_Mat", size=(0.50, 0.36, 0.014), location=(0.18, -0.04, tz + 0.04),
            col=10, row=5, mat_name="MAT_Palette_Plastic", bevel_width=0.002
        ))
        parts.append(bc.make_box(
            "Solder_Display", size=(0.12, 0.015, 0.06), location=(-0.26, -0.062, tz + 0.14),
            col=9, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0
        ))
    elif "Fish" in mid:
        parts.append(bc.make_box(
            "Cutting_Board", size=(0.68, 0.44, 0.03), location=(-0.12, -0.02, tz + 0.048),
            col=0, row=15, mat_name="MAT_Palette_Plastic", bevel_width=0.004
        ))
        parts.append(bc.make_box(
            "Drain_Sink", size=(0.36, 0.38, 0.12), location=(0.42, 0.0, tz + 0.02),
            col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
        ))
    elif "Cigar" in mid:
        parts.append(bc.make_box(
            "Rolling_Mold", size=(0.48, 0.28, 0.08), location=(-0.14, 0.0, tz + 0.07),
            col=4, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.006
        ))
        parts.append(bc.make_box(
            "Leaf_Tray", size=(0.38, 0.32, 0.05), location=(0.36, 0.02, tz + 0.055),
            col=2, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.005
        ))
    else:
        # Generic prep / restoration / gilding / speed-bagging tools + scale + bins
        parts.append(bc.make_box(
            "Work_Mat", size=(0.56, 0.40, 0.018), location=(-0.10, -0.04, tz + 0.042),
            col=ac, row=ar, mat_name=am, bevel_width=0.003
        ))
        parts.append(bc.make_box(
            "Tool_Tray", size=(0.32, 0.28, 0.07), location=(0.40, 0.06, tz + 0.068),
            col=3, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
        ))
        parts.append(bc.make_cylinder(
            "Jar_01", radius=0.065, depth=0.16, vertices=10, location=(-0.48, 0.12, tz + 0.11),
            col=9, row=13, mat_name="MAT_Palette_Plastic", bevel_width=0.004
        ))

    _add_power_box(parts, w * 0.38, d / 2.0 + 0.03, 0.45)
    _add_tier_upgrades(parts, tier, w, d, tz + 0.54, style)
    root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
    _add_standard_sockets(root, (-w / 2.0, 0.0, tz + 0.08), (w / 2.0, 0.0, tz + 0.08),
                          (0.0, -d / 2.0 - 0.55, 0.0), (w * 0.38, d / 2.0 + 0.10, 0.45))
    return root


# ---------------------------------------------------------------------------
# 5. CHASSIS_MIXER (Mixing Stations with Mixer_Blade_Pivot)
# ---------------------------------------------------------------------------
def build_chassis_mixer(m: dict, style: dict):
    mid = m["modelId"]
    tier = m["tier"]
    parts = []
    bc_c, bc_r, bc_m = style["body"]
    pc, pr, pm = style["panel"]
    ac, ar, am = style["accent"]

    w = 1.04 + 0.12 * tier
    d = 0.72 + 0.05 * tier
    tz = 0.68

    _add_standard_legs(parts, w, d, tz, style)
    parts.append(bc.make_box(
        "Lower_Shelf", size=(w - 0.08, d - 0.08, 0.035), location=(0.0, 0.0, 0.22),
        col=4, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))
    parts.append(bc.make_box(
        "Main_Deck", size=(w + 0.04, d + 0.04, 0.065), location=(0.0, 0.0, tz),
        col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.008
    ))
    # Under-deck motor
    parts.append(bc.make_cylinder(
        "Drive_Motor", radius=0.13, depth=0.32, vertices=12,
        location=(0.0, 0.02, 0.40), rotation=(0.0, math.pi / 2, 0.0),
        col=pc, row=pr, mat_name=pm, bevel_width=0.006
    ))
    # Central mixing drum
    drum_r = 0.25 + 0.03 * tier
    drum_h = 0.40 + 0.05 * tier
    drum_z0 = tz + 0.032
    parts.append(bc.make_cylinder(
        "Drum_Body", radius=drum_r, depth=drum_h, vertices=14,
        location=(0.0, 0.02, drum_z0 + drum_h / 2.0),
        col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.008
    ))
    parts.append(bc.make_cylinder(
        "Drum_Rim", radius=drum_r + 0.025, depth=0.04, vertices=14,
        location=(0.0, 0.02, drum_z0 + drum_h),
        col=3, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))
    # Hopper funnel on left
    parts.append(bc.make_cone(
        "Hopper_Funnel", radius1=0.075, radius2=0.20, depth=0.26, vertices=10,
        location=(-w * 0.38, 0.02, drum_z0 + drum_h + 0.22),
        col=ac, row=ar, mat_name=am, bevel_width=0.006
    ))
    parts.append(bc.make_box(
        "Hopper_Post", size=(0.055, 0.055, drum_h + 0.20),
        location=(-w * 0.42, 0.14, tz + (drum_h + 0.20) / 2.0),
        col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))
    # Output chute on right
    parts.append(bc.make_box(
        "Output_Chute", size=(0.26, 0.16, 0.09),
        location=(w * 0.36, 0.02, tz + 0.14), rotation=(0.0, math.radians(16.0), 0.0),
        col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
    ))

    _add_power_box(parts, w * 0.38, d / 2.0 + 0.03, 0.44)
    _add_tier_upgrades(parts, tier, w, d, drum_z0 + drum_h + 0.10, style)
    root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))

    # Level-1 animated Mixer_Blade_Pivot
    bp_z = drum_z0 + drum_h + 0.02
    bparts = [
        bc.make_cylinder(
            "Blade_Shaft", radius=0.03, depth=0.20, vertices=10,
            location=(0.0, 0.02, bp_z + 0.04),
            col=0, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
        )
    ]
    for i in range(3):
        ang = math.radians(i * 120.0)
        bparts.append(bc.make_box(
            f"Blade_{i}", size=(drum_r * 0.68, 0.022, 0.075),
            location=(math.cos(ang) * drum_r * 0.42, 0.02 + math.sin(ang) * drum_r * 0.42, bp_z + 0.05),
            rotation=(math.radians(22.0), 0.0, ang),
            col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
        ))
    blade_obj = bc.join_objects(bparts, "Mixer_Blade_Pivot", origin_world=(0.0, 0.02, bp_z))
    _parent_level1(blade_obj, root)

    _add_standard_sockets(root, (-w * 0.38, 0.02, drum_z0 + drum_h + 0.36),
                          (w * 0.48, 0.02, tz + 0.10),
                          (0.0, -d / 2.0 - 0.58, 0.0),
                          (w * 0.38, d / 2.0 + 0.10, 0.44))
    return root


# ---------------------------------------------------------------------------
# 6. CHASSIS_PROCESSOR (Dryers, Sifters, Cookers, Tanks, Refiners, Crystallizers, Centrifuges)
# ---------------------------------------------------------------------------
def build_chassis_processor(m: dict, style: dict):
    mid = m["modelId"]
    tier = m["tier"]
    parts = []
    bc_c, bc_r, bc_m = style["body"]
    pc, pr, pm = style["panel"]
    ac, ar, am = style["accent"]
    gc, gr, gm = style["glow"]

    w = 1.12 + 0.14 * (tier - 1)
    d = 0.80 + 0.06 * (tier - 1)
    h = 1.38 + 0.18 * (tier - 1)

    if "DryingRack" in mid:
        # Multi-tier wooden/mesh drying rack
        _add_standard_legs(parts, w, d, h, style)
        for sz in (0.35, 0.68, 1.01, 1.34):
            parts.append(bc.make_box(
                f"Rack_Tray_{sz}", size=(w - 0.06, d - 0.06, 0.035),
                location=(0.0, 0.0, sz),
                col=2, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.004
            ))
    elif "Centrifuge" in mid or "Refiner" in mid:
        # Heavy industrial drum centrifuge
        parts.append(bc.make_box(
            "Base_Pedestal", size=(w, d, 0.24), location=(0.0, 0.0, 0.12),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
        ))
        parts.append(bc.make_cylinder(
            "Centrifuge_Drum", radius=min(w, d) * 0.42, depth=h * 0.58, vertices=16,
            location=(0.0, 0.0, 0.24 + h * 0.29),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.010
        ))
        parts.append(bc.make_cylinder(
            "Drum_Lid", radius=min(w, d) * 0.44, depth=0.08, vertices=16,
            location=(0.0, 0.0, 0.24 + h * 0.60),
            col=pc, row=pr, mat_name=pm, bevel_width=0.008
        ))
        parts.append(bc.make_cylinder(
            "Lid_Window", radius=min(w, d) * 0.20, depth=0.02, vertices=12,
            location=(0.0, 0.0, 0.24 + h * 0.645),
            col=gc, row=gr, mat_name=gm, bevel_width=0.0
        ))
    elif "Crystal" in mid or "ReactionTank" in mid:
        # Single or Twin vertical reaction/crystallization vat with glowing sight glass
        count = 2 if "Twin" in mid else 1
        parts.append(bc.make_box(
            "Vat_Skid", size=(w, d, 0.18), location=(0.0, 0.0, 0.09),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
        ))
        xs = (-w * 0.24, w * 0.24) if count == 2 else (0.0,)
        for idx, vx in enumerate(xs):
            vr = 0.24 if count == 2 else 0.30
            parts.append(bc.make_cylinder(
                f"Vat_{idx}", radius=vr, depth=h * 0.72, vertices=14,
                location=(vx, 0.0, 0.18 + h * 0.36),
                col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.008
            ))
            parts.append(bc.make_cone(
                f"Vat_Dome_{idx}", radius1=vr, radius2=vr * 0.45, depth=0.18, vertices=14,
                location=(vx, 0.0, 0.18 + h * 0.72 + 0.09),
                col=3, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
            ))
            # Glowing sight strip
            parts.append(bc.make_box(
                f"Sight_Glass_{idx}", size=(0.08, 0.04, h * 0.44),
                location=(vx, -vr - 0.01, 0.18 + h * 0.36),
                col=gc, row=gr, mat_name=gm, bevel_width=0.002
            ))
    else:
        # Cabinet processor (DryingCabinet, CuringChamber, ThermalCooker, PowderSifter)
        parts.append(bc.make_box(
            "Cabinet_Plinth", size=(w, d, 0.12), location=(0.0, 0.0, 0.06),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
        ))
        parts.append(bc.make_box(
            "Cabinet_Body", size=(w, d, h - 0.12), location=(0.0, 0.0, 0.12 + (h - 0.12) / 2.0),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.010
        ))
        # Front viewing window + latch handle
        parts.append(bc.make_box(
            "Front_Window", size=(w * 0.56, 0.03, h * 0.36),
            location=(-w * 0.08, -d / 2.0 - 0.01, h * 0.62),
            col=gc, row=gr, mat_name=gm, bevel_width=0.003
        ))
        parts.append(bc.make_box(
            "Front_Handle", size=(0.04, 0.06, 0.24),
            location=(w * 0.32, -d / 2.0 - 0.03, h * 0.56),
            col=ac, row=ar, mat_name=am, bevel_width=0.004
        ))

    _add_power_box(parts, w * 0.36, d / 2.0 + 0.03, 0.45)
    _add_tier_upgrades(parts, tier, w, d, h, style)
    root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
    _add_standard_sockets(root, (-w / 2.0 - 0.05, 0.0, h * 0.5), (w / 2.0 + 0.05, 0.0, h * 0.5),
                          (0.0, -d / 2.0 - 0.62, 0.0), (w * 0.36, d / 2.0 + 0.10, 0.45))
    return root


# ---------------------------------------------------------------------------
# 7. CHASSIS_PRESS_BOTTLER (Pill Presses, Can Seamers, Stills, Barrels, Sealers, Packers)
# ---------------------------------------------------------------------------
def build_chassis_press_bottler(m: dict, style: dict):
    mid = m["modelId"]
    tier = m["tier"]
    parts = []
    bc_c, bc_r, bc_m = style["body"]
    pc, pr, pm = style["panel"]
    ac, ar, am = style["accent"]

    w = 1.10 + 0.14 * (tier - 1)
    d = 0.78 + 0.05 * (tier - 1)
    tz = 0.76
    has_piston = any(k in mid for k in ("Press", "Seamer", "Sealer", "Packer", "Bottling", "Beverage"))

    if "Barrel" in mid:
        # Oak Aging Barrel or Quad Barrel Rack
        is_quad = "Quad" in mid
        if is_quad:
            parts.append(bc.make_box(
                "Rack_Frame", size=(1.42, 0.84, 0.12), location=(0.0, 0.0, 0.06),
                col=5, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.008
            ))
            for bx in (-0.36, 0.36):
                for bz in (0.42, 1.06):
                    parts.append(bc.make_cylinder(
                        f"Barrel_{bx}_{bz}", radius=0.28, depth=0.72, vertices=12,
                        location=(bx, 0.0, bz), rotation=(math.pi / 2, 0.0, 0.0),
                        col=3, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.008
                    ))
                    for hy in (-0.22, 0.22):
                        parts.append(bc.make_cylinder(
                            f"Hoop_{bx}_{bz}_{hy}", radius=0.292, depth=0.035, vertices=12,
                            location=(bx, hy, bz), rotation=(math.pi / 2, 0.0, 0.0),
                            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
                        ))
            top_z = 1.40
        else:
            parts.append(bc.make_cylinder(
                "Barrel_Body", radius=0.32, depth=0.88, vertices=14,
                location=(0.0, 0.0, 0.44),
                col=3, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.010
            ))
            for hz in (0.18, 0.44, 0.70):
                parts.append(bc.make_cylinder(
                    f"Hoop_{hz}", radius=0.334, depth=0.04, vertices=14,
                    location=(0.0, 0.0, hz),
                    col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
                ))
            top_z = 0.90
        w, d = (1.44, 0.86) if is_quad else (0.72, 0.72)
    elif "Still" in mid:
        # Copper Pot Still or Column Reflux Still
        parts.append(bc.make_box(
            "Still_Base", size=(w, d, 0.16), location=(0.0, 0.0, 0.08),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
        ))
        parts.append(bc.make_cylinder(
            "Boiler_Pot", radius=0.34, depth=0.66, vertices=14,
            location=(-0.18, 0.0, 0.49),
            col=13, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.010
        ))
        col_h = 0.95 if "Column" in mid else 0.52
        parts.append(bc.make_cylinder(
            "Still_Column", radius=0.11, depth=col_h, vertices=12,
            location=(-0.18, 0.0, 0.82 + col_h / 2.0),
            col=12, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
        ))
        parts.append(bc.make_cylinder(
            "Condenser_Coil", radius=0.18, depth=0.58, vertices=12,
            location=(0.34, 0.0, 0.45),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.008
        ))
        parts.append(bc.make_cylinder(
            "Lyne_Arm", radius=0.04, depth=0.56, vertices=8,
            location=(0.08, 0.0, 0.82 + col_h - 0.08), rotation=(0.0, math.radians(78.0), 0.0),
            col=12, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
        ))
        top_z = 0.84 + col_h
    else:
        # Press / Bottler / Scale / Sealer / CasePacker C-Frame or H-Frame
        _add_standard_legs(parts, w, d, tz, style)
        parts.append(bc.make_box(
            "Work_Deck", size=(w + 0.04, d + 0.04, 0.065), location=(0.0, 0.0, tz),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.008
        ))
        # Upright press arch columns + heavy crown head
        for sx in (-w * 0.34, w * 0.34):
            parts.append(bc.make_box(
                f"Arch_Col_{sx}", size=(0.09, 0.12, 0.72),
                location=(sx, 0.04, tz + 0.38),
                col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
            ))
        parts.append(bc.make_box(
            "Press_Crown", size=(w * 0.82, 0.28, 0.18),
            location=(0.0, 0.04, tz + 0.78),
            col=pc, row=pr, mat_name=pm, bevel_width=0.008
        ))
        # Die anvil plate on deck
        parts.append(bc.make_box(
            "Anvil_Plate", size=(0.36, 0.30, 0.06),
            location=(0.0, 0.0, tz + 0.06),
            col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
        ))
        top_z = tz + 0.88

    _add_power_box(parts, w * 0.38, d / 2.0 + 0.03, 0.42)
    _add_tier_upgrades(parts, tier, w, d, top_z, style)
    root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))

    if has_piston:
        # Level-1 animated Press_Piston_Pivot
        pz = tz + 0.44
        pparts = [
            bc.make_cylinder(
                "Piston_Rod", radius=0.048, depth=0.38, vertices=10,
                location=(0.0, 0.0, pz + 0.14),
                col=0, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
            ),
            bc.make_box(
                "Press_Head", size=(0.28, 0.24, 0.08),
                location=(0.0, 0.0, pz - 0.06),
                col=ac, row=ar, mat_name=am, bevel_width=0.006
            ),
        ]
        piston_obj = bc.join_objects(pparts, "Press_Piston_Pivot", origin_world=(0.0, 0.0, pz))
        _parent_level1(piston_obj, root)

    _add_standard_sockets(root, (-w / 2.0 - 0.05, 0.0, tz + 0.10),
                          (w / 2.0 + 0.05, 0.0, tz + 0.10),
                          (0.0, -d / 2.0 - 0.60, 0.0),
                          (w * 0.38, d / 2.0 + 0.10, 0.42))
    return root


# ---------------------------------------------------------------------------
# 8. CHASSIS_STORAGE_RACK (Shelves, Pallet Racks, Safes, Vaults, DropBoxes, EV Dock)
# ---------------------------------------------------------------------------
def build_chassis_storage_rack(m: dict, style: dict):
    mid = m["modelId"]
    tier = m["tier"]
    parts = []
    bc_c, bc_r, bc_m = style["body"]
    pc, pr, pm = style["panel"]
    ac, ar, am = style["accent"]
    gc, gr, gm = style["glow"]

    if any(k in mid for k in ("DropBox", "Safe", "Vault", "Stash")):
        # Secure Lockbox / Safe / Vault with articulated Door_Pivot + Loot_Anchor
        is_vault = "Vault" in mid
        w = 0.92 if is_vault else 0.58
        d = 0.78 if is_vault else 0.48
        h = 1.48 if is_vault else 0.86
        wall = 0.05
        # Hollow cabinet shell
        parts.append(bc.make_box(
            "Safe_Bottom", size=(w, d, wall), location=(0.0, 0.0, wall / 2.0),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.006
        ))
        parts.append(bc.make_box(
            "Safe_Top", size=(w, d, wall), location=(0.0, 0.0, h - wall / 2.0),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.006
        ))
        for sx in (-1, 1):
            parts.append(bc.make_box(
                f"Safe_Side_{sx}", size=(wall, d, h), location=(sx * (w / 2.0 - wall / 2.0), 0.0, h / 2.0),
                col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.006
            ))
        parts.append(bc.make_box(
            "Safe_Back", size=(w - 2 * wall, wall, h - 2 * wall),
            location=(0.0, d / 2.0 - wall / 2.0, h / 2.0),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
        ))
        _add_tier_upgrades(parts, tier, w, d, h, style)
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))

        # Level-1 Door_Pivot at left hinge
        hinge_x = -w / 2.0 + wall
        hinge_y = -d / 2.0
        dw = w - 2 * wall - 0.01
        dh = h - 2 * wall - 0.01
        dparts = [
            bc.make_box(
                "Safe_Door", size=(dw, 0.045, dh),
                location=(hinge_x + dw / 2.0, hinge_y + 0.015, h / 2.0),
                col=pc, row=pr, mat_name=pm, bevel_width=0.006
            ),
            bc.make_cylinder(
                "Lock_Dial", radius=0.06, depth=0.035, vertices=10,
                location=(hinge_x + dw * 0.72, hinge_y - 0.02, h * 0.54),
                rotation=(math.pi / 2, 0.0, 0.0),
                col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
            ),
        ]
        if tier >= 2:
            dparts.append(bc.make_box(
                "Keypad_Glow", size=(0.09, 0.02, 0.11),
                location=(hinge_x + dw * 0.72, hinge_y - 0.015, h * 0.72),
                col=gc, row=gr, mat_name=gm, bevel_width=0.002
            ))
        door_obj = bc.join_objects(dparts, "Door_Pivot", origin_world=(hinge_x, hinge_y, h / 2.0))
        _parent_level1(door_obj, root)
        bc.create_empty("Loot_Anchor", location=(0.0, 0.0, h * 0.35), parent=root, display_size=0.14)
        _add_standard_sockets(root, (-w / 2.0, 0.0, h * 0.5), (w / 2.0, 0.0, h * 0.5),
                              (0.0, -d / 2.0 - 0.65, 0.0), (w / 2.0, d / 2.0, 0.25))
    elif "EVCharging" in mid:
        # EV Charging Pedestal Dock
        w, d, h = 0.56, 0.42, 1.56
        parts.append(bc.make_box(
            "EV_Base", size=(w + 0.10, d + 0.10, 0.12), location=(0.0, 0.0, 0.06),
            col=4, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.008
        ))
        parts.append(bc.make_box(
            "EV_Tower", size=(w, d, h - 0.12), location=(0.0, 0.0, 0.12 + (h - 0.12) / 2.0),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.012
        ))
        parts.append(bc.make_box(
            "EV_Screen", size=(0.30, 0.02, 0.24), location=(0.0, -d / 2.0 - 0.01, 1.18),
            col=gc, row=gr, mat_name=gm, bevel_width=0.003
        ))
        parts.append(bc.make_cylinder(
            "Cable_Holster", radius=0.05, depth=0.16, vertices=10,
            location=(w / 2.0 + 0.05, 0.0, 0.92),
            col=ac, row=ar, mat_name=am, bevel_width=0.004
        ))
        parts.append(bc.make_box(
            "EV_Service_Hatch", size=(0.40, 0.028, 0.52), location=(0.0, -d / 2.0 - 0.008, 0.56),
            col=pc, row=pr, mat_name=pm, bevel_width=0.006
        ))
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        _add_standard_sockets(root, (-w / 2.0, 0.0, 0.8), (w / 2.0 + 0.10, 0.0, 0.92),
                              (0.0, -d / 2.0 - 0.65, 0.0), (0.0, d / 2.0 + 0.06, 0.25))
    else:
        # Wire Storage Shelf or Heavy Pallet Rack
        is_heavy = "Pallet" in mid or tier >= 2
        w = 1.90 if is_heavy else 1.24
        d = 0.88 if is_heavy else 0.56
        h = 2.25 if is_heavy else 1.82
        post_c = (8, 5, "MAT_Palette_Metal") if is_heavy else (3, 4, "MAT_Palette_Metal")
        beam_c = (3, 5, "MAT_Palette_Metal") if is_heavy else (2, 4, "MAT_Palette_Metal")
        for i, (sx, sy) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1))):
            parts.append(bc.make_box(
                f"Upright_{i}", size=(0.07, 0.07, h),
                location=(sx * (w / 2.0 - 0.035), sy * (d / 2.0 - 0.035), h / 2.0),
                col=post_c[0], row=post_c[1], mat_name=post_c[2], bevel_width=0.006
            ))
        levels = (0.18, 0.98, 1.78) if is_heavy else (0.16, 0.66, 1.16, 1.66)
        for idx, sz in enumerate(levels):
            parts.append(bc.make_box(
                f"Shelf_{idx}", size=(w - 0.04, d - 0.04, 0.045),
                location=(0.0, 0.0, sz),
                col=beam_c[0], row=beam_c[1], mat_name=beam_c[2], bevel_width=0.005
            ))
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        _add_standard_sockets(root, (-w / 2.0, 0.0, 0.95), (w / 2.0, 0.0, 0.95),
                              (0.0, -d / 2.0 - 0.65, 0.0), (w / 2.0, d / 2.0, 0.25))
    return root


# ---------------------------------------------------------------------------
# 9. CHASSIS_LOGISTICS_BELT (Conveyors, Splitters, Mergers, PLCs, Robot Arms)
# ---------------------------------------------------------------------------
def build_chassis_logistics_belt(m: dict, style: dict):
    mid = m["modelId"]
    tier = m["tier"]
    parts = []
    bc_c, bc_r, bc_m = style["body"]
    pc, pr, pm = style["panel"]
    ac, ar, am = style["accent"]
    gc, gr, gm = style["glow"]

    if "RobotArm" in mid:
        # Industrial Articulated Loader Robot Arm (Single or Twin)
        w, d = 0.88, 0.88
        parts.append(bc.make_cylinder(
            "Robot_Pedestal", radius=0.34, depth=0.46, vertices=12,
            location=(0.0, 0.0, 0.23),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
        ))
        parts.append(bc.make_cylinder(
            "Turret_Ring", radius=0.28, depth=0.14, vertices=12,
            location=(0.0, 0.0, 0.52),
            col=ac, row=ar, mat_name=am, bevel_width=0.006
        ))
        _add_tier_upgrades(parts, tier, w, d, 0.62, style)
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))

        # Level-1 animated Arm_Pivot
        aparts = []
        xs = (-0.14, 0.14) if "Twin" in mid else (0.0,)
        for idx, ax in enumerate(xs):
            aparts.append(bc.make_box(
                f"Lower_Boom_{idx}", size=(0.11, 0.14, 0.64),
                location=(ax, -0.08, 0.88), rotation=(math.radians(18.0), 0.0, 0.0),
                col=ac, row=ar, mat_name=am, bevel_width=0.006
            ))
            aparts.append(bc.make_box(
                f"Upper_Boom_{idx}", size=(0.09, 0.54, 0.10),
                location=(ax, -0.34, 1.18),
                col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.006
            ))
            aparts.append(bc.make_box(
                f"Gripper_{idx}", size=(0.14, 0.14, 0.10),
                location=(ax, -0.60, 1.12),
                col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
            ))
        arm_obj = bc.join_objects(aparts, "Arm_Pivot", origin_world=(0.0, 0.0, 0.58))
        _parent_level1(arm_obj, root)
        _add_standard_sockets(root, (-0.55, 0.0, 0.80), (0.55, 0.0, 0.80),
                              (0.0, -0.95, 0.0), (0.34, 0.25, 0.25))
    elif "PLC" in mid:
        # Factory PLC Control Cabinet
        w, d, h = 0.82, 0.48, 1.68
        parts.append(bc.make_box(
            "PLC_Cabinet", size=(w, d, h), location=(0.0, 0.0, h / 2.0),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.010
        ))
        parts.append(bc.make_box(
            "PLC_Screen", size=(0.48, 0.025, 0.34), location=(0.0, -d / 2.0 - 0.01, 1.28),
            col=gc, row=gr, mat_name=gm, bevel_width=0.003
        ))
        parts.append(bc.make_box(
            "PLC_Desk", size=(w * 0.9, 0.26, 0.06), location=(0.0, -d / 2.0 - 0.11, 0.94),
            rotation=(math.radians(-12.0), 0.0, 0.0),
            col=pc, row=pr, mat_name=pm, bevel_width=0.006
        ))
        _add_tier_upgrades(parts, tier, w, d, h, style)
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        _add_standard_sockets(root, (-w / 2.0, 0.0, 0.85), (w / 2.0, 0.0, 0.85),
                              (0.0, -d / 2.0 - 0.65, 0.0), (0.0, d / 2.0 + 0.06, 0.35))
    else:
        # Conveyor Belt / Splitter / Merger / Optical Filter
        w, d, tz = 1.60, 0.72, 0.78
        _add_standard_legs(parts, w, d, tz, style)
        # Side guide rails
        for sy in (-d / 2.0 + 0.03, d / 2.0 - 0.03):
            parts.append(bc.make_box(
                f"Rail_{sy}", size=(w, 0.055, 0.14), location=(0.0, sy, tz + 0.06),
                col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.006
            ))
        # Belt bed + rollers
        parts.append(bc.make_box(
            "Belt_Surface", size=(w - 0.04, d - 0.12, 0.06), location=(0.0, 0.0, tz + 0.02),
            col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.004
        ))
        for rx in (-0.65, -0.32, 0.0, 0.32, 0.65):
            parts.append(bc.make_cylinder(
                f"Roller_{rx}", radius=0.032, depth=d - 0.12, vertices=8,
                location=(rx, 0.0, tz + 0.055), rotation=(math.pi / 2, 0.0, 0.0),
                col=2, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.002
            ))
        # Optical scanner / splitter arch if applicable
        if any(k in mid for k in ("Splitter", "Merger", "Filter")):
            parts.append(bc.make_box(
                "Arch_Bridge", size=(0.34, d + 0.08, 0.38), location=(0.0, 0.0, tz + 0.28),
                col=pc, row=pr, mat_name=pm, bevel_width=0.008
            ))
            parts.append(bc.make_box(
                "Scanner_Glow", size=(0.12, d * 0.6, 0.02), location=(0.0, 0.0, tz + 0.14),
                col=gc, row=gr, mat_name=gm, bevel_width=0.0
            ))
        _add_power_box(parts, 0.0, d / 2.0 + 0.04, 0.45)
        _add_tier_upgrades(parts, tier, w, d, tz + 0.30, style)
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        _add_standard_sockets(root, (-w / 2.0, 0.0, tz + 0.08), (w / 2.0, 0.0, tz + 0.08),
                              (0.0, -d / 2.0 - 0.55, 0.0), (0.0, d / 2.0 + 0.10, 0.45))
    return root


# ---------------------------------------------------------------------------
# 10. CHASSIS_POWER_UNIT (Generators, Solar Panels, Batteries, Breakers)
# ---------------------------------------------------------------------------
def build_chassis_power_unit(m: dict, style: dict):
    mid = m["modelId"]
    tier = m["tier"]
    parts = []
    bc_c, bc_r, bc_m = style["body"]
    pc, pr, pm = style["panel"]
    ac, ar, am = style["accent"]
    gc, gr, gm = style["glow"]

    if "Solar" in mid:
        # Angled Solar Panel Array on steel mount
        w = 1.80 if tier >= 3 else 1.35
        d = 1.10
        h = 1.15
        parts.append(bc.make_box(
            "Solar_Mount", size=(w * 0.85, d * 0.72, 0.10), location=(0.0, 0.0, 0.05),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
        ))
        for sx in (-w * 0.32, w * 0.32):
            parts.append(bc.make_box(
                f"Strut_F_{sx}", size=(0.06, 0.06, 0.52), location=(sx, -0.32, 0.30),
                col=4, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
            ))
            parts.append(bc.make_box(
                f"Strut_B_{sx}", size=(0.06, 0.06, 0.92), location=(sx, 0.32, 0.50),
                col=4, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
            ))
        parts.append(bc.make_box(
            "Solar_Frame", size=(w, d, 0.06), location=(0.0, 0.0, 0.78),
            rotation=(math.radians(24.0), 0.0, 0.0),
            col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
        ))
        parts.append(bc.make_box(
            "Solar_Cells", size=(w - 0.10, d - 0.10, 0.025), location=(0.0, -0.01, 0.81),
            rotation=(math.radians(24.0), 0.0, 0.0),
            col=15, row=3, mat_name="MAT_Palette_Plastic", bevel_width=0.002
        ))
        top_z = 1.15
    elif "Breaker" in mid or "PowerWall" in mid or "Battery" in mid:
        # Wall/Floor Power Cabinet / Battery Bank
        w = 0.96 if tier >= 3 else 0.68
        d = 0.42
        h = 1.46 if tier >= 2 else 1.12
        parts.append(bc.make_box(
            "Cabinet_Shell", size=(w, d, h), location=(0.0, 0.0, h / 2.0),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.010
        ))
        # Glowing charge level bars
        for i in range(3):
            parts.append(bc.make_box(
                f"Charge_LED_{i}", size=(w * 0.52, 0.02, 0.055),
                location=(0.0, -d / 2.0 - 0.01, h * 0.55 + i * 0.11),
                col=gc, row=gr, mat_name=gm, bevel_width=0.002
            ))
        top_z = h
    else:
        # Gas / Diesel / Backup Turbine Generator
        w = 1.18 + 0.18 * (tier - 1)
        d = 0.72 + 0.08 * (tier - 1)
        h = 0.88 + 0.14 * (tier - 1)
        parts.append(bc.make_box(
            "Gen_Skid", size=(w + 0.08, d + 0.08, 0.10), location=(0.0, 0.0, 0.05),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
        ))
        parts.append(bc.make_box(
            "Gen_Body", size=(w, d, h - 0.10), location=(0.0, 0.0, 0.10 + (h - 0.10) / 2.0),
            col=ac if tier == 1 else bc_c, row=ar if tier == 1 else bc_r,
            mat_name=am if tier == 1 else bc_m, bevel_width=0.010
        ))
        # Exhaust muffler cylinder on top
        parts.append(bc.make_cylinder(
            "Muffler", radius=0.085, depth=0.42, vertices=10,
            location=(-w * 0.22, 0.0, h + 0.10), rotation=(0.0, math.pi / 2, 0.0),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
        ))
        # Side cooling grille
        parts.append(bc.make_box(
            "Cooling_Grille", size=(w * 0.45, 0.03, h * 0.45),
            location=(-w * 0.12, -d / 2.0 - 0.01, h * 0.52),
            col=7, row=0, mat_name="MAT_Palette_Metal", bevel_width=0.004
        ))
        top_z = h + 0.16

    _add_power_box(parts, w * 0.36, d / 2.0 + 0.03, 0.40)
    _add_tier_upgrades(parts, tier, w, d, top_z, style)
    root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
    _add_standard_sockets(root, (-w / 2.0, 0.0, 0.50), (w / 2.0, 0.0, 0.50),
                          (0.0, -d / 2.0 - 0.62, 0.0), (w * 0.36, d / 2.0 + 0.10, 0.40))
    return root


# ---------------------------------------------------------------------------
# 11. CHASSIS_SECURITY_DEVICE (CCTV, PTZ, Motion Sensor, Shredder, Kennel, Doors, PanicRoom)
# ---------------------------------------------------------------------------
def build_chassis_security_device(m: dict, style: dict):
    mid = m["modelId"]
    tier = m["tier"]
    parts = []
    bc_c, bc_r, bc_m = style["body"]
    pc, pr, pm = style["panel"]
    ac, ar, am = style["accent"]
    gc, gr, gm = style["glow"]

    if any(k in mid for k in ("CCTV", "PTZ", "Motion")):
        # Pole-mounted or wall-bracket Security Camera / Sensor with Cam_Head_Pivot
        parts.append(bc.make_box(
            "Mount_Base", size=(0.36, 0.36, 0.06), location=(0.0, 0.0, 0.03),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
        ))
        parts.append(bc.make_cylinder(
            "Mount_Pole", radius=0.042, depth=1.65, vertices=10,
            location=(0.0, 0.0, 0.85),
            col=4, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
        ))
        parts.append(bc.make_box(
            "Bracket_Arm", size=(0.10, 0.24, 0.10), location=(0.0, -0.12, 1.62),
            col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.005
        ))
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))

        # Level-1 Cam_Head_Pivot
        cparts = [
            bc.make_box(
                "Cam_Housing", size=(0.16, 0.28, 0.14), location=(0.0, -0.26, 1.62),
                col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.006
            ),
            bc.make_cylinder(
                "Cam_Lens", radius=0.048, depth=0.06, vertices=12,
                location=(0.0, -0.41, 1.62), rotation=(math.pi / 2, 0.0, 0.0),
                col=14, row=8, mat_name="MAT_Palette_Plastic", bevel_width=0.003
            ),
            bc.make_cylinder(
                "Cam_IR_LED", radius=0.016, depth=0.02, vertices=8,
                location=(0.05, -0.405, 1.66), rotation=(math.pi / 2, 0.0, 0.0),
                col=4, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.0
            ),
        ]
        cam_obj = bc.join_objects(cparts, "Cam_Head_Pivot", origin_world=(0.0, -0.22, 1.62))
        _parent_level1(cam_obj, root)
        _add_standard_sockets(root, (-0.25, 0.0, 0.5), (0.25, 0.0, 0.5),
                              (0.0, -0.75, 0.0), (0.0, 0.12, 0.35))
    elif "Door" in mid or "PanicRoom" in mid:
        # Reinforced Steel Door or Armored Panic Room with Door_Pivot
        is_room = "PanicRoom" in mid
        w = 2.40 if is_room else 1.24
        d = 2.20 if is_room else 0.30
        h = 2.40
        if is_room:
            parts.append(bc.make_box(
                "Room_Floor", size=(w, d, 0.10), location=(0.0, 0.0, 0.05),
                col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
            ))
            parts.append(bc.make_box(
                "Room_Roof", size=(w + 0.08, d + 0.08, 0.14), location=(0.0, 0.0, h - 0.07),
                col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.010
            ))
            parts.append(bc.make_box(
                "Room_Back", size=(w, 0.14, h - 0.24), location=(0.0, d / 2.0 - 0.07, h / 2.0),
                col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.010
            ))
            for sx in (-1, 1):
                parts.append(bc.make_box(
                    f"Room_Side_{sx}", size=(0.14, d, h - 0.24),
                    location=(sx * (w / 2.0 - 0.07), 0.0, h / 2.0),
                    col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.010
                ))
        # Door frame jambs
        fy = -d / 2.0 + 0.08
        for sx in (-0.54, 0.54):
            parts.append(bc.make_box(
                f"Jamb_{sx}", size=(0.12, 0.24, 2.20), location=(sx, fy, 1.10),
                col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
            ))
        parts.append(bc.make_box(
            "Header", size=(1.20, 0.26, 0.14), location=(0.0, fy, 2.24),
            col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.008
        ))
        _add_tier_upgrades(parts, tier, w, d, h, style)
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))

        # Level-1 Door_Pivot
        hinge_x = -0.47
        hinge_y = fy - 0.04
        dparts = [
            bc.make_box(
                "Armored_Door", size=(0.94, 0.08, 2.10),
                location=(0.0, hinge_y + 0.04, 1.08),
                col=pc, row=pr, mat_name=pm, bevel_width=0.008
            ),
            bc.make_cylinder(
                "Vault_Wheel", radius=0.14, depth=0.05, vertices=10,
                location=(0.24, hinge_y - 0.03, 1.12), rotation=(math.pi / 2, 0.0, 0.0),
                col=9, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
            ),
        ]
        door_obj = bc.join_objects(dparts, "Door_Pivot", origin_world=(hinge_x, hinge_y, 1.08))
        _parent_level1(door_obj, root)
        _add_standard_sockets(root, (-w / 2.0, 0.0, 1.0), (w / 2.0, 0.0, 1.0),
                              (0.0, fy - 0.90, 0.0), (w / 2.0, d / 2.0, 0.45))
    elif "Kennel" in mid:
        # Guard Dog Kennel
        w, d, h = 1.05, 1.25, 0.98
        parts.append(bc.make_box(
            "Kennel_Floor", size=(w, d, 0.08), location=(0.0, 0.0, 0.04),
            col=4, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.008
        ))
        for sx in (-1, 1):
            parts.append(bc.make_box(
                f"Kennel_Wall_{sx}", size=(0.08, d - 0.08, 0.62),
                location=(sx * (w / 2.0 - 0.04), 0.0, 0.39),
                col=3, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.008
            ))
        parts.append(bc.make_box(
            "Kennel_Back", size=(w, 0.08, 0.62), location=(0.0, d / 2.0 - 0.04, 0.39),
            col=3, row=2, mat_name="MAT_Palette_Matte", bevel_width=0.008
        ))
        for sx, rot in ((-1, 28.0), (1, -28.0)):
            parts.append(bc.make_box(
                f"Roof_{sx}", size=(w * 0.64, d + 0.14, 0.07),
                location=(sx * w * 0.26, 0.0, 0.84), rotation=(0.0, math.radians(rot), 0.0),
                col=2, row=1, mat_name="MAT_Palette_Matte", bevel_width=0.008
            ))
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        _add_standard_sockets(root, (-w / 2.0, 0.0, 0.4), (w / 2.0, 0.0, 0.4),
                              (0.0, -d / 2.0 - 0.65, 0.0), (0.0, d / 2.0, 0.2))
    else:
        # CrossCut Shredder
        w, d, h = 0.52, 0.42, 0.84
        parts.append(bc.make_box(
            "Shredder_Bin", size=(w, d, h * 0.72), location=(0.0, 0.0, h * 0.36),
            col=pc, row=pr, mat_name=pm, bevel_width=0.008
        ))
        parts.append(bc.make_box(
            "Shredder_Head", size=(w + 0.04, d + 0.04, h * 0.28),
            location=(0.0, 0.0, h * 0.86),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.008
        ))
        parts.append(bc.make_box(
            "Paper_Slot", size=(w * 0.68, 0.04, 0.02), location=(0.0, 0.0, h + 0.01),
            col=9, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.0
        ))
        parts.extend([
            bc.make_box("Bin_Front", (0.42, 0.035, 0.48), (0.0, -d / 2.0 - 0.008, 0.31),
                        col=ac, row=ar, mat_name=am, bevel_width=0.007),
            bc.make_box("Bin_Pull", (0.18, 0.04, 0.035), (0.0, -d / 2.0 - 0.035, 0.52),
                        col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006),
            bc.make_box("Fill_Window", (0.10, 0.018, 0.18), (0.0, -d / 2.0 - 0.032, 0.28),
                        col=8, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.005),
        ])
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        _add_standard_sockets(root, (0.0, 0.0, h + 0.05), (0.0, -d / 2.0, 0.3),
                              (0.0, -d / 2.0 - 0.55, 0.0), (0.0, d / 2.0 + 0.04, 0.25))
    return root


# ---------------------------------------------------------------------------
# 12. CHASSIS_VEHICLE_MOVER (Vans, Trucks, Forklifts, AGVs, Bikes, Scooters, Drone)
# ---------------------------------------------------------------------------
def build_chassis_vehicle_mover(m: dict, style: dict):
    mid = m["modelId"]
    tier = m["tier"]
    parts = []
    bc_c, bc_r, bc_m = style["body"]
    pc, pr, pm = style["panel"]
    ac, ar, am = style["accent"]
    gc, gr, gm = style["glow"]

    if "Drone" in mid:
        # Heavy Stealth Cargo Drone (4 rotor arms + cargo belly)
        parts.append(bc.make_box(
            "Drone_Core", size=(0.64, 0.72, 0.24), location=(0.0, 0.0, 0.34),
            col=14, row=0, mat_name="MAT_Palette_Plastic", bevel_width=0.012
        ))
        parts.append(bc.make_box(
            "Cargo_Pod", size=(0.48, 0.52, 0.20), location=(0.0, 0.0, 0.14),
            col=ac, row=ar, mat_name=am, bevel_width=0.008
        ))
        for i, (sx, sy) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1))):
            parts.append(bc.make_box(
                f"Rotor_Arm_{i}", size=(0.56, 0.06, 0.05),
                location=(sx * 0.36, sy * 0.36, 0.42),
                rotation=(0.0, 0.0, math.radians(45.0 * sx * sy)),
                col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
            ))
            parts.append(bc.make_cylinder(
                f"Rotor_Guard_{i}", radius=0.22, depth=0.04, vertices=12,
                location=(sx * 0.54, sy * 0.54, 0.46),
                col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
            ))
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        bc.create_empty("Cargo_Anchor", location=(0.0, 0.0, 0.14), parent=root, display_size=0.16)
        _add_standard_sockets(root, (-0.5, 0.0, 0.3), (0.5, 0.0, 0.3),
                              (0.0, -1.0, 0.0), (0.0, 0.38, 0.34))
        return root

    if any(k in mid for k in ("Scooter", "Skateboard", "Bike", "Motorcycle")):
        # 2-wheel or 4-wheel personal mobility / courier vehicle
        is_board = "Skateboard" in mid
        l = 0.85 if is_board else (1.28 if "Scooter" in mid else 1.95)
        w = 0.24 if is_board else 0.58
        deck_z = 0.11 if is_board else (0.18 if "Scooter" in mid else 0.58)
        parts.append(bc.make_box(
            "Chassis_Deck", size=(w, l, 0.07 if is_board else 0.18),
            location=(0.0, 0.0, deck_z),
            col=ac, row=ar, mat_name=am, bevel_width=0.008
        ))
        if not is_board:
            # Stem + Handlebars + Seat + Rear Cargo Rack
            parts.append(bc.make_cylinder(
                "Steer_Stem", radius=0.032, depth=0.88, vertices=8,
                location=(0.0, -l * 0.36, deck_z + 0.44),
                rotation=(math.radians(-14.0), 0.0, 0.0),
                col=3, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
            ))
            parts.append(bc.make_cylinder(
                "Handlebar", radius=0.022, depth=0.66, vertices=8,
                location=(0.0, -l * 0.40, deck_z + 0.86),
                rotation=(0.0, math.pi / 2, 0.0),
                col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.003
            ))
            parts.append(bc.make_box(
                "Cargo_Basket", size=(w * 0.85, 0.48, 0.28),
                location=(0.0, l * 0.32, deck_z + 0.26),
                col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.006
            ))
            parts.append(bc.make_cylinder(
                "Headlight", radius=0.055, depth=0.06, vertices=10,
                location=(0.0, -l * 0.46, deck_z + 0.72), rotation=(math.pi / 2, 0.0, 0.0),
                col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.003
            ))
        root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))
        wr = 0.05 if is_board else (0.14 if "Scooter" in mid else 0.30)
        for wname, wx, wy in (
            ("Wheel_FL", -w * 0.45 if is_board else 0.0, -l * 0.38),
            ("Wheel_FR", w * 0.45 if is_board else 0.0, -l * 0.38),
            ("Wheel_RL", -w * 0.45 if is_board else 0.0, l * 0.38),
            ("Wheel_RR", w * 0.45 if is_board else 0.0, l * 0.38),
        ):
            if not is_board and wname.endswith("R"):
                continue
            wobj = bc.make_cylinder(
                wname, radius=wr, depth=0.09 if not is_board else 0.04, vertices=12,
                location=(wx, wy, wr), rotation=(0.0, math.pi / 2, 0.0),
                col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.004
            )
            bc.set_origin(wobj, (wx, wy, wr))
            _parent_level1(wobj, root)
        bc.create_empty("Cargo_Anchor", location=(0.0, l * 0.32, deck_z + 0.32), parent=root, display_size=0.14)
        _add_standard_sockets(root, (-w, 0.0, 0.5), (w, 0.0, 0.5),
                              (0.0, -l / 2.0 - 0.6, 0.0), (0.0, l / 2.0, 0.3))
        return root

    # 4-Wheeled Vehicle / Van / Truck / Forklift / PalletJack / AGV
    is_truck = any(k in mid for k in ("Truck", "Van"))
    is_fork = "Forklift" in mid or "PalletJack" in mid
    w = 1.95 if is_truck else (1.18 if is_fork else 1.24)
    l = 4.40 if "Truck" in mid else (3.75 if "Van" in mid else (1.85 if is_fork else 1.65))
    h = 2.35 if "Truck" in mid else (1.98 if "Van" in mid else (1.92 if "Forklift" in mid else 0.62))
    wr = 0.36 if is_truck else (0.24 if is_fork else 0.16)
    base_z = wr

    # Main lower chassis frame
    parts.append(bc.make_box(
        "Chassis_Lower", size=(w, l, 0.34), location=(0.0, 0.0, base_z + 0.17),
        col=6, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.012
    ))
    if is_truck:
        # Front cab + windshield + cargo box + headlights
        cab_l = l * 0.34
        cargo_l = l * 0.62
        parts.append(bc.make_box(
            "Cab_Body", size=(w - 0.06, cab_l, 1.25),
            location=(0.0, -l / 2.0 + cab_l / 2.0 + 0.06, base_z + 0.34 + 0.625),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.015
        ))
        parts.append(bc.make_box(
            "Windshield", size=(w - 0.24, 0.05, 0.52),
            location=(0.0, -l / 2.0 + 0.04, base_z + 1.18),
            rotation=(math.radians(-14.0), 0.0, 0.0),
            col=11, row=13, mat_name="MAT_Palette_Plastic", bevel_width=0.004
        ))
        parts.append(bc.make_box(
            "Cargo_Box", size=(w, cargo_l, h - base_z - 0.34),
            location=(0.0, l / 2.0 - cargo_l / 2.0 - 0.04, base_z + 0.34 + (h - base_z - 0.34) / 2.0),
            col=pc, row=pr, mat_name=pm, bevel_width=0.015
        ))
        for sx in (-w * 0.34, w * 0.34):
            parts.append(bc.make_box(
                f"Headlight_{sx}", size=(0.24, 0.05, 0.14),
                location=(sx, -l / 2.0 - 0.01, base_z + 0.52),
                col=0, row=6, mat_name="MAT_Emission_Glow", bevel_width=0.003
            ))
    elif is_fork:
        # Forklift cab + front mast + twin steel forks
        parts.append(bc.make_box(
            "Fork_Body", size=(w, l * 0.62, 0.65), location=(0.0, l * 0.16, base_z + 0.50),
            col=0, row=5, mat_name="MAT_Palette_Metal", bevel_width=0.012
        ))
        for sx in (-0.32, 0.32):
            parts.append(bc.make_box(
                f"Mast_{sx}", size=(0.09, 0.10, h - 0.20),
                location=(sx, -l * 0.22, h / 2.0 + 0.10),
                col=5, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.006
            ))
            parts.append(bc.make_box(
                f"Fork_Tine_{sx}", size=(0.11, 0.85, 0.045),
                location=(sx, -l * 0.66, 0.16),
                col=3, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
            ))
    else:
        # Autonomous AGV flatbed + Lidar dome
        parts.append(bc.make_box(
            "AGV_Deck", size=(w, l, 0.22), location=(0.0, 0.0, base_z + 0.36),
            col=bc_c, row=bc_r, mat_name=bc_m, bevel_width=0.010
        ))
        parts.append(bc.make_cylinder(
            "Lidar_Dome", radius=0.14, depth=0.12, vertices=12,
            location=(0.0, -l * 0.36, base_z + 0.52),
            col=gc, row=gr, mat_name=gm, bevel_width=0.004
        ))

    root = bc.join_objects(parts, f"{mid}_Body", origin_world=(0.0, 0.0, 0.0))

    # 4 Independent Wheel sub-meshes as level-1 children (Rule 4.4)
    wx_off = w / 2.0 + 0.04
    wy_f = -l * 0.32
    wy_r = l * 0.32
    for wname, wx, wy in (
        ("Wheel_FL", -wx_off, wy_f),
        ("Wheel_FR", wx_off, wy_f),
        ("Wheel_RL", -wx_off, wy_r),
        ("Wheel_RR", wx_off, wy_r),
    ):
        wparts = [
            bc.make_cylinder(
                f"{wname}_Tire", radius=wr, depth=0.22 if is_truck else 0.14, vertices=12,
                location=(wx, wy, wr), rotation=(0.0, math.pi / 2, 0.0),
                col=8, row=0, mat_name="MAT_Palette_Matte", bevel_width=0.006
            ),
            bc.make_cylinder(
                f"{wname}_Rim", radius=wr * 0.56, depth=0.24 if is_truck else 0.16, vertices=10,
                location=(wx, wy, wr), rotation=(0.0, math.pi / 2, 0.0),
                col=1, row=4, mat_name="MAT_Palette_Metal", bevel_width=0.004
            ),
        ]
        wobj = bc.join_objects(wparts, wname, origin_world=(wx, wy, wr))
        _parent_level1(wobj, root)

    # Rear Trunk_Pivot (level-1 child) + Cargo_Anchor
    trunk_y = l / 2.0
    trunk_z = h - 0.12 if is_truck else base_z + 0.48
    trunk_obj = bc.make_box(
        "Trunk_Pivot", size=(w - 0.16, 0.06, 0.90 if is_truck else 0.24),
        location=(0.0, trunk_y + 0.02, trunk_z - (0.45 if is_truck else 0.12)),
        col=ac, row=ar, mat_name=am, bevel_width=0.006
    )
    bc.set_origin(trunk_obj, (0.0, trunk_y + 0.02, trunk_z))
    _parent_level1(trunk_obj, root)

    bc.create_empty("Cargo_Anchor", location=(0.0, l * 0.22, base_z + 0.55), parent=root, display_size=0.20)
    _add_standard_sockets(root, (-w / 2.0 - 0.1, 0.0, 0.8), (0.0, l / 2.0 + 0.25, 0.8),
                          (-w / 2.0 - 0.65, -l * 0.2, 0.0), (w / 2.0, l * 0.35, 0.5))
    return root


# ---------------------------------------------------------------------------
# Dispatch Table
# ---------------------------------------------------------------------------
CHASSIS_BUILDERS = {
    "CHASSIS_GROW_POT": build_chassis_grow_pot,
    "CHASSIS_GROW_LIGHT": build_chassis_grow_light,
    "CHASSIS_CLIMATE_UNIT": build_chassis_climate_unit,
    "CHASSIS_WORKBENCH": build_chassis_workbench,
    "CHASSIS_MIXER": build_chassis_mixer,
    "CHASSIS_PROCESSOR": build_chassis_processor,
    "CHASSIS_PRESS_BOTTLER": build_chassis_press_bottler,
    "CHASSIS_STORAGE_RACK": build_chassis_storage_rack,
    "CHASSIS_LOGISTICS_BELT": build_chassis_logistics_belt,
    "CHASSIS_POWER_UNIT": build_chassis_power_unit,
    "CHASSIS_SECURITY_DEVICE": build_chassis_security_device,
    "CHASSIS_VEHICLE_MOVER": build_chassis_vehicle_mover,
}


def build_all_machines():
    t0 = time.time()
    csv_path = os.path.join(bc.REPO_ROOT, "Contract", "AssetRequests.csv")
    json_path = os.path.join(bc.REPO_ROOT, "Assets", "_Project", "Data", "machines.json")

    with open(json_path, encoding="utf-8") as f:
        mdata = json.load(f)
    by_model_id = {m["modelId"]: m for m in mdata["machines"]}

    with open(csv_path, newline="", encoding="utf-8") as f:
        rows = [
            r for r in csv.DictReader(f)
            if "Models/Machines/" in r["outputPath"].replace("\\", "/")
        ]

    print(f"[build_machines] Starting build for {len(rows)} machine FBXs...")
    built = 0
    skipped = 0
    tri_min, tri_max = 10**9, 0

    for idx, row in enumerate(rows, 1):
        model_id = row["assetId"]
        out_path = os.path.join(bc.REPO_ROOT, row["outputPath"])

        # Skip MCH_MixingStation_T2 if already exists & > 0 bytes
        if model_id == "MCH_MixingStation_T2" and os.path.exists(out_path) and os.path.getsize(out_path) > 0:
            skipped += 1
            continue

        m = by_model_id.get(model_id)
        if m is None:
            # Fallback metadata if any row isn't in machines.json
            tier = 1
            for t in (4, 3, 2, 1):
                if f"_T{t}" in model_id:
                    tier = t
                    break
            m = {"modelId": model_id, "tier": tier, "chassisTemplate": "CHASSIS_PROCESSOR", "category": "processing"}

        tier = int(m.get("tier", 1))
        style = TIER_STYLES.get(tier, TIER_STYLES[1])
        chassis = m.get("chassisTemplate", "CHASSIS_PROCESSOR")
        builder = CHASSIS_BUILDERS.get(chassis, build_chassis_processor)

        def build():
            bc.reset_scene()
            bc.get_or_create_materials()
            builder(m, style)

        bc.build_budgeted_model(row, build)

        info = bc.inspect_scene(f"{idx}/{len(rows)} {model_id}")
        tri_min = min(tri_min, info["total_tris"])
        tri_max = max(tri_max, info["total_tris"])

        bc.export_fbx_unity(out_path)
        built += 1

    elapsed = time.time() - t0
    print(
        f"\n[build_machines] COMPLETE: built={built}, skipped={skipped}, total={len(rows)} | "
        f"tris range={tri_min}..{tri_max} | time={elapsed:.1f}s"
    )


if __name__ == "__main__":
    build_all_machines()
