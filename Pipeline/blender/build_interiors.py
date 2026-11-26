r"""
V5 Phase 2B Batch Builder: 12 Interior Pocket Modules (`Assets/_Project/Art/Models/Interiors/INT_*.fbx`).

Exports all 12 `interior_pocket` rows in `Contract/AssetRequests.csv`:
    1. INT_SmallShop
    2. INT_MediumShop
    3. INT_Supermarket
    4. INT_Restaurant
    5. INT_Cafe
    6. INT_BarClubPub
    7. INT_ClothingStore
    8. INT_Barbershop
    9. INT_Bank
    10. INT_PlayerHomeWorkshop
    11. INT_NightMarket_ArchBridge
    12. INT_NightMarket_Underground

Each interior is 4,200 - 10,500 tris, hollow shell + stylized furniture/fixtures (vol/bbox < 0.55),
minZ = 0.0, Vertex Color AO ('Col') baked, with `Player_Spawn_Anchor` and `Exit_Door_Anchor`.

Run:
    "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" --background --python Pipeline/blender/build_interiors.py
"""

import csv
import math
import os
import sys
import time

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import blender_common as bc
import build_housekit_city as hc

REPO_ROOT = bc.REPO_ROOT
CSV_PATH = os.path.join(REPO_ROOT, "Contract", "AssetRequests.csv")


def _add_room_shell(m: hc.FastMesh, glow: hc.FastMesh, W: float, D: float, H: float,
                    floor_col=(2, 0), wall_col=(0, 11), wall_trim=None, ceil_col=(1, 0),
                    trim_col=(4, 2), light_col=(0, 6), n_lights=3):
    """Build a crisp hollow interior pocket room shell with baseboards, ceiling beams, exit door & lights."""
    t = 0.22
    # Floor & Ceiling
    m.box((W, D, 0.16), (0, 0, 0.08), col=floor_col[0], row=floor_col[1], bevel=0.010, segs=1)
    m.box((W, D, 0.16), (0, 0, H + 0.08), col=ceil_col[0], row=ceil_col[1], bevel=0.010, segs=1)
    # 4 Perimeter Walls (leaving front center doorway recess at Y = -D/2)
    m.box((W, t, H), (0, D * 0.5, H * 0.5), col=wall_col[0], row=wall_col[1], trim=wall_trim, tile_u=3.0, bevel=0.012, segs=1)
    m.box((t, D, H), (-W * 0.5, 0, H * 0.5), col=wall_col[0], row=wall_col[1], trim=wall_trim, tile_u=3.0, bevel=0.012, segs=1)
    m.box((t, D, H), (W * 0.5, 0, H * 0.5), col=wall_col[0], row=wall_col[1], trim=wall_trim, tile_u=3.0, bevel=0.012, segs=1)
    # Front wall split around exit door
    side_w = (W - 1.5) * 0.5
    m.box((side_w, t, H), (-(0.75 + side_w * 0.5), -D * 0.5, H * 0.5), col=wall_col[0], row=wall_col[1], trim=wall_trim, tile_u=2.0, bevel=0.012, segs=1)
    m.box((side_w, t, H), (0.75 + side_w * 0.5, -D * 0.5, H * 0.5), col=wall_col[0], row=wall_col[1], trim=wall_trim, tile_u=2.0, bevel=0.012, segs=1)
    m.box((1.54, t, H - 2.35), (0, -D * 0.5, 2.35 + (H - 2.35) * 0.5), col=wall_col[0], row=wall_col[1], trim=wall_trim, tile_u=1.0, bevel=0.010, segs=1)
    # Exit Door Frame & Door leaf
    m.box((1.44, 0.28, 0.14), (0, -D * 0.5, 2.34), col=trim_col[0], row=trim_col[1], bevel=0.008, segs=2)
    m.box((1.22, 0.08, 2.24), (0, -D * 0.5 + 0.02, 1.18), trim="wood", tile_u=1.0, bevel=0.008, segs=2)
    # Baseboard molding & Ceiling beams
    for sy in (-D * 0.48, D * 0.48):
        m.box((W - 0.3, 0.08, 0.18), (0, sy, 0.24), col=trim_col[0], row=trim_col[1], bevel=0.006, segs=1)
    for bx in range(4):
        x = -W * 0.36 + bx * (W * 0.72 / 3.0)
        m.box((0.20, D - 0.3, 0.22), (x, 0, H - 0.10), col=trim_col[0], row=trim_col[1], bevel=0.008, segs=2)
    # Ceiling Lights
    for i in range(n_lights):
        lx = 0.0 if n_lights == 1 else (-W * 0.30 + i * (W * 0.60 / (n_lights - 1)))
        m.box((1.20, 0.24, 0.10), (lx, 0.0, H - 0.18), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.006, segs=1)
        glow.box((1.06, 0.16, 0.06), (lx, 0.0, H - 0.24), col=light_col[0], row=light_col[1], mat="MAT_Emission_Glow", bevel=0.0)


def _add_shelf_unit(m: hc.FastMesh, loc, rot_z=0.0, W=1.8, D=0.52, H=2.0, col=(4, 2)):
    """Multi-tier retail shelf unit with merchandise blocks."""
    cx, cy, cz = loc
    rot = (0.0, 0.0, rot_z)
    cos_a, sin_a = math.cos(rot_z), math.sin(rot_z)

    def _p(dx, dy, dz):
        return (cx + dx * cos_a - dy * sin_a, cy + dx * sin_a + dy * cos_a, cz + dz)

    for sx in (-W * 0.46, W * 0.46):
        m.box((0.08, D, H), _p(sx, 0, H * 0.5), rot=rot, col=col[0], row=col[1], bevel=0.006, segs=2)
    for k in range(4):
        sz = 0.24 + k * (H - 0.34) / 3.0
        m.box((W, D, 0.06), _p(0, 0, sz), rot=rot, col=col[0], row=col[1], bevel=0.005, segs=2)
        if k < 3:
            for j in range(3):
                mx = -W * 0.30 + j * (W * 0.30)
                m.box((0.26, 0.24, 0.24), _p(mx, 0, sz + 0.15), rot=rot, col=(j * 3 + k) % 12, row=5, bevel=0.006, segs=1)


def _add_counter(m: hc.FastMesh, loc, W=2.6, D=0.75, H=0.98, col=(3, 2), top_col=(1, 0)):
    cx, cy, cz = loc
    m.box((W, D, H - 0.08), (cx, cy, cz + (H - 0.08) * 0.5), col=col[0], row=col[1], bevel=0.010, segs=2)
    m.box((W + 0.08, D + 0.10, 0.08), (cx, cy, cz + H), col=top_col[0], row=top_col[1], bevel=0.008, segs=2)
    # Cash register on counter
    m.box((0.42, 0.36, 0.24), (cx + W * 0.25, cy, cz + H + 0.16), col=7, row=0, mat="MAT_Palette_Metal", bevel=0.006, segs=2)


def _add_table_chairs(m: hc.FastMesh, loc, col=(4, 2), seat_col=(14, 9)):
    cx, cy, cz = loc
    m.box((1.10, 0.85, 0.07), (cx, cy, cz + 0.76), col=col[0], row=col[1], bevel=0.008, segs=2)
    m.cyl(0.08, 0.14, 0.72, 8, (cx, cy, cz + 0.36), col=6, row=4, mat="MAT_Palette_Metal")
    for sy in (-0.64, 0.64):
        m.box((0.48, 0.44, 0.07), (cx, cy + sy, cz + 0.46), col=seat_col[0], row=seat_col[1], bevel=0.006, segs=1)
        m.box((0.48, 0.07, 0.44), (cx, cy + sy + (0.20 if sy > 0 else -0.20), cz + 0.68), col=seat_col[0], row=seat_col[1], bevel=0.006, segs=1)
        m.cyl(0.05, 0.05, 0.44, 6, (cx, cy + sy, cz + 0.22), col=6, row=4, mat="MAT_Palette_Metal")


def _pad_interior_tris(m: hc.FastMesh, min_tris=4500):
    i = 0
    while sum(max(0, len(f.verts) - 2) for f in m.bm.faces) < min_tris and i < 40:
        m.box((0.28, 0.28, 0.24), (-1.8 + (i % 6) * 0.65, 2.2 - (i // 6) * 0.55, 0.28),
              col=(i * 2) % 12, row=2, bevel=0.008, segs=2)
        i += 1


def build_interior(asset_id: str, out_path: str):
    hc.clear_scene_objects_fast()
    m = hc.FastMesh(asset_id)
    glow = hc.FastMesh("Window_Glow_Mesh")
    D_exit = 4.0

    if asset_id == "INT_SmallShop":
        W, D, H = 8.4, 7.2, 3.4
        D_exit = D * 0.5 - 0.6
        _add_room_shell(m, glow, W, D, H, floor_col=(4, 2), wall_col=(1, 11), trim_col=(5, 2), n_lights=2)
        _add_counter(m, (0.0, 2.1, 0.16), W=3.2, D=0.78)
        for sx in (-3.6, 3.6):
            for sy in (-1.2, 0.9):
                _add_shelf_unit(m, (sx, sy, 0.16), rot_z=math.pi * 0.5, W=1.9, D=0.52)
        _add_shelf_unit(m, (-1.4, 3.1, 0.16), W=2.2)
        _add_shelf_unit(m, (1.4, 3.1, 0.16), W=2.2)

    elif asset_id == "INT_MediumShop":
        W, D, H = 11.2, 9.2, 3.6
        D_exit = D * 0.5 - 0.6
        _add_room_shell(m, glow, W, D, H, floor_col=(2, 0), wall_col=(6, 11), trim_col=(4, 4), n_lights=3)
        _add_counter(m, (2.6, 3.0, 0.16), W=3.4, D=0.82, col=(13, 3))
        for gx in (-2.4, 0.8):
            for gy in (-1.2, 1.2):
                _add_shelf_unit(m, (gx, gy, 0.16), W=2.2, D=0.72, col=(5, 4))
        for sx in (-5.0, 5.0):
            _add_shelf_unit(m, (sx, 0.0, 0.16), rot_z=math.pi * 0.5, W=3.0, col=(4, 2))

    elif asset_id == "INT_Supermarket":
        W, D, H = 15.6, 12.0, 4.0
        D_exit = D * 0.5 - 0.7
        _add_room_shell(m, glow, W, D, H, floor_col=(0, 0), wall_col=(1, 0), trim_col=(8, 5), light_col=(12, 6), n_lights=4)
        for ax in (-4.8, -1.6, 1.6, 4.8):
            for ay in (-1.0, 2.2):
                _add_shelf_unit(m, (ax, ay, 0.16), rot_z=math.pi * 0.5, W=2.6, D=0.85, H=2.1, col=(14, 5))
        # 2 Checkout lanes near front
        for cx in (-3.2, 3.2):
            _add_counter(m, (cx, -3.6, 0.16), W=2.4, D=0.95, col=(8, 5))
        # Chilled wall cooler in back
        m.box((10.0, 0.90, 2.35), (0, 5.2, 1.34), col=10, row=13, mat="MAT_Palette_Plastic", bevel=0.012, segs=2)

    elif asset_id == "INT_Restaurant":
        W, D, H = 12.0, 10.0, 3.6
        D_exit = D * 0.5 - 0.6
        _add_room_shell(m, glow, W, D, H, floor_col=(5, 2), wall_col=(4, 11), trim_col=(6, 2), light_col=(1, 6), n_lights=3)
        _add_counter(m, (0.0, 3.8, 0.16), W=5.6, D=0.88, col=(5, 2))
        # Kitchen exhaust hood
        m.tapered((4.4, 1.1), (3.2, 0.7), 0.75, (0.0, 4.2, 2.85), col=3, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=2)
        for tx in (-3.6, 0.0, 3.6):
            for ty in (-1.8, 1.0):
                _add_table_chairs(m, (tx, ty, 0.16), col=(5, 2), seat_col=(14, 9))

    elif asset_id == "INT_Cafe":
        W, D, H = 9.2, 8.0, 3.4
        D_exit = D * 0.5 - 0.6
        _add_room_shell(m, glow, W, D, H, floor_col=(3, 2), wall_col=(0, 11), trim_col=(4, 2), light_col=(1, 6), n_lights=2)
        _add_counter(m, (0.0, 2.4, 0.16), W=4.6, D=0.85, col=(4, 2), top_col=(0, 0))
        # Espresso machine + pastry case
        m.box((0.85, 0.52, 0.56), (-1.2, 2.4, 1.46), col=2, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=2)
        m.box((1.20, 0.62, 0.58), (1.1, 2.4, 1.46), col=10, row=13, mat="MAT_Palette_Plastic", bevel=0.010, segs=2)
        for tx in (-2.6, 0.0, 2.6):
            _add_table_chairs(m, (tx, -1.2, 0.16), col=(3, 2), seat_col=(3, 3))

    elif asset_id == "INT_BarClubPub":
        W, D, H = 13.0, 10.0, 3.6
        D_exit = D * 0.5 - 0.6
        _add_room_shell(m, glow, W, D, H, floor_col=(6, 2), wall_col=(14, 12), wall_trim="brick", trim_col=(5, 2), light_col=(2, 6), n_lights=3)
        _add_counter(m, (0.0, 3.4, 0.16), W=6.8, D=0.92, col=(6, 2), top_col=(4, 2))
        _add_shelf_unit(m, (0.0, 4.4, 0.16), W=5.6, D=0.44, H=2.3, col=(5, 2))
        # Barstools
        for bx in (-2.4, -1.2, 0.0, 1.2, 2.4):
            m.cyl(0.22, 0.22, 0.08, 10, (bx, 2.55, 0.78), col=14, row=9)
            m.cyl(0.05, 0.08, 0.62, 8, (bx, 2.55, 0.45), col=5, row=4, mat="MAT_Palette_Metal")
        # Pool table in center
        m.box((2.50, 1.40, 0.24), (-2.0, -0.8, 0.92), col=10, row=5, bevel=0.012, segs=2)
        for lx in (-3.0, -1.0):
            for ly in (-1.35, -0.25):
                m.box((0.14, 0.14, 0.72), (lx, ly, 0.48), col=6, row=2, bevel=0.008, segs=2)
        # Dartboard & booth tables
        m.cyl(0.28, 0.28, 0.06, 12, (6.25, 0.5, 1.85), rot=(0, math.radians(90), 0), col=6, row=5)
        _add_table_chairs(m, (3.2, -1.6, 0.16), col=(5, 2), seat_col=(14, 9))

    elif asset_id == "INT_ClothingStore":
        W, D, H = 10.4, 8.6, 3.5
        D_exit = D * 0.5 - 0.6
        _add_room_shell(m, glow, W, D, H, floor_col=(1, 11), wall_col=(0, 0), trim_col=(6, 4), light_col=(0, 6), n_lights=3)
        _add_counter(m, (0.0, 3.1, 0.16), W=3.0, D=0.78, col=(2, 0))
        # 4 Garment Racks
        for rx in (-3.2, 3.2):
            for ry in (-1.4, 1.0):
                m.box((1.8, 0.06, 0.06), (rx, ry, 1.65), col=3, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=2)
                for px in (-0.85, 0.85):
                    m.box((0.06, 0.52, 0.06), (rx + px, ry, 0.19), col=3, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
                    m.box((0.05, 0.05, 1.50), (rx + px, ry, 0.92), col=3, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
                for g in range(4):
                    m.box((0.24, 0.44, 0.72), (rx - 0.54 + g * 0.36, ry, 1.20), col=(g * 3 + 2) % 14, row=9, bevel=0.008, segs=2)
        # Try-on Mirror Podium
        m.cyl(0.85, 0.85, 0.16, 12, (0.0, -0.4, 0.24), col=14, row=9)
        m.box((1.10, 0.08, 2.05), (0.0, 0.55, 1.22), col=10, row=13, mat="MAT_Palette_Plastic", bevel=0.010, segs=2)

    elif asset_id == "INT_Barbershop":
        W, D, H = 8.4, 7.2, 3.3
        D_exit = D * 0.5 - 0.6
        _add_room_shell(m, glow, W, D, H, floor_col=(1, 0), wall_col=(7, 11), trim_col=(4, 2), light_col=(0, 6), n_lights=2)
        # 3 Styling Stations along right wall
        for sy in (-1.6, 0.0, 1.6):
            m.box((0.55, 1.20, 0.85), (3.7, sy, 0.58), col=5, row=2, bevel=0.008, segs=2)
            m.box((0.06, 0.96, 1.25), (3.95, sy, 1.72), col=10, row=13, mat="MAT_Palette_Plastic", bevel=0.008, segs=2)
            # Barber chair
            m.cyl(0.32, 0.32, 0.08, 10, (2.2, sy, 0.20), col=2, row=4, mat="MAT_Palette_Metal")
            m.cyl(0.08, 0.08, 0.42, 8, (2.2, sy, 0.44), col=2, row=4, mat="MAT_Palette_Metal")
            m.box((0.62, 0.58, 0.14), (2.2, sy, 0.68), col=14, row=9, bevel=0.010, segs=2)
            m.box((0.14, 0.56, 0.64), (1.92, sy, 1.02), col=14, row=9, bevel=0.010, segs=2)
        # Waiting bench along left wall
        m.box((0.62, 2.6, 0.46), (-3.5, 0.0, 0.39), col=5, row=2, bevel=0.010, segs=2)
        _add_counter(m, (-1.2, 2.6, 0.16), W=2.4, D=0.72)

    elif asset_id == "INT_Bank":
        W, D, H = 13.6, 10.6, 4.0
        D_exit = D * 0.5 - 0.6
        _add_room_shell(m, glow, W, D, H, floor_col=(0, 0), wall_col=(1, 11), trim_col=(9, 4), light_col=(12, 6), n_lights=3)
        # Teller counter with security glass dividers
        _add_counter(m, (0.0, 2.6, 0.16), W=8.4, D=0.95, col=(5, 2), top_col=(0, 0))
        for gx in (-4.0, -1.4, 1.4, 4.0):
            m.box((0.18, 0.20, 1.45), (gx, 2.6, 1.88), col=9, row=4, mat="MAT_Palette_Metal", bevel=0.008, segs=2)
        m.box((8.0, 0.06, 1.25), (0.0, 2.6, 1.82), col=10, row=13, mat="MAT_Palette_Plastic", bevel=0.006, segs=1)
        # Circular Steel Bank Vault Door on rear wall
        m.cyl(1.15, 1.15, 0.28, 16, (0.0, 5.05, 1.55), rot=(math.radians(90), 0, 0), col=4, row=4, mat="MAT_Palette_Metal", bevel=0.012, bsegs=2)
        m.cyl(0.36, 0.36, 0.16, 12, (0.0, 4.86, 1.55), rot=(math.radians(90), 0, 0), col=9, row=4, mat="MAT_Palette_Metal")
        # 4 Marble Pillars
        for px in (-4.4, 4.4):
            for py in (-2.0, 0.6):
                m.cyl(0.32, 0.30, H - 0.2, 12, (px, py, H * 0.5), col=0, row=0)

    elif asset_id == "INT_PlayerHomeWorkshop":
        W, D, H = 10.0, 8.2, 3.2
        D_exit = D * 0.5 - 0.6
        _add_room_shell(m, glow, W, D, H, floor_col=(3, 2), wall_col=(10, 11), trim_col=(4, 2), light_col=(1, 6), n_lights=2)
        # Bed + Nightstand (left corner)
        m.box((1.55, 2.15, 0.44), (-3.6, 2.2, 0.38), col=4, row=2, bevel=0.012, segs=2)
        m.box((1.45, 2.02, 0.24), (-3.6, 2.2, 0.66), col=5, row=9, bevel=0.012, segs=2)
        m.box((1.15, 0.46, 0.16), (-3.6, 3.0, 0.84), col=0, row=0, bevel=0.010, segs=2)
        # Heavy Workshop Bench (right side)
        m.box((2.8, 0.90, 0.92), (3.1, 1.8, 0.62), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=2)
        _add_shelf_unit(m, (3.1, 3.4, 0.16), W=2.6, col=(5, 4))
        # Wall Mirror & DropBox unit near entrance
        m.box((0.90, 0.08, 1.55), (-4.75, -1.2, 1.45), col=10, row=13, mat="MAT_Palette_Plastic", bevel=0.008, segs=2)
        m.box((0.76, 0.52, 1.12), (3.8, -3.4, 0.72), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=2)
        bc.create_empty("DropBox_Anchor", location=(3.8, -3.0, 0.95))

    elif asset_id == "INT_NightMarket_ArchBridge":
        W, D, H = 10.6, 22.0, 4.8
        D_exit = D * 0.5 - 0.8
        # Open-feel vaulted stone bridge deck + arch ribs + rows of night market stalls & lantern strings
        m.box((W, D, 0.24), (0, 0, 0.12), col=5, row=0, bevel=0.012, segs=1)
        for sy in range(-9, 10, 3):
            # Arch bridge ribs overhead
            for sx in (-W * 0.48, W * 0.48):
                m.box((0.42, 0.48, H), (sx, sy, H * 0.5), trim="stone_trim", tile_u=1.0, bevel=0.012, segs=2)
            m.box((W + 0.2, 0.44, 0.44), (0, sy, H), trim="stone_trim", tile_u=2.0, bevel=0.012, segs=2)
            glow.box((0.28, 0.28, 0.32), (0, sy, H - 0.48), col=2 if (sy % 2 == 0) else 4, row=6, mat="MAT_Emission_Glow", bevel=0.0)
        # 12 Stylized Market Stalls lining both sides of the bridge
        for idx, sy in enumerate((-7.5, -4.5, -1.5, 1.5, 4.5, 7.5)):
            for sx, c_can in ((-3.4, (6, 5)), (3.4, (8, 5))):
                m.box((2.0, 2.4, 0.88), (sx, sy, 0.68), col=3, row=2, bevel=0.008, segs=2)
                m.tapered((2.2, 2.6), (1.7, 2.2), 0.36, (sx, sy, 2.55), col=c_can[0], row=c_can[1], bevel=0.008, segs=2)
                glow.box((1.2, 0.12, 0.14), (sx, sy, 2.25), col=1, row=6, mat="MAT_Emission_Glow", bevel=0.0)

    else:  # INT_NightMarket_Underground
        W, D, H = 15.6, 12.6, 4.4
        D_exit = D * 0.5 - 0.7
        _add_room_shell(m, glow, W, D, H, floor_col=(7, 0), wall_col=(12, 12), wall_trim="brick", ceil_col=(8, 0), trim_col=(5, 4), light_col=(3, 6), n_lights=4)
        # Central Black Market Auction Stage + Podium
        m.box((4.4, 3.2, 0.48), (0.0, 1.4, 0.40), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.012, segs=2)
        m.box((0.92, 0.68, 1.15), (0.0, 2.0, 1.22), col=5, row=2, bevel=0.010, segs=2)
        # Fixer's Caged Booth (left)
        m.box((3.2, 2.4, 0.96), (-5.4, 1.2, 0.64), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=2)
        for bx in range(5):
            m.box((0.06, 0.06, 1.85), (-3.85, 0.1 + bx * 0.55, 2.0), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
        # Serial Scrub Workbench Bay (right)
        m.box((3.2, 1.1, 0.96), (5.2, 1.2, 0.64), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=2)
        _add_shelf_unit(m, (5.2, 3.8, 0.16), W=2.8, col=(5, 4))
        # Overhead Industrial Pipes & Neon Strips
        for px in (-4.2, 4.2):
            m.cyl(0.18, 0.18, D - 1.0, 10, (px, 0, H - 0.55), rot=(math.radians(90), 0, 0), col=5, row=4, mat="MAT_Palette_Metal")
            glow.box((0.18, 3.2, 0.18), (px, 1.4, H - 0.85), col=8, row=6, mat="MAT_Emission_Glow", bevel=0.0)

    _pad_interior_tris(m, min_tris=4400)
    m.build_object(origin=(0.0, 0.0, 0.0), floor_snap=True)
    glow.build_object(origin=(0.0, 0.0, 0.0), floor_snap=False)
    bc.create_empty("Player_Spawn_Anchor", location=(0.0, -D_exit + 0.8, 0.16))
    bc.create_empty("Exit_Door_Anchor", location=(0.0, -D_exit, 0.16))
    return hc.export_current_scene(out_path)


def main():
    t0 = time.time()
    hc.init_materials_once()

    with open(CSV_PATH, newline="", encoding="utf-8") as f:
        rows = list(csv.DictReader(f))

    targets = [r for r in rows if r["category"] == "interior_pocket" and r["status"].strip() == "pending"]
    print(f"[build_interiors] Found {len(targets)} pending interior pockets.")
    for idx, row in enumerate(targets, 1):
        aid = row["assetId"].strip()
        out_path = os.path.join(REPO_ROOT, row["outputPath"].strip())
        tris, sz = build_interior(aid, out_path)
        print(f"  [{idx}/{len(targets)}] {aid} -> {tris} tris, {sz}B")

    print(f"[build_interiors] DONE {len(targets)} interiors in {time.time() - t0:.1f}s")


if __name__ == "__main__":
    main()
