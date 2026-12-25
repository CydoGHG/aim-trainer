"""Installer tests. Everything goes below a temporary /testroot and HKCU\\Software\\AimTrainerSetupTest.
No window is shown and no real install happens.

    python -m unittest discover -s toolbox\\tests -p test_package.py
"""
import contextlib
import hashlib
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
import winreg

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import make_icon  # noqa: E402
import package  # noqa: E402

KEY = r"Software\AimTrainerSetupTest"
DUMMY = """using System;
class P { static void Main(string[] a) { if (a.Length > 0) System.Threading.Thread.Sleep(60000); Console.Write("%s"); } }
"""


def reg_values():
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, KEY) as k:
            return dict(winreg.EnumValue(k, i)[:2] for i in range(winreg.QueryInfoKey(k)[1]))
    except FileNotFoundError:
        return None


def reg_delete():
    try:
        winreg.DeleteKey(winreg.HKEY_CURRENT_USER, KEY)
    except FileNotFoundError:
        pass


def link_target(link):
    """Where a shortcut points, as Windows reads it."""
    script = ("[Console]::OutputEncoding=[Text.Encoding]::UTF8;"
              "(New-Object -ComObject WScript.Shell).CreateShortcut($env:AT_LINK).TargetPath")
    done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-Command", script],
                          env=dict(os.environ, AT_LINK=link), capture_output=True, timeout=60, check=True,
                          creationflags=subprocess.CREATE_NO_WINDOW)
    return done.stdout.decode("utf-8-sig").strip()


def read(path):
    with open(path, "rb") as f:
        return f.read()


def write(path, data=b"x"):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(data)


class InstallerTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.build = tempfile.mkdtemp(prefix="aimsetup-build-")
        cls.apps, cls.setups = {}, {}
        for tag, version in (("old", "0.1.0"), ("new", "0.2.0")):
            folder = os.path.join(cls.build, tag)
            source = os.path.join(folder, "dummy.cs")
            write(source, (DUMMY % tag).encode("ascii"))
            cls.apps[tag] = os.path.join(folder, "AimTrainer.exe")
            package.compile_cs(cls.apps[tag], [source])
            extra = os.path.join(folder, "extra.dat")
            write(extra, tag.encode("ascii"))
            extras = [extra]
            if tag == "old":
                extras.append(os.path.join(folder, "gone.dat"))
                write(extras[-1])
            cls.setups[tag] = package.build_setup(cls.apps[tag], os.path.join(folder, "out"), version, extras)

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.build, ignore_errors=True)

    def setUp(self):
        reg_delete()
        self.top = tempfile.mkdtemp(prefix="aimsetup-")
        self.root = os.path.join(self.top, "Jürgen Öß Ärger & 100% %TEMP% !x!")
        os.makedirs(self.root)
        self.dir = os.path.join(self.root, "Programs", "AimTrainer")
        self.data = os.path.join(self.root, "AimTrainerData")
        self.start = os.path.join(self.root, "StartMenu", "Aim Trainer.lnk")
        self.desk = os.path.join(self.root, "Desktop", "Aim Trainer.lnk")

    def tearDown(self):
        reg_delete()
        shutil.rmtree(self.top, ignore_errors=True)

    def run_exe(self, exe, *args):
        return subprocess.run([exe, "/quiet", "/nolaunch", "/testroot=" + self.root] + list(args),
                              capture_output=True, timeout=90)

    def install(self, tag="old", *args):
        done = self.run_exe(self.setups[tag], *args)
        self.assertEqual(done.returncode, 0, done.stderr)

    def uninstall(self, *args, exe=None):
        return self.run_exe(exe or os.path.join(self.dir, "Uninstall.exe"), "/uninstall", *args)

    def path(self, name):
        return os.path.join(self.dir, name)

    def wait_gone(self, path):
        end = time.time() + 30
        while os.path.exists(path) and time.time() < end:
            time.sleep(0.2)
        self.assertFalse(os.path.exists(path), path + " is still there")

    def test_install(self):
        self.install("old", "/desktop")
        self.assertEqual(read(self.path("AimTrainer.exe")), read(self.apps["old"]))
        self.assertEqual(read(self.path("Uninstall.exe")), read(self.setups["old"]))
        for p in (self.start, self.desk, self.path("install-manifest.txt")):
            self.assertTrue(os.path.isfile(p), p)
        self.assertEqual(link_target(self.start), self.path("AimTrainer.exe"))
        v = reg_values()
        self.assertEqual((v["DisplayName"], v["DisplayVersion"], v["NoModify"], v["NoRepair"]),
                         ("Aim Trainer", "0.1.0", 1, 1))
        self.assertEqual(v["DisplayIcon"], self.path("AimTrainer.exe") + ",0")
        self.assertGreater(v["EstimatedSize"], 0)
        self.assertIn("/uninstall", v["UninstallString"])
        self.assertIn("/quiet", v["QuietUninstallString"])

    def test_upgrade_keeps_data_and_shortcut(self):
        self.install("old", "/desktop")
        write(os.path.join(self.data, "profile.json"), b"mine")
        write(self.path("own-note.txt"))
        self.install("new")
        self.assertEqual(read(self.path("AimTrainer.exe")), read(self.apps["new"]))
        self.assertEqual(read(self.path("extra.dat")), b"new")
        self.assertFalse(os.path.exists(self.path("gone.dat")), "file of the old version stays")
        self.assertTrue(os.path.isfile(self.path("own-note.txt")))
        self.assertTrue(os.path.isfile(self.desk))
        self.assertEqual(read(os.path.join(self.data, "profile.json")), b"mine")
        self.assertEqual(reg_values()["DisplayVersion"], "0.2.0")
        self.assertEqual([n for n in os.listdir(self.dir) if ".setup-" in n], [])

    def test_uninstall_keeps_data_and_foreign_files(self):
        self.install()
        write(os.path.join(self.data, "profile.json"))
        write(self.path("own-note.txt"))
        write(self.desk, b"made by the player")
        done = self.uninstall()
        self.assertEqual(done.returncode, 0, done.stderr)
        self.wait_gone(self.path("Uninstall.exe"))
        self.assertEqual(os.listdir(self.dir), ["own-note.txt"])
        self.assertTrue(os.path.isfile(os.path.join(self.data, "profile.json")))
        self.assertTrue(os.path.isfile(self.desk))
        self.assertFalse(os.path.exists(self.start))
        self.assertIsNone(reg_values())

    def test_registered_uninstall_command_removes_folder(self):
        self.install("old", "/desktop")
        done = subprocess.run(reg_values()["QuietUninstallString"], capture_output=True, timeout=90)
        self.assertEqual(done.returncode, 0, done.stderr)
        self.wait_gone(self.dir)
        self.assertFalse(os.path.exists(self.desk))

    def test_remove_data_when_asked(self):
        self.install()
        write(os.path.join(self.data, "sub", "profile.json"))
        self.assertEqual(self.uninstall("/removedata").returncode, 0)
        self.assertFalse(os.path.exists(self.data))
        self.wait_gone(self.dir)

    def data_question(self):
        """The text of the uninstaller's data question, read from the exe without showing anything."""
        script = ("[Console]::OutputEncoding=[Text.Encoding]::UTF8;"
                  "$t=[Reflection.Assembly]::LoadFile($env:AT_EXE).GetType('AimTrainer.Setup.Program');"
                  "$m=$t.GetMethod('DataQuestion',[Reflection.BindingFlags]'NonPublic,Static');"
                  "$m.Invoke($null,[object[]]@($env:AT_DATA))")
        done = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-Command", script],
                              env=dict(os.environ, AT_EXE=self.setups["old"], AT_DATA=self.data),
                              capture_output=True, timeout=60, check=True, creationflags=subprocess.CREATE_NO_WINDOW)
        return done.stdout.decode("utf-8-sig")

    def test_data_question_warns_about_online_scores(self):
        player = os.path.join(self.data, "online", "p1")
        write(os.path.join(player, "queue.json"), b'{"Scores":[],"Names":[],"Deletes":[]}')
        text = self.data_question()
        self.assertIn("Also delete your training data", text)
        self.assertNotIn("online scores", text)
        for name, content in (("p1.key", b"x"), ("queue.json", b'{"Deletes":[{"Profile":"p1","Key":"k"}]}')):
            shutil.rmtree(player)
            write(os.path.join(player, name), content)
            self.assertIn('Settings, "Delete my online scores"', self.data_question(), name)

    def test_uninstall_exe_goes_even_if_the_box_stays_open(self):
        self.install()
        done = self.uninstall("/hold=70")   # longer than the delete loop waits
        self.assertEqual(done.returncode, 0, done.stderr)
        self.wait_gone(self.dir)

    def test_file_in_use(self):
        self.install()
        with open(self.path("AimTrainer.exe"), "rb"):
            done = self.run_exe(self.setups["new"])
            self.assertEqual(done.returncode, 2, done.stderr)
            self.assertIn(b"Close Aim Trainer", done.stderr)
            self.assertEqual(self.uninstall().returncode, 2)
        self.assertEqual(read(self.path("extra.dat")), b"old")
        self.assertEqual(reg_values()["DisplayVersion"], "0.1.0")
        self.assertTrue(os.path.isfile(self.start))

    def test_running_app_is_not_killed(self):
        self.install()
        app = subprocess.Popen([self.path("AimTrainer.exe"), "sleep"])
        try:
            self.assertEqual(self.run_exe(self.setups["new"]).returncode, 2)
            self.assertEqual(self.uninstall().returncode, 2)
            self.assertIsNone(app.poll())
            self.assertEqual(read(self.path("AimTrainer.exe")), read(self.apps["old"]))
        finally:
            app.kill()
            app.wait()

    def test_failed_upgrade_rolls_back(self):
        self.install()
        os.remove(self.path("extra.dat"))
        write(os.path.join(self.path("extra.dat"), "blocker"))   # a folder where a file must go
        before = read(self.path("install-manifest.txt"))
        done = self.run_exe(self.setups["new"])
        self.assertEqual(done.returncode, 1)
        self.assertIn(b"Nothing was changed", done.stderr)
        self.assertEqual(read(self.path("AimTrainer.exe")), read(self.apps["old"]))
        self.assertEqual(read(self.path("install-manifest.txt")), before)
        self.assertEqual(reg_values()["DisplayVersion"], "0.1.0")
        self.assertEqual([n for n in os.listdir(self.dir) if ".setup-" in n], [])

    def test_failed_first_install_leaves_nothing(self):
        os.makedirs(self.start)   # the shortcut cannot be written over a folder
        done = self.run_exe(self.setups["old"])
        self.assertEqual(done.returncode, 1, done.stderr)
        self.assertFalse(os.path.exists(self.dir))
        self.assertIsNone(reg_values())

    def test_damaged_manifest_never_deletes_outside(self):
        self.install()
        outside = [os.path.join(self.root, "Programs", "victim.txt"), os.path.join(self.root, "victim.txt"),
                   os.path.join(self.top, "victim.txt")]
        for p in outside:
            write(p)
        linked = os.path.join(self.root, "linked")
        write(os.path.join(linked, "victim.txt"))
        import _winapi
        _winapi.CreateJunction(linked, self.path("junction"))
        bad = ["..\\victim.txt", "..\\..\\victim.txt", "sub\\..\\..\\victim.txt", "../victim.txt",
               ".. \\victim.txt", outside[2], outside[2][2:], "\\\\?\\" + outside[2], "junction\\victim.txt",
               "*", "", "a|b", ".", ".."]
        with open(self.path("install-manifest.txt"), "a", encoding="utf-8") as f:
            f.write("".join("file\t%s\n" % e for e in bad) + "rubbish\n\x00\x01\n")
        for step in (lambda: self.run_exe(self.setups["new"]), self.uninstall):
            if step == self.uninstall:
                with open(self.path("install-manifest.txt"), "a", encoding="utf-8") as f:
                    f.write("".join("file\t%s\n" % e for e in bad))
            done = step()
            self.assertEqual(done.returncode, 0, done.stderr)
            for p in outside + [os.path.join(linked, "victim.txt")]:
                self.assertTrue(os.path.isfile(p), "deleted " + p)

    def test_missing_manifest_deletes_no_files(self):
        self.install()
        os.remove(self.path("install-manifest.txt"))
        done = self.uninstall(exe=self.setups["old"])
        self.assertEqual(done.returncode, 0, done.stderr)
        self.assertTrue(os.path.isfile(self.path("AimTrainer.exe")))
        self.assertIsNone(reg_values())

    def test_dir_option_and_refusals(self):
        other = os.path.join(self.root, "Eigene Spiele", "Ziel Übung")
        self.install("old", "/dir=" + other)
        self.assertTrue(os.path.isfile(os.path.join(other, "AimTrainer.exe")))
        self.install("new")   # an upgrade finds the old place
        self.assertEqual(read(os.path.join(other, "extra.dat")), b"new")
        self.assertFalse(os.path.exists(self.dir))
        for bad in ("/dir=" + self.top, "/dir=" + self.data, "/dir=" + self.root, "/bogus"):
            self.assertEqual(self.run_exe(self.setups["old"], bad).returncode, 3, bad)

    def pack(self, *args):
        """Runs package.py on a copy of the dummy app in self.top/app."""
        folder = os.path.join(self.top, "app")
        os.makedirs(folder, exist_ok=True)
        app = shutil.copy(self.apps["old"], folder)
        out = os.path.join(self.top, "out")
        text = io.StringIO()
        with contextlib.redirect_stdout(text):
            package.main(["--app", app, "--out", out] + list(args))
        return os.path.join(out, package.SETUP_NAME), text.getvalue()

    def test_online_file_install_replace_uninstall(self):
        for url in ("https://one.example/api", "https://two.example/api"):
            setup, text = self.pack("--online", url)
            self.assertNotIn("no online leaderboard", text)
            self.assertEqual(self.run_exe(setup).returncode, 0)
            with open(self.path("online.json"), encoding="utf-8") as f:
                self.assertEqual(json.load(f), {"url": url})
        self.assertEqual(self.uninstall().returncode, 0)
        self.wait_gone(self.dir)

    def test_installer_picks_up_the_shipped_leaderboard_without_a_flag(self):
        source = package.online_file(os.path.join(package.ROOT, "assets"))
        self.assertIsNotNone(source)
        write(os.path.join(self.top, "app", "online.json"), read(source))
        setup, _ = self.pack()
        self.assertEqual(self.run_exe(setup).returncode, 0)
        self.assertEqual(read(self.path("online.json")), read(source))
        self.assertEqual(self.run_exe(setup).returncode, 0)
        self.assertEqual(self.uninstall().returncode, 0)
        self.wait_gone(self.dir)

    def test_default_upgrade_preserves_a_board_added_beside_an_older_app(self):
        self.install("old")
        address = b'{"url":"https://club.example/private"}'
        write(self.path("online.json"), address)
        write(os.path.join(self.top, "app", "online.json"), read(package.online_file(os.path.join(package.ROOT, "assets"))))
        setup, _ = self.pack()
        for _ in range(2):
            self.assertEqual(self.run_exe(setup).returncode, 0)
            self.assertEqual(read(self.path("online.json")), address)
        self.assertEqual(self.uninstall().returncode, 0)
        self.wait_gone(self.path("Uninstall.exe"))
        self.assertEqual(read(self.path("online.json")), address)

    def test_default_upgrade_preserves_an_edited_or_private_board(self):
        setup, _ = self.pack("--online", "https://club.example")
        self.assertEqual(self.run_exe(setup).returncode, 0)
        address = read(self.path("online.json"))
        write(os.path.join(self.top, "app", "online.json"), read(package.online_file(os.path.join(package.ROOT, "assets"))))
        setup, _ = self.pack()
        self.assertEqual(self.run_exe(setup).returncode, 0)
        self.assertEqual(read(self.path("online.json")), address)
        self.assertEqual(self.uninstall().returncode, 0)
        self.wait_gone(self.path("Uninstall.exe"))
        self.assertEqual(read(self.path("online.json")), address)

    def test_without_online_file(self):
        setup, text = self.pack()
        self.assertEqual(text.count("no online leaderboard"), 1)
        self.assertEqual(self.run_exe(setup).returncode, 0)
        self.assertFalse(os.path.exists(self.path("online.json")))

    def test_online_address_must_be_https(self):
        for url in ("http://one.example", "https://", "ftp://x", ""):
            with self.assertRaises(SystemExit):
                self.pack("--online", url)
        write(os.path.join(self.top, "app", "online.json"), b'{"url": "http://one.example"}')
        with self.assertRaises(SystemExit):
            self.pack()
        self.assertFalse(os.path.exists(os.path.join(self.top, "out")))

    def test_package_writes_hash(self):
        out = os.path.join(self.top, "out")
        package.main(["--app", self.apps["old"], "--out", out])
        setup = os.path.join(out, package.SETUP_NAME)
        with open(setup + ".sha256", encoding="ascii") as f:
            self.assertEqual(f.read().split()[0], hashlib.sha256(read(setup)).hexdigest())


class IconTest(unittest.TestCase):
    def test_icon_has_all_sizes(self):
        from PIL import Image
        with tempfile.TemporaryDirectory() as tmp:
            path = os.path.join(tmp, "icon.ico")
            make_icon.write(path)
            with Image.open(path) as ico:
                self.assertEqual(ico.ico.sizes(), {(s, s) for s in make_icon.SIZES})


if __name__ == "__main__":
    unittest.main()
