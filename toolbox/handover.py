"""Print a local briefing for a second model. No files are modified or sent."""
import argparse
import subprocess
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]


def git(*args):
    return subprocess.run(
        ["git", "--no-optional-locks", *args],
        cwd=ROOT, capture_output=True, check=True, encoding="utf-8", errors="replace"
    ).stdout.rstrip("\n")


def brief(task=None, active=()):
    notes = (ROOT / "HANDOVER.md").read_text(encoding="utf-8").strip()
    parts = [notes]
    if task:
        parts.append("## Your assignment\n\n" + task)
    if active:
        parts.append("## Work the other model has in progress\n\n" +
                     "\n".join("- " + item for item in active))
    try:
        state = git("status", "--short", "--branch", "--untracked-files=normal")
    except (OSError, subprocess.CalledProcessError):
        parts.append("Git status unavailable. Check this workspace before editing.")
    else:
        parts.append("## Live Git status\n\nFirst column is staged, second is unstaged. "
                     "Two question marks mean untracked. Git cannot tell who owns a change.\n\n"
                     "```text\n" + state + "\n```")
    return "\n\n".join(parts)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--task", help="Assignment for the incoming model")
    parser.add_argument("--active", action="append", default=[],
                        help="File or task already in progress. Repeat for multiple entries.")
    args = parser.parse_args()
    print(brief(args.task, args.active))


if __name__ == "__main__":
    main()
