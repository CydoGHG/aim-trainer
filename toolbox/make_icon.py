"""Draws assets/icon.ico: an open aim ring with a centre dot and one target in the gap.

    python toolbox\\make_icon.py
"""
import io
import os
import struct

from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ACCENT = (0x47, 0xCB, 0xA8, 255)
BACK = (0x0C, 0x11, 0x14, 255)
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]


def draw(size):
    """One size, drawn 8x larger and scaled down. Small sizes get heavier strokes."""
    n = size * 8
    img = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([0, 0, n - 1, n - 1], radius=n * 0.22, fill=BACK)
    small = size <= 24
    radius = n * (0.33 if small else 0.31)
    width = n * (0.125 if small else 0.085)
    dot = n * (0.115 if small else 0.085)
    c = n / 2.0
    outer = radius + width / 2
    # Pillow angles run clockwise from 3 o'clock: the gap is at the upper right.
    d.arc([c - outer, c - outer, c + outer, c + outer], start=0, end=270, fill=ACCENT, width=int(round(width)))
    for x, y in ((c + radius, c), (c, c - radius)):   # round the two ends
        d.ellipse([x - width / 2, y - width / 2, x + width / 2, y + width / 2], fill=ACCENT)
    d.ellipse([c - dot, c - dot, c + dot, c + dot], fill=ACCENT)
    target = radius * 0.707
    d.ellipse([c + target - dot, c - target - dot, c + target + dot, c - target + dot], fill=ACCENT)
    return img.resize((size, size), Image.LANCZOS)


def encode(img):
    """One icon entry. PNG only at 256: .NET cannot turn smaller PNG entries into bitmaps."""
    size = img.width
    if size >= 256:
        out = io.BytesIO()
        img.save(out, format="PNG")
        return out.getvalue()
    header = struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    pixels = img.transpose(Image.FLIP_TOP_BOTTOM).tobytes("raw", "BGRA")
    mask = bytes((size + 31) // 32 * 4 * size)   # unused: the alpha channel decides
    return header + pixels + mask


def write(path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    entries = [(s, encode(draw(s))) for s in SIZES]
    offset = 6 + 16 * len(entries)
    with open(path, "wb") as f:
        f.write(struct.pack("<HHH", 0, 1, len(entries)))
        for size, data in entries:
            f.write(struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset))
            offset += len(data)
        for _, data in entries:
            f.write(data)


if __name__ == "__main__":
    out = os.path.join(ROOT, "assets", "icon.ico")
    write(out)
    print("%s (%d bytes)" % (out, os.path.getsize(out)))
