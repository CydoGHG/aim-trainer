"""python -m unittest discover -s toolbox/tests -p test_build.py"""
import contextlib
import io
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
import build  # noqa: E402

MAIN = "class P { static int Main() { return 0; } }"


class BuildTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="aim build ")  # with spaces, like many user folders
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)

    def write(self, name, text):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")
        return path

    def run_build(self):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            return build.build_app(self.root), out.getvalue()

    def test_builds_and_keeps_data(self):
        self.write("src/App/Program.cs", MAIN)
        data = self.write("dist/data/profile.json", "keep")
        code, _ = self.run_build()
        self.assertEqual(code, 0)
        exe = (self.root / "dist/AimTrainer.exe").read_bytes()
        self.assertTrue(exe.startswith(b"MZ"))
        self.assertIn(b"PerMonitorV2", exe)
        self.assertIn(b"asInvoker", exe)
        self.assertEqual(data.read_text(), "keep")
        self.assertFalse((self.root / "dist/online.json").exists())

    def test_leaderboard_address_is_shipped_and_overrides_survive_rebuilds(self):
        self.write("src/App/Program.cs", MAIN)
        default = self.write("assets/online.json", '{"url":"https://board.example"}')
        self.assertEqual(self.run_build()[0], 0)
        for folder in ("build", "dist"):
            self.assertEqual((self.root / folder / "online.json").read_bytes(), default.read_bytes())
        custom = self.write("dist/online.json", '{"url":"https://other.example"}')
        self.assertEqual(self.run_build()[0], 0)
        self.assertEqual(custom.read_text(), '{"url":"https://other.example"}')

    def test_version_goes_into_the_exe(self):
        self.write("src/App/Program.cs", MAIN)
        self.write("VERSION", "3.4.5\n")
        self.assertEqual(self.run_build()[0], 0)
        self.assertIn("3.4.5.0".encode("utf-16-le"), (self.root / "dist/AimTrainer.exe").read_bytes())
        self.write("VERSION", "three")
        with self.assertRaises(build.BuildError):
            self.run_build()

    def test_builds_while_a_copy_is_running(self):
        self.write("src/App/P.cs", "class P { static int Main() { System.Console.WriteLine(1); System.Threading.Thread.Sleep(60000); return 0; } }")
        self.assertEqual(self.run_build()[0], 0)
        exes = [self.root / d / "AimTrainer.exe" for d in ("build", "dist")]
        running = [subprocess.Popen([str(e)], stdout=subprocess.PIPE) for e in exes]
        try:
            for p in running:
                p.stdout.readline()     # Windows reads the file while starting; renaming it sooner is another case
            self.write("src/App/P.cs", MAIN)
            self.assertEqual(self.run_build()[0], 0)
            self.assertEqual([p.poll() for p in running], [None, None])
            self.assertEqual(subprocess.run([str(exes[1])], timeout=10).returncode, 0)
        finally:
            for p in running:
                p.kill()
                p.wait()
                p.stdout.close()
        self.assertEqual(self.run_build()[0], 0)
        self.assertEqual(list(self.root.rglob("*.old-*")), [])

    def test_no_main_is_said_clearly(self):
        self.write("src/A.cs", "// static void Main()\nclass A { string s = \"static int Main(\"; public string S { get { return s; } } }")
        code, text = self.run_build()
        self.assertEqual(code, 2)
        self.assertIn("Main", text)
        self.assertFalse((self.root / "dist/AimTrainer.exe").exists())

    def test_errors_name_file_and_line(self):
        self.write("src/Bad.cs", "class Bad {\n  int x = nope;\n}\n" + MAIN)
        with self.assertRaises(build.BuildError) as e:
            self.run_build()
        self.assertIn("Bad.cs(2", str(e.exception))

    def test_warnings_are_errors(self):
        self.write("src/W.cs", "class W { void F() { int unused; } }\n" + MAIN)
        with self.assertRaises(build.BuildError):
            self.run_build()

    def test_empty_source_folder(self):
        with self.assertRaises(build.BuildError):
            self.run_build()


if __name__ == "__main__":
    unittest.main()
