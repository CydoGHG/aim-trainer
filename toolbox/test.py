"""Compiles src/Core and tests/CoreTests*.cs into build/tests and runs them.

Example: python toolbox\\test.py --filter analyzer
"""
import argparse
import pathlib
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
CSC = r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"


def sources(root=ROOT):
    """The core and its tests. tests/platform has its own programs."""
    return sorted((root / "src" / "Core").glob("*.cs")) + sorted((root / "tests").glob("CoreTests*.cs"))


def compile_command(files, exe):
    return [CSC, "/nologo", "/warnaserror+", "/optimize+", "/debug:pdbonly", "/platform:x64", "/target:exe", "/out:" + str(exe),
            "/r:System.Web.Extensions.dll"] + [str(f) for f in files]


def build(files, exe):
    exe.parent.mkdir(parents=True, exist_ok=True)
    return subprocess.run(compile_command(files, exe), stdin=subprocess.DEVNULL).returncode


def main(argv=None):
    p = argparse.ArgumentParser(description="Build and run the core tests.")
    p.add_argument("--filter", default="", help="only tests with this text in their name")
    a = p.parse_args(argv)
    exe = ROOT / "build" / "tests" / "CoreTests.exe"
    if build(sources(), exe):
        print("compile failed")
        return 1
    return 1 if subprocess.run([str(exe), a.filter], stdin=subprocess.DEVNULL).returncode else 0


if __name__ == "__main__":
    sys.exit(main())
