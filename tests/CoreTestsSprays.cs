// Tests for spray control. The made-up player pulls with a known strength and known mistakes; the tests work out for
// themselves where every bullet has to land.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectSprays(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "spray: the patterns", SprayPatterns);
        Add(l, "spray: hold, let go, too late", SprayRules);
        Add(l, "spray: the same at any frame rate", SprayFrames);
        Add(l, "spray: the result finds the true mistake", SprayTruth);
        Add(l, "spray: fair for slow, average and good players", SprayFair);
        Add(l, "spray: one clear thing to work on", SprayFocus);
        Add(l, "spray: can be raced", SprayCourse);
        Add(l, "spray: saved, left early, other sizes and speeds", SprayFiles);
    }

    static readonly string[] SprayIds = { "spray_light", "spray_heavy", "spray_quick" };

    sealed class Sprayer
    {
        /// <summary>Share of the climb and of the swing it pulls back, seconds it is behind, and how much its hand strays.</summary>
        public double Down = 0.88, Side = 0.55, Lag = 0.05, Stray = 0.55;
        /// <summary>Presses this far beside the middle, in target radii, and lets go after so many bullets (0 = never).</summary>
        public double Beside = 0.35;
        public int LetGo;
        /// <summary>Strays this much more after the first bullets.</summary>
        public double Wild;
        /// <summary>Extra degrees to one side between two bullets (counted from 0).</summary>
        public int From = -1, To = -1;
        public double ExtraX, ExtraY;
        /// <summary>Every input as {kind, t, yaw, pitch}: 1 mouse, 2 press, 3 let go.</summary>
        public readonly List<double[]> Script = new List<double[]>();
        readonly Random dice;
        public Sprayer(int seed) { dice = new Random(seed); }

        public static Sprayer Of(int kind, int seed)
        {
            Sprayer s = new Sprayer(seed);
            if (kind == 0) { s.Down = 0.72; s.Side = 0.15; s.Lag = 0.09; s.Stray = 0.9; s.Beside = 0.6; }
            if (kind == 2) { s.Down = 0.94; s.Side = 0.75; s.Lag = 0.035; s.Stray = 0.45; s.Beside = 0.25; }
            return s;
        }

        double Normal() { return Math.Sqrt(-2 * Math.Log(1 - dice.NextDouble())) * Math.Cos(2 * Math.PI * dice.NextDouble()); }

        static double At(float[] a, double i)
        {
            if (i <= 0) return a[0];
            int k = Math.Min(a.Length - 2, (int)i);
            return a[k] + (a[k + 1] - a[k]) * Math.Min(1, i - k);
        }

        public RunRecord Play(IScenarioRun run)
        {
            Pattern p = Drills.Get(run.Info.Id).Spray;
            double gap = 60 / p.PerMinute, x = 0, y = 0, fx = 0, fy = 0, seen = 0, press = -1, sx = 0, sy = 0, bx = 0, by = 0;
            LiveTarget[] live = new LiveTarget[2];
            int target = -1;
            bool held = false;
            for (int k = 1; !run.Finished; k++)
            {
                double t = k * 0.001;
                run.Advance(t);
                int n = run.GetTargets(live);
                if (n == 0 || live[0].State == TargetState.Waiting) { if (held) { run.OnRelease(t); Script.Add(new double[] { 3, t, 0, 0 }); held = false; } press = -1; continue; }
                LiveTarget g = live[0];
                if (g.Id != target)
                {
                    target = g.Id; seen = t; fx = x; fy = y; press = t + 0.75; held = false;
                    double way = dice.NextDouble() * 2 * Math.PI;
                    bx = Beside * g.RadiusDeg * Math.Cos(way); by = Beside * g.RadiusDeg * Math.Sin(way);
                    sx = sy = 0;
                }
                double u = Math.Max(0, Math.Min(1, (t - seen - 0.25) / 0.3)), j = u * u * u * (10 - 15 * u + 6 * u * u);
                x = fx + (g.Yaw + bx - fx) * j; y = fy + (g.Pitch + by - fy) * j;
                if (held)
                {
                    double i = (t - press - Lag) / gap;
                    double stray = 0.09 * (Stray + (i > 5 ? Wild : 0));
                    sx += -sx * 0.004 + stray * Normal(); sy += -sy * 0.004 + stray * Normal();
                    bool extra = (t - press) / gap >= From - 0.5 && (t - press) / gap < To + 0.5;
                    x += -Side * At(p.X, i) + sx + (extra ? ExtraX : 0); y += -Down * At(p.Y, i) + sy + (extra ? ExtraY : 0);
                }
                run.OnMouse(t, (float)x, (float)y);
                Script.Add(new double[] { 1, t, x, y });
                if (!held && press > 0 && t >= press) { held = true; press = t; run.OnClick(t, (float)x, (float)y); Script.Add(new double[] { 2, t, x, y }); }
                if (held && LetGo > 0 && t - press > (LetGo - 0.5) * gap) { run.OnRelease(t); Script.Add(new double[] { 3, t, 0, 0 }); held = false; press = -1; }
            }
            return run.Finish();
        }
    }

    static void SprayPatterns()
    {
        foreach (string id in SprayIds)
        {
            ScenarioInfo info = Scenarios.Get(id);
            Pattern p = Drills.Get(id).Spray;
            True(info.IsSpray && info.Rounds % info.Magazine == 0 && info.Magazine == p.Length && p.X.Length == p.Y.Length && p.X[0] == 0 && p.Y[0] == 0, "{0}: arrays", id);
            True(info.Blurb.Contains("approximate"), "says that it is approximate");
            double jump = 0;
            for (int i = 1; i < p.Length; i++) jump = Math.Max(jump, Math.Max(Math.Abs(p.X[i] - p.X[i - 1]), Math.Abs(p.Y[i] - p.Y[i - 1])));
            True(jump < 1.7 && p.Y[p.Length - 1] < 10, "a hand can follow: {0}", jump);
            // Every spray has the same pattern: hold still and look where the bullets go.
            IScenarioRun run = New(id, 60, 3);
            LiveTarget[] live = new LiveTarget[2];
            BulletMark[] holes = new BulletMark[40];
            for (int s = 0, k = 1; s < 3; k++)
            {
                double t = k * 0.004;
                run.Advance(t);
                if (run.GetTargets(live) == 0 || live[0].State == TargetState.Waiting) continue;
                int before = run.BulletsFired;
                float yaw = live[0].Yaw, pitch = live[0].Pitch;
                run.OnMouse(t, yaw, pitch);
                True(run.OnClick(t, yaw, pitch) && run.BulletsFired == before + 1, "the first bullet goes where you aim, at once");
                double start = t;
                run.Advance(t += (p.Length - 1) * 60 / p.PerMinute + 0.001);
                True(run.BulletsFired == before + p.Length && run.GetMarks(holes) == p.Length, "whole magazine in time: {0}", run.BulletsFired - before);
                for (int i = 0; i < p.Length; i++)
                {
                    Near(holes[i].T, start + i * 60 / p.PerMinute, 1e-6, "impact age starts at shot time");
                    Near((holes[i].Yaw - yaw) * Math.Cos(pitch * Math.PI / 180), p.X[i], 1e-3, "across");
                    Near(holes[i].Pitch - pitch, p.Y[i], 1e-3, "up");
                }
                k = (int)(t / 0.004); s++;
            }
        }
        Note("light, heavy, quick: {0}, {1} and {2} bullets", Pattern.Light.Length, Pattern.Heavy.Length, Pattern.Quick.Length);
    }

    static void SprayRules()
    {
        IScenarioRun run = New("spray_heavy", 60, 5);
        LiveTarget[] live = new LiveTarget[2];
        double t = 0;
        True(!run.OnClick(0.01, 0, 0) && run.BulletsFired == 0, "nothing there, nothing fired");
        Action wait = delegate { for (t += 0.002; run.GetTargets(live) == 0 || live[0].State == TargetState.Waiting; t += 0.002) run.Advance(t); };
        wait();
        run.OnClick(t, live[0].Yaw, live[0].Pitch);
        run.Advance(t + 0.55);
        True(run.BulletsFired == 6 && run.RoundsDone == 6, "six bullets in 0.55 s: {0}", run.BulletsFired);
        True(!run.OnClick(t + 0.56, live[0].Yaw, live[0].Pitch) && run.BulletsFired == 6, "a second press changes nothing");
        run.OnRelease(t += 0.58);
        True(run.RoundsDone == 30 && run.BulletsFired == 6 && run.GetTargets(live) == 1 && live[0].State == TargetState.Waiting, "let go: the others count as not hit");
        run.OnRelease(t += 0.01);
        run.Advance(t += 0.5);
        True(run.BulletsFired == 6, "no more bullets");
        wait();
        run.Advance(t += 3.9);
        True(run.RoundsDone == 30, "still time");
        run.Advance(t += 0.2);
        True(run.RoundsDone == 60, "never fired");
        RunRecord idle = Nobody("spray_quick", 2, new RunOptions());
        True(idle.Clicks.Count == 0 && Analyzer.Analyze(idle).Score == 0, "nobody plays");
        run = New("spray_light", 60, 5);
        run.Advance(run.Duration);
        True(run.RoundsDone == 200 && run.LiveScore == 0, "ends");
    }

    static void SprayFrames()
    {
        for (int seed = 0; seed < 6; seed++)
        {
            Sprayer s = Sprayer.Of(1, seed);
            s.LetGo = seed > 2 ? 14 : 0;
            RunRecord want = s.Play(New(SprayIds[seed % 3], 60, seed));
            foreach (double frame in new double[] { 0.0021, 0.0069, 0.0333 })
            {
                // The same inputs, delivered once per frame
                IScenarioRun run = New(SprayIds[seed % 3], 60, seed);
                int at = 0;
                for (int k = 1; !run.Finished; k++)
                {
                    for (; at < s.Script.Count && s.Script[at][1] <= k * frame; at++)
                    {
                        double[] e = s.Script[at];
                        if (e[0] == 1) run.OnMouse(e[1], (float)e[2], (float)e[3]); else if (e[0] == 2) run.OnClick(e[1], (float)e[2], (float)e[3]); else run.OnRelease(e[1]);
                    }
                    run.Advance(k * frame);
                }
                Same(want, run.Finish(), "frame of " + frame + " s");
            }
        }
    }

    static void SprayTruth()
    {
        int found = 0;
        for (int seed = 0; seed < 60; seed++)
        {
            string id = SprayIds[seed % 3];
            Pattern p = Drills.Get(id).Spray;
            Sprayer s = Sprayer.Of(2, seed);
            s.Stray = 0.12; s.Side = 1; s.Down = 1; s.Lag = 0; s.Beside = 0.1;
            s.From = 8 + seed % 7; s.To = s.From + 6;
            int way = seed / 3 % 4;
            s.ExtraX = way == 0 ? 2 : way == 1 ? -2 : 0; s.ExtraY = way == 2 ? 2 : way == 3 ? -2 : 0;
            RunRecord r = s.Play(New(id, 60, seed));
            SpraySummary a = Analyzer.Analyze(r).Spray;
            // Counted again from the record: the aim at each shot plus the pattern
            int[] shots = new int[p.Length], hits = new int[p.Length];
            int last = -1, i = 0, at = 0;
            foreach (ClickEvent c in r.Clicks)
            {
                if (c.TargetId != last) { last = c.TargetId; i = 0; }
                while (at + 1 < r.Samples.Count && r.Samples[at + 1].T < c.T - 1e-9) at++;
                AimSample aim = r.Samples[i == 0 ? Math.Min(at + 1, r.Samples.Count - 1) : at];
                TargetTrack g = r.Targets[c.TargetId];
                Near(c.Yaw, aim.Yaw + p.X[i] / Math.Cos(aim.Pitch * Math.PI / 180), 2e-3, id + " across, bullet " + i);
                Near(c.Pitch, aim.Pitch + p.Y[i], 2e-3, "up");
                double dx = (c.Yaw - g.Points[0].Yaw) * Math.Cos(g.Points[0].Pitch * Math.PI / 180), dy = c.Pitch - g.Points[0].Pitch, d = Math.Sqrt(dx * dx + dy * dy);
                if (Math.Abs(d - g.RadiusDeg) > 0.02) True(c.Hit == d < g.RadiusDeg, "hit");
                shots[i]++; if (c.Hit) hits[i]++;
                i++;
            }
            for (int k = 0; k < p.Length; k++) True(shots[k] == a.Shots[k] && hits[k] == a.Hits[k], "bullet {0}", k);
            int first = 0; for (int k = 0; k < 5; k++) first += hits[k];
            True(a.FirstHits == first && a.FirstShots == 40 && a.FirstHits + a.RestHits == Sum(hits), "first bullets on their own");
            Near(a.PullPct, 100, way > 1 ? 25 : 6, "pull");
            if (Math.Abs(a.DriftFrom - 1 - s.From) <= 1 && Math.Abs(a.DriftTo - 1 - s.To) <= 1 && Math.Abs(a.DriftX - s.ExtraX) < 0.45 && Math.Abs(a.DriftY - s.ExtraY) < 0.45) found++;
            else Note("{0}: bullets {1} to {2} ({3:0.0}, {4:0.0}), it was {5} to {6} ({7}, {8})", id, a.DriftFrom, a.DriftTo, a.DriftX, a.DriftY, s.From + 1, s.To + 1, s.ExtraX, s.ExtraY);
        }
        Note("the drift found in {0} of 60", found);
        True(found >= 57, "drift");
        foreach (double down in new double[] { 0.5, 0.8, 1.15 })
        {
            Sprayer s = Sprayer.Of(2, 7); s.Stray = 0.1; s.Lag = 0; s.Down = down; s.Side = down;
            SpraySummary a = Analyzer.Analyze(s.Play(New("spray_heavy", 60, 7))).Spray;
            Near(a.PullPct, 100 * down, 4, "pull down"); Near(a.SidePct, 100 * down, 6, "pull to the side");
        }
    }

    static int Sum(int[] a) { int s = 0; foreach (int x in a) s += x; return s; }

    static void SprayFair()
    {
        string[] names = { "slow", "average", "good" };
        const int runs = 40;
        string wrong = null;
        foreach (string id in SprayIds)
        {
            ScenarioInfo info = Scenarios.Get(id);
            double[] hit = new double[3], skill = new double[3], secs = new double[3], first = new double[3];
            for (int w = 0; w < 3; w++)
            {
                for (int seed = 0; seed < runs; seed++)
                {
                    IScenarioRun run = New(id, 60, seed);
                    RunRecord r = Sprayer.Of(w, seed).Play(run);
                    RunAnalysis a = Analyzer.Analyze(r);
                    RunSummary s = Analyzer.Summarize(r, a);
                    Near(a.Score, run.LiveScore, 0, "live score");
                    True(s.Ranked && a.Score <= info.MaxScore && s.Won == run.BulletsHit && s.Won == a.Hits && s.FirstShots == 40, "ranked");
                    hit[w] += (double)s.Won / runs; skill[w] += s.SkillScore / runs; secs[w] += r.Duration / runs; first[w] += 100.0 * s.FirstHits / s.FirstShots / runs;
                }
                Note("{0}, {1}: {2:0} of {3} bullets, first ones {4:0} %, skill {5:0}, {6:0} s", id, names[w], hit[w], info.Rounds, first[w], skill[w], secs[w]);
            }
            if (!(hit[0] > 0.12 * info.Rounds && hit[1] > hit[0] + 0.1 * info.Rounds && hit[2] > hit[1] + 0.1 * info.Rounds && hit[2] < 0.97 * info.Rounds)) wrong = id + ": hits";
            if (!(skill[1] > 38 && skill[1] < 62 && skill[0] < skill[1] - 8 && skill[2] > skill[1] + 8 && skill[2] < 95)) wrong = id + ": an average player should be around 50";
            Near(secs[1], info.DefaultSeconds, 0.2 * info.DefaultSeconds, id + " usual length");
        }
        True(wrong == null, "{0}", wrong);
    }

    static void SprayFocus()
    {
        Action<string, Action<Sprayer>> check = delegate(string want, Action<Sprayer> habit)
        {
            int named = 0;
            string say = "", other = "";
            for (int seed = 0; seed < 21; seed++)
            {
                Sprayer p = Sprayer.Of(2, seed);
                p.Down = p.Side = 1; p.Lag = 0; p.Stray = 0.2; p.Beside = 0.15;
                habit(p);
                RunAnalysis a = Analyzer.Analyze(p.Play(New(SprayIds[seed % 3], 60, seed)));
                Finding top = a.Findings.Find(delegate(Finding f) { return !f.IsStrength; });
                if ((top == null ? null : top.Id) == want) { named++; say = top == null ? a.Findings[0].Detail : top.Detail; } else other += " " + (top == null ? "nothing" : top.Id);
                if (top != null) True(Lessons.Get(top.Id) != null && Coach.AfterRound(new Profile(), a)[0].FindingId == top.Id, "lesson and suggestion for {0}", top.Id);
            }
            Note("{0}: first in {1} of 21.{2} {3}", want ?? "nothing wrong", named, say, other == "" ? "" : " Otherwise" + other + ".");
            True(named >= 18, "{0} only {1} times", want, named);
        };
        check(null, delegate(Sprayer p) { });
        check("spray_high", delegate(Sprayer p) { p.Down = 0.55; });
        check("spray_low", delegate(Sprayer p) { p.Down = 1.45; });
        check("spray_side", delegate(Sprayer p) { p.Side = 0; });
        check("spray_start", delegate(Sprayer p) { p.Beside = 1.2; });
        check("spray_short", delegate(Sprayer p) { p.LetGo = 12; });
        check("spray_uneven", delegate(Sprayer p) { p.Wild = 1.4; });
    }

    static void SprayCourse()
    {
        for (int seed = 0; seed < 12; seed++)
        {
            Sprayer s = Sprayer.Of(seed % 3, seed);
            s.LetGo = seed % 2 == 0 ? 0 : 9 + seed;
            RunRecord r = s.Play(New(SprayIds[seed / 2 % 3], 60, seed));
            int[] c = Course.Of(r, Analyzer.Analyze(r).Score);
            True(c != null, "seed {0} has a course", seed);
            for (int t = 0; t < c.Length - 1; t++)
            {
                int hits = 0;
                foreach (ClickEvent e in r.Clicks) if (e.T <= t && e.Hit) hits++;
                True(c[t] == 100 * hits, "seed {0} at {1} s: {2}, by hand {3}", seed, t, c[t], 100 * hits);
            }
        }
    }

    static void SprayFiles()
    {
        string dir = Folder("sprays");
        try
        {
            Store s = new Store(dir);
            foreach (string id in SprayIds)
            {
                RunRecord r = Named(Sprayer.Of(0, 4).Play(New(id, 60, 4)), "r" + id.Replace("_", ""));
                s.SaveRun(r);
                RunRecord back = s.LoadRun(r.Id);
                Same(r, back, id);
                RunAnalysis a = Analyzer.Analyze(r), b = Analyzer.Analyze(back);
                True(a.Score == b.Score && a.Spray.PullPct == b.Spray.PullPct && a.Findings.Count == b.Findings.Count && a.Flicks.Count == 0, "same analysis");
            }
        }
        finally { Directory.Delete(dir, true); }
        foreach (double speed in new double[] { 0.4, 2.5 })
        {
            RunOptions o = new RunOptions(); o.Style.SpeedScale = speed; o.Style.SizeScale = speed;
            True(!Scenarios.IsRanked(Nobody("spray_heavy", 3, o)), "own speed is not ranked");
            True(!Scenarios.IsRanked(Sprayer.Of(1, 3).Play(Scenarios.Create("spray_heavy", 60, 3, GameId.Valorant, o))), "own speed is not ranked");
        }
        for (int seed = 0; seed < 30; seed++)
        {
            IScenarioRun run = New(SprayIds[seed % 3], 60, seed);
            LiveTarget[] live = new LiveTarget[2];
            double stop = 0.5 + 1.1 * seed;
            for (int k = 1; k * 0.004 < stop && !run.Finished; k++)
            {
                run.Advance(k * 0.004);
                if (run.GetTargets(live) > 0 && live[0].State != TargetState.Waiting) run.OnClick(k * 0.004, live[0].Yaw, live[0].Pitch);
            }
            RunRecord r = run.Finish();
            RunAnalysis a = Analyzer.Analyze(r);
            True(a.Rounds.Played == run.RoundsDone && a.Hits == run.BulletsHit, "rounds");
            Near(a.Score, run.LiveScore, 0, "left early");
        }
    }
}
