"""python -m unittest discover -s toolbox/tests -p test_readme_pictures.py"""
import contextlib
import io
import re
import sys
import tempfile
import unittest
from pathlib import Path
from xml.dom import minidom

from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
import readme_pictures as rp  # noqa: E402

LOG = "".join("     %-11s %-14s answered  46.7 %%, off by %4.1f %% (-6.8), within 10 %%  71.4 %%\n" % (k, p, v)
              for k, v in (("before", 12.0), ("Valorant", 3.0), ("Apex", 1.0)) for p, _ in rp.PLAYERS)


class ReadmePicturesTest(unittest.TestCase):
    def test_numbers_come_from_the_log(self):
        self.assertEqual(rp.finder_errors(LOG)["shaky tracker"], (12.0, 3.0))
        with self.assertRaises(ValueError):
            rp.finder_errors(LOG.replace("slow arm", "someone else"))

    def test_real_weights_add_up(self):
        rows = rp.weights((rp.ROOT / "src" / "Core" / "SensScenarios.cs").read_text(encoding="utf-8"))
        for r in rows.values():
            self.assertAlmostEqual(sum(r), 100)
        self.assertGreater(rows["Tracking"][2], rows["Precise"][2])

    def test_makes_everything_the_readme_shows(self):
        with tempfile.TemporaryDirectory(prefix="aim readme ") as d:
            d = Path(d)
            for s in rp.PICTURES.values():
                Image.new("RGB", (2560, 1440)).save(d / (s + "_1440.png"))
            (d / "log.txt").write_text(LOG, encoding="utf-8")
            with contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(rp.main(["--log", str(d / "log.txt"), "--shots", str(d), "--out", str(d / "out")]), 0)
            made = {p.name for p in (d / "out").iterdir()}
            for s in (d / "out").glob("*.svg"):
                minidom.parse(str(s))
        readme = (rp.ROOT / "README.md").read_text(encoding="utf-8")
        used = set(re.findall(r"docs/readme/([\w.-]+)", readme))
        self.assertEqual(used - made, set())
        self.assertTrue(used)


if __name__ == "__main__":
    unittest.main()
