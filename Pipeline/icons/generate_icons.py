#!/usr/bin/env python3
"""
Phase 2B 2D Icons, Faction Crests & NPC Portraits Generator
Generates 100% of Assets/_Project/Art/Icons/*.png (269 files, 256x256 RGBA PNG)
listed in Contract/AssetRequests.csv using pure Python 3.12 stdlib (no PIL required).
"""

from __future__ import annotations

import csv
import hashlib
import json
import math
import os
import struct
import sys
import time
import zlib
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
from typing import Dict, List, Optional, Sequence, Tuple

SIZE = 256
ROOT = Path(__file__).resolve().parents[2]
CSV_PATH = ROOT / "Contract" / "AssetRequests.csv"
DATA_DIR = ROOT / "Assets" / "_Project" / "Data"

RGBA = Tuple[int, int, int, int]
RGB = Tuple[int, int, int]


# ---------------------------------------------------------------------------
# Pure-stdlib Anti-Aliased 2D Rasterizer + PNG Encoder
# ---------------------------------------------------------------------------

def clamp(v: float, lo: float, hi: float) -> float:
    return lo if v < lo else (hi if v > hi else v)


def lerp(a: float, b: float, t: float) -> float:
    return a + (b - a) * t


def lerp_rgb(c0: RGB, c1: RGB, t: float) -> RGB:
    t = clamp(t, 0.0, 1.0)
    return (
        int(c0[0] + (c1[0] - c0[0]) * t),
        int(c0[1] + (c1[1] - c0[1]) * t),
        int(c0[2] + (c1[2] - c0[2]) * t),
    )


def darken(c: RGB, f: float = 0.72) -> RGB:
    return (int(c[0] * f), int(c[1] * f), int(c[2] * f))


def lighten(c: RGB, f: float = 0.28) -> RGB:
    return (
        int(c[0] + (255 - c[0]) * f),
        int(c[1] + (255 - c[1]) * f),
        int(c[2] + (255 - c[2]) * f),
    )


def rgba(c: RGB, a: int = 255) -> RGBA:
    return (c[0], c[1], c[2], a)


def _blend_pixel(buf: bytearray, idx: int, sr: int, sg: int, sb: int, sa: float) -> None:
    if sa <= 0.001:
        return
    if sa >= 0.999:
        buf[idx] = sr
        buf[idx + 1] = sg
        buf[idx + 2] = sb
        buf[idx + 3] = 255
        return
    da = buf[idx + 3] / 255.0
    out_a = sa + da * (1.0 - sa)
    if out_a <= 1e-6:
        return
    inv = (1.0 - sa) * da
    buf[idx] = int((sr * sa + buf[idx] * inv) / out_a)
    buf[idx + 1] = int((sg * sa + buf[idx + 1] * inv) / out_a)
    buf[idx + 2] = int((sb * sa + buf[idx + 2] * inv) / out_a)
    buf[idx + 3] = int(out_a * 255.0 + 0.5)


class Canvas:
    __slots__ = ("w", "h", "buf")

    def __init__(self, w: int = SIZE, h: int = SIZE) -> None:
        self.w = w
        self.h = h
        self.buf = bytearray(w * h * 4)

    def fill_rounded_rect(
        self,
        x0: float,
        y0: float,
        x1: float,
        y1: float,
        r: float,
        color: RGBA,
        grad_bottom: Optional[RGBA] = None,
    ) -> None:
        w, h, buf = self.w, self.h, self.buf
        cx = (x0 + x1) * 0.5
        cy = (y0 + y1) * 0.5
        hx = max(0.0, (x1 - x0) * 0.5 - r)
        hy = max(0.0, (y1 - y0) * 0.5 - r)
        ix0 = max(0, int(math.floor(x0 - 1)))
        iy0 = max(0, int(math.floor(y0 - 1)))
        ix1 = min(w - 1, int(math.ceil(x1 + 1)))
        iy1 = min(h - 1, int(math.ceil(y1 + 1)))
        sr, sg, sb, sa_base = color
        sa_f = sa_base / 255.0
        span_y = max(1.0, y1 - y0)
        for y in range(iy0, iy1 + 1):
            py = y + 0.5
            dy = abs(py - cy) - hy
            dy_p = dy if dy > 0.0 else 0.0
            if grad_bottom is not None:
                t = clamp((py - y0) / span_y, 0.0, 1.0)
                cr = int(sr + (grad_bottom[0] - sr) * t)
                cg = int(sg + (grad_bottom[1] - sg) * t)
                cb = int(sb + (grad_bottom[2] - sb) * t)
                ca_f = (sa_base + (grad_bottom[3] - sa_base) * t) / 255.0
            else:
                cr, cg, cb, ca_f = sr, sg, sb, sa_f
            row = y * w * 4
            for x in range(ix0, ix1 + 1):
                dx = abs(x + 0.5 - cx) - hx
                dx_p = dx if dx > 0.0 else 0.0
                if dx_p > 0.0 and dy_p > 0.0:
                    d = math.hypot(dx_p, dy_p) - r
                else:
                    d = (dx if dx > dy else dy) - r
                if d < 0.75:
                    cov = 1.0 if d <= -0.75 else (0.75 - d) / 1.5
                    _blend_pixel(buf, row + x * 4, cr, cg, cb, cov * ca_f)

    def stroke_rounded_rect(
        self,
        x0: float,
        y0: float,
        x1: float,
        y1: float,
        r: float,
        width: float,
        color: RGBA,
    ) -> None:
        w, h, buf = self.w, self.h, self.buf
        cx = (x0 + x1) * 0.5
        cy = (y0 + y1) * 0.5
        hx = max(0.0, (x1 - x0) * 0.5 - r)
        hy = max(0.0, (y1 - y0) * 0.5 - r)
        hw = width * 0.5
        pad = hw + 2.0
        ix0 = max(0, int(math.floor(x0 - pad)))
        iy0 = max(0, int(math.floor(y0 - pad)))
        ix1 = min(w - 1, int(math.ceil(x1 + pad)))
        iy1 = min(h - 1, int(math.ceil(y1 + pad)))
        sr, sg, sb, sa_base = color
        sa_f = sa_base / 255.0
        for y in range(iy0, iy1 + 1):
            dy = abs(y + 0.5 - cy) - hy
            dy_p = dy if dy > 0.0 else 0.0
            row = y * w * 4
            for x in range(ix0, ix1 + 1):
                dx = abs(x + 0.5 - cx) - hx
                dx_p = dx if dx > 0.0 else 0.0
                if dx_p > 0.0 and dy_p > 0.0:
                    d = math.hypot(dx_p, dy_p) - r
                else:
                    d = (dx if dx > dy else dy) - r
                ad = abs(d) - hw
                if ad < 0.75:
                    cov = 1.0 if ad <= -0.75 else (0.75 - ad) / 1.5
                    _blend_pixel(buf, row + x * 4, sr, sg, sb, cov * sa_f)

    def fill_circle(
        self,
        cx: float,
        cy: float,
        r: float,
        color: RGBA,
        grad_bottom: Optional[RGBA] = None,
    ) -> None:
        w, h, buf = self.w, self.h, self.buf
        ix0 = max(0, int(math.floor(cx - r - 1.5)))
        iy0 = max(0, int(math.floor(cy - r - 1.5)))
        ix1 = min(w - 1, int(math.ceil(cx + r + 1.5)))
        iy1 = min(h - 1, int(math.ceil(cy + r + 1.5)))
        sr, sg, sb, sa_base = color
        sa_f = sa_base / 255.0
        inv_2r = 0.5 / max(1.0, r)
        for y in range(iy0, iy1 + 1):
            py = y + 0.5
            dy = py - cy
            dy2 = dy * dy
            if grad_bottom is not None:
                t = clamp((dy + r) * inv_2r, 0.0, 1.0)
                cr = int(sr + (grad_bottom[0] - sr) * t)
                cg = int(sg + (grad_bottom[1] - sg) * t)
                cb = int(sb + (grad_bottom[2] - sb) * t)
                ca_f = (sa_base + (grad_bottom[3] - sa_base) * t) / 255.0
            else:
                cr, cg, cb, ca_f = sr, sg, sb, sa_f
            row = y * w * 4
            for x in range(ix0, ix1 + 1):
                dx = x + 0.5 - cx
                d = math.sqrt(dx * dx + dy2) - r
                if d < 0.75:
                    cov = 1.0 if d <= -0.75 else (0.75 - d) / 1.5
                    _blend_pixel(buf, row + x * 4, cr, cg, cb, cov * ca_f)

    def stroke_circle(self, cx: float, cy: float, r: float, width: float, color: RGBA) -> None:
        w, h, buf = self.w, self.h, self.buf
        hw = width * 0.5
        pad = r + hw + 1.5
        ix0 = max(0, int(math.floor(cx - pad)))
        iy0 = max(0, int(math.floor(cy - pad)))
        ix1 = min(w - 1, int(math.ceil(cx + pad)))
        iy1 = min(h - 1, int(math.ceil(cy + pad)))
        sr, sg, sb, sa_base = color
        sa_f = sa_base / 255.0
        for y in range(iy0, iy1 + 1):
            dy = y + 0.5 - cy
            dy2 = dy * dy
            row = y * w * 4
            for x in range(ix0, ix1 + 1):
                dx = x + 0.5 - cx
                d = abs(math.sqrt(dx * dx + dy2) - r) - hw
                if d < 0.75:
                    cov = 1.0 if d <= -0.75 else (0.75 - d) / 1.5
                    _blend_pixel(buf, row + x * 4, sr, sg, sb, cov * sa_f)

    def fill_ellipse(self, cx: float, cy: float, rx: float, ry: float, color: RGBA) -> None:
        if rx <= 0.1 or ry <= 0.1:
            return
        w, h, buf = self.w, self.h, self.buf
        ix0 = max(0, int(math.floor(cx - rx - 1.5)))
        iy0 = max(0, int(math.floor(cy - ry - 1.5)))
        ix1 = min(w - 1, int(math.ceil(cx + rx + 1.5)))
        iy1 = min(h - 1, int(math.ceil(cy + ry + 1.5)))
        sr, sg, sb, sa_base = color
        sa_f = sa_base / 255.0
        inv_rx = 1.0 / rx
        inv_ry = 1.0 / ry
        avg_r = (rx + ry) * 0.5
        for y in range(iy0, iy1 + 1):
            ny = (y + 0.5 - cy) * inv_ry
            ny2 = ny * ny
            row = y * w * 4
            for x in range(ix0, ix1 + 1):
                nx = (x + 0.5 - cx) * inv_rx
                dist = (math.sqrt(nx * nx + ny2) - 1.0) * avg_r
                if dist < 0.75:
                    cov = 1.0 if dist <= -0.75 else (0.75 - dist) / 1.5
                    _blend_pixel(buf, row + x * 4, sr, sg, sb, cov * sa_f)

    def fill_capsule(
        self, x0: float, y0: float, x1: float, y1: float, r: float, color: RGBA
    ) -> None:
        w, h, buf = self.w, self.h, self.buf
        ix0 = max(0, int(math.floor(min(x0, x1) - r - 1.5)))
        iy0 = max(0, int(math.floor(min(y0, y1) - r - 1.5)))
        ix1 = min(w - 1, int(math.ceil(max(x0, x1) + r + 1.5)))
        iy1 = min(h - 1, int(math.ceil(max(y0, y1) + r + 1.5)))
        vx = x1 - x0
        vy = y1 - y0
        len2 = vx * vx + vy * vy
        sr, sg, sb, sa_base = color
        sa_f = sa_base / 255.0
        for y in range(iy0, iy1 + 1):
            py = y + 0.5 - y0
            row = y * w * 4
            for x in range(ix0, ix1 + 1):
                px = x + 0.5 - x0
                if len2 > 1e-6:
                    t = (px * vx + py * vy) / len2
                    t = 0.0 if t < 0.0 else (1.0 if t > 1.0 else t)
                    dx = px - vx * t
                    dy = py - vy * t
                else:
                    dx, dy = px, py
                d = math.sqrt(dx * dx + dy * dy) - r
                if d < 0.75:
                    cov = 1.0 if d <= -0.75 else (0.75 - d) / 1.5
                    _blend_pixel(buf, row + x * 4, sr, sg, sb, cov * sa_f)

    def fill_polygon(self, pts: Sequence[Tuple[float, float]], color: RGBA) -> None:
        n = len(pts)
        if n < 3:
            return
        w, h, buf = self.w, self.h, self.buf
        xs = [p[0] for p in pts]
        ys = [p[1] for p in pts]
        ix0 = max(0, int(math.floor(min(xs) - 1.5)))
        iy0 = max(0, int(math.floor(min(ys) - 1.5)))
        ix1 = min(w - 1, int(math.ceil(max(xs) + 1.5)))
        iy1 = min(h - 1, int(math.ceil(max(ys) + 1.5)))
        edges = []
        for i in range(n):
            ax, ay = pts[i]
            bx, by = pts[(i + 1) % n]
            ex, ey = bx - ax, by - ay
            elen2 = ex * ex + ey * ey
            edges.append((ax, ay, bx, by, ex, ey, elen2))
        sr, sg, sb, sa_base = color
        sa_f = sa_base / 255.0
        for y in range(iy0, iy1 + 1):
            py = y + 0.5
            row = y * w * 4
            for x in range(ix0, ix1 + 1):
                px = x + 0.5
                inside = False
                min_d2 = 1e9
                for ax, ay, bx, by, ex, ey, elen2 in edges:
                    if (ay > py) != (by > py):
                        if px < ax + (py - ay) * (bx - ax) / (by - ay):
                            inside = not inside
                    if elen2 > 1e-6:
                        t = ((px - ax) * ex + (py - ay) * ey) / elen2
                        t = 0.0 if t < 0.0 else (1.0 if t > 1.0 else t)
                        dx = px - (ax + ex * t)
                        dy = py - (ay + ey * t)
                    else:
                        dx, dy = px - ax, py - ay
                    d2 = dx * dx + dy * dy
                    if d2 < min_d2:
                        min_d2 = d2
                d = -math.sqrt(min_d2) if inside else math.sqrt(min_d2)
                if d < 0.75:
                    cov = 1.0 if d <= -0.75 else (0.75 - d) / 1.5
                    _blend_pixel(buf, row + x * 4, sr, sg, sb, cov * sa_f)

    def stroke_polygon(
        self, pts: Sequence[Tuple[float, float]], width: float, color: RGBA, closed: bool = True
    ) -> None:
        r = width * 0.5
        n = len(pts)
        limit = n if closed else n - 1
        for i in range(limit):
            ax, ay = pts[i]
            bx, by = pts[(i + 1) % n]
            self.fill_capsule(ax, ay, bx, by, r, color)

    def fill_arc(
        self,
        cx: float,
        cy: float,
        r: float,
        width: float,
        a0_deg: float,
        a1_deg: float,
        color: RGBA,
        steps: int = 24,
    ) -> None:
        pts = []
        for i in range(steps + 1):
            ang = math.radians(a0_deg + (a1_deg - a0_deg) * (i / steps))
            pts.append((cx + math.cos(ang) * r, cy + math.sin(ang) * r))
        self.stroke_polygon(pts, width, color, closed=False)

    def to_png_bytes(self) -> bytes:
        w, h, buf = self.w, self.h, self.buf
        raw = bytearray()
        stride = w * 4
        for y in range(h):
            raw.append(0)  # PNG filter type None
            raw.extend(buf[y * stride : (y + 1) * stride])

        def chunk(tag: bytes, data: bytes) -> bytes:
            return (
                struct.pack("!I", len(data))
                + tag
                + data
                + struct.pack("!I", zlib.crc32(tag + data) & 0xFFFFFFFF)
            )

        ihdr = struct.pack("!IIBBBBB", w, h, 8, 6, 0, 0, 0)
        idat = zlib.compress(bytes(raw), level=6)
        return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", idat) + chunk(b"IEND", b"")


# Minimal crisp 5x7 vector-block font for tier badges & micro-labels
FONT_5X7: Dict[str, List[str]] = {
    "T": ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
    "1": ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
    "2": ["01110", "10001", "00001", "00110", "01000", "10000", "11111"],
    "3": ["11110", "00001", "00001", "01110", "00001", "00001", "11110"],
    "4": ["00010", "00110", "01010", "10010", "11111", "00010", "00010"],
    "$": ["00100", "01111", "10100", "01110", "00101", "11110", "00100"],
    "R": ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
    "X": ["10001", "10001", "01010", "00100", "01010", "10001", "10001"],
    "S": ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
    "V": ["10001", "10001", "10001", "10001", "01010", "01010", "00100"],
    "P": ["11110", "10001", "10001", "11110", "10000", "10000", "10000"],
    "!": ["00100", "00100", "00100", "00100", "00100", "00000", "00100"],
    "+": ["00000", "00100", "00100", "11111", "00100", "00100", "00000"],
}


def draw_text(c: Canvas, text: str, cx: float, cy: float, scale: float, color: RGBA) -> None:
    glyph_w = 5 * scale
    gap = 1.4 * scale
    total_w = len(text) * glyph_w + max(0, len(text) - 1) * gap
    x_start = cx - total_w * 0.5
    y_start = cy - 3.5 * scale
    for idx, ch in enumerate(text):
        grid = FONT_5X7.get(ch)
        if not grid:
            continue
        gx = x_start + idx * (glyph_w + gap)
        for r_i, row in enumerate(grid):
            for c_i, bit in enumerate(row):
                if bit == "1":
                    px0 = gx + c_i * scale
                    py0 = y_start + r_i * scale
                    c.fill_rounded_rect(px0, py0, px0 + scale * 1.02, py0 + scale * 1.02, scale * 0.2, color)


def star_pts(cx: float, cy: float, r_out: float, r_in: float, points: int = 5, rot_deg: float = -90.0) -> List[Tuple[float, float]]:
    pts = []
    for i in range(points * 2):
        r = r_out if i % 2 == 0 else r_in
        ang = math.radians(rot_deg + i * (180.0 / points))
        pts.append((cx + math.cos(ang) * r, cy + math.sin(ang) * r))
    return pts


def hex_pts(cx: float, cy: float, r: float, rot_deg: float = -90.0) -> List[Tuple[float, float]]:
    return [
        (cx + math.cos(math.radians(rot_deg + i * 60)) * r, cy + math.sin(math.radians(rot_deg + i * 60)) * r)
        for i in range(6)
    ]


def draw_gear(c: Canvas, cx: float, cy: float, r_outer: float, r_inner: float, teeth: int, color: RGBA, hole_color: RGBA) -> None:
    pts = []
    step = 360.0 / teeth
    for i in range(teeth):
        a0 = math.radians(i * step - step * 0.22)
        a1 = math.radians(i * step + step * 0.22)
        a2 = math.radians(i * step + step * 0.34)
        a3 = math.radians(i * step + step * 0.66)
        pts.append((cx + math.cos(a0) * r_outer, cy + math.sin(a0) * r_outer))
        pts.append((cx + math.cos(a1) * r_outer, cy + math.sin(a1) * r_outer))
        pts.append((cx + math.cos(a2) * r_inner, cy + math.sin(a2) * r_inner))
        pts.append((cx + math.cos(a3) * r_inner, cy + math.sin(a3) * r_inner))
    c.fill_polygon(pts, color)
    c.fill_circle(cx, cy, r_inner * 0.45, hole_color)


# ---------------------------------------------------------------------------
# 1. PHONE APP ICONS (25)
# ---------------------------------------------------------------------------

APP_PALETTES: Dict[str, Tuple[RGB, RGB, RGB]] = {
    "ICON_App_Messages": ((42, 204, 113), (22, 152, 82), (255, 255, 255)),
    "ICON_App_Contacts": ((52, 140, 235), (28, 92, 185), (255, 255, 255)),
    "ICON_App_Map": ((36, 186, 168), (20, 130, 128), (255, 92, 84)),
    "ICON_App_Bank": ((28, 122, 74), (16, 78, 48), (248, 212, 92)),
    "ICON_App_Ordering": ((245, 134, 42), (205, 86, 22), (255, 255, 255)),
    "ICON_App_DarkNet": ((28, 34, 42), (12, 16, 22), (62, 245, 134)),
    "ICON_App_Contracts": ((214, 152, 48), (156, 98, 24), (255, 250, 236)),
    "ICON_App_Journal": ((142, 92, 56), (92, 54, 32), (250, 232, 198)),
    "ICON_App_News": ((218, 56, 68), (158, 28, 42), (255, 255, 255)),
    "ICON_App_Calendar": ((242, 244, 248), (212, 218, 228), (228, 64, 68)),
    "ICON_App_Market": ((48, 76, 178), (26, 44, 122), (76, 238, 178)),
    "ICON_App_Properties": ((212, 94, 62), (158, 56, 36), (255, 240, 205)),
    "ICON_App_Employees": ((54, 112, 168), (32, 72, 118), (252, 204, 62)),
    "ICON_App_Production": ((236, 176, 34), (186, 122, 16), (34, 38, 46)),
    "ICON_App_Factions": ((124, 52, 168), (74, 26, 114), (248, 210, 88)),
    "ICON_App_LawHeat": ((34, 54, 112), (18, 28, 68), (245, 62, 74)),
    "ICON_App_Crew": ((232, 76, 136), (172, 38, 96), (255, 255, 255)),
    "ICON_App_Fishing": ((34, 152, 218), (18, 98, 162), (255, 255, 255)),
    "ICON_App_MiniGames": ((136, 66, 224), (84, 34, 166), (255, 255, 255)),
    "ICON_App_Camera": ((76, 86, 102), (44, 52, 66), (92, 214, 248)),
    "ICON_App_Notes": ((252, 214, 72), (228, 174, 34), (66, 54, 32)),
    "ICON_App_Weather": ((66, 172, 242), (34, 118, 204), (255, 216, 68)),
    "ICON_App_Music": ((236, 64, 122), (156, 32, 134), (255, 255, 255)),
    "ICON_App_Achievements": ((238, 182, 42), (176, 116, 18), (255, 252, 232)),
    "ICON_App_Settings": ((96, 108, 124), (58, 68, 82), (236, 242, 248)),
}


def render_app_icon(asset_id: str) -> Canvas:
    c = Canvas()
    top_rgb, bot_rgb, acc_rgb = APP_PALETTES.get(asset_id, ((70, 120, 190), (40, 75, 135), (255, 255, 255)))
    # Drop shadow + rounded tile
    c.fill_rounded_rect(22, 28, 234, 240, 48, (0, 0, 0, 72))
    c.fill_rounded_rect(20, 20, 236, 236, 48, rgba(top_rgb), rgba(bot_rgb))
    # Subtle glossy top highlight & crisp inner border
    c.fill_rounded_rect(28, 26, 228, 92, 36, (255, 255, 255, 28), (255, 255, 255, 0))
    c.stroke_rounded_rect(22, 22, 234, 234, 46, 4.0, (255, 255, 255, 55))

    white = (255, 255, 255, 255)
    acc = rgba(acc_rgb)
    dark = (24, 28, 36, 235)

    if asset_id == "ICON_App_Messages":
        c.fill_rounded_rect(60, 72, 196, 166, 34, white)
        c.fill_polygon([(86, 158), (70, 194), (118, 162)], white)
        for dx in (-30, 0, 30):
            c.fill_circle(128 + dx, 119, 10, rgba(bot_rgb))
    elif asset_id == "ICON_App_Contacts":
        c.fill_circle(128, 96, 28, white)
        c.fill_rounded_rect(76, 134, 180, 186, 26, white)
        for dy in (78, 118, 158):
            c.fill_rounded_rect(188, dy, 206, dy + 22, 6, (255, 255, 255, 190))
    elif asset_id == "ICON_App_Map":
        c.fill_polygon([(54, 86), (104, 68), (152, 86), (202, 68), (202, 184), (152, 200), (104, 184), (54, 200)], (242, 248, 244, 240))
        c.fill_capsule(104, 70, 104, 182, 3.0, (30, 140, 130, 140))
        c.fill_capsule(152, 86, 152, 198, 3.0, (30, 140, 130, 140))
        c.fill_polygon([(128, 166), (102, 122), (154, 122)], acc)
        c.fill_circle(128, 114, 28, acc)
        c.fill_circle(128, 114, 11, white)
    elif asset_id == "ICON_App_Bank":
        c.fill_polygon([(60, 102), (128, 56), (196, 102)], acc)
        c.fill_rounded_rect(58, 102, 198, 114, 4, acc)
        for px in (76, 108, 148, 180):
            c.fill_rounded_rect(px - 8, 116, px + 8, 174, 4, (245, 245, 240, 240))
        c.fill_rounded_rect(54, 174, 202, 192, 6, acc)
        draw_text(c, "$", 128, 86, 4.2, rgba(bot_rgb))
    elif asset_id == "ICON_App_Ordering":
        c.fill_rounded_rect(76, 78, 182, 152, 14, white)
        c.fill_capsule(76, 110, 182, 110, 4.0, rgba(bot_rgb))
        c.fill_capsule(129, 78, 129, 110, 4.0, rgba(bot_rgb))
        c.fill_circle(98, 178, 14, white)
        c.fill_circle(162, 178, 14, white)
        c.fill_capsule(52, 92, 70, 92, 5.0, (255, 255, 255, 200))
        c.fill_capsule(44, 116, 68, 116, 5.0, (255, 255, 255, 160))
    elif asset_id == "ICON_App_DarkNet":
        c.stroke_circle(128, 128, 66, 6.0, rgba(acc_rgb, 110))
        c.stroke_circle(128, 128, 42, 5.0, rgba(acc_rgb, 180))
        c.fill_polygon([(76, 168), (94, 86), (128, 64), (162, 86), (180, 168)], (20, 26, 32, 255))
        c.stroke_polygon([(76, 168), (94, 86), (128, 64), (162, 86), (180, 168)], 6.0, acc)
        c.fill_rounded_rect(96, 108, 160, 128, 8, acc)
        c.fill_rounded_rect(108, 114, 148, 122, 4, (14, 22, 18, 255))
    elif asset_id == "ICON_App_Contracts":
        c.fill_rounded_rect(72, 56, 184, 198, 14, acc)
        for ly in (84, 106, 128, 150):
            c.fill_capsule(92, ly, 164 if ly < 150 else 134, ly, 4.5, rgba(bot_rgb, 180))
        c.fill_circle(164, 170, 22, (206, 46, 56, 255))
        c.fill_circle(164, 170, 12, (248, 210, 92, 255))
    elif asset_id == "ICON_App_Journal":
        c.fill_rounded_rect(70, 56, 186, 200, 14, acc)
        c.fill_rounded_rect(70, 56, 94, 200, 10, (92, 50, 28, 255))
        c.fill_polygon([(146, 56), (170, 56), (170, 116), (158, 102), (146, 116)], (218, 56, 62, 255))
        for ly in (128, 148, 168):
            c.fill_capsule(108, ly, 168, ly, 4.0, (120, 82, 52, 160))
    elif asset_id == "ICON_App_News":
        c.fill_rounded_rect(60, 66, 196, 190, 14, white)
        c.fill_rounded_rect(74, 80, 182, 106, 6, rgba(bot_rgb))
        c.fill_rounded_rect(74, 118, 124, 174, 6, (218, 224, 232, 255))
        for ly in (126, 146, 166):
            c.fill_capsule(136, ly, 180, ly, 4.5, (90, 96, 110, 220))
    elif asset_id == "ICON_App_Calendar":
        c.fill_rounded_rect(58, 66, 198, 194, 18, white)
        c.fill_rounded_rect(58, 66, 198, 108, 14, acc)
        c.fill_rounded_rect(86, 50, 102, 82, 8, (70, 76, 88, 255))
        c.fill_rounded_rect(154, 50, 170, 82, 8, (70, 76, 88, 255))
        for gy in (126, 152, 176):
            for gx in (84, 112, 142, 170):
                col = acc if (gx == 142 and gy == 152) else (160, 170, 186, 255)
                c.fill_rounded_rect(gx - 8, gy - 7, gx + 8, gy + 7, 3, col)
    elif asset_id == "ICON_App_Market":
        c.fill_capsule(62, 184, 194, 184, 4.5, (255, 255, 255, 140))
        c.fill_capsule(62, 72, 62, 184, 4.5, (255, 255, 255, 140))
        pts = [(74, 162), (108, 130), (138, 146), (186, 84)]
        c.stroke_polygon(pts, 12.0, acc, closed=False)
        c.fill_polygon([(188, 78), (160, 82), (186, 110)], acc)
    elif asset_id == "ICON_App_Properties":
        c.fill_polygon([(60, 126), (128, 64), (196, 126)], acc)
        c.fill_rounded_rect(78, 120, 178, 190, 8, white)
        c.fill_rounded_rect(114, 144, 142, 190, 6, rgba(bot_rgb))
        c.fill_circle(136, 168, 3.5, acc)
    elif asset_id == "ICON_App_Employees":
        c.fill_circle(128, 118, 36, (245, 214, 186, 255))
        c.fill_rounded_rect(76, 156, 180, 196, 22, white)
        c.fill_circle(128, 98, 42, acc)
        c.fill_rounded_rect(78, 94, 178, 112, 8, acc)
        c.fill_rounded_rect(118, 60, 138, 96, 6, lighten(acc_rgb, 0.3) + (255,))
    elif asset_id == "ICON_App_Production":
        draw_gear(c, 108, 138, 48, 36, 8, dark, rgba(top_rgb))
        draw_gear(c, 164, 96, 34, 24, 6, white, rgba(top_rgb))
    elif asset_id == "ICON_App_Factions":
        shield = [(128, 56), (188, 80), (180, 150), (128, 200), (76, 150), (68, 80)]
        c.fill_polygon(shield, acc)
        inner = [(128, 70), (174, 88), (168, 144), (128, 184), (88, 144), (82, 88)]
        c.fill_polygon(inner, rgba(bot_rgb))
        c.fill_polygon(star_pts(128, 124, 34, 15, 5), acc)
    elif asset_id == "ICON_App_LawHeat":
        c.fill_rounded_rect(78, 158, 178, 186, 8, (220, 226, 238, 255))
        c.fill_rounded_rect(94, 92, 162, 162, 30, acc)
        c.fill_rounded_rect(128, 92, 162, 162, 20, (56, 148, 248, 255))
        for ang in (-140, -110, -70, -40):
            r1, r2 = 52, 72
            ax = 128 + math.cos(math.radians(ang)) * r1
            ay = 112 + math.sin(math.radians(ang)) * r1
            bx = 128 + math.cos(math.radians(ang)) * r2
            by = 112 + math.sin(math.radians(ang)) * r2
            c.fill_capsule(ax, ay, bx, by, 5.0, (255, 232, 112, 235))
    elif asset_id == "ICON_App_Crew":
        for dx, dy, sc in ((-42, 12, 0.78), (42, 12, 0.78), (0, 0, 1.0)):
            col = (255, 255, 255, 255 if sc == 1.0 else 205)
            c.fill_circle(128 + dx, 98 + dy, 22 * sc, col)
            c.fill_rounded_rect(128 + dx - 30 * sc, 128 + dy, 128 + dx + 30 * sc, 178 + dy, 18 * sc, col)
    elif asset_id == "ICON_App_Fishing":
        c.fill_ellipse(118, 126, 52, 30, white)
        c.fill_polygon([(164, 126), (198, 96), (198, 156)], white)
        c.fill_circle(92, 120, 6.5, rgba(bot_rgb))
        c.fill_arc(128, 176, 46, 8.0, 200, 340, (186, 238, 255, 220))
    elif asset_id == "ICON_App_MiniGames":
        c.fill_rounded_rect(58, 96, 198, 164, 32, white)
        c.fill_capsule(82, 130, 108, 130, 6.0, rgba(bot_rgb))
        c.fill_capsule(95, 117, 95, 143, 6.0, rgba(bot_rgb))
        c.fill_circle(154, 122, 8.5, (238, 72, 118, 255))
        c.fill_circle(172, 136, 8.5, (52, 198, 152, 255))
    elif asset_id == "ICON_App_Camera":
        c.fill_rounded_rect(60, 88, 196, 180, 20, (236, 240, 246, 255))
        c.fill_rounded_rect(96, 68, 160, 96, 10, (236, 240, 246, 255))
        c.fill_circle(128, 134, 34, dark)
        c.fill_circle(128, 134, 22, acc)
        c.fill_circle(119, 125, 7, white)
        c.fill_circle(176, 106, 7, (238, 76, 76, 255))
    elif asset_id == "ICON_App_Notes":
        c.fill_rounded_rect(68, 60, 188, 196, 14, (255, 252, 228, 255))
        for ly in (92, 118, 144, 170):
            c.fill_capsule(88, ly, 168, ly, 4.5, rgba(acc_rgb, 170))
        c.fill_capsule(136, 170, 190, 116, 10.0, (232, 102, 54, 255))
        c.fill_polygon([(124, 182), (132, 162), (144, 174)], dark)
    elif asset_id == "ICON_App_Weather":
        c.fill_circle(152, 104, 34, acc)
        c.fill_circle(98, 148, 30, white)
        c.fill_circle(132, 138, 34, white)
        c.fill_circle(164, 150, 26, white)
        c.fill_rounded_rect(86, 142, 174, 178, 16, white)
    elif asset_id == "ICON_App_Music":
        c.fill_capsule(108, 160, 108, 86, 7.0, white)
        c.fill_capsule(168, 146, 168, 72, 7.0, white)
        c.fill_capsule(108, 86, 168, 72, 10.0, white)
        c.fill_ellipse(94, 166, 20, 15, white)
        c.fill_ellipse(154, 152, 20, 15, white)
    elif asset_id == "ICON_App_Achievements":
        c.fill_rounded_rect(88, 66, 168, 128, 26, acc)
        c.stroke_circle(84, 96, 18, 9.0, acc)
        c.stroke_circle(172, 96, 18, 9.0, acc)
        c.fill_rounded_rect(118, 124, 138, 164, 4, acc)
        c.fill_rounded_rect(92, 162, 164, 184, 8, acc)
        c.fill_polygon(star_pts(128, 98, 18, 8, 5), rgba(bot_rgb))
    elif asset_id == "ICON_App_Settings":
        draw_gear(c, 128, 128, 66, 50, 8, acc, rgba(bot_rgb))
        c.stroke_circle(128, 128, 24, 8.0, white)
    return c


# ---------------------------------------------------------------------------
# 2. FACTION CRESTS (7)
# ---------------------------------------------------------------------------

def render_faction_crest(asset_id: str) -> Canvas:
    c = Canvas()
    shield = [(128, 22), (218, 56), (206, 162), (128, 234), (50, 162), (38, 56)]
    inner = [(128, 36), (202, 66), (192, 154), (128, 216), (64, 154), (54, 66)]
    shadow = [(x, y + 8) for (x, y) in shield]
    c.fill_polygon(shadow, (0, 0, 0, 72))

    if asset_id == "ICO_Crest_ItalianMafia":
        # Velvet & Gold Ledger
        c.fill_polygon(shield, (226, 184, 72, 255))
        c.fill_polygon(inner, (108, 20, 38, 255))
        c.stroke_polygon(inner, 4.0, (246, 214, 114, 220))
        # Ornate Gold Crown
        crown = [(78, 136), (86, 86), (108, 110), (128, 72), (148, 110), (170, 86), (178, 136)]
        c.fill_polygon(crown, (242, 198, 78, 255))
        c.fill_rounded_rect(78, 136, 178, 154, 6, (214, 164, 48, 255))
        for cx in (86, 128, 170):
            c.fill_circle(cx, 78 if cx == 128 else 86, 7, (255, 238, 168, 255))
        c.fill_polygon([(128, 164), (142, 178), (128, 192), (114, 178)], (242, 198, 78, 255))

    elif asset_id == "ICO_Crest_MexicoCartel":
        # Desert Stencil Freight
        c.fill_polygon(shield, (232, 146, 46, 255))
        c.fill_polygon(inner, (132, 54, 24, 255))
        # Sunburst
        c.fill_polygon(star_pts(128, 116, 56, 32, 12), (248, 188, 62, 255))
        c.fill_circle(128, 116, 28, (42, 22, 16, 255))
        # Desert bull horns / stencil chevron
        c.fill_arc(128, 96, 44, 10.0, 15, 165, (252, 236, 194, 255))
        c.fill_polygon([(86, 164), (128, 188), (170, 164), (170, 178), (128, 202), (86, 178)], (248, 188, 62, 255))

    elif asset_id == "ICO_Crest_StreetGang":
        # Graffiti Grunge Neon
        c.fill_polygon(shield, (242, 54, 164, 255))
        c.fill_polygon(inner, (26, 26, 36, 255))
        c.stroke_polygon(inner, 5.0, (54, 234, 248, 220))
        # Spray-painted jagged crown + lightning bolt
        c.fill_polygon([(76, 112), (88, 68), (112, 94), (128, 60), (144, 94), (168, 68), (180, 112)], (54, 234, 248, 255))
        bolt = [(134, 112), (102, 154), (126, 154), (114, 196), (156, 144), (132, 144)]
        c.fill_polygon(bolt, (252, 228, 56, 255))

    elif asset_id == "ICO_Crest_CorporateSyndicate":
        # Clean Corporate Audit
        hx = hex_pts(128, 128, 104, -90)
        hx_in = hex_pts(128, 128, 88, -90)
        c.fill_polygon(hx, (196, 212, 228, 255))
        c.fill_polygon(hx_in, (28, 52, 82, 255))
        # Twin sleek towers + audit diamond
        c.fill_rounded_rect(86, 98, 114, 176, 4, (226, 238, 248, 255))
        c.fill_rounded_rect(122, 74, 154, 176, 4, (96, 186, 242, 255))
        c.fill_rounded_rect(160, 112, 178, 176, 4, (176, 200, 224, 255))
        c.fill_polygon([(128, 52), (142, 66), (128, 80), (114, 66)], (255, 255, 255, 255))

    elif asset_id == "ICO_Crest_DockPirates":
        # Maritime Manifest
        c.fill_polygon(shield, (214, 176, 84, 255))
        c.fill_polygon(inner, (18, 56, 86, 255))
        # Heavy Anchor
        c.stroke_circle(128, 76, 15, 9.0, (242, 212, 124, 255))
        c.fill_capsule(128, 90, 128, 182, 7.5, (242, 212, 124, 255))
        c.fill_capsule(94, 110, 162, 110, 6.5, (242, 212, 124, 255))
        c.fill_arc(128, 146, 46, 13.0, 20, 160, (242, 212, 124, 255))
        c.fill_polygon([(80, 154), (96, 142), (92, 168)], (242, 212, 124, 255))
        c.fill_polygon([(176, 154), (160, 142), (164, 168)], (242, 212, 124, 255))
        # Seafoam wave
        c.fill_arc(128, 212, 42, 6.0, 215, 325, (92, 214, 216, 230))

    elif asset_id == "ICO_Crest_CorruptPolice":
        # Confidential Police Dossier (6-point star badge + crimson slash)
        c.fill_polygon(star_pts(128, 128, 106, 66, 6, -90), (222, 182, 68, 255))
        c.fill_circle(128, 128, 60, (24, 38, 72, 255))
        c.stroke_circle(128, 128, 52, 5.0, (242, 208, 102, 255))
        c.fill_polygon(star_pts(128, 128, 32, 14, 5), (242, 208, 102, 255))
        # Tarnished confidential red stamp stripe
        c.fill_capsule(62, 184, 194, 74, 10.0, (204, 36, 48, 225))

    elif asset_id == "ICO_Crest_AlchemistGuild":
        # Dark Underground Terminal / Alchemical Flask & Crystal
        c.fill_polygon(shield, (64, 232, 146, 255))
        c.fill_polygon(inner, (22, 24, 34, 255))
        c.stroke_polygon(hex_pts(128, 128, 62, -90), 5.0, (148, 86, 242, 210))
        # Glowing Alchemical Flask
        c.fill_rounded_rect(116, 66, 140, 108, 4, (220, 238, 234, 240))
        c.fill_rounded_rect(110, 62, 146, 74, 4, (220, 238, 234, 255))
        flask = [(116, 104), (140, 104), (176, 174), (168, 188), (88, 188), (80, 174)]
        c.fill_polygon(flask, (216, 238, 232, 220))
        liquid = [(100, 138), (156, 138), (170, 174), (164, 182), (92, 182), (86, 174)]
        c.fill_polygon(liquid, (58, 238, 148, 255))
        c.fill_circle(118, 160, 7, (196, 255, 224, 255))
        c.fill_circle(138, 148, 5, (196, 255, 224, 255))
    return c


# ---------------------------------------------------------------------------
# 3. ITEM ICONS (84)
# ---------------------------------------------------------------------------

CHAIN_COLORS: Dict[str, Tuple[RGB, RGB, RGB]] = {
    "chain_verdis": ((48, 168, 86), (26, 104, 52), (162, 246, 146)),
    "chain_powder": ((92, 164, 224), (48, 98, 156), (234, 246, 255)),
    "chain_crystal": ((74, 198, 232), (66, 78, 186), (178, 248, 255)),
    "chain_tablets": ((214, 78, 152), (138, 42, 102), (255, 212, 236)),
    "chain_spirits": ((214, 136, 44), (138, 72, 22), (255, 222, 134)),
    "chain_cigars": ((156, 94, 52), (92, 52, 28), (242, 204, 142)),
    "chain_energy_drink": ((142, 212, 36), (62, 128, 26), (252, 248, 96)),
    "chain_apparel": ((112, 86, 212), (64, 44, 142), (248, 132, 178)),
    "chain_electronics": ((46, 154, 176), (24, 86, 108), (118, 244, 226)),
    "chain_antiques": ((196, 156, 56), (122, 88, 24), (255, 238, 168)),
    "chain_fishing": ((42, 136, 204), (22, 78, 136), (162, 234, 255)),
    "chain_additives": ((228, 106, 52), (156, 54, 24), (255, 224, 138)),
    "chain_none": ((96, 108, 126), (56, 66, 82), (228, 236, 246)),
}

CATEGORY_PIP: Dict[str, RGB] = {
    "seed": (122, 234, 98),
    "raw_material": (196, 166, 118),
    "intermediate": (106, 198, 248),
    "finished_good": (252, 212, 72),
    "packaging": (214, 186, 148),
    "tool": (244, 126, 62),
    "device": (92, 238, 202),
    "additive": (244, 96, 152),
    "supply": (182, 196, 214),
    "fishing": (82, 194, 248),
}


def render_item_icon(asset_id: str, item_meta: Optional[dict]) -> Canvas:
    c = Canvas()
    chain = (item_meta or {}).get("chainId", "chain_none")
    cat = (item_meta or {}).get("category", "supply")
    item_id = (item_meta or {}).get("id", asset_id.lower())
    top_rgb, bot_rgb, acc_rgb = CHAIN_COLORS.get(chain, CHAIN_COLORS["chain_none"])

    # Deterministic subtle hue/shade variation per item
    h_val = int(hashlib.md5(asset_id.encode()).hexdigest()[:6], 16)
    tint_shift = ((h_val % 21) - 10)
    top_rgb = (int(clamp(top_rgb[0] + tint_shift, 0, 255)), int(clamp(top_rgb[1] + tint_shift // 2, 0, 255)), int(clamp(top_rgb[2] - tint_shift // 2, 0, 255)))

    # Card plate
    c.fill_rounded_rect(22, 26, 234, 238, 38, (0, 0, 0, 74))
    c.fill_rounded_rect(20, 20, 236, 236, 38, rgba(top_rgb), rgba(bot_rgb))
    c.fill_rounded_rect(28, 28, 228, 228, 32, (16, 20, 28, 120))
    c.stroke_rounded_rect(24, 24, 232, 232, 36, 5.0, rgba(acc_rgb, 180))

    # Category corner pip (bottom-right)
    pip_rgb = CATEGORY_PIP.get(cat, (220, 220, 220))
    c.fill_circle(206, 206, 15, (18, 22, 30, 230))
    c.fill_circle(206, 206, 10, rgba(pip_rgb))

    k = item_id.lower()
    w = (248, 250, 252, 255)
    acc = rgba(acc_rgb)
    dark = (26, 30, 38, 235)

    # Specific recognizable item pictograms
    if "seed" in k:
        for dx, dy in ((-26, 14), (24, 16), (0, -14)):
            c.fill_ellipse(128 + dx, 128 + dy, 18, 28, (214, 186, 126, 255))
            c.fill_capsule(128 + dx, 108 + dy, 128 + dx, 148 + dy, 3.0, (126, 94, 48, 255))
    elif "verdis" in k and ("bag" in k or "jar" in k):
        if "jar" in k:
            c.fill_rounded_rect(84, 72, 172, 92, 6, (186, 196, 208, 255))
            c.fill_rounded_rect(76, 92, 180, 194, 24, (220, 242, 246, 190))
            c.fill_circle(128, 146, 36, acc)
        else:
            c.fill_rounded_rect(76, 68, 180, 194, 16, (232, 244, 248, 190))
            c.fill_capsule(80, 88, 176, 88, 5.0, (82, 184, 242, 255))
            c.fill_circle(128, 144, 38, acc)
    elif "verdis" in k or "leaf" in k or "mint" in k:
        c.fill_polygon([(128, 54), (166, 108), (156, 166), (128, 186), (100, 166), (90, 108)], acc)
        c.fill_capsule(128, 72, 128, 202, 5.0, darken(acc_rgb, 0.55) + (255,))
        c.fill_capsule(128, 118, 152, 102, 3.5, darken(acc_rgb, 0.55) + (255,))
        c.fill_capsule(128, 140, 104, 124, 3.5, darken(acc_rgb, 0.55) + (255,))
    elif "crystal" in k:
        c.fill_polygon([(128, 54), (168, 104), (154, 194), (102, 194), (88, 104)], acc)
        c.fill_polygon([(128, 54), (168, 104), (128, 134)], (255, 255, 255, 160))
        c.fill_polygon([(86, 118), (108, 146), (96, 194), (68, 184)], lighten(top_rgb, 0.25) + (235,))
    elif "powder" in k or "dust" in k or "spice" in k or "zest" in k or "caffeine" in k:
        c.fill_polygon([(60, 178), (104, 104), (128, 92), (156, 108), (196, 178)], acc)
        c.fill_polygon([(84, 178), (128, 116), (172, 178)], (255, 255, 255, 115))
        for dx, dy in ((-32, -32), (24, -40), (0, -52), (40, -18)):
            c.fill_circle(128 + dx, 128 + dy, 5.5, acc)
    elif "blister" in k:
        c.fill_rounded_rect(70, 62, 186, 194, 14, (218, 226, 236, 255))
        for ry in (92, 128, 164):
            for rx in (102, 154):
                c.fill_rounded_rect(rx - 18, ry - 11, rx + 18, ry + 11, 10, acc)
    elif "tablet" in k or "pill" in k or "pellet" in k:
        c.fill_circle(114, 118, 34, acc)
        c.fill_capsule(94, 118, 134, 118, 4.0, (255, 255, 255, 180))
        c.fill_circle(154, 152, 28, w)
        c.fill_capsule(138, 152, 170, 152, 3.5, rgba(bot_rgb, 160))
    elif "barrel" in k:
        c.fill_ellipse(128, 128, 56, 68, (148, 86, 42, 255))
        c.fill_rounded_rect(78, 92, 178, 106, 4, (78, 84, 94, 255))
        c.fill_rounded_rect(78, 150, 178, 164, 4, (78, 84, 94, 255))
        c.fill_capsule(108, 66, 108, 190, 3.0, (96, 52, 24, 180))
        c.fill_capsule(148, 66, 148, 190, 3.0, (96, 52, 24, 180))
    elif "bottle" in k or "spirit" in k or "oil" in k or "syrup" in k or "extract" in k or "glaze" in k or "solvent" in k or "varnish" in k or "catalyst" in k or "yeast" in k:
        c.fill_rounded_rect(114, 54, 142, 92, 6, w)
        c.fill_rounded_rect(110, 50, 146, 64, 4, acc)
        c.fill_rounded_rect(86, 88, 170, 196, 22, (232, 244, 248, 220))
        c.fill_rounded_rect(94, 122, 162, 188, 14, acc)
        c.fill_rounded_rect(98, 132, 158, 158, 4, (255, 255, 255, 210))
    elif "cigar_box" in k or "cigarbox" in k:
        c.fill_rounded_rect(60, 82, 196, 178, 12, (132, 72, 36, 255))
        c.stroke_rounded_rect(68, 90, 188, 170, 8, 4.0, (238, 196, 84, 255))
        c.fill_rounded_rect(96, 114, 160, 146, 6, (248, 232, 190, 255))
    elif "cigar" in k:
        c.fill_capsule(74, 164, 182, 92, 16.0, (148, 82, 42, 255))
        c.fill_capsule(116, 136, 136, 122, 17.0, (232, 184, 66, 255))
        c.fill_circle(184, 90, 12, (238, 96, 46, 255))
    elif "can" in k and "water" not in k:
        c.fill_rounded_rect(88, 66, 168, 192, 18, acc)
        c.fill_rounded_rect(94, 62, 162, 78, 6, (216, 224, 234, 255))
        c.fill_polygon([(136, 94), (108, 134), (128, 134), (118, 172), (150, 126), (130, 126)], dark)
    elif "case" in k or "box" in k:
        c.fill_rounded_rect(64, 82, 192, 182, 12, (198, 152, 96, 255))
        c.fill_capsule(64, 116, 192, 116, 4.0, (132, 92, 52, 255))
        c.fill_capsule(128, 82, 128, 116, 4.0, (132, 92, 52, 255))
        c.fill_rounded_rect(96, 134, 160, 162, 4, acc)
    elif "fish" in k or "fillet" in k:
        c.fill_ellipse(118, 128, 54, 30, acc)
        c.fill_polygon([(166, 128), (198, 96), (198, 160)], acc)
        c.fill_circle(92, 120, 6.5, dark)
        c.fill_capsule(116, 112, 130, 144, 3.5, (255, 255, 255, 160))
    elif "pearl" in k:
        c.fill_arc(128, 156, 54, 18.0, 195, 345, (216, 186, 206, 255))
        c.fill_circle(128, 132, 26, (252, 248, 255, 255))
        c.fill_circle(118, 122, 8, (255, 255, 255, 255))
    elif "fishing_rod" in k or "rod" in k:
        c.fill_capsule(70, 188, 184, 68, 6.5, (196, 146, 86, 255))
        c.fill_capsule(184, 68, 184, 156, 2.5, w)
        c.fill_arc(176, 162, 12, 4.5, 0, 180, acc)
    elif "bait" in k:
        c.fill_ellipse(128, 128, 42, 22, (238, 92, 112, 255))
        c.fill_circle(106, 124, 5, dark)
        c.fill_arc(166, 140, 14, 4.5, -20, 170, w)
    elif "phone" in k:
        c.fill_rounded_rect(86, 56, 170, 200, 18, dark)
        c.fill_rounded_rect(94, 70, 162, 178, 8, acc)
        if "broken" in k:
            c.stroke_polygon([(104, 86), (132, 122), (118, 144), (154, 168)], 5.0, dark, closed=False)
        else:
            c.fill_circle(128, 189, 5.5, (200, 210, 220, 255))
    elif "console" in k:
        c.fill_rounded_rect(58, 92, 198, 168, 22, dark)
        c.fill_rounded_rect(92, 102, 164, 158, 8, acc)
        c.fill_circle(76, 126, 8, (236, 76, 92, 255))
        c.fill_circle(180, 134, 8, (76, 198, 242, 255))
    elif "chip" in k:
        c.fill_rounded_rect(84, 84, 172, 172, 12, dark)
        c.fill_rounded_rect(102, 102, 154, 154, 6, acc)
        for p in (98, 118, 138, 158):
            c.fill_capsule(66, p, 84, p, 4.0, (226, 198, 88, 255))
            c.fill_capsule(172, p, 190, p, 4.0, (226, 198, 88, 255))
            c.fill_capsule(p, 66, p, 84, 4.0, (226, 198, 88, 255))
            c.fill_capsule(p, 172, p, 190, 4.0, (226, 198, 88, 255))
    elif "solder" in k:
        c.fill_capsule(74, 182, 178, 78, 10.0, acc)
        c.fill_capsule(70, 186, 104, 152, 14.0, dark)
        c.fill_circle(184, 72, 8, (255, 228, 96, 255))
    elif "garment" in k or "apparel" in k:
        shirt = [(94, 72), (162, 72), (194, 106), (174, 128), (162, 116), (162, 188), (94, 188), (94, 116), (82, 128), (62, 106)]
        c.fill_polygon(shirt, acc)
        c.fill_circle(128, 74, 16, rgba(bot_rgb))
    elif "fabric" in k:
        c.fill_rounded_rect(70, 84, 186, 172, 24, acc)
        c.fill_ellipse(174, 128, 16, 44, darken(acc_rgb, 0.72) + (255,))
        c.fill_ellipse(174, 128, 7, 20, dark)
    elif "tag" in k:
        c.fill_polygon([(74, 128), (112, 84), (188, 84), (188, 172), (112, 172)], acc)
        c.fill_circle(104, 128, 9, dark)
    elif "compass" in k:
        c.fill_circle(128, 128, 58, (218, 178, 72, 255))
        c.fill_circle(128, 128, 46, (246, 238, 214, 255))
        c.fill_polygon([(128, 86), (138, 128), (118, 128)], (214, 52, 56, 255))
        c.fill_polygon([(128, 170), (138, 128), (118, 128)], (44, 62, 92, 255))
        c.fill_circle(128, 128, 7, dark)
    elif "trophy" in k:
        c.fill_rounded_rect(86, 62, 170, 128, 26, (248, 206, 64, 255))
        c.stroke_circle(82, 94, 18, 8.0, (238, 186, 48, 255))
        c.stroke_circle(174, 94, 18, 8.0, (238, 186, 48, 255))
        c.fill_rounded_rect(116, 126, 140, 166, 4, (226, 172, 42, 255))
        c.fill_rounded_rect(88, 164, 168, 190, 8, (112, 68, 36, 255))
        c.fill_ellipse(128, 96, 22, 12, (255, 246, 186, 255))
    elif "bugdetector" in k:
        c.fill_rounded_rect(88, 94, 168, 194, 16, dark)
        c.fill_rounded_rect(98, 106, 158, 146, 8, (28, 68, 52, 255))
        c.fill_capsule(116, 56, 116, 98, 4.5, (196, 206, 218, 255))
        c.fill_arc(116, 62, 20, 4.0, -50, 50, (76, 248, 168, 230))
        c.fill_arc(116, 62, 34, 4.0, -45, 45, (76, 248, 168, 160))
        c.fill_circle(128, 126, 10, (242, 68, 76, 255))
        for bx in (106, 128, 150):
            c.fill_circle(bx, 168, 7, (196, 208, 220, 255))
    elif "lockpick" in k:
        c.fill_rounded_rect(76, 124, 180, 192, 14, (196, 162, 74, 255))
        c.fill_arc(128, 124, 34, 12.0, 180, 360, (196, 208, 220, 255))
        c.fill_circle(128, 152, 10, dark)
        c.fill_rounded_rect(123, 156, 133, 174, 3, dark)
        c.fill_capsule(58, 92, 118, 146, 4.5, (230, 238, 248, 255))
    elif "hotwire" in k:
        c.fill_capsule(74, 178, 134, 104, 7.0, (228, 58, 58, 255))
        c.fill_capsule(182, 178, 122, 104, 7.0, (54, 148, 238, 255))
        c.fill_polygon(star_pts(128, 98, 28, 12, 6), (255, 228, 76, 255))
        c.fill_circle(128, 98, 9, w)
    elif "grinder" in k:
        c.fill_rounded_rect(64, 108, 152, 154, 18, (218, 78, 44, 255))
        c.fill_rounded_rect(144, 118, 176, 144, 8, (182, 192, 206, 255))
        c.fill_circle(178, 132, 34, (124, 134, 148, 255))
        c.fill_circle(178, 132, 12, dark)
        for sx, sy in ((194, 92), (206, 112), (198, 168), (156, 86)):
            c.fill_circle(sx, sy, 5.0, (255, 214, 76, 245))
    elif "poker" in k:
        c.fill_rounded_rect(70, 74, 146, 186, 12, (242, 244, 248, 255))
        c.fill_rounded_rect(110, 62, 186, 174, 12, (255, 255, 255, 255))
        c.stroke_rounded_rect(110, 62, 186, 174, 12, 3.0, (186, 196, 212, 255))
        c.fill_polygon([(148, 94), (168, 118), (148, 142), (128, 118)], (218, 46, 56, 255))
        c.fill_circle(92, 112, 10, dark)
    elif "dice" in k:
        c.fill_rounded_rect(64, 92, 134, 162, 14, (248, 248, 252, 255))
        c.fill_rounded_rect(122, 110, 192, 180, 14, (236, 58, 66, 255))
        for px, py in ((84, 112), (114, 142), (99, 127)):
            c.fill_circle(px, py, 6.5, dark)
        for px, py in ((142, 130), (172, 130), (142, 160), (172, 160)):
            c.fill_circle(px, py, 6.0, w)
    elif "darts" in k:
        c.fill_circle(128, 128, 62, (232, 224, 206, 255))
        c.stroke_circle(128, 128, 52, 10.0, (214, 48, 56, 255))
        c.stroke_circle(128, 128, 30, 10.0, (42, 152, 82, 255))
        c.fill_circle(128, 128, 12, (214, 48, 56, 255))
        c.fill_capsule(134, 122, 194, 62, 4.5, (242, 202, 68, 255))
        c.fill_polygon([(184, 52), (206, 50), (204, 72)], (52, 148, 238, 255))
    elif "crabtrap" in k:
        c.fill_rounded_rect(64, 92, 192, 178, 16, (168, 132, 86, 255))
        for gx in (88, 116, 144, 172):
            c.fill_capsule(gx, 94, gx, 176, 3.0, dark)
        for gy in (114, 136, 158):
            c.fill_capsule(66, gy, 190, gy, 3.0, dark)
        c.fill_circle(128, 136, 16, (226, 78, 52, 255))
    elif "bulkycrate" in k:
        c.fill_rounded_rect(58, 72, 198, 192, 12, (176, 124, 68, 255))
        c.stroke_rounded_rect(64, 78, 192, 186, 8, 8.0, (124, 82, 42, 255))
        c.fill_capsule(68, 82, 188, 182, 7.0, (136, 92, 48, 255))
        c.fill_capsule(188, 82, 68, 182, 7.0, (136, 92, 48, 255))
    elif "antique" in k:
        vase = [(112, 62), (144, 62), (138, 88), (168, 124), (158, 188), (98, 188), (88, 124), (118, 88)]
        c.fill_polygon(vase, acc)
        c.fill_capsule(94, 134, 162, 134, 5.0, (255, 255, 255, 180))
    elif "gold_leaf" in k:
        c.fill_polygon([(72, 92), (174, 76), (188, 164), (86, 182)], (248, 208, 76, 255))
        c.fill_polygon([(86, 104), (164, 90), (174, 152), (96, 166)], (255, 236, 146, 220))
    elif "scale" in k:
        c.fill_rounded_rect(68, 112, 188, 188, 14, (216, 224, 234, 255))
        c.fill_rounded_rect(86, 86, 170, 116, 8, (164, 176, 192, 255))
        c.fill_rounded_rect(90, 132, 166, 166, 6, (34, 56, 46, 255))
        c.fill_capsule(104, 149, 152, 149, 4.0, (92, 246, 142, 255))
    elif "watering" in k:
        c.fill_rounded_rect(84, 108, 164, 178, 16, acc)
        c.fill_capsule(156, 140, 194, 104, 8.0, acc)
        c.fill_circle(196, 100, 11, w)
        c.stroke_circle(84, 138, 22, 8.0, acc)
    elif "shears" in k:
        c.fill_capsule(82, 174, 174, 82, 7.0, (218, 226, 236, 255))
        c.fill_capsule(174, 174, 82, 82, 7.0, (218, 226, 236, 255))
        c.stroke_circle(92, 176, 18, 7.0, acc)
        c.stroke_circle(164, 176, 18, 7.0, acc)
    elif "cash" in k:
        c.fill_rounded_rect(60, 86, 196, 172, 12, (236, 220, 182, 255))
        c.fill_polygon([(64, 90), (128, 136), (192, 90)], (214, 192, 146, 255))
        c.fill_circle(128, 134, 22, (48, 174, 92, 255))
        draw_text(c, "$", 128, 134, 4.0, w)
    elif "fuel" in k:
        c.fill_rounded_rect(78, 78, 178, 192, 14, (218, 56, 56, 255))
        c.fill_rounded_rect(96, 58, 146, 82, 8, (218, 56, 56, 255))
        c.fill_capsule(102, 116, 154, 164, 6.0, (255, 224, 92, 230))
        c.fill_capsule(154, 116, 102, 164, 6.0, (255, 224, 92, 230))
    elif "tape" in k:
        c.fill_circle(128, 128, 56, (186, 196, 208, 255))
        c.fill_circle(128, 128, 24, rgba(bot_rgb))
        c.fill_rounded_rect(128, 158, 196, 184, 4, (216, 224, 234, 255))
    elif "baggie" in k:
        c.fill_rounded_rect(76, 70, 180, 192, 14, (232, 246, 252, 210))
        c.fill_capsule(80, 92, 176, 92, 5.0, (238, 76, 86, 255))
    elif "jar" in k:
        c.fill_rounded_rect(86, 70, 170, 90, 6, (188, 198, 212, 255))
        c.fill_rounded_rect(76, 90, 180, 194, 24, (226, 244, 252, 215))
    elif "soil" in k or "fertilizer" in k or "mash" in k:
        c.fill_rounded_rect(74, 72, 182, 192, 18, acc)
        c.fill_rounded_rect(88, 106, 168, 158, 8, (255, 255, 255, 210))
        c.fill_circle(128, 132, 16, rgba(bot_rgb))
    else:
        # Clean stylized crate/supply fallback
        c.fill_rounded_rect(72, 76, 184, 184, 18, acc)
        c.fill_rounded_rect(88, 92, 168, 168, 10, (255, 255, 255, 110))
        c.fill_polygon(hex_pts(128, 130, 28, -90), dark)

    # Optional tier badge for tiered tools/rods/watering cans
    for t in (4, 3, 2, 1):
        if f"_T{t}" in asset_id:
            tb_bg, tb_fg = TIER_BADGE_COLORS.get(t, TIER_BADGE_COLORS[1])
            c.fill_rounded_rect(164, 24, 234, 72, 14, (16, 20, 28, 235))
            c.fill_rounded_rect(168, 28, 230, 68, 11, rgba(tb_bg))
            draw_text(c, f"T{t}", 199, 48, 3.8, rgba(tb_fg))
            break
    return c


# ---------------------------------------------------------------------------
# 4. MACHINE ICONS (108)
# ---------------------------------------------------------------------------

MACHINE_CAT_COLORS: Dict[str, Tuple[RGB, RGB, RGB]] = {
    "cultivation": ((42, 148, 82), (22, 86, 46), (146, 242, 138)),
    "processing": ((196, 112, 38), (124, 62, 18), (255, 206, 106)),
    "mixing": ((142, 68, 196), (82, 34, 126), (218, 162, 255)),
    "packaging": ((56, 138, 196), (30, 78, 126), (156, 224, 255)),
    "logistics": ((214, 166, 36), (142, 98, 16), (255, 242, 148)),
    "storage": ((112, 122, 138), (64, 72, 86), (214, 226, 242)),
    "security": ((196, 52, 66), (122, 26, 38), (255, 162, 168)),
    "utilities": ((38, 162, 168), (20, 96, 106), (138, 252, 244)),
    "vehicles": ((72, 92, 186), (38, 52, 118), (176, 202, 255)),
}

TIER_BADGE_COLORS: Dict[int, Tuple[RGB, RGB]] = {
    1: ((128, 138, 152), (255, 255, 255)),
    2: ((46, 182, 98), (255, 255, 255)),
    3: ((56, 136, 242), (255, 255, 255)),
    4: ((238, 178, 38), (28, 22, 12)),
}


def render_machine_icon(asset_id: str, mch_meta: Optional[dict]) -> Canvas:
    c = Canvas()
    cat = (mch_meta or {}).get("category", "processing")
    chassis = (mch_meta or {}).get("chassisTemplate", "CHASSIS_PROCESSOR")
    tier = int((mch_meta or {}).get("tier", 1))
    if not mch_meta:
        for t in (4, 3, 2, 1):
            if f"_T{t}" in asset_id:
                tier = t
                break

    top_rgb, bot_rgb, acc_rgb = MACHINE_CAT_COLORS.get(cat, MACHINE_CAT_COLORS["processing"])
    # Industrial chamfered / rounded housing
    c.fill_rounded_rect(22, 26, 234, 238, 30, (0, 0, 0, 78))
    c.fill_rounded_rect(20, 20, 236, 236, 30, rgba(top_rgb), rgba(bot_rgb))
    c.fill_rounded_rect(30, 30, 226, 226, 22, (20, 24, 32, 155))
    c.stroke_rounded_rect(24, 24, 232, 232, 28, 5.0, rgba(acc_rgb, 185))

    # Subtle industrial corner bolts
    for bx, by in ((42, 42), (42, 214), (214, 214)):
        c.fill_circle(bx, by, 5.5, (186, 198, 214, 160))

    w = (240, 244, 250, 255)
    acc = rgba(acc_rgb)
    metal = (176, 188, 204, 255)
    dark = (26, 30, 38, 255)
    k = asset_id.lower()

    if chassis == "CHASSIS_GROW_POT" or "pot" in k or "hydrotray" in k:
        c.fill_polygon([(80, 134), (176, 134), (162, 194), (94, 194)], (178, 96, 58, 255))
        c.fill_rounded_rect(72, 122, 184, 140, 6, (206, 118, 74, 255))
        c.fill_capsule(128, 124, 128, 72, 6.0, acc)
        c.fill_ellipse(106, 94, 22, 12, acc)
        c.fill_ellipse(150, 86, 22, 12, acc)
    elif chassis == "CHASSIS_GROW_LIGHT" or "light" in k or "led" in k:
        c.fill_polygon([(66, 92), (190, 92), (174, 124), (82, 124)], metal)
        c.fill_rounded_rect(86, 118, 170, 134, 6, (255, 246, 168, 255))
        for rx in (92, 116, 140, 164):
            c.fill_capsule(rx, 144, rx + (rx - 128) * 0.28, 184, 4.5, (255, 236, 118, 210))
    elif chassis == "CHASSIS_CLIMATE_UNIT" or "tent" in k or "greenhouse" in k or "fan" in k or "filter" in k or "sprinkler" in k or "pump" in k or "climate" in k:
        if "fan" in k:
            c.stroke_circle(128, 132, 54, 10.0, metal)
            for a in (0, 120, 240):
                ang = math.radians(a)
                c.fill_ellipse(128 + math.cos(ang) * 24, 132 + math.sin(ang) * 24, 20, 14, acc)
            c.fill_circle(128, 132, 14, dark)
        elif "tent" in k or "greenhouse" in k:
            c.fill_polygon([(64, 116), (128, 66), (192, 116), (192, 192), (64, 192)], metal)
            c.fill_polygon([(80, 118), (128, 82), (176, 118), (176, 184), (80, 184)], (44, 68, 62, 255))
            c.fill_capsule(128, 82, 128, 184, 4.0, acc)
            c.fill_capsule(80, 144, 176, 144, 4.0, acc)
        else:
            c.fill_rounded_rect(72, 76, 184, 188, 16, metal)
            c.fill_circle(128, 132, 34, dark)
            c.fill_circle(128, 132, 20, acc)
    elif chassis == "CHASSIS_MIXER" or "mixer" in k or "centrifuge" in k:
        c.fill_rounded_rect(76, 84, 180, 168, 24, metal)
        c.fill_circle(128, 126, 36, dark)
        c.fill_arc(128, 126, 22, 8.0, 0, 240, acc)
        c.fill_rounded_rect(94, 172, 162, 194, 8, (112, 124, 140, 255))
    elif chassis == "CHASSIS_PRESS_BOTTLER" or "press" in k or "bottl" in k or "canseamer" in k or "beverage" in k or "packer" in k:
        c.fill_rounded_rect(76, 66, 180, 96, 10, metal)
        c.fill_rounded_rect(116, 96, 140, 144, 4, acc)
        c.fill_rounded_rect(92, 142, 164, 162, 6, w)
        c.fill_rounded_rect(68, 168, 188, 194, 8, metal)
    elif chassis == "CHASSIS_LOGISTICS_BELT" or "belt" in k or "merger" in k or "splitter" in k or "arm" in k or "plc" in k:
        c.fill_rounded_rect(56, 126, 200, 168, 20, metal)
        for rx in (78, 110, 146, 178):
            c.fill_circle(rx, 147, 11, dark)
        c.fill_rounded_rect(96, 84, 160, 124, 8, acc)
        c.fill_polygon([(168, 104), (194, 104), (182, 90)], w)
    elif chassis == "CHASSIS_STORAGE_RACK" or "rack" in k or "safe" in k or "stash" in k or "dropbox" in k or "vault" in k:
        if "safe" in k or "dropbox" in k or "stash" in k:
            c.fill_rounded_rect(68, 68, 188, 192, 16, metal)
            c.fill_rounded_rect(82, 82, 174, 178, 10, dark)
            c.stroke_circle(128, 130, 28, 8.0, acc)
            c.fill_circle(128, 130, 10, w)
        else:
            for ry in (84, 126, 168):
                c.fill_rounded_rect(66, ry, 190, ry + 12, 4, metal)
            c.fill_rounded_rect(74, 72, 86, 194, 4, metal)
            c.fill_rounded_rect(170, 72, 182, 194, 4, metal)
            c.fill_rounded_rect(94, 98, 130, 124, 4, acc)
            c.fill_rounded_rect(134, 140, 166, 166, 4, acc)
    elif chassis == "CHASSIS_SECURITY_DEVICE" or "cctv" in k or "sensor" in k or "dog" in k or "panic" in k or "shredder" in k:
        if "cctv" in k:
            c.fill_rounded_rect(74, 96, 166, 144, 12, w)
            c.fill_circle(162, 120, 16, dark)
            c.fill_circle(162, 120, 7, acc)
            c.fill_capsule(108, 144, 84, 186, 7.0, metal)
        else:
            shield = [(128, 62), (184, 84), (176, 152), (128, 196), (80, 152), (72, 84)]
            c.fill_polygon(shield, metal)
            c.fill_circle(128, 126, 26, dark)
            c.fill_circle(128, 126, 13, acc)
    elif chassis == "CHASSIS_POWER_UNIT" or "generator" in k or "solar" in k or "battery" in k or "power" in k or "charging" in k or "turbine" in k:
        if "solar" in k:
            c.fill_polygon([(66, 164), (92, 86), (190, 86), (164, 164)], (44, 118, 196, 255))
            c.stroke_polygon([(66, 164), (92, 86), (190, 86), (164, 164)], 5.0, w)
            c.fill_capsule(114, 164, 140, 86, 3.0, w)
            c.fill_capsule(79, 125, 177, 125, 3.0, w)
        else:
            c.fill_rounded_rect(76, 78, 180, 190, 14, metal)
            bolt = [(134, 92), (104, 138), (126, 138), (118, 178), (154, 126), (132, 126)]
            c.fill_polygon(bolt, (255, 224, 68, 255))
    elif chassis == "CHASSIS_VEHICLE_MOVER" or "truck" in k or "forklift" in k or "agv" in k or "scooter" in k or "motorcycle" in k or "palletjack" in k:
        c.fill_rounded_rect(62, 92, 148, 160, 10, acc)
        c.fill_rounded_rect(144, 112, 194, 160, 10, metal)
        c.fill_rounded_rect(156, 120, 184, 140, 4, (54, 86, 118, 255))
        c.fill_circle(92, 168, 19, dark)
        c.fill_circle(92, 168, 9, metal)
        c.fill_circle(168, 168, 19, dark)
        c.fill_circle(168, 168, 9, metal)
    elif chassis == "CHASSIS_WORKBENCH" or "bench" in k or "table" in k or "station" in k or "rack" in k:
        c.fill_rounded_rect(60, 118, 196, 138, 6, acc)
        c.fill_rounded_rect(72, 138, 86, 192, 4, metal)
        c.fill_rounded_rect(170, 138, 184, 192, 4, metal)
        c.fill_rounded_rect(96, 86, 160, 116, 8, w)
    else:
        # CHASSIS_PROCESSOR: distillation / chamber / still / curing
        c.fill_rounded_rect(76, 76, 180, 188, 18, metal)
        c.fill_rounded_rect(92, 94, 164, 146, 10, dark)
        c.fill_circle(128, 120, 20, acc)
        c.fill_rounded_rect(94, 158, 162, 174, 6, acc)

    # Prominent Tier Badge (top-right)
    tb_bg, tb_fg = TIER_BADGE_COLORS.get(tier, TIER_BADGE_COLORS[1])
    c.fill_rounded_rect(164, 24, 234, 72, 14, (16, 20, 28, 235))
    c.fill_rounded_rect(168, 28, 230, 68, 11, rgba(tb_bg))
    draw_text(c, f"T{tier}", 199, 48, 3.8, rgba(tb_fg))
    return c


# ---------------------------------------------------------------------------
# 5. NPC & WORKER PORTRAITS (45 = 25 Special NPCs + 20 Workers)
# ---------------------------------------------------------------------------

UI_THEME_BG: Dict[str, Tuple[RGB, RGB, RGB]] = {
    "dark_underground_terminal": ((18, 36, 32), (10, 16, 20), (62, 238, 146)),
    "theme_dark_terminal": ((18, 36, 32), (10, 16, 20), (62, 238, 146)),
    "velvet_gold_ledger": ((118, 24, 44), (56, 12, 24), (242, 198, 78)),
    "theme_velvet_gold": ((118, 24, 44), (56, 12, 24), (242, 198, 78)),
    "desert_stencil_freight": ((196, 114, 42), (108, 48, 22), (248, 202, 86)),
    "theme_desert_freight": ((196, 114, 42), (108, 48, 22), (248, 202, 86)),
    "graffiti_grunge": ((48, 26, 74), (22, 18, 34), (244, 66, 168)),
    "theme_graffiti_grunge": ((48, 26, 74), (22, 18, 34), (244, 66, 168)),
    "clean_corporate_audit": ((44, 78, 118), (22, 42, 68), (186, 220, 248)),
    "theme_corporate_audit": ((44, 78, 118), (22, 42, 68), (186, 220, 248)),
    "maritime_manifest": ((24, 78, 112), (14, 42, 68), (112, 218, 214)),
    "theme_maritime_manifest": ((24, 78, 112), (14, 42, 68), (112, 218, 214)),
    "confidential_police_dossier": ((34, 46, 86), (18, 24, 48), (224, 184, 72)),
    "theme_police_dossier": ((34, 46, 86), (18, 24, 48), (224, 184, 72)),
    "cinematic_story_dialogue": ((72, 54, 108), (32, 26, 56), (246, 194, 112)),
    "theme_cinematic_story": ((72, 54, 108), (32, 26, 56), (246, 194, 112)),
    "standard_shop": ((46, 128, 96), (26, 76, 58), (238, 214, 134)),
    "standard_customer": ((68, 112, 158), (38, 66, 102), (232, 240, 248)),
}

SKIN_TONES: List[RGB] = [
    (242, 206, 178),
    (228, 184, 148),
    (206, 156, 116),
    (174, 122, 84),
    (138, 92, 62),
    (238, 198, 164),
]

HAIR_COLORS: List[RGB] = [
    (28, 24, 24),
    (68, 44, 28),
    (128, 86, 46),
    (186, 146, 78),
    (142, 54, 38),
    (156, 162, 172),
]


def render_portrait(
    asset_id: str,
    npc_meta: Optional[dict],
    worker_meta: Optional[dict],
) -> Canvas:
    c = Canvas()
    h_val = int(hashlib.md5(asset_id.encode()).hexdigest()[:8], 16)

    if npc_meta:
        theme = npc_meta.get("uiThemeId", "standard_customer")
        preset = npc_meta.get("visualPreset", "")
        top_rgb, bot_rgb, rim_rgb = UI_THEME_BG.get(theme, UI_THEME_BG["standard_customer"])
    else:
        preset = (worker_meta or {}).get("outfitStyle", "casual_cap")
        # Distinct work-role palette for workers
        worker_themes = [
            ((46, 118, 78), (24, 68, 46), (146, 232, 152)),
            ((54, 96, 142), (28, 52, 84), (242, 196, 78)),
            ((118, 78, 52), (68, 42, 28), (238, 182, 112)),
            ((78, 66, 118), (42, 34, 68), (168, 186, 248)),
        ]
        top_rgb, bot_rgb, rim_rgb = worker_themes[h_val % len(worker_themes)]

    # Portrait medallion frame
    c.fill_rounded_rect(18, 22, 238, 242, 46, (0, 0, 0, 82))
    c.fill_rounded_rect(16, 16, 240, 240, 46, rgba(top_rgb), rgba(bot_rgb))
    # Subtle radial backlight behind head
    c.fill_circle(128, 118, 78, rgba(lighten(top_rgb, 0.28), 64))

    # Character traits derived deterministically + from preset
    p = preset.lower()
    skin = SKIN_TONES[h_val % len(SKIN_TONES)]
    hair = HAIR_COLORS[(h_val >> 4) % len(HAIR_COLORS)]
    if "boss_mafia" in asset_id.lower() or "mentor" in p:
        hair = (176, 182, 192)
    elif "boss_street" in asset_id.lower():
        hair = (232, 62, 152)

    # Coat / Outfit color
    if "velvet" in p:
        coat = (128, 22, 46)
    elif "desert" in p:
        coat = (182, 128, 66)
    elif "graffiti" in p or "bomber" in p:
        coat = (44, 42, 62)
    elif "tailored" in p or "blazer" in p or "lawyer" in p:
        coat = (48, 62, 82)
    elif "maritime" in p or "peacoat" in p or "raincoat" in p:
        coat = (28, 58, 96) if "raincoat" not in p else (228, 178, 42)
    elif "precinct" in p or "detective" in p:
        coat = (42, 54, 86) if "precinct" in p else (142, 116, 84)
    elif "lab" in p or "white_coat" in p or "hazmat" in p:
        coat = (232, 238, 244) if "hazmat" not in p else (238, 198, 52)
    elif "apron_green" in p or "greenhouse" in p or "garden" in p:
        coat = (52, 134, 76)
    elif "flannel" in p or "trucker" in p:
        coat = (178, 54, 48)
    elif "trench" in p:
        coat = (38, 44, 52)
    elif "hoodie" in p:
        coat = (76, 56, 138) if "cyber" in p else (64, 108, 156)
    elif "vest" in p or "warehouse" in p:
        coat = (232, 146, 36) if "warehouse" in p else (56, 68, 78)
    elif "jumpsuit" in p:
        coat = (48, 92, 146)
    elif "denim" in p:
        coat = (66, 102, 156)
    elif "sweater" in p or "cardigan" in p:
        coat = (156, 94, 78)
    else:
        coat = (78, 92, 112)

    # Shoulders / Torso bust
    c.fill_rounded_rect(54, 166, 202, 236, 44, rgba(coat))
    # Shirt / Lapels / Collar detail
    c.fill_polygon([(104, 166), (128, 206), (152, 166)], (240, 242, 246, 240))
    if any(k in p for k in ("suit", "velvet", "tailored", "lawyer", "blazer", "precinct")):
        # Tie
        tie_col = rim_rgb if "velvet" in p else (186, 44, 52)
        c.fill_polygon([(122, 174), (134, 174), (138, 218), (128, 228), (118, 218)], rgba(tie_col))
        # Lapels
        c.fill_polygon([(92, 166), (116, 166), (124, 206), (96, 196)], rgba(darken(coat, 0.72)))
        c.fill_polygon([(164, 166), (140, 166), (132, 206), (160, 196)], rgba(darken(coat, 0.72)))
    elif "scarf" in p:
        c.fill_rounded_rect(94, 158, 162, 184, 12, (218, 76, 112, 255))
        c.fill_rounded_rect(134, 174, 158, 218, 8, (192, 54, 92, 255))
    elif "suspenders" in p or "overalls" in p:
        c.fill_rounded_rect(92, 166, 106, 232, 4, rgba(darken(coat, 0.6)))
        c.fill_rounded_rect(150, 166, 164, 232, 4, rgba(darken(coat, 0.6)))
    elif "trench" in p or "coat" in p:
        c.fill_polygon([(88, 158), (112, 166), (104, 196), (82, 184)], rgba(lighten(coat, 0.15)))
        c.fill_polygon([(168, 158), (144, 166), (152, 196), (174, 184)], rgba(lighten(coat, 0.15)))

    # Neck + Head
    c.fill_rounded_rect(112, 146, 144, 178, 10, rgba(darken(skin, 0.88)))
    # Ears
    c.fill_circle(84, 118, 11, rgba(darken(skin, 0.92)))
    c.fill_circle(172, 118, 11, rgba(darken(skin, 0.92)))
    # Face
    c.fill_ellipse(128, 116, 44, 50, rgba(skin))
    # Jaw subtle shading
    c.fill_ellipse(128, 146, 32, 16, rgba(darken(skin, 0.93), 120))

    # Hair
    is_long_hair = any(k in asset_id.lower() for k in ("linh", "chloe", "mei", "nadia", "ally", "lucia", "priya", "fiona"))
    if is_long_hair:
        c.fill_ellipse(128, 96, 52, 42, rgba(hair))
        c.fill_rounded_rect(76, 98, 96, 164, 12, rgba(hair))
        c.fill_rounded_rect(160, 98, 180, 164, 12, rgba(hair))
        c.fill_ellipse(128, 118, 42, 46, rgba(skin))
        c.fill_polygon([(86, 86), (128, 66), (170, 86), (158, 98), (128, 84), (98, 98)], rgba(hair))
    else:
        c.fill_ellipse(128, 82, 46, 26, rgba(hair))
        c.fill_rounded_rect(82, 76, 94, 112, 6, rgba(hair))
        c.fill_rounded_rect(162, 76, 174, 112, 6, rgba(hair))

    # Optional Hero beard/stubble (OngBao, Gus, GreyBears)
    if any(k in asset_id.lower() for k in ("ongbao", "gus", "greybears")):
        beard_col = (182, 188, 196) if "ongbao" in asset_id.lower() or "greybears" in asset_id.lower() else darken(hair, 0.85)
        c.fill_ellipse(128, 150, 34, 20, rgba(beard_col, 220))

    # Eyes, Eyebrows, Nose, Mouth
    eye_col = (26, 28, 34, 255)
    c.fill_circle(110, 116, 5.5, eye_col)
    c.fill_circle(146, 116, 5.5, eye_col)
    c.fill_circle(112, 114, 1.8, (255, 255, 255, 255))
    c.fill_circle(148, 114, 1.8, (255, 255, 255, 255))
    c.fill_capsule(98, 102, 120, 100, 3.0, rgba(darken(hair, 0.8)))
    c.fill_capsule(136, 100, 158, 102, 3.0, rgba(darken(hair, 0.8)))
    c.fill_capsule(128, 118, 126, 130, 2.5, rgba(darken(skin, 0.75)))
    # Mouth
    if "boss" in asset_id.lower() or "detective" in p or "cop" in asset_id.lower():
        c.fill_capsule(116, 144, 140, 144, 2.8, (112, 58, 52, 230))
    else:
        c.fill_arc(128, 138, 14, 4.0, 25, 155, (142, 68, 62, 230))

    # Signature Accessories (glasses, visor, goggles, hats, helmets)
    if "visor" in p or "cyber" in p:
        c.fill_rounded_rect(90, 106, 166, 126, 8, (54, 242, 176, 215))
        c.stroke_rounded_rect(90, 106, 166, 126, 8, 3.5, (20, 30, 36, 255))
    elif "goggles" in p or "lab" in p:
        c.fill_circle(110, 116, 14, (132, 236, 248, 175))
        c.fill_circle(146, 116, 14, (132, 236, 248, 175))
        c.stroke_circle(110, 116, 14, 4.5, (52, 58, 68, 255))
        c.stroke_circle(146, 116, 14, 4.5, (52, 58, 68, 255))
        c.fill_capsule(124, 116, 132, 116, 3.0, (52, 58, 68, 255))
    elif any(k in p for k in ("mentor", "lawyer", "corp", "electronics", "office", "broker", "pharmacy")):
        c.stroke_rounded_rect(94, 106, 124, 126, 6, 3.5, (34, 38, 46, 255))
        c.stroke_rounded_rect(132, 106, 162, 126, 6, 3.5, (34, 38, 46, 255))
        c.fill_capsule(124, 115, 132, 115, 2.2, (34, 38, 46, 255))
    elif "trench_neon" in p or "boss_cartel" in asset_id.lower():
        # Dark sunglasses
        c.fill_rounded_rect(92, 107, 125, 125, 6, (18, 22, 28, 245))
        c.fill_rounded_rect(131, 107, 164, 125, 6, (18, 22, 28, 245))
        c.fill_capsule(124, 114, 132, 114, 2.5, (238, 196, 72, 255))

    # Headgear
    if "hardhat" in p:
        c.fill_ellipse(128, 76, 48, 28, (246, 198, 42, 255))
        c.fill_rounded_rect(72, 74, 184, 88, 6, (226, 174, 28, 255))
    elif "cap" in p:
        c.fill_ellipse(128, 78, 46, 24, rgba(rim_rgb))
        c.fill_rounded_rect(82, 76, 192, 88, 6, rgba(darken(rim_rgb, 0.78)))
    elif "beanie" in p:
        c.fill_ellipse(128, 74, 46, 26, (68, 92, 126, 255))
        c.fill_rounded_rect(82, 76, 174, 92, 6, (48, 68, 98, 255))
    elif "maritime" in p or "precinct" in p:
        # Officer / Captain peaked cap
        cap_col = (24, 38, 68)
        c.fill_polygon([(76, 82), (88, 54), (168, 54), (180, 82)], rgba(cap_col))
        c.fill_rounded_rect(76, 78, 180, 90, 5, (16, 22, 34, 255))
        c.fill_circle(128, 68, 7, (242, 202, 78, 255))
    elif "boss_mafia" in asset_id.lower() or "detective" in p:
        # Classic Fedora
        fed_col = (68, 20, 32) if "mafia" in asset_id.lower() else (96, 78, 58)
        c.fill_rounded_rect(88, 52, 168, 84, 12, rgba(fed_col))
        c.fill_rounded_rect(66, 78, 190, 90, 6, rgba(darken(fed_col, 0.78)))
        c.fill_rounded_rect(88, 72, 168, 80, 2, rgba(rim_rgb))
    elif "boss_cartel" in asset_id.lower():
        # Wide-brim desert hat
        c.fill_rounded_rect(92, 52, 164, 82, 14, (166, 112, 56, 255))
        c.fill_rounded_rect(54, 78, 202, 90, 7, (134, 86, 38, 255))
    elif "chef" in p or "cheflinh" in asset_id.lower():
        # Chef toque hat
        c.fill_circle(106, 58, 20, (250, 252, 255, 255))
        c.fill_circle(128, 52, 24, (250, 252, 255, 255))
        c.fill_circle(150, 58, 20, (250, 252, 255, 255))
        c.fill_rounded_rect(88, 62, 168, 86, 6, (238, 242, 248, 255))
    elif "fisher" in p or "ongbao" in asset_id.lower():
        # Fisherman bucket/conical hat
        c.fill_polygon([(60, 84), (128, 48), (196, 84)], (218, 186, 112, 255))
        c.fill_capsule(62, 84, 194, 84, 4.5, (168, 134, 68, 255))
    elif "parka" in p or "greybears" in asset_id.lower():
        # Fur-trimmed parka hood collar
        c.fill_arc(128, 166, 62, 16.0, 190, 350, (196, 196, 206, 235))
    elif "medic" in p or "drpriya" in asset_id.lower():
        # Stethoscope around collar
        c.fill_arc(128, 170, 34, 6.0, 20, 160, (48, 56, 68, 255))
        c.fill_circle(128, 204, 10, (196, 208, 224, 255))

    # Crisp Theme Border
    c.stroke_rounded_rect(18, 18, 238, 238, 44, 7.0, rgba(rim_rgb))
    return c


# ---------------------------------------------------------------------------
# 6. FISH ICONS (45)
# ---------------------------------------------------------------------------

FISH_RARITY_PALETTE: Dict[str, Tuple[RGB, RGB, RGB]] = {
    "common": ((42, 104, 152), (22, 58, 96), (156, 218, 246)),
    "uncommon": ((34, 136, 128), (18, 76, 78), (132, 242, 214)),
    "rare": ((44, 92, 196), (22, 46, 122), (146, 206, 255)),
    "epic": ((118, 54, 182), (58, 24, 108), (228, 158, 255)),
    "legendary": ((214, 146, 32), (128, 72, 14), (255, 242, 142)),
}


def render_fish_icon(asset_id: str, fish_meta: Optional[dict]) -> Canvas:
    c = Canvas()
    rarity = (fish_meta or {}).get("rarity", "common")
    is_leg = bool((fish_meta or {}).get("isLegendary", False)) or rarity == "legendary"
    top_rgb, bot_rgb, rim_rgb = FISH_RARITY_PALETTE.get(rarity, FISH_RARITY_PALETTE["common"])
    h_val = int(hashlib.md5(asset_id.encode()).hexdigest()[:8], 16)

    # Aquatic card plate
    c.fill_rounded_rect(22, 26, 234, 238, 38, (0, 0, 0, 74))
    c.fill_rounded_rect(20, 20, 236, 236, 38, rgba(top_rgb), rgba(bot_rgb))
    # Subtle water wave bands
    c.fill_arc(128, 224, 86, 6.0, 205, 335, rgba(lighten(top_rgb, 0.35), 90))
    c.fill_arc(128, 200, 78, 5.0, 210, 330, rgba(lighten(top_rgb, 0.35), 65))
    c.stroke_rounded_rect(24, 24, 232, 232, 36, 6.0, rgba(rim_rgb, 215))

    # Deterministic species body color
    body_palettes = [
        (192, 214, 232), (236, 148, 78), (94, 186, 226), (224, 96, 86),
        (146, 212, 134), (238, 206, 84), (178, 142, 228), (118, 156, 178),
    ]
    body_rgb = (252, 214, 78) if is_leg else body_palettes[h_val % len(body_palettes)]
    fin_rgb = (255, 244, 172) if is_leg else darken(body_rgb, 0.72)
    belly_rgb = lighten(body_rgb, 0.45)
    k = asset_id.lower()
    dark = (22, 26, 34, 255)

    if any(w in k for w in ("crab", "lobster", "shrimp", "prawn")):
        # Crustacean silhouette
        shell = (224, 76, 54) if "crab" in k or "lobster" in k else (244, 134, 98)
        c.fill_ellipse(128, 138, 48, 34, rgba(shell))
        c.fill_ellipse(128, 132, 34, 22, rgba(lighten(shell, 0.18)))
        for sx in (-1, 1):
            c.fill_capsule(128 + sx * 36, 114, 128 + sx * 56, 82, 10.0, rgba(shell))
            c.fill_circle(128 + sx * 58, 78, 14, rgba(shell))
            for ly in (132, 148, 162):
                c.fill_capsule(128 + sx * 40, ly, 128 + sx * 68, ly + 12, 4.5, rgba(darken(shell, 0.8)))
        c.fill_circle(114, 114, 6, dark)
        c.fill_circle(142, 114, 6, dark)
    elif any(w in k for w in ("squid", "octopus", "kraken")):
        # Cephalopod silhouette
        c.fill_ellipse(128, 96, 38, 46, rgba(body_rgb))
        for tx in (86, 106, 128, 150, 170):
            c.fill_capsule(tx, 132, tx + (tx - 128) * 0.25, 192, 6.5, rgba(fin_rgb))
        c.fill_circle(114, 108, 7, (255, 255, 255, 255))
        c.fill_circle(142, 108, 7, (255, 255, 255, 255))
        c.fill_circle(114, 108, 3.5, dark)
        c.fill_circle(142, 108, 3.5, dark)
    elif any(w in k for w in ("eel", "oarfish", "snake", "barracuda")):
        # Elongated ribbon/eel fish
        pts = [(64, 144), (96, 112), (132, 144), (168, 112), (196, 136)]
        c.stroke_polygon(pts, 28.0, rgba(body_rgb), closed=False)
        c.stroke_polygon(pts, 12.0, rgba(fin_rgb), closed=False)
        c.fill_circle(68, 138, 5.5, dark)
    elif any(w in k for w in ("ray", "manta", "flounder", "halibut")):
        # Flat diamond ray
        c.fill_polygon([(128, 64), (196, 124), (128, 172), (60, 124)], rgba(body_rgb))
        c.fill_capsule(128, 168, 128, 206, 4.5, rgba(fin_rgb))
        c.fill_circle(114, 108, 5.5, dark)
        c.fill_circle(142, 108, 5.5, dark)
    else:
        # Classic stylized fish (with dorsal, tail, pectoral fins + stripes)
        body_rx = 58 if any(w in k for w in ("tuna", "marlin", "shark", "sword", "king", "leviathan", "whale")) else 50
        body_ry = 34 if "puff" in k or "sunfish" in k or "koi" in k else 28
        # Tail fin
        c.fill_polygon([(164, 128), (206, 92), (194, 128), (206, 164)], rgba(fin_rgb))
        # Dorsal fin
        c.fill_polygon([(98, 104), (134, 72), (162, 106)], rgba(fin_rgb))
        # Ventral fin
        c.fill_polygon([(118, 152), (144, 176), (156, 152)], rgba(fin_rgb))
        # Sword bill if marlin/swordfish
        if "sword" in k or "marlin" in k:
            c.fill_capsule(44, 124, 82, 126, 4.0, rgba(fin_rgb))
        # Main body & belly highlight
        c.fill_ellipse(120, 128, body_rx, body_ry, rgba(body_rgb))
        c.fill_ellipse(118, 138, body_rx * 0.72, body_ry * 0.45, rgba(belly_rgb, 180))
        # Stripes or spots
        stripe_col = rgba(darken(body_rgb, 0.58), 165)
        for sx in (110, 128, 146):
            c.fill_capsule(sx, 108, sx - 6, 144, 3.2, stripe_col)
        # Eye & gill
        c.fill_circle(88, 120, 8.5, (255, 255, 255, 255))
        c.fill_circle(87, 120, 4.5, dark)
        c.fill_arc(104, 128, 14, 3.5, -55, 55, rgba(darken(body_rgb, 0.55), 200))

    # Legendary golden star crest
    if is_leg:
        c.fill_polygon(star_pts(198, 56, 22, 10, 5), (255, 232, 86, 255))
        c.fill_circle(198, 56, 6, (255, 255, 240, 255))
    return c


# ---------------------------------------------------------------------------
# 7. FOOD & DRINK ICONS (36+)
# ---------------------------------------------------------------------------

CUISINE_PALETTE: Dict[str, Tuple[RGB, RGB, RGB]] = {
    "cuisine_viet_harbor": ((196, 76, 52), (118, 36, 26), (252, 214, 102)),
    "cuisine_neon_izakaya": ((54, 48, 118), (26, 22, 68), (248, 106, 152)),
    "cuisine_valdoro_italian": ((148, 38, 44), (82, 18, 24), (242, 202, 92)),
    "cuisine_sierra_cantina": ((214, 118, 38), (132, 58, 18), (112, 218, 116)),
    "cuisine_helix_bistro": ((52, 96, 128), (28, 54, 78), (236, 214, 148)),
    "cuisine_harbor_pub": ((132, 82, 42), (76, 44, 22), (246, 198, 76)),
    "cuisine_maple_diner": ((196, 62, 68), (124, 32, 38), (248, 226, 168)),
    "cuisine_salt_rock_seafood": ((36, 118, 146), (18, 66, 88), (252, 188, 92)),
}


def render_food_icon(asset_id: str, food_meta: Optional[dict]) -> Canvas:
    c = Canvas()
    cuisine = (food_meta or {}).get("cuisineId", "cuisine_viet_harbor")
    top_rgb, bot_rgb, acc_rgb = CUISINE_PALETTE.get(cuisine, ((186, 92, 48), (112, 46, 24), (252, 218, 126)))
    h_val = int(hashlib.md5(asset_id.encode()).hexdigest()[:8], 16)

    c.fill_rounded_rect(22, 26, 234, 238, 38, (0, 0, 0, 74))
    c.fill_rounded_rect(20, 20, 236, 236, 38, rgba(top_rgb), rgba(bot_rgb))
    c.stroke_rounded_rect(24, 24, 232, 232, 36, 5.0, rgba(acc_rgb, 190))

    k = asset_id.lower()
    w = (248, 246, 240, 255)
    plate_rim = (218, 214, 204, 255)

    if any(x in k for x in ("coffee", "espresso", "tea", "horchata", "pint", "ale", "mocktail", "cooler", "soda", "smoothie", "drink", "beer", "wine", "cider", "lemonade", "matcha")):
        # Beverage cup / tall glass / mug
        drink_col = (84, 52, 34) if any(x in k for x in ("coffee", "espresso")) else (
            (118, 192, 86) if "matcha" in k else (
            (236, 178, 58) if any(x in k for x in ("pint", "ale", "beer", "ginger")) else (
            (242, 228, 196) if "horchata" in k else (238, 126, 92))))
        if "espresso" in k or "coffee" in k:
            c.fill_rounded_rect(82, 92, 166, 178, 22, w)
            c.stroke_circle(166, 134, 20, 10.0, w)
            c.fill_ellipse(124, 96, 36, 12, rgba(drink_col))
            c.fill_ellipse(124, 182, 54, 12, plate_rim)
        else:
            c.fill_polygon([(86, 76), (170, 76), (158, 192), (98, 192)], (232, 246, 252, 210))
            c.fill_polygon([(92, 94), (164, 94), (154, 186), (102, 186)], rgba(drink_col))
            c.fill_rounded_rect(88, 72, 168, 92, 10, (255, 252, 242, 235))
            c.fill_capsule(142, 52, 132, 118, 4.5, (238, 72, 86, 255))
    elif any(x in k for x in ("pho", "ramen", "soup", "stew", "chowder", "noodle", "broth", "bowl", "rice")):
        # Steaming hot bowl + chopsticks
        c.fill_ellipse(128, 148, 66, 44, (242, 240, 234, 255))
        c.fill_rounded_rect(64, 106, 192, 154, 12, (242, 240, 234, 255))
        broth = (196, 118, 48) if "pho" in k or "ramen" in k else ((232, 184, 62) if "corn" in k else (228, 222, 204))
        c.fill_ellipse(128, 118, 58, 24, rgba(broth))
        c.fill_circle(106, 118, 12, (238, 236, 224, 255))
        c.fill_circle(106, 118, 6, (242, 164, 42, 255))
        c.fill_circle(144, 114, 10, (68, 168, 76, 255))
        c.fill_capsule(96, 78, 192, 98, 4.0, (132, 78, 42, 255))
        c.fill_capsule(98, 64, 194, 88, 4.0, (132, 78, 42, 255))
    elif any(x in k for x in ("burger", "sandwich", "banhmi", "sub", "slider")):
        # Layered burger / sandwich
        c.fill_ellipse(128, 98, 56, 28, (226, 152, 64, 255))
        c.fill_rounded_rect(72, 114, 184, 130, 8, (74, 186, 76, 255))
        c.fill_rounded_rect(74, 128, 182, 146, 8, (112, 54, 34, 255))
        c.fill_rounded_rect(76, 142, 180, 154, 6, (246, 198, 52, 255))
        c.fill_rounded_rect(74, 154, 182, 178, 14, (218, 146, 62, 255))
        for sx in (104, 128, 152):
            c.fill_circle(sx, 86, 3.5, (255, 244, 206, 255))
    elif any(x in k for x in ("pizza", "pie", "tart", "cake", "pancake")):
        if "pancake" in k:
            for py in (154, 132, 110):
                c.fill_ellipse(128, py, 56, 20, (216, 144, 58, 255))
            c.fill_rounded_rect(112, 92, 144, 110, 4, (252, 224, 92, 255))
        else:
            c.fill_polygon([(128, 62), (192, 182), (64, 182)], (232, 168, 72, 255))
            c.fill_polygon([(128, 74), (180, 170), (76, 170)], (246, 208, 86, 255))
            for px, py in ((128, 112), (108, 146), (146, 148)):
                c.fill_circle(px, py, 11, (206, 52, 48, 255))
    elif any(x in k for x in ("taco", "burrito", "gyoza", "dumpling", "empanada")):
        c.fill_ellipse(128, 146, 62, 42, (238, 192, 86, 255))
        c.fill_rounded_rect(64, 144, 192, 194, 8, rgba(bot_rgb))
        c.fill_circle(98, 128, 12, (74, 182, 76, 255))
        c.fill_circle(128, 122, 13, (218, 62, 54, 255))
        c.fill_circle(158, 128, 12, (246, 208, 66, 255))
        c.fill_arc(128, 154, 58, 14.0, 190, 350, (232, 178, 74, 255))
    elif any(x in k for x in ("sushi", "sashimi", "roll", "nigiri")):
        c.fill_rounded_rect(54, 96, 202, 174, 14, (62, 44, 34, 255))
        for rx in (92, 164):
            c.fill_rounded_rect(rx - 24, 114, rx + 24, 156, 14, w)
            c.fill_rounded_rect(rx - 22, 108, rx + 22, 132, 10, (242, 112, 74, 255))
    else:
        # Gourmet plated entree (steak, seabass, prawns, pasta, fries, wings, etc.)
        c.fill_circle(128, 132, 68, w)
        c.stroke_circle(128, 132, 54, 4.0, plate_rim)
        entree_col = (232, 112, 68) if any(x in k for x in ("prawn", "shrimp", "lobster", "crab", "salmon")) else (
            (142, 76, 44) if any(x in k for x in ("steak", "beef", "ribs", "pork", "lamb", "wings")) else (
            (236, 192, 72) if any(x in k for x in ("fries", "pasta", "mac", "risotto", "carbonara")) else (
            (196, 152, 86) if h_val % 2 == 0 else (218, 134, 72))))
        c.fill_ellipse(124, 134, 42, 26, rgba(entree_col))
        c.fill_circle(154, 114, 14, (74, 178, 82, 255))
        c.fill_circle(102, 112, 10, (242, 206, 68, 255))
    return c


# ---------------------------------------------------------------------------
# 8. VEHICLE ICONS (22)
# ---------------------------------------------------------------------------

VEH_CAT_COLORS: Dict[str, Tuple[RGB, RGB, RGB]] = {
    "personal_board": ((228, 118, 42), (146, 62, 22), (255, 224, 112)),
    "personal_micro": ((42, 168, 138), (22, 98, 86), (156, 248, 226)),
    "two_wheeler": ((214, 58, 72), (128, 28, 42), (255, 198, 112)),
    "passenger": ((56, 118, 196), (28, 62, 118), (178, 218, 255)),
    "commercial": ((196, 152, 42), (118, 84, 18), (255, 238, 146)),
    "maritime": ((28, 124, 176), (14, 66, 106), (146, 236, 252)),
    "aviation": ((86, 96, 128), (44, 50, 74), (242, 196, 78)),
}


def render_vehicle_icon(asset_id: str, veh_meta: Optional[dict]) -> Canvas:
    c = Canvas()
    cat = (veh_meta or {}).get("category", "passenger")
    top_rgb, bot_rgb, acc_rgb = VEH_CAT_COLORS.get(cat, VEH_CAT_COLORS["passenger"])
    h_val = int(hashlib.md5(asset_id.encode()).hexdigest()[:8], 16)

    c.fill_rounded_rect(22, 26, 234, 238, 34, (0, 0, 0, 78))
    c.fill_rounded_rect(20, 20, 236, 236, 34, rgba(top_rgb), rgba(bot_rgb))
    c.fill_rounded_rect(30, 30, 226, 226, 26, (16, 22, 32, 115))
    c.stroke_rounded_rect(24, 24, 232, 232, 32, 5.0, rgba(acc_rgb, 195))

    k = asset_id.lower()
    w = (242, 246, 252, 255)
    dark = (22, 26, 34, 255)
    glass = (128, 212, 246, 235)
    tire = (30, 34, 42, 255)
    rim = (198, 208, 222, 255)

    body_cols = [(228, 68, 64), (58, 142, 228), (242, 192, 52), (236, 240, 246), (52, 176, 112), (168, 86, 218)]
    body = (246, 198, 42) if "taxi" in k else (
        (68, 76, 88) if "armored" in k else (
        (228, 52, 62) if "sports" in k else (
        (46, 52, 64) if "luxury" in k else (
        (168, 34, 58) if "faction" in k else body_cols[h_val % len(body_cols)]))))

    if "skateboard" in k:
        c.fill_capsule(62, 148, 194, 116, 12.0, rgba(body))
        c.fill_circle(92, 156, 12, (248, 204, 62, 255))
        c.fill_circle(166, 138, 12, (248, 204, 62, 255))
    elif "scooter" in k:
        c.fill_capsule(74, 166, 172, 166, 7.0, rgba(body))
        c.fill_capsule(166, 166, 152, 76, 6.0, rim)
        c.fill_capsule(136, 76, 168, 76, 5.5, dark)
        c.fill_circle(80, 174, 14, tire)
        c.fill_circle(172, 174, 14, tire)
    elif "bicycle" in k or "ebike" in k:
        c.stroke_circle(82, 160, 26, 7.0, tire)
        c.stroke_circle(174, 160, 26, 7.0, tire)
        c.stroke_polygon([(82, 160), (118, 114), (160, 114), (174, 160), (124, 160)], 6.5, rgba(body), closed=True)
        c.fill_capsule(110, 102, 128, 102, 5.0, dark)
        c.fill_capsule(156, 98, 174, 98, 5.0, dark)
        if "ebike" in k:
            c.fill_rounded_rect(116, 126, 152, 146, 5, (76, 242, 156, 255))
    elif "moped" in k or "motorcycle" in k:
        c.fill_circle(82, 162, 24, tire)
        c.fill_circle(82, 162, 11, rim)
        c.fill_circle(174, 162, 24, tire)
        c.fill_circle(174, 162, 11, rim)
        c.fill_polygon([(74, 142), (118, 108), (164, 112), (176, 146), (118, 158)], rgba(body))
        c.fill_capsule(148, 108, 164, 88, 5.5, rim)
        c.fill_circle(182, 118, 8, (255, 242, 156, 255))
    elif "helicopter" in k:
        c.fill_capsule(52, 74, 204, 74, 5.0, w)
        c.fill_capsule(128, 74, 128, 98, 6.0, rim)
        c.fill_ellipse(134, 126, 48, 28, rgba(body))
        c.fill_ellipse(152, 122, 24, 18, glass)
        c.fill_capsule(54, 116, 94, 126, 8.0, rgba(body))
        c.fill_circle(54, 116, 14, rim)
        c.fill_capsule(94, 168, 178, 168, 5.0, rim)
        c.fill_capsule(114, 152, 114, 168, 4.0, rim)
        c.fill_capsule(158, 152, 158, 168, 4.0, rim)
    elif any(x in k for x in ("boat", "trawler")):
        # Maritime vessel + wave
        hull = [(52, 134), (204, 134), (186, 170), (70, 170)]
        c.fill_polygon(hull, rgba(body))
        if "trawler" in k:
            c.fill_rounded_rect(78, 88, 134, 136, 8, w)
            c.fill_rounded_rect(92, 98, 122, 118, 4, glass)
            c.fill_capsule(148, 66, 148, 134, 4.5, rim)
        elif "speedboat" in k:
            c.fill_polygon([(104, 112), (162, 112), (184, 136), (92, 136)], glass)
        else:
            c.fill_rounded_rect(98, 108, 158, 134, 6, w)
        c.fill_arc(128, 198, 64, 7.0, 210, 330, (146, 236, 255, 225))
    elif any(x in k for x in ("bus", "boxtruck", "van", "armored")):
        if "boxtruck" in k:
            c.fill_rounded_rect(54, 82, 148, 158, 8, w)
            c.fill_rounded_rect(152, 104, 202, 158, 10, rgba(body))
            c.fill_rounded_rect(166, 112, 194, 134, 4, glass)
        else:
            c.fill_rounded_rect(54, 88, 202, 162, 14, rgba(body))
            win_y1 = 130 if "bus" in k else 128
            for wx in (66, 100, 134, 168):
                if "van" in k and wx < 130:
                    continue
                c.fill_rounded_rect(wx, 100, wx + 26, win_y1, 4, glass)
        c.fill_circle(88, 166, 20, tire)
        c.fill_circle(88, 166, 9, rim)
        c.fill_circle(172, 166, 20, tire)
        c.fill_circle(172, 166, 9, rim)
    elif "pickup" in k:
        c.fill_rounded_rect(56, 122, 200, 160, 10, rgba(body))
        c.fill_polygon([(112, 92), (168, 92), (184, 126), (112, 126)], rgba(body))
        c.fill_rounded_rect(122, 100, 164, 122, 4, glass)
        c.fill_circle(88, 164, 20, tire)
        c.fill_circle(88, 164, 9, rim)
        c.fill_circle(172, 164, 20, tire)
        c.fill_circle(172, 164, 9, rim)
    else:
        # Car silhouettes (sedan, hatchback, suv, sports, luxury, taxi, faction custom)
        roof_y = 86 if "suv" in k else (100 if "sports" in k else 92)
        c.fill_rounded_rect(52, 124, 204, 162, 14, rgba(body))
        c.fill_polygon([(76, 126), (98, roof_y), (166, roof_y), (186, 126)], rgba(body))
        c.fill_polygon([(88, 124), (104, roof_y + 8), (160, roof_y + 8), (174, 124)], glass)
        if "taxi" in k:
            c.fill_rounded_rect(114, 78, 142, 92, 4, (255, 255, 255, 255))
            for cx in range(72, 184, 24):
                c.fill_rounded_rect(cx, 138, cx + 12, 148, 2, dark)
        if "sports" in k or "faction" in k:
            c.fill_polygon([(50, 114), (66, 114), (72, 126), (56, 126)], dark)
        c.fill_circle(88, 164, 20, tire)
        c.fill_circle(88, 164, 9, rim)
        c.fill_circle(170, 164, 20, tire)
        c.fill_circle(170, 164, 9, rim)
        c.fill_circle(198, 138, 6, (255, 244, 168, 255))
    return c


# ---------------------------------------------------------------------------
# 9. CLOTHING & ACCESSORY ICONS (98)
# ---------------------------------------------------------------------------

CLOTH_SLOT_BG: Dict[str, Tuple[RGB, RGB]] = {
    "top": ((72, 84, 132), (38, 44, 76)),
    "bottom": ((56, 86, 116), (28, 46, 68)),
    "shoes": ((112, 74, 54), (62, 38, 28)),
    "hat": ((118, 68, 112), (64, 34, 62)),
    "glasses": ((48, 112, 124), (24, 62, 72)),
    "bag": ((124, 92, 48), (68, 48, 24)),
    "accessory": ((132, 98, 42), (72, 52, 20)),
}

FABRIC_SWATCHES: List[RGB] = [
    (218, 72, 76), (62, 138, 218), (68, 178, 112), (236, 184, 58),
    (168, 88, 214), (232, 124, 56), (78, 92, 112), (228, 232, 240),
    (46, 52, 64), (176, 112, 76), (54, 186, 196), (218, 92, 152),
]


def render_clothing_icon(asset_id: str, cloth_meta: Optional[dict]) -> Canvas:
    c = Canvas()
    k = asset_id.lower()
    slot = (cloth_meta or {}).get("slot", "")
    if not slot:
        for s in ("top", "bottom", "shoes", "hat", "glasses", "bag", "accessory"):
            if s in k:
                slot = s
                break
        slot = slot or "top"

    h_val = int(hashlib.md5(asset_id.encode()).hexdigest()[:8], 16)
    top_rgb, bot_rgb = CLOTH_SLOT_BG.get(slot, CLOTH_SLOT_BG["top"])
    main_rgb = FABRIC_SWATCHES[h_val % len(FABRIC_SWATCHES)]
    trim_rgb = FABRIC_SWATCHES[(h_val >> 5) % len(FABRIC_SWATCHES)]
    if trim_rgb == main_rgb:
        trim_rgb = lighten(main_rgb, 0.45)

    c.fill_rounded_rect(22, 26, 234, 238, 36, (0, 0, 0, 74))
    c.fill_rounded_rect(20, 20, 236, 236, 36, rgba(top_rgb), rgba(bot_rgb))
    c.stroke_rounded_rect(24, 24, 232, 232, 34, 5.0, rgba(lighten(main_rgb, 0.3), 180))

    dark = (24, 28, 36, 255)
    if slot == "top":
        shirt = [(88, 66), (168, 66), (202, 108), (178, 134), (164, 120), (164, 194), (92, 194), (92, 120), (78, 134), (54, 108)]
        c.fill_polygon(shirt, rgba(main_rgb))
        c.fill_circle(128, 68, 18, rgba(bot_rgb))
        if h_val % 3 == 0:
            c.fill_rounded_rect(92, 128, 164, 144, 4, rgba(trim_rgb))
        elif h_val % 3 == 1:
            c.fill_capsule(128, 84, 128, 192, 3.5, rgba(trim_rgb))
        else:
            c.fill_rounded_rect(134, 104, 154, 124, 4, rgba(trim_rgb))
    elif slot == "bottom":
        pants = [(82, 66), (174, 66), (182, 194), (144, 194), (128, 128), (112, 194), (74, 194)]
        c.fill_polygon(pants, rgba(main_rgb))
        c.fill_rounded_rect(82, 66, 174, 82, 4, rgba(darken(main_rgb, 0.72)))
        c.fill_rounded_rect(120, 66, 136, 82, 3, rgba(trim_rgb))
    elif slot == "shoes":
        c.fill_rounded_rect(64, 122, 196, 166, 18, rgba(main_rgb))
        c.fill_rounded_rect(64, 92, 128, 142, 14, rgba(main_rgb))
        c.fill_rounded_rect(60, 156, 200, 174, 8, (242, 244, 248, 255))
        c.fill_capsule(124, 114, 152, 132, 4.5, rgba(trim_rgb))
    elif slot == "hat":
        if h_val % 2 == 0:
            c.fill_ellipse(128, 124, 52, 38, rgba(main_rgb))
            c.fill_rounded_rect(76, 134, 202, 154, 8, rgba(darken(main_rgb, 0.78)))
            c.fill_circle(128, 112, 10, rgba(trim_rgb))
        else:
            c.fill_rounded_rect(84, 82, 172, 138, 16, rgba(main_rgb))
            c.fill_rounded_rect(54, 132, 202, 152, 8, rgba(darken(main_rgb, 0.8)))
            c.fill_rounded_rect(84, 122, 172, 134, 3, rgba(trim_rgb))
    elif slot == "glasses":
        lens = (32, 38, 48, 235) if h_val % 2 == 0 else (118, 214, 246, 185)
        c.fill_rounded_rect(56, 102, 118, 152, 14, lens)
        c.fill_rounded_rect(138, 102, 200, 152, 14, lens)
        c.stroke_rounded_rect(56, 102, 118, 152, 14, 7.0, rgba(main_rgb))
        c.stroke_rounded_rect(138, 102, 200, 152, 14, 7.0, rgba(main_rgb))
        c.fill_capsule(118, 120, 138, 120, 4.5, rgba(main_rgb))
    elif slot == "bag":
        c.stroke_circle(128, 86, 24, 10.0, rgba(trim_rgb))
        c.fill_rounded_rect(66, 94, 190, 192, 20, rgba(main_rgb))
        c.fill_rounded_rect(82, 132, 174, 174, 10, rgba(darken(main_rgb, 0.76)))
        c.fill_rounded_rect(118, 124, 138, 142, 4, rgba(trim_rgb))
    else:
        # Watch / chain / pendant accessory
        if h_val % 2 == 0:
            c.fill_rounded_rect(108, 56, 148, 200, 10, rgba(darken(main_rgb, 0.72)))
            c.fill_circle(128, 128, 36, (238, 202, 78, 255))
            c.fill_circle(128, 128, 28, (246, 248, 252, 255))
            c.fill_capsule(128, 128, 128, 108, 3.0, dark)
            c.fill_capsule(128, 128, 144, 128, 3.0, dark)
        else:
            c.stroke_circle(128, 116, 42, 8.0, (242, 204, 78, 255))
            c.fill_polygon([(128, 144), (150, 168), (128, 192), (106, 168)], rgba(main_rgb))
    return c


# ---------------------------------------------------------------------------
# Worker Entry Point & Parallel Batch Runner
# ---------------------------------------------------------------------------

def _generate_one(
    task: Tuple[
        str, str, str,
        Optional[dict], Optional[dict], Optional[dict], Optional[dict],
        Optional[dict], Optional[dict], Optional[dict], Optional[dict],
    ]
) -> Tuple[str, int]:
    (
        asset_id, category, out_rel,
        item_meta, mch_meta, npc_meta, worker_meta,
        fish_meta, food_meta, veh_meta, cloth_meta,
    ) = task
    out_path = ROOT / out_rel
    out_path.parent.mkdir(parents=True, exist_ok=True)

    if asset_id.startswith("ICON_App_"):
        canvas = render_app_icon(asset_id)
    elif asset_id.startswith("ICO_Crest_") or category == "crest":
        canvas = render_faction_crest(asset_id)
    elif asset_id.startswith("ICO_Portrait_") or category in ("portrait", "icon_portrait"):
        canvas = render_portrait(asset_id, npc_meta, worker_meta)
    elif asset_id.startswith("ICO_Fish_"):
        canvas = render_fish_icon(asset_id, fish_meta)
    elif asset_id.startswith("ICO_Food_") or category == "icon_food":
        canvas = render_food_icon(asset_id, food_meta)
    elif asset_id.startswith("ICO_Veh_") or category == "icon_vehicle":
        canvas = render_vehicle_icon(asset_id, veh_meta)
    elif asset_id.startswith("ICO_Cloth_") or category == "icon_clothing":
        canvas = render_clothing_icon(asset_id, cloth_meta)
    elif asset_id.startswith("ICO_Mch_"):
        canvas = render_machine_icon(asset_id, mch_meta)
    elif asset_id.startswith("ICO_Item_"):
        canvas = render_item_icon(asset_id, item_meta)
    else:
        canvas = render_item_icon(asset_id, item_meta)

    png_bytes = canvas.to_png_bytes()
    out_path.write_bytes(png_bytes)
    return (out_rel, len(png_bytes))


def load_metadata() -> Tuple[
    Dict[str, dict], Dict[str, dict], Dict[str, dict], Dict[str, dict],
    Dict[str, dict], Dict[str, dict], Dict[str, dict], Dict[str, dict],
]:
    items = json.loads((DATA_DIR / "items.json").read_text(encoding="utf-8")).get("items", [])
    items_by_icon = {i["iconId"]: i for i in items if "iconId" in i}

    machines = json.loads((DATA_DIR / "machines.json").read_text(encoding="utf-8")).get("machines", [])
    mchs_by_icon = {m["iconId"]: m for m in machines if "iconId" in m}

    npcs = json.loads((DATA_DIR / "special_npcs.json").read_text(encoding="utf-8")).get("npcs", [])
    npcs_by_icon = {n["portraitIconId"]: n for n in npcs if "portraitIconId" in n}

    workers = json.loads((DATA_DIR / "workers.json").read_text(encoding="utf-8")).get("visualVariants", [])
    workers_by_icon = {w["portraitIconId"]: w for w in workers if "portraitIconId" in w}

    fish_by_icon: Dict[str, dict] = {}
    fish_path = DATA_DIR / "fish.json"
    if fish_path.is_file():
        for fi in json.loads(fish_path.read_text(encoding="utf-8")).get("fish", []):
            if "iconId" in fi:
                fish_by_icon[fi["iconId"]] = fi

    foods_by_icon: Dict[str, dict] = {}
    foods_path = DATA_DIR / "foods.json"
    if foods_path.is_file():
        for fd in json.loads(foods_path.read_text(encoding="utf-8")).get("dishes", []):
            if "iconId" in fd:
                foods_by_icon[fd["iconId"]] = fd

    vehs_by_icon: Dict[str, dict] = {}
    vehs_path = DATA_DIR / "vehicles.json"
    if vehs_path.is_file():
        for vh in json.loads(vehs_path.read_text(encoding="utf-8")).get("vehicles", []):
            if "iconId" in vh:
                vehs_by_icon[vh["iconId"]] = vh

    cloth_by_icon: Dict[str, dict] = {}
    cloth_path = DATA_DIR / "clothing.json"
    if cloth_path.is_file():
        cloth_data = json.loads(cloth_path.read_text(encoding="utf-8"))
        for slot_list in ("tops", "bottoms", "shoes", "hats", "glasses", "bags", "accessories"):
            for cl in cloth_data.get(slot_list, []):
                if isinstance(cl, dict) and "iconId" in cl:
                    cloth_by_icon[cl["iconId"]] = cl

    return (
        items_by_icon, mchs_by_icon, npcs_by_icon, workers_by_icon,
        fish_by_icon, foods_by_icon, vehs_by_icon, cloth_by_icon,
    )


def verify_png(path: Path) -> Tuple[bool, str]:
    if not path.exists():
        return False, "missing"
    data = path.read_bytes()
    if len(data) < 33:
        return False, f"too small ({len(data)} bytes)"
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        return False, "invalid PNG signature"
    if data[12:16] != b"IHDR":
        return False, "missing IHDR"
    w, h, bit_depth, color_type = struct.unpack("!IIBB", data[16:26])
    if w != SIZE or h != SIZE:
        return False, f"wrong dimensions {w}x{h}"
    if color_type != 6 or bit_depth != 8:
        return False, f"unexpected format bit_depth={bit_depth} color_type={color_type}"
    return True, f"{len(data)}B"


def main() -> int:
    t0 = time.perf_counter()
    force = "--force" in sys.argv
    (
        items_by_icon, mchs_by_icon, npcs_by_icon, workers_by_icon,
        fish_by_icon, foods_by_icon, vehs_by_icon, cloth_by_icon,
    ) = load_metadata()

    with CSV_PATH.open("r", encoding="utf-8-sig", newline="") as f:
        rows = [r for r in csv.DictReader(f) if "Art/Icons/" in r.get("outputPath", "")]

    tasks = []
    preserved = 0
    for r in rows:
        out_path = ROOT / r["outputPath"]
        if not force and r.get("status") == "ready" and verify_png(out_path)[0]:
            preserved += 1
            continue
        aid = r["assetId"]
        tasks.append(
            (
                aid,
                r["category"],
                r["outputPath"],
                items_by_icon.get(aid),
                mchs_by_icon.get(aid),
                npcs_by_icon.get(aid),
                workers_by_icon.get(aid),
                fish_by_icon.get(aid),
                foods_by_icon.get(aid),
                vehs_by_icon.get(aid),
                cloth_by_icon.get(aid),
            )
        )

    workers = max(1, min(os.cpu_count() or 4, 16))
    print(f"[generate_icons] Generating {len(tasks)} pending/missing 256x256 RGBA PNG icons "
          f"(preserving {preserved} valid ready icons) using {workers} workers...")

    total_bytes = 0
    if tasks:
        with ProcessPoolExecutor(max_workers=workers) as ex:
            for out_rel, nbytes in ex.map(_generate_one, tasks, chunksize=4):
                total_bytes += nbytes

    # Verify 100% of Icons/ rows
    failures = []
    for r in rows:
        p = ROOT / r["outputPath"]
        ok, info = verify_png(p)
        if not ok:
            failures.append((r["assetId"], r["outputPath"], info))

    dt = time.perf_counter() - t0
    print(f"[generate_icons] Verified {len(rows) - len(failures)}/{len(rows)} valid 256x256 RGBA PNGs "
          f"(generated {len(tasks)}, {total_bytes / 1024:.1f} KB new) in {dt:.2f}s.")
    if failures:
        for fid, fpath, finfo in failures[:20]:
            print(f"  FAIL: {fid} ({fpath}): {finfo}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
