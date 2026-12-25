// Tests for the memory drill. The made-up player only looks at what lights up, and dice decide beforehand what it forgets.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectMemory(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "memory: what lights up, and when", MemoryLights);
        Add(l, "memory: the order counts", MemoryOrder);
        Add(l, "memory: the result says what happened", MemoryTruth);
        Add(l, "memory: fair for slow, average and good players", MemoryFair);
        Add(l, "memory: one clear thing to work on", MemoryFocus);
        Add(l, "memory: saved, left early, other sizes and speeds", MemoryFiles);
    }

    static readonly int[] MemoryLengths = { 3, 3, 4, 4, 5, 5, 6 };

    /// <summary>Remembers places, not ids, and gets the list of targets in shuffled order.</summary>
    sealed class Keeper
    {
        /// <summary>Chance to mix up two places in a sequence of 3, 4, 5 and 6.</summary>
        public double[] Forget = { 0.03, 0.12, 0.3, 0.45 };
        public double React = 0.27, Think = 0.18, Slow = 1, Beside = 0.08;
        /// <summary>Chance to stand still for good in a sequence.</summary>
        public double Stuck;
        /// <summary>Per sequence: how many were right before the first wrong one, the length when all were; -1 = gave up.</summary>
        public readonly List<int> Right = new List<int>();
        public readonly List<int> Instead = new List<int>();
        readonly Random dice;
        public Keeper(int seed) { dice = new Random(seed); }

        public static Keeper Of(int kind, int seed)
        {
            Keeper k = new Keeper(seed);
            if (kind == 0) { k.Forget = new double[] { 0.12, 0.3, 0.55, 0.75 }; k.React = 0.36; k.Think = 0.32; k.Slow = 1.35; k.Beside = 0.2; }
            if (kind == 2) { k.Forget = new double[] { 0, 0.03, 0.1, 0.2 }; k.React = 0.21; k.Think = 0.1; k.Slow = 0.8; k.Beside = 0.03; }
            return k;
        }

        public RunRecord Play(IScenarioRun run)
        {
            LiveTarget[] live = new LiveTarget[8];
            List<double[]> way = new List<double[]>();
            double x = 0, y = 0, fx = 0, fy = 0, from = 0, secs = 1, shot = -1, look = -1;
            int done = 0;
            bool open = false, miss = false, stuck = false;
            for (int k = 1; !run.Finished; k++)
            {
                double t = k * 0.001;
                run.Advance(t);
                int n = run.GetTargets(live);
                for (int i = n - 1; i > 0; i--) { int j = dice.Next(i + 1); LiveTarget z = live[i]; live[i] = live[j]; live[j] = z; }
                if (n == 0) { way.Clear(); open = false; done = 0; shot = -1; continue; }
                if (live[0].State == TargetState.Waiting)
                {
                    for (int i = 0; i < n; i++)
                    {
                        LiveTarget g = live[i];
                        if (g.Hot && (way.Count == 0 || way[way.Count - 1][0] != g.Yaw || way[way.Count - 1][1] != g.Pitch)) way.Add(new double[] { g.Yaw, g.Pitch, way.Count, g.RadiusDeg });
                    }
                    continue;
                }
                if (!open)
                {
                    open = true; done = 0; shot = -1;
                    look = t + React + 0.05 * dice.NextDouble();
                    int right = way.Count, instead = -1;
                    if (dice.NextDouble() < Forget[way.Count - 3])
                    {
                        // Two of them change places
                        int a = dice.Next(way.Count - 1), b = a + 1 + dice.Next(way.Count - a - 1);
                        double[] z = way[a]; way[a] = way[b]; way[b] = z;
                        right = a; instead = b;
                    }
                    stuck = dice.NextDouble() < Stuck;
                    if (stuck) { right = -1; instead = -1; }
                    Right.Add(right); Instead.Add(instead);
                }
                if (t < look || stuck || done >= way.Count) continue;
                double[] to = way[done];
                if (shot < 0)
                {
                    fx = x; fy = y; from = t;
                    double d = Math.Sqrt((to[0] - x) * (to[0] - x) + (to[1] - y) * (to[1] - y));
                    secs = (0.09 + 0.04 * Math.Log(1 + d / to[3], 2)) * Slow;
                    shot = t + secs + 0.06;
                    miss = dice.NextDouble() < Beside;
                }
                double u = Math.Min(1, (t - from) / secs), e = u * u * u * (10 - 15 * u + 6 * u * u);
                x = fx + (to[0] - fx) * e; y = fy + (to[1] + (miss ? 1.4 * to[3] : 0) - fy) * e;
                run.OnMouse(t, (float)x, (float)y);
                if (t < shot) continue;
                if (run.OnClick(t, (float)x, (float)y)) { done++; look = t + Think * (0.7 + 0.6 * dice.NextDouble()); } else look = t + 0.15;
                shot = -1;
            }
            return run.Finish();
        }
    }

    static void MemoryLights()
    {
        LiveTarget[] live = new LiveTarget[8];
        HashSet<string> places = new HashSet<string>();
        double nearest = 99;
        foreach (double size in new double[] { 0.4, 1, 2.5 })
            for (int seed = 0; seed < 25; seed++)
            {
                RunOptions o = new RunOptions(); o.Style.SizeScale = size;
                IScenarioRun run = Scenarios.Create("memory", 60, seed, GameId.Valorant, o);
                List<int> lit = new List<int>();
                int sequence = 0, was = 0;
                double off = 0, on = 0;
                for (int k = 1; !run.Finished; k++)
                {
                    double t = k * 0.002;
                    run.Advance(t);
                    int n = run.GetTargets(live), hot = 0;
                    if (n > 0 && was == 0)
                    {
                        True(n == MemoryLengths[sequence], "sequence {0} has {1}", sequence, n);
                        lit.Clear(); on = off = 0;
                        for (int i = 0; i < n; i++)
                        {
                            places.Add(Math.Round(live[i].Yaw) + "," + Math.Round(live[i].Pitch));
                            True(Math.Abs(live[i].Yaw) < 24 && Math.Abs(live[i].Pitch) < 10, "in view");
                            for (int j = 0; j < i; j++) nearest = Math.Min(nearest, Geo.Dist(live[i].Yaw, live[i].Pitch, live[j].Yaw, live[j].Pitch) - 2 * live[i].RadiusDeg);
                        }
                    }
                    for (int i = 0; i < n; i++)
                    {
                        True(live[i].State == live[0].State, "all look alike, or the next one gives itself away");
                        if (!live[i].Hot) continue;
                        hot++;
                        True(live[i].State == TargetState.Waiting, "lit only before the start");
                        if (!lit.Contains(live[i].Id)) lit.Add(live[i].Id);
                    }
                    True(hot <= 1, "one at a time");
                    if (n > 0 && hot == 1) on += 0.002; else if (n > 0 && lit.Count > 0 && lit.Count < n) off += 0.002;
                    if (n == 0 && was > 0)
                    {
                        True(lit.Count == was, "{0} of {1} lit up", lit.Count, was);
                        for (int i = 1; i < lit.Count; i++) True(lit[i] == lit[0] + i, "the record has them in this order");
                        Near(on / was, 0.42, 0.01, "seconds lit"); Near(off / (was - 1), 0.18, 0.01, "seconds between");
                        sequence++;
                    }
                    was = n;
                }
                True(run.RoundsDone == 30 && sequence + (was > 0 ? 1 : 0) == 7, "all sequences without a player");
            }
        Note("{0} different places, at least {1:0.0} degrees between two edges", places.Count, nearest);
        True(places.Count > 200 && nearest > 0.6, "new places, none too close");
    }

    static void MemoryOrder()
    {
        // Straight through the first sequence, then the wrong one, then beside, then nothing
        IScenarioRun run = New("memory", 60, 5);
        LiveTarget[] live = new LiveTarget[8];
        double t = 0;
        Action wait = delegate { for (; run.GetTargets(live) == 0 || live[0].State == TargetState.Waiting; t += 0.002) run.Advance(t); };
        for (run.Advance(t); run.GetTargets(live) == 0; t += 0.002) run.Advance(t);
        True(!run.OnClick(t, live[0].Yaw, live[0].Pitch) && run.RoundsDone == 0, "too soon: nothing happens");
        wait();
        for (int i = 0; i < 3; i++) { run.GetTargets(live); True(run.OnClick(t += 0.3, live[0].Yaw, live[0].Pitch), "in order"); }
        True(run.RoundsDone == 3 && run.GetTargets(live) == 0, "first one done");
        wait();
        True(run.OnClick(t += 0.3, live[0].Yaw, live[0].Pitch), "one right");
        run.GetTargets(live);
        True(!run.OnClick(t += 0.3, live[1].Yaw, live[1].Pitch) && run.LastEnd == TryEnd.WrongShot && run.RoundsDone == 6 && run.GetTargets(live) == 0, "the wrong one ends it");
        wait();
        True(!run.OnClick(t += 0.3, live[0].Yaw, live[0].Pitch + 1.2f * live[0].RadiusDeg) && run.RoundsDone == 6, "a shot beside it does not");
        for (int i = 0; i < 4; i++) { run.GetTargets(live); True(run.OnClick(t += 0.3, live[0].Yaw, live[0].Pitch), "still in order"); }
        wait();
        run.Advance(t += 2.9);
        True(run.RoundsDone == 10, "still time");
        run.Advance(t += 0.2);
        True(run.RoundsDone == 14 && run.LastEnd == TryEnd.TooLate, "too slow");
        RunAnalysis a = Analyzer.Analyze(run.Finish());
        True(a.Rounds.Hit == 8 && a.Rounds.WrongShots == 1 && a.Rounds.OverBefore == 4 && a.Rounds.TooLate == 1 && a.Sequences.Count == 4, "{0} hit, {1} wrong, {2} not reached", a.Rounds.Hit, a.Rounds.WrongShots, a.Rounds.OverBefore);
        True(a.Sequences[1].Done == 1 && a.Sequences[1].Instead == 2 && a.Sequences[1].End == TryEnd.WrongShot && a.Sequences[3].End == TryEnd.TooLate, "sequences");
        Near(a.Score, run.LiveScore, 0, "score");
    }

    static void MemoryTruth()
    {
        int wrong = 0, stuck = 0;
        for (int seed = 0; seed < 60; seed++)
        {
            Keeper p = Keeper.Of(seed % 3, seed);
            p.Stuck = 0.1;
            RunRecord r = p.Play(New("memory", 60, seed));
            RunAnalysis a = Analyzer.Analyze(r);
            True(a.Sequences.Count == 7 && p.Right.Count == 7, "{0} sequences", a.Sequences.Count);
            int hit = 0, over = 0;
            for (int i = 0; i < 7; i++)
            {
                SequenceResult q = a.Sequences[i];
                int right = Math.Max(0, p.Right[i]);
                hit += right; over += Math.Max(0, q.Length - right - 1);
                TryEnd end = p.Right[i] < 0 ? TryEnd.TooLate : right == q.Length ? TryEnd.Hit : TryEnd.WrongShot;
                True(q.Length == MemoryLengths[i] && q.Done == right && q.End == end && q.Instead == p.Instead[i], "seed {0}, sequence {1}: {2} right, {3}, {4} instead; it was {5}, {6}, {7}", seed, i, q.Done, q.End, q.Instead, right, end, p.Instead[i]);
                if (end == TryEnd.WrongShot) wrong++; else if (end == TryEnd.TooLate) stuck++;
            }
            True(a.Rounds.Hit == hit && a.Rounds.OverBefore == over && a.Rounds.Played == 30, "hits");
        }
        Note("{0} wrong orders and {1} given up, all found", wrong, stuck);
        True(wrong > 60 && stuck > 20, "enough of both");
    }

    static void MemoryFair()
    {
        string[] names = { "slow", "average", "good" };
        const int runs = 100;
        double[] hit = new double[3], skill = new double[3], secs = new double[3], full = new double[3];
        int[] least = { 99, 99, 99 }, most = new int[3];
        for (int w = 0; w < 3; w++)
        {
            for (int seed = 0; seed < runs; seed++)
            {
                RunRecord r = Keeper.Of(w, seed).Play(New("memory", 60, seed));
                RunAnalysis a = Analyzer.Analyze(r);
                True(Scenarios.IsRanked(r) && a.Score <= Scenarios.Get("memory").MaxScore, "ranked");
                hit[w] += (double)a.Rounds.Hit / runs; skill[w] += a.SkillScore / runs; secs[w] += r.Duration / runs;
                foreach (SequenceResult q in a.Sequences) if (q.End == TryEnd.Hit) full[w] += 1.0 / runs;
                least[w] = Math.Min(least[w], a.Rounds.Hit); most[w] = Math.Max(most[w], a.Rounds.Hit);
            }
            Note("{0}: {1:0.0} of 30 ({2} to {3}), {4:0.0} of 7 sequences, skill {5:0}, {6:0} s", names[w], hit[w], least[w], most[w], full[w], skill[w], secs[w]);
        }
        True(hit[0] > 8 && hit[1] > hit[0] + 3 && hit[2] > hit[1] + 2 && hit[2] < 29.5, "nobody always loses or always wins");
        True(skill[1] > 38 && skill[1] < 62 && skill[0] < skill[1] - 8 && skill[2] > skill[1] + 8, "an average player is around 50");
        // Guessing is no way to win.
        double lucky = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            Keeper g = Keeper.Of(2, seed); g.Forget = new double[] { 1, 1, 1, 1 };
            lucky += Analyzer.Analyze(g.Play(New("memory", 60, seed))).Rounds.Hit / 40.0;
        }
        True(lucky < 0.6 * hit[1], "always mixing something up: {0}", lucky);
    }

    static void MemoryFocus()
    {
        Action<string, Action<Keeper>> check = delegate(string want, Action<Keeper> habit)
        {
            int named = 0;
            string say = "", other = "";
            for (int seed = 0; seed < 20; seed++)
            {
                Keeper p = Keeper.Of(2, seed);
                p.Forget = new double[4]; p.Beside = 0;
                habit(p);
                RunAnalysis a = Analyzer.Analyze(p.Play(New("memory", 60, seed)));
                Finding top = a.Findings.Find(delegate(Finding f) { return !f.IsStrength; });
                if ((top == null ? null : top.Id) == want) named++; else other += " " + (top == null ? "nothing" : top.Id);
                if (top == null) { say = a.Findings.Count > 0 ? a.Findings[0].Detail : ""; continue; }
                say = top.Detail;
                True(Lessons.Get(top.Id) != null && Coach.AfterRound(new Profile(), a)[0].FindingId == top.Id, "lesson and suggestion for {0}", top.Id);
            }
            Note("{0}: first in {1} of 20.{2} {3}", want ?? "nothing wrong", named, say, other == "" ? "" : " Otherwise" + other + ".");
            True(named >= 17, "{0} only {1} times", want, named);
        };
        check(null, delegate(Keeper p) { });
        check("order_lost", delegate(Keeper p) { p.Forget = new double[] { 0.1, 0.5, 0.8, 1 }; });
        check("order_slow", delegate(Keeper p) { p.Think = 0.65; });
    }

    static void MemoryFiles()
    {
        string dir = Folder("memory");
        try
        {
            Store s = new Store(dir);
            RunRecord r = Named(Keeper.Of(0, 4).Play(New("memory", 60, 4)), "rmemory");
            s.SaveRun(r);
            RunRecord back = s.LoadRun("rmemory");
            Same(r, back, "memory");
            RunAnalysis a = Analyzer.Analyze(r), b = Analyzer.Analyze(back);
            True(a.Score == b.Score && a.Sequences.Count == b.Sequences.Count && a.Findings.Count == b.Findings.Count, "same analysis");
        }
        finally { Directory.Delete(dir, true); }
        foreach (double speed in new double[] { 0.4, 1, 2.5 })
        {
            RunOptions o = new RunOptions(); o.Style.SpeedScale = speed; o.Style.SizeScale = speed;
            RunRecord r = Nobody("memory", 3, o);
            True(!Scenarios.IsRanked(r) || speed == 1, "own speed is not ranked");
        }
        for (int seed = 0; seed < 30; seed++)
        {
            // Left at any moment: the numbers on the screen are those of the result.
            IScenarioRun run = New("memory", 60, seed);
            LiveTarget[] live = new LiveTarget[8];
            double stop = 1 + 1.3 * seed, look = 0;
            for (int k = 1; k * 0.001 < stop && !run.Finished; k++)
            {
                double t = k * 0.001;
                run.Advance(t);
                int n = run.GetTargets(live);
                if (n == 0 || live[0].State == TargetState.Waiting) { look = t + 0.3; continue; }
                if (t < look) continue;
                look = t + 0.3;
                int which = seed % 3 == 0 && n > 1 && k % 5 == 0 ? 1 : 0;
                run.OnClick(t, live[which].Yaw, live[which].Pitch);
            }
            RunRecord r = run.Finish();
            foreach (TargetTrack q in r.Targets) True(q.GoT <= q.EndT + 1e-9 || q.GoT <= r.Duration, "times inside the run");
            RunAnalysis a = Analyzer.Analyze(r);
            True(a.Rounds.Played == run.RoundsDone, "{0} rounds, {1} counted", run.RoundsDone, a.Rounds.Played);
            Near(a.Score, run.LiveScore, 0, "left early");
        }
    }
}
