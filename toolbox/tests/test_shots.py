"""python -m unittest discover -s toolbox/tests -p test_shots.py"""
import contextlib
import io
import sys
import tempfile
import unittest
from pathlib import Path

from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
import shots  # noqa: E402


class ShotsTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="aim shots ")
        self.addCleanup(self.tmp.cleanup)
        self.dir = Path(self.tmp.name)
        for i, name in enumerate(["01_home", "02_play", "03_play", "04_result", "05_settings"]):
            for w, h in ((1280, 720), (2560, 1440)):
                Image.new("RGB", (w, h), (200, i * 40, 0)).save(self.dir / ("%s_%d.png" % (name, h)))

    def run_main(self, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            return shots.main(["--out", str(self.dir)] + list(args)), out.getvalue()

    def test_picks_size_and_name(self):
        self.assertEqual(len(shots.pictures(self.dir, 720)), 5)
        self.assertEqual([p.name for p in shots.pictures(self.dir, 1440, "PLAY")], ["02_play_1440.png", "03_play_1440.png"])

    def test_sheet_holds_every_picture(self):
        code, _ = self.run_main("--no-run")
        self.assertEqual(code, 0)
        with Image.open(self.dir / "contact.png") as im:
            self.assertEqual(im.size, (4 * 652 + 12, 2 * 396 + 12))
            self.assertEqual(im.getpixel((12 + 320, 12 + 180)), (200, 0, 0))
            self.assertEqual(im.getpixel((12 + 320, 12 + 396 + 180)), (200, 160, 0))  # the fifth starts row two

    def test_says_what_is_missing(self):
        code, text = self.run_main("--exe", str(self.dir / "none.exe"))
        self.assertEqual(code, 1)
        self.assertIn("build.py", text)
        self.assertEqual(len(shots.pictures(self.dir, 720)), 5)  # nothing deleted
        self.assertEqual(self.run_main("--no-run", "--only", "nothing")[0], 1)


if __name__ == "__main__":
    unittest.main()
