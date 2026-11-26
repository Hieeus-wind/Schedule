"""
Phase 2A Visual Preview Renderer & FBX Inspector for Blender 5.3.

Renders a crisp 2x2 4-angle contact sheet (Front, Left, 3/4 Perspective,
Wireframe/Clay) for any FBX file into Pipeline/previews/<ModelName>_4angle.png
and prints a JSON + Markdown inspection report (Triangle Count, Mesh/Sub-mesh
Names, Bone Count, Empty Sockets/Anchors, World Bounding Box & Pivot Offset).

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

import bpy
import numpy as np
from mathutils import Vector

PROJECT_ROOT = Path(r"D:\3D\Vide_coding")
DEFAULT_OUT_DIR = PROJECT_ROOT / "Pipeline" / "previews"
PALETTE_PATH = PROJECT_ROOT / "Assets" / "_Project" / "Art" / "Materials" / "palette_main.png"

DEFAULT_TEST_BATCH = [
    "Assets/_Project/Art/Models/Props/Phone_Tier1.fbx",
    "Assets/_Project/Art/Models/Characters/FPS_Arms.fbx",
    "Assets/_Project/Art/Models/Depots/Depot_StationLocker.fbx",
    "Assets/_Project/Art/Models/Buildings/House_ApartmentModule_A.fbx",
    "Assets/_Project/Art/Models/Characters/Base_NPC.fbx",
    "Assets/_Project/Art/Models/Characters/NPC_Special_BlackMarketFixer.fbx",
    "Assets/_Project/Art/Models/Characters/NPC_Special_MafiaBoss.fbx",
    "Assets/_Project/Art/Models/Machines/MCH_MixingStation_T2.fbx",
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

    # Preserve crisp stylized palette colors without over-desaturation
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0

    # Neutral dark-gray studio world backdrop
    world = bpy.data.worlds.new("PreviewStudioWorld")
    scene.world = world
    if world.node_tree is None:
        world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    bg.inputs["Color"].default_value = (0.095, 0.10, 0.112, 1.0)
    bg.inputs["Strength"].default_value = 0.72
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])


def fix_imported_materials():
    """Ensure palette_main.png is properly linked with Closest filtering and fix any missing textures."""
    palette_img = None
    if PALETTE_PATH.exists():
        palette_img = bpy.data.images.load(str(PALETTE_PATH), check_existing=True)

    for mat in bpy.data.materials:
        if mat.node_tree is None:
            continue
        nt = mat.node_tree
        has_tex = False
        for node in nt.nodes:
            if node.type == "TEX_IMAGE":
                has_tex = True
                node.interpolation = "Closest"
                # Relink missing image if it looks like the palette
                if palette_img is not None:
                    img = node.image
                    img_missing = (
                        img is None
                        or (img.filepath and not os.path.exists(bpy.path.abspath(img.filepath)))
                    )
                    if img_missing and ("palette" in mat.name.lower() or "emission" in mat.name.lower() or (img and "palette" in img.name.lower())):
                        node.image = palette_img

        # If a palette material came through FBX without its image texture node, hook it up
        if not has_tex and palette_img is not None and (
            "mat_palette" in mat.name.lower() or "mat_emission" in mat.name.lower()
        ):
            bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
            if bsdf is not None:
                tex = nt.nodes.new("ShaderNodeTexImage")
                tex.image = palette_img
                tex.interpolation = "Closest"
                nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
                if "emission" in mat.name.lower() and "Emission Color" in bsdf.inputs:
                    nt.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
                    if "Emission Strength" in bsdf.inputs and bsdf.inputs["Emission Strength"].default_value < 0.5:
                        bsdf.inputs["Emission Strength"].default_value = 1.6


def inspect_scene(fbx_path: Path):
    """Collect exact inspection metrics from the imported FBX scene."""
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
    min_v = Vector((float("inf"), float("inf"), float("inf")))
    max_v = Vector((float("-inf"), float("-inf"), float("-inf")))

    for obj in visual_meshes:
        eval_obj = obj.evaluated_get(depsgraph)
        mesh = eval_obj.to_mesh()
        mesh.calc_loop_triangles()
        visual_tris += len(mesh.loop_triangles)
        mat_w = eval_obj.matrix_world
        for v in mesh.vertices:
            wp = mat_w @ v.co
            min_v.x = min(min_v.x, wp.x)
            min_v.y = min(min_v.y, wp.y)
            min_v.z = min(min_v.z, wp.z)
            max_v.x = max(max_v.x, wp.x)
            max_v.y = max(max_v.y, wp.y)
            max_v.z = max(max_v.z, wp.z)
        eval_obj.to_mesh_clear()

    for obj in collider_meshes:
        eval_obj = obj.evaluated_get(depsgraph)
        mesh = eval_obj.to_mesh()
        mesh.calc_loop_triangles()
        collider_tris += len(mesh.loop_triangles)
        eval_obj.to_mesh_clear()
        # Hide collider meshes from visual preview renders so they don't occlude the model
        obj.hide_render = True
        obj.hide_viewport = True

    if min_v.x == float("inf"):
        min_v = Vector((-0.5, -0.5, 0.0))
        max_v = Vector((0.5, 0.5, 1.0))

    size = max_v - min_v
    center = (min_v + max_v) * 0.5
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

    def make_area_light(name, direction, energy_scale, color, light_size_scale):
        light_data = bpy.data.lights.new(name=name, type="AREA")
        light_data.shape = "RECTANGLE"
        light_data.size = diag * light_size_scale
        light_data.size_y = diag * light_size_scale * 0.8
        light_data.color = color
        # Inverse-square falloff scales energy with dist^2
        light_data.energy = energy_scale * (dist ** 2)
        light_obj = bpy.data.objects.new(name=name, object_data=light_data)
        bpy.context.collection.objects.link(light_obj)
        pos = center + direction.normalized() * dist
        light_obj.location = pos
        look_dir = (center - pos).normalized()
        light_obj.rotation_euler = look_dir.to_track_quat("-Z", "Y").to_euler()
        return light_obj

    # Key light: front-right-high
    make_area_light("Preview_KeyLight", Vector((0.65, -0.85, 0.85)), 24.0, (1.0, 0.97, 0.93), 0.75)
    # Fill light: front-left-mid
    make_area_light("Preview_FillLight", Vector((-0.85, -0.55, 0.35)), 11.0, (0.86, 0.92, 1.0), 1.1)
    # Rim light: back-high to pop silhouettes off dark-gray studio backdrop
    make_area_light("Preview_RimLight", Vector((-0.35, 0.95, 0.70)), 18.0, (0.92, 0.96, 1.0), 0.8)

    # Subtle matte studio floor for grounded assets (min_z near 0)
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
    # Build camera basis from look-at quaternion (-Z forward, +Y up)
    rot_quat = (-d).to_track_quat("-Z", "Y")
    cam_right = rot_quat @ Vector((1.0, 0.0, 0.0))
    cam_up = rot_quat @ Vector((0.0, 1.0, 0.0))
    cam_fwd = -d  # camera forward into scene

    corners = [
        Vector((x, y, z))
        for x in (min_v.x, max_v.x)
        for y in (min_v.y, max_v.y)
        for z in (min_v.z, max_v.z)
    ]

    fov_x = 2.0 * math.atan(cam_obj.data.sensor_width / (2.0 * cam_obj.data.lens))
    fov_y = fov_x  # square panel (1:1 aspect)
    tan_x = math.tan(fov_x * 0.5)
    tan_y = math.tan(fov_y * 0.5)

    required_dist = 0.15
    for c in corners:
        rel = c - center
        rx = abs(rel.dot(cam_right))
        ry = abs(rel.dot(cam_up))
        rz = rel.dot(cam_fwd)  # positive = further from camera, negative = closer to camera
        dist_for_x = (rx * margin) / tan_x - rz
        dist_for_y = (ry * margin) / tan_y - rz
        required_dist = max(required_dist, dist_for_x, dist_for_y)

    cam_obj.location = center + d * required_dist
    cam_obj.rotation_euler = rot_quat.to_euler()
    cam_obj.data.clip_start = max(0.002, required_dist * 0.01)
    cam_obj.data.clip_end = max(100.0, required_dist * 10.0)


def apply_clay_wireframe_mode(visual_meshes, diag: float):
    """Switch all visual meshes to crisp Clay + dark Wireframe overlay for panel 4."""
    clay_mat = bpy.data.materials.new("Preview_ClayMat")
    if clay_mat.node_tree is None:
        clay_mat.use_nodes = True
    bsdf = clay_mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.48, 0.49, 0.52, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.72
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.20

    wire_mat = bpy.data.materials.new("Preview_WireMat")
    if wire_mat.node_tree is None:
        wire_mat.use_nodes = True
    w_bsdf = wire_mat.node_tree.nodes.get("Principled BSDF")
    if w_bsdf:
        w_bsdf.inputs["Base Color"].default_value = (0.04, 0.05, 0.06, 1.0)
        w_bsdf.inputs["Roughness"].default_value = 0.9
        if "Specular IOR Level" in w_bsdf.inputs:
            w_bsdf.inputs["Specular IOR Level"].default_value = 0.0

    wire_thickness = max(0.0005, min(0.008, diag * 0.0016))

    for obj in visual_meshes:
        obj.data.materials.clear()
        obj.data.materials.append(clay_mat)
        obj.data.materials.append(wire_mat)
        mod = obj.modifiers.new(name="Preview_Wireframe", type="WIREFRAME")
        mod.thickness = wire_thickness
        mod.offset = 0.45
        mod.use_replace = False
        mod.use_even_offset = True
        mod.use_boundary = True
        mod.material_offset = 1


def load_png_as_topdown_rgba(filepath: Path) -> np.ndarray:
    """Load a rendered PNG via Blender image API into a top-down (H, W, 4) float32 array."""
    img = bpy.data.images.load(str(filepath))
    w, h = img.size
    buf = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(buf)
    bpy.data.images.remove(img)
    arr = buf.reshape((h, w, 4))
    # Blender stores images bottom-to-top; flip vertically to top-down
    return np.flipud(arr).copy()


def save_topdown_rgba_as_png(arr_topdown: np.ndarray, out_path: Path):
    """Save a top-down (H, W, 4) float32 RGBA array as PNG via Blender image API."""
    h, w, _ = arr_topdown.shape
    flipped = np.flipud(np.clip(arr_topdown, 0.0, 1.0)).astype(np.float32)
    out_img = bpy.data.images.new(name=out_path.stem, width=w, height=h, alpha=True)
    out_img.pixels.foreach_set(flipped.ravel())
    out_img.filepath_raw = str(out_path)
    out_img.file_format = "PNG"
    out_img.save()
    bpy.data.images.remove(out_img)


def render_4angle_contact_sheet(fbx_path: Path, out_dir: Path, panel_size: int = 640):
    """Import an FBX, inspect it, render 4 angles, and save a labeled 2x2 contact sheet PNG."""
    reset_scene()
    configure_render_engine(panel_size)

    bpy.ops.import_scene.fbx(filepath=str(fbx_path))
    fix_imported_materials()

    metrics, visual_meshes, min_v, max_v, center, size = inspect_scene(fbx_path)
    add_studio_lighting(center, size, min_v)
    cam_obj = create_camera()

    # Camera directions (Blender Front = -Y, Left = -X, Up = +Z)
    views = [
        ("FRONT", Vector((0.0, -1.0, 0.04))),
        ("LEFT", Vector((-1.0, 0.0, 0.04))),
        ("3/4 PERSPECTIVE", Vector((0.68, -0.82, 0.40))),
        ("WIREFRAME / CLAY", Vector((0.68, -0.82, 0.40))),
    ]

    panels = []
    with tempfile.TemporaryDirectory(prefix="blender_preview_") as tmpdir:
        tmp_root = Path(tmpdir)
        for idx, (label, view_dir) in enumerate(views):
            if idx == 3:
                apply_clay_wireframe_mode(visual_meshes, max(size.length, 0.25))
            aim_camera_auto_frame(cam_obj, center, min_v, max_v, view_dir)
            panel_file = tmp_root / f"panel_{idx}.png"
            bpy.context.scene.render.filepath = str(panel_file)
            bpy.ops.render.render(write_still=True)
            arr = load_png_as_topdown_rgba(panel_file)
            draw_text(arr, label, x=14, y=14, scale=2)
            panels.append(arr)

    # Compose 2x2 grid with top header bar and subtle 4px grid dividers
    header_h = 46
    gap = 4
    total_w = panel_size * 2 + gap
    total_h = header_h + panel_size * 2 + gap

    canvas = np.zeros((total_h, total_w, 4), dtype=np.float32)
    canvas[:, :, :3] = np.array([0.055, 0.060, 0.068], dtype=np.float32)
    canvas[:, :, 3] = 1.0

    # Place 4 panels
    canvas[header_h:header_h + panel_size, 0:panel_size] = panels[0]
    canvas[header_h:header_h + panel_size, panel_size + gap:total_w] = panels[1]
    canvas[header_h + panel_size + gap:total_h, 0:panel_size] = panels[2]
    canvas[header_h + panel_size + gap:total_h, panel_size + gap:total_w] = panels[3]

    # Stamp header metadata bar
    sx, sy, sz = metrics["bbox_size_m"]
    header_txt = (
        f"{metrics['model_name']}  |  {metrics['visual_tris']} TRIS  |  "
        f"{metrics['bone_count']} BONES  |  {sx:.2f}X{sy:.2f}X{sz:.2f}M"
    )
    draw_text(canvas, header_txt, x=16, y=15, scale=2, bg_color=None)

    out_dir.mkdir(parents=True, exist_ok=True)
    out_path = out_dir / f"{metrics['model_name']}_4angle.png"
    save_topdown_rgba_as_png(canvas, out_path)

    metrics["preview_png"] = str(out_path.relative_to(PROJECT_ROOT)).replace("\\", "/") if out_path.is_relative_to(PROJECT_ROOT) else str(out_path)
    metrics["preview_bytes"] = out_path.stat().st_size if out_path.exists() else 0
    return metrics


def format_markdown_table(results):
    lines = [
        "| Model | Visual Tris | Meshes / Sub-meshes | Bones | Empty Sockets / Anchors | World BBox (W x D x H m) | Pivot Offset (from Bottom-Center) | Preview PNG |",
        "| :--- | ---: | :--- | ---: | :--- | :--- | :--- | :--- |",
    ]
    for r in results:
        meshes_str = ", ".join(r["mesh_names"])
        if r["collider_names"]:
            meshes_str += f" (+colliders: {', '.join(r['collider_names'])})"
        empties_str = ", ".join(r["empty_sockets"]) if r["empty_sockets"] else "-"
        sx, sy, sz = r["bbox_size_m"]
        ox, oy, oz = r["pivot_offset_from_bottom_center_m"]
        bbox_str = f"{sx:.3f} x {sy:.3f} x {sz:.3f}m (z: {r['bbox_min_m'][2]:.3f}..{r['bbox_max_m'][2]:.3f})"
        piv_str = f"({ox:+.3f}, {oy:+.3f}, {oz:+.3f})m"
        lines.append(
            f"| `{r['model_name']}` | {r['visual_tris']:,} | {meshes_str} | {r['bone_count']} | "
            f"{empties_str} | {bbox_str} | {piv_str} | `{r['preview_png']}` ({r['preview_bytes']:,} B) |"
        )
    return "\n".join(lines)


def parse_args():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = []

    parser = argparse.ArgumentParser(description="Render 4-angle FBX preview contact sheets & inspect metrics.")
    parser.add_argument("fbx_files", nargs="*", help="FBX file paths to render.")
    parser.add_argument("--batch-test", action="store_true", help="Render all 8 Phase 2A Test Batch FBX models.")
    parser.add_argument("--out-dir", type=str, default=str(DEFAULT_OUT_DIR), help="Output directory for PNG previews.")
    parser.add_argument("--panel-size", type=int, default=640, help="Resolution of each square panel (default 640).")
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
        # Default to batch test if --batch-test or no files specified
        for rel in DEFAULT_TEST_BATCH:
            targets.append(PROJECT_ROOT / rel)

    results = []
    missing = []
    for fbx_path in targets:
        if not fbx_path.exists():
            print(f"[WARN] Missing FBX: {fbx_path}", flush=True)
            missing.append(str(fbx_path))
            continue
        print(f"[INFO] Rendering 4-angle preview for: {fbx_path.name}", flush=True)
        metrics = render_4angle_contact_sheet(fbx_path, out_dir, panel_size=args.panel_size)
        results.append(metrics)
        print(
            f"[OK] {metrics['model_name']}: {metrics['visual_tris']} tris, "
            f"{metrics['bone_count']} bones, {len(metrics['empty_sockets'])} sockets -> {metrics['preview_png']}",
            flush=True,
        )

    report = {"rendered": results, "missing": missing}
    if args.json_out:
        json_path = Path(args.json_out)
        json_path.parent.mkdir(parents=True, exist_ok=True)
        json_path.write_text(json.dumps(report, indent=2), encoding="utf-8")

    print("\n=== INSPECTION_JSON_START ===")
    print(json.dumps(report, indent=2))
    print("=== INSPECTION_JSON_END ===\n")

    if results:
        print("=== INSPECTION_MARKDOWN_START ===")
        print(format_markdown_table(results))
        print("=== INSPECTION_MARKDOWN_END ===\n")

    if missing:
        sys.exit(2)


if __name__ == "__main__":
    main()
