"""
Phase 2B Full Animation Suite Builder (53 CSV Animation Clips)
==============================================================
Reads Contract/AssetRequests.csv and bakes/exports ALL 53 animation FBXs
under Assets/_Project/Art/Animations/ at 30 FPS, In-Place, Baked NLA:
  - 16 Group 1 FPS_Arms clips (21 bones + Socket_Phone_L + Socket_Item_R)
  - 37 Group 2 Humanoid NPC clips (34-bone rig from Pipeline/blender/Base_NPC.blend)

Run:
  "C:\\Program Files\\Blender Foundation\\Blender 5.3\\blender.exe" --background --python Pipeline/blender/build_animations.py
"""

import os
import sys
import csv
import math
import bpy

THIS_DIR = os.path.dirname(os.path.abspath(__file__))
if THIS_DIR not in sys.path:
    sys.path.insert(0, THIS_DIR)

import build_test_characters as btc
from build_test_characters import (
    PROJECT_ROOT,
    ANIMS_OUT_DIR,
    BASE_BLEND_OUT,
    export_fbx_unity,
    smoothstep,
)

TAU = 2.0 * math.pi


def set_rot(pb, name, rx, ry, rz):
    if name in pb:
        pb[name].rotation_euler = (rx, ry, rz)


def set_loc(pb, name, lx, ly, lz):
    if name in pb:
        pb[name].location = (lx, ly, lz)


def curl_hand(pb, side, amount):
    set_rot(pb, f"Thumb1.{side}",   0.45 * amount, (0.35 if side == "L" else -0.35) * amount, 0.0)
    set_rot(pb, f"Thumb2.{side}",   0.60 * amount, 0.0, 0.0)
    set_rot(pb, f"Index1.{side}",   1.10 * amount, 0.0, 0.0)
    set_rot(pb, f"Index2.{side}",   1.20 * amount, 0.0, 0.0)
    set_rot(pb, f"Fingers1.{side}", 1.15 * amount, 0.0, 0.0)
    set_rot(pb, f"Fingers2.{side}", 1.25 * amount, 0.0, 0.0)


# ---------------------------------------------------------------------------
# Generic NLA Baker (reuses existing armature in scene for speed!)
# ---------------------------------------------------------------------------
def bake_and_export_clip(arm_obj, anim_name, frame_end, pose_fn, out_fbx, root_bone_name):
    scene = bpy.context.scene
    scene.render.fps = 30
    scene.frame_start = 1
    scene.frame_end = frame_end

    # Clear previous animation data cleanly
    if arm_obj.animation_data:
        arm_obj.animation_data_clear()
    arm_obj.animation_data_create()

    action = bpy.data.actions.new(name=anim_name)
    arm_obj.animation_data.action = action

    for pb in arm_obj.pose.bones:
        pb.rotation_mode = 'XYZ'
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_euler = (0.0, 0.0, 0.0)

    for f in range(1, frame_end + 1):
        scene.frame_set(f)
        for pb in arm_obj.pose.bones:
            pb.location = (0.0, 0.0, 0.0)
            pb.rotation_euler = (0.0, 0.0, 0.0)
        pose_fn(f, frame_end, arm_obj.pose.bones)
        for pb in arm_obj.pose.bones:
            pb.keyframe_insert(data_path="rotation_euler", frame=f)
            if pb.name == root_bone_name:
                pb.keyframe_insert(data_path="location", frame=f)

    track = arm_obj.animation_data.nla_tracks.new()
    track.name = anim_name
    strip = track.strips.new(anim_name, 1, action)
    strip.frame_start = 1
    strip.frame_end = frame_end
    if hasattr(strip, "action_slot") and hasattr(arm_obj.animation_data, "action_slot"):
        if arm_obj.animation_data.action_slot is not None:
            strip.action_slot = arm_obj.animation_data.action_slot
    arm_obj.animation_data.action = None

    os.makedirs(os.path.dirname(out_fbx), exist_ok=True)
    export_fbx_unity(out_fbx, include_anim=True)

    # Clean up action to prevent bloat across 53 clips
    arm_obj.animation_data_clear()
    bpy.data.actions.remove(action)
    return {
        "file": os.path.basename(out_fbx),
        "frames": frame_end,
        "bones": len(arm_obj.data.bones),
        "bytes": os.path.getsize(out_fbx),
    }


# ---------------------------------------------------------------------------
# Group 1: FPS_Arms Animation Poses (16 clips)
# ---------------------------------------------------------------------------
def fps_idle(f, n, pb):
    ph = ((f - 1) / n) * TAU
    b = math.sin(ph)
    set_rot(pb, "UpperArm.L", -0.05 + 0.03 * b, 0.0, 0.02 * b)
    set_rot(pb, "UpperArm.R", -0.05 + 0.03 * b, 0.0, -0.02 * b)
    set_rot(pb, "LowerArm.L", 0.08 - 0.02 * b, 0.0, 0.0)
    set_rot(pb, "LowerArm.R", 0.08 - 0.02 * b, 0.0, 0.0)
    curl_hand(pb, "L", 0.25)
    curl_hand(pb, "R", 0.25)


def fps_holdbox_idle(f, n, pb):
    ph = ((f - 1) / n) * TAU
    b = math.sin(ph)
    for s, sx in (("L", 1.0), ("R", -1.0)):
        set_rot(pb, f"UpperArm.{s}", 0.22 + 0.02 * b, 0.0, -0.18 * sx)
        set_rot(pb, f"LowerArm.{s}", 0.45 - 0.02 * b, 0.0, 0.28 * sx)
        set_rot(pb, f"Hand.{s}", 0.05, 0.35 * sx, 0.0)
        curl_hand(pb, s, 0.65)


def fps_holdbox_walk(f, n, pb):
    ph = ((f - 1) / n) * TAU
    bob = math.sin(ph * 2.0)
    sway = math.sin(ph)
    set_loc(pb, "Root", 0.012 * sway, 0.0, 0.018 * bob)
    for s, sx in (("L", 1.0), ("R", -1.0)):
        set_rot(pb, f"UpperArm.{s}", 0.22 + 0.05 * bob, 0.03 * sway, -0.18 * sx)
        set_rot(pb, f"LowerArm.{s}", 0.45 - 0.04 * bob, 0.0, 0.28 * sx)
        set_rot(pb, f"Hand.{s}", 0.05, 0.35 * sx, 0.0)
        curl_hand(pb, s, 0.70)


def fps_interact_deposit(f, n, pb):
    t = (f - 1) / (n - 1)
    reach = math.sin(t * math.pi)
    release = smoothstep((t - 0.45) / 0.25)
    set_rot(pb, "UpperArm.R", 0.42 * reach, 0.0, -0.15 * reach)
    set_rot(pb, "LowerArm.R", 0.28 * reach, 0.0, -0.10 * reach)
    set_rot(pb, "Hand.R", -0.25 * reach, -0.20 * reach, 0.0)
    curl_hand(pb, "R", 0.75 * (1.0 - release))
    curl_hand(pb, "L", 0.20)


def fps_interact_knock(f, n, pb):
    if f <= 4:
        raise_env = smoothstep((f - 1) / 3.0)
    elif f <= 19:
        raise_env = 1.0
    else:
        raise_env = 1.0 - smoothstep((f - 19) / 5.0)
    beat = max([math.cos((abs(f - p) / 2.5) * (math.pi / 2.0)) ** 2
                for p in (6.0, 12.0, 18.0) if abs(f - p) < 2.5] + [0.0])
    windup = max([math.cos((abs(f - wp) / 2.0) * (math.pi / 2.0)) ** 2
                  for wp in (4.0, 9.0, 15.0) if abs(f - wp) < 2.0] + [0.0])
    set_rot(pb, "UpperArm.R", 0.48 * raise_env + 0.14 * beat - 0.10 * windup, 0.0, -0.18 * raise_env)
    set_rot(pb, "LowerArm.R", 0.65 * raise_env - 0.38 * beat + 0.24 * windup, 0.0, -0.12 * raise_env)
    set_rot(pb, "Hand.R", -0.12 * raise_env + 0.28 * beat - 0.15 * windup, -0.30 * raise_env, 0.0)
    curl_hand(pb, "R", 1.15 * raise_env)
    set_rot(pb, "UpperArm.L", -0.06 * raise_env - 0.03 * beat, 0.0, 0.0)


def fps_interact_use(f, n, pb):
    t = (f - 1) / (n - 1)
    push = math.sin(t * math.pi) ** 1.4
    set_rot(pb, "UpperArm.R", 0.38 * push, 0.0, -0.12 * push)
    set_rot(pb, "LowerArm.R", 0.22 * push, 0.0, -0.08 * push)
    set_rot(pb, "Hand.R", -0.10 * push, 0.0, 0.0)
    # Point index finger, curl others
    set_rot(pb, "Fingers1.R", 1.2 * push, 0.0, 0.0)
    set_rot(pb, "Fingers2.R", 1.3 * push, 0.0, 0.0)
    set_rot(pb, "Thumb1.R", 0.5 * push, -0.3 * push, 0.0)


def fps_mix_pour(f, n, pb):
    t = (f - 1) / (n - 1)
    lift = smoothstep(min(1.0, t / 0.25)) * (1.0 - smoothstep(max(0.0, (t - 0.75) / 0.25)))
    pour = math.sin(max(0.0, min(1.0, (t - 0.20) / 0.60)) * math.pi)
    shake = math.sin(t * TAU * 4.0) * 0.06 * pour
    set_rot(pb, "UpperArm.R", 0.45 * lift, 0.0, -0.20 * lift)
    set_rot(pb, "LowerArm.R", 0.35 * lift, 0.0, -0.15 * lift)
    set_rot(pb, "Hand.R", 0.10 * lift, -0.95 * pour + shake, 0.0)
    curl_hand(pb, "R", 0.85 * lift)
    set_rot(pb, "UpperArm.L", 0.15 * lift, 0.0, 0.12 * lift)
    curl_hand(pb, "L", 0.50 * lift)


def fps_pack_bag(f, n, pb):
    t = (f - 1) / (n - 1)
    env = math.sin(t * math.pi)
    scoop = math.sin(t * TAU * 2.0) * 0.28 * env
    # Left holds bag open, right scoops & seals
    set_rot(pb, "UpperArm.L", 0.30 * env, 0.0, 0.22 * env)
    set_rot(pb, "LowerArm.L", 0.42 * env, 0.0, 0.18 * env)
    curl_hand(pb, "L", 0.70 * env)
    set_rot(pb, "UpperArm.R", 0.32 * env + scoop * 0.4, 0.0, -0.22 * env)
    set_rot(pb, "LowerArm.R", 0.45 * env + scoop, 0.0, -0.20 * env)
    set_rot(pb, "Hand.R", -0.20 * env, -0.35 * env, 0.0)
    curl_hand(pb, "R", 0.80 * env)


def _apply_phone_hold_L(pb, s, sway=0.0):
    set_rot(pb, "UpperArm.L", -0.55 + 0.95 * s + sway * 0.02, 0.0, 0.15 * s)
    set_rot(pb, "LowerArm.L", 0.10 + 0.65 * s, 0.0, 0.25 * s)
    set_rot(pb, "Hand.L", -0.15 + 0.25 * s, -0.10 + 0.45 * s, 0.10 * s)
    curl_hand(pb, "L", 0.40 + 0.35 * min(1.0, s))


def fps_phone_idle(f, n, pb):
    ph = ((f - 1) / n) * TAU
    _apply_phone_hold_L(pb, 1.0, math.sin(ph))
    set_rot(pb, "UpperArm.R", -0.12 + 0.02 * math.sin(ph), 0.0, 0.0)


def fps_phone_raise(f, n, pb):
    if f <= 9:
        s = smoothstep((f - 1) / 8.0) * 1.12
    elif f == 10:
        s = 1.08
    else:
        s = 1.08 - 0.08 * smoothstep((f - 10) / 2.0)
    _apply_phone_hold_L(pb, s)
    set_rot(pb, "UpperArm.R", -0.12 * s, 0.0, 0.0)


def fps_phone_lower(f, n, pb):
    s = 1.0 - smoothstep((f - 1) / (n - 1))
    _apply_phone_hold_L(pb, s)
    set_rot(pb, "UpperArm.R", -0.12 * s, 0.0, 0.0)


def fps_phone_tap(f, n, pb):
    _apply_phone_hold_L(pb, 1.0)
    t = (f - 1) / (n - 1)
    tap = math.sin(t * math.pi) ** 2
    set_rot(pb, "UpperArm.R", 0.35 * tap, 0.0, -0.35 * tap)
    set_rot(pb, "LowerArm.R", 0.55 * tap, 0.0, -0.35 * tap)
    set_rot(pb, "Hand.R", -0.25 * tap, 0.0, 0.0)
    set_rot(pb, "Fingers1.R", 1.1 * tap, 0.0, 0.0)


def fps_phone_swipe(f, n, pb):
    _apply_phone_hold_L(pb, 1.0)
    t = (f - 1) / (n - 1)
    env = math.sin(t * math.pi)
    sweep = (t - 0.5) * 0.45
    set_rot(pb, "UpperArm.R", 0.32 * env, 0.0, -0.32 * env + sweep * 0.4)
    set_rot(pb, "LowerArm.R", 0.52 * env, 0.0, -0.30 * env + sweep)
    set_rot(pb, "Hand.R", -0.18 * env, 0.0, sweep * 0.5)


def fps_phone_toss_burner(f, n, pb):
    t = (f - 1) / (n - 1)
    if t < 0.45:
        # Snap shut with both hands
        p = smoothstep(t / 0.45)
        _apply_phone_hold_L(pb, 1.0)
        set_rot(pb, "UpperArm.R", 0.42 * p, 0.0, -0.35 * p)
        set_rot(pb, "LowerArm.R", 0.58 * p, 0.0, -0.32 * p)
        curl_hand(pb, "R", 0.90 * p)
    else:
        # Toss away forward-right
        p = smoothstep((t - 0.45) / 0.55)
        fling = math.sin(p * math.pi)
        set_rot(pb, "UpperArm.L", 0.40 * (1.0 - p) + 0.30 * fling, 0.0, 0.15 * (1.0 - p))
        set_rot(pb, "LowerArm.L", 0.75 * (1.0 - p) - 0.40 * fling, 0.0, 0.25 * (1.0 - p))
        curl_hand(pb, "L", 0.80 * (1.0 - p))
        set_rot(pb, "UpperArm.R", 0.42 * (1.0 - p), 0.0, -0.35 * (1.0 - p))


def fps_tool_harvest(f, n, pb):
    t = (f - 1) / (n - 1)
    env = math.sin(t * math.pi)
    snip = math.sin(t * TAU * 2.0) * 0.25 * env
    set_rot(pb, "UpperArm.R", 0.38 * env, 0.0, -0.15 * env)
    set_rot(pb, "LowerArm.R", 0.32 * env, 0.0, -0.10 * env)
    set_rot(pb, "Hand.R", -0.15 * env + snip, -0.25 * env, 0.0)
    curl_hand(pb, "R", 0.85 * env + 0.25 * max(0.0, snip))


def fps_tool_watering(f, n, pb):
    ph = ((f - 1) / n) * TAU
    sway = math.sin(ph)
    set_rot(pb, "UpperArm.R", 0.35, 0.0, -0.15 + 0.18 * sway)
    set_rot(pb, "LowerArm.R", 0.28, 0.0, -0.10 + 0.12 * sway)
    set_rot(pb, "Hand.R", -0.35 - 0.10 * math.cos(ph), -0.55, 0.0)
    curl_hand(pb, "R", 0.90)


FPS_CLIP_SPECS = {
    "FPS_Idle":              (60, fps_idle),
    "FPS_HoldBox_Idle":      (60, fps_holdbox_idle),
    "FPS_HoldBox_Walk":      (30, fps_holdbox_walk),
    "FPS_Interact_Deposit":  (20, fps_interact_deposit),
    "FPS_Interact_Knock":    (24, fps_interact_knock),
    "FPS_Interact_Use":      (18, fps_interact_use),
    "FPS_Mix_Pour":          (30, fps_mix_pour),
    "FPS_Pack_Bag":          (28, fps_pack_bag),
    "FPS_Phone_Idle":        (60, fps_phone_idle),
    "FPS_Phone_Lower":       (12, fps_phone_lower),
    "FPS_Phone_Raise":       (12, fps_phone_raise),
    "FPS_Phone_Swipe":       (12, fps_phone_swipe),
    "FPS_Phone_Tap":         (10, fps_phone_tap),
    "FPS_Phone_TossBurner":  (22, fps_phone_toss_burner),
    "FPS_Tool_Harvest":      (24, fps_tool_harvest),
    "FPS_Tool_Watering":     (36, fps_tool_watering),
}


# ---------------------------------------------------------------------------
# Group 2: Humanoid NPC Animation Poses (37 clips)
# Note: Bind pose is A-Pose (arms ~35 deg down). Lowering arms to sides is ~+0.70 rad Z/roll.
# ---------------------------------------------------------------------------
def relax_arms(pb, factor=1.0):
    set_rot(pb, "UpperArm.L", 0.0, 0.0, -0.68 * factor)
    set_rot(pb, "UpperArm.R", 0.0, 0.0,  0.68 * factor)
    set_rot(pb, "LowerArm.L", 0.18 * factor, 0.0, 0.0)
    set_rot(pb, "LowerArm.R", 0.18 * factor, 0.0, 0.0)


def npc_idle(f, n, pb):
    ph = ((f - 1) / n) * TAU
    b = math.sin(ph)
    relax_arms(pb, 1.0)
    set_loc(pb, "Hips", 0.0, 0.0, 0.008 * b)
    set_rot(pb, "Spine", 0.02 * b, 0.0, 0.02 * math.sin(ph * 0.5))
    set_rot(pb, "Chest", 0.03 * b, 0.0, 0.0)
    set_rot(pb, "Head", -0.02 * b, 0.08 * math.sin(ph), 0.0)
    set_rot(pb, "UpperArm.L", 0.04 * b, 0.0, -0.68)
    set_rot(pb, "UpperArm.R", 0.04 * b, 0.0,  0.68)


def npc_walk(f, n, pb):
    ph = ((f - 1) / n) * TAU
    s = math.sin(ph)
    c = math.cos(ph)
    set_loc(pb, "Hips", 0.0, 0.0, 0.025 * abs(s) - 0.012)
    set_rot(pb, "Hips", 0.04, 0.08 * s, 0.04 * c)
    set_rot(pb, "Spine", 0.03, -0.06 * s, 0.0)
    set_rot(pb, "Chest", 0.02, -0.06 * s, 0.0)
    # Legs (in-place walk cycle)
    set_rot(pb, "UpperLeg.L",  0.48 * s, 0.0, 0.0)
    set_rot(pb, "LowerLeg.L", -0.45 * max(0.0, -c) - 0.08, 0.0, 0.0)
    set_rot(pb, "Foot.L",      0.18 * c, 0.0, 0.0)
    set_rot(pb, "UpperLeg.R", -0.48 * s, 0.0, 0.0)
    set_rot(pb, "LowerLeg.R", -0.45 * max(0.0, c) - 0.08, 0.0, 0.0)
    set_rot(pb, "Foot.R",     -0.18 * c, 0.0, 0.0)
    # Opposite arm swing
    set_rot(pb, "UpperArm.L", -0.38 * s, 0.0, -0.68)
    set_rot(pb, "LowerArm.L",  0.22 + 0.15 * max(0.0, -s), 0.0, 0.0)
    set_rot(pb, "UpperArm.R",  0.38 * s, 0.0,  0.68)
    set_rot(pb, "LowerArm.R",  0.22 + 0.15 * max(0.0, s), 0.0, 0.0)


def npc_run(f, n, pb):
    ph = ((f - 1) / n) * TAU
    s = math.sin(ph)
    c = math.cos(ph)
    set_loc(pb, "Hips", 0.0, 0.0, 0.045 * abs(s) - 0.02)
    set_rot(pb, "Hips", 0.14, 0.12 * s, 0.05 * c)
    set_rot(pb, "Spine", 0.10, -0.10 * s, 0.0)
    set_rot(pb, "Head", -0.12, 0.0, 0.0)
    set_rot(pb, "UpperLeg.L",  0.82 * s, 0.0, 0.0)
    set_rot(pb, "LowerLeg.L", -0.95 * max(0.0, -c) - 0.15, 0.0, 0.0)
    set_rot(pb, "UpperLeg.R", -0.82 * s, 0.0, 0.0)
    set_rot(pb, "LowerLeg.R", -0.95 * max(0.0, c) - 0.15, 0.0, 0.0)
    set_rot(pb, "UpperArm.L", -0.75 * s, 0.0, -0.62)
    set_rot(pb, "LowerArm.L",  1.05, 0.0, 0.0)
    set_rot(pb, "UpperArm.R",  0.75 * s, 0.0,  0.62)
    set_rot(pb, "LowerArm.R",  1.05, 0.0, 0.0)
    curl_hand(pb, "L", 0.9)
    curl_hand(pb, "R", 0.9)


def npc_carry_idle(f, n, pb):
    ph = ((f - 1) / n) * TAU
    b = math.sin(ph)
    set_rot(pb, "Spine", -0.06 + 0.02 * b, 0.0, 0.0)
    set_rot(pb, "UpperArm.L", 0.55, 0.0, -0.42)
    set_rot(pb, "LowerArm.L", 0.85, 0.0,  0.22)
    set_rot(pb, "UpperArm.R", 0.55, 0.0,  0.42)
    set_rot(pb, "LowerArm.R", 0.85, 0.0, -0.22)
    curl_hand(pb, "L", 0.7)
    curl_hand(pb, "R", 0.7)


def npc_carry_walk(f, n, pb):
    npc_walk(f, n, pb)
    npc_carry_idle(f, n, pb)


def npc_phone_hold(f, n, pb):
    ph = ((f - 1) / n) * TAU
    b = math.sin(ph)
    relax_arms(pb, 1.0)
    set_rot(pb, "Head", 0.25 + 0.03 * b, 0.12, 0.0)
    set_rot(pb, "UpperArm.L", 0.65, 0.0, -0.35)
    set_rot(pb, "LowerArm.L", 1.05, 0.0,  0.30)
    set_rot(pb, "Hand.L", 0.15, 0.40, 0.0)
    curl_hand(pb, "L", 0.75)
    # Occasional tap with right hand
    tap = max(0.0, math.sin(ph * 2.0)) ** 3
    set_rot(pb, "UpperArm.R", 0.45 * tap, 0.0, 0.68 - 0.35 * tap)
    set_rot(pb, "LowerArm.R", 0.20 + 0.75 * tap, 0.0, -0.25 * tap)


def npc_door_open_greet(f, n, pb):
    t = (f - 1) / (n - 1)
    relax_arms(pb, 1.0)
    if t < 0.5:
        p = smoothstep(t / 0.5)
        # Reach knob & pull door open
        set_rot(pb, "Spine", 0.08 * p, -0.15 * p, 0.0)
        set_rot(pb, "UpperArm.R", 0.75 * p, 0.0, 0.68 - 0.40 * p)
        set_rot(pb, "LowerArm.R", 0.35 * p, 0.0, 0.0)
        curl_hand(pb, "R", 0.8 * p)
    else:
        p = smoothstep((t - 0.5) / 0.5)
        wave = math.sin(p * math.pi)
        # Step back & welcoming nod + wave
        set_rot(pb, "Spine", 0.08 * (1.0 - p), 0.10 * wave, 0.0)
        set_rot(pb, "Head", 0.22 * math.sin(p * TAU), 0.0, 0.0)
        set_rot(pb, "UpperArm.R", 0.75 * (1.0 - p) + 0.95 * wave, 0.0, 0.28 + 0.35 * (1.0 - wave))
        set_rot(pb, "LowerArm.R", 0.35 + 0.65 * wave, 0.0, 0.25 * math.sin(p * TAU * 2.0))


def npc_door_peek_suspicious(f, n, pb):
    t = (f - 1) / (n - 1)
    lean = math.sin(t * math.pi) ** 0.7
    scan = math.sin(t * TAU * 1.5) * lean
    relax_arms(pb, 1.0)
    set_rot(pb, "Spine", 0.26 * lean, 0.12 * lean, 0.0)
    set_rot(pb, "Chest", 0.18 * lean, 0.0, 0.0)
    set_rot(pb, "Head", -0.22 * lean, 0.32 * scan, 0.08 * lean)
    set_rot(pb, "UpperArm.R", 0.55 * lean, 0.0, 0.68 - 0.30 * lean)
    set_rot(pb, "LowerArm.R", 0.65 * lean, 0.0, 0.0)


def npc_interact_depot(f, n, pb):
    t = (f - 1) / (n - 1)
    env = math.sin(t * math.pi)
    relax_arms(pb, 1.0)
    set_rot(pb, "Spine", 0.30 * env, 0.0, 0.0)
    set_rot(pb, "UpperArm.R", 0.85 * env, 0.0, 0.68 - 0.45 * env)
    set_rot(pb, "LowerArm.R", 0.45 * env, 0.0, 0.0)
    set_rot(pb, "UpperArm.L", 0.55 * env, 0.0, -0.68 + 0.35 * env)
    curl_hand(pb, "R", 0.75 * env)


def npc_operate_machine(f, n, pb):
    ph = ((f - 1) / n) * TAU
    l_act = math.sin(ph)
    r_act = math.sin(ph + math.pi * 0.65)
    set_rot(pb, "Spine", 0.10, 0.05 * l_act, 0.0)
    set_rot(pb, "Head", 0.15, 0.12 * l_act, 0.0)
    set_rot(pb, "UpperArm.L", 0.65 + 0.18 * l_act, 0.0, -0.35)
    set_rot(pb, "LowerArm.L", 0.60 + 0.22 * l_act, 0.0, 0.15)
    set_rot(pb, "UpperArm.R", 0.65 + 0.18 * r_act, 0.0,  0.35)
    set_rot(pb, "LowerArm.R", 0.60 + 0.22 * r_act, 0.0, -0.15)
    curl_hand(pb, "L", 0.65)
    curl_hand(pb, "R", 0.65)


def npc_pack_table(f, n, pb):
    ph = ((f - 1) / n) * TAU
    s = math.sin(ph)
    set_rot(pb, "Spine", 0.22 + 0.04 * s, 0.0, 0.0)
    set_rot(pb, "Head", 0.28, 0.08 * s, 0.0)
    set_rot(pb, "UpperArm.L", 0.72 + 0.15 * s, 0.0, -0.28)
    set_rot(pb, "LowerArm.L", 0.70 - 0.15 * s, 0.0, 0.22)
    set_rot(pb, "UpperArm.R", 0.72 - 0.15 * s, 0.0,  0.28)
    set_rot(pb, "LowerArm.R", 0.70 + 0.15 * s, 0.0, -0.22)
    curl_hand(pb, "L", 0.75)
    curl_hand(pb, "R", 0.75)


def npc_water_plant(f, n, pb):
    ph = ((f - 1) / n) * TAU
    sway = math.sin(ph)
    relax_arms(pb, 1.0)
    set_rot(pb, "Spine", 0.16, 0.12 * sway, 0.0)
    set_rot(pb, "Head", 0.22, 0.15 * sway, 0.0)
    set_rot(pb, "UpperArm.R", 0.70, 0.0, 0.30 + 0.18 * sway)
    set_rot(pb, "LowerArm.R", 0.45, 0.0, -0.15 * sway)
    set_rot(pb, "Hand.R", -0.45, -0.35, 0.0)
    curl_hand(pb, "R", 0.85)


def npc_tired_slouch(f, n, pb):
    ph = ((f - 1) / n) * TAU
    sigh = math.sin(ph)
    relax_arms(pb, 1.0)
    set_loc(pb, "Hips", 0.0, 0.0, -0.02 + 0.01 * sigh)
    set_rot(pb, "Spine", 0.20 + 0.05 * sigh, 0.0, 0.0)
    set_rot(pb, "Chest", 0.18 + 0.04 * sigh, 0.0, 0.0)
    set_rot(pb, "Head", 0.30 + 0.06 * sigh, 0.0, 0.06)
    set_rot(pb, "Shoulder.L", 0.0, 0.0, -0.15)
    set_rot(pb, "Shoulder.R", 0.0, 0.0,  0.15)


def npc_surrender(f, n, pb):
    t = smoothstep(min(1.0, (f - 1) / (n * 0.55)))
    set_loc(pb, "Hips", 0.0, 0.0, -0.08 * t)
    set_rot(pb, "UpperLeg.L", 0.25 * t, 0.0, 0.0)
    set_rot(pb, "LowerLeg.L", -0.45 * t, 0.0, 0.0)
    set_rot(pb, "UpperLeg.R", 0.25 * t, 0.0, 0.0)
    set_rot(pb, "LowerLeg.R", -0.45 * t, 0.0, 0.0)
    set_rot(pb, "UpperArm.L", 0.25 * t, 0.0, 0.72 * t)
    set_rot(pb, "LowerArm.L", 0.85 * t, 0.0, 0.15 * t)
    set_rot(pb, "UpperArm.R", 0.25 * t, 0.0, -0.72 * t)
    set_rot(pb, "LowerArm.R", 0.85 * t, 0.0, -0.15 * t)


# 8 Special NPC Signature Idles (75f loops)
def special_broker_terminal(f, n, pb):
    ph = ((f - 1) / n) * TAU
    s = math.sin(ph)
    relax_arms(pb, 1.0)
    set_rot(pb, "Head", 0.18 + 0.04 * s, 0.22 * math.sin(ph * 0.5), 0.0)
    set_rot(pb, "UpperArm.L", 0.62, 0.0, -0.35)
    set_rot(pb, "LowerArm.L", 0.95, 0.0,  0.28)
    curl_hand(pb, "L", 0.70)
    set_rot(pb, "UpperArm.R", 0.20 + 0.15 * max(0.0, s), 0.0, 0.55)
    set_rot(pb, "LowerArm.R", 0.55 + 0.25 * max(0.0, s), 0.0, -0.20)


def special_vip_ledger(f, n, pb):
    ph = ((f - 1) / n) * TAU
    puff = max(0.0, math.sin(ph)) ** 2
    relax_arms(pb, 1.0)
    set_rot(pb, "Chest", -0.05, 0.08 * math.sin(ph), 0.0)
    set_rot(pb, "Head", -0.06 + 0.06 * puff, -0.10 * math.sin(ph), 0.0)
    # Right hand raises cigar toward mouth & back
    set_rot(pb, "UpperArm.R", 0.35 + 0.55 * puff, 0.0, 0.45 - 0.25 * puff)
    set_rot(pb, "LowerArm.R", 0.65 + 0.65 * puff, 0.0, -0.25 * puff)
    # Left hand rests authoritatively near belt
    set_rot(pb, "UpperArm.L", 0.18, 0.0, -0.52)
    set_rot(pb, "LowerArm.L", 0.55, 0.0, 0.25)


def special_smuggler_manifest(f, n, pb):
    ph = ((f - 1) / n) * TAU
    s = math.sin(ph)
    relax_arms(pb, 1.0)
    set_rot(pb, "Spine", 0.04, 0.08 * s, 0.03 * s)
    set_rot(pb, "Head", 0.14, 0.14 * s, 0.0)
    set_rot(pb, "UpperArm.R", 0.58, 0.0, 0.38)
    set_rot(pb, "LowerArm.R", 0.85, 0.0, -0.22)
    set_rot(pb, "UpperArm.L", 0.22 + 0.08 * s, 0.0, -0.58)


def special_gang_boss(f, n, pb):
    ph = ((f - 1) / n) * TAU
    sway = math.sin(ph)
    relax_arms(pb, 1.0)
    set_rot(pb, "Hips", 0.0, 0.08 * sway, 0.05 * sway)
    set_rot(pb, "Spine", -0.06, -0.08 * sway, -0.04 * sway)
    set_rot(pb, "Head", -0.08, 0.14 * sway, 0.06 * sway)
    # Right arm rests bat/baton over shoulder
    set_rot(pb, "UpperArm.R", 0.55 + 0.06 * sway, 0.0, 0.25)
    set_rot(pb, "LowerArm.R", 1.25, 0.0, -0.15)
    curl_hand(pb, "R", 0.95)


def special_corporate_audit(f, n, pb):
    ph = ((f - 1) / n) * TAU
    adj = max(0.0, math.sin(ph)) ** 3
    relax_arms(pb, 1.0)
    set_rot(pb, "Head", 0.06 * adj, 0.10 * math.sin(ph), 0.0)
    # Left hand adjusts glasses
    set_rot(pb, "UpperArm.L", 0.15 + 0.85 * adj, 0.0, -0.60 + 0.35 * adj)
    set_rot(pb, "LowerArm.L", 0.25 + 1.05 * adj, 0.0, 0.25 * adj)
    # Right hand holds briefcase steadily
    set_rot(pb, "UpperArm.R", 0.05, 0.0, 0.65)
    curl_hand(pb, "R", 0.90)


def special_captain_radio(f, n, pb):
    ph = ((f - 1) / n) * TAU
    talk = max(0.0, math.sin(ph)) ** 2
    relax_arms(pb, 1.0)
    set_rot(pb, "Head", -0.04, 0.28 * math.sin(ph * 0.5), 0.0)
    set_rot(pb, "UpperArm.R", 0.35 + 0.55 * talk, 0.0, 0.45 - 0.25 * talk)
    set_rot(pb, "LowerArm.R", 0.60 + 0.65 * talk, 0.0, -0.20 * talk)
    curl_hand(pb, "R", 0.85)


def special_detective_dossier(f, n, pb):
    ph = ((f - 1) / n) * TAU
    sip = max(0.0, math.sin(ph)) ** 3
    relax_arms(pb, 1.0)
    set_rot(pb, "Head", 0.15 - 0.18 * sip, 0.12 * math.sin(ph), 0.0)
    # Left holds dossier
    set_rot(pb, "UpperArm.L", 0.52, 0.0, -0.40)
    set_rot(pb, "LowerArm.L", 0.85, 0.0, 0.25)
    # Right raises coffee cup to sip
    set_rot(pb, "UpperArm.R", 0.35 + 0.55 * sip, 0.0, 0.48 - 0.25 * sip)
    set_rot(pb, "LowerArm.R", 0.65 + 0.65 * sip, 0.0, -0.25 * sip)


def special_story_mentor(f, n, pb):
    ph = ((f - 1) / n) * TAU
    b = math.sin(ph)
    # Thoughtful arms-crossed mentor stance
    set_rot(pb, "Spine", 0.03 * b, 0.0, 0.0)
    set_rot(pb, "Head", 0.08 * math.sin(ph), 0.10 * math.cos(ph), 0.04)
    set_rot(pb, "UpperArm.L", 0.45, 0.0, -0.45)
    set_rot(pb, "LowerArm.L", 1.10, 0.0,  0.55)
    set_rot(pb, "UpperArm.R", 0.48, 0.0,  0.45)
    set_rot(pb, "LowerArm.R", 1.12, 0.0, -0.55)


HUMANOID_CLIP_SPECS = {
    "NPC_Idle":                    (60, npc_idle),
    "ANIM_NPC_Idle":               (60, npc_idle),
    "NPC_Walk":                    (30, npc_walk),
    "NPC_Run":                     (20, npc_run),
    "NPC_Carry_Idle":              (60, npc_carry_idle),
    "ANIM_NPC_Carry":              (60, npc_carry_idle),
    "NPC_Carry_Walk":              (30, npc_carry_walk),
    "NPC_Phone_Hold_UpperBody":    (60, npc_phone_hold),
    "ANIM_NPC_Phone_Hold_UpperBody": (60, npc_phone_hold),
    "NPC_Door_Open_Greet":         (36, npc_door_open_greet),
    "NPC_Door_Peek_Suspicious":    (36, npc_door_peek_suspicious),
    "NPC_Interact_Depot":          (30, npc_interact_depot),
    "ANIM_NPC_Interact_Depot":     (30, npc_interact_depot),
    "NPC_Operate_Machine":         (48, npc_operate_machine),
    "ANIM_NPC_Operate_Machine":    (48, npc_operate_machine),
    "NPC_Pack_Table":              (40, npc_pack_table),
    "ANIM_NPC_Pack_Table":         (40, npc_pack_table),
    "NPC_Water_Plant":             (45, npc_water_plant),
    "ANIM_NPC_Water_Plant":        (45, npc_water_plant),
    "NPC_Tired_Slouch":            (60, npc_tired_slouch),
    "NPC_Surrender_Arrested":      (36, npc_surrender),
    # 8 Special NPC Signature Idles (both NPC_Idle_* and ANIM_Special_*_Idle)
    "NPC_Idle_Broker_Terminal":    (75, special_broker_terminal),
    "ANIM_Special_Fixer_Idle":     (75, special_broker_terminal),
    "NPC_Idle_VIP_Ledger":         (75, special_vip_ledger),
    "ANIM_Special_Mafia_Idle":     (75, special_vip_ledger),
    "NPC_Idle_Smuggler_Manifest":  (75, special_smuggler_manifest),
    "ANIM_Special_Cartel_Idle":    (75, special_smuggler_manifest),
    "NPC_Idle_Gang_Boss":          (75, special_gang_boss),
    "ANIM_Special_Street_Idle":    (75, special_gang_boss),
    "NPC_Idle_Corporate_Audit":    (75, special_corporate_audit),
    "ANIM_Special_Corp_Idle":      (75, special_corporate_audit),
    "NPC_Idle_Captain_Radio":      (75, special_captain_radio),
    "ANIM_Special_Dock_Idle":      (75, special_captain_radio),
    "NPC_Idle_Detective_Dossier":  (75, special_detective_dossier),
    "ANIM_Special_Cop_Idle":       (75, special_detective_dossier),
    "NPC_Idle_Story_Mentor":       (75, special_story_mentor),
    "ANIM_Special_Story_Idle":     (75, special_story_mentor),
}


# ---------------------------------------------------------------------------
# V5 Phase 2B Extended 93 Humanoid Animation Poses (30 FPS, In-Place, NLA)
# ---------------------------------------------------------------------------
def _v5_walk_dir(f, n, pb, fwd_sign=1.0, strafe_sign=0.0, stride=0.58, arm_swing=0.45):
    ph = ((f - 1) / n) * TAU
    s = math.sin(ph)
    c = math.cos(ph)
    set_loc(pb, "Hips", 0.0, 0.0, abs(s) * 0.028)
    set_rot(pb, "Hips", 0.04 * fwd_sign, 0.06 * s, 0.05 * c)
    set_rot(pb, "Spine", 0.03 * fwd_sign, -0.05 * s, 0.0)
    set_rot(pb, "UpperLeg.L",  stride * fwd_sign * s, 0.0,  0.22 * strafe_sign * s)
    set_rot(pb, "UpperLeg.R", -stride * fwd_sign * s, 0.0, -0.22 * strafe_sign * s)
    set_rot(pb, "LowerLeg.L",  max(0.0, -c) * 0.65, 0.0, 0.0)
    set_rot(pb, "LowerLeg.R",  max(0.0,  c) * 0.65, 0.0, 0.0)
    set_rot(pb, "UpperArm.L", -arm_swing * s, 0.0, -0.62)
    set_rot(pb, "UpperArm.R",  arm_swing * s, 0.0,  0.62)
    set_rot(pb, "LowerArm.L",  0.35 + max(0.0, -s) * 0.28, 0.0, 0.0)
    set_rot(pb, "LowerArm.R",  0.35 + max(0.0,  s) * 0.28, 0.0, 0.0)


def v5_turn_in_place(side):
    def fn(f, n, pb):
        t = (f - 1) / max(n - 1, 1)
        ph = t * TAU
        s = math.sin(ph)
        set_rot(pb, "Hips", 0.0, 0.18 * side * math.sin(t * math.pi), 0.0)
        set_rot(pb, "Spine", 0.0, 0.25 * side * math.sin(t * math.pi), 0.0)
        set_rot(pb, "Head", 0.0, 0.35 * side * math.sin(t * math.pi), 0.0)
        set_rot(pb, "UpperLeg.L",  0.25 * max(0.0, s), 0.0, 0.0)
        set_rot(pb, "UpperLeg.R",  0.25 * max(0.0, -s), 0.0, 0.0)
        set_rot(pb, "UpperArm.L", 0.08, 0.0, -0.65)
        set_rot(pb, "UpperArm.R", 0.08, 0.0,  0.65)
    return fn


def v5_crouch(walking=False):
    def fn(f, n, pb):
        ph = ((f - 1) / n) * TAU
        s = math.sin(ph) if walking else math.sin(ph) * 0.15
        set_loc(pb, "Hips", 0.0, 0.0, -0.26 + abs(s) * 0.02)
        set_rot(pb, "Spine", 0.28, 0.0, 0.0)
        set_rot(pb, "Chest", 0.18, 0.0, 0.0)
        set_rot(pb, "Head", -0.32, 0.0, 0.0)
        set_rot(pb, "UpperLeg.L", -0.85 + (0.42 * s if walking else 0.0), 0.0, 0.0)
        set_rot(pb, "UpperLeg.R", -0.85 - (0.42 * s if walking else 0.0), 0.0, 0.0)
        set_rot(pb, "LowerLeg.L",  1.25, 0.0, 0.0)
        set_rot(pb, "LowerLeg.R",  1.25, 0.0, 0.0)
        set_rot(pb, "UpperArm.L", 0.22 - (0.25 * s if walking else 0.0), 0.0, -0.58)
        set_rot(pb, "UpperArm.R", 0.22 + (0.25 * s if walking else 0.0), 0.0,  0.58)
        set_rot(pb, "LowerArm.L", 0.65, 0.0, 0.0)
        set_rot(pb, "LowerArm.R", 0.65, 0.0, 0.0)
    return fn


def v5_airborne(mode):
    def fn(f, n, pb):
        t = (f - 1) / max(n - 1, 1)
        if mode == "jump":
            z = math.sin(t * math.pi) * 0.18
            set_loc(pb, "Hips", 0.0, 0.0, z)
            set_rot(pb, "UpperLeg.L", -0.55 * math.sin(t * math.pi), 0.0, 0.0)
            set_rot(pb, "LowerLeg.L",  0.85 * math.sin(t * math.pi), 0.0, 0.0)
            set_rot(pb, "UpperLeg.R", -0.35 * math.sin(t * math.pi), 0.0, 0.0)
            set_rot(pb, "UpperArm.L",  0.75 * math.sin(t * math.pi), 0.0, -0.40)
            set_rot(pb, "UpperArm.R",  0.75 * math.sin(t * math.pi), 0.0,  0.40)
        elif mode == "fall":
            s = math.sin(t * TAU)
            set_rot(pb, "Spine", 0.12, 0.0, 0.0)
            set_rot(pb, "UpperLeg.L", -0.35 + 0.08 * s, 0.0, 0.0)
            set_rot(pb, "UpperLeg.R", -0.20 - 0.08 * s, 0.0, 0.0)
            set_rot(pb, "LowerLeg.L", 0.65, 0.0, 0.0)
            set_rot(pb, "UpperArm.L", 0.95 + 0.15 * s, 0.0, -0.20)
            set_rot(pb, "UpperArm.R", 0.95 - 0.15 * s, 0.0,  0.20)
        else:
            depth = 0.24 if mode == "heavy" else 0.12
            dip = math.sin(t * math.pi)
            set_loc(pb, "Hips", 0.0, 0.0, -depth * dip)
            set_rot(pb, "Spine", depth * 1.4 * dip, 0.0, 0.0)
            set_rot(pb, "UpperLeg.L", -depth * 2.8 * dip, 0.0, 0.0)
            set_rot(pb, "UpperLeg.R", -depth * 2.8 * dip, 0.0, 0.0)
            set_rot(pb, "LowerLeg.L",  depth * 4.2 * dip, 0.0, 0.0)
            set_rot(pb, "LowerLeg.R",  depth * 4.2 * dip, 0.0, 0.0)
            set_rot(pb, "UpperArm.L", 0.25 * dip, 0.0, -0.55)
            set_rot(pb, "UpperArm.R", 0.25 * dip, 0.0,  0.55)
    return fn


def v5_vehicle_pose(kind):
    def fn(f, n, pb):
        ph = ((f - 1) / n) * TAU
        s = math.sin(ph)
        t = (f - 1) / max(n - 1, 1)
        if kind in ("skate_ride", "skate_push", "skate_brake", "skate_ollie", "skate_bail"):
            set_rot(pb, "Hips", 0.08, 0.65, 0.0)
            set_rot(pb, "Spine", 0.14, -0.35, 0.0)
            set_rot(pb, "Head", -0.08, -0.30, 0.0)
            set_rot(pb, "UpperArm.L", 0.20 + 0.18 * s, 0.0, -0.25)
            set_rot(pb, "UpperArm.R", 0.20 - 0.18 * s, 0.0,  0.25)
            if kind == "skate_push":
                set_rot(pb, "UpperLeg.R", 0.55 * s, 0.0, 0.0)
                set_rot(pb, "LowerLeg.R", max(0.0, -s) * 0.75, 0.0, 0.0)
            elif kind == "skate_ollie":
                pop = math.sin(t * math.pi)
                set_loc(pb, "Hips", 0.0, 0.0, 0.22 * pop)
                set_rot(pb, "UpperLeg.L", -0.75 * pop, 0.0, 0.0)
                set_rot(pb, "UpperLeg.R", -0.55 * pop, 0.0, 0.0)
            elif kind == "skate_bail":
                set_rot(pb, "Hips", 0.85 * t, 0.4 * t, 0.5 * t)
                set_rot(pb, "UpperArm.L", 1.2 * t, 0.0, -0.1)
                set_rot(pb, "UpperArm.R", 1.2 * t, 0.0,  0.1)
        elif kind in ("scooter_push", "scooter_ride", "scooter_brake", "scooter_bail", "bike_ride"):
            lean = 0.25 if kind == "bike_ride" else 0.12
            set_rot(pb, "Spine", lean, 0.0, 0.0)
            set_rot(pb, "UpperArm.L", 0.82, 0.0, -0.38)
            set_rot(pb, "UpperArm.R", 0.82, 0.0,  0.38)
            set_rot(pb, "LowerArm.L", 0.35, 0.0,  0.12)
            set_rot(pb, "LowerArm.R", 0.35, 0.0, -0.12)
            curl_hand(pb, "L", 0.9)
            curl_hand(pb, "R", 0.9)
            if kind == "bike_ride":
                set_loc(pb, "Hips", 0.0, 0.0, -0.16)
                set_rot(pb, "UpperLeg.L", -0.65 + 0.38 * s, 0.0, 0.0)
                set_rot(pb, "UpperLeg.R", -0.65 - 0.38 * s, 0.0, 0.0)
                set_rot(pb, "LowerLeg.L",  0.85 - 0.35 * s, 0.0, 0.0)
                set_rot(pb, "LowerLeg.R",  0.85 + 0.35 * s, 0.0, 0.0)
            elif kind == "scooter_push":
                set_rot(pb, "UpperLeg.R", 0.55 * s, 0.0, 0.0)
            elif kind == "scooter_bail":
                set_rot(pb, "Hips", 0.80 * t, 0.0, 0.35 * t)
        elif kind in ("car_drive", "boat_steer", "heli_pilot"):
            # Seated steering / piloting
            set_loc(pb, "Hips", 0.0, 0.0, -0.34)
            set_rot(pb, "UpperLeg.L", -1.42, 0.0, 0.08)
            set_rot(pb, "UpperLeg.R", -1.42, 0.0, -0.08)
            set_rot(pb, "LowerLeg.L",  1.32, 0.0, 0.0)
            set_rot(pb, "LowerLeg.R",  1.32, 0.0, 0.0)
            steer = 0.16 * s
            set_rot(pb, "UpperArm.L", 0.85 + steer, 0.0, -0.38)
            set_rot(pb, "UpperArm.R", 0.85 - steer, 0.0,  0.38)
            set_rot(pb, "LowerArm.L", 0.45, 0.0,  0.18)
            set_rot(pb, "LowerArm.R", 0.45, 0.0, -0.18)
            curl_hand(pb, "L", 0.9)
            curl_hand(pb, "R", 0.9)
        else:
            # Car open door / enter / ignition / exit
            p = math.sin(t * math.pi)
            set_loc(pb, "Hips", 0.0, 0.0, -0.22 * p if kind in ("car_enter", "car_exit") else 0.0)
            set_rot(pb, "Spine", 0.18 * p, 0.25 * p, 0.0)
            set_rot(pb, "UpperArm.R", 0.65 * p, 0.0, 0.45 - 0.25 * p)
            set_rot(pb, "LowerArm.R", 0.55 * p, 0.0, 0.0)
            curl_hand(pb, "R", 0.8 * p)
    return fn


def v5_hold_profile(profile, walking=False):
    def fn(f, n, pb):
        if walking:
            _v5_walk_dir(f, n, pb, fwd_sign=1.0, stride=0.52, arm_swing=0.22)
        else:
            ph = ((f - 1) / n) * TAU
            set_rot(pb, "Spine", 0.02 * math.sin(ph), 0.0, 0.0)
            set_rot(pb, "UpperArm.L", 0.05, 0.0, -0.65)
            set_rot(pb, "UpperArm.R", 0.05, 0.0,  0.65)
        if profile in ("small", "tool", "drink"):
            pitch = 0.62 if profile == "drink" else 0.45
            set_rot(pb, "UpperArm.R", pitch, 0.0, 0.45)
            set_rot(pb, "LowerArm.R", 0.92 if profile == "drink" else 0.72, 0.0, -0.15)
            curl_hand(pb, "R", 0.95)
        elif profile == "bag":
            set_rot(pb, "UpperArm.R", 0.08, 0.0, 0.62)
            set_rot(pb, "LowerArm.R", 0.22, 0.0, 0.0)
            curl_hand(pb, "R", 1.0)
        elif profile == "rod":
            set_rot(pb, "UpperArm.R", 0.58, 0.0, 0.35)
            set_rot(pb, "LowerArm.R", 0.75, 0.0, -0.18)
            set_rot(pb, "UpperArm.L", 0.52, 0.0, -0.35)
            set_rot(pb, "LowerArm.L", 0.78, 0.0,  0.22)
            curl_hand(pb, "R", 0.95)
            curl_hand(pb, "L", 0.85)
    return fn


def v5_action_pose(kind):
    def fn(f, n, pb):
        t = (f - 1) / max(n - 1, 1)
        ph = t * TAU
        s = math.sin(ph)
        p = math.sin(t * math.pi)
        relax_arms(pb, 1.0)
        if kind in ("pickup_low", "plant_seed", "pour_soil"):
            set_loc(pb, "Hips", 0.0, 0.0, -0.22 * p)
            set_rot(pb, "Spine", 0.55 * p, 0.0, 0.0)
            set_rot(pb, "UpperLeg.L", -0.65 * p, 0.0, 0.0)
            set_rot(pb, "LowerLeg.L",  0.95 * p, 0.0, 0.0)
            set_rot(pb, "UpperArm.R", 0.85 * p, 0.0, 0.35)
            set_rot(pb, "LowerArm.R", 0.45 * p, 0.0, 0.0)
            curl_hand(pb, "R", 0.9 * p)
        elif kind in ("pickup_mid", "coop_handoff", "pay_wallet", "apply_label", "heat_seal"):
            set_rot(pb, "Spine", 0.14 * p, 0.0, 0.0)
            set_rot(pb, "UpperArm.R", 0.75 * p, 0.0, 0.35)
            set_rot(pb, "LowerArm.R", 0.65 * p, 0.0, -0.15 * p)
            set_rot(pb, "UpperArm.L", 0.45 * p, 0.0, -0.45)
            curl_hand(pb, "R", 0.85)
        elif kind == "throw":
            wind = math.sin(t * TAU)
            set_rot(pb, "Spine", 0.15 * wind, -0.35 * wind, 0.0)
            set_rot(pb, "UpperArm.R", 1.35 * p, 0.0, 0.25)
            set_rot(pb, "LowerArm.R", 0.85 * (1.0 - t), 0.0, 0.0)
        elif kind in ("stir_mix", "distill_valve", "burp_jar", "cook_pan", "cashier"):
            set_rot(pb, "Spine", 0.12, 0.08 * s, 0.0)
            set_rot(pb, "UpperArm.R", 0.62 + 0.16 * s, 0.0, 0.35 + 0.12 * math.cos(ph))
            set_rot(pb, "LowerArm.R", 0.85 + 0.14 * math.cos(ph), 0.0, -0.22)
            set_rot(pb, "UpperArm.L", 0.50, 0.0, -0.42)
            set_rot(pb, "LowerArm.L", 0.78, 0.0,  0.18)
            curl_hand(pb, "R", 0.9)
        elif kind in ("press_lever", "hang_dry", "refill_can"):
            set_rot(pb, "UpperArm.R", 0.95 * p + 0.25, 0.0, 0.30)
            set_rot(pb, "LowerArm.R", 0.55 * (1.0 - 0.4 * p), 0.0, 0.0)
            curl_hand(pb, "R", 0.95)
        elif kind in ("fish_cast", "fish_wait", "fish_yank", "fish_reel", "fish_trophy", "fish_miss"):
            amp = 1.15 if kind in ("fish_cast", "fish_yank") else 0.25
            set_rot(pb, "Spine", -0.15 * p if kind == "fish_yank" else 0.08, 0.0, 0.0)
            set_rot(pb, "UpperArm.R", 0.65 + amp * p, 0.0, 0.28)
            set_rot(pb, "LowerArm.R", 0.65 + 0.25 * s, 0.0, -0.18)
            set_rot(pb, "UpperArm.L", 0.55, 0.0, -0.35)
            set_rot(pb, "LowerArm.L", 0.78 + (0.35 * s if kind == "fish_reel" else 0.0), 0.0, 0.22)
            curl_hand(pb, "R", 0.95)
            curl_hand(pb, "L", 0.90)
        elif kind in ("consume", "eat_drink"):
            set_rot(pb, "Head", -0.14 * p, 0.0, 0.0)
            set_rot(pb, "UpperArm.R", 0.35 + 0.85 * p, 0.0, 0.42 - 0.25 * p)
            set_rot(pb, "LowerArm.R", 0.55 + 0.85 * p, 0.0, -0.28 * p)
            curl_hand(pb, "R", 0.85)
        elif kind == "react_blink":
            set_rot(pb, "Head", 0.08 * s, 0.28 * math.sin(ph * 2.0), 0.10 * s)
        elif kind == "stagger":
            set_loc(pb, "Hips", 0.06 * s, 0.0, -0.05 * abs(s))
            set_rot(pb, "Spine", 0.14 * math.cos(ph), 0.18 * s, 0.18 * s)
            set_rot(pb, "UpperArm.L", 0.35, 0.0, -0.25 + 0.15 * s)
            set_rot(pb, "UpperArm.R", 0.35, 0.0,  0.25 - 0.15 * s)
        elif kind in ("sit", "barber_sit"):
            set_loc(pb, "Hips", 0.0, 0.0, -0.38)
            set_rot(pb, "UpperLeg.L", -1.48, 0.0, 0.06)
            set_rot(pb, "UpperLeg.R", -1.48, 0.0, -0.06)
            set_rot(pb, "LowerLeg.L",  1.42, 0.0, 0.0)
            set_rot(pb, "LowerLeg.R",  1.42, 0.0, 0.0)
            set_rot(pb, "Head", 0.03 * s, 0.10 * s, 0.0)
        elif kind == "sleep":
            set_loc(pb, "Hips", 0.0, 0.0, -0.68)
            set_rot(pb, "Hips", -1.55, 0.0, 0.0)
            set_rot(pb, "Spine", 0.03 * s, 0.0, 0.0)
        elif kind in ("talk_a", "talk_b", "argue", "story_explain", "story_warn"):
            vig = 1.6 if kind in ("argue", "story_warn") else 1.0
            set_rot(pb, "Head", 0.08 * vig * s, 0.14 * math.cos(ph), 0.0)
            set_rot(pb, "UpperArm.R", 0.48 + 0.28 * vig * s, 0.0, 0.35)
            set_rot(pb, "LowerArm.R", 0.85 + 0.22 * math.cos(ph), 0.0, -0.22)
            set_rot(pb, "UpperArm.L", 0.38 - 0.22 * vig * s, 0.0, -0.40)
            set_rot(pb, "LowerArm.L", 0.72, 0.0, 0.20)
        elif kind == "sweep":
            set_rot(pb, "Spine", 0.22, 0.24 * s, 0.0)
            set_rot(pb, "UpperArm.R", 0.65, 0.0, 0.35 + 0.22 * s)
            set_rot(pb, "UpperArm.L", 0.55, 0.0, -0.35 + 0.22 * s)
            curl_hand(pb, "R", 0.9)
            curl_hand(pb, "L", 0.9)
        elif kind == "basket_carry":
            set_rot(pb, "UpperArm.L", 0.55, 0.0, -0.42)
            set_rot(pb, "UpperArm.R", 0.55, 0.0,  0.42)
            set_rot(pb, "LowerArm.L", 0.88, 0.0,  0.22)
            set_rot(pb, "LowerArm.R", 0.88, 0.0, -0.22)
            curl_hand(pb, "L", 0.9)
            curl_hand(pb, "R", 0.9)
        elif kind == "try_clothes":
            set_rot(pb, "Hips", 0.0, 0.45 * s, 0.0)
            set_rot(pb, "UpperArm.L", 0.25, 0.0, -0.35)
            set_rot(pb, "UpperArm.R", 0.25, 0.0,  0.35)
        elif kind == "startle":
            set_loc(pb, "Hips", 0.0, 0.08 * p, -0.06 * p)
            set_rot(pb, "Spine", -0.18 * p, 0.0, 0.0)
            set_rot(pb, "UpperArm.L", 0.95 * p, 0.0, -0.25)
            set_rot(pb, "UpperArm.R", 0.95 * p, 0.0,  0.25)
        elif kind == "handcuffed":
            set_rot(pb, "Spine", 0.14, 0.0, 0.0)
            set_rot(pb, "UpperArm.L", -0.35, 0.0, -0.58)
            set_rot(pb, "UpperArm.R", -0.35, 0.0,  0.58)
            set_rot(pb, "LowerArm.L",  0.85, 0.0, -0.42)
            set_rot(pb, "LowerArm.R",  0.85, 0.0,  0.42)
        elif kind == "wave":
            set_rot(pb, "UpperArm.R", 1.35, 0.0, 0.20)
            set_rot(pb, "LowerArm.R", 0.85 + 0.35 * math.sin(ph * 2.0), 0.0, -0.25)
        elif kind == "laugh":
            set_rot(pb, "Spine", -0.12 - 0.08 * abs(s), 0.0, 0.0)
            set_rot(pb, "Head", -0.18 - 0.10 * abs(s), 0.0, 0.0)
            set_rot(pb, "UpperArm.L", 0.45, 0.0, -0.45)
            set_rot(pb, "UpperArm.R", 0.45, 0.0,  0.45)
        elif kind == "thumbs_up":
            set_rot(pb, "UpperArm.R", 0.72 * p + 0.20, 0.0, 0.35)
            set_rot(pb, "LowerArm.R", 0.85 * p, 0.0, -0.15)
            curl_hand(pb, "R", 0.95)
            set_rot(pb, "Thumb1.R", -0.35, 0.0, 0.0)
            set_rot(pb, "Thumb2.R", 0.0, 0.0, 0.0)
        elif kind == "door_slam":
            set_rot(pb, "Spine", 0.15 * p, -0.35 * p, 0.0)
            set_rot(pb, "UpperArm.R", 0.95 * p, 0.0, 0.25)
            set_rot(pb, "LowerArm.R", 0.35 * p, 0.0, 0.0)
    return fn


V5_HUMANOID_CLIP_SPECS = {
    # Locomotion (15)
    "ANIM_Locomotion_Walk_F":       (30, lambda f, n, pb: _v5_walk_dir(f, n, pb, 1.0, 0.0, 0.56, 0.42)),
    "ANIM_Locomotion_Walk_B":       (30, lambda f, n, pb: _v5_walk_dir(f, n, pb, -0.85, 0.0, 0.48, 0.35)),
    "ANIM_Locomotion_Walk_L":       (30, lambda f, n, pb: _v5_walk_dir(f, n, pb, 0.15, 1.0, 0.35, 0.25)),
    "ANIM_Locomotion_Walk_R":       (30, lambda f, n, pb: _v5_walk_dir(f, n, pb, 0.15, -1.0, 0.35, 0.25)),
    "ANIM_Locomotion_Run_F":        (22, lambda f, n, pb: _v5_walk_dir(f, n, pb, 1.0, 0.0, 0.88, 0.78)),
    "ANIM_Locomotion_Sprint_F":     (18, lambda f, n, pb: _v5_walk_dir(f, n, pb, 1.0, 0.0, 1.08, 0.95)),
    "ANIM_Locomotion_TurnInPlace_L": (24, v5_turn_in_place(1.0)),
    "ANIM_Locomotion_TurnInPlace_R": (24, v5_turn_in_place(-1.0)),
    "ANIM_Locomotion_Crouch_Idle":  (60, v5_crouch(False)),
    "ANIM_Locomotion_Crouch_Walk":  (32, v5_crouch(True)),
    "ANIM_Locomotion_Jump":         (24, v5_airborne("jump")),
    "ANIM_Locomotion_Fall":         (30, v5_airborne("fall")),
    "ANIM_Locomotion_Land_Light":   (18, v5_airborne("light")),
    "ANIM_Locomotion_Land_Heavy":   (24, v5_airborne("heavy")),
    "ANIM_Locomotion_StairClimb":   (28, lambda f, n, pb: _v5_walk_dir(f, n, pb, 1.0, 0.0, 0.78, 0.45)),
    # Vehicles (17)
    "ANIM_Veh_Skate_Push":          (28, v5_vehicle_pose("skate_push")),
    "ANIM_Veh_Skate_Ride":          (48, v5_vehicle_pose("skate_ride")),
    "ANIM_Veh_Skate_Brake":         (24, v5_vehicle_pose("skate_brake")),
    "ANIM_Veh_Skate_Ollie":         (24, v5_vehicle_pose("skate_ollie")),
    "ANIM_Veh_Skate_Bail":          (30, v5_vehicle_pose("skate_bail")),
    "ANIM_Veh_Scooter_Push":        (28, v5_vehicle_pose("scooter_push")),
    "ANIM_Veh_Scooter_Ride":        (48, v5_vehicle_pose("scooter_ride")),
    "ANIM_Veh_Scooter_Brake":       (24, v5_vehicle_pose("scooter_brake")),
    "ANIM_Veh_Scooter_Bail":        (30, v5_vehicle_pose("scooter_bail")),
    "ANIM_Veh_Bike_Ride":           (28, v5_vehicle_pose("bike_ride")),
    "ANIM_Veh_Car_OpenDoor":        (24, v5_vehicle_pose("car_open")),
    "ANIM_Veh_Car_Enter":           (30, v5_vehicle_pose("car_enter")),
    "ANIM_Veh_Car_Ignition":        (24, v5_vehicle_pose("car_ignition")),
    "ANIM_Veh_Car_Drive":           (60, v5_vehicle_pose("car_drive")),
    "ANIM_Veh_Car_Exit":            (30, v5_vehicle_pose("car_exit")),
    "ANIM_Veh_Boat_Steer":          (60, v5_vehicle_pose("boat_steer")),
    "ANIM_Veh_Heli_Pilot":          (60, v5_vehicle_pose("heli_pilot")),
    # Hold Profiles & Interactions (14)
    "ANIM_Hold_OneHandSmall_Idle":  (60, v5_hold_profile("small", False)),
    "ANIM_Hold_OneHandSmall_Walk":  (30, v5_hold_profile("small", True)),
    "ANIM_Hold_OneHandTool_Idle":   (60, v5_hold_profile("tool", False)),
    "ANIM_Hold_OneHandTool_Walk":   (30, v5_hold_profile("tool", True)),
    "ANIM_Hold_Bag_Idle":           (60, v5_hold_profile("bag", False)),
    "ANIM_Hold_Bag_Walk":           (30, v5_hold_profile("bag", True)),
    "ANIM_Hold_Drink_Idle":         (60, v5_hold_profile("drink", False)),
    "ANIM_Hold_Drink_Walk":         (30, v5_hold_profile("drink", True)),
    "ANIM_Hold_Rod_Idle":           (60, v5_hold_profile("rod", False)),
    "ANIM_Hold_Rod_Walk":           (30, v5_hold_profile("rod", True)),
    "ANIM_Interact_Pickup_Low":     (28, v5_action_pose("pickup_low")),
    "ANIM_Interact_Pickup_Mid":     (24, v5_action_pose("pickup_mid")),
    "ANIM_Interact_Throw":          (24, v5_action_pose("throw")),
    "ANIM_Interact_CoopHandoff":    (30, v5_action_pose("coop_handoff")),
    # Production & Farming (10)
    "ANIM_Prod_PourSoil":           (36, v5_action_pose("pour_soil")),
    "ANIM_Prod_PlantSeed":          (32, v5_action_pose("plant_seed")),
    "ANIM_Prod_RefillWaterCan":     (36, v5_action_pose("refill_can")),
    "ANIM_Prod_HangDry":            (36, v5_action_pose("hang_dry")),
    "ANIM_Prod_BurpCureJar":        (32, v5_action_pose("burp_jar")),
    "ANIM_Prod_StirMix":            (40, v5_action_pose("stir_mix")),
    "ANIM_Prod_PressLever":         (30, v5_action_pose("press_lever")),
    "ANIM_Prod_DistillValve":       (36, v5_action_pose("distill_valve")),
    "ANIM_Prod_HeatSeal":           (30, v5_action_pose("heat_seal")),
    "ANIM_Prod_ApplyLabel":         (28, v5_action_pose("apply_label")),
    # Fishing & Self-Use (9)
    "ANIM_Fish_Cast":               (30, v5_action_pose("fish_cast")),
    "ANIM_Fish_Wait":               (60, v5_action_pose("fish_wait")),
    "ANIM_Fish_HookYank":           (22, v5_action_pose("fish_yank")),
    "ANIM_Fish_ReelTug":            (32, v5_action_pose("fish_reel")),
    "ANIM_Fish_TrophyHold":         (48, v5_action_pose("fish_trophy")),
    "ANIM_Fish_Miss":               (28, v5_action_pose("fish_miss")),
    "ANIM_SelfUse_Consume":         (36, v5_action_pose("consume")),
    "ANIM_SelfUse_ReactBlink":      (24, v5_action_pose("react_blink")),
    "ANIM_SelfUse_Stagger":         (40, v5_action_pose("stagger")),
    # City Life, Shopping, Law & Emotes (18)
    "ANIM_Life_BasketCarry":        (30, v5_action_pose("basket_carry")),
    "ANIM_Life_PayWallet":          (30, v5_action_pose("pay_wallet")),
    "ANIM_Life_TryClothes":         (48, v5_action_pose("try_clothes")),
    "ANIM_Life_BarberSit":          (60, v5_action_pose("barber_sit")),
    "ANIM_Life_EatDrink":           (40, v5_action_pose("eat_drink")),
    "ANIM_Life_CookPan":            (36, v5_action_pose("cook_pan")),
    "ANIM_Life_Sit":                (60, v5_action_pose("sit")),
    "ANIM_Life_Sleep":              (60, v5_action_pose("sleep")),
    "ANIM_Life_Talk_A":             (48, v5_action_pose("talk_a")),
    "ANIM_Life_Talk_B":             (48, v5_action_pose("talk_b")),
    "ANIM_Life_Argue":              (48, v5_action_pose("argue")),
    "ANIM_Life_Sweep":              (40, v5_action_pose("sweep")),
    "ANIM_Life_Cashier":            (40, v5_action_pose("cashier")),
    "ANIM_Law_Startle":             (24, v5_action_pose("startle")),
    "ANIM_Law_Handcuffed":          (48, v5_action_pose("handcuffed")),
    "ANIM_Emote_Wave":              (36, v5_action_pose("wave")),
    "ANIM_Emote_Laugh":             (40, v5_action_pose("laugh")),
    "ANIM_Emote_ThumbsUp":          (30, v5_action_pose("thumbs_up")),
    # V5 Boss, Story & Door Special Idles (10)
    "NPC_Broker_Idle_Paranoid":     (60, special_broker_terminal),
    "NPC_Boss_Idle_Aristocrat":     (60, special_vip_ledger),
    "NPC_Boss_Idle_Enforcer":       (60, special_smuggler_manifest),
    "NPC_Boss_Idle_Street":         (60, special_gang_boss),
    "NPC_Boss_Idle_Corporate":      (60, special_corporate_audit),
    "NPC_Boss_Idle_Dock":           (60, special_captain_radio),
    "NPC_CorruptCop_Idle":          (60, special_detective_dossier),
    "NPC_Story_Explain":            (48, v5_action_pose("story_explain")),
    "NPC_Story_Warn":               (48, v5_action_pose("story_warn")),
    "NPC_Door_Slam_Angry":          (24, v5_action_pose("door_slam")),
}
HUMANOID_CLIP_SPECS.update(V5_HUMANOID_CLIP_SPECS)


def main():
    csv_path = os.path.join(PROJECT_ROOT, "Contract", "AssetRequests.csv")
    with open(csv_path, encoding="utf-8") as f:
        rows = [r for r in csv.DictReader(f) if "Art/Animations/" in r["outputPath"].replace("\\", "/")]

    # Only build pending or missing clips (preserve already-ready Phase 2A/existing clips!)
    pending_rows = [
        r for r in rows
        if r["status"] != "ready" or not os.path.exists(os.path.join(PROJECT_ROOT, r["outputPath"]))
    ]
    fps_rows = [r for r in pending_rows if r["assetId"] in FPS_CLIP_SPECS]
    hum_rows = [r for r in pending_rows if r["assetId"] in HUMANOID_CLIP_SPECS]
    unhandled = [r["assetId"] for r in pending_rows
                 if r["assetId"] not in FPS_CLIP_SPECS and r["assetId"] not in HUMANOID_CLIP_SPECS]
    if unhandled:
        raise ValueError(f"Unhandled animation assetIds in CSV: {unhandled}")

    os.makedirs(ANIMS_OUT_DIR, exist_ok=True)
    report = []

    if fps_rows:
        fps_arm, _ = btc.build_fps_arms_scene()
        for r in fps_rows:
            aid = r["assetId"]
            out_fbx = os.path.join(PROJECT_ROOT, r["outputPath"].replace("/", os.sep))
            frames, fn = FPS_CLIP_SPECS[aid]
            report.append(bake_and_export_clip(fps_arm, aid, frames, fn, out_fbx, "Root"))

    if hum_rows:
        v2_blend = os.path.join(PROJECT_ROOT, "Pipeline", "blender", "Base_NPC_V2.blend")
        blend_src = v2_blend if os.path.exists(v2_blend) else BASE_BLEND_OUT
        bpy.ops.wm.open_mainfile(filepath=blend_src)
        hum_arm = bpy.data.objects["Armature_Humanoid"]
        # Export animation-only cleanly without shape-key modifier conflicts
        for r in hum_rows:
            aid = r["assetId"]
            out_fbx = os.path.join(PROJECT_ROOT, r["outputPath"].replace("/", os.sep))
            frames, fn = HUMANOID_CLIP_SPECS[aid]
            report.append(bake_and_export_clip(hum_arm, aid, frames, fn, out_fbx, "Hips"))

    missing = [
        r["outputPath"] for r in rows
        if not os.path.exists(os.path.join(PROJECT_ROOT, r["outputPath"]))
        or os.path.getsize(os.path.join(PROJECT_ROOT, r["outputPath"])) == 0
    ]
    print(f"\n=== V5 PHASE 2B ANIMATIONS COMPLETE: baked {len(report)} pending, total on disk {len(rows) - len(missing)}/{len(rows)} ===")
    assert len(missing) == 0, f"Missing animation FBXs: {missing[:10]}"


if __name__ == "__main__":
    main()
