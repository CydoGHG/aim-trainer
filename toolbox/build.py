"""Builds the aim trainer with the C# compiler that is part of Windows. Nothing to install.

    python toolbox/build.py                    src/**/*.cs -> dist/AimTrainer.exe (dist/data is never touched)
    python toolbox/build.py --platform-tests   builds and runs tests/platform (hidden, off-screen)

Exit code: 0 done, 1 build or tests failed, 2 the code compiles but has no Main yet, so there is no exe.
"""
import argparse
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
CSC = Path(os.environ.get("WINDIR", r"C:\Windows")) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
REFERENCES = ["System.dll", "System.Core.dll", "System.Drawing.dll", "System.Windows.Forms.dll",
              "System.Web.Extensions.dll", "System.Security.dll"]
MANIFEST = """<?xml version="1.0" encoding="utf-8" standalone="yes"?>
<assembly xmlns="urn:schemas-microsoft-com:asm.v1" manifestVersion="1.0">
  <assemblyIdentity version="1.0.0.0" name="AimTrainer"/>
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v3"><security><requestedPrivileges>
    <requestedExecutionLevel level="asInvoker" uiAccess="false"/>
  </requestedPrivileges></security></trustInfo>
  <compatibility xmlns="urn:schemas-microsoft-com:compatibility.v1"><application>
    <supportedOS Id="{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}"/>
  </application></compatibility>
  <application xmlns="urn:schemas-microsoft-com:asm.v3"><windowsSettings>
    <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
    <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2, PerMonitor</dpiAwareness>
  </windowsSettings></application>
</assembly>
"""


class BuildError(Exception):
    """A problem to show as one clear message."""


def strip_comments(code):
    """Removes comments and the contents of strings, well enough to search for a Main method."""
    pattern = r'@"(?:[^"]|"")*"|"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\\n])+\'|//[^\n]*|/\*.*?\*/'
    return re.sub(pattern, " ", code, flags=re.S)


def has_main(sources):
    return any(re.search(r"\bstatic\s+(?:unsafe\s+)?(?:void|int)\s+Main\s*\(",
                         strip_comments(Path(s).read_text(encoding="utf-8-sig")))
               for s in sources)


def compiler_args(sources, out, target, manifest=None, icon=None):
    args = ["/nologo", "/utf8output", "/codepage:65001", "/langversion:5", "/warnaserror+", "/warn:4", "/optimize+",
            "/unsafe", "/platform:x64", "/target:" + target, '/out:"%s"' % out]
    args += ["/r:" + r for r in REFERENCES]
    if manifest:
        args.append('/win32manifest:"%s"' % manifest)
    if icon:
        args.append('/win32icon:"%s"' % icon)
    if any(Path(s).name == "Sound.cs" for s in sources):
        args.append('/resource:"%s",flash.pcm' % (ROOT / "assets" / "flash.pcm"))
        for folder in ("flash", "sound"):
            for cue in sorted((ROOT / "assets" / folder).glob("*.pcm")):
                args.append('/resource:"%s",%s' % (cue, cue.name))
    return args + ['"%s"' % s for s in sources]


def compile_cs(sources, out, target, build_dir, icon=None):
    if not CSC.is_file():
        raise BuildError("C# compiler not found: %s\nIt belongs to .NET Framework 4.8, a part of Windows 10 and 11." % CSC)
    build_dir.mkdir(parents=True, exist_ok=True)
    Path(out).parent.mkdir(parents=True, exist_ok=True)
    manifest = None
    if target != "library":
        manifest = build_dir / (Path(out).stem + ".manifest")
        manifest.write_text(MANIFEST, encoding="utf-8")
    response = build_dir / (Path(out).stem + ".rsp")
    response.write_text("\n".join(compiler_args(sources, out, target, manifest, icon)), encoding="utf-8")
    # /noconfig only counts on the command line itself
    done = subprocess.run([str(CSC), "/noconfig", "@" + str(response)], stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, cwd=str(ROOT))
    if done.returncode != 0:
        raise BuildError("Compiling %s failed:\n%s" % (Path(out).name, done.stdout.decode("utf-8", "replace").strip()))


def find_sources(folder):
    return sorted(Path(folder).rglob("*.cs"))


def version_source(root):
    """A small source file that gives the exe the number in VERSION, or None when there is no such file."""
    path = Path(root) / "VERSION"
    if not path.is_file():
        return None
    version = path.read_text(encoding="utf-8-sig").strip()
    if not re.fullmatch(r"\d{1,4}\.\d{1,4}\.\d{1,4}", version):
        raise BuildError("VERSION must look like 1.2.3, not %r" % version)
    out = Path(root) / "build" / "Version.cs"
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text("using System.Reflection;\n"
                   '[assembly: AssemblyTitle("Aim Trainer")]\n[assembly: AssemblyProduct("Aim Trainer")]\n'
                   '[assembly: AssemblyVersion("%s.0")]\n[assembly: AssemblyFileVersion("%s.0")]\n' % (version, version),
                   encoding="utf-8")
    return out


def move_aside(exe):
    """Windows cannot overwrite a running program, but it can rename it. So nobody has to stop playing for a build."""
    for old in exe.parent.glob(exe.name + ".old-*"):
        try:
            old.unlink()
        except OSError:
            pass  # that one is still running
    try:
        exe.unlink()
    except FileNotFoundError:
        pass
    except PermissionError:
        n = 1
        while exe.with_name("%s.old-%d" % (exe.name, n)).exists():
            n += 1
        exe.rename(exe.with_name("%s.old-%d" % (exe.name, n)))


def build_app(root=ROOT):
    root = Path(root)
    sources = find_sources(root / "src")
    if not sources:
        raise BuildError("No .cs files in %s" % (root / "src"))
    build = root / "build"
    if not has_main(sources):
        compile_cs(sources, build / "AimTrainer.check.dll", "library", build)
        print("All %d source files compile, but none has a Main method yet (src/App is where it belongs)." % len(sources))
        print("No exe was made. An older dist/AimTrainer.exe, if there is one, was left as it is.")
        return 2
    version = version_source(root)
    if version:
        sources.append(version)
    icon = root / "assets" / "icon.ico"
    built = build / "AimTrainer.exe"
    move_aside(built)
    compile_cs(sources, built, "winexe", build, icon if icon.is_file() else None)
    final = root / "dist" / "AimTrainer.exe"
    final.parent.mkdir(exist_ok=True)
    move_aside(final)
    shutil.copyfile(built, final)
    # The app reads its server address beside the executable. package.py also
    # picks it up there. Keep any custom address set with package.py --online.
    address = root / "assets" / "online.json"
    if address.is_file():
        for folder in (built.parent, final.parent):
            target = folder / address.name
            if not target.exists():
                shutil.copyfile(address, target)
    print("Built %s (%d KB)" % (final, final.stat().st_size // 1024))
    return 0


def platform_tests(root=ROOT):
    root = Path(root)
    out = root / "build" / "platform"
    # All of Core: the drawing must agree with the rules, and the rooms come from the drill itself.
    sources = find_sources(root / "src" / "Platform") + find_sources(root / "src" / "Core")
    sources += find_sources(root / "tests" / "platform")
    exe = out / "PlatformTests.exe"
    compile_cs(sources, exe, "exe", out)
    return 0 if subprocess.run([str(exe), str(out)], cwd=str(root)).returncode == 0 else 1


def main(argv=None):
    parser = argparse.ArgumentParser(description="Build the aim trainer.")
    parser.add_argument("--platform-tests", action="store_true", help="build and run tests/platform instead")
    args = parser.parse_args(argv)
    try:
        return platform_tests() if args.platform_tests else build_app()
    except BuildError as e:
        print("BUILD FAILED\n%s" % e, file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
