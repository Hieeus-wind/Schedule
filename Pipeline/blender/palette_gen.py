"""
Schedule I-Style 512x512 (16x16 grid, 32x32 px/cell) Shared Color Palette Atlas Generator.

Outputs:
    Assets/_Project/Art/Materials/palette_main.png

Coordinate convention:
    - col: 0..15 (left -> right)
    - row: 0..15 (top -> bottom in PNG image space)
    - Blender UV mapping:
        u_center = (col + 0.5) / 16.0
        v_center = 1.0 - (row + 0.5) / 16.0
"""

import os
import struct
import zlib

# 16 rows x 16 cols hex palette
PALETTE_HEX = [
    # Row 0: Concrete, Asphalt & Neutral Grays
    [
        "#F2EFE9", "#DFDBD2", "#C4BFB4", "#A6A196",
        "#8A857C", "#6E6A63", "#54514C", "#3B3936",
        "#262524", "#181818", "#D4D8DC", "#A8B0B8",
        "#7A848E", "#525B64", "#363D45", "#1E2328",
    ],
    # Row 1: Brick Reds, Terracotta, Rust & Burgundy
    [
        "#D48A76", "#BE6652", "#A54B3A", "#8C3B2D",
        "#732E23", "#59221A", "#B5583B", "#94442B",
        "#783520", "#5C2718", "#C97A68", "#A8544A",
        "#8A2E34", "#6B1E24", "#4A1419", "#C23B2B",
    ],
    # Row 2: Warm Woods, Cardboard & Leather
    [
        "#E3C79E", "#CEAA7A", "#B38856", "#966A3E",
        "#7A512D", "#5E3C20", "#422916", "#2C1B0E",
        "#C7A67B", "#A88459", "#8C5A38", "#6B4226",
        "#4D2E1B", "#331E12", "#D9C29C", "#B89F78",
    ],
    # Row 3: Muted Teals, Olive & Industrial Blues
    [
        "#B5D1CC", "#8AB5AE", "#62948D", "#46756F",
        "#315954", "#203D3A", "#9EB8A2", "#76947A",
        "#597558", "#455C40", "#33452E", "#233020",
        "#6A8A9E", "#4B6A7E", "#334C5E", "#1E3040",
    ],
    # Row 4: Metals, Chrome, Steel, Brass, Gold & Copper
    [
        "#EEF2F5", "#CFD6DC", "#AEB7BF", "#8C969F",
        "#6B747D", "#4B525A", "#30353B", "#1D2024",
        "#F2D27A", "#D9B24C", "#B89235", "#8F6F24",
        "#E09A6C", "#C27648", "#945430", "#689E8E",
    ],
    # Row 5: Industrial Plastics, Safety Yellows, Oranges & Crates
    [
        "#F5D547", "#E0B828", "#C4961A", "#F08A24",
        "#D46A18", "#B04C10", "#E04538", "#B82820",
        "#3B82C4", "#266099", "#3CA368", "#287A4A",
        "#8A4DB8", "#D45B96", "#E8E4DC", "#2B2E33",
    ],
    # Row 6: Neon & Emissive Glow Colors (Windows, LEDs, Signs)
    [
        "#FFF6D6", "#FFE08A", "#FFB84D", "#FF6B35",
        "#FF3B4E", "#FF4DC4", "#B85CFF", "#4DA6FF",
        "#3BF5E0", "#4DFF73", "#B8FF4D", "#FFFF66",
        "#E8F4FF", "#C4E0FF", "#FF9466", "#263038",
    ],
    # Row 7: Skin Tones
    [
        "#FCE5D4", "#F4D0B5", "#E8BA98", "#DAA27C",
        "#C78A62", "#B0724B", "#945B38", "#784628",
        "#5C341D", "#422414", "#E6B8A2", "#C98C78",
        "#A86458", "#8C4B42", "#D4B499", "#B89272",
    ],
    # Row 8: Hair, Eyes & Glasses
    [
        "#1A1817", "#2E2723", "#4A3728", "#6E4E35",
        "#966D42", "#C29B58", "#E0C27A", "#A84A28",
        "#8C8E94", "#C8CCD2", "#F7F7F5", "#2A5C8A",
        "#3B7A4A", "#5C3B24", "#141416", "#38424A",
    ],
    # Row 9: Clothing Fabrics (Trenchcoats, Suits, Denim, Workwear)
    [
        "#1E2024", "#2C2F36", "#3D414A", "#555B66",
        "#222B38", "#2E3F54", "#4A6685", "#7896B5",
        "#3B2822", "#5E3828", "#4A5238", "#7A6F56",
        "#E8E4DA", "#C9D4DE", "#8C232C", "#D4A843",
    ],
    # Row 10: Foliage, Fictional Crops & Soil
    [
        "#8CE06C", "#64B84A", "#459434", "#327328",
        "#24541E", "#183814", "#A8C44A", "#D4A438",
        "#7A4DB8", "#4DB8C4", "#5E4632", "#3E2D1F",
        "#8C7458", "#6E5A44", "#4E3F30", "#9EA884",
    ],
    # Row 11: Urban Stucco, Siding & Pastel Architecture
    [
        "#EBE1CE", "#DFCCA8", "#D4B488", "#C49B6C",
        "#D9C5BE", "#C2A69E", "#BFC9C4", "#A3B5AE",
        "#B5C2CE", "#93A6B8", "#CFC8B8", "#B0A896",
        "#8F887A", "#6E685C", "#4A463E", "#2E2C28",
    ],
    # Row 12: Grime, Weathering & Dark Trim
    [
        "#615B50", "#524D43", "#454038", "#38342D",
        "#2B2823", "#594A3C", "#4A3C30", "#3B2F25",
        "#4A5248", "#3C453B", "#2F382E", "#424A52",
        "#353D45", "#293038", "#5C3B34", "#452B25",
    ],
    # Row 13: Packaging, Cash, Labels & Glass Tints
    [
        "#73A864", "#4F8244", "#D6C8A0", "#C2B084",
        "#E6D8B8", "#D94A38", "#2E66A8", "#E6B83A",
        "#C9B288", "#B8D8E8", "#D8ECF5", "#A0C4D4",
        "#6EA078", "#8C5828", "#E0E4E8", "#383C42",
    ],
    # Row 14: Fictional Liquids, Powders & Crystals
    [
        "#E8F8FF", "#A8E6FF", "#62C4FF", "#9B6BFF",
        "#E06BFF", "#FF6B8B", "#FFB347", "#FFE047",
        "#78F088", "#47D4A8", "#D4F0A8", "#F0C868",
        "#C488FF", "#68F0E8", "#FF8868", "#382848",
    ],
    # Row 15: Pure Grayscale Ramp & High-Contrast Accents
    [
        "#FFFFFF", "#EEEEEE", "#DDDDDD", "#CCCCCC",
        "#BBBBBB", "#999999", "#777777", "#555555",
        "#333333", "#111111", "#000000", "#E63946",
        "#F4A261", "#2A9D8F", "#457B9D", "#1D3557",
    ],
]


def hex_to_rgb(hex_str: str):
    h = hex_str.lstrip("#")
    return int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)


def write_png_rgb(path: str, width: int, height: int, rows_rgb: list):
    """Write an uncompressed/zlib-compressed 8-bit RGB PNG using only Python stdlib."""
    def png_chunk(chunk_type: bytes, data: bytes) -> bytes:
        crc = zlib.crc32(chunk_type + data) & 0xFFFFFFFF
        return struct.pack(">I", len(data)) + chunk_type + data + struct.pack(">I", crc)

    raw = bytearray()
    for row in rows_rgb:
        raw.append(0)  # Filter type 0 (None)
        raw.extend(row)

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)
    idat = zlib.compress(bytes(raw), level=9)

    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n")
        f.write(png_chunk(b"IHDR", ihdr))
        f.write(png_chunk(b"IDAT", idat))
        f.write(png_chunk(b"IEND", b""))


def generate_palette(output_path: str = None):
    if output_path is None:
        repo_root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
        output_path = os.path.join(
            repo_root, "Assets", "_Project", "Art", "Materials", "palette_main.png"
        )

    assert len(PALETTE_HEX) == 16, "Expected 16 rows"
    for r in PALETTE_HEX:
        assert len(r) == 16, "Expected 16 columns per row"

    cell_size = 32
    width = 16 * cell_size
    height = 16 * cell_size

    rows_rgb = []
    for grid_row in range(16):
        scanline = bytearray()
        for grid_col in range(16):
            r, g, b = hex_to_rgb(PALETTE_HEX[grid_row][grid_col])
            scanline.extend(bytes([r, g, b]) * cell_size)
        scanline_bytes = bytes(scanline)
        for _ in range(cell_size):
            rows_rgb.append(scanline_bytes)

    write_png_rgb(output_path, width, height, rows_rgb)
    print(f"[palette_gen] Generated {output_path} ({width}x{height}, 16x16 = 256 cells)")
    return output_path


if __name__ == "__main__":
    generate_palette()
