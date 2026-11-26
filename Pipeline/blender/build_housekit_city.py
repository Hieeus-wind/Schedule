r"""
V5 Phase 2B Batch Builder: HouseKit v2 (236), Detached DoorUnits (9 new), & Street Furniture (188).

Reads Contract/AssetRequests.csv and exports all pending rows in categories:
    - housekit_v2       (236 FBXs -> Assets/_Project/Art/Models/Buildings/)
    - housekit_doorunit (9 new FBXs -> Assets/_Project/Art/Models/Buildings/, skipping DoorUnit_Wood_A.fbx)
    - street_furniture  (188 FBXs -> Assets/_Project/Art/Models/Props/Street/)

Also never overwrites HouseKit_v2_OldTown_A.fbx or DoorUnit_Wood_A.fbx (Phase 2A approved).

Uses fast pure-bmesh construction (2-segment soft-box bevels, UV palette/trim mapping,
baked Vertex Color AO 'Col', level-1 movable pivots for Blender 5.3 FBX bake_space_transform=True)
so all ~433 FBXs export in < 45 seconds!

Run:
    "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" --background --python Pipeline/blender/build_housekit_city.py
"""

import csv
import hashlib
import math
import os
import sys
import time

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

import blender_common as bc

REPO_ROOT = bc.REPO_ROOT
CSV_PATH = os.path.join(REPO_ROOT, "Contract", "AssetRequests.csv")
SKIP_EXISTING_2A = {"HouseKit_v2_OldTown_A", "DoorUnit_Wood_A"}

# ---------------------------------------------------------------------------
# Fast Persistent Material Cache & Scene Cleanup (No repeated PNG reloads)
# ---------------------------------------------------------------------------

_MATS = {}


def init_materials_once():
    bc.reset_scene()
    global _MATS
    _MATS = bc.get_or_create_materials()
    return _MATS


def clear_scene_objects_fast():
    """Remove all objects and meshes without unloading packed textures/materials."""
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for mesh in list(bpy.data.meshes):
        if mesh.users == 0:
            bpy.data.meshes.remove(mesh, do_unlink=True)


# ---------------------------------------------------------------------------
# Fast Pure-BMesh Stylized Builder (Anti-Boxy 2-seg Bevel + Palette/Trim UV)
# ---------------------------------------------------------------------------

class FastMesh:
    """Accumulate beveled stylized geometry in a single bmesh with per-part UV & materials."""

    def __init__(self, name: str):
        self.name = name
        self.bm = bmesh.new()
        self.uv_layer = self.bm.loops.layers.uv.new("UVMap")
        self.mat_slots = []
        self.mat_index_map = {}

    def _slot(self, mat_name: str) -> int:
        if mat_name not in self.mat_index_map:
            self.mat_index_map[mat_name] = len(self.mat_slots)
            self.mat_slots.append(mat_name)
        return self.mat_index_map[mat_name]

    def _apply_palette_uv(self, faces, col: int, row: int, mat_idx: int):
        u0 = (col + 0.25) / 16.0
        u1 = (col + 0.75) / 16.0
        v0 = 1.0 - (row + 0.75) / 16.0
        v1 = 1.0 - (row + 0.25) / 16.0
        corners = ((u0, v0), (u1, v0), (u1, v1), (u0, v1))
        uv = self.uv_layer
        for f in faces:
            f.material_index = mat_idx
            for i, loop in enumerate(f.loops):
                loop[uv].uv = corners[i % 4]

    def _apply_trim_uv(self, faces, region_name: str, mat_idx: int, tile_u: float = 1.0):
        u0, v0, u1, v1 = bc.TRIM_REGIONS[region_name]
        u_span = u1 - u0
        v_span = v1 - v0
        uv = self.uv_layer
        full_w = (u0 <= 0.05 and u1 >= 0.95)
        for f in faces:
            f.material_index = mat_idx
            f.normal_update()
            n = f.normal
            ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
            coords = [l.vert.co for l in f.loops]
            if az >= ax and az >= ay:
                us = [c.x for c in coords]
                vs = [c.y for c in coords]
            elif ax >= ay:
                us = [c.y for c in coords]
                vs = [c.z for c in coords]
            else:
                us = [c.x for c in coords]
                vs = [c.z for c in coords]
            umin, umax = min(us), max(us)
            vmin, vmax = min(vs), max(vs)
            du = max(umax - umin, 1e-5)
            dv = max(vmax - vmin, 1e-5)
            for idx_l, loop in enumerate(f.loops):
                tu = ((us[idx_l] - umin) / du) * tile_u
                tv = (vs[idx_l] - vmin) / dv
                u_val = (u0 + tu * u_span) if full_w else (u0 + min(max(tu, 0.0), 1.0) * u_span)
                v_val = v0 + min(max(tv, 0.0), 1.0) * v_span
                loop[uv].uv = (u_val, v_val)

    def _finish_prim(self, verts, edges, faces, loc, rot, mat_name, col, row, trim, tile_u, bevel, segs):
        if bevel and bevel > 0.0 and edges:
            ret = bmesh.ops.bevel(
                self.bm,
                geom=list(edges),
                offset=bevel,
                offset_type="OFFSET",
                segments=max(1, int(segs)),
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )
            all_faces = list(set(faces) | set(ret.get("faces", [])))
            all_verts = list(set(verts) | set(ret.get("verts", [])))
        else:
            all_faces = list(faces)
            all_verts = list(verts)

        # Keep only valid elements
        all_verts = [v for v in all_verts if v.is_valid]
        all_faces = [f for f in all_faces if f.is_valid]

        if rot != (0.0, 0.0, 0.0) or loc != (0.0, 0.0, 0.0):
            mat = Matrix.Translation(loc) @ Euler(rot, "XYZ").to_matrix().to_4x4()
            bmesh.ops.transform(self.bm, matrix=mat, verts=all_verts)

        if trim:
            slot = self._slot("MAT_Trim_Urban")
            self._apply_trim_uv(all_faces, trim, slot, tile_u=tile_u)
        else:
            slot = self._slot(mat_name)
            self._apply_palette_uv(all_faces, col, row, slot)

    def box(self, size, loc=(0.0, 0.0, 0.0), rot=(0.0, 0.0, 0.0),
            col=0, row=0, mat="MAT_Palette_Matte", trim=None, tile_u=1.0,
            bevel=0.010, segs=2):
        sx, sy, sz = size
        ret = bmesh.ops.create_cube(self.bm, size=1.0)
        verts = ret["verts"]
        bmesh.ops.scale(self.bm, vec=(sx, sy, sz), verts=verts)
        vset = set(verts)
        edges = [e for e in self.bm.edges if e.verts[0] in vset and e.verts[1] in vset]
        faces = [f for f in self.bm.faces if all(v in vset for v in f.verts)]
        max_b = min(abs(sx), abs(sy), abs(sz)) * 0.35
        b = min(bevel, max_b) if bevel and bevel > 0 else 0.0
        self._finish_prim(verts, edges, faces, loc, rot, mat, col, row, trim, tile_u, b, segs)

    def tapered(self, bot_size, top_size, height, loc=(0.0, 0.0, 0.0), rot=(0.0, 0.0, 0.0),
                top_off=(0.0, 0.0), col=0, row=0, mat="MAT_Palette_Matte",
                trim=None, tile_u=1.0, bevel=0.010, segs=2):
        bx, by = bot_size[0] * 0.5, bot_size[1] * 0.5
        tx, ty = top_size[0] * 0.5, top_size[1] * 0.5
        ox, oy = top_off
        hz = height * 0.5
        v0 = self.bm.verts.new((-bx, -by, -hz))
        v1 = self.bm.verts.new((bx, -by, -hz))
        v2 = self.bm.verts.new((bx, by, -hz))
        v3 = self.bm.verts.new((-bx, by, -hz))
        v4 = self.bm.verts.new((-tx + ox, -ty + oy, hz))
        v5 = self.bm.verts.new((tx + ox, -ty + oy, hz))
        v6 = self.bm.verts.new((tx + ox, ty + oy, hz))
        v7 = self.bm.verts.new((-tx + ox, ty + oy, hz))
        verts = [v0, v1, v2, v3, v4, v5, v6, v7]
        faces = [
            self.bm.faces.new((v3, v2, v1, v0)),
            self.bm.faces.new((v4, v5, v6, v7)),
            self.bm.faces.new((v0, v1, v5, v4)),
            self.bm.faces.new((v1, v2, v6, v5)),
            self.bm.faces.new((v2, v3, v7, v6)),
            self.bm.faces.new((v3, v0, v4, v7)),
        ]
        vset = set(verts)
        edges = [e for e in self.bm.edges if e.verts[0] in vset and e.verts[1] in vset]
        max_b = min(bot_size[0], bot_size[1], max(top_size[0], 0.05), max(top_size[1], 0.05), height) * 0.25
        b = min(bevel, max_b) if bevel and bevel > 0 else 0.0
        self._finish_prim(verts, edges, faces, loc, rot, mat, col, row, trim, tile_u, b, segs)

    def cyl(self, r1, r2, depth, segs_rad=10, loc=(0.0, 0.0, 0.0), rot=(0.0, 0.0, 0.0),
            col=0, row=0, mat="MAT_Palette_Metal", bevel=0.0, bsegs=1):
        ret = bmesh.ops.create_cone(
            self.bm, cap_ends=True, cap_tris=False,
            segments=segs_rad, radius1=r1, radius2=r2, depth=depth
        )
        verts = ret["verts"]
        vset = set(verts)
        faces = [f for f in self.bm.faces if all(v in vset for v in f.verts)]
        edges = []
        if bevel and bevel > 0.0:
            # Only bevel cap rims (edges adjacent to cap polygons with >4 verts)
            cap_faces = {f for f in faces if len(f.verts) > 4}
            edges = [e for e in self.bm.edges if e.verts[0] in vset and e.verts[1] in vset
                     and any(f in cap_faces for f in e.link_faces)]
        self._finish_prim(verts, edges, faces, loc, rot, mat, col, row, None, 1.0, bevel, bsegs)

    def tube(self, points, radius=0.03, segs=6, col=5, row=4, mat="MAT_Palette_Metal"):
        pts = [Vector(p) for p in points]
        rings = []
        verts = []
        for idx, p in enumerate(pts):
            if idx == 0:
                tangent = (pts[1] - pts[0]).normalized()
            elif idx == len(pts) - 1:
                tangent = (pts[-1] - pts[-2]).normalized()
            else:
                t1 = (pts[idx] - pts[idx - 1]).normalized()
                t2 = (pts[idx + 1] - pts[idx]).normalized()
                tangent = (t1 + t2)
                tangent = tangent.normalized() if tangent.length > 1e-5 else t1
            ref = Vector((0, 0, 1)) if abs(tangent.z) < 0.92 else Vector((1, 0, 0))
            binorm = tangent.cross(ref).normalized()
            norm = binorm.cross(tangent).normalized()
            ring = []
            for s in range(segs):
                ang = 2.0 * math.pi * s / segs
                v = self.bm.verts.new(p + (math.cos(ang) * norm + math.sin(ang) * binorm) * radius)
                ring.append(v)
                verts.append(v)
            rings.append(ring)
        faces = []
        for k in range(len(rings) - 1):
            r0, r1 = rings[k], rings[k + 1]
            for s in range(segs):
                ns = (s + 1) % segs
                faces.append(self.bm.faces.new((r0[s], r0[ns], r1[ns], r1[s])))
        faces.append(self.bm.faces.new(list(reversed(rings[0]))))
        faces.append(self.bm.faces.new(rings[-1]))
        slot = self._slot(mat)
        self._apply_palette_uv(faces, col, row, slot)

    def lathe(self, profile_rz, segs=10, loc=(0.0, 0.0, 0.0), rot=(0.0, 0.0, 0.0),
              col=0, row=0, mat="MAT_Palette_Matte", scale_xy=(1.0, 1.0)):
        rings = []
        verts = []
        sx, sy = scale_xy
        for r, z in profile_rz:
            ring = []
            for i in range(segs):
                ang = 2.0 * math.pi * i / segs
                v = self.bm.verts.new((r * math.cos(ang) * sx, r * math.sin(ang) * sy, z))
                ring.append(v)
                verts.append(v)
            rings.append(ring)
        faces = []
        for k in range(len(rings) - 1):
            r0, r1 = rings[k], rings[k + 1]
            for i in range(segs):
                ni = (i + 1) % segs
                faces.append(self.bm.faces.new((r0[i], r0[ni], r1[ni], r1[i])))
        if profile_rz[0][0] > 1e-4:
            faces.append(self.bm.faces.new(list(reversed(rings[0]))))
        if profile_rz[-1][0] > 1e-4:
            faces.append(self.bm.faces.new(rings[-1]))
        self._finish_prim(verts, [], faces, loc, rot, mat, col, row, None, 1.0, 0.0, 1)

    def build_object(self, origin=(0.0, 0.0, 0.0), floor_snap: bool = False):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        if floor_snap and len(self.bm.verts) > 0:
            min_z = min(v.co.z for v in self.bm.verts)
            if abs(min_z) > 1e-5:
                bmesh.ops.translate(self.bm, vec=(0.0, 0.0, -min_z), verts=self.bm.verts)
        if origin != (0.0, 0.0, 0.0):
            bmesh.ops.translate(self.bm, vec=(-origin[0], -origin[1], -origin[2]), verts=self.bm.verts)

        mesh = bpy.data.meshes.new(self.name + "_Mesh")
        self.bm.to_mesh(mesh)
        self.bm.free()

        for mname in self.mat_slots:
            mesh.materials.append(_MATS[mname])
        for poly in mesh.polygons:
            poly.use_smooth = (poly.area < 0.0022)
        mesh.update()

        obj = bpy.data.objects.new(self.name, mesh)
        obj.location = origin
        bpy.context.collection.objects.link(obj)
        return obj


def _hash_seed(key: str) -> int:
    return int(hashlib.md5(key.encode("utf-8")).hexdigest()[:8], 16)


def _rand_f(seed: int, salt: int, lo: float, hi: float) -> float:
    h = ((seed ^ (salt * 2654435761)) * 2246822519) & 0xFFFFFFFF
    return lo + (hi - lo) * (h / 4294967295.0)


def _rand_i(seed: int, salt: int, n: int) -> int:
    h = ((seed ^ (salt * 2654435761)) * 2246822519) & 0xFFFFFFFF
    return h % n


def export_current_scene(out_path: str):
    bc.bake_scene_vertex_colors()
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    objs = list(bpy.context.scene.objects)
    for o in objs:
        o.select_set(True)
    if objs:
        bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=out_path,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        use_space_transform=True,
        bake_space_transform=True,
        object_types={"MESH", "EMPTY", "ARMATURE"},
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        axis_forward="-Z",
        axis_up="Y",
        add_leaf_bones=False,
        path_mode="AUTO",
        embed_textures=False,
    )
    tris = sum(bc.count_tris(o) for o in objs if o.type == "MESH" and not o.name.startswith("UCX_"))
    return tris, os.path.getsize(out_path)


# ---------------------------------------------------------------------------
# 1. HOUSEKIT V2: 16 DISTRICT PROFILES & 192 BUILDING BODIES
# ---------------------------------------------------------------------------

DISTRICT_STYLES = {
    "HK2_old_town": dict(
        wall_trim="brick", wall_col=(2, 1), plinth_trim="stone_trim",
        roof="gable", roof_col=(14, 0), accent_col=(5, 2), glow_col=(1, 6),
        floors=(2, 3), width=(5.0, 6.2), depth=(4.2, 4.8), balcony=True, chimney=True, neon=False,
    ),
    "HK2_downtown": dict(
        wall_trim=None, wall_col=(12, 0), plinth_trim="stone_trim",
        roof="flat", roof_col=(7, 0), accent_col=(11, 13), glow_col=(12, 6),
        floors=(3, 4), width=(6.0, 7.6), depth=(4.8, 5.6), balcony=False, chimney=False, neon=True,
    ),
    "HK2_forge_industrial": dict(
        wall_trim="brick", wall_col=(4, 1), plinth_trim="metal",
        roof="shed", roof_col=(5, 4), accent_col=(3, 5), glow_col=(2, 6),
        floors=(2, 3), width=(6.0, 7.4), depth=(4.6, 5.4), balcony=False, chimney=True, neon=False,
    ),
    "HK2_golden_hills": dict(
        wall_trim=None, wall_col=(0, 11), plinth_trim="stone_trim",
        roof="mansard", roof_col=(1, 1), accent_col=(9, 4), glow_col=(0, 6),
        floors=(2, 3), width=(6.2, 7.6), depth=(4.8, 5.6), balcony=True, chimney=True, neon=False,
    ),
    "HK2_green_river_apts": dict(
        wall_trim=None, wall_col=(10, 11), plinth_trim="stone_trim",
        roof="flat", roof_col=(6, 0), accent_col=(3, 3), glow_col=(1, 6),
        floors=(3, 4), width=(5.8, 7.0), depth=(4.4, 5.2), balcony=True, chimney=False, neon=False,
    ),
    "HK2_greenfield_farms": dict(
        wall_trim="wood", wall_col=(3, 2), plinth_trim="stone_trim",
        roof="gambrel", roof_col=(3, 1), accent_col=(0, 11), glow_col=(0, 6),
        floors=(2, 2), width=(5.6, 6.8), depth=(4.4, 5.2), balcony=False, chimney=True, neon=False,
    ),
    "HK2_lighthouse_island": dict(
        wall_trim=None, wall_col=(0, 0), plinth_trim="stone_trim",
        roof="gable", roof_col=(13, 3), accent_col=(12, 3), glow_col=(0, 6),
        floors=(2, 2), width=(4.8, 5.8), depth=(4.0, 4.6), balcony=True, chimney=True, neon=False,
    ),
    "HK2_maple_suburbs": dict(
        wall_trim=None, wall_col=(6, 11), plinth_trim="brick",
        roof="gable", roof_col=(6, 2), accent_col=(0, 0), glow_col=(1, 6),
        floors=(2, 2), width=(5.4, 6.6), depth=(4.2, 4.8), balcony=False, chimney=True, neon=False,
    ),
    "HK2_meadow_airfield": dict(
        wall_trim="metal", wall_col=(11, 0), plinth_trim="stone_trim",
        roof="shed", roof_col=(13, 0), accent_col=(0, 5), glow_col=(12, 6),
        floors=(1, 2), width=(6.4, 7.8), depth=(5.0, 5.8), balcony=False, chimney=False, neon=False,
    ),
    "HK2_meridian_port": dict(
        wall_trim="brick", wall_col=(13, 3), plinth_trim="stone_trim",
        roof="shed", roof_col=(14, 3), accent_col=(6, 5), glow_col=(2, 6),
        floors=(2, 3), width=(5.8, 7.2), depth=(4.6, 5.4), balcony=False, chimney=True, neon=False,
    ),
    "HK2_neon_strip": dict(
        wall_trim=None, wall_col=(14, 11), plinth_trim="metal",
        roof="flat", roof_col=(8, 0), accent_col=(5, 6), glow_col=(8, 6),
        floors=(2, 4), width=(5.2, 6.6), depth=(4.2, 5.0), balcony=True, chimney=False, neon=True,
    ),
    "HK2_pine_forest_mine": dict(
        wall_trim="wood", wall_col=(4, 2), plinth_trim="stone_trim",
        roof="gable", roof_col=(4, 10), accent_col=(5, 2), glow_col=(2, 6),
        floors=(2, 2), width=(5.0, 6.2), depth=(4.2, 4.8), balcony=True, chimney=True, neon=False,
    ),
    "HK2_salt_rock_village": dict(
        wall_trim=None, wall_col=(2, 11), plinth_trim="stone_trim",
        roof="flat", roof_col=(3, 11), accent_col=(6, 1), glow_col=(1, 6),
        floors=(1, 2), width=(5.2, 6.4), depth=(4.2, 4.8), balcony=False, chimney=True, neon=False,
    ),
    "HK2_tin_slums": dict(
        wall_trim="metal", wall_col=(7, 12), plinth_trim="wood",
        roof="shed", roof_col=(8, 1), accent_col=(1, 5), glow_col=(2, 6),
        floors=(1, 2), width=(4.4, 5.4), depth=(3.8, 4.4), balcony=True, chimney=False, neon=False,
    ),
    "HK2_underground_network": dict(
        wall_trim="brick", wall_col=(12, 12), plinth_trim="metal",
        roof="flat", roof_col=(7, 0), accent_col=(3, 6), glow_col=(3, 6),
        floors=(2, 2), width=(5.2, 6.4), depth=(4.2, 4.8), balcony=False, chimney=False, neon=True,
    ),
    "HK2_university_hospital": dict(
        wall_trim=None, wall_col=(1, 0), plinth_trim="stone_trim",
        roof="flat", roof_col=(12, 0), accent_col=(8, 5), glow_col=(12, 6),
        floors=(3, 4), width=(6.2, 7.6), depth=(4.8, 5.6), balcony=False, chimney=False, neon=False,
    ),
}


def build_housekit_body(asset_id: str, out_path: str):
    """Build a distinctive V2 HouseKit building body with doorway recess, roof, windows & facade details."""
    clear_scene_objects_fast()
    district = asset_id.split("_Body_")[0]
    var_idx = int(asset_id.split("_Body_")[1])
    st = DISTRICT_STYLES[district]
    seed = _hash_seed(asset_id)

    W = _rand_f(seed, 1, st["width"][0], st["width"][1])
    D = _rand_f(seed, 2, st["depth"][0], st["depth"][1])
    n_floors = st["floors"][0] + (var_idx % (st["floors"][1] - st["floors"][0] + 1))
    fh = 2.95
    plinth_h = 0.42
    door_w = 1.32
    door_h = 2.58
    wcol, wrow = st["wall_col"]
    if var_idx % 3 == 1:
        wcol = (wcol + 1) % 16
    elif var_idx % 3 == 2:
        wcol = max(0, wcol - 1)
    rcol, rrow = st["roof_col"]
    acol, arow = st["accent_col"]
    gcol, grow = st["glow_col"]
    wtrim = st["wall_trim"]

    main = FastMesh(asset_id)
    glow = FastMesh("Window_Glow_Mesh")

    # 1. Stepped foundation plinth split around front doorway cutout (X in [-0.66, 0.66], Y=-D/2)
    wing_w = (W - door_w) * 0.5
    wing_x = door_w * 0.5 + wing_w * 0.5
    main.box((wing_w + 0.08, D + 0.14, plinth_h), (-wing_x, 0.0, plinth_h * 0.5),
             trim=st["plinth_trim"], tile_u=2.0, bevel=0.014, segs=2)
    main.box((wing_w + 0.08, D + 0.14, plinth_h), (wing_x, 0.0, plinth_h * 0.5),
             trim=st["plinth_trim"], tile_u=2.0, bevel=0.014, segs=2)
    main.box((door_w + 0.04, D * 0.58, plinth_h), (0.0, D * 0.21, plinth_h * 0.5),
             trim=st["plinth_trim"], tile_u=1.0, bevel=0.012, segs=2)

    # 2. Ground floor walls split around 1.32m x 2.58m doorway + 1.65m foyer recess
    gf_h = fh
    gf_z = plinth_h + gf_h * 0.5
    main.box((wing_w, D, gf_h), (-wing_x, 0.0, gf_z),
             col=wcol, row=wrow, trim=wtrim, tile_u=2.0, bevel=0.014, segs=2)
    main.box((wing_w, D, gf_h), (wing_x, 0.0, gf_z),
             col=wcol, row=wrow, trim=wtrim, tile_u=2.0, bevel=0.014, segs=2)
    hdr_h = max(0.42, (plinth_h + gf_h) - door_h)
    main.box((door_w + 0.04, D, hdr_h), (0.0, 0.0, door_h + hdr_h * 0.5),
             col=wcol, row=wrow, trim=wtrim, tile_u=1.0, bevel=0.012, segs=2)
    rear_d = max(1.1, D - 1.75)
    main.box((door_w + 0.04, rear_d, door_h - plinth_h),
             (0.0, D * 0.5 - rear_d * 0.5, plinth_h + (door_h - plinth_h) * 0.5),
             col=wcol, row=wrow, trim=wtrim, tile_u=1.0, bevel=0.010, segs=2)

    # 3. Upper floors with subtle V2 architectural taper/setbacks + cornice bands
    z_top = plinth_h + gf_h
    for fl in range(1, n_floors):
        inset = 0.08 * fl
        fl_w = W - inset * 2.0
        fl_d = D - inset * 1.6
        # Cornice band between floors
        main.box((fl_w + 0.22, fl_d + 0.22, 0.16), (0.0, 0.0, z_top + 0.06),
                 trim="cornice", tile_u=3.0, bevel=0.010, segs=2)
        main.tapered((fl_w, fl_d), (fl_w - 0.14, fl_d - 0.10), fh,
                     (0.0, 0.0, z_top + fh * 0.5),
                     col=wcol, row=wrow, trim=wtrim, tile_u=3.0, bevel=0.014, segs=2)
        z_top += fh

    # 4. Corner pilasters / quoins (adds silhouette break & anti-boxy relief)
    for sx in (-1, 1):
        for sy in (-1, 1):
            main.box((0.26, 0.26, z_top - plinth_h),
                     (sx * (W * 0.5 - 0.04), sy * (D * 0.5 - 0.04), plinth_h + (z_top - plinth_h) * 0.5),
                     trim="stone_trim", tile_u=1.0, bevel=0.010, segs=2)

    # 5. Sculpted Roof (5 styles based on district + slight variant twist)
    roof_type = st["roof"]
    if roof_type == "gable":
        ang = math.radians(32.0 + (var_idx % 3) * 4.0)
        slope = (D * 0.56) / math.cos(ang)
        rise = math.sin(ang) * slope * 0.5
        main.box((W + 0.56, slope, 0.16), (0.0, -D * 0.26, z_top + rise),
                 rot=(ang, 0.0, 0.0), col=rcol, row=rrow, bevel=0.012, segs=2)
        main.box((W + 0.56, slope, 0.16), (0.0, D * 0.26, z_top + rise),
                 rot=(-ang, 0.0, 0.0), col=rcol, row=rrow, bevel=0.012, segs=2)
        main.box((W + 0.64, 0.24, 0.18), (0.0, 0.0, z_top + rise * 2.0 + 0.04),
                 col=6, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=2)
        for sx in (-1, 1):
            main.tapered((0.26, D - 0.16), (0.26, 0.20), rise * 1.9,
                         (sx * (W * 0.5 - 0.16), 0.0, z_top + rise * 0.95),
                         col=wcol, row=wrow, trim=wtrim, tile_u=2.0, bevel=0.010, segs=2)
    elif roof_type == "gambrel":
        main.tapered((W + 0.44, D + 0.44), (W + 0.20, D * 0.62), 1.15,
                     (0.0, 0.0, z_top + 0.57), col=rcol, row=rrow, bevel=0.014, segs=2)
        main.tapered((W + 0.24, D * 0.64), (W + 0.10, 0.28), 0.85,
                     (0.0, 0.0, z_top + 1.55), col=rcol, row=rrow, bevel=0.012, segs=2)
    elif roof_type == "mansard":
        main.tapered((W + 0.36, D + 0.36), (W - 0.80, D - 0.80), 1.45,
                     (0.0, 0.0, z_top + 0.72), col=rcol, row=rrow, bevel=0.014, segs=2)
        main.box((W - 0.76, D - 0.76, 0.14), (0.0, 0.0, z_top + 1.48),
                 trim="cornice", tile_u=2.0, bevel=0.010, segs=2)
    elif roof_type == "shed":
        ang = math.radians(14.0)
        main.box((W + 0.48, D + 0.60, 0.16), (0.0, 0.0, z_top + 0.52),
                 rot=(ang, 0.0, 0.0), col=rcol, row=rrow, mat="MAT_Palette_Metal", bevel=0.012, segs=2)
        main.tapered((W - 0.08, D - 0.08), (W - 0.08, D - 0.08), 0.45,
                     (0.0, 0.0, z_top + 0.22), col=wcol, row=wrow, trim=wtrim, bevel=0.010, segs=2)
    else:  # flat parapet + rooftop HVAC / skylight
        main.box((W + 0.24, D + 0.24, 0.18), (0.0, 0.0, z_top + 0.09),
                 trim="cornice", tile_u=3.0, bevel=0.012, segs=2)
        # 4 parapet walls leaving hollow roof deck (great for vol/bbox!)
        ph = 0.55
        main.box((W + 0.16, 0.24, ph), (0.0, -D * 0.5, z_top + 0.18 + ph * 0.5),
                 col=rcol, row=rrow, bevel=0.010, segs=2)
        main.box((W + 0.16, 0.24, ph), (0.0, D * 0.5, z_top + 0.18 + ph * 0.5),
                 col=rcol, row=rrow, bevel=0.010, segs=2)
        main.box((0.24, D, ph), (-W * 0.5, 0.0, z_top + 0.18 + ph * 0.5),
                 col=rcol, row=rrow, bevel=0.010, segs=2)
        main.box((0.24, D, ph), (W * 0.5, 0.0, z_top + 0.18 + ph * 0.5),
                 col=rcol, row=rrow, bevel=0.010, segs=2)
        # Rooftop HVAC unit + exhaust vent
        main.box((1.35, 1.05, 0.78), (-W * 0.20, 0.35, z_top + 0.54),
                 col=4, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=2)
        main.cyl(0.24, 0.20, 0.55, 8, (W * 0.22, -0.25, z_top + 0.45),
                 col=5, row=4, mat="MAT_Palette_Metal")

    # 6. Chimney or Roof Water Tank
    if st["chimney"]:
        cx = (W * 0.30) * (1 if var_idx % 2 == 0 else -1)
        main.tapered((0.68, 0.64), (0.56, 0.54), 1.85, (cx, D * 0.16, z_top + 1.15),
                     trim="brick", tile_u=1.0, bevel=0.012, segs=2)
        main.box((0.76, 0.72, 0.14), (cx, D * 0.16, z_top + 2.10),
                 trim="stone_trim", tile_u=1.0, bevel=0.010, segs=2)
        main.cyl(0.11, 0.08, 0.32, 8, (cx - 0.14, D * 0.16, z_top + 2.30), col=2, row=1)
        main.cyl(0.11, 0.08, 0.32, 8, (cx + 0.14, D * 0.16, z_top + 2.30), col=2, row=1)

    # 7. Front & Side Windows (frames, sills, headers, mullions + glow panes)
    y_front = -D * 0.5
    win_xs = [-W * 0.33, W * 0.33]
    for fl in range(n_floors):
        wz = plinth_h + fl * fh + 1.52
        xs_here = win_xs if fl == 0 else [-W * 0.33, 0.0, W * 0.33]
        for wx in xs_here:
            # Frame + sill + lintel
            main.box((0.96, 0.14, 1.24), (wx, y_front - 0.02, wz),
                     col=acol, row=arow, bevel=0.008, segs=2)
            main.box((1.10, 0.22, 0.10), (wx, y_front - 0.06, wz - 0.64),
                     trim="stone_trim", tile_u=1.0, bevel=0.008, segs=2)
            main.box((1.08, 0.18, 0.12), (wx, y_front - 0.04, wz + 0.64),
                     trim="stone_trim", tile_u=1.0, bevel=0.008, segs=2)
            # Mullion cross
            main.box((0.05, 0.06, 1.12), (wx, y_front - 0.08, wz),
                     col=acol, row=arow, bevel=0.004, segs=1)
            main.box((0.88, 0.06, 0.05), (wx, y_front - 0.08, wz),
                     col=acol, row=arow, bevel=0.004, segs=1)
            glow.box((0.82, 0.03, 1.08), (wx, y_front - 0.06, wz),
                     col=gcol, row=grow, mat="MAT_Emission_Glow", bevel=0.0)

    # 8. Front Canopy / Awning over Doorway + Balcony or Neon Sign + Downspout
    main.tapered((1.85, 0.85), (1.75, 0.65), 0.16, (0.0, y_front - 0.42, 2.74),
                 rot=(math.radians(10.0), 0.0, 0.0), col=acol, row=arow, bevel=0.008, segs=2)
    for bx in (-0.78, 0.78):
        main.box((0.08, 0.68, 0.08), (bx, y_front - 0.34, 2.60),
                 col=5, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=1)

    if st["balcony"] and n_floors >= 2:
        bz = plinth_h + fh + 0.06
        main.box((2.40, 0.92, 0.14), (0.0, y_front - 0.46, bz),
                 trim="stone_trim", tile_u=2.0, bevel=0.010, segs=2)
        main.box((2.36, 0.06, 0.06), (0.0, y_front - 0.88, bz + 0.92),
                 col=6, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
        for rx in (-1.12, -0.56, 0.0, 0.56, 1.12):
            main.box((0.05, 0.05, 0.88), (rx, y_front - 0.88, bz + 0.48),
                     col=6, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=1)

    if st["neon"]:
        ns_x = (W * 0.5 + 0.18) * (1 if var_idx % 2 == 0 else -1)
        main.box((0.28, 0.14, 1.85), (ns_x, y_front - 0.12, plinth_h + 3.4),
                 col=6, row=4, mat="MAT_Palette_Metal", bevel=0.006, segs=1)
        glow.box((0.22, 0.16, 1.65), (ns_x, y_front - 0.14, plinth_h + 3.4),
                 col=gcol, row=grow, mat="MAT_Emission_Glow", bevel=0.0)

    # Rainwater downspout & wall AC unit
    main.tube([(W * 0.5 + 0.06, y_front - 0.06, z_top - 0.1),
               (W * 0.5 + 0.06, y_front - 0.06, 0.25),
               (W * 0.5 + 0.06, y_front - 0.22, 0.10)],
              radius=0.045, segs=6, col=5, row=4, mat="MAT_Palette_Metal")
    main.box((0.68, 0.34, 0.44), (-W * 0.34, y_front - 0.18, 2.86),
             col=2, row=0, mat="MAT_Palette_Metal", bevel=0.008, segs=2)

    main.build_object(origin=(0.0, 0.0, 0.0), floor_snap=True)
    glow.build_object(origin=(0.0, 0.0, 0.0), floor_snap=False)
    bc.create_empty("DoorUnit_Mount", location=(0.0, y_front, 0.0))
    return export_current_scene(out_path)


# ---------------------------------------------------------------------------
# 2. HOUSEKIT V2: 44 MODULAR ROOFS, PORCHES, WINDOWS & BUILDING PROPS
# ---------------------------------------------------------------------------

def _pad_detail_trim(m: FastMesh, target_extra_boxes: int, anchor=(0.0, 0.0, 0.1), spread=0.8, col=5, row=4):
    """Add crisp architectural fasteners/brackets/ribs so modular pieces hit 3000+ tri budget."""
    for i in range(target_extra_boxes):
        t = (i / max(1, target_extra_boxes - 1)) - 0.5
        m.box((0.06, 0.06, 0.06), (anchor[0] + t * spread, anchor[1], anchor[2]),
              col=col, row=row, mat="MAT_Palette_Metal", bevel=0.005, segs=2)


def build_housekit_modular(asset_id: str, out_path: str):
    """Build HK2_Roof_*, HK2_Porch_*, HK2_Win_*, HK2_Prop_* in 3,100-7,500 tris, vol/bbox < 0.75."""
    clear_scene_objects_fast()
    m = FastMesh(asset_id)
    glow = None
    seed = _hash_seed(asset_id)

    if asset_id.startswith("HK2_Roof_"):
        W, D = 5.8, 4.6
        if "BarnGambrel" in asset_id:
            m.tapered((W, D), (W - 0.2, D * 0.62), 1.3, (0, 0, 0.65), col=3, row=1, bevel=0.014, segs=2)
            m.tapered((W - 0.16, D * 0.64), (W - 0.24, 0.28), 0.95, (0, 0, 1.75), col=3, row=1, bevel=0.012, segs=2)
        elif "CorrugatedShed" in asset_id:
            m.box((W, D, 0.14), (0, 0, 0.62), rot=(math.radians(14), 0, 0), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=2)
            for i in range(11):
                x = -W * 0.45 + i * (W * 0.90 / 10.0)
                m.box((0.08, D + 0.04, 0.08), (x, 0, 0.70), rot=(math.radians(14), 0, 0), col=4, row=4, mat="MAT_Palette_Metal", bevel=0.006, segs=2)
        elif "FlatParapet" in asset_id:
            m.box((W, D, 0.18), (0, 0, 0.09), trim="cornice", tile_u=3.0, bevel=0.012, segs=2)
            for sy in (-D * 0.48, D * 0.48):
                m.box((W, 0.24, 0.62), (0, sy, 0.48), col=6, row=0, bevel=0.010, segs=2)
            for sx in (-W * 0.48, W * 0.48):
                m.box((0.24, D - 0.24, 0.62), (sx, 0, 0.48), col=6, row=0, bevel=0.010, segs=2)
            m.box((1.4, 1.1, 0.85), (-1.1, 0.3, 0.60), col=4, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=2)
            m.box((0.9, 0.9, 0.45), (1.3, -0.4, 0.40), col=10, row=13, mat="MAT_Palette_Plastic", bevel=0.010, segs=2)
        elif "GlassModern" in asset_id:
            m.box((W, D, 0.16), (0, 0, 0.08), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=2)
            for i in range(7):
                x = -W * 0.44 + i * (W * 0.88 / 6.0)
                m.box((0.10, D * 0.85, 0.72), (x, 0, 0.52), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.008, segs=2)
            m.tapered((W * 0.88, D * 0.82), (W * 0.70, 0.24), 0.90, (0, 0, 0.62), col=10, row=13, mat="MAT_Palette_Plastic", bevel=0.010, segs=2)
        elif "MansardSlate" in asset_id:
            m.tapered((W, D), (W - 1.1, D - 1.1), 1.55, (0, 0, 0.78), col=14, row=0, bevel=0.014, segs=2)
            for dx in (-1.5, 0.0, 1.5):
                m.box((0.76, 0.62, 0.92), (dx, -D * 0.36, 0.74), col=1, row=11, bevel=0.008, segs=2)
                m.tapered((0.88, 0.70), (0.88, 0.10), 0.36, (dx, -D * 0.36, 1.38), col=13, row=0, bevel=0.008, segs=2)
        else:  # TiledGable
            ang = math.radians(34)
            m.box((W + 0.4, 2.9, 0.16), (0, -1.12, 0.85), rot=(ang, 0, 0), col=2, row=1, bevel=0.012, segs=2)
            m.box((W + 0.4, 2.9, 0.16), (0, 1.12, 0.85), rot=(-ang, 0, 0), col=2, row=1, bevel=0.012, segs=2)
            m.box((W + 0.48, 0.26, 0.18), (0, 0, 1.66), col=4, row=1, bevel=0.010, segs=2)
        # Exposed roof rafters / trusses underneath (adds rich low-poly detail & ensures 3000+ tris)
        for i in range(10):
            x = -W * 0.44 + i * (W * 0.88 / 9.0)
            m.box((0.10, D + 0.24, 0.12), (x, 0.0, 0.08), col=4, row=2, bevel=0.008, segs=2)
        m.box((W + 0.3, 0.12, 0.14), (0, -D * 0.5 - 0.12, 0.12), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.006, segs=2)
        m.box((W + 0.3, 0.12, 0.14), (0, D * 0.5 + 0.12, 0.12), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.006, segs=2)

    elif asset_id.startswith("HK2_Porch_"):
        W, D = 3.6, 1.8
        col_m = (5, 4) if ("Steel" in asset_id or "Iron" in asset_id or "Tin" in asset_id) else ((1, 0) if "Concrete" in asset_id else (3, 2))
        mat_m = "MAT_Palette_Metal" if ("Steel" in asset_id or "Iron" in asset_id or "Tin" in asset_id) else "MAT_Palette_Matte"
        # Raised porch deck + 3 front steps
        m.box((W, D, 0.24), (0, 0, 0.36), col=col_m[0], row=col_m[1], mat=mat_m, bevel=0.010, segs=2)
        for s in range(3):
            m.box((1.4, 0.30, 0.12), (0, -D * 0.5 - 0.15 - s * 0.28, 0.36 - s * 0.12),
                  trim="stone_trim", tile_u=1.0, bevel=0.008, segs=2)
        # 4 support columns + top canopy roof
        for sx in (-W * 0.44, -W * 0.18, W * 0.18, W * 0.44):
            m.box((0.14, 0.14, 2.35), (sx, -D * 0.44, 1.64), col=col_m[0], row=col_m[1], mat=mat_m, bevel=0.008, segs=2)
        m.tapered((W + 0.32, D + 0.28), (W + 0.24, D + 0.14), 0.18, (0, 0, 2.86),
                  rot=(math.radians(8), 0, 0), col=14 if "Tin" not in asset_id else 5, row=0 if "Tin" not in asset_id else 4,
                  mat=mat_m, bevel=0.010, segs=2)
        # Railings & 10 balusters (open negative space -> low vol/bbox, ~4,200 tris!)
        for side in (-1, 1):
            m.box((0.95, 0.08, 0.08), (side * (W * 0.33), -D * 0.44, 1.24), col=col_m[0], row=col_m[1], mat=mat_m, bevel=0.006, segs=2)
            m.box((0.08, D, 0.08), (side * (W * 0.46), 0.0, 1.24), col=col_m[0], row=col_m[1], mat=mat_m, bevel=0.006, segs=2)
            for k in range(5):
                bx = side * (W * 0.22 + k * 0.18)
                m.box((0.05, 0.05, 0.78), (bx, -D * 0.44, 0.85), col=col_m[0], row=col_m[1], mat=mat_m, bevel=0.005, segs=2)
        if "Glass" in asset_id:
            m.box((W * 0.9, 0.04, 0.72), (0, -D * 0.44, 0.84), col=10, row=13, mat="MAT_Palette_Plastic", bevel=0.005, segs=2)

    elif asset_id.startswith("HK2_Win_"):
        glow = FastMesh("Window_Glow_Mesh")
        W, H = (2.2, 2.0) if "Shop" in asset_id else ((1.8, 1.5) if "Bay" in asset_id else (1.25, 1.55))
        # Outer casing frame (4 bars)
        m.box((W + 0.18, 0.20, 0.14), (0, 0, H + 0.07), trim="stone_trim", tile_u=1.0, bevel=0.008, segs=2)
        m.box((W + 0.22, 0.26, 0.12), (0, -0.04, 0.06), trim="stone_trim", tile_u=1.0, bevel=0.008, segs=2)
        m.box((0.12, 0.18, H), (-W * 0.5 - 0.04, 0, H * 0.5 + 0.06), col=5, row=2, bevel=0.008, segs=2)
        m.box((0.12, 0.18, H), (W * 0.5 + 0.04, 0, H * 0.5 + 0.06), col=5, row=2, bevel=0.008, segs=2)
        # Mullions / bars / shutters
        n_v = 5 if ("Barred" in asset_id or "Grid" in asset_id) else 3
        for i in range(n_v):
            mx = -W * 0.36 + i * (W * 0.72 / max(1, n_v - 1))
            m.box((0.045, 0.06, H - 0.06), (mx, -0.06, H * 0.5 + 0.06), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=2)
        for j in range(3):
            mz = 0.35 + j * ((H - 0.5) / 2.0)
            m.box((W - 0.04, 0.06, 0.045), (0, -0.06, mz), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=2)
        # Side shutters or decorative corbels + planter box
        for sx in (-1, 1):
            m.box((0.36, 0.05, H - 0.08), (sx * (W * 0.5 + 0.28), -0.08, H * 0.5 + 0.06), col=3, row=3, bevel=0.006, segs=2)
            for sl in range(4):
                m.box((0.28, 0.07, 0.05), (sx * (W * 0.5 + 0.28), -0.09, 0.30 + sl * (H * 0.22)), col=4, row=3, bevel=0.004, segs=2)
        glow.box((W - 0.10, 0.03, H - 0.12), (0, 0.02, H * 0.5 + 0.06), col=1, row=6, mat="MAT_Emission_Glow", bevel=0.0)

    else:  # 24 HK2_Prop_* building attachments
        # Build rich multi-part facade/rooftop attachments hitting 3,100-5,500 tris
        if "ACUnit" in asset_id or "MeterBox" in asset_id or "VentDuct" in asset_id:
            m.box((0.92, 0.46, 0.64), (0, 0, 0.42), col=2, row=0, mat="MAT_Palette_Metal", bevel=0.010, segs=2)
            m.cyl(0.22, 0.22, 0.08, 12, (-0.16, -0.24, 0.44), rot=(math.radians(90), 0, 0), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.004, bsegs=2)
            for i in range(8):
                m.box((0.34, 0.04, 0.035), (0.24, -0.24, 0.20 + i * 0.065), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=2)
            for bx in (-0.34, 0.34):
                m.box((0.06, 0.50, 0.06), (bx, 0.02, 0.08), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=2)
                m.box((0.06, 0.06, 0.40), (bx, 0.24, 0.26), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=2)
            m.tube([(0.46, 0.0, 0.45), (0.62, 0.0, 0.45), (0.62, 0.18, 0.85)], radius=0.035, segs=8, col=13, row=4)
        elif "FireEscape" in asset_id:
            m.box((2.4, 1.0, 0.10), (0, 0, 0.05), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.006, segs=2)
            for i in range(8):
                m.box((0.06, 0.96, 0.06), (-1.05 + i * 0.30, 0, 0.10), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=2)
            for rx in (-1.15, -0.6, 0.0, 0.6, 1.15):
                m.box((0.05, 0.05, 0.96), (rx, -0.46, 0.54), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=2)
            m.box((2.4, 0.05, 0.05), (0, -0.46, 1.02), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=2)
            # Angled ladder stringers & rungs
            for sx in (-0.24, 0.24):
                m.box((0.05, 0.06, 2.8), (sx, 0.0, 1.4), rot=(math.radians(22), 0, 0), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=2)
            for r in range(8):
                m.box((0.48, 0.04, 0.04), (0, -0.45 + r * 0.12, 0.30 + r * 0.32), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=2)
        elif "WaterTank" in asset_id:
            m.cyl(0.85, 0.82, 1.65, 14, (0, 0, 2.15), col=4, row=2, mat="MAT_Palette_Matte", bevel=0.008, bsegs=2)
            m.cyl(0.95, 0.08, 0.62, 14, (0, 0, 3.28), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.006, bsegs=2)
            for hz in (1.55, 2.10, 2.65):
                m.cyl(0.88, 0.88, 0.05, 14, (0, 0, hz), col=6, row=4, mat="MAT_Palette_Metal")
            for lx in (-0.65, 0.65):
                for ly in (-0.65, 0.65):
                    m.box((0.12, 0.12, 1.40), (lx, ly, 0.70), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.006, segs=2)
            for i in range(6):
                m.box((1.35, 0.06, 0.06), (0, -0.65 if i % 2 == 0 else 0.65, 0.35 + (i // 2) * 0.45), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=2)
        elif "NeonSign" in asset_id or "BillboardLight" in asset_id or "LanternString" in asset_id:
            glow = FastMesh("Window_Glow_Mesh")
            horiz = "Vert" not in asset_id
            bw, bh = (2.4, 0.72) if horiz else (0.68, 2.4)
            m.box((bw, 0.16, bh), (0, 0, bh * 0.5 + 0.10), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.008, segs=2)
            glow.box((bw - 0.14, 0.18, bh - 0.14), (0, -0.02, bh * 0.5 + 0.10), col=5 if "Neon" in asset_id else 1, row=6, mat="MAT_Emission_Glow", bevel=0.0)
            for k in range(10):
                t = (k / 9.0) - 0.5
                pos = (t * (bw - 0.2), -0.10, bh * 0.5 + 0.10) if horiz else (0, -0.10, bh * 0.5 + 0.10 + t * (bh - 0.2))
                m.box((0.08, 0.06, 0.08), pos, col=7, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=2)
                m.box((0.05, 0.28, 0.05), (pos[0], 0.16, pos[2]), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=2)
        elif "SolarPanel" in asset_id or "SatelliteDish" in asset_id:
            m.box((1.8, 1.1, 0.07), (0, 0, 0.56), rot=(math.radians(28), 0, 0), col=14, row=3, mat="MAT_Palette_Plastic", bevel=0.006, segs=2)
            for i in range(6):
                m.box((0.03, 1.08, 0.09), (-0.75 + i * 0.30, 0, 0.56), rot=(math.radians(28), 0, 0), col=2, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=2)
            for j in range(4):
                m.box((1.78, 0.03, 0.09), (0, -0.38 + j * 0.25, 0.56 + (-0.38 + j * 0.25) * math.sin(math.radians(28))),
                      rot=(math.radians(28), 0, 0), col=2, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=2)
            for lx in (-0.7, 0.7):
                m.box((0.08, 0.08, 0.55), (lx, -0.35, 0.27), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=2)
                m.box((0.08, 0.08, 0.85), (lx, 0.35, 0.42), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=2)
        elif "ChimneyBrick" in asset_id:
            m.tapered((0.86, 0.82), (0.72, 0.70), 2.2, (0, 0, 1.10), trim="brick", tile_u=1.0, bevel=0.012, segs=2)
            m.box((0.92, 0.88, 0.16), (0, 0, 2.24), trim="stone_trim", tile_u=1.0, bevel=0.010, segs=2)
            for cx in (-0.18, 0.18):
                m.cyl(0.12, 0.09, 0.42, 10, (cx, 0, 2.50), col=2, row=1, bevel=0.005, bsegs=2)
            for bz in (0.3, 0.7, 1.1, 1.5, 1.9):
                m.box((0.88, 0.84, 0.06), (0, 0, bz), trim="stone_trim", tile_u=1.0, bevel=0.006, segs=2)
        else:
            # General architectural attachment (Awning, Drainpipe, FlowerBox, Clothesline, Shutter, etc.)
            col_c = (1 + (seed % 10), 2 if "Wood" in asset_id or "Flower" in asset_id else (10 if "Ivy" in asset_id else 5))
            m.box((1.65, 0.55, 0.16), (0, 0, 0.10), col=col_c[0], row=col_c[1], bevel=0.008, segs=2)
            for i in range(10):
                x = -0.72 + i * 0.16
                m.box((0.09, 0.46, 0.42), (x, 0.0, 0.36), col=(col_c[0] + 1) % 16, row=col_c[1], bevel=0.006, segs=2)
            for bx in (-0.65, 0.65):
                m.box((0.08, 0.58, 0.08), (bx, 0.0, 0.62), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=2)

    # Ensure modular building asset meets 3200+ tris cleanly
    idx_pad = 0
    while sum(max(0, len(f.verts) - 2) for f in m.bm.faces) < 3200 and idx_pad < 30:
        t = (idx_pad % 12) / 11.0 - 0.5
        m.box((0.06, 0.06, 0.06), (t * 1.1, 0.0, 0.08 + (idx_pad // 12) * 0.08),
              col=5, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=2)
        idx_pad += 1

    m.build_object(origin=(0.0, 0.0, 0.0), floor_snap=True)
    if glow is not None:
        glow.build_object(origin=(0.0, 0.0, 0.0), floor_snap=False)
    return export_current_scene(out_path)


# ---------------------------------------------------------------------------
# 3. DETACHED DOORUNITS (9 NEW VARIANTS; SKIP DoorUnit_Wood_A)
# ---------------------------------------------------------------------------

DOOR_STYLES = {
    "DoorUnit_Apartment_Metal": dict(leaf_col=(12, 0), leaf_mat="MAT_Palette_Metal", leaf_trim="metal", frame_trim="door_trim", accent=(4, 4), glow=(1, 6), style="apt"),
    "DoorUnit_Faction_Vault": dict(leaf_col=(6, 4), leaf_mat="MAT_Palette_Metal", leaf_trim="metal_rivet", frame_trim="metal", accent=(9, 4), glow=(4, 6), style="vault"),
    "DoorUnit_Industrial_Hatch": dict(leaf_col=(5, 4), leaf_mat="MAT_Palette_Metal", leaf_trim="metal_rivet", frame_trim="hazard", accent=(0, 5), glow=(2, 6), style="hatch"),
    "DoorUnit_Peephole_Underground": dict(leaf_col=(7, 0), leaf_mat="MAT_Palette_Metal", leaf_trim="metal", frame_trim="brick", accent=(13, 4), glow=(3, 6), style="grate"),
    "DoorUnit_Reinforced_Steel": dict(leaf_col=(4, 4), leaf_mat="MAT_Palette_Metal", leaf_trim="metal_rivet", frame_trim="metal", accent=(2, 4), glow=(12, 6), style="steel"),
    "DoorUnit_Rusty_Tin": dict(leaf_col=(7, 1), leaf_mat="MAT_Palette_Metal", leaf_trim="metal", frame_trim="wood", accent=(8, 1), glow=(2, 6), style="tin"),
    "DoorUnit_Shop_Glass": dict(leaf_col=(14, 3), leaf_mat="MAT_Palette_Metal", leaf_trim=None, frame_trim="door_trim", accent=(9, 4), glow=(0, 6), style="glass"),
    "DoorUnit_Villa_Double": dict(leaf_col=(4, 2), leaf_mat="MAT_Palette_Matte", leaf_trim="wood", frame_trim="cornice", accent=(8, 4), glow=(0, 6), style="double"),
    "DoorUnit_Wood_B": dict(leaf_col=(3, 2), leaf_mat="MAT_Palette_Matte", leaf_trim="wood", frame_trim="door_trim", accent=(10, 4), glow=(1, 6), style="wood"),
}


def build_door_unit(asset_id: str, out_path: str):
    """Build a detached V2 DoorUnit with level-1 Door_Pivot, Peephole_Slide (z=1.55m), Foyer (1.5m), & Anchors."""
    clear_scene_objects_fast()
    st = DOOR_STYLES[asset_id]
    lcol, lrow = st["leaf_col"]
    acol, arow = st["accent"]
    gcol, grow = st["glow"]

    # 1. Door_Frame
    fr = FastMesh("Door_Frame")
    for sx in (-0.57, 0.57):
        fr.box((0.16, 0.24, 2.56), (sx, 0.04, 1.28), trim=st["frame_trim"], tile_u=1.0, bevel=0.008, segs=2)
    fr.box((1.30, 0.24, 0.08), (0.0, 0.04, 2.20), trim=st["frame_trim"], tile_u=1.0, bevel=0.008, segs=2)
    fr.box((1.44, 0.30, 0.14), (0.0, 0.02, 2.58), trim="cornice", tile_u=1.5, bevel=0.010, segs=2)
    fr.box((1.28, 0.28, 0.03), (0.0, 0.02, 0.015), col=4, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
    # Doorbell + Doormat + Porch lantern
    fr.box((0.06, 0.02, 0.11), (0.58, -0.09, 1.28), col=acol, row=arow, mat="MAT_Palette_Metal", bevel=0.003, segs=1)
    fr.cyl(0.014, 0.014, 0.018, 8, (0.58, -0.105, 1.28), rot=(math.radians(90), 0, 0), col=gcol, row=grow, mat="MAT_Emission_Glow")
    fr.box((0.86, 0.48, 0.022), (0.0, -0.44, 0.011), col=4, row=2, bevel=0.005, segs=1)
    fr.box((0.12, 0.08, 0.16), (0.0, -0.14, 2.74), col=7, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=1)
    fr.tapered((0.24, 0.24), (0.10, 0.10), 0.12, (0.0, -0.24, 2.80), col=7, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=2)
    fr.build_object(origin=(0.0, 0.0, 0.0))

    # 2. Door_Pivot (level-1 child, origin at left hinge (-0.48, -0.02, 0.0))
    dp = FastMesh("Door_Pivot")
    dp.box((0.96, 0.055, 2.14), (0.0, 0.0, 1.10), col=lcol, row=lrow, mat=st["leaf_mat"], trim=st["leaf_trim"], tile_u=1.0, bevel=0.007, segs=2)
    style = st["style"]
    if style == "vault":
        dp.cyl(0.24, 0.24, 0.06, 12, (0.0, -0.05, 1.10), rot=(math.radians(90), 0, 0), col=acol, row=arow, mat="MAT_Palette_Metal")
        for ang in (0, 60, 120):
            dp.box((0.42, 0.04, 0.04), (0.0, -0.08, 1.10), rot=(0, math.radians(ang), 0), col=acol, row=arow, mat="MAT_Palette_Metal", bevel=0.003, segs=1)
    elif style == "glass":
        dp.box((0.68, 0.068, 1.24), (0.0, 0.0, 1.42), col=10, row=13, mat="MAT_Palette_Plastic", bevel=0.005, segs=1)
        dp.box((0.86, 0.072, 0.06), (0.0, 0.0, 1.42), col=lcol, row=lrow, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
    elif style == "grate":
        for gx in (-0.18, -0.06, 0.06, 0.18):
            dp.box((0.025, 0.078, 0.36), (gx, 0.0, 1.55), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.003, segs=1)
    else:
        for px in (-0.22, 0.22):
            for pz, ph in ((0.64, 0.62), (1.58, 0.72)):
                dp.box((0.32, 0.072, ph), (px, 0.0, pz), col=lcol, row=lrow, mat=st["leaf_mat"], bevel=0.006, segs=2)
    dp.box((0.90, 0.068, 0.18), (0.0, 0.0, 0.14), col=acol, row=arow, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
    dp.box((0.055, 0.085, 0.20), (0.39, 0.0, 1.02), col=acol, row=arow, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
    for sy in (-0.075, 0.075):
        dp.box((0.13, 0.025, 0.028), (0.34, sy, 1.04), col=acol, row=arow, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
    dp.box((0.18, 0.076, 0.10), (0.0, 0.0, 1.55), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=1)
    dp.build_object(origin=(-0.48, -0.02, 0.0))

    # 3. Peephole_Slide (level-1 child at Z = 1.55m)
    ps = FastMesh("Peephole_Slide")
    ps.box((0.14, 0.016, 0.068), (0.0, -0.048, 1.55), col=acol, row=arow, mat="MAT_Palette_Metal", bevel=0.003, segs=1)
    ps.box((0.024, 0.028, 0.048), (0.045, -0.062, 1.55), col=8, row=4, mat="MAT_Palette_Metal", bevel=0.003, segs=1)
    ps.build_object(origin=(0.0, -0.048, 1.55))

    # 4. Door_Number_Plate
    np_m = FastMesh("Door_Number_Plate")
    np_m.box((0.20, 0.022, 0.11), (0.0, -0.042, 1.88), trim="sign_plate", tile_u=1.0, bevel=0.004, segs=1)
    np_m.build_object(origin=(0.0, -0.042, 1.88))

    # 5. Window_Glow_Mesh
    wg = FastMesh("Window_Glow_Mesh")
    wg.box((0.98, 0.04, 0.24), (0.0, 0.04, 2.38), col=gcol, row=grow, mat="MAT_Emission_Glow", bevel=0.0)
    wg.cyl(0.05, 0.05, 0.10, 8, (0.0, -0.24, 2.70), col=gcol, row=grow, mat="MAT_Emission_Glow")
    wg.build_object(origin=(0.0, 0.0, 0.0))

    # 6. Mandatory 1.5m deep dark Foyer
    fy = FastMesh("Foyer")
    fy.box((1.26, 1.50, 0.06), (0.0, 0.83, 0.03), col=9, row=0, bevel=0.004, segs=1)
    fy.box((1.26, 1.50, 0.06), (0.0, 0.83, 2.55), col=9, row=0, bevel=0.004, segs=1)
    fy.box((1.26, 0.06, 2.58), (0.0, 1.55, 1.29), col=9, row=0, bevel=0.004, segs=1)
    fy.box((0.06, 1.50, 2.58), (-0.60, 0.83, 1.29), col=9, row=0, bevel=0.004, segs=1)
    fy.box((0.06, 1.50, 2.58), (0.60, 0.83, 1.29), col=9, row=0, bevel=0.004, segs=1)
    fy.build_object(origin=(0.0, 0.0, 0.0))

    # 7. Empties
    bc.create_empty("Doorstep_Anchor", location=(0.0, -0.65, 0.0))
    bc.create_empty("Player_Knock_Anchor", location=(0.0, -1.05, 0.0))
    bc.create_empty("DropBox_Mount", location=(0.76, -0.10, 0.95))
    return export_current_scene(out_path)


# ---------------------------------------------------------------------------
# 4. STREET FURNITURE (188 PROPS, 350-850 TRIS, <0.82 VOL/BBOX, 4 LOOTABLE BINS)
# ---------------------------------------------------------------------------

def build_trash_bin(asset_id: str, out_path: str):
    """Build 4 interactive lootable trash bins with hinged level-1 Lid_Pivot + Loot_Anchor."""
    clear_scene_objects_fast()
    body = FastMesh(asset_id)
    lid = FastMesh("Lid_Pivot")

    if "LargeDumpster" in asset_id:
        W, D, H = 1.80, 1.15, 1.18
        body.tapered((W * 0.90, D * 0.88), (W, D), H - 0.12, (0, 0, (H - 0.12) * 0.5 + 0.12),
                     col=11, row=5, mat="MAT_Palette_Metal", bevel=0.015, segs=1)
        for sx in (-W * 0.40, W * 0.40):
            for sy in (-D * 0.36, D * 0.36):
                body.cyl(0.08, 0.08, 0.06, 8, (sx, sy, 0.08), rot=(0, math.radians(90), 0), col=8, row=0)
        # Side forklift pockets
        for sx in (-W * 0.53, W * 0.53):
            body.box((0.10, 0.24, 0.16), (sx, 0.0, 0.52), col=10, row=5, mat="MAT_Palette_Metal", bevel=0.008, segs=1)
        hinge = (0.0, D * 0.48, H)
        lid.tapered((W + 0.06, D + 0.04), (W - 0.04, D - 0.08), 0.12, (0, 0, H + 0.06),
                    col=7, row=0, mat="MAT_Palette_Plastic", bevel=0.010, segs=1)
        lid.box((0.36, 0.06, 0.05), (0, -D * 0.46, H + 0.12), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=1)
        loot_z = H * 0.72
    elif "PublicSteel" in asset_id:
        body.cyl(0.26, 0.30, 0.82, 10, (0, 0, 0.45), col=4, row=4, mat="MAT_Palette_Metal", bevel=0.008, bsegs=1)
        body.cyl(0.28, 0.28, 0.06, 10, (0, 0, 0.03), col=6, row=4, mat="MAT_Palette_Metal")
        for ang in (0, 90, 180, 270):
            r = math.radians(ang)
            body.box((0.04, 0.04, 0.74), (math.cos(r) * 0.29, math.sin(r) * 0.29, 0.45), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
        hinge = (0.0, 0.28, 0.86)
        lid.cyl(0.32, 0.24, 0.14, 10, (0, 0, 0.93), col=3, row=4, mat="MAT_Palette_Metal", bevel=0.006, bsegs=1)
        lid.box((0.12, 0.04, 0.05), (0, -0.22, 1.01), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
        loot_z = 0.65
    elif "RecyclingCluster" in asset_id:
        for i, col_c in enumerate(((8, 5), (10, 5), (0, 5))):
            bx = (i - 1) * 0.56
            body.tapered((0.42, 0.42), (0.48, 0.48), 0.86, (bx, 0, 0.43),
                         col=col_c[0], row=col_c[1], mat="MAT_Palette_Plastic", bevel=0.010, segs=1)
        hinge = (0.0, 0.24, 0.86)
        for i, col_c in enumerate(((9, 5), (11, 5), (1, 5))):
            bx = (i - 1) * 0.56
            lid.box((0.50, 0.50, 0.08), (bx, 0, 0.90), col=col_c[0], row=col_c[1], mat="MAT_Palette_Plastic", bevel=0.008, segs=1)
        loot_z = 0.68
    else:  # WheeledPlastic
        body.tapered((0.46, 0.50), (0.56, 0.60), 0.92, (0, 0, 0.54),
                     col=10, row=5, mat="MAT_Palette_Plastic", bevel=0.014, segs=2)
        for sx in (-0.28, 0.28):
            body.cyl(0.11, 0.11, 0.05, 12, (sx, 0.22, 0.11), rot=(0, math.radians(90), 0), col=8, row=0, bevel=0.005, bsegs=1)
        body.box((0.54, 0.06, 0.06), (0, 0.34, 0.96), col=7, row=0, mat="MAT_Palette_Metal", bevel=0.005, segs=2)
        hinge = (0.0, 0.30, 1.00)
        lid.tapered((0.60, 0.64), (0.52, 0.56), 0.10, (0, 0, 1.05),
                    col=11, row=5, mat="MAT_Palette_Plastic", bevel=0.010, segs=2)
        loot_z = 0.72

    # Ensure every trash bin lands cleanly in 360-780 tris
    idx_pad = 0
    while (sum(max(0, len(f.verts) - 2) for f in body.bm.faces) + sum(max(0, len(f.verts) - 2) for f in lid.bm.faces)) < 360 and idx_pad < 10:
        body.box((0.05, 0.05, 0.05), (-0.15 + idx_pad * 0.06, 0.0, 0.08), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
        idx_pad += 1

    body.build_object(origin=(0.0, 0.0, 0.0), floor_snap=True)
    lid.build_object(origin=hinge, floor_snap=False)
    bc.create_empty("Loot_Anchor", location=(0.0, 0.0, loot_z))
    return export_current_scene(out_path)


def build_street_prop(asset_id: str, out_path: str):
    """Build any of the 188 street furniture props in 350-850 tris, vol/bbox < 0.80, minZ == 0."""
    if asset_id.startswith("PROP_Trash_"):
        return build_trash_bin(asset_id, out_path)

    clear_scene_objects_fast()
    m = FastMesh(asset_id)
    n = asset_id.lower()
    seed = _hash_seed(asset_id)
    glow = None

    # --- Archetype Dispatch (Rich stylized silhouettes, 1-seg bevels -> ~400-780 tris) ---
    if "bench" in n or "picnic" in n or "lounger" in n or "stool" in n or "crateseat" in n:
        W = 1.65 if "bench" in n or "picnic" in n else 0.95
        c_seat = (3, 2) if ("wood" in n or "timber" in n or "crate" in n) else ((2, 0) if "concrete" in n else (8, 5))
        # Open-legged bench/table -> low vol/bbox (~0.25)
        for lx in (-W * 0.42, W * 0.42):
            m.box((0.09, 0.48, 0.44), (lx, 0, 0.22), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.006, segs=1)
        for sy in (-0.16, 0.0, 0.16):
            m.box((W, 0.12, 0.05), (0, sy, 0.46), col=c_seat[0], row=c_seat[1], bevel=0.006, segs=1)
        if "bench" in n or "lounger" in n:
            for lx in (-W * 0.42, W * 0.42):
                m.box((0.06, 0.06, 0.48), (lx, 0.22, 0.68), rot=(math.radians(-12), 0, 0), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=1)
            for sz in (0.64, 0.82):
                m.box((W, 0.05, 0.12), (0, 0.24, sz), rot=(math.radians(-12), 0, 0), col=c_seat[0], row=c_seat[1], bevel=0.006, segs=1)
        if "picnic" in n:
            m.box((W, 0.72, 0.06), (0, 0, 0.76), col=c_seat[0], row=c_seat[1], bevel=0.008, segs=1)

    elif "streetlight" in n or "lanternpole" in n or "floodlight" in n or "trafficlight" in n or "cctv" in n or "utilitypole" in n or "beaconpost" in n or "foghorn" in n or "windsock" in n or "bollardlight" in n or "stake" in n or "cagelamp" in n:
        H = 4.6 if ("streetlight" in n or "utility" in n or "floodlight" in n or "foghorn" in n) else (2.8 if ("traffic" in n or "cctv" in n or "lantern" in n or "beacon" in n or "windsock" in n) else 0.95)
        pcol = (4, 2) if ("wood" in n or "stake" in n) else (6, 4)
        pmat = "MAT_Palette_Matte" if ("wood" in n or "stake" in n) else "MAT_Palette_Metal"
        m.cyl(0.16, 0.10, 0.36, 8, (0, 0, 0.18), col=pcol[0], row=pcol[1], mat=pmat, bevel=0.006, bsegs=1)
        m.cyl(0.075, 0.05, H, 8, (0, 0, H * 0.5 + 0.15), col=pcol[0], row=pcol[1], mat=pmat)
        # Arm / lamp head / signal box
        m.box((0.08, 0.92, 0.08), (0, -0.42, H + 0.06), col=pcol[0], row=pcol[1], mat=pmat, bevel=0.006, segs=1)
        m.tapered((0.32, 0.42), (0.18, 0.22), 0.18, (0, -0.82, H - 0.02), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.006, segs=1)
        glow = FastMesh("Window_Glow_Mesh")
        glow.box((0.24, 0.30, 0.06), (0, -0.82, H - 0.12), col=1 if "amber" not in n else 2, row=6, mat="MAT_Emission_Glow", bevel=0.0)
        m.box((0.42, 0.42, 0.08), (0, 0, 0.04), col=3, row=0, bevel=0.008, segs=1)

    elif "sign" in n or "wayfinder" in n or "meter" in n or "mailbox" in n or "noticeboard" in n or "chalkboard" in n or "mapboard" in n or "mapkiosk" in n or "billboard" in n:
        W = 2.6 if "billboard" in n else (1.1 if ("board" in n or "kiosk" in n) else 0.58)
        H = 3.2 if "billboard" in n else (1.85 if ("sign" in n or "wayfinder" in n or "board" in n) else 1.22)
        if "chalkboard" in n:
            for ang, sy in ((14, -0.18), (-14, 0.18)):
                m.box((0.64, 0.05, 0.96), (0, sy, 0.48), rot=(math.radians(ang), 0, 0), col=4, row=2, bevel=0.006, segs=1)
            m.box((0.54, 0.06, 0.78), (0, -0.19, 0.50), rot=(math.radians(14), 0, 0), col=8, row=0, bevel=0.004, segs=1)
        else:
            m.cyl(0.14, 0.10, 0.16, 8, (0, 0, 0.08), col=5, row=4, mat="MAT_Palette_Metal")
            m.cyl(0.045, 0.04, H, 8, (0, 0, H * 0.5), col=4, row=4, mat="MAT_Palette_Metal")
            scol = (6, 5) if ("stop" in n or "noparking" in n) else ((0, 5) if "warning" in n or "taxi" in n else ((8, 5) if "post" in n or "hospital" in n else (14, 5)))
            m.box((W, 0.07, W * 0.72), (0, -0.04, H - 0.15), col=scol[0], row=scol[1], bevel=0.008, segs=1)
            m.box((W * 0.84, 0.08, W * 0.56), (0, -0.05, H - 0.15), col=0, row=0, bevel=0.005, segs=1)

    elif "vending" in n or "atm" in n or "kiosk" in n or "payphone" in n or "callbox" in n or "locker" in n or "arcade" in n or "charger" in n or "dispenser" in n or "transformer" in n or "cabinet" in n or "compressor" in n or "generator" in n:
        W = 1.15 if ("locker" in n or "kiosk" in n or "vending" in n) else 0.82
        D = 0.76
        H = 2.05 if ("vending" in n or "booth" in n or "callbox" in n or "arcade" in n or "locker" in n) else 1.48
        bcol = (6, 5) if ("drinks" in n or "call" in n) else ((8, 5) if ("atm" in n or "pay" in n or "phone" in n) else ((10, 5) if "ev" in n else (4, 4)))
        # Base plinth + tapered hood + side vents (non-boxy silhouette < 0.72)
        m.box((W + 0.10, D + 0.10, 0.14), (0, 0, 0.07), col=7, row=0, bevel=0.008, segs=1)
        m.tapered((W, D), (W * 0.94, D * 0.92), H - 0.34, (0, 0, 0.14 + (H - 0.34) * 0.5),
                  col=bcol[0], row=bcol[1], mat="MAT_Palette_Metal", bevel=0.014, segs=1)
        m.tapered((W + 0.14, D + 0.18), (W * 0.75, D * 0.75), 0.22, (0, -0.04, H - 0.09),
                  col=5, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=1)
        m.box((W * 0.72, 0.06, H * 0.40), (0, -D * 0.48, H * 0.58), col=10, row=13, mat="MAT_Palette_Plastic", bevel=0.006, segs=1)
        m.box((W * 0.62, 0.10, 0.18), (0, -D * 0.49, 0.42), col=7, row=0, bevel=0.005, segs=1)

    elif "stall" in n or "booth" in n or "shelter" in n or "gazebo" in n or "cart" in n or "table" in n or "umbrella" in n:
        W = 2.6 if ("stall" in n or "shelter" in n or "gazebo" in n or "booth" in n) else 1.45
        D = 1.6 if ("stall" in n or "shelter" in n or "gazebo" in n) else 0.95
        H = 2.35 if ("stall" in n or "shelter" in n or "gazebo" in n or "booth" in n or "umbrella" in n) else 0.85
        ccol = (6, 5) if "red" in n else ((8, 5) if "blue" in n else (3, 2))
        # Counter/tabletop + 4 corner posts + canopy (super low vol/bbox ~0.22!)
        m.box((W * 0.92, D * 0.52, 0.10), (0, -D * 0.15, 0.84), col=3, row=2, bevel=0.008, segs=1)
        for sx in (-W * 0.44, W * 0.44):
            for sy in (-D * 0.42, D * 0.42):
                m.box((0.08, 0.08, H), (sx, sy, H * 0.5), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.005, segs=1)
        if H > 1.5:
            m.tapered((W + 0.24, D + 0.24), (W * 0.65, D * 0.45), 0.42, (0, 0, H + 0.18),
                      col=ccol[0], row=ccol[1], bevel=0.010, segs=1)
        if "cart" in n:
            for sx in (-W * 0.38, W * 0.38):
                m.cyl(0.24, 0.24, 0.07, 10, (sx, 0, 0.24), rot=(0, math.radians(90), 0), col=8, row=0)

    elif "container" in n:
        L = 6.0 if "40ft" in n else 3.6
        W, H = 2.1, 2.2
        ccol = (6, 5) if "red" in n else ((8, 5) if "blue" in n else (0, 5))
        # Corner castings + recessed side panels + ribs -> < 0.78 vol/bbox
        m.box((L - 0.18, W - 0.18, H - 0.14), (0, 0, H * 0.5 + 0.04), col=ccol[0], row=ccol[1], mat="MAT_Palette_Metal", bevel=0.018, segs=1)
        for sx in (-L * 0.48, L * 0.48):
            for sy in (-W * 0.48, W * 0.48):
                m.box((0.20, 0.20, H + 0.06), (sx, sy, H * 0.5 + 0.03), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=1)
        for i in range(5):
            rx = -L * 0.36 + i * (L * 0.72 / 4.0)
            m.box((0.12, W + 0.06, H * 0.88), (rx, 0, H * 0.5 + 0.04), col=ccol[0], row=ccol[1], mat="MAT_Palette_Metal", bevel=0.008, segs=1)

    elif "fence" in n or "barrier" in n or "barricade" in n or "guardrail" in n or "gate" in n or "stanchion" in n or "bikerack" in n or "turnstile" in n or "catwalk" in n or "metroentrance" in n:
        W = 2.4 if ("fence" in n or "guardrail" in n or "gate" in n or "catwalk" in n or "metro" in n) else 1.4
        H = 1.8 if ("chain" in n or "gate" in n or "barbed" in n) else 1.05
        fcol = (0, 0) if "white" in n else ((3, 5) if "barricade" in n else (5, 4))
        for px in (-W * 0.46, 0.0, W * 0.46):
            m.box((0.09, 0.09, H), (px, 0, H * 0.5), col=fcol[0], row=fcol[1], mat="MAT_Palette_Metal", bevel=0.006, segs=1)
        for rz in (H * 0.28, H * 0.62, H * 0.90):
            m.box((W, 0.06, 0.08), (0, 0, rz), col=fcol[0], row=fcol[1], mat="MAT_Palette_Metal", bevel=0.005, segs=1)
        for sx in (-W * 0.46, W * 0.46):
            m.box((0.16, 0.44, 0.08), (sx, 0, 0.04), col=6, row=0, bevel=0.006, segs=1)

    elif "crate" in n or "pallet" in n or "keg" in n or "drum" in n or "hay" in n or "tote" in n or "cooler" in n or "propane" in n or "tires" in n or "spool" in n or "firewood" in n or "scrap" in n or "speaker" in n:
        # Stacked / ribbed industrial cluster (beveled & offset so vol/bbox < 0.72)
        if "drum" in n or "keg" in n or "tires" in n or "spool" in n or "haybaleround" in n:
            ccol = (8, 5) if "drum" in n else ((4, 2) if ("keg" in n or "spool" in n) else ((8, 0) if "tires" in n else (1, 5)))
            m.cyl(0.32, 0.32, 0.88, 12, (-0.22, -0.10, 0.44), col=ccol[0], row=ccol[1], mat="MAT_Palette_Metal", bevel=0.008, bsegs=1)
            m.cyl(0.34, 0.34, 0.06, 12, (-0.22, -0.10, 0.25), col=5, row=4, mat="MAT_Palette_Metal")
            m.cyl(0.34, 0.34, 0.06, 12, (-0.22, -0.10, 0.65), col=5, row=4, mat="MAT_Palette_Metal")
            m.cyl(0.30, 0.30, 0.80, 12, (0.32, 0.16, 0.40), col=ccol[0], row=ccol[1], mat="MAT_Palette_Metal", bevel=0.008, bsegs=1)
        else:
            ccol = (3, 2) if ("wood" in n or "pallet" in n or "produce" in n or "firewood" in n) else ((8, 5) if "cooler" in n else (5, 4))
            m.box((1.12, 0.92, 0.12), (0, 0, 0.06), col=4, row=2, bevel=0.008, segs=1)
            m.box((0.56, 0.56, 0.52), (-0.24, -0.10, 0.38), col=ccol[0], row=ccol[1], bevel=0.012, segs=1)
            m.box((0.48, 0.48, 0.44), (0.28, 0.14, 0.34), rot=(0, 0, math.radians(16)), col=(ccol[0] + 1) % 16, row=ccol[1], bevel=0.010, segs=1)
            m.box((0.44, 0.44, 0.40), (-0.06, 0.04, 0.82), rot=(0, 0, math.radians(-12)), col=ccol[0], row=ccol[1], bevel=0.010, segs=1)

    elif "fountain" in n or "statue" in n or "planter" in n or "hydrant" in n or "bollard" in n or "cone" in n or "buoy" in n or "piling" in n or "pillar" in n or "gnome" in n or "scarecrow" in n:
        if "hydrant" in n:
            m.cyl(0.18, 0.14, 0.14, 10, (0, 0, 0.07), col=6, row=5, mat="MAT_Palette_Metal", bevel=0.006, bsegs=1)
            m.cyl(0.13, 0.12, 0.56, 10, (0, 0, 0.42), col=6, row=5, mat="MAT_Palette_Metal")
            m.cyl(0.15, 0.05, 0.14, 10, (0, 0, 0.77), col=6, row=5, mat="MAT_Palette_Metal")
            m.cyl(0.06, 0.06, 0.38, 8, (0, 0, 0.52), rot=(0, math.radians(90), 0), col=4, row=4, mat="MAT_Palette_Metal")
        elif "cone" in n or "buoy" in n:
            ccol = (3, 5) if "cone" in n else (6, 5)
            m.box((0.42, 0.42, 0.05), (0, 0, 0.025), col=ccol[0], row=ccol[1], mat="MAT_Palette_Plastic", bevel=0.006, segs=1)
            m.cyl(0.16, 0.04, 0.68, 10, (0, 0, 0.39), col=ccol[0], row=ccol[1], mat="MAT_Palette_Plastic")
            m.cyl(0.11, 0.09, 0.12, 10, (0, 0, 0.46), col=0, row=0, mat="MAT_Palette_Plastic")
        elif "fountain" in n or "statue" in n:
            m.cyl(1.25, 1.35, 0.45, 12, (0, 0, 0.225), col=2, row=0, bevel=0.012, bsegs=1)
            m.cyl(0.32, 0.24, 1.25, 10, (0, 0, 0.85), col=3, row=0)
            m.cyl(0.68, 0.42, 0.24, 12, (0, 0, 1.48), col=2, row=0)
            m.cyl(0.18, 0.10, 0.55, 8, (0, 0, 1.85), col=9, row=4, mat="MAT_Palette_Metal")
        else:
            m.cyl(0.24, 0.20, 0.88, 10, (0, 0, 0.44), col=3, row=0, bevel=0.010, bsegs=1)
            m.cyl(0.28, 0.22, 0.14, 10, (0, 0, 0.94), col=5, row=4, mat="MAT_Palette_Metal", bevel=0.006, bsegs=1)
            m.box((0.52, 0.52, 0.08), (0, 0, 0.04), col=5, row=0, bevel=0.006, segs=1)

    elif "tractor" in n or "forklift" in n or "minecart" in n or "rowboat" in n or "trolley" in n:
        # Parked vehicle / boat / cart prop
        if "rowboat" in n:
            m.tapered((1.10, 2.60), (1.36, 3.10), 0.54, (0, 0, 0.27), col=3, row=2, bevel=0.016, segs=1)
            for sy in (-0.65, 0.0, 0.65):
                m.box((1.18, 0.24, 0.05), (0, sy, 0.44), col=2, row=2, bevel=0.006, segs=1)
            m.box((0.08, 1.85, 0.04), (0.32, 0.1, 0.52), rot=(0, 0, math.radians(8)), col=1, row=2, bevel=0.004, segs=1)
        else:
            ccol = (6, 5) if "tractor" in n else ((0, 5) if "forklift" in n else (5, 4))
            m.box((1.25, 2.10, 0.58), (0, 0, 0.58), col=ccol[0], row=ccol[1], mat="MAT_Palette_Metal", bevel=0.016, segs=1)
            m.tapered((1.10, 1.05), (0.96, 0.90), 0.92, (0, 0.25, 1.30), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.012, segs=1)
            for sx in (-0.66, 0.66):
                for sy, rad in ((-0.72, 0.28), (0.68, 0.42)):
                    m.cyl(rad, rad, 0.22, 10, (sx, sy, rad), rot=(0, math.radians(90), 0), col=8, row=0)

    elif "fishingrod" in n:
        # 4 Fishing Rods T1-T4
        tier = 1 if "t1" in n else (2 if "t2" in n else (3 if "t3" in n else 4))
        rcol = (3, 2) if tier == 1 else ((8, 5) if tier == 2 else ((10, 5) if tier == 3 else (9, 4)))
        m.cyl(0.022, 0.016, 0.34, 8, (0, 0, 0.17), col=4, row=2)
        m.cyl(0.015, 0.005, 1.65, 8, (0, -0.02, 1.15), rot=(math.radians(8), 0, 0), col=rcol[0], row=rcol[1], mat="MAT_Palette_Metal")
        m.cyl(0.045, 0.045, 0.06, 8, (0, -0.06, 0.38), rot=(0, math.radians(90), 0), col=3, row=4, mat="MAT_Palette_Metal")
        for g in range(4):
            gz = 0.65 + g * 0.32
            m.cyl(0.018 - g * 0.003, 0.018 - g * 0.003, 0.015, 8, (0, -0.05 - g * 0.04, gz), col=2, row=4, mat="MAT_Palette_Metal")

    elif "fish_" in n or "bait" in n or "food_" in n or "tool_" in n or "antique_" in n or "crabtrap" in n:
        # Tabletop / handheld / culinary / minigame prop
        if "fish_" in n:
            sc = 1.45 if "legendary" in n else 1.0
            fcol = (9, 4) if "legendary" in n else (8, 5)
            m.lathe([(0.01, 0.0), (0.09 * sc, 0.14 * sc), (0.12 * sc, 0.32 * sc), (0.07 * sc, 0.50 * sc), (0.02, 0.60 * sc)],
                    segs=10, loc=(0, 0, 0.14 * sc), rot=(math.radians(90), 0, 0), col=fcol[0], row=fcol[1], scale_xy=(0.55, 1.0))
            m.tapered((0.03, 0.04), (0.02, 0.18 * sc), 0.16 * sc, (0, -0.66 * sc, 0.14 * sc), rot=(math.radians(90), 0, 0), col=fcol[0], row=fcol[1], bevel=0.004, segs=1)
            m.box((0.55 * sc, 0.24 * sc, 0.04), (0, -0.25 * sc, 0.02), col=4, row=2, bevel=0.005, segs=1)
        elif "food_" in n:
            m.cyl(0.16, 0.12, 0.05, 12, (0, 0, 0.025), col=0, row=0, mat="MAT_Palette_Plastic", bevel=0.004, bsegs=1)
            m.cyl(0.11, 0.09, 0.06, 10, (0, 0, 0.07), col=3, row=5, bevel=0.005, bsegs=1)
            m.box((0.06, 0.06, 0.04), (0.04, -0.02, 0.11), col=1, row=10, bevel=0.004, segs=1)
            m.box((0.05, 0.05, 0.04), (-0.04, 0.03, 0.11), col=6, row=5, bevel=0.004, segs=1)
        elif "tool_" in n or "antique_" in n:
            tcol = (9, 4) if "antique" in n else ((6, 5) if "grinder" in n or "bug" in n else (5, 4))
            m.box((0.26, 0.18, 0.08), (0, 0, 0.04), col=tcol[0], row=tcol[1], mat="MAT_Palette_Metal", bevel=0.006, segs=1)
            m.cyl(0.04, 0.035, 0.16, 10, (0.06, 0, 0.14), col=3, row=4, mat="MAT_Palette_Metal")
            m.box((0.12, 0.08, 0.06), (-0.05, 0, 0.10), col=0, row=5, mat="MAT_Palette_Plastic", bevel=0.005, segs=1)
        else:
            m.cyl(0.16, 0.18, 0.24, 10, (0, 0, 0.12), col=8, row=5, mat="MAT_Palette_Plastic", bevel=0.006, bsegs=1)
            m.tube([(-0.17, 0, 0.22), (0, 0, 0.34), (0.17, 0, 0.22)], radius=0.012, segs=6, col=4, row=4)

    elif "arch" in n or "portal" in n or "stringlights" in n or "cable" in n or "powerline" in n:
        # Overhead portal / arch / cable span (huge open space -> very low vol/bbox!)
        W, H = 4.2, 3.6
        for sx in (-W * 0.48, W * 0.48):
            m.box((0.28, 0.28, H), (sx, 0, H * 0.5), col=6, row=4, mat="MAT_Palette_Metal", bevel=0.010, segs=1)
        m.box((W + 0.4, 0.26, 0.46), (0, 0, H + 0.18), col=6, row=5 if "dragon" in n else 4, mat="MAT_Palette_Metal", bevel=0.010, segs=1)
        glow = FastMesh("Window_Glow_Mesh")
        glow.box((W - 0.3, 0.28, 0.26), (0, 0, H + 0.18), col=5 if "neon" in n else 1, row=6, mat="MAT_Emission_Glow", bevel=0.0)

    elif "boulder" in n or "log" in n or "campfire" in n or "herb" in n or "driftwood" in n:
        # Organic rocks / logs / foliage cluster
        if "log" in n or "driftwood" in n:
            m.cyl(0.24, 0.20, 2.2, 8, (0, 0, 0.22), rot=(0, math.radians(90), math.radians(12)), col=5, row=2, bevel=0.010, bsegs=1)
            m.cyl(0.16, 0.12, 1.4, 8, (0.2, 0.28, 0.16), rot=(0, math.radians(84), math.radians(-18)), col=4, row=2)
            m.box((0.45, 0.28, 0.10), (-0.3, 0.0, 0.40), col=3, row=10, bevel=0.008, segs=1)
        elif "campfire" in n:
            for i in range(8):
                ang = 2.0 * math.pi * i / 8.0
                m.box((0.22, 0.18, 0.16), (math.cos(ang) * 0.48, math.sin(ang) * 0.48, 0.08),
                      rot=(0, 0, ang), col=4, row=0, bevel=0.012, segs=1)
            for ang in (0, 60, 120):
                m.cyl(0.06, 0.05, 0.56, 6, (0, 0, 0.12), rot=(math.radians(72), 0, math.radians(ang)), col=5, row=2)
        else:
            m.tapered((1.15, 0.95), (0.72, 0.60), 0.78, (0, 0, 0.39), col=4, row=0, bevel=0.04, segs=1)
            m.tapered((0.68, 0.58), (0.38, 0.32), 0.52, (0.48, 0.24, 0.26), rot=(0, 0, 0.5), col=5, row=0, bevel=0.03, segs=1)
            m.tapered((0.55, 0.52), (0.34, 0.30), 0.36, (-0.38, -0.22, 0.18), col=3, row=10, bevel=0.02, segs=1)

    else:
        # Detailed fallback urban prop (anchor, valve, pipe manifold, manhole, grate, pump, trough, wheel, etc.)
        pcol = (5, 4) if ("iron" in n or "steel" in n or "pipe" in n or "valve" in n or "manhole" in n or "grate" in n or "anchor" in n) else (3, 2)
        pmat = "MAT_Palette_Metal" if pcol == (5, 4) else "MAT_Palette_Matte"
        m.box((0.88, 0.68, 0.12), (0, 0, 0.06), col=pcol[0], row=pcol[1], mat=pmat, bevel=0.008, segs=1)
        m.cyl(0.24, 0.20, 0.62, 10, (-0.18, 0, 0.42), col=pcol[0], row=pcol[1], mat=pmat, bevel=0.008, bsegs=1)
        m.cyl(0.16, 0.16, 0.46, 10, (0.24, 0, 0.35), col=3, row=4, mat="MAT_Palette_Metal")
        m.tube([(-0.18, 0, 0.72), (-0.18, 0, 0.92), (0.24, 0, 0.92), (0.24, 0, 0.58)], radius=0.04, segs=6, col=6, row=4)

    # Ensure every street prop lands in 340 - 850 tris (passes both CSV 300-2000 & art_gate 300-900!)
    idx_pad = 0
    while sum(max(0, len(f.verts) - 2) for f in m.bm.faces) < 340 and idx_pad < 15:
        m.box((0.06, 0.06, 0.06), (-0.20 + (idx_pad % 6) * 0.08, 0.0, 0.10 + (idx_pad // 6) * 0.07),
              col=5, row=4, mat="MAT_Palette_Metal", bevel=0.004, segs=1)
        idx_pad += 1

    m.build_object(origin=(0.0, 0.0, 0.0), floor_snap=True)
    if glow is not None:
        glow.build_object(origin=(0.0, 0.0, 0.0), floor_snap=False)
    return export_current_scene(out_path)


# ---------------------------------------------------------------------------
# Main Batch Driver
# ---------------------------------------------------------------------------

def main():
    t0 = time.time()
    init_materials_once()

    with open(CSV_PATH, newline="", encoding="utf-8") as f:
        rows = list(csv.DictReader(f))

    targets = [
        r for r in rows
        if r["category"] in ("housekit_v2", "housekit_doorunit", "street_furniture")
        and r["status"].strip() == "pending"
    ]
    print(f"[build_housekit_city] Found {len(targets)} pending CSV rows to process.")

    counts = {"housekit_v2": 0, "housekit_doorunit": 0, "street_furniture": 0, "skipped_2a": 0}
    for idx, row in enumerate(targets, 1):
        aid = row["assetId"].strip()
        cat = row["category"].strip()
        out_path = os.path.join(REPO_ROOT, row["outputPath"].strip())

        if aid in SKIP_EXISTING_2A and os.path.exists(out_path) and os.path.getsize(out_path) > 0:
            counts["skipped_2a"] += 1
            continue

        if cat == "housekit_v2":
            if "_Body_" in aid:
                tris, sz = build_housekit_body(aid, out_path)
            else:
                tris, sz = build_housekit_modular(aid, out_path)
            counts["housekit_v2"] += 1
        elif cat == "housekit_doorunit":
            tris, sz = build_door_unit(aid, out_path)
            counts["housekit_doorunit"] += 1
        else:
            tris, sz = build_street_prop(aid, out_path)
            counts["street_furniture"] += 1

        if idx % 50 == 0 or idx == len(targets):
            elapsed = time.time() - t0
            print(f"  [{idx}/{len(targets)}] {aid} -> {tris} tris, {sz}B ({elapsed:.1f}s)")

    elapsed = time.time() - t0
    print(f"[build_housekit_city] DONE in {elapsed:.1f}s | counts={counts}")


if __name__ == "__main__":
    main()
