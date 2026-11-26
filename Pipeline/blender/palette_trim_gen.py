"""
V5 Art V2 Palette & Urban Trim Sheet Generator.

Generates:
    1. Assets/_Project/Art/Materials/palette_main.png (512x512, 16x16 grid, 32x32 px/cell)
    2. Assets/_Project/Art/Materials/trim_urban_v2.png (1024x1024 stylized trim sheet)

Trim Sheet Layout (1024x1024, y=0 is top in PNG, v=1.0 is top in Blender UV):
    - y =   0..255 (v = 0.7500..1.0000): Stylized Old Town Red/Terracotta Brick Courses
    - y = 256..447 (v = 0.5625..0.7500): Stylized Warm Wood Planks (doors, siding, trim)
    - y = 448..639 (v = 0.3750..0.5625): Brushed / Scratched Industrial Metal & Rivet Strip
    - y = 640..831 (v = 0.1875..0.3750): Architectural Door/Window Moldings & Cornice Bands
    - y = 832..1023 (v = 0.0000..0.1875): Street Sign Accents, Hazard Stripes, Vents & Nameplates
"""

import math
import os
import struct
import zlib

from palette_gen import PALETTE_HEX, hex_to_rgb, write_png_rgb, generate_palette


def _clamp8(val: float) -> int:
    if val < 0:
        return 0
    if val > 255:
        return 255
    return int(val)


def _hash2(x: int, y: int) -> float:
    """Deterministic pseudo-random float in [0, 1]."""
    n = (x * 374761393 + y * 668265263) ^ (x * 1274126177)
    n = (n ^ (n >> 13)) * 1274126177
    n = n ^ (n >> 16)
    return (n & 0xFFFF) / 65535.0


def _lerp_rgb(c0, c1, t: float):
    return (
        c0[0] + (c1[0] - c0[0]) * t,
        c0[1] + (c1[1] - c0[1]) * t,
        c0[2] + (c1[2] - c0[2]) * t,
    )


def _mul_rgb(c, f: float):
    return (c[0] * f, c[1] * f, c[2] * f)


def _gen_brick_row(y_local: int, width: int) -> bytes:
    """y_local in 0..255: 8 courses of stylized running-bond brick."""
    course_h = 32
    brick_w = 64
    mortar = 3
    course = y_local // course_h
    cy = y_local % course_h
    x_offset = (brick_w // 2) if (course % 2 == 1) else 0

    mortar_col = (158, 148, 134)
    brick_tones = [
        (178, 86, 66),
        (162, 74, 56),
        (190, 98, 74),
        (146, 66, 52),
        (170, 80, 62),
    ]

    row = bytearray(width * 3)
    for x in range(width):
        bx_total = (x + x_offset) % width
        brick_idx = bx_total // brick_w
        bx = bx_total % brick_w

        if cy < mortar or bx < mortar:
            # Recessed mortar with slight noise
            n = (_hash2(x // 2, y_local // 2) - 0.5) * 10.0
            r, g, b = mortar_col[0] + n, mortar_col[1] + n, mortar_col[2] + n
        else:
            base = brick_tones[(brick_idx * 7 + course * 13) % len(brick_tones)]
            # Stylized top bevel highlight & bottom edge shadow
            shade = 1.0
            if cy <= mortar + 2:
                shade = 1.10
            elif cy >= course_h - 3:
                shade = 0.84
            if bx <= mortar + 2:
                shade *= 1.05
            elif bx >= brick_w - 3:
                shade *= 0.90
            # Subtle vertical gradient across brick face
            grad = 1.04 - 0.08 * (cy / float(course_h))
            grain = (_hash2(brick_idx * 31 + x // 4, course * 17 + y_local // 4) - 0.5) * 8.0
            r = base[0] * shade * grad + grain
            g = base[1] * shade * grad + grain * 0.8
            b = base[2] * shade * grad + grain * 0.7

        idx = x * 3
        row[idx] = _clamp8(r)
        row[idx + 1] = _clamp8(g)
        row[idx + 2] = _clamp8(b)
    return bytes(row)


def _gen_wood_row(y_local: int, width: int) -> bytes:
    """y_local in 0..191: 6 horizontal stylized timber planks with grain & nails."""
    plank_h = 32
    plank = y_local // plank_h
    py = y_local % plank_h
    seam_col = (58, 36, 20)
    wood_tones = [
        (174, 128, 82),
        (156, 112, 68),
        (184, 140, 92),
        (144, 102, 62),
        (166, 120, 76),
        (150, 108, 66),
    ]
    base = wood_tones[plank % len(wood_tones)]
    joint_x = (plank * 317 + 180) % width

    row = bytearray(width * 3)
    for x in range(width):
        if py < 2 or py == plank_h - 1 or abs(x - joint_x) < 2:
            r, g, b = seam_col
        else:
            # Stylized horizontal wood grain waves
            wave = math.sin(x * 0.025 + plank * 2.1 + math.sin(py * 0.45) * 1.4)
            grain = wave * 7.0 + (_hash2(x // 8, y_local // 2) - 0.5) * 5.0
            shade = 1.0
            if py <= 4:
                shade = 1.08
            elif py >= plank_h - 4:
                shade = 0.86
            r = base[0] * shade + grain
            g = base[1] * shade + grain * 0.85
            b = base[2] * shade + grain * 0.65

            # Stylized nail heads near plank joints
            for nx in (joint_x - 14, joint_x + 14):
                nx_wrap = nx % width
                if abs(x - nx_wrap) <= 2 and (abs(py - 8) <= 2 or abs(py - (plank_h - 8)) <= 2):
                    r, g, b = 68, 64, 62
        idx = x * 3
        row[idx] = _clamp8(r)
        row[idx + 1] = _clamp8(g)
        row[idx + 2] = _clamp8(b)
    return bytes(row)


def _gen_metal_row(y_local: int, width: int) -> bytes:
    """y_local in 0..191: Brushed/scratched metal panels + riveted industrial seam strip."""
    row = bytearray(width * 3)
    base_top = (142, 152, 162)
    base_bot = (104, 114, 124)
    is_rivet_band = 128 <= y_local < 192

    for x in range(width):
        if is_rivet_band:
            ry = y_local - 128
            base = (112, 120, 128)
            shade = 1.0
            if ry < 4 or ry >= 60:
                shade = 0.65
            elif ry < 8:
                shade = 1.15
            elif ry >= 56:
                shade = 0.82
            streak = math.sin(x * 0.04 + ry * 0.2) * 3.0 + (_hash2(x // 12, y_local) - 0.5) * 8.0
            r, g, b = base[0] * shade + streak, base[1] * shade + streak, base[2] * shade + streak

            # Rivets every 32px
            rx = x % 32
            dx = rx - 16
            dy = ry - 32
            dist2 = dx * dx + dy * dy
            if dist2 <= 25:
                if dy < 0:
                    r, g, b = 178, 186, 194
                else:
                    r, g, b = 74, 80, 88
            elif dist2 <= 36 and dy > 0:
                r, g, b = 64, 70, 76
        else:
            t = y_local / 128.0
            base = _lerp_rgb(base_top, base_bot, t)
            # Brushed horizontal metal streaks
            streak = (_hash2(x // 16, y_local) - 0.5) * 14.0
            # Occasional subtle diagonal scratch highlight
            scratch_cell = (x + y_local * 3) % 197
            scratch = 22.0 if (scratch_cell == 0 and (x % 43 < 14)) else 0.0
            # Panel seam every 256px
            px = x % 256
            shade = 1.0
            if px < 2 or y_local < 2 or y_local >= 126:
                shade = 0.62
            elif px < 5 or y_local < 5:
                shade = 1.12
            r = base[0] * shade + streak + scratch
            g = base[1] * shade + streak + scratch
            b = base[2] * shade + streak + scratch

        idx = x * 3
        row[idx] = _clamp8(r)
        row[idx + 1] = _clamp8(g)
        row[idx + 2] = _clamp8(b)
    return bytes(row)


def _gen_molding_row(y_local: int, width: int) -> bytes:
    """y_local in 0..191: Architectural door/window moldings, cornice bands & recessed trim."""
    # Profile brightness curve across y_local (stylized horizontal molding strips)
    # 0..47: cream cornice molding with fluted dentils
    # 48..111: stone window sill / header trim
    # 112..191: dark painted wood door frame / shutter molding
    row = bytearray(width * 3)
    for x in range(width):
        if y_local < 48:
            base = (224, 214, 194)
            if y_local < 6:
                shade = 1.10
            elif y_local < 12:
                shade = 0.82
            elif y_local < 34:
                # Dentil blocks every 24px
                dx = x % 24
                shade = 1.06 if dx < 14 else 0.74
            elif y_local < 40:
                shade = 0.70
            else:
                shade = 0.96
            n = (_hash2(x // 4, y_local // 4) - 0.5) * 5.0
            r, g, b = base[0] * shade + n, base[1] * shade + n, base[2] * shade + n
        elif y_local < 112:
            ly = y_local - 48
            base = (196, 188, 174)
            if ly < 5 or ly >= 59:
                shade = 0.72
            elif ly < 14:
                shade = 1.10
            elif 22 <= ly < 42:
                shade = 0.88  # recessed channel
            else:
                shade = 1.0
            # Vertical stone joints every 128px
            if x % 128 < 2:
                shade *= 0.75
            n = (_hash2(x // 4, y_local // 4) - 0.5) * 6.0
            r, g, b = base[0] * shade + n, base[1] * shade + n, base[2] * shade + n
        else:
            ly = y_local - 112
            base = (76, 86, 94)
            if ly < 4 or ly >= 76:
                shade = 0.68
            elif ly < 12:
                shade = 1.16
            elif 20 <= ly < 60:
                # Panel molding frames every 128px
                px = x % 128
                if px < 8 or px >= 120:
                    shade = 1.08
                elif px < 12 or px >= 116:
                    shade = 0.76
                else:
                    shade = 0.92
            else:
                shade = 0.86
            r, g, b = base[0] * shade, base[1] * shade, base[2] * shade

        idx = x * 3
        row[idx] = _clamp8(r)
        row[idx + 1] = _clamp8(g)
        row[idx + 2] = _clamp8(b)
    return bytes(row)


def _gen_accents_row(y_local: int, width: int) -> bytes:
    """
    y_local in 0..191: Street sign accents & urban micro-details in 4 quadrants horizontally:
        x =   0..255: Yellow/Black diagonal hazard stripes
        x = 256..511: Louver vent slats (AC units / industrial vents)
        x = 512..767: Vintage enamel street-sign / house-number plate (navy + cream border)
        x = 768..1023: Warm brass / dark iron signage trim & bolts
    """
    row = bytearray(width * 3)
    for x in range(width):
        if x < 256:
            # Diagonal hazard stripe
            stripe = ((x + y_local) // 24) % 2
            if stripe == 0:
                r, g, b = 232, 186, 42
            else:
                r, g, b = 36, 38, 42
            if y_local < 4 or y_local >= 188:
                r, g, b = r * 0.7, g * 0.7, b * 0.7
        elif x < 512:
            # Louver slats every 16px
            sy = y_local % 16
            if sy < 4:
                r, g, b = 42, 46, 52
            elif sy < 8:
                r, g, b = 152, 160, 168
            else:
                r, g, b = 116, 124, 132
            lx = x - 256
            if lx < 10 or lx >= 246:
                r, g, b = 132, 140, 148
        elif x < 768:
            # Enamel street sign / number plate
            lx = x - 512
            if lx < 12 or lx >= 244 or y_local < 12 or y_local >= 180:
                r, g, b = 228, 222, 206  # cream enamel border
            elif lx < 18 or lx >= 238 or y_local < 18 or y_local >= 174:
                r, g, b = 34, 48, 66
            else:
                # Deep navy sign face with subtle top highlight
                t = y_local / 192.0
                r, g, b = 40 * (1.1 - 0.2 * t), 62 * (1.1 - 0.2 * t), 90 * (1.1 - 0.2 * t)
        else:
            # Brushed brass / copper urban trim strip
            lx = x - 768
            t = y_local / 192.0
            base = _lerp_rgb((218, 178, 92), (154, 118, 52), t)
            streak = (_hash2(lx // 8, y_local) - 0.5) * 10.0
            shade = 1.0
            if y_local < 6 or y_local >= 186:
                shade = 0.70
            elif y_local < 12:
                shade = 1.14
            r, g, b = base[0] * shade + streak, base[1] * shade + streak, base[2] * shade + streak

        idx = x * 3
        row[idx] = _clamp8(r)
        row[idx + 1] = _clamp8(g)
        row[idx + 2] = _clamp8(b)
    return bytes(row)


def generate_trim_urban_v2(output_path: str = None):
    if output_path is None:
        repo_root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
        output_path = os.path.join(
            repo_root, "Assets", "_Project", "Art", "Materials", "trim_urban_v2.png"
        )

    width = 1024
    height = 1024
    rows_rgb = []

    for y in range(height):
        if y < 256:
            rows_rgb.append(_gen_brick_row(y, width))
        elif y < 448:
            rows_rgb.append(_gen_wood_row(y - 256, width))
        elif y < 640:
            rows_rgb.append(_gen_metal_row(y - 448, width))
        elif y < 832:
            rows_rgb.append(_gen_molding_row(y - 640, width))
        else:
            rows_rgb.append(_gen_accents_row(y - 832, width))

    write_png_rgb(output_path, width, height, rows_rgb)
    print(f"[palette_trim_gen] Generated {output_path} ({width}x{height} stylized urban trim sheet)")
    return output_path


def main():
    generate_palette()
    generate_trim_urban_v2()


if __name__ == "__main__":
    main()
