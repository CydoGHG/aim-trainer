// Tests for the reaction and tactical drills and for drills that end by count.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectModes(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "modes: reaction test finds the true times", ReactionTruth);
        Add(l, "modes: false starts", FalseStarts);
        Add(l, "modes: signals cannot be guessed", Signals);
        Add(l, "modes: shoot or leave", ShootOrLeave);
        Add(l, "modes: head range has exactly 30 targets", HeadRange);
        Add(l, "modes: range results rise step by step", RangeSteps);
        Add(l, "modes: duels get faster", Duels);
        Add(l, "modes: crosshair placement", CrosshairPlacement);
        Add(l, "modes: one shot per target", OneShot);
        Add(l, "modes: every corner is used", CornersUsed);
        Add(l, "modes: runs that end by count", ByCount);
        Add(l, "modes: score limits hold", ScoreLimits);
        Add(l, "modes: findings and suggestions", ModeFindings);
        Add(l, "modes: tactical warm-up and goals", TacticalPlan);
        Add(l, "modes: run files, new and old", ModeFiles);
    }

    static bool Found(RunAnalysis a, string id) { return a.Findings.Exists(delegate(Finding f) { return f.Id == id; }); }
    static RunOptions Look(TargetShape shape) { RunOptions o = new RunOptions(); o.Style.Shape = shape; return o; }

    static void ReactionTruth()
    {
        foreach (TargetShape shape in Shapes)
            foreach (double ms in new double[] { 170, 240, 340 })
                for (int seed = 0; seed < 5; seed++)
                {
                    SimPlayer p = new SimPlayer(seed);
                    p.ReactionMs = ms; p.ReactionSpread = 35;
                    RunAnalysis a = Analyzer.Analyze(p.Play(Scenarios.Create("react_simple", 60, seed, GameId.Valorant, Look(shape))));
                    True(a.Rounds.Played == 10 && a.Rounds.Hit == 10 && p.Answers.Count == 10, "{0} tries, {1} hits", a.Rounds.Played, a.Rounds.Hit);
                    double[] v = p.Answers.ToArray();
                    Array.Sort(v);
                    // The player looks once per millisecond, so it can see the signal and click up to 1 ms late each.
                    Near(a.Rounds.MedianMs, (v[4] + v[5]) / 2, 2.1, "median");
                    Near(a.Rounds.BestMs, v[0], 2.1, "best");
                    Near(a.Rounds.AverageMs, Mean(v), 2.1, "average");
                    Near(a.Rounds.SpreadMs, Spread(v), 1, "spread");
                    Near(a.Score, 1000 - a.Rounds.MedianMs, 0.06, "score");
                    Near(a.MedianReactionMs, a.Rounds.MedianMs, 0, "reaction for the coach");
                }
    }

    static void FalseStarts()
    {
        LiveTarget[] live = new LiveTarget[4];
        IScenarioRun run = New("react_simple", 60, 1);
        // Try 1: before the signal. Try 2: 50 ms after it, which nobody can do. Then aimed far away, but in time.
        for (double t = 0.001; !run.Finished; t += 0.001)
        {
            run.Advance(t);
            if (run.GetTargets(live) == 0) continue;
            int round = run.RoundsDone;
            if (round == 0) { True(!run.OnClick(t, 0, 0), "too early"); continue; }
            if (live[0].State != TargetState.Go) continue;
            double go = t;
            t += round == 1 ? 0.05 : 0.2;
            bool hit = run.OnClick(t, round > 5 ? 30 : 0, 0);
            True(hit == (round > 1), "try {0}: {1}", round + 1, hit);
            True(run.RoundsDone == round + 1, "one click ends the try");
            Near(run.LastMs, hit ? 200 : 0, 1.01, "time of this try");
            True(go > 0, "signal");
        }
        double score = run.LiveScore;
        RunAnalysis a = Analyzer.Analyze(run.Finish());
        True(a.Rounds.FalseStarts == 2 && a.Rounds.Hit == 8 && a.Rounds.Played == 10, "{0} false starts", a.Rounds.FalseStarts);
        Near(a.Score, 1000 - a.Rounds.MedianMs - 50, 0.06, "25 off for each");
        Near(a.Score, score, 0, "live score");
        True(Found(a, "false_start"), "finding");

        int counted = 0, all = 0;
        foreach (string id in new string[] { "react_simple", "react_choice" })
            for (int seed = 0; seed < 20; seed++)
            {
                SimPlayer p = new SimPlayer(seed);
                p.FalseStart = 0.3;
                a = Analyzer.Analyze(p.Play(New(id, 60, seed)));
                counted += a.Rounds.FalseStarts; all += a.Rounds.Played;
            }
        Note("a player who jumps the signal in 30 % of tries: {0} of {1} found", counted, all);
        Near((double)counted / all, 0.3, 0.06, "rate");

        // Clicking all the time must not pay.
        run = New("react_simple", 60, 1);
        for (double t = 0.001; !run.Finished; t += 0.001) if ((int)(t * 1000) % 60 == 0) run.OnClick(t, 0, 0); else run.Advance(t);
        True(Analyzer.Analyze(run.Finish()).Score == 0, "spam scores nothing");
    }

    static void Signals()
    {
        double low = 9, high = 0, sum = 0;
        int n = 0;
        LiveTarget[] live = new LiveTarget[4];
        for (int seed = 0; seed < 40; seed++)
        {
            foreach (TargetTrack t in new SimPlayer(seed).Play(New("react_simple", 60, seed)).Targets)
            {
                double w = t.GoT - t.SpawnT;
                low = Math.Min(low, w); high = Math.Max(high, w); sum += w; n++;
            }
            RunRecord r = new SimPlayer(seed).Play(New("react_choice", 60, seed));
            True(r.Targets.Count == 64, "four targets in each of 16 rounds, got {0}", r.Targets.Count);
            double lastX = 0, lastY = 0;
            for (int k = 0; k < 64; k += 4)
            {
                TargetTrack lit = null;
                for (int i = k; i < k + 4; i++)
                {
                    TargetTrack t = r.Targets[i];
                    True(t.SpawnT == r.Targets[k].SpawnT && t.EndT == r.Targets[k].EndT, "they come and go together");
                    True(t.StateAt(t.SpawnT) == TargetState.Waiting, "all look the same at first");
                    if (t.Kind == TargetState.Go) { True(lit == null, "two lit"); lit = t; }
                }
                True(lit != null && lit.GoT - lit.SpawnT >= 0.8 && lit.GoT - lit.SpawnT <= 2.2, "signal time");
                double x = Math.Sign(lit.Points[0].Yaw), y = Math.Sign(lit.Points[0].Pitch);
                True(x != lastX || y != lastY, "the same corner twice");
                lastX = x; lastY = y;
            }
        }
        Note("{0} waits from {1:0.00} to {2:0.00} s, average {3:0.00}", n, low, high, sum / n);
        True(low >= 1 && low < 1.1 && high <= 3.5 && high > 3.4, "range");
        Near(sum / n, 2.25, 0.12, "average");

        // Clicking one that is not lit is a miss, and the round goes on.
        IScenarioRun run = New("react_choice", 60, 3);
        for (double t = 0.001; run.RoundsDone == 0; t += 0.001)
        {
            run.Advance(t);
            int c = run.GetTargets(live), go = -1;
            for (int i = 0; i < c; i++) if (live[i].State == TargetState.Go) go = i;
            if (go < 0) continue;
            int other = go == 0 ? 1 : 0;
            True(!run.OnClick(t + 0.2, live[other].Yaw, live[other].Pitch) && run.RoundsDone == 0, "wrong one");
            True(run.OnClick(t + 0.3, live[go].Yaw, live[go].Pitch) && run.RoundsDone == 1, "right one");
        }
    }

    static void ShootOrLeave()
    {
        LiveTarget[] live = new LiveTarget[4];
        foreach (TargetShape shape in Shapes)
        {
            // Shoots every target 300 ms after it appears; leaves alone, or shoots, the other kind.
            foreach (bool careless in new bool[] { false, true })
            {
                IScenarioRun run = Scenarios.Create("react_gonogo", 60, 5, GameId.Valorant, Look(shape));
                int id = -1, go = 0, leave = 0;
                double shot = 0;
                for (int k = 1; !run.Finished; k++)
                {
                    double t = k * 0.001;
                    run.Advance(t);
                    if (run.GetTargets(live) == 0) continue;
                    bool bad = live[0].State == TargetState.Leave;
                    if (live[0].Id != id)
                    {
                        id = live[0].Id; shot = t + 0.3;
                        if (bad) leave++; else go++;
                        True((live[0].Shape != shape) == bad, "the other kind has another shape");
                        True(live[0].State != TargetState.Normal && live[0].State != TargetState.Waiting, "state");
                    }
                    if (t >= shot && (!bad || careless))
                    {
                        True(run.OnClick(t, live[0].Yaw, live[0].Pitch) == !bad, "hit");
                        shot = 1e9;
                    }
                }
                True(go == 16 && leave == 8, "{0} to shoot, {1} to leave", go, leave);
                RunAnalysis a = Analyzer.Analyze(run.Finish());
                // 300 of 1100 ms used: 50 + 50 * 8/11 per hit. Left alone 50 each, or 50 off when shot.
                double want = 16 * (50 + 50 * 8.0 / 11) + (careless ? -400 : 400);
                Near(a.Score, want, 2, "score by hand");
                True(a.Rounds.WrongShots == (careless ? 8 : 0) && a.Rounds.Won == (careless ? 16 : 24) && a.Rounds.LeaveShown == 8, "counts");
                True(Found(a, "wrong_target") == careless, "finding");
            }
        }
    }

    static void HeadRange()
    {
        List<string> firstMix = null;
        bool shuffled = false;
        foreach (string id in new string[] { "range_easy", "range_medium", "range_hard" })
        {
            double hits = 0, small = 9, big = 0;
            const int n = 10;
            for (int seed = 0; seed < n; seed++)
            {
                SimPlayer p = new SimPlayer(seed);
                p.ReactionMs = 270; p.Slow = 1.3; p.Over = 0.2; p.Under = 0.2;      // somebody in the middle
                IScenarioRun run = New(id, 5, seed);
                RunRecord r = p.Play(run);
                int killed = 0;
                double end = 0;
                foreach (TargetTrack t in r.Targets)
                {
                    if (t.Killed) killed++;
                    True(t.SpawnT >= end, "one after another");
                    end = t.EndT;
                    True(Math.Abs(t.Points[0].Pitch) <= 0.3 && Math.Abs(t.Points[0].Yaw) <= 30, "head height");
                    small = Math.Min(small, t.RadiusDeg); big = Math.Max(big, t.RadiusDeg);
                }
                RunAnalysis a = Analyzer.Analyze(r);
                True(r.Targets.Count == 30 && r.Rounds == 30 && a.Rounds.Played == 30 && run.RoundsDone == 30, "{0} targets", r.Targets.Count);
                True(Scenarios.HitsFromScore(id, a.Score) == killed && a.Rounds.Hit == killed && a.Score < 100 * killed + 100, "score {0}, hits {1}", a.Score, killed);
                Near(r.Duration, r.Targets[29].EndT, 0, "ends with the last target");
                hits += killed;
            }
            // Left alone, every target shows how long it stays. The mix is the same in every run, only the order differs.
            firstMix = null; shuffled = false;
            double shortest = 9, longest = 0;
            string order = null;
            for (int seed = 0; seed < 5; seed++)
            {
                IScenarioRun run = New(id, 60, seed);
                run.Advance(run.Duration);
                List<string> mix = new List<string>();
                foreach (TargetTrack t in run.Finish().Targets)
                {
                    mix.Add(S("{0:0.000} s {1:0.000}", t.EndT - t.SpawnT, t.RadiusDeg));
                    shortest = Math.Min(shortest, t.EndT - t.SpawnT); longest = Math.Max(longest, t.EndT - t.SpawnT);
                }
                string now = string.Join(",", mix.ToArray());
                if (order != null && now != order) shuffled = true;
                order = now;
                mix.Sort(StringComparer.Ordinal);
                if (firstMix != null) True(string.Join(",", firstMix.ToArray()) == string.Join(",", mix.ToArray()), "{0}: another mix", id);
                firstMix = mix;
            }
            True(shuffled, "always the same order");
            Note("{0}: {1:0.0} of 30, visible {2:0.00} to {3:0.00} s, sizes {4:0.00} to {5:0.00}", id, hits / n, shortest, longest, small, big);
        }
        // Equal hits: the quicker one is ahead, and one more hit always beats speed.
        double[] scores = new double[3];
        for (int k = 0; k < 3; k++)
        {
            LiveTarget[] live = new LiveTarget[4];
            IScenarioRun run = New("range_easy", 60, 1);
            double wait = k == 1 ? 0.2 : 0.6, since = 0;
            int seen = -1;
            for (double t = 0.002; !run.Finished; t += 0.002)
            {
                run.Advance(t);
                if (run.GetTargets(live) == 0 || run.RoundsDone >= (k == 2 ? 21 : 20)) continue;
                if (live[0].Id != seen) { seen = live[0].Id; since = t; }
                if (t >= since + wait) run.OnClick(t, live[0].Yaw, live[0].Pitch);
            }
            scores[k] = Analyzer.Analyze(run.Finish()).Score;
            True(Scenarios.HitsFromScore("range_easy", scores[k]) == (k == 2 ? 21 : 20), "hits from score {0}", scores[k]);
        }
        Note("20 hits slow {0:0.0}, 20 hits quick {1:0.0}, 21 hits slow {2:0.0}", scores[0], scores[1], scores[2]);
        True(scores[0] < scores[1] && scores[1] < scores[2], "tie break");
        True(Scenarios.HitsFromScore("range_easy", 3099.9) == 30 && Scenarios.HitsFromScore("micro", 500) == -1, "limits");
        // Nobody at the mouse: 30 targets still, score 0
        IScenarioRun alone = New("range_hard", 60, 1);
        alone.Advance(alone.Duration);
        RunRecord idle = alone.Finish();
        True(alone.RoundsDone == 30 && idle.Targets.Count == 30 && idle.Duration < alone.Duration, "alone");
        True(Analyzer.Analyze(idle).Score == 0, "alone scores 0");
    }

    /// <summary>
    /// Players in even steps from weak to strong. Reaction from 250 down to 150 ms, plus 60 down to 30 ms of screen and mouse
    /// delay; pace, landing and click get better along with it.
    /// </summary>
    static SimPlayer Step(double strong, int seed)
    {
        SimPlayer p = new SimPlayer(seed);
        double weak = 1 - strong;
        p.ReactionMs = 150 + 100 * weak + 30 + 30 * weak; p.ReactionSpread = 20 + 30 * weak;
        p.Slow = 1 + 0.9 * weak; p.DwellMs = 60 + 110 * weak; p.PauseMin = 0; p.PauseMax = 60 + 100 * weak;
        p.Over = 0.08 + 0.27 * weak; p.Under = 0.06 + 0.19 * weak; p.Off = 0.03 + 0.07 * weak; p.EarlyClick = 0.4 * weak;
        return p;
    }

    static void RangeSteps()
    {
        const int steps = 9, n = 30;
        string[] ids = { "range_easy", "range_medium", "range_hard" };
        double[,] hits = new double[3, steps];
        for (int d = 0; d < 3; d++)
            for (int s = 0; s < steps; s++)
                for (int seed = 0; seed < n; seed++)
                    hits[d, s] += (double)Analyzer.Analyze(Step(s / (steps - 1.0), seed).Play(New(ids[d], 60, seed))).Rounds.Hit / n;
        for (int d = 0; d < 3; d++)
        {
            string line = "";
            for (int s = 0; s < steps; s++) line += S(" {0,5:0.0}", hits[d, s]);
            Note("{0,-13}{1}", ids[d], line);
        }
        for (int s = 0; s < steps; s++)
        {
            True(hits[0, s] > hits[1, s] && hits[1, s] > hits[2, s], "step {0}: easy, medium, hard", s);
            if (s == 0) continue;
            double rise = hits[1, s] - hits[1, s - 1];
            True(rise > 0.8 && rise < 4.5, "medium rises by {0:0.0} at step {1}", rise, s);
            for (int d = 0; d < 3; d += 2)
                True(hits[d, s] >= hits[d, s - 1] - 0.2 && hits[d, s] - hits[d, s - 1] < 5, "{0} at step {1}", ids[d], s);
        }
        True(hits[1, 0] >= 5 && hits[1, 0] <= 11 && hits[1, steps - 1] >= 27, "medium from {0:0.0} to {1:0.0}", hits[1, 0], hits[1, steps - 1]);
        True(hits[0, 0] > 12 && hits[2, steps - 1] > 18 && hits[2, steps - 1] < 28, "easy is no wall, hard has room left");
    }

    static void Duels()
    {
        LiveTarget[] live = new LiveTarget[4];
        // Wins the first eight 0.4 s after the target shows, then lets one pass.
        IScenarioRun run = New("duel", 60, 2);
        for (double t = 0.002; !run.Finished; t += 0.002)
        {
            run.Advance(t);
            if (run.GetTargets(live) == 0 || run.RoundsDone == 8) continue;
            if (run.OnClick(t + 0.4, live[0].Yaw, live[0].Pitch)) continue;
        }
        RunRecord r = run.Finish();
        RunAnalysis a = Analyzer.Analyze(r);
        TargetTrack lost = r.Targets[8];
        Near(lost.EndT - lost.VisibleT, 1.4 * Math.Pow(0.93, 8), 1e-6, "time after eight wins");
        True(!lost.Killed && a.Rounds.BestStreak >= 8, "streak {0}", a.Rounds.BestStreak);
        run = New("duel", 60, 2);
        run.Advance(run.Duration);
        foreach (TargetTrack t in run.Finish().Targets) Near(t.EndT - t.VisibleT, 1.4, 1e-6, "no wins, no hurry");

        int won = 0;
        double avg = 0;
        for (int seed = 0; seed < 10; seed++)
        {
            r = new SimPlayer(seed).Play(New("duel", 60, seed));
            a = Analyzer.Analyze(r);
            int k = 0;
            double sum = 0;
            foreach (TargetTrack t in r.Targets) if (t.Killed) { k++; sum += t.EndT - t.VisibleT; }
            True(r.Targets.Count == 20 && a.Rounds.Won == k, "won");
            Near(a.Rounds.AverageMs, 1000 * sum / k, 0.01, "average");
            won += k; avg += a.Rounds.AverageMs / 10;
        }
        Note("simulated player wins {0:0.0} of 20 duels in {1:0} ms on average", won / 10.0, avg);
        True(won > 40 && won < 200, "won {0} of 200", won);
    }

    static void CrosshairPlacement()
    {
        foreach (TargetShape shape in Shapes)
            foreach (double off in new double[] { -3, -1.5, 0, 1.5, 3 })
            {
                double height = 0, up = 0, dist = 0;
                int named = 0, good = 0;
                const int n = 6;
                for (int seed = 0; seed < n; seed++)
                {
                    SimPlayer p = new SimPlayer(seed);
                    p.HeightError = off;
                    RunRecord r = p.Play(Scenarios.Create("angle_hold", 60, seed, GameId.Valorant, Look(shape)));
                    RunAnalysis a = Analyzer.Analyze(r);
                    True(a.PlacementCount >= 18, "{0} placements", a.PlacementCount);
                    height += a.PlacementHeightDeg / n; up += a.PlacementUpDeg / n; dist += a.PlacementDeg / n;
                    Finding f = a.Findings.Find(delegate(Finding x) { return x.Id == "crosshair_height"; });
                    if (f != null) { named++; True(f.Detail.Contains(off > 0 ? "too high" : "too low"), f.Detail); if (seed == 0 && shape == TargetShape.Ball && off == -3) Note(f.Detail); }
                    if (Found(a, "level_crosshair")) good++;
                }
                Note("{0}, waits {1} degrees off: height {2:0.00}, up {3:0.00}, distance {4:0.00}, named {5} of {6}", shape, off, height, up, dist, named, n);
                Near(height, Math.Abs(off), 0.2, "height"); Near(up, off, 0.15, "up or down");
                True(dist >= height, "the distance includes the height");
                True(off == 0 ? named == 0 && good == n : named == n && good == 0, "finding");
            }
        // One edge only, and both kinds of swing
        int left = 0, right = 0, wide = 0, tight = 0;
        for (int seed = 0; seed < 30; seed++)
        {
            RunRecord r = New("angle_hold", 60, seed).Finish();
            IScenarioRun run = New("angle_hold", 60, seed);
            run.Advance(run.Duration);
            r = run.Finish();
            True(r.Occluders.Count == 1 && r.Targets.Count == 20, "one wall");
            bool openRight = r.Occluders[0].YawRight < 10;
            if (openRight) right++; else left++;
            double edge = openRight ? r.Occluders[0].YawRight : r.Occluders[0].YawLeft;
            foreach (TargetTrack t in r.Targets)
            {
                float y, q;
                t.PositionAt(t.SpawnT + 0.7, out y, out q);
                double beyond = (y - edge) * (openRight ? 1 : -1);
                True(beyond > t.RadiusDeg, "comes out completely, on the open side");
                if (beyond > 4.5) wide++; else tight++;
            }
        }
        Note("open side left {0}, right {1}; tight {2}, wide {3}", left, right, tight, wide);
        True(left > 5 && right > 5, "sides"); Near((double)wide / (wide + tight), 0.5, 0.08, "wide share");
    }

    static void OneShot()
    {
        LiveTarget[] live = new LiveTarget[4];
        IScenarioRun run = New("one_tap", 60, 1);
        int id = -1, shots = 0;
        for (double t = 0.01; !run.Finished; t += 0.01)
        {
            run.Advance(t);
            if (run.GetTargets(live) == 0) continue;
            True(live[0].Id != id, "a target got a second chance");
            id = live[0].Id;
            bool hit = run.OnClick(t, live[0].Yaw + (shots % 2 == 0 ? 0 : 3), live[0].Pitch);
            True(hit == (shots % 2 == 0), "shot {0}", shots);
            True(run.GetTargets(live) == 0, "the target is gone either way");
            shots++;
        }
        RunAnalysis a = Analyzer.Analyze(run.Finish());
        True(a.Rounds == null && shots > 50 && Math.Abs(a.AccuracyPct - 50) < 1, "{0} shots, {1} %", shots, a.AccuracyPct);
        True(!Found(a, "vanished"), "missing is not being too slow");
    }

    static void CornersUsed()
    {
        int[] used = new int[8];
        int all = 0;
        LiveTarget[] live = new LiveTarget[4];
        foreach (TargetShape shape in Shapes)
            for (int seed = 0; seed < 10; seed++)
            {
                IScenarioRun run = Scenarios.Create("site_clear", 60, seed, GameId.Valorant, Look(shape));
                Occluder[] w = new Occluder[4];
                True(run.GetOccluders(w) == 4 && run.Info.Rounds == 0, "four walls, by time");
                int id = -1, last = -1;
                double seenAt = 0;
                for (double t = 0.005; !run.Finished; t += 0.005)
                {
                    run.Advance(t);
                    if (run.GetTargets(live) == 0) continue;
                    if (live[0].Id != id)
                    {
                        id = live[0].Id; seenAt = t;
                        True(!SimPlayer.Shows(live[0], w), "visible at once");
                        int k = 0;
                        while (live[0].Yaw < w[k].YawLeft || live[0].Yaw > w[k].YawRight) k++;
                        int e = 2 * k + (live[0].Yaw > (w[k].YawLeft + w[k].YawRight) / 2 ? 1 : 0);
                        True(e != last, "the same corner twice");
                        last = e; used[e]++; all++;
                    }
                    else if (t > seenAt + 0.4) True(run.OnClick(t, live[0].Yaw, live[0].Pitch), "{0}: still behind a wall", shape);
                }
            }
        Note("{0} targets, corners {1}", all, string.Join(", ", Array.ConvertAll<int, string>(used, delegate(int i) { return i.ToString(); })));
        foreach (int u in used) Near((double)u / all, 0.125, 0.03, "share of a corner");
    }

    static void ByCount()
    {
        foreach (ScenarioInfo i in Scenarios.All)
        {
            True(!string.IsNullOrEmpty(i.Group) && i.MaxScore > 0 && i.DefaultSeconds > 0, "{0}: group {1}", i.Id, i.Group);
            if (i.Rounds == 0) { True(New(i.Id, 20, 1).Duration == 20, "by time"); continue; }
            // The asked length and "adaptive" change nothing: it is always the same test. Peeks may adapt, see there.
            RunOptions o = new RunOptions(); o.Adaptive = !i.CanAdapt; o.StartDifficulty = 3;
            RunRecord a = new SimPlayer(3).Play(Scenarios.Create(i.Id, 5, 9, GameId.Valorant, o)), b = new SimPlayer(3).Play(New(i.Id, 120, 9));
            Same(a, b, i.Id);
            True(!a.Adaptive && a.EndDifficulty == 1 && Scenarios.IsRanked(a), "{0} ranked", i.Id);
            if (i.Lives == 0) Near(a.Duration, i.DefaultSeconds, 0.35 * i.DefaultSeconds, i.Id + " usual length");
            RunSummary s = Analyzer.Summarize(a, Analyzer.Analyze(a));
            True(s.Ranked && (i.Lives > 0 ? s.Rounds - s.Won == i.Lives : s.Rounds == i.Rounds), "summary");
            if (i.Lives > 0) continue;      // ends earlier, see there

            int together = i.Sequences > 0 ? 6 : Math.Max(1, Math.Max(i.Fight, i.Magazine));      // rounds that end together at the end
            IScenarioRun cut = New(i.Id, 60, 9);
            double last = cut.Duration;
            for (double t = 0.05; cut.RoundsDone < i.Rounds - together; t += 0.05) cut.Advance(last = t);
            RunRecord c = cut.Finish();
            True(c.Rounds == i.Rounds - together && !Scenarios.IsRanked(c), "{0}: one round short, {1} played", i.Id, c.Rounds);
            Near(c.Duration, last, 1e-6, "time played");
            c.Duration = 60; c.Rounds = 0;
            True(!Scenarios.IsRanked(c), "a minute alone is no ranked run here");
            // More pauses at the slowest speed still fit into the longest time.
            o = new RunOptions(); o.Style.SpeedScale = 0.4;
            IScenarioRun slow = Scenarios.Create(i.Id, 60, 4, GameId.Valorant, o);
            slow.Advance(slow.Duration);
            True(slow.RoundsDone == i.Rounds, "{0} ran out of time", i.Id);
        }
        string dir = Folder("count");
        try
        {
            Store st = new Store(dir);
            Profile p = st.CreateProfile("Kim");
            RunSummary half = Past("range_easy", 1, 0); half.Score = 2950; half.Rounds = 20; p.History.Add(half);
            RunSummary full = Past("range_easy", 2, 0); full.Score = 2131.5; full.Duration = 38.5; p.History.Add(full);
            RunSummary wild = Past("range_easy", 2, 0); wild.Score = 3120; p.History.Add(wild);
            st.SaveProfile(p);
            True(st.Leaderboard("range_easy").Count == 1 && st.Leaderboard("range_easy")[0].Score == 2131.5, "only the complete run counts");
            ScoreCard c;
            True(ScoreCode.TryImport(ScoreCode.Export(p), out c) && c.Rows.Count == 1 && c.Rows[0].Score == 2131.5, "code");
            True(ScoreCode.TryImport(Forge("pabc", "range_easy", 30999), out c) && !ScoreCode.TryImport(Forge("pabc", "range_easy", 31000), out c), "31 of 30");
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>Hits everything 130 ms after it can be hit, which no person can keep up.</summary>
    static void ScoreLimits()
    {
        LiveTarget[] live = new LiveTarget[4];
        foreach (ScenarioInfo i in Scenarios.All)
        {
            if (i.ScoreRule == ScoreRule.Tracking) { Near(i.MaxScore, 100 * i.DefaultSeconds, 0, i.Id); continue; }
            if (i.Rounds == 0) { True(i.MaxScore >= 8000 && i.MaxScore <= 60000 && i.ScoreRule == ScoreRule.Hits, "{0}: {1}", i.Id, i.MaxScore); continue; }
            IScenarioRun run = New(i.Id, 60, 1);
            if (i.Walk == 2)
            {
                Clearer sharp = new Clearer(1);
                sharp.ReactMs = 100; sharp.Spread = sharp.AfterSpread = sharp.Beside = 0; sharp.AfterMs = 1; sharp.TurnMs = 5; sharp.CheckMs = 60;
                double most = Analyzer.Analyze(sharp.Play(run)).Score;
                Note("{0}: {1:0} of at most {2:0}", i.Id, most, i.MaxScore);
                True(most <= i.MaxScore && most > 0.7 * i.MaxScore, "{0}: {1} of {2}", i.Id, most, i.MaxScore);
                continue;
            }
            if (i.Walk > 0)
            {
                // The best there is: stops at once, shoots the moment it stands, dead centre, and is off again
                Strafer best = new Strafer(1);
                best.ReactMs = 130; best.Spread = best.AfterSpread = best.TapSpread = best.Beside = best.BackMs = 0; best.AfterMs = 4; best.TapMs = 55;
                double top = Analyzer.Analyze(best.Play(run)).Score;
                Note("{0}: {1:0} of at most {2:0}", i.Id, top, i.MaxScore);
                True(top <= i.MaxScore && top > 0.7 * i.MaxScore, "{0}: {1} of {2}", i.Id, top, i.MaxScore);
                continue;
            }
            Dictionary<int, double> since = new Dictionary<int, double>();
            Occluder[] walls = new Occluder[run.GetOccluders(new Occluder[8])];
            run.GetOccluders(walls);
            for (double t = 0.002; !run.Finished; t += 0.002)
            {
                run.Advance(t);
                int n = run.GetTargets(live);
                if (i.IsSpray && n > 0 && live[0].State == TargetState.Normal)
                {
                    // The best there is: every bullet pulled exactly into the middle
                    Pattern p = Drills.Get(i.Id).Spray;
                    int b = run.BulletsFired % i.Magazine;
                    float pitch = live[0].Pitch - p.Y[b];
                    run.OnClick(t, (float)(live[0].Yaw - p.X[b] / Math.Cos(pitch * Math.PI / 180)), pitch);
                    continue;
                }
                for (int k = 0; k < n; k++)
                {
                    if (live[k].State != TargetState.Normal && live[k].State != TargetState.Go) continue;
                    if (i.Group == "Situations" && Hit.Covered(new List<Occluder>(walls), live[k].Yaw, live[k].Pitch)) continue;     // a wall takes the shot
                    if (!since.ContainsKey(live[k].Id)) since[live[k].Id] = t;
                    if (t >= since[live[k].Id] + (i.Group == "Tactical" ? 0.3 : 0.13)) { run.OnClick(t, live[k].Yaw, live[k].Pitch); break; }
                }
            }
            double s = Analyzer.Analyze(run.Finish()).Score;
            Note("{0}: {1:0} of at most {2:0}", i.Id, s, i.MaxScore);
            True(s <= i.MaxScore && s > 0.7 * i.MaxScore, "{0}: {1} of {2}", i.Id, s, i.MaxScore);
        }
    }

    static void ModeFindings()
    {
        Profile p = new Profile();
        SimPlayer s = new SimPlayer(1); s.ReactionMs = 360;
        RunAnalysis a = Analyzer.Analyze(s.Play(New("react_simple", 60, 1)));
        Finding f = a.Findings.Find(delegate(Finding x) { return x.Id == "slow_reaction"; });
        True(f != null && f.Detail.Contains("monitor and mouse"), "slow, and says what is in the number");
        Note(f.Detail);
        s = new SimPlayer(1); s.ReactionMs = 190; s.ReactionSpread = 15;
        a = Analyzer.Analyze(s.Play(New("react_simple", 60, 1)));
        True(Found(a, "fast_reaction") && Found(a, "even_reaction") && a.Findings.TrueForAll(delegate(Finding x) { return x.IsStrength; }), "quick and steady");
        s = new SimPlayer(1); s.ReactionSpread = 110;
        True(Found(Analyzer.Analyze(s.Play(New("react_simple", 60, 1))), "uneven_reaction"), "uneven");
        foreach (string id in new string[] { "react_simple", "react_gonogo", "react_choice", "react_peek" })
            True(Scenarios.Get(id).Blurb.Contains("delay of your monitor and mouse"), "{0} says what is in the time", id);

        s = new SimPlayer(1); s.HeightError = -3; s.Over = s.Under = s.Off = 0.02;
        List<Suggestion> l = Coach.AfterRound(p, Analyzer.Analyze(s.Play(New("angle_hold", 60, 1))));
        True(l.Exists(delegate(Suggestion x) { return x.FindingId == "crosshair_height" && x.ScenarioId == "angle_hold"; }), "height");
        s = new SimPlayer(1); s.Over = s.Under = s.Off = 0.02; s.ReactionMs = 200;
        l = Coach.AfterRound(p, Analyzer.Analyze(s.Play(New("range_easy", 60, 1))));
        True(l[0].ScenarioId == "range_medium" && !l[0].Options.Adaptive, "next step: {0}", l[0].ScenarioId);

        // The coach knows the skill only when there is data, and a broken-off run is none.
        for (int d = 1; d < 4; d++) { p.History.Add(Past("wide_flick", d, 70)); p.History.Add(Past("micro", d, 60)); p.History.Add(Past("switch", d, 65)); }
        RunSummary cut = Past("react_simple", 0, 10); cut.Rounds = 4; p.History.Add(cut);
        True(!Coach.Report(p).SkillScores.ContainsKey(Skill.Reaction), "no data yet");
        for (int d = 1; d < 5; d++)
        {
            RunSummary r = Past("react_simple", d, 30);
            r.Duration = 14; r.MedianReactionMs = r.MedianTotalMs = r.MedianMs = 350;
            p.History.Add(r);
            r = Past("angle_hold", d, 32); r.PlacementCount = 20; r.PlacementHeightDeg = 2.5f; p.History.Add(r);
        }
        CoachReport c = Coach.Report(p);
        True(c.Weakest == Skill.Reaction && c.NextScenarioId == "react_simple", "weakest {0}, next {1}", c.Weakest, c.NextScenarioId);
        True(c.TopFindings.Exists(delegate(Finding x) { return x.Id == "crosshair_height"; }) && c.TopFindings.Exists(delegate(Finding x) { return x.Id == "slow_reaction"; }), "top findings");
        Note("{0} | {1}", c.Headline, c.Why);
        Routine w = Training.WarmupFor(p);
        True(w.Steps[w.Steps.Count - 1].ScenarioId == "reflex", "warm-up for reaction");
    }

    static void TacticalPlan()
    {
        Routine r = Training.TacticalWarmup;
        True(r.TotalSeconds >= 270 && r.TotalSeconds <= 330 && Scenarios.Get(r.Steps[0].ScenarioId).IsWarmup, "{0} s", r.TotalSeconds);
        True(!r.Steps[r.Steps.Count - 1].Options.Style.ChangesDifficulty, "ends at normal pace");
        TrainingProgram v = null;
        foreach (TrainingProgram t in Training.Programs) if (t.Id == "valorant") v = t;
        HashSet<string> ids = new HashSet<string>();
        foreach (ProgramDay d in v.Days) foreach (RoutineStep s in d.Steps) ids.Add(s.ScenarioId);
        foreach (ScenarioInfo i in Scenarios.All) if (i.Group == "Tactical") True(ids.Contains(i.Id), "{0} is not in the programme", i.Id);

        Profile p = new Profile();
        DateTime now = new DateTime(2026, 12, 24, 18, 0, 0, DateTimeKind.Local);
        p.ProgramId = "valorant"; p.ProgramStartedUtc = now.AddDays(-1).ToUniversalTime();
        DailyPlan plan = Training.Today(p, now);
        True(plan.Warmup.Id == "warmup_tactical" && plan.Day.Kind == GoalKind.Won, "today");
        Note(plan.Day.Goal);
        RunSummary run = At(Past("range_easy", 0, 0), now); run.Duration = 31; run.Won = 23; run.Rounds = 29; p.History.Add(run);
        True(Training.Today(p, now).StepsDone == 0, "one round short");
        run.Rounds = 30;
        True(Training.Today(p, now).StepsDone == 1 && !Training.Today(p, now).GoalReached, "done, goal open");
        run.Won = 24;
        True(Training.Today(p, now).GoalReached, "goal");
    }

    static void ModeFiles()
    {
        string dir = Folder("modes");
        try
        {
            Store s = new Store(dir);
            foreach (string id in new string[] { "react_simple", "react_gonogo", "react_choice", "react_peek", "range_hard", "duel", "angle_hold", "site_clear", "one_tap" })
            {
                SimPlayer p = new SimPlayer(1); p.FalseStart = 0.2; p.WrongShot = 0.3;
                RunRecord r = p.Play(New(id, 30, 1));
                s.SaveRun(r);
                RunRecord q = s.LoadRun(r.Id);
                True(q != null, "{0}: {1}", id, string.Join("; ", s.LoadWarnings.ToArray()));
                Same(r, q, id);
                RunAnalysis a = Analyzer.Analyze(r), b = Analyzer.Analyze(q);
                True(a.Score == b.Score && a.PlacementDeg == b.PlacementDeg && (a.Rounds == null ? b.Rounds == null : a.Rounds.FalseStarts == b.Rounds.FalseStarts), "same analysis");
            }
            Profile f = s.CreateProfile("Kim");
            RunRecord d = new SimPlayer(2).Play(New("duel", 60, 2));
            RunSummary sum = Analyzer.Summarize(d, Analyzer.Analyze(d));
            f.History.Add(sum);
            s.SaveProfile(f);
            RunSummary g = s.LoadProfiles()[0].History[0];
            True(g.Rounds == 20 && g.Won == sum.Won && g.AverageMs == sum.AverageMs && g.PlacementHeightDeg == sum.PlacementHeightDeg, "summary fields");

            File.WriteAllBytes(Path.Combine(dir, "runs", "roldpeek.run"), Convert.FromBase64String(OldRun2));
            RunRecord old = s.LoadRun("roldpeek");
            True(old != null, "version 2: {0}", string.Join("; ", s.LoadWarnings.ToArray()));
            True(old.Samples.Count == OldSamples2 && old.Targets.Count == OldTargets2 && old.Occluders.Count == 2 && old.Rounds == 0, "version 2 lost something");
            foreach (TargetTrack t in old.Targets) True(t.Kind == TargetState.Normal && t.GoT == t.SpawnT && t.VisibleT > t.SpawnT, "old target");
            Near(Analyzer.Analyze(old).Score, OldScore2, 0, "old score");
        }
        finally { Directory.Delete(dir, true); }
    }
}
