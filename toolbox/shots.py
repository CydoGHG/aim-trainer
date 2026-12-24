"""Takes a picture of every screen (hidden, with made-up data) and puts them on one contact sheet.

    python toolbox\\shots.py                          build/shots/*.png and build/shots/contact.png
    python toolbox\\shots.py --only play --size 1440  only some pictures, from the large set
    python toolbox\\shots.py --no-run                 only make the sheet again
"""
import argparse
import subprocess
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent.parent
THUMB = (640, 360)
GAP, LABEL = 12, 24


def pictures(folder, size, only=""):
    return sorted(p for p in Path(folder).glob("*_%d.png" % size) if only.lower() in p.stem.lower())


def contact_sheet(files, out, columns=4, thumb=THUMB):
    """One picture with all files, each with its name below. Returns its size."""
    if not files:
        raise ValueError("no pictures to put on the sheet")
    columns = min(columns, len(files))
    rows = (len(files) + columns - 1) // columns
    cell_w, cell_h = thumb[0] + GAP, thumb[1] + LABEL + GAP
    sheet = Image.new("RGB", (columns * cell_w + GAP, rows * cell_h + GAP), (70, 72, 78))
    draw = ImageDraw.Draw(sheet)
    font = ImageFont.load_default()
    for i, path in enumerate(files):
        x, y = GAP + i % columns * cell_w, GAP + i // columns * cell_h
        with Image.open(path) as im:
            im = im.convert("RGB")
            im.thumbnail(thumb)
            sheet.paste(im, (x, y))
        draw.text((x, y + thumb[1] + 5), Path(path).stem, fill=(235, 235, 235), font=font)
    sheet.save(out)
    return sheet.size


def main(argv=None):
    p = argparse.ArgumentParser(description="Pictures of every screen, plus a contact sheet.")
    p.add_argument("--exe", type=Path, default=ROOT / "dist" / "AimTrainer.exe")
    p.add_argument("--out", type=Path, default=ROOT / "build" / "shots")
    p.add_argument("--size", type=int, choices=(720, 1440), default=720, help="which set goes on the sheet")
    p.add_argument("--only", default="", help="only pictures with this text in their name on the sheet")
    p.add_argument("--no-run", action="store_true", help="use the pictures that are already there")
    a = p.parse_args(argv)
    if not a.no_run:
        if not a.exe.is_file():
            print("%s is missing. Run python toolbox\\build.py first." % a.exe)
            return 1
        a.out.mkdir(parents=True, exist_ok=True)
        for old in a.out.glob("*_*.png"):  # so a screen that is gone does not stay on the sheet
            old.unlink()
        if subprocess.run([str(a.exe), "--shots", str(a.out.resolve())], stdin=subprocess.DEVNULL, timeout=300).returncode:
            print("Taking the pictures failed.")
            return 1
    files = pictures(a.out, a.size, a.only)
    if not files:
        print("No pictures in %s." % a.out)
        return 1
    sheet = a.out / "contact.png"
    contact_sheet(files, sheet)
    print("%s (%d pictures)" % (sheet, len(files)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
