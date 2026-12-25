import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import workcopy


class WorkCopyTest(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.root, self.copy = Path(self.dir.name, "shared"), Path(self.dir.name, "copy")
        self.put(self.root, "src/a.cs", b"1\r\n2\r\n3\r\n4\r\n5\r\n")
        self.put(self.root, "src/gone.cs", b"x")
        self.put(self.root, "assets/s.pcm", b"\0\1")
        self.put(self.root, "play/data/profile.json", b"private")
        workcopy.start(self.root, self.copy)

    def tearDown(self):
        self.dir.cleanup()

    def put(self, root, name, data):
        workcopy.write(root, name, data)

    def test_only_project_files_are_copied(self):
        self.assertEqual((self.copy / "assets/s.pcm").read_bytes(), b"\0\1")
        self.assertFalse((self.copy / "play").exists())

    def test_both_sides_end_up_in_both_places(self):
        self.put(self.copy, "src/a.cs", b"one\r\n2\r\n3\r\n4\r\n5\r\n")
        self.put(self.copy, "src/new.cs", b"n")
        (self.copy / "src/gone.cs").unlink()
        self.put(self.root, "src/a.cs", b"1\r\n2\r\n3\r\n4\r\nfive\r\n")
        self.put(self.root, "src/theirs.cs", b"t")
        written, bad = workcopy.install(self.root, self.copy)
        self.assertEqual((written, bad), (["src/a.cs", "src/gone.cs", "src/new.cs"], []))
        for root in (self.root, self.copy):
            self.assertEqual((root / "src/a.cs").read_bytes(), b"one\r\n2\r\n3\r\n4\r\nfive\r\n")
            self.assertTrue((root / "src/new.cs").exists() and (root / "src/theirs.cs").exists())
            self.assertFalse((root / "src/gone.cs").exists())
        self.assertEqual(len(list((self.copy / ".before").rglob("a.cs"))), 1)
        self.assertEqual(workcopy.install(self.root, self.copy), ([], []))

    def test_a_conflict_writes_nothing(self):
        self.put(self.copy, "src/a.cs", b"mine\r\n2\r\n3\r\n4\r\n5\r\n")
        self.put(self.copy, "src/new.cs", b"n")
        self.put(self.root, "src/a.cs", b"theirs\r\n2\r\n3\r\n4\r\n5\r\n")
        self.assertEqual(workcopy.install(self.root, self.copy), ([], ["src/a.cs"]))
        self.assertEqual((self.root / "src/a.cs").read_bytes(), b"theirs\r\n2\r\n3\r\n4\r\n5\r\n")
        self.assertFalse((self.root / "src/new.cs").exists())

    def test_binary_files_are_never_mixed(self):
        self.put(self.copy, "assets/s.pcm", b"\0\2")
        self.put(self.root, "assets/s.pcm", b"\0\3")
        self.assertEqual(workcopy.update(self.root, self.copy), ([], ["assets/s.pcm"]))

    def test_the_tool_inside_a_copy_refuses(self):
        # It would take the copy itself for the shared folder and forget which changes are its own.
        with self.assertRaises(SystemExit):
            workcopy.main(["update", str(workcopy.ROOT)])


if __name__ == "__main__":
    unittest.main()
