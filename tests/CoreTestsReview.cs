// Tests for mistakes an outside review found: messy habits, two open copies, coarse sliders, and learning during a test.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectReview(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "habits: stops on the way", StopsOnTheWay);
        Add(l, "habits: shoots while moving", ShootsMoving);
        Add(l, "habits: gives a target up", GivesUp);
        Add(l, "habits: all together, in every flick drill", AllHabits);
        Add(l, "sens: enough of every kind", EnoughOfAll);
        Add(l, "sens: reasons, old points, weights", ReasonsFit);
        Add(l, "sens: learning does not hide the best value", LearningAndPeak);
        Add(l, "sens: no false winners", FalseWinners);
        Add(l, "games: real cm of the rounded values", RealCm);
        Add(l, "storage: old on-target colour", OldHotColor);
        Add(l, "storage: two open copies", TwoCopies);
        Add(l, "storage: many programs at once", ManyPrograms);
        Add(l, "storage: reading while another program saves", ReadWhileSaving);
    }

    static readonly string[] FlickDrills = { "wide_flick", "flick_vertical", "flick_long", "micro", "speed_single", "scope_flick",
        "reflex", "range_easy", "one_tap", "switch", "switch_wide", "speed_grid", "speed_cluster" };

    sealed class Seen
    {
        public int N, Right, Over, Under, Off, TrueOver, TrueUnder, TrueOff, Runs, Blamed, Phantom, Truths;
        public Dictionary<string, int> Advice = new Dictionary<string, int>();
        public int Told(string id) { int n; Advice.TryGetValue(id, out n); return n; }
        public double Pct(int k) { return N == 0 ? 0 : 100.0 * k / N; }
        public string Text()
        {
            return S("{0} flicks, right kind {1:0.0} %, over {2:0.0} % (true {3:0.0}), under {4:0.0} % (true {5:0.0}), off {6:0.0} % (true {7:0.0}); told over {8}, under {9}, off {10} of {11} runs, without a movement {12}",
                N, Pct(Right), Pct(Over), Pct(TrueOver), Pct(Under), Pct(TrueUnder), Pct(Off), Pct(TrueOff), Told("overshoot"), Told("undershoot"), Told("off_axis"), Runs, Phantom);
        }
    }

    static Seen Watch(string id, int runs, Action<SimPlayer> habit)
    {
        Seen s = new Seen();
        for (int seed = 0; seed < runs; seed++)
        {
            SimPlayer p = new SimPlayer(700 + seed);
            if (Scenarios.Get(id).Skill == Skill.Speed || id.StartsWith("switch")) { p.ReactionMs = 60; p.MinReaction = 0.03; }     // the next target is known already
            habit(p);
            RunRecord r = p.Play(New(id, 60, seed));
            RunAnalysis a = Analyzer.Analyze(r);
            Dictionary<int, SimTruth> truth = new Dictionary<int, SimTruth>();
            foreach (SimTruth t in p.Truth) truth[t.TargetId] = t;
            s.Truths += truth.Count;
            foreach (FlickResult f in a.Flicks)
            {
                SimTruth t;
                if (!truth.TryGetValue(f.TargetId, out t)) { s.Phantom++; continue; }     // nobody moved to this one
                if (t.AfterGivingUp) s.Blamed++;
                s.N++;
                if (f.Class == t.Class) s.Right++;
                if (f.Class == FlickClass.Overshoot) s.Over++; else if (f.Class == FlickClass.Undershoot) s.Under++; else if (f.Class == FlickClass.OffAxis) s.Off++;
                if (t.Class == FlickClass.Overshoot) s.TrueOver++; else if (t.Class == FlickClass.Undershoot) s.TrueUnder++; else if (t.Class == FlickClass.OffAxis) s.TrueOff++;
            }
            s.Runs++;
            foreach (Finding f in a.Findings) if (!f.IsStrength) s.Advice[f.Id] = s.Told(f.Id) + 1;
        }
        return s;
    }

    static List<string> problems;
    static void Expect(bool ok, string f, params object[] a) { if (!ok) problems.Add(S(f, a)); }
    static void Settle() { True(problems.Count == 0, "{0} problems: {1}", problems.Count, string.Join(" | ", problems.ToArray())); }

    static void StopsOnTheWay()
    {
        problems = new List<string>();
        foreach (string id in new string[] { "wide_flick", "flick_long", "flick_vertical", "micro", "switch" })
            foreach (double at in new double[] { 0.35, 0.4, 0.45, 0.5, 0.6, 0.7 })
            {
                double stop = at;
                Seen s = Watch(id, 6, delegate(SimPlayer p) { p.Over = p.Under = p.Off = 0.02; p.StopShort = 0.7; p.StopAt = stop; });
                Note("{0}, stops at {1:0} %: {2}", id, 100 * at, s.Text());
                Expect(s.N > 150 && s.Right >= 0.95 * s.N, "{0} at {1}: right in {2:0.0} %", id, at, s.Pct(s.Right));
                Expect(s.Told("undershoot") == s.Runs && s.Told("overshoot") == 0, "{0} at {1}: advice", id, at);
            }
        Settle();
    }

    static void ShootsMoving()
    {
        problems = new List<string>();
        foreach (string id in FlickDrills)
        {
            Seen s = Watch(id, 8, delegate(SimPlayer p) { p.Over = p.Under = p.Off = 0; p.ShootMoving = 1; p.PauseMax = 20; });
            Note("{0}: {1}", id, s.Text());
            Expect(s.N > 100 && s.Pct(s.Under) < 3 && s.Pct(s.Over) < 3 && s.Pct(s.Off) < 3, "{0}: under {1:0.0} %, over {2:0.0} %, off {3:0.0} %", id, s.Pct(s.Under), s.Pct(s.Over), s.Pct(s.Off));
            Expect(s.Told("undershoot") + s.Told("overshoot") + s.Told("off_axis") == 0, "{0}: false advice", id);
        }
        Settle();
    }

    static void GivesUp()
    {
        problems = new List<string>();
        foreach (string id in new string[] { "switch", "switch_wide", "speed_grid", "speed_cluster" })
        {
            Seen s = Watch(id, 10, delegate(SimPlayer p) { p.Over = p.Under = p.Off = 0.01; p.GiveUp = 0.25; });
            Note("{0}: {1}; blamed on the next target {2}", id, s.Text(), s.Blamed);
            Expect(s.N > 200 && s.Blamed <= 0.01 * s.N, "{0}: {1} of {2} blamed on the wrong target", id, s.Blamed, s.N);
            Expect(s.Pct(s.Right) >= 95, "{0}: right in {1:0.0} %", id, s.Pct(s.Right));
            Expect(s.Told("undershoot") + s.Told("overshoot") + s.Told("off_axis") == 0, "{0}: false advice", id);
        }
        Settle();
    }

    /// <summary>One main mistake on top of all three habits. The advice has to name it, and nothing else.</summary>
    static void AllHabits()
    {
        problems = new List<string>();
        int cases = 0, wrong = 0;
        foreach (string id in FlickDrills)
            foreach (string kind in new string[] { "none", "over", "under", "stops", "both" })
            {
                string k = kind;
                Seen s = Watch(id, 6, delegate(SimPlayer p)
                {
                    p.Over = k == "over" || k == "both" ? 0.4 : 0.03; p.Under = k == "under" || k == "both" ? 0.35 : 0.03; p.Off = 0.02;
                    p.StopShort = k == "stops" ? 0.5 : 0; p.StopAt = 0.45;
                    p.ShootMoving = 0.5; p.GiveUp = 0.1; p.PauseMax = 40;
                });
                Note("{0}, {1}: {2}", id, kind, s.Text());
                Expect(s.Pct(s.Right) >= 93, "{0} {1}: right in {2:0.0} %", id, kind, s.Pct(s.Right));
                Expect(Math.Abs(s.Pct(s.Over) - s.Pct(s.TrueOver)) <= 4 && Math.Abs(s.Pct(s.Under) - s.Pct(s.TrueUnder)) <= 4 && Math.Abs(s.Pct(s.Off) - s.Pct(s.TrueOff)) <= 4, "{0} {1}: rates {2}", id, kind, s.Text());
                int least = s.N < 40 * s.Runs ? s.Runs - 2 : s.Runs - 1;        // chance decides more with 30 flicks
                bool over = k == "over" || k == "both", under = k == "under" || k == "both" || (k == "stops" && s.Pct(s.TrueUnder) > 30);
                cases += s.Runs;
                if (over) Expect(s.Told("overshoot") >= least, "{0} {1}: overshoot told {2}", id, kind, s.Told("overshoot")); else wrong += s.Told("overshoot");
                if (under) Expect(s.Told("undershoot") >= least, "{0} {1}: undershoot told {2}", id, kind, s.Told("undershoot")); else if (k != "stops") wrong += s.Told("undershoot");
            }
        Note("advice about a mistake the player does not make: {0} of {1} runs", wrong, cases);
        Expect(wrong <= 0.01 * cases, "wrong advice in {0} runs", wrong);
        Settle();
    }

    // ---- sensitivity ----

    static List<SensPoint> Rounds(SensTestPlan plan, double curve, double noise, Func<int, double> learn, double level, DateTime when, Random r)
    {
        List<SensPoint> l = new List<SensPoint>();
        for (int i = 0; i < plan.Rounds.Count; i++)
        {
            double x = Math.Log(plan.Rounds[i].Cm360 / 43);
            SensPoint p = new SensPoint();
            p.Cm360 = plan.Rounds[i].Cm360; p.WhenUtc = when.AddSeconds(35 * i);
            p.Score = level - curve * x * x + noise * Gauss(r) + learn(i);
            l.Add(p);
        }
        return l;
    }

    static void LearningAndPeak()
    {
        problems = new List<string>();
        foreach (double step in new double[] { 0, 0.5, 1, 1.5 })
        {
            double learn = step;
            int found = 0;
            const int n = 2000;
            for (int k = 0; k < n; k++)
            {
                SensResult r = SensFinder.Fit(Rounds(SensTestPlan.Quick(43, k), 80, 1.5, delegate(int i) { return learn * i; }, 50, Noon, new Random(k)), 43, Noon.AddMinutes(9));
                if (r.HasResult && !r.Flat) found++;
            }
            Note("{0} points better per round: a real best value is found {1:0.0} % of the time", step, 100.0 * found / n);
            Expect(found > 0.9 * n, "learning {0}: found {1:0.0} %", step, 100.0 * found / n);
        }
        Settle();
    }

    static void FalseWinners()
    {
        problems = new List<string>();
        const int n = 4000;
        foreach (string kind in new string[] { "one test", "learning 1.5 per round", "fast start", "test, refinement 15 min later", "the same, 3 points better", "two tests in an hour, 5 points better", "half a test" })
        {
            int won = 0, sure = 0;
            for (int k = 0; k < n; k++)
            {
                Random g = new Random(k + 9000);
                string q = kind;
                List<SensPoint> l = Rounds(SensTestPlan.Quick(43, k), 0, 2, delegate(int i) { return q == "learning 1.5 per round" ? 1.5 * i : q == "fast start" ? -5 * Math.Exp(-i / 2.0) : 0; }, 50, Noon, g);
                if (kind == "half a test") l.RemoveRange(6, 4);
                Func<int, double> none = delegate(int i) { return 0; };
                if (kind.Contains("refinement") || kind.Contains("the same")) l.AddRange(Rounds(SensTestPlan.Refine(43, k + 5, 0), 0, 2, none, kind.Contains("3 points") ? 53 : 50, Noon.AddMinutes(20), g));
                if (kind.StartsWith("two")) l.AddRange(Rounds(SensTestPlan.Quick(43, k + 5), 0, 2, none, 55, Noon.AddMinutes(30), g));
                SensResult r = SensFinder.Fit(l, 43, Noon.AddHours(1));
                if (r.HasResult && !r.Flat) { won++; if (r.Confidence >= 0.33) sure++; }
            }
            Note("no real difference, {0}: false winner {1:0.0} %, confidence 0.33 or more {2:0.0} %", kind, 100.0 * won / n, 100.0 * sure / n);
            // A start that is not steady cannot be told apart from the values that happen to come first and last.
            Expect(won <= (kind == "fast start" ? 0.07 : 0.06) * n && sure <= 0.012 * n, "{0}: {1:0.0} %", kind, 100.0 * won / n);
        }
        Settle();
    }

    static void RealCm()
    {
        double worst = 0;
        foreach (double dpi in new double[] { 400, 800, 1600, 3200 })
            for (double cm = 15; cm < 90; cm += 0.37)
                foreach (SensSetting s in Games.Settings(cm, dpi))
                {
                    GameInfo g = Games.Get(s.Game);
                    Near(360 / (g.YawPerSens * s.Sens) / dpi * 2.54, s.Cm360, 1e-9, g.Name);
                    True(s.Close == Math.Abs(s.Cm360 / cm - 1) <= 0.01, "close");
                    True((s.Multiplier > 0) == (s.Game == GameId.R6), "multiplier");
                    if (s.Multiplier > 0)
                    {
                        // 0.0057296 degrees per count at 0.02
                        double real = 360 / (0.0057296 * s.Sens * s.Multiplier / 0.02) / dpi * 2.54;
                        Near(real, s.MultiplierCm360, 1e-9, "pair");
                        True(Math.Round(s.Multiplier, 6) == s.Multiplier && s.Sens == Math.Round(s.Sens), "digits");
                        worst = Math.Max(worst, Math.Abs(real / cm - 1));
                    }
                }
        SensSetting r = Games.Setting(GameId.R6, 42.97, 1600);
        Note("R6, 42.97 cm at 1600 DPI: slider {0} alone gives {1:0.00} cm ({2:0.0} %), with multiplier {3:0.000000} {4:0.00} cm; worst pair {5:0.0000} % off", r.Sens, r.Cm360, r.OffPct, r.Multiplier, r.MultiplierCm360, 100 * worst);
        True(worst < 0.0005 && !r.Close, "pair off by {0}", worst);
    }

    // ---- two copies ----

    static void OldHotColor()
    {
        string dir = Folder("look");
        try
        {
            Store s = new Store(dir);
            Profile p = s.CreateProfile("Kim");
            string file = Path.Combine(dir, "profiles", p.Id + ".json"), now = new TargetStyle().HotColor;
            foreach (string c in new string[] { "#47CBA8", "#47cba8", "#FF4D4D", "#47CBA9" })
            {
                p.Style.HotColor = c;
                p.StylePresets.Clear();
                p.StylePresets.Add(new TargetStyle()); p.StylePresets[0].Name = "Mine"; p.StylePresets[0].HotColor = c; p.StylePresets[0].Color = "#47CBA8";
                s.SaveProfile(p);
                Profile q = new Store(dir).LoadProfiles()[0];
                True(q.Style.HotColor == c && q.StylePresets[0].HotColor == c, "a colour picked now stays: " + c);

                // The same file as an earlier version wrote it.
                string text = File.ReadAllText(file), old = text.Replace("\"Look\":1,", "");
                True(old != text, "no mark in the file");
                File.WriteAllText(file, old);
                q = new Store(dir).LoadProfiles()[0];
                string want = string.Equals(c, "#47CBA8", StringComparison.OrdinalIgnoreCase) ? now : c;
                True(q.Style.HotColor == want && q.StylePresets[0].HotColor == want && q.StylePresets[0].Color == "#47CBA8", "{0} became {1}", c, q.Style.HotColor);
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    static void TwoCopies()
    {
        string dir = Folder("two");
        try
        {
            Store first = new Store(dir);
            first.SaveProfile(first.CreateProfile("Kim"));
            Store a = new Store(dir), b = new Store(dir);
            Profile pa = a.LoadProfiles()[0], pb = b.LoadProfiles()[0];
            for (int i = 0; i < 5; i++) { pa.History.Add(Past("micro", 5 - i, 50)); a.SaveProfile(pa); }
            SensPoint s = new SensPoint(); s.WhenUtc = Noon.AddTicks(1234567); s.Cm360 = 43.123456789; s.Score = 55.123456789; pa.SensPoints.Add(s);
            TargetStyle look = new TargetStyle(); look.Name = "Yellow"; pa.StylePresets.Add(look);
            pa.Sens = 0.19;
            a.SaveProfile(pa);
            b.Leaderboard("micro");         // reading must not make the other copy's runs look deleted
            pb.History.Add(Past("switch", 0, 60));
            TargetStyle tiny = new TargetStyle(); tiny.Name = "Tiny"; pb.StylePresets.Add(tiny);
            b.SaveProfile(pb);
            Profile d = new Store(dir).LoadProfiles()[0];
            Note("A saved 5 runs, B then saved 1: {0} runs, {1} sensitivity points, {2} presets on disk", d.History.Count, d.SensPoints.Count, d.StylePresets.Count);
            True(d.History.Count == 6 && d.SensPoints.Count == 1 && d.StylePresets.Count == 2, "something was lost");
            True(d.Sens == 0.19, "the other copy's new sensitivity was undone");
            for (int i = 1; i < d.History.Count; i++) True(d.History[i].StartedUtc >= d.History[i - 1].StartedUtc, "order");

            // Saving again and again adds nothing twice, and what is deleted stays deleted.
            a.SaveProfile(pa); b.SaveProfile(pb); a.SaveProfile(pa);
            pa.StylePresets.Clear(); pa.SensPoints.Clear();
            a.SaveProfile(pa); b.SaveProfile(pb); a.SaveProfile(pa);
            d = new Store(dir).LoadProfiles()[0];
            True(d.History.Count == 6 && d.SensPoints.Count == 0 && d.StylePresets.Count == 1 && d.StylePresets[0].Name == "Tiny",
                "{0} runs, {1} points, {2} presets", d.History.Count, d.SensPoints.Count, d.StylePresets.Count);
            True(a.LoadWarnings.Count + b.LoadWarnings.Count == 0, "warnings");

            // A full history still has to fit into the file, with all digits a real run has.
            pa.History.Clear();
            for (int i = 0; i < 20000; i++)
            {
                RunSummary r = Past("wide_flick", i / 100.0, 53.1234567890123);
                r.Cm360 = 42.970461869; r.OvershootPct = 21.31148f; r.UndershootPct = 14.7541f; r.CleanPct = 57.37705f; r.OffAxisPct = 6.557377f;
                r.MedianTotalMs = 712.4567f; r.MedianPeakSpeed = 213.4567f; r.Mode = "train";
                r.Corners = 32; r.LeftOpen = 12; r.WideCorners = 10; r.Rounds = r.Won = 16; r.MedianMs = r.BestMs = r.AverageMs = r.SpreadMs = 654.3217f; r.PlacementDeg = 1.234567f;
                pa.History.Insert(0, r);
            }
            a.SaveProfile(pa);
            True(new Store(dir).LoadProfiles()[0].History.Count == 20000, "full history");
        }
        finally { Directory.Delete(dir, true); }
    }

    static int SaveRuns(string dir, string id, string count)
    {
        Store s = new Store(dir);
        Profile p = s.LoadProfiles().Find(delegate(Profile x) { return x.Id == id; });
        for (int i = 0; i < int.Parse(count); i++) { p.History.Add(Past("micro", i, 50)); s.SaveProfile(p); }
        return 0;
    }

    static void ReadWhileSaving()
    {
        string dir = Folder("reading");
        try
        {
            Store s = new Store(dir);
            Profile p = s.CreateProfile("Kim");
            for (int i = 0; i < 20; i++) p.History.Add(Past("micro", i, 50));
            bool stop = false;
            Exception wrong = null;
            int saves = 0, reads = 0, missing = 0;
            System.Threading.Thread t = new System.Threading.Thread(delegate()
            {
                try { while (!System.Threading.Volatile.Read(ref stop)) { s.SaveProfile(p); saves++; } }
                catch (Exception e) { wrong = e; }
            });
            t.Start();
            // As many as it takes for a good number of saves in between, however busy the computer is
            try { while (wrong == null && (reads < 300 || System.Threading.Volatile.Read(ref saves) < 300)) { if (new Store(dir).LoadProfiles().Count != 1) missing++; reads++; } }
            finally { System.Threading.Volatile.Write(ref stop, true); t.Join(); }
            Note("{0} reads during {1} saves: the profile was missing {2} times", reads, saves, missing);
            True(wrong == null, "saving failed: {0}", wrong);
            True(missing == 0, "missing {0} times", missing);
        }
        finally { Directory.Delete(dir, true); }
    }

    static void ManyPrograms()
    {
        string dir = Folder("many");
        try
        {
            Store s = new Store(dir);
            Profile p = s.CreateProfile("Kim");
            List<Process> l = new List<Process>();
            for (int i = 0; i < 4; i++)
            {
                ProcessStartInfo o = new ProcessStartInfo(typeof(CoreTests).Assembly.Location, "--save-runs \"" + dir + "\" " + p.Id + " 15");
                o.UseShellExecute = false;
                l.Add(Process.Start(o));
            }
            foreach (Process x in l) { True(x.WaitForExit(300000), "hangs"); True(x.ExitCode == 0, "exit code {0}", x.ExitCode); }
            int n = s.LoadProfiles()[0].History.Count;
            Note("4 programs saved 15 runs each at the same time: {0} on disk", n);
            True(n == 60, "{0} of 60 runs", n);
            True(Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length == 1, "files left over");
        }
        finally { Directory.Delete(dir, true); }
    }
}
