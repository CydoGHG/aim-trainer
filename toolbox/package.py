"""Builds dist\\AimTrainerSetup.exe and its SHA-256 file.

    python toolbox\\package.py
    python toolbox\\package.py --app dist\\AimTrainer.exe     (skip build.py)
"""
import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile
import urllib.parse

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CSC = r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
SETUP_NAME = "AimTrainerSetup.exe"
ONLINE_NAME = "online.json"   # the leaderboard address, beside the app


def read_version():
    with open(os.path.join(ROOT, "VERSION"), encoding="utf-8-sig") as f:
        return f.read().strip()


def check_url(url):
    if not isinstance(url, str) or not url.startswith("https://") or not urllib.parse.urlsplit(url).hostname:
        raise ValueError("The leaderboard address must be an https url, not %r" % (url,))


def online_file(folder):
    """The path of a valid online.json in folder, or None if there is none."""
    path = os.path.join(folder, ONLINE_NAME)
    if not os.path.isfile(path):
        return None
    with open(path, encoding="utf-8-sig") as f:
        data = json.load(f)
    check_url(data.get("url") if isinstance(data, dict) else None)
    return path


def side_files(app_exe):
    """Files the app needs beside its exe. Data, portable.txt and the setup itself are never shipped."""
    folder = os.path.dirname(app_exe)
    found = [os.path.join(folder, n) for n in sorted(os.listdir(folder)) if n.lower().endswith(".dll")]
    config = app_exe + ".config"
    online = online_file(folder)
    return found + ([config] if os.path.isfile(config) else []) + ([online] if online else [])


def compile_cs(out, sources, options=()):
    command = [CSC, "/nologo", "/utf8output", "/codepage:65001", "/optimize+", "/warn:4", "/target:winexe",
               "/out:" + out] + list(options) + list(sources)
    done = subprocess.run(command, capture_output=True)
    if done.returncode != 0:
        raise RuntimeError("csc failed:\n" + (done.stdout + done.stderr).decode("utf-8", "replace"))


def build_setup(app_exe, out_dir, version, extra_files=(), replace_online=False):
    """Compiles the setup with app_exe (as AimTrainer.exe) and extra_files inside. Returns its path."""
    if not re.match(r"^\d{1,4}\.\d{1,4}\.\d{1,4}$", version):
        raise ValueError("VERSION must look like 1.2.3, not %r" % version)
    app_exe = os.path.abspath(app_exe)
    os.makedirs(out_dir, exist_ok=True)
    setup = os.path.join(os.path.abspath(out_dir), SETUP_NAME)
    icon = os.path.join(ROOT, "assets", "icon.ico")
    with tempfile.TemporaryDirectory() as tmp:
        info = os.path.join(tmp, "Version.cs")
        with open(info, "w", encoding="utf-8") as f:
            f.write("using System.Reflection;\n"
                    '[assembly: AssemblyTitle("Aim Trainer Setup")]\n'
                    '[assembly: AssemblyProduct("Aim Trainer")]\n'
                    '[assembly: AssemblyVersion("%s.0")]\n'
                    '[assembly: AssemblyFileVersion("%s.0")]\n' % (version, version))
        options = [
            "/reference:System.dll", "/reference:System.Drawing.dll", "/reference:System.Windows.Forms.dll",
            "/win32manifest:" + os.path.join(ROOT, "installer", "app.manifest"),
            "/win32icon:" + icon,
            "/resource:%s,icon.ico" % icon,
            "/resource:%s,payload/AimTrainer.exe" % app_exe,
        ]
        if replace_online:
            options.append("/define:REPLACE_ONLINE")
        options += ["/resource:%s,payload/%s" % (os.path.abspath(p), os.path.basename(p)) for p in extra_files]
        compile_cs(setup, [os.path.join(ROOT, "installer", "Setup.cs"), info], options)
    return setup


def write_hash(path):
    with open(path, "rb") as f:
        digest = hashlib.sha256(f.read()).hexdigest()
    with open(path + ".sha256", "w", encoding="ascii", newline="\n") as f:
        f.write("%s  %s\n" % (digest, os.path.basename(path)))
    return digest


def main(argv=None):
    parser = argparse.ArgumentParser(description="Build the Aim Trainer installer.")
    parser.add_argument("--app", help="app exe to pack; without it build.py runs first")
    parser.add_argument("--out", default=os.path.join(ROOT, "dist"), help="output folder")
    parser.add_argument("--online", metavar="URL", help="set the leaderboard URL and replace online.json even on upgrades")
    args = parser.parse_args(argv)
    if args.online is not None:
        try:
            check_url(args.online)
        except ValueError as e:
            sys.exit(str(e))
    app = args.app
    if not app:
        build = os.path.join(ROOT, "toolbox", "build.py")
        if os.path.isfile(build):
            subprocess.run([sys.executable, build], cwd=ROOT, check=True)
        app = os.path.join(ROOT, "dist", "AimTrainer.exe")
    if not os.path.isfile(app):
        sys.exit("No app to pack: %s is missing." % app)
    app = os.path.abspath(app)
    if args.online is not None:
        with open(os.path.join(os.path.dirname(app), ONLINE_NAME), "w", encoding="utf-8", newline="\n") as f:
            json.dump({"url": args.online}, f)
    try:
        extras = side_files(app)
    except ValueError as e:
        sys.exit("Bad %s: %s" % (ONLINE_NAME, e))
    if not online_file(os.path.dirname(app)):
        print("This build has no online leaderboard (no %s)." % ONLINE_NAME)
    version = read_version()
    setup = build_setup(app, args.out, version, extras, replace_online=args.online is not None)
    digest = write_hash(setup)
    print("%s\nversion %s, %d bytes\nsha256 %s" % (setup, version, os.path.getsize(setup), digest))


if __name__ == "__main__":
    main()
