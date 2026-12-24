import pathlib
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent.parent))
import test as tool


class TestTool(unittest.TestCase):
    def test_sources(self):
        names = [f.name for f in tool.sources()]
        self.assertIn("Contracts.cs", names)
        self.assertIn("CoreTests.cs", names)
        self.assertFalse([f for f in tool.sources() if "Platform" in f.parts])

    def test_build_reports_errors(self):
        with tempfile.TemporaryDirectory(dir=tool.ROOT / "build") as d:
            d = pathlib.Path(d)
            (d / "bad.cs").write_text("class A { int }")
            self.assertNotEqual(tool.build([d / "bad.cs"], d / "bad.exe"), 0)
            (d / "ok.cs").write_text("class A { static int Main() { return 3; } }")
            self.assertEqual(tool.build([d / "ok.cs"], d / "ok.exe"), 0)
            self.assertEqual(subprocess.run([str(d / "ok.exe")]).returncode, 3)

    def test_filter_and_exit_code(self):
        self.assertEqual(tool.main(["--filter", "games:"]), 0)
        self.assertEqual(tool.main(["--filter", "no such test"]), 1)


if __name__ == "__main__":
    unittest.main()
