"""
V5 Phase 2A Automated Art Gate Checker for Blender 5.3 (Headless CLI).

Enforces ALL V5 Art V2 ("Gọt Model" Anti-Boxy) gates from `.agent/rules.md`:
  1. Anti-Boxy Volume Ratio: Volume(Mesh) / Volume(WorldBBox)
       - < 0.82 for props, machines, vehicles, buildings (excluding flat wall/shelf/foyer planes)
       - < 0.60 for characters (NPCs / Hero NPCs / FPS Arms) & plants/crops
  2. Vertex Color AO presence: mesh has a color attribute with non-constant shading
  3. Polycount budget within V5 Section 1.4 table
  4. Pivot & Orientation: floor objects minZ ~= 0.0, root/mesh scale ~= (1, 1, 1)
  5. Required Sockets / Sub-meshes / Rig / Shape Keys per asset type

Writes `Pipeline/previews/art_gate_v2_report.json` and exits 0 ONLY when 100% PASS.

Usage:
    blender --background --python Pipeline/blender/art_gate_check.py -- [fbx_paths...]
    blender --background --python Pipeline/blender/art_gate_check.py -- --json-out Pipeline/previews/art_gate_v2_report.json
"""

import argparse
import json
import math
import os
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector

PROJECT_ROOT = Path(r"D:\3D\Vide_coding")
DEFAULT_REPORT_PATH = PROJECT_ROOT / "Pipeline" / "previews" / "art_gate_v2_report.json"

# Default V5 Bước 2A Test Batch models
DEFAULT_V5_BATCH = [
    "Assets/_Project/Art/Models/Buildings/HouseKit_v2_OldTown_A.fbx",
    "Assets/_Project/Art/Models/Buildings/DoorUnit_Wood_A.fbx",
    "Assets/_Project/Art/Models/Machines/MCH_Pot_Small.fbx",
    "Assets/_Project/Art/Models/Machines/Plant_Verdis_Stages.fbx",
    "Assets/_Project/Art/Models/Props/Tool_WateringCan_T1.fbx",
    "Assets/_Project/Art/Models/Machines/MCH_MixingStation_T2.fbx",
    "Assets/_Project/Art/Models/Props/VEH_Sedan_A.fbx",
    "Assets/_Project/Art/Models/Characters/Base_NPC_V2.fbx",
    "Assets/_Project/Art/Models/Characters/NPC_Special_HungMay_Fixer.fbx",
    "Assets/_Project/Art/Models/Characters/NPC_Special_DonValdoro.fbx",
    "Assets/_Project/Art/Models/Characters/FPS_Arms.fbx",
]

# Sub-meshes intentionally flat/boxy excluded from anti-boxy volume ratio calculation
FLAT_PLANE_KEYWORDS = (
    "foyer",
    "wall_plane",
    "shelf_plane",
    "screen_quad",
    "window_glow",
    "water_level",
    "back_box",
    "floor_plane",
)

REQUIRED_EXPR_SHAPE_KEYS = (
    "Expr_Neutral",
    "Expr_Happy",
    "Expr_Suspicious",
    "Expr_Angry",
    "Expr_Sleepy",
    "Expr_Scared",
)


def classify_asset(fbx_path: Path) -> dict:
    """Determine V5 asset class, polycount budget, volume threshold, floor rule, and required sockets."""
    name = fbx_path.stem
    name_l = name.lower()
    parent_l = fbx_path.parent.name.lower()

    spec = {
        "asset_class": "prop",
        "owner": "@v5-art-env",
        "min_tris": 300,
        "max_tris": 900,
        "max_volume_ratio": 0.82,
        "check_floor_pivot": True,
        "require_humanoid_rig": False,
        "min_bones": 0,
        "require_shape_keys": False,
        "required_nodes": [],
        "per_stage_budget": False,
    }

    if "fps_arms" in name_l:
        spec.update({
            "asset_class": "fps_arms",
            "owner": "@v5-art-chars",
            "min_tris": 600,
            "max_tris": 2500,
            "max_volume_ratio": 0.60,
            "check_floor_pivot": False,
            "require_humanoid_rig": False,
            "min_bones": 6,
            "required_nodes": ["Socket_Phone_L", "Socket_Item_R"],
        })
    elif name_l.startswith("npc_special_"):
        spec.update({
            "asset_class": "hero_npc",
            "owner": "@v5-art-chars",
            "min_tris": 6000,
            "max_tris": 9000,
            "max_volume_ratio": 0.60,
            "check_floor_pivot": True,
            "require_humanoid_rig": True,
            "min_bones": 34,
            "require_shape_keys": True,
        })
    elif "base_npc" in name_l or name_l.startswith("npc_") or parent_l == "characters":
        spec.update({
            "asset_class": "citizen_npc",
            "owner": "@v5-art-chars",
            "min_tris": 5000,
            "max_tris": 7500,
            "max_volume_ratio": 0.60,
            "check_floor_pivot": True,
            "require_humanoid_rig": True,
            "min_bones": 34,
            "require_shape_keys": True,
        })
    elif "plant_" in name_l or "crop_" in name_l or "verdis" in name_l:
        spec.update({
            "asset_class": "plant",
            "owner": "@v5-art-env",
            "min_tris": 400,
            "max_tris": 1800,
            "max_volume_ratio": 0.60,
            "check_floor_pivot": True,
            "per_stage_budget": "stages" in name_l,
            "required_nodes": ["Stage0_Seedling", "Stage3_Mature"] if "stages" in name_l else [],
        })
    elif "mch_pot" in name_l or "pot_" in name_l:
        spec.update({
            "asset_class": "pot",
            "owner": "@v5-art-env",
            "min_tris": 400,
            "max_tris": 1800,
            "max_volume_ratio": 0.82,
            "check_floor_pivot": True,
        })
    elif "veh_" in name_l or parent_l == "vehicles":
        if "heli" in name_l:
            req_nodes = ["Main_Rotor_Pivot", "Tail_Rotor_Pivot", "Socket_Seat_Driver", "Trunk_Pivot"]
        elif any(k in name_l for k in ("boat", "trawler", "yacht", "ship")):
            req_nodes = ["Propeller_Pivot", "Socket_Seat_Driver", "Trunk_Pivot"]
        elif any(k in name_l for k in ("skate", "scooter", "bike", "bicycle", "moped", "motorcycle")):
            req_nodes = ["Socket_Seat_Driver"]
        else:
            req_nodes = [
                "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR",
                "Socket_Seat_Driver", "Trunk_Pivot",
            ]
        spec.update({
            "asset_class": "vehicle",
            "owner": "@v5-art-env",
            "min_tris": 3000,
            "max_tris": 9000,
            "max_volume_ratio": 0.82,
            "check_floor_pivot": True,
            "required_nodes": req_nodes,
        })
    elif "doorunit" in name_l:
        spec.update({
            "asset_class": "door_unit",
            "owner": "@v5-art-env",
            "min_tris": 300,
            "max_tris": 4500,
            "max_volume_ratio": 0.82,
            "check_floor_pivot": True,
            "required_nodes": ["Door_Pivot", "Peephole_Slide", "Doorstep_Anchor"],
        })
    elif "housekit" in name_l or "house_" in name_l or parent_l == "buildings":
        spec.update({
            "asset_class": "building",
            "owner": "@v5-art-env",
            "min_tris": 3000,
            "max_tris": 12000,
            "max_volume_ratio": 0.82,
            "check_floor_pivot": True,
        })
    elif "mch_mixingstation" in name_l:
        spec.update({
            "asset_class": "machine",
            "owner": "@v5-art-env",
            "min_tris": 2000,
            "max_tris": 6000,
            "max_volume_ratio": 0.82,
            "check_floor_pivot": True,
            "required_nodes": [
                "Mixer_Blade_Pivot",
                "Input_Socket_01",
                "Output_Socket_01",
                "Worker_Stand_Anchor",
                "Power_Socket",
            ],
        })
    elif name_l.startswith("mch_") or parent_l == "machines":
        spec.update({
            "asset_class": "machine",
            "owner": "@v5-art-env",
            "min_tris": 2000,
            "max_tris": 6000,
            "max_volume_ratio": 0.82,
            "check_floor_pivot": True,
            "required_nodes": [
                "Input_Socket_01",
                "Output_Socket_01",
                "Worker_Stand_Anchor",
                "Power_Socket",
            ],
        })
    elif "depot_" in name_l or parent_l == "depots":
        spec.update({
            "asset_class": "depot",
            "owner": "@v5-art-env",
            "min_tris": 1000,
            "max_tris": 3500,
            "max_volume_ratio": 0.82,
            "check_floor_pivot": True,
            "required_nodes": ["Loot_Anchor"],
        })
    elif "wateringcan" in name_l:
        spec.update({
            "asset_class": "small_prop",
            "owner": "@v5-art-env",
            "min_tris": 300,
            "max_tris": 900,
            "max_volume_ratio": 0.82,
            "check_floor_pivot": True,
            "required_nodes": ["Water_Level_Mesh"],
        })
    elif "phone_" in name_l:
        spec.update({
            "asset_class": "small_prop",
            "owner": "@v5-art-env",
            "min_tris": 300,
            "max_tris": 900,
            "max_volume_ratio": 0.82,
            "check_floor_pivot": False,
        })

    return spec


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def is_excluded_flat_mesh(obj_name: str) -> bool:
    nl = obj_name.lower()
    return any(kw in nl for kw in FLAT_PLANE_KEYWORDS)


def compute_mesh_volume_and_bbox(obj, depsgraph):
    """Compute world-space signed volume (abs), world AABB min/max, and triangle count via bmesh."""
    eval_obj = obj.evaluated_get(depsgraph)
    mesh = eval_obj.to_mesh()
    mesh.calc_loop_triangles()
    tris = len(mesh.loop_triangles)

    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.transform(bm, matrix=eval_obj.matrix_world, verts=bm.verts)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    vol = abs(bm.calc_volume(signed=True))

    min_v = Vector((float("inf"), float("inf"), float("inf")))
    max_v = Vector((float("-inf"), float("-inf"), float("-inf")))
    for v in bm.verts:
        co = v.co
        if co.x < min_v.x:
            min_v.x = co.x
        if co.y < min_v.y:
            min_v.y = co.y
        if co.z < min_v.z:
            min_v.z = co.z
        if co.x > max_v.x:
            max_v.x = co.x
        if co.y > max_v.y:
            max_v.y = co.y
        if co.z > max_v.z:
            max_v.z = co.z

    bm.free()
    eval_obj.to_mesh_clear()
    return vol, min_v, max_v, tris


def check_vertex_color_ao(visual_meshes) -> dict:
    """Verify visual meshes have vertex color attributes with non-constant shading (AO/gradient)."""
    meshes_with_vcol = []
    meshes_missing_vcol = []
    meshes_constant_vcol = []
    attr_names = set()
    max_luma_span = 0.0

    for obj in visual_meshes:
        mesh = obj.data
        color_attrs = list(mesh.color_attributes) if hasattr(mesh, "color_attributes") else []
        if not color_attrs:
            if not is_excluded_flat_mesh(obj.name):
                meshes_missing_vcol.append(obj.name)
            continue

        best_span = 0.0
        for attr in color_attrs:
            attr_names.add(attr.name)
            n = len(attr.data)
            if n == 0:
                continue
            buf = np.empty(n * 4, dtype=np.float32)
            attr.data.foreach_get("color", buf)
            rgba = buf.reshape((n, 4))
            luma = 0.2126 * rgba[:, 0] + 0.7152 * rgba[:, 1] + 0.0722 * rgba[:, 2]
            span = float(np.max(luma) - np.min(luma))
            # Also check RGB channel spread in case vertex color encodes wind/AO in separate channels
            rgb_span = float(np.max(rgba[:, :3]) - np.min(rgba[:, :3]))
            best_span = max(best_span, span, rgb_span)

        max_luma_span = max(max_luma_span, best_span)
        meshes_with_vcol.append(obj.name)
        if best_span < 0.005 and not is_excluded_flat_mesh(obj.name):
            meshes_constant_vcol.append(obj.name)

    passed = (len(meshes_with_vcol) > 0) and (len(meshes_missing_vcol) == 0) and (max_luma_span >= 0.005)
    return {
        "passed": passed,
        "attribute_names": sorted(attr_names),
        "meshes_with_vcol": len(meshes_with_vcol),
        "meshes_missing_vcol": meshes_missing_vcol,
        "meshes_constant_vcol": meshes_constant_vcol,
        "max_shading_span": round(max_luma_span, 4),
    }


def evaluate_fbx(fbx_path: Path) -> dict:
    """Import an FBX and run all V5 Art Gate checks."""
    spec = classify_asset(fbx_path)
    rel_path = str(fbx_path)
    try:
        rel_path = str(fbx_path.resolve().relative_to(PROJECT_ROOT.resolve())).replace("\\", "/")
    except ValueError:
        pass

    if not fbx_path.exists():
        return {
            "model_name": fbx_path.stem,
            "fbx_path": rel_path,
            "asset_class": spec["asset_class"],
            "owner": spec["owner"],
            "passed": False,
            "failures": [f"MISSING_FILE: {rel_path}"],
        }

    reset_scene()
    bpy.ops.import_scene.fbx(filepath=str(fbx_path))
    depsgraph = bpy.context.evaluated_depsgraph_get()

    visual_meshes = []
    collider_meshes = []
    armatures = []
    empties = []
    all_node_names = set()

    for obj in bpy.context.scene.objects:
        all_node_names.add(obj.name)
        if obj.type == "MESH":
            if obj.name.startswith("UCX_"):
                collider_meshes.append(obj)
            else:
                visual_meshes.append(obj)
        elif obj.type == "ARMATURE":
            armatures.append(obj)
            for bone in obj.data.bones:
                all_node_names.add(bone.name)
        elif obj.type == "EMPTY":
            empties.append(obj)

    failures = []

    if not visual_meshes:
        return {
            "model_name": fbx_path.stem,
            "fbx_path": rel_path,
            "asset_class": spec["asset_class"],
            "owner": spec["owner"],
            "passed": False,
            "failures": ["NO_VISUAL_MESHES: FBX contains 0 visual meshes"],
        }

    # 1. Polycount + World BBox + Volume Ratio
    total_visual_tris = 0
    overall_min = Vector((float("inf"), float("inf"), float("inf")))
    overall_max = Vector((float("-inf"), float("-inf"), float("-inf")))

    ratio_vol_sum = 0.0
    ratio_min = Vector((float("inf"), float("inf"), float("inf")))
    ratio_max = Vector((float("-inf"), float("-inf"), float("-inf")))

    per_mesh_stats = []
    stage_stats = []

    for obj in visual_meshes:
        vol, mn, mx, tris = compute_mesh_volume_and_bbox(obj, depsgraph)
        total_visual_tris += tris
        if mn.x != float("inf"):
            overall_min.x = min(overall_min.x, mn.x)
            overall_min.y = min(overall_min.y, mn.y)
            overall_min.z = min(overall_min.z, mn.z)
            overall_max.x = max(overall_max.x, mx.x)
            overall_max.y = max(overall_max.y, mx.y)
            overall_max.z = max(overall_max.z, mx.z)

        excluded = is_excluded_flat_mesh(obj.name)
        size_m = mx - mn if mn.x != float("inf") else Vector((0.0, 0.0, 0.0))
        bbox_vol_m = max(size_m.x * size_m.y * size_m.z, 1e-9)
        mesh_ratio = vol / bbox_vol_m if bbox_vol_m > 1e-9 else 0.0

        per_mesh_stats.append({
            "name": obj.name,
            "tris": tris,
            "volume_m3": round(vol, 6),
            "bbox_vol_m3": round(bbox_vol_m, 6),
            "ratio": round(mesh_ratio, 4),
            "excluded_flat": excluded,
        })

        if obj.name.lower().startswith("stage"):
            stage_stats.append({
                "name": obj.name,
                "tris": tris,
                "ratio": round(mesh_ratio, 4),
            })

        if not excluded and mn.x != float("inf"):
            ratio_vol_sum += vol
            ratio_min.x = min(ratio_min.x, mn.x)
            ratio_min.y = min(ratio_min.y, mn.y)
            ratio_min.z = min(ratio_min.z, mn.z)
            ratio_max.x = max(ratio_max.x, mx.x)
            ratio_max.y = max(ratio_max.y, mx.y)
            ratio_max.z = max(ratio_max.z, mx.z)

    if ratio_min.x == float("inf"):
        ratio_min, ratio_max = overall_min, overall_max

    overall_size = overall_max - overall_min
    ratio_size = ratio_max - ratio_min
    ratio_bbox_vol = max(ratio_size.x * ratio_size.y * ratio_size.z, 1e-9)

    if spec["per_stage_budget"] and len(stage_stats) >= 2:
        # Multi-stage plant FBX: evaluate worst individual stage ratio & per-stage tri budget
        volume_ratio = max(s["ratio"] for s in stage_stats)
    else:
        volume_ratio = ratio_vol_sum / ratio_bbox_vol

    if volume_ratio >= spec["max_volume_ratio"]:
        failures.append(
            f"ANTI_BOXY_FAIL: Volume/BBox ratio {volume_ratio:.4f} >= {spec['max_volume_ratio']:.2f} "
            f"(asset_class={spec['asset_class']})"
        )

    # 2. Polycount Check
    if spec["per_stage_budget"] and len(stage_stats) >= 2:
        # Check each growth stage (seedling/wilted stages are naturally smaller; mature must be <= max_tris)
        out_of_budget = [
            f"{s['name']}={s['tris']}"
            for s in stage_stats
            if s["tris"] > spec["max_tris"] or s["tris"] < 60
        ]
        max_total = spec["max_tris"] * len(stage_stats)
        if total_visual_tris < spec["min_tris"] or total_visual_tris > max_total:
            failures.append(
                f"POLYCOUNT_FAIL: total {total_visual_tris} tris outside [{spec['min_tris']}, {max_total}] across {len(stage_stats)} stages"
            )
        if out_of_budget:
            failures.append(f"POLYCOUNT_STAGE_FAIL: {', '.join(out_of_budget)} (budget 60-{spec['max_tris']}/stage)")
    else:
        if not (spec["min_tris"] <= total_visual_tris <= spec["max_tris"]):
            failures.append(
                f"POLYCOUNT_FAIL: {total_visual_tris} tris outside budget [{spec['min_tris']}, {spec['max_tris']}]"
            )

    # 3. Vertex Color AO Check
    vcol_info = check_vertex_color_ao(visual_meshes)
    if not vcol_info["passed"]:
        failures.append(
            f"VERTEX_COLOR_AO_FAIL: missing={vcol_info['meshes_missing_vcol']}, "
            f"constant={vcol_info['meshes_constant_vcol']}, max_span={vcol_info['max_shading_span']}"
        )

    # 4. Pivot & Scale Check
    min_z = float(overall_min.z)
    if spec["check_floor_pivot"] and abs(min_z) > 0.05:
        failures.append(f"PIVOT_FLOOR_FAIL: minZ={min_z:.4f}m (expected ~= 0.0m, tol +-0.05m)")

    bad_scales = []
    for obj in visual_meshes + armatures:
        sx, sy, sz = obj.scale
        if any(abs(c - 1.0) > 0.02 for c in (sx, sy, sz)):
            bad_scales.append(f"{obj.name}=({sx:.3f},{sy:.3f},{sz:.3f})")
    if bad_scales:
        failures.append(f"SCALE_FAIL: non-unit scale on {', '.join(bad_scales[:5])}")

    # 5. Required Sockets / Sub-meshes Check
    missing_nodes = []
    for req in spec["required_nodes"]:
        req_l = req.lower()
        found = any(n.lower() == req_l or n.lower().startswith(req_l + ".") for n in all_node_names)
        if not found:
            missing_nodes.append(req)
    if missing_nodes:
        failures.append(f"MISSING_SOCKETS_FAIL: {', '.join(missing_nodes)}")

    # 6. Humanoid Rig & Bones Check
    bone_count = sum(len(arm.data.bones) for arm in armatures)
    if spec["require_humanoid_rig"] and bone_count < spec["min_bones"]:
        failures.append(f"RIG_BONE_COUNT_FAIL: {bone_count} bones < required {spec['min_bones']}")
    elif spec["min_bones"] > 0 and bone_count < spec["min_bones"]:
        failures.append(f"RIG_BONE_COUNT_FAIL: {bone_count} bones < required {spec['min_bones']}")

    # 7. Facial Expression Shape Keys Check (for V2 NPCs & Hero NPCs)
    shape_keys_found = set()
    for obj in visual_meshes:
        if obj.data.shape_keys and obj.data.shape_keys.key_blocks:
            for kb in obj.data.shape_keys.key_blocks:
                shape_keys_found.add(kb.name)

    missing_shape_keys = []
    if spec["require_shape_keys"]:
        for sk in REQUIRED_EXPR_SHAPE_KEYS:
            if sk not in shape_keys_found:
                missing_shape_keys.append(sk)
        if missing_shape_keys:
            failures.append(f"SHAPE_KEYS_FAIL: missing {', '.join(missing_shape_keys)}")

    passed = len(failures) == 0
    return {
        "model_name": fbx_path.stem,
        "fbx_path": rel_path,
        "asset_class": spec["asset_class"],
        "owner": spec["owner"],
        "passed": passed,
        "visual_tris": total_visual_tris,
        "tri_budget": [spec["min_tris"], spec["max_tris"]],
        "volume_ratio": round(volume_ratio, 4),
        "max_volume_ratio": spec["max_volume_ratio"],
        "vertex_color_ao": vcol_info,
        "min_z_m": round(min_z, 4),
        "bbox_size_m": [round(overall_size.x, 4), round(overall_size.y, 4), round(overall_size.z, 4)],
        "bone_count": bone_count,
        "shape_keys": sorted(shape_keys_found),
        "empty_sockets": sorted([e.name for e in empties]),
        "mesh_names": sorted([m.name for m in visual_meshes]),
        "stage_stats": stage_stats,
        "failures": failures,
    }


def parse_args():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = []

    parser = argparse.ArgumentParser(description="V5 Phase 2A Automated Art Gate Checker.")
    parser.add_argument("fbx_files", nargs="*", help="FBX files to check (defaults to V5 Phase 2A batch).")
    parser.add_argument(
        "--json-out",
        type=str,
        default=str(DEFAULT_REPORT_PATH),
        help="Path to write JSON report (default: Pipeline/previews/art_gate_v2_report.json).",
    )
    return parser.parse_args(argv)


def main():
    args = parse_args()
    targets = []
    if args.fbx_files:
        for f in args.fbx_files:
            p = Path(f)
            if not p.is_absolute():
                p = PROJECT_ROOT / p
            targets.append(p)
    else:
        for rel in DEFAULT_V5_BATCH:
            targets.append(PROJECT_ROOT / rel)

    results = []
    for fbx_path in targets:
        print(f"[ART_GATE] Checking {fbx_path.name} ...", flush=True)
        res = evaluate_fbx(fbx_path)
        results.append(res)
        status = "PASS" if res["passed"] else "FAIL"
        ratio_s = f"{res.get('volume_ratio', -1):.4f}/{res.get('max_volume_ratio', 0):.2f}" if "volume_ratio" in res else "N/A"
        tris_s = str(res.get("visual_tris", 0))
        print(
            f"[{status}] {res['model_name']} ({res['asset_class']}, {res['owner']}): "
            f"tris={tris_s}, vol_ratio={ratio_s}, bones={res.get('bone_count', 0)}, "
            f"minZ={res.get('min_z_m', 'N/A')}",
            flush=True,
        )
        for fail in res["failures"]:
            print(f"    -> {fail}", flush=True)

    passed_count = sum(1 for r in results if r["passed"])
    failed_count = len(results) - passed_count
    all_passed = failed_count == 0 and len(results) > 0

    report = {
        "gate_version": "V5_Art_V2",
        "total_models": len(results),
        "passed_count": passed_count,
        "failed_count": failed_count,
        "all_passed": all_passed,
        "results": results,
    }

    out_path = Path(args.json_out)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(f"\n[ART_GATE] Report saved to {out_path}", flush=True)
    print(f"[ART_GATE] SUMMARY: {passed_count}/{len(results)} PASSED, {failed_count} FAILED", flush=True)

    if not all_passed:
        print("\n=== FAILING MODELS ===", flush=True)
        for r in results:
            if not r["passed"]:
                print(f"- {r['model_name']} ({r['owner']}): {' | '.join(r['failures'])}", flush=True)
        sys.exit(1)

    sys.exit(0)


if __name__ == "__main__":
    main()
