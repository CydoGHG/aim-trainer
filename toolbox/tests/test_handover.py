"""The handover describes shared work without touching the Git index."""
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
import handover  # noqa: E402


class HandoverTest(unittest.TestCase):
    def test_assignment_and_status(self):
        with patch.object(handover.subprocess, "run") as run:
            run.return_value.stdout = "## main\n M src/App/ReplayScreen.cs\nMM README.md\n?? notes.md\n"
            text = handover.brief("Check audio", ["Editing the chart", "Running tests"])
        run.assert_called_once()
        self.assertEqual(run.call_args.args[0], ["git", "--no-optional-locks", "status",
                                                  "--short", "--branch", "--untracked-files=normal"])
        for part in ["Check audio", "Editing the chart", "Running tests", " M src/App", "MM README.md", "?? notes.md"]:
            self.assertIn(part, text)

    def test_missing_git_keeps_the_notes(self):
        with patch.object(handover, "git", side_effect=FileNotFoundError):
            text = handover.brief()
        self.assertIn("Git status unavailable", text)
        self.assertIn("Aim Trainer handover", text)
        self.assertNotIn("## Your assignment", text)

