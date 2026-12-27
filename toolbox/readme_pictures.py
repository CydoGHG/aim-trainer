"""Makes the pictures and graphs of README.md in docs/readme.

    python toolbox\\readme_pictures.py             graphs from the tests, screenshots from build/shots
    python toolbox\\readme_pictures.py --log FILE  read the numbers from a saved output of test.py

Take the screenshots first with toolbox\\shots.py. The numbers come from the simulated players in the tests and from the
weights in src/Core/SensScenarios.cs, so a graph never says anything else than the program does.
"""
import argparse
import re
import subprocess
import sys
from pathlib import Path
from xml.sax.saxutils import escape

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "docs" / "readme"
WIDTH = 1600
PICTURES = {
    "home": "10_home", "drills": "11_library", "result": "40_result_flicks", "replay": "50_replay_flick",
    "progress": "60_progress", "sens-result": "70_sens_result", "sens-details": "70_sens_details",
    "targets": "81_targets_custom", "corners": "29_play_corners", "reaction": "45_result_reaction",
    "peek-reaction": "34_peek_out", "peek-result": "45_result_peek",
    "flash": "36_flash_orb", "flash-result": "45_result_flash_late",
    "clutch": "37_clutch_two", "clutch-result": "45_result_clutch",
    "range": "46_result_range", "scope": "25_play_scope", "leaderboard": "69_online",
    "drills-five": "11_library_five", "drills-details": "11_library_details",
    "smoke": "39_smoke_out", "smoke-timing": "45_result_smoke_timing", "smoke-map": "45_result_smoke_map",
    "stops": "45_result_stops", "replay-error": "55_replay_smoke_error", "flash-rush": "45_result_flash_rush_flashes",
    "find": "10_find_smoke", "switch-drill": "63_progress_list",
    "crosshair": "82_settings_crosshair", "crosshair-ring": "82_settings_ring",
    "interface": "82_settings_interface", "practice": "82_settings_practice",
    "spray": "39_spray_half", "spray-replay": "55_replay_spray_one", "recoil": "82_settings_recoil",
    "display": "82_settings", "display-paused": "82_settings_return",
}
PLAYERS = [("overshooter", "Flies past a lot"), ("shaky tracker", "Shaky when tracking"),
           ("slow arm", "Slow on wide flicks"), ("all-rounder", "All-rounder")]
GAMES = [("Precise", "Valorant, CS2, Rainbow Six"), ("Between", "Fortnite"), ("Tracking", "Apex, Overwatch 2")]
PARTS = [("Flicks", "#48CCAA", "#06120E"), ("Small corrections, head line", "#E8EBED", "#06120E"), ("Tracking", "#1E7D64", "#FFFFFF")]
BACK, TEXT, DIM, LINE, ACCENT, GREY = "#0C1113", "#E8EBED", "#A0A7AB", "#262C2F", "#48CCAA", "#5E676B"


def finder_errors(log):
    """{player: (before, now)}: how far off the finder is, in percent, for Valorant."""
    found = {}
    for kind, player, off in re.findall(r"^\s+(before|Valorant)\s+(.+?)\s+answered\s+[\d.]+ %, off by\s+([\d.]+) %", log, re.M):
        found[kind, player] = float(off)
    missing = [p for p, _ in PLAYERS if ("before", p) not in found or ("Valorant", p) not in found]
    if missing:
        raise ValueError("no numbers for " + ", ".join(missing))
    return {p: (found["before", p], found["Valorant", p]) for p, _ in PLAYERS}


def weights(source):
    """{row: (flicks, small corrections and head line, tracking)} in percent."""
    rows = {}
    for name, _ in GAMES:
        m = re.search(r"double\[\] %s = \{([^}]*)\}" % name, source)
        if not m:
            raise ValueError("no weights called " + name)
        v = [float(x) for x in m.group(1).split(",")]
        if len(v) != 9 or abs(sum(v) - 100) > 0.01:
            raise ValueError("the weights of %s are not 9 numbers that add up to 100" % name)
        # wide, short, micro, switch, slow, fast, slow turns, fast turns, head
        rows[name] = (v[0] + v[1] + v[3], v[2] + v[8], sum(v[4:8]))
    return rows


def text(x, y, s, size=20, fill=TEXT, anchor="start", bold=False):
    return '<text x="%g" y="%g" font-size="%d" fill="%s" text-anchor="%s"%s>%s</text>' % (
        x, y, size, fill, anchor, ' font-weight="600"' if bold else "", escape(s))


def bar(x, y, w, h, fill):
    return '<rect x="%g" y="%g" width="%g" height="%g" rx="5" fill="%s"/>' % (x, y, w, h, fill)


def svg(height, title, body):
    return ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1000 %d" role="img" aria-label="%s" '
            'font-family="Segoe UI, Helvetica, Arial, sans-serif">\n<rect width="1000" height="%d" rx="14" fill="%s"/>\n%s\n</svg>\n'
            % (height, escape(title, {'"': "&quot;"}), height, BACK, "\n".join(body)))


def errors_graph(errors):
    title = "How far off is the sensitivity finder?"
    b = [text(40, 52, title, 26, bold=True), text(40, 82, "Average distance from the simulated player's real best sensitivity. Shorter is better.", 17, DIM),
         bar(40, 104, 16, 16, GREY), text(64, 118, "flicks and one kind of tracking", 16, DIM),
         bar(392, 104, 16, 16, ACCENT), text(416, 118, "every scenario, same time of play", 16, DIM)]
    scale = 580 / max(max(v) for v in errors.values())
    y = 150
    for player, label in PLAYERS:
        old, new = errors[player]
        b.append(text(40, y + 32, label, 19))
        for dy, v, c, t in ((0, old, GREY, DIM), (26, new, ACCENT, TEXT)):
            b += [bar(270, y + dy, v * scale, 20, c), text(270 + v * scale + 12, y + dy + 16, "%.1f %%" % v, 17, t)]
        y += 72
    return svg(y + 14, title, b)


def weights_graph(rows):
    title = "What counts in which game"
    b = [text(40, 52, title, 26, bold=True), text(40, 82, "Share of each kind of aiming in the sensitivity score, in percent.", 17, DIM)]
    x = 40
    for name, c, _ in PARTS:
        b += [bar(x, 104, 16, 16, c), text(x + 24, 118, name, 16, DIM)]
        x += 44 + 9 * len(name)
    y = 150
    for row, label in GAMES:
        b.append(text(40, y + 27, label, 19))
        x = 320
        for v, (_, c, on) in zip(rows[row], PARTS):
            w = v * 6.4
            b += [bar(x, y, w - 3, 40, c), text(x + w / 2, y + 27, "%.0f" % v, 18, on, "middle", True)]
            x += w
        y += 62
    return svg(y + 10, title, b)


def screenshots(shots, out):
    for name, shot in PICTURES.items():
        with Image.open(shots / (shot + "_1440.png")) as im:
            im = im.convert("RGB").resize((WIDTH, WIDTH * im.height // im.width), Image.LANCZOS)
            im.save(out / (name + ".png"), optimize=True)


def main(argv=None):
    p = argparse.ArgumentParser(description="Pictures and graphs for README.md.")
    p.add_argument("--log", type=Path, help="saved output of test.py instead of running the tests")
    p.add_argument("--shots", type=Path, default=ROOT / "build" / "shots")
    p.add_argument("--out", type=Path, default=OUT)
    a = p.parse_args(argv)
    if a.log:
        log = a.log.read_text(encoding="utf-8", errors="replace")
    else:
        run = subprocess.run([sys.executable, str(ROOT / "toolbox" / "test.py"), "--filter", "sens"], stdin=subprocess.DEVNULL,
                             stdout=subprocess.PIPE, timeout=900)
        log = run.stdout.decode("utf-8", "replace")
        if run.returncode:
            print("The tests failed, so there are no numbers to show.")
            return 1
    missing = [s for s in PICTURES.values() if not (a.shots / (s + "_1440.png")).is_file()]
    if missing:
        print("Missing screenshots: %s. Run python toolbox\\shots.py first." % ", ".join(missing))
        return 1
    a.out.mkdir(parents=True, exist_ok=True)
    source = (ROOT / "src" / "Core" / "SensScenarios.cs").read_text(encoding="utf-8")
    (a.out / "finder-error.svg").write_text(errors_graph(finder_errors(log)), encoding="utf-8", newline="\n")
    (a.out / "finder-weights.svg").write_text(weights_graph(weights(source)), encoding="utf-8", newline="\n")
    screenshots(a.shots, a.out)
    print("%d pictures and 2 graphs in %s" % (len(PICTURES), a.out))
    return 0


if __name__ == "__main__":
    sys.exit(main())
