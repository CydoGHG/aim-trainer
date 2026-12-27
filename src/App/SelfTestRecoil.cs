using System;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public static partial class SelfTest
    {
        static void RecoilTest()
        {
            a.Home();
            AppSettings keep = a.Settings;
            a.Settings = new AppSettings();
            try
            {
                float x = a.U.X0 + 14, rx = x + 590;
                SearchFor("tracers");
                Check(AtSettings(7), "find the recoil editor by searching for tracers");
                Click(rx + 336, 170); Click(rx + 445, 218);
                Click(rx + 380, 266); Click(rx + 480, 310);
                Click(rx + 336, 421); Click(rx + 480, 468);
                Click(rx + 475, 522); Click(rx + 475, 584); Click(rx + 475, 642);
                Click(x + 54, 511); Frame(0.8); Click(x + 175, 511);
                Escape(); Settle();
                AppSettings s = a.Data.LoadSettings();
                Check(s.TracerMode == 1 && s.TracerOrigin == 2 && s.TracerStrength == 84 && s.TracerLife == 141 &&
                    s.SprayPanel == 1 && s.ImpactScale == 101 && s.HideMarks && s.HideImpactPulse && s.HideSprayTrail,
                    "spray controls save between visits");

                SearchFor("Heavy rifle spray");
                PlayScreen p = a.Current as PlayScreen;
                Check(p != null && p.Spec.ScenarioId == "spray_heavy", "open a spray from search");
                if (p == null) return;
                Click(a.U.W - 100, 44);
                Check(AtSettings(7), "a spray offers recoil settings before the countdown");
                Click(x + 422, 511);
                Check(a.Settings.TracerMode == 0 && a.Settings.TracerLife == 140 && !a.Settings.HideMarks &&
                    !a.Settings.HideImpactPulse && !a.Settings.HideSprayTrail && a.Settings.SprayPanel == 0,
                    "reset the recoil preview");
                Escape();
                Press(delegate(UiInput i) { i.Destination = 9; });
                Check(AtSettings(4), "the crosshair shortcut still opens the sight before a spray");
                Escape(); Enter();
                bool fired = PlayUntil(delegate { return p.IsRunning && p.Session.MarkCount >= 6; }, 12);
                Check(fired, "live spray produces a group of impacts");
                if (!fired) return;
                Escape();
                RunSession run = p.Session;
                double stamp = run.Now;
                int count = run.MarkCount;
                Click(a.U.W / 2 - 68, a.U.H / 2 + 84);
                Check(AtSettings(7), "pause a spray and open recoil settings");
                Click(rx + 445, 421); Click(rx + 445, 170);
                Escape();
                Check(a.Current == p && p.IsPaused && p.Session == run && run.Now == stamp && run.MarkCount == count &&
                    a.Settings.SprayPanel == 2 && a.Settings.TracerMode == 2, "turn effects off without advancing a paused spray");
                Click(a.U.W / 2 + 68, a.U.H / 2 + 84);
            }
            finally
            {
                a.Home(); a.Settings = keep; a.SaveSettings(); a.Notice = null; Settle();
            }
        }

        static void SprayReplayTest(ResultScreen result)
        {
            RunRecord r = result.Run.Record;
            RunAnalysis analysis = result.Run.Analysis;
            int k = analysis.Spray.Sprays.FindIndex(delegate(SprayResult s) { return s.Fired >= 3; });
            Check(k >= 0, "recorded spray has bullets to review");
            if (k < 0) return;
            SprayResult q = analysis.Spray.Sprays[k];
            int start = r.Clicks.FindIndex(delegate(ClickEvent c) { return c.TargetId == q.TargetId; });
            ReplayScreen p = new ReplayScreen(r, analysis, delegate { a.Go(result); });
            a.Go(p);
            p.Select(k);
            p.SeekTime(q.StartT - 0.001);
            Frame(0.01);
            Check(p.View == 0 && p.CurrentBullet == -1, "no future impact before the first shot");
            float x = a.U.X0 + 730, y = a.U.H - 260;
            Click(x + 276, y + 145);
            Check(p.CurrentBullet == 0 && p.Playhead == r.Clicks[start].T, "next bullet starts at the real first shot");
            Click(x + 16 + 358f * 2.5f / analysis.Spray.Magazine, y + 92);
            Check(p.CurrentBullet == 2 && p.Playhead == r.Clicks[start + 2].T, "click a bullet on the magazine strip");
            Click(x + 93, y + 145);
            Check(p.CurrentBullet == 1 && p.Playhead == r.Clicks[start + 1].T, "previous bullet follows recorded time");
            p.SeekTime(q.EndT);
            Click(x + 276, y + 145);
            Check(p.CurrentBullet == q.Fired - 1 && p.Playhead == q.EndT, "stepping stops at the last bullet");
            Escape();
            Check(a.Current == result, "leaving the spray replay returns to its result");
        }
    }
}
