"""An own copy of the project to build and test in while somebody else edits the shared folder.

    python toolbox/workcopy.py start build/mine      copies src, tests, toolbox, docs, assets, server, installer
    python toolbox/workcopy.py update build/mine     brings in what changed in the shared folder since then
    python toolbox/workcopy.py install build/mine    update, then writes your changes into the shared folder

Changes to the same file are merged line by line. When both sides changed the same lines nothing is written and the
files are named. install keeps the replaced files in <copy>/.before. Git's index is never touched.
Exit code: 0 done, 1 conflicts or another problem.
"""
import argparse
import os
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
PARTS = ["src", "tests", "toolbox", "docs", "assets", "server", "installer", "README.md", "VERSION", "HANDOVER.md"]


def listing(root):
    """Relative path -> content of everything that belongs to the project."""
    files = {}
    for part in PARTS:
        top = Path(root) / part
        for f in [top] if top.is_file() else sorted(top.rglob("*")):
            if f.is_file() and "__pycache__" not in f.parts and "node_modules" not in f.parts:
                files[f.relative_to(root).as_posix()] = f.read_bytes()
    return files


def write(root, name, data):
    """data None = the file is gone."""
    path = Path(root) / name
    if data is None:
        path.unlink(missing_ok=True)
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_name(path.name + ".workcopy-tmp")
    tmp.write_bytes(data)
    os.replace(tmp, path)


def merge(mine, base, theirs):
    """The content with both sides' changes, or a ValueError. None stands for a file that is not there."""
    if mine == theirs or theirs == base:
        return mine
    if mine == base:
        return theirs
    if mine is None or theirs is None or base is None or b"\0" in mine + base + theirs:
        raise ValueError
    with tempfile.TemporaryDirectory() as d:
        names = []
        for name, data in (("mine", mine), ("base", base), ("theirs", theirs)):
            Path(d, name).write_bytes(data.replace(b"\r\n", b"\n"))
            names.append(name)
        done = subprocess.run(["git", "merge-file", "-p"] + names, cwd=d, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if done.returncode:
        raise ValueError
    return done.stdout.replace(b"\n", b"\r\n") if b"\r\n" in theirs else done.stdout


def start(root, copy):
    if (copy / ".base").exists():
        raise SystemExit("%s is already a working copy. Use update." % copy)
    for name, data in listing(root).items():
        write(copy, name, data)
        write(copy / ".base", name, data)


def update(root, copy):
    """Returns (files that came in, conflicts). With conflicts nothing is written."""
    if not (copy / ".base").exists():
        raise SystemExit("%s is not a working copy yet. Use start." % copy)
    base, mine, theirs = listing(copy / ".base"), listing(copy), listing(root)
    result, bad = {}, []
    for name in sorted(set(base) | set(theirs)):
        if base.get(name) == theirs.get(name):
            continue
        try:
            result[name] = merge(mine.get(name), base.get(name), theirs.get(name))
        except ValueError:
            bad.append(name)
    if not bad:
        for name, data in result.items():
            write(copy, name, data)
            write(copy / ".base", name, theirs.get(name))
    return sorted(result), bad


def install(root, copy):
    """Returns (files written, conflicts)."""
    bad = update(root, copy)[1]
    if bad:
        return [], bad
    base, mine = listing(copy / ".base"), listing(copy)
    changed = [n for n in sorted(set(base) | set(mine)) if base.get(n) != mine.get(n)]
    before = copy / ".before" / time.strftime("%Y%m%d-%H%M%S")
    for name in changed:
        shared = Path(root) / name
        now = shared.read_bytes() if shared.is_file() else None
        if now != base.get(name):
            raise SystemExit("%s changed this very moment. Run install again." % name)
        if now is not None:
            write(before, name, now)
        write(root, name, mine.get(name))
        write(copy / ".base", name, mine.get(name))
    return changed, []


def main(argv=None):
    p = argparse.ArgumentParser(description="An own copy to work in beside others.")
    p.add_argument("what", choices=["start", "update", "install"])
    p.add_argument("copy", type=Path)
    a = p.parse_args(argv)
    copy = a.copy.resolve()
    if copy == ROOT:
        raise SystemExit("This is the tool inside the copy. Run the one in the shared folder.")
    if a.what == "start":
        start(ROOT, copy)
        print("Started %s" % copy)
        return 0
    names, bad = (update if a.what == "update" else install)(ROOT, copy)
    if bad:
        print("Both sides changed the same lines, nothing was written:\n  " + "\n  ".join(bad))
        return 1
    print("%s: %s" % ("Came in" if a.what == "update" else "Written to the shared folder", ", ".join(names) or "nothing"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
