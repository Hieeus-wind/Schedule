"""
V5 Phase 2A Visual Preview Renderer & FBX Inspector for Blender 5.3.

Renders a crisp V2 studio contact sheet into `Pipeline/previews/v2_<ModelName>_preview.png`
containing:
  - 4-Angle Views (2x2 top grid):
      1. FRONT (studio 3-point lighting)
      2. LEFT (studio 3-point lighting)
      3. 3/4 PERSPECTIVE (studio 3-point lighting)
      4. URP WARM SUNLIGHT (in-engine Unity URP-style warm directional sun + sky ambient)
  - Black & White Silhouette Strip (bottom 2-panel row):
      5. SILHOUETTE - FRONT (pure black on pure white background)
      6. SILHOUETTE - 3/4 (pure black on pure white background)

Usage:
    blender --background --python Pipeline/blender/render_preview.py -- [fbx_paths...]
    blender --background --python Pipeline/blender/render_preview.py -- --batch-test
"""

import argparse
import json
import math
import os
import sys
import tempfile
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector

PROJECT_ROOT = Path(r"D:\3D\Vide_coding")
DEFAULT_OUT_DIR = PROJECT_ROOT / "Pipeline" / "previews"
PALETTE_PATH = PROJECT_ROOT / "Assets" / "_Project" / "Art" / "Materials" / "palette_main.png"
TRIM_PATH = PROJECT_ROOT / "Assets" / "_Project" / "Art" / "Materials" / "trim_urban_v2.png"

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

# Compact 5x7 uppercase bitmap font for clean panel labels (no PIL dependency)
FONT_5X7 = {
    "A": ["01110", "10001", "10001", "11111", "10001", "10001", "10001"],
    "B": ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
    "C": ["01110", "10001", "10000", "10000", "10000", "10001", "01110"],
    "D": ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],
    "E": ["11111", "10000", "10000", "11110", "10000", "10000", "11111"],
    "F": ["11111", "10000", "10000", "11110", "10000", "10000", "10000"],
    "G": ["01110", "10001", "10000", "10111", "10001", "10001", "01110"],
    "H": ["10001", "10001", "10001", "11111", "10001", "10001", "10001"],
    "I": ["01110", "00100", "00100", "00100", "00100", "00100", "01110"],
    "J": ["00111", "00010", "00010", "00010", "10010", "10010", "01100"],
    "K": ["10001", "10010", "10100", "11000", "10100", "10010", "10001"],
    "L": ["10000", "10000", "10000", "10000", "10000", "10000", "11111"],
    "M": ["10001", "11011", "10101", "10101", "10001", "10001", "10001"],
    "N": ["10001", "11001", "10101", "10011", "10001", "10001", "10001"],
    "O": ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
    "P": ["11110", "10001", "10001", "11110", "10000", "10000", "10000"],
    "Q": ["01110", "10001", "10001", "10001", "10101", "10010", "01101"],
    "R": ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
    "S": ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
    "T": ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
    "U": ["10001", "10001", "10001", "10001", "10001", "10001", "01110"],
    "V": ["10001", "10001", "10001", "10001", "10001", "01010", "00100"],
    "W": ["10001", "10001", "10001", "10101", "10101", "11011", "10001"],
    "X": ["10001", "10001", "01010", "00100", "01010", "10001", "10001"],
    "Y": ["10001", "10001", "01010", "00100", "00100", "00100", "00100"],
    "Z": ["11111", "00001", "00010", "00100", "01000", "10000", "11111"],
    "0": ["01110", "10011", "10101", "10101", "11001", "10001", "01110"],
    "1": ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
    "2": ["01110", "10001", "00001", "00110", "01000", "10000", "11111"],
    "3": ["11110", "00001", "00001", "01110", "00001", "00001", "11110"],
    "4": ["00010", "00110", "01010", "10010", "11111", "00010", "00010"],
    "5": ["11111", "10000", "11110", "00001", "00001", "10001", "01110"],
    "6": ["01110", "10000", "11110", "10001", "10001", "10001", "01110"],
    "7": ["11111", "00001", "00010", "00100", "01000", "01000", "01000"],
    "8": ["01110", "10001", "10001", "01110", "10001", "10001", "01110"],
    "9": ["01110", "10001", "10001", "01111", "00001", "00010", "01100"],
    " ": ["00000", "00000", "00000", "00000", "00000", "00000", "00000"],
    "/": ["00001", "00010", "00010", "00100", "01000", "01000", "10000"],
    "-": ["00000", "00000", "00000", "11111", "00000", "00000", "00000"],
    "_": ["00000", "00000", "00000", "00000", "00000", "00000", "11111"],
    ".": ["00000", "00000", "00000", "00000", "00000", "01100", "01100"],
    ":": ["00000", "01100", "01100", "00000", "01100", "01100", "00000"],
    "|": ["00100", "00100", "00100", "00100", "00100", "00100", "00100"],
    ",": ["00000", "00000", "00000", "00000", "00100", "00100", "01000"],
    "(": ["00010", "00100", "01000", "01000", "01000", "00100", "00010"],
    ")": ["01000", "00100", "00010", "00010", "00010", "00100", "01000"],
    "=": ["00000", "00000", "11111", "00000", "11111", "00000", "00000"],
    "+": ["00000", "00100", "00100", "11111", "00100", "00100", "00000"],
}


def draw_text(img_rgba: np.ndarray, text: str, x: int, y: int, scale: int = 2,
              color=(0.95, 0.96, 0.98, 1.0), bg_color=(0.06, 0.07, 0.08, 0.85), pad: int = 6):
    """Draw crisp bitmap text onto an (H, W, 4) top-down float32 RGBA numpy image."""
    h, w, _ = img_rgba.shape
    text_u = text.upper()
    char_w = 5 * scale
    char_h = 7 * scale
    spacing = 1 * scale
    total_w = len(text_u) * (char_w + spacing) - spacing if text_u else 0

    if bg_color is not None and total_w > 0:
        x0 = max(0, x - pad)
        y0 = max(0, y - pad)
        x1 = min(w, x + total_w + pad)
        y1 = min(h, y + char_h + pad)
        alpha = bg_color[3]
        img_rgba[y0:y1, x0:x1, :3] = (
            img_rgba[y0:y1, x0:x1, :3] * (1.0 - alpha)
            + np.array(bg_color[:3], dtype=np.float32) * alpha
        )
        img_rgba[y0:y1, x0:x1, 3] = 1.0

    cx = x
    col_arr = np.array(color[:3], dtype=np.float32)
    for ch in text_u:
        glyph = FONT_5X7.get(ch, FONT_5X7[" "])
        for row_idx, row_str in enumerate(glyph):
            for col_idx, bit in enumerate(row_str):
                if bit == "1":
                    px0 = cx + col_idx * scale
                    py0 = y + row_idx * scale
                    px1 = min(w, px0 + scale)
                    py1 = min(h, py0 + scale)
                    if 0 <= px0 < w and 0 <= py0 < h:
                        img_rgba[py0:py1, px0:px1, :3] = col_arr
                        img_rgba[py0:py1, px0:px1, 3] = 1.0
        cx += char_w + spacing


def reset_scene():
    """Completely reset Blender scene to an empty Metric 1.0 workspace."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def set_world_color(color_rgba, strength: float):
    scene = bpy.context.scene
    world = scene.world
    if world is None:
        world = bpy.data.worlds.new("PreviewStudioWorld")
        scene.world = world
    if world.node_tree is None:
        world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    bg.inputs["Color"].default_value = color_rgba
    bg.inputs["Strength"].default_value = strength
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])


def configure_render_engine(panel_size: int):
    """Configure Blender 5.3 EEVEE for clean, crisp studio preview renders."""
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = panel_size
    scene.render.resolution_y = panel_size
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.film_transparent = False

    if hasattr(scene, "eevee"):
        if hasattr(scene.eevee, "taa_render_samples"):
            scene.eevee.taa_render_samples = 24
        if hasattr(scene.eevee, "use_shadows"):
            scene.eevee.use_shadows = True

    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0

    set_world_color((0.095, 0.10, 0.112, 1.0), 0.72)


def _find_vcol_name() -> str:
    """Find the active vertex color attribute name across scene meshes."""
    for obj in bpy.context.scene.objects:
        if obj.type == "MESH" and not obj.name.startswith("UCX_"):
            if hasattr(obj.data, "color_attributes") and len(obj.data.color_attributes) > 0:
                return obj.data.color_attributes[0].name
    return ""


def fix_imported_materials():
    """Relink palette_main.png & trim_urban_v2.png and multiply Vertex Color AO into Base Color."""
    palette_img = bpy.data.images.load(str(PALETTE_PATH), check_existing=True) if PALETTE_PATH.exists() else None
    trim_img = bpy.data.images.load(str(TRIM_PATH), check_existing=True) if TRIM_PATH.exists() else None
    vcol_name = _find_vcol_name()

    for mat in bpy.data.materials:
        if mat.node_tree is None:
            continue
        nt = mat.node_tree
        mat_l = mat.name.lower()
        is_trim = "trim" in mat_l
        is_emission = "emission" in mat_l
        is_phone_screen = "phone_screen" in mat_l

        bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        tex_node = None

        for node in nt.nodes:
            if node.type == "TEX_IMAGE":
                tex_node = node
                node.interpolation = "Linear" if is_trim else "Closest"
                img = node.image
                img_missing = (
                    img is None
                    or (img.filepath and not os.path.exists(bpy.path.abspath(img.filepath)))
                )
                if img_missing:
                    if is_trim and trim_img is not None:
                        node.image = trim_img
                    elif palette_img is not None and ("palette" in mat_l or is_emission or (img and "palette" in img.name.lower())):
                        node.image = palette_img

        # Hook up missing texture nodes if FBX dropped them
        if tex_node is None and bsdf is not None:
            if is_trim and trim_img is not None:
                tex_node = nt.nodes.new("ShaderNodeTexImage")
                tex_node.image = trim_img
                tex_node.interpolation = "Linear"
                nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])
            elif palette_img is not None and ("mat_palette" in mat_l or is_emission):
                tex_node = nt.nodes.new("ShaderNodeTexImage")
                tex_node.image = palette_img
                tex_node.interpolation = "Closest"
                nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])
                if is_emission and "Emission Color" in bsdf.inputs:
                    nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Emission Color"])
                    if "Emission Strength" in bsdf.inputs and bsdf.inputs["Emission Strength"].default_value < 0.5:
                        bsdf.inputs["Emission Strength"].default_value = 1.6

        # Multiply Vertex Color AO into Base Color for accurate V2 shading preview
        if vcol_name and bsdf is not None and not is_emission and not is_phone_screen:
            already_has_vcol = any(n.type in ("VERTEX_COLOR", "ATTRIBUTE") for n in nt.nodes)
            if not already_has_vcol:
                base_in = bsdf.inputs["Base Color"]
                src_socket = base_in.links[0].from_socket if base_in.is_linked else None
                base_val = tuple(base_in.default_value)

                vcol_node = nt.nodes.new("ShaderNodeAttribute")
                vcol_node.attribute_name = vcol_name

                mix = nt.nodes.new("ShaderNodeMix")
                mix.data_type = "RGBA"
                mix.blend_type = "MULTIPLY"
                mix.inputs["Factor"].default_value = 0.85

                if src_socket is not None:
                    nt.links.new(src_socket, mix.inputs[6])  # A
                else:
                    mix.inputs[6].default_value = base_val
                nt.links.new(vcol_node.outputs["Color"], mix.inputs[7])  # B
                nt.links.new(mix.outputs[2], base_in)  # Result


def inspect_scene(fbx_path: Path):
    """Collect exact inspection metrics (including Volume/BBox ratio) from the imported FBX."""
    depsgraph = bpy.context.evaluated_depsgraph_get()

    visual_meshes = []
    collider_meshes = []
    armatures = []
    empties = []

    for obj in bpy.context.scene.objects:
        if obj.type == "MESH":
            if obj.name.startswith("UCX_"):
                collider_meshes.append(obj)
            else:
                visual_meshes.append(obj)
        elif obj.type == "ARMATURE":
            armatures.append(obj)
        elif obj.type == "EMPTY":
            empties.append(obj)

    visual_tris = 0
    collider_tris = 0
    vol_sum = 0.0
    min_v = Vector((float("inf"), float("inf"), float("inf")))
    max_v = Vector((float("-inf"), float("-inf"), float("-inf")))

    for obj in visual_meshes:
        eval_obj = obj.evaluated_get(depsgraph)
        mesh = eval_obj.to_mesh()
        mesh.calc_loop_triangles()
        visual_tris += len(mesh.loop_triangles)

        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.transform(bm, matrix=eval_obj.matrix_world, verts=bm.verts)
        bmesh.ops.triangulate(bm, faces=bm.faces[:])
        if not any(kw in obj.name.lower() for kw in ("foyer", "wall_plane", "shelf_plane", "screen_quad", "window_glow", "water_level")):
            vol_sum += abs(bm.calc_volume(signed=True))
        for v in bm.verts:
            wp = v.co
            min_v.x = min(min_v.x, wp.x)
            min_v.y = min(min_v.y, wp.y)
            min_v.z = min(min_v.z, wp.z)
            max_v.x = max(max_v.x, wp.x)
            max_v.y = max(max_v.y, wp.y)
            max_v.z = max(max_v.z, wp.z)
        bm.free()
        eval_obj.to_mesh_clear()

    for obj in collider_meshes:
        eval_obj = obj.evaluated_get(depsgraph)
        mesh = eval_obj.to_mesh()
        mesh.calc_loop_triangles()
        collider_tris += len(mesh.loop_triangles)
        eval_obj.to_mesh_clear()
        obj.hide_render = True
        obj.hide_viewport = True

    if min_v.x == float("inf"):
        min_v = Vector((-0.5, -0.5, 0.0))
        max_v = Vector((0.5, 0.5, 1.0))

    size = max_v - min_v
    center = (min_v + max_v) * 0.5
    bbox_vol = max(size.x * size.y * size.z, 1e-9)
    vol_ratio = vol_sum / bbox_vol
    bone_count = sum(len(arm.data.bones) for arm in armatures)

    rel_path = str(fbx_path)
    try:
        rel_path = str(fbx_path.resolve().relative_to(PROJECT_ROOT.resolve())).replace("\\", "/")
    except ValueError:
        pass

    metrics = {
        "model_name": fbx_path.stem,
        "fbx_path": rel_path,
        "visual_tris": visual_tris,
        "collider_tris": collider_tris,
        "total_tris": visual_tris + collider_tris,
        "volume_ratio": round(vol_ratio, 4),
        "mesh_names": sorted([o.name for o in visual_meshes]),
        "collider_names": sorted([o.name for o in collider_meshes]),
        "armature_names": sorted([o.name for o in armatures]),
        "bone_count": bone_count,
        "empty_sockets": sorted([o.name for o in empties]),
        "bbox_min_m": [round(min_v.x, 4), round(min_v.y, 4), round(min_v.z, 4)],
        "bbox_max_m": [round(max_v.x, 4), round(max_v.y, 4), round(max_v.z, 4)],
        "bbox_size_m": [round(size.x, 4), round(size.y, 4), round(size.z, 4)],
        "bbox_center_m": [round(center.x, 4), round(center.y, 4), round(center.z, 4)],
        "pivot_offset_from_bottom_center_m": [
            round(-center.x, 4),
            round(-center.y, 4),
            round(-min_v.z, 4),
        ],
    }
    return metrics, visual_meshes, min_v, max_v, center, size


def add_studio_lighting(center: Vector, size: Vector, min_v: Vector):
    """Add 3-point studio area lighting scaled proportionally to the asset bounding box."""
    diag = max(size.length, 0.25)
    dist = diag * 1.8
    lights = []

    def make_area_light(name, direction, energy_scale, color, light_size_scale):
        light_data = bpy.data.lights.new(name=name, type="AREA")
        light_data.shape = "RECTANGLE"
        light_data.size = diag * light_size_scale
        light_data.size_y = diag * light_size_scale * 0.8
        light_data.color = color
        light_data.energy = energy_scale * (dist ** 2)
        light_obj = bpy.data.objects.new(name=name, object_data=light_data)
        bpy.context.collection.objects.link(light_obj)
        pos = center + direction.normalized() * dist
        light_obj.location = pos
        look_dir = (center - pos).normalized()
        light_obj.rotation_euler = look_dir.to_track_quat("-Z", "Y").to_euler()
        lights.append(light_obj)
        return light_obj

    make_area_light("Preview_KeyLight", Vector((0.65, -0.85, 0.85)), 24.0, (1.0, 0.97, 0.93), 0.75)
    make_area_light("Preview_FillLight", Vector((-0.85, -0.55, 0.35)), 11.0, (0.86, 0.92, 1.0), 1.1)
    make_area_light("Preview_RimLight", Vector((-0.35, 0.95, 0.70)), 18.0, (0.92, 0.96, 1.0), 0.8)

    floor = None
    if abs(min_v.z) < 0.08 and diag >= 0.35:
        bpy.ops.mesh.primitive_plane_add(size=diag * 6.0, location=(center.x, center.y, min_v.z - 0.002))
        floor = bpy.context.active_object
        floor.name = "Preview_StudioFloor"
        mat = bpy.data.materials.new("Preview_StudioFloorMat")
        if mat.node_tree is None:
            mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (0.065, 0.070, 0.078, 1.0)
            bsdf.inputs["Roughness"].default_value = 0.94
            if "Specular IOR Level" in bsdf.inputs:
                bsdf.inputs["Specular IOR Level"].default_value = 0.08
        floor.data.materials.append(mat)

    return lights, floor


def switch_to_urp_sunlight_mode(studio_lights, floor, center: Vector):
    """Configure warm Unity URP-style directional sunlight + cool sky ambient for Panel 4."""
    for l in studio_lights:
        l.hide_render = True

    # Warm golden-hour URP sky backdrop
    set_world_color((0.46, 0.62, 0.82, 1.0), 0.65)

    # Warm directional Sun light (Unity URP main directional light feel)
    sun_data = bpy.data.lights.new(name="Preview_URP_Sun", type="SUN")
    sun_data.color = (1.0, 0.91, 0.76)
    sun_data.energy = 3.8
    sun_data.angle = math.radians(1.5)
    sun_obj = bpy.data.objects.new(name="Preview_URP_Sun", object_data=sun_data)
    bpy.context.collection.objects.link(sun_obj)
    sun_dir = Vector((-0.55, 0.62, -0.72)).normalized()
    sun_obj.location = center - sun_dir * 10.0
    sun_obj.rotation_euler = sun_dir.to_track_quat("-Z", "Y").to_euler()

    # Warm asphalt/concrete ground tint if floor exists
    if floor is not None and floor.data.materials:
        mat = floor.data.materials[0]
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (0.28, 0.27, 0.25, 1.0)
            bsdf.inputs["Roughness"].default_value = 0.88

    return sun_obj


def switch_to_bw_silhouette_mode(visual_meshes, all_lights, floor):
    """Switch scene to pure black unlit silhouettes on a crisp pure white background."""
    for l in all_lights:
        if l is not None:
            l.hide_render = True
    if floor is not None:
        floor.hide_render = True

    # Pure white background
    set_world_color((1.0, 1.0, 1.0, 1.0), 1.0)

    # Pure black unlit emission material
    sil_mat = bpy.data.materials.new("Preview_SilhouetteBlack")
    if sil_mat.node_tree is None:
        sil_mat.use_nodes = True
    nt = sil_mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    emit.inputs["Color"].default_value = (0.0, 0.0, 0.0, 1.0)
    emit.inputs["Strength"].default_value = 1.0
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])

    for obj in visual_meshes:
        obj.data.materials.clear()
        obj.data.materials.append(sil_mat)


def create_camera():
    cam_data = bpy.data.cameras.new("Preview_Camera")
    cam_data.lens = 50.0
    cam_data.sensor_width = 36.0
    cam_data.clip_start = 0.005
    cam_data.clip_end = 500.0
    cam_obj = bpy.data.objects.new("Preview_Camera", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    bpy.context.scene.camera = cam_obj
    return cam_obj


def aim_camera_auto_frame(cam_obj, center: Vector, min_v: Vector, max_v: Vector, view_dir: Vector, margin: float = 1.24):
    """Auto-frame the camera along view_dir so all 8 bounding box corners fit cleanly with margin."""
    d = view_dir.normalized()
    rot_quat = (-d).to_track_quat("-Z", "Y")
    cam_right = rot_quat @ Vector((1.0, 0.0, 0.0))
    cam_up = rot_quat @ Vector((0.0, 1.0, 0.0))
    cam_fwd = -d

    corners = [
        Vector((x, y, z))
        for x in (min_v.x, max_v.x)
        for y in (min_v.y, max_v.y)
        for z in (min_v.z, max_v.z)
    ]

    fov_x = 2.0 * math.atan(cam_obj.data.sensor_width / (2.0 * cam_obj.data.lens))
    fov_y = fov_x
    tan_x = math.tan(fov_x * 0.5)
    tan_y = math.tan(fov_y * 0.5)

    required_dist = 0.15
    for c in corners:
        rel = c - center
        rx = abs(rel.dot(cam_right))
        ry = abs(rel.dot(cam_up))
        rz = rel.dot(cam_fwd)
        dist_for_x = (rx * margin) / tan_x - rz
        dist_for_y = (ry * margin) / tan_y - rz
        required_dist = max(required_dist, dist_for_x, dist_for_y)

    cam_obj.location = center + d * required_dist
    cam_obj.rotation_euler = rot_quat.to_euler()
    cam_obj.data.clip_start = max(0.002, required_dist * 0.01)
    cam_obj.data.clip_end = max(100.0, required_dist * 10.0)


def load_png_as_topdown_rgba(filepath: Path) -> np.ndarray:
    img = bpy.data.images.load(str(filepath))
    w, h = img.size
    buf = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(buf)
    bpy.data.images.remove(img)
    arr = buf.reshape((h, w, 4))
    return np.flipud(arr).copy()


def save_topdown_rgba_as_png(arr_topdown: np.ndarray, out_path: Path):
    h, w, _ = arr_topdown.shape
    flipped = np.flipud(np.clip(arr_topdown, 0.0, 1.0)).astype(np.float32)
    out_img = bpy.data.images.new(name=out_path.stem, width=w, height=h, alpha=True)
    out_img.pixels.foreach_set(flipped.ravel())
    out_img.filepath_raw = str(out_path)
    out_img.file_format = "PNG"
    out_img.save()
    bpy.data.images.remove(out_img)


def render_v2_contact_sheet(fbx_path: Path, out_dir: Path, panel_size: int = 512, prefix: str = "v2_"):
    """Import FBX, render 4 beauty/URP angles + 2 B&W silhouette strip panels into a 2x3 contact sheet."""
    reset_scene()
    configure_render_engine(panel_size)

    bpy.ops.import_scene.fbx(filepath=str(fbx_path))
    fix_imported_materials()

    metrics, visual_meshes, min_v, max_v, center, size = inspect_scene(fbx_path)
    studio_lights, floor = add_studio_lighting(center, size, min_v)
    cam_obj = create_camera()

    front_dir = Vector((0.0, -1.0, 0.04))
    left_dir = Vector((-1.0, 0.0, 0.04))
    three_quarter_dir = Vector((0.68, -0.82, 0.40))

    panels = []
    with tempfile.TemporaryDirectory(prefix="blender_v2_preview_") as tmpdir:
        tmp_root = Path(tmpdir)

        # Panels 0, 1, 2: Studio 3-point lighting
        for idx, (label, vdir) in enumerate([
            ("FRONT", front_dir),
            ("LEFT", left_dir),
            ("3/4 PERSPECTIVE", three_quarter_dir),
        ]):
            aim_camera_auto_frame(cam_obj, center, min_v, max_v, vdir)
            pfile = tmp_root / f"panel_{idx}.png"
            bpy.context.scene.render.filepath = str(pfile)
            bpy.ops.render.render(write_still=True)
            arr = load_png_as_topdown_rgba(pfile)
            draw_text(arr, label, x=14, y=14, scale=2)
            panels.append(arr)

        # Panel 3: In-Engine URP Warm Sunlight
        sun_obj = switch_to_urp_sunlight_mode(studio_lights, floor, center)
        aim_camera_auto_frame(cam_obj, center, min_v, max_v, three_quarter_dir)
        pfile = tmp_root / "panel_3.png"
        bpy.context.scene.render.filepath = str(pfile)
        bpy.ops.render.render(write_still=True)
        arr = load_png_as_topdown_rgba(pfile)
        draw_text(arr, "URP WARM SUNLIGHT", x=14, y=14, scale=2)
        panels.append(arr)

        # Panels 4 & 5: Pure Black & White Silhouette Strip (Front & 3/4)
        switch_to_bw_silhouette_mode(visual_meshes, studio_lights + [sun_obj], floor)
        for idx, (label, vdir) in enumerate([
            ("SILHOUETTE - FRONT", front_dir),
            ("SILHOUETTE - 3/4", three_quarter_dir),
        ], start=4):
            aim_camera_auto_frame(cam_obj, center, min_v, max_v, vdir)
            pfile = tmp_root / f"panel_{idx}.png"
            bpy.context.scene.render.filepath = str(pfile)
            bpy.ops.render.render(write_still=True)
            arr = load_png_as_topdown_rgba(pfile)
            draw_text(arr, label, x=14, y=14, scale=2, color=(1.0, 1.0, 1.0, 1.0), bg_color=(0.08, 0.08, 0.10, 0.90))
            panels.append(arr)

    # Compose 2-col x 3-row contact sheet (4-angle grid + B&W silhouette strip)
    header_h = 46
    gap = 4
    total_w = panel_size * 2 + gap
    total_h = header_h + panel_size * 3 + gap * 2

    canvas = np.zeros((total_h, total_w, 4), dtype=np.float32)
    canvas[:, :, :3] = np.array([0.055, 0.060, 0.068], dtype=np.float32)
    canvas[:, :, 3] = 1.0

    y0 = header_h
    y1 = y0 + panel_size + gap
    y2 = y1 + panel_size + gap
    x0 = 0
    x1 = panel_size + gap

    canvas[y0:y0 + panel_size, x0:x0 + panel_size] = panels[0]
    canvas[y0:y0 + panel_size, x1:x1 + panel_size] = panels[1]
    canvas[y1:y1 + panel_size, x0:x0 + panel_size] = panels[2]
    canvas[y1:y1 + panel_size, x1:x1 + panel_size] = panels[3]
    canvas[y2:y2 + panel_size, x0:x0 + panel_size] = panels[4]
    canvas[y2:y2 + panel_size, x1:x1 + panel_size] = panels[5]

    sx, sy, sz = metrics["bbox_size_m"]
    header_txt = (
        f"{metrics['model_name']} | {metrics['visual_tris']} TRIS | "
        f"VOL={metrics['volume_ratio']:.2f} | {metrics['bone_count']}B | {sx:.2f}X{sy:.2f}X{sz:.2f}M"
    )
    draw_text(canvas, header_txt, x=14, y=15, scale=2, bg_color=None)

    out_dir.mkdir(parents=True, exist_ok=True)
    out_path = out_dir / f"{prefix}{metrics['model_name']}_preview.png"
    save_topdown_rgba_as_png(canvas, out_path)

    metrics["preview_png"] = (
        str(out_path.relative_to(PROJECT_ROOT)).replace("\\", "/")
        if out_path.is_relative_to(PROJECT_ROOT)
        else str(out_path)
    )
    metrics["preview_bytes"] = out_path.stat().st_size if out_path.exists() else 0
    return metrics


def parse_args():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = []

    parser = argparse.ArgumentParser(description="V5 4-Angle + URP Sunlight + B&W Silhouette Preview Renderer.")
    parser.add_argument("fbx_files", nargs="*", help="FBX file paths to render.")
    parser.add_argument("--batch-test", action="store_true", help="Render all V5 Phase 2A Test Batch FBX models.")
    parser.add_argument("--out-dir", type=str, default=str(DEFAULT_OUT_DIR), help="Output directory for PNG previews.")
    parser.add_argument("--panel-size", type=int, default=512, help="Resolution of each square panel (default 512).")
    parser.add_argument("--prefix", type=str, default="v2_", help="Output filename prefix (default: v2_).")
    parser.add_argument("--json-out", type=str, default="", help="Optional path to save JSON inspection report.")
    return parser.parse_args(argv)


def main():
    args = parse_args()
    out_dir = Path(args.out_dir)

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
    missing = []
    for fbx_path in targets:
        if not fbx_path.exists():
            print(f"[WARN] Missing FBX: {fbx_path}", flush=True)
            missing.append(str(fbx_path))
            continue
        print(f"[INFO] Rendering V2 4-angle + silhouette preview for: {fbx_path.name}", flush=True)
        metrics = render_v2_contact_sheet(fbx_path, out_dir, panel_size=args.panel_size, prefix=args.prefix)
        results.append(metrics)
        print(
            f"[OK] {metrics['model_name']}: {metrics['visual_tris']} tris, vol_ratio={metrics['volume_ratio']:.4f}, "
            f"{metrics['bone_count']} bones -> {metrics['preview_png']} ({metrics['preview_bytes']:,} B)",
            flush=True,
        )

    report = {"rendered": results, "missing": missing}
    if args.json_out:
        json_path = Path(args.json_out)
        json_path.parent.mkdir(parents=True, exist_ok=True)
        json_path.write_text(json.dumps(report, indent=2), encoding="utf-8")

    if missing:
        sys.exit(2)


if __name__ == "__main__":
    main()
