// Tests for "Peek reaction": enemies with head and body that swing out from behind two walls.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectPeeks(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "peeks: the visible moment is exact", PeekVisible);
        Add(l, "peeks: head, body and wall", PeekShots);
        Add(l, "peeks: fair, mixed and without rhythm", PeekMix);
        Add(l, "peeks: finds the true times", PeekTruth);
        Add(l, "peeks: a moving hand is no reaction", PeekPreMove);
        Add(l, "peeks: too soon, missed and too late", PeekEnds);
        Add(l, "peeks: left against right", PeekSides);
        Add(l, "peeks: findings and suggestions", PeekFindings);
        Add(l, "peeks: adaptive", PeekAdaptive);
        Add(l, "peeks: run files, new and old", PeekFiles);
        Add(l, "shooting back: when, how late, and what it costs", ShotBack);
        Add(l, "shooting back: can be turned off, then not ranked", ShotBackOff);
    }

    static RunRecord Idle(int seed, RunOptions o)
    {
        IScenarioRun run = Scenarios.Create("react_peek", 60, seed, GameId.Valorant, o);
        run.Advance(run.Duration);
        True(run.Finished && run.RoundsDone == 15, "{0} rounds without a player", run.RoundsDone);
        return run.Finish();
    }

    /// <summary>Is anything of it to be seen this far beside the edge at that moment? Asks the hit test for every height.</summary>
    static bool PastEdge(RunRecord r, TargetTrack t, double at, double beside)
    {
        float x, y;
        t.PositionAt(at, out x, out y);
        double aim = t.Points[0].Yaw < 0 ? r.Occluders[0].YawRight + beside : r.Occluders[1].YawLeft - beside;
        for (double p = -12.5; p < y + 2 * t.RadiusDeg; p += 0.01)
            if (!Hit.Covered(r.Occluders, aim, p) && (Hit.Contains(t.Shape, x, y, t.RadiusDeg, aim, p) || Hit.OnBody(x, y, t.RadiusDeg, aim, p))) return true;
        return false;
    }

    static void PeekVisible()
    {
        int n = 0;
        foreach (TargetShape shape in Shapes)
            foreach (double size in new double[] { 0.4, 1, 2.5 })
                foreach (double speed in new double[] { 0.4, 1, 2.5 })
                    for (int seed = 0; seed < 4; seed++)
                    {
                        RunOptions o = Look(shape);
                        o.Style.SizeScale = size; o.Style.SpeedScale = speed; o.HoldFire = true;     // or they leave earlier
                        RunRecord r = Idle(seed, o);
                        True(r.Occluders.Count == 2 && r.Targets.Count == 15, "two walls, 15 enemies");
                        foreach (TargetTrack t in r.Targets)
                        {
                            n++;
                            True(t.Body && t.Shape == shape && t.GoT == t.VisibleT && t.VisibleT > t.SpawnT + 0.7, "target {0}", t.Id);
                            foreach (double before in new double[] { 0.0003, 0.02, 0.5 })
                                True(!PastEdge(r, t, t.VisibleT - before, 0.0003), "{0} x{1}: seen {2} s too soon", shape, size, before);
                            True(PastEdge(r, t, t.VisibleT + 0.0005, 0.0003), "{0} x{1}, speed {2}: not there yet", shape, size, speed);
                            True(PastEdge(r, t, t.EndT - 0.0005, 0.0003), "gone too soon");
                            True(!PastEdge(r, t, t.EndT, 0.0003), "ends while it can still be seen");
                        }
                    }
        Note("{0} peeks: nothing to see 0.3 ms before the recorded moment, something 0.5 ms after it", n);
    }

    static void PeekShots()
    {
        LiveTarget[] live = new LiveTarget[1];
        Occluder[] w = new Occluder[2];
        foreach (TargetShape shape in Shapes)
        {
            int head = 0, body = 0, wall = 0, gap = 0;
            for (int seed = 0; seed < 3; seed++)
            {
                IScenarioRun run = Scenarios.Create("react_peek", 60, seed, GameId.Valorant, Look(shape));
                run.GetOccluders(w);
                int done = -1;
                for (double t = 0.001; !run.Finished; t += 0.001)
                {
                    run.Advance(t);
                    if (run.GetTargets(live) == 0 || live[0].State != TargetState.Normal || done == run.RoundsDone) continue;
                    LiveTarget g = live[0];
                    double r = g.RadiusDeg;
                    bool left = g.Yaw < 0;
                    double edge = left ? w[0].YawRight : w[1].YawLeft, side = left ? 1 : -1, outside = (g.Yaw - edge) * side;
                    if (outside < 0.2 * r || outside > 0.6 * r) continue;      // about half out
                    done = run.RoundsDone;
                    t += 0.11;      // not a guess any more; the enemy moves on
                    run.Advance(t);
                    if (run.GetTargets(live) == 0) continue;
                    g = live[0]; outside = (g.Yaw - edge) * side;
                    if (outside < 1.9 * r)
                    {
                        // On the body, but this part of it is still behind the wall
                        float x = (float)(edge - side * 0.02);
                        True(Hit.OnBody(g.Yaw, g.Pitch, r, x, g.Pitch - 2 * r) && !run.OnClick(t, x, (float)(g.Pitch - 2 * r)), "{0}: through the wall", shape);
                        wall++;
                    }
                    True(!run.OnClick(t, (float)(g.Yaw + side * 1.6 * r), (float)(g.Pitch + 0.2 * r)), "above the shoulder");
                    gap++;
                    bool high = run.RoundsDone % 2 == 0;
                    True(run.OnClick(t, g.Yaw, (float)(g.Pitch - (high ? 0 : 6 * r))), "{0}: head or legs", shape);
                    True(run.LastEnd == TryEnd.Hit && run.LastMs > 100, "ended with the hit");
                    if (high) head++; else body++;
                }
                RunRecord rec = run.Finish();
                int heads = 0;
                foreach (ClickEvent c in rec.Clicks) if (c.Head) { heads++; True(c.Hit, "a miss on the head"); }
                RunAnalysis a = Analyzer.Analyze(rec);
                True(a.Rounds.Heads == heads && a.Rounds.Heads + a.Peeks.FindAll(delegate(PeekResult k) { return k.End == TryEnd.Hit && !k.Head; }).Count == a.Rounds.Hit, "heads add up");
            }
            Note("{0}: {1} on the head, {2} on the legs, {3} into the wall, {4} above the shoulder", shape, head, body, wall, gap);
            True(head > 10 && body > 10 && wall > 5, "enough of each");
        }
        // The board by hand: radius 1 degree, at head height
        double h = Math.Tan(Math.PI / 180), foot = -1.7 / 8 / h;
        Func<double, double, bool> on = delegate(double x, double y) { return Hit.OnBody(0, 0, 1, Math.Atan(x * h) * 180 / Math.PI, Math.Atan(y * h * Math.Cos(Math.Atan(x * h))) * 180 / Math.PI); };
        foreach (double r in new double[] { 0.3, 1, 2 })
            foreach (double p in new double[] { -0.4, 0, 0.4 })
                True(Hit.OnBody(20, p, r, 20, -11.95) && !Hit.OnBody(20, p, r, 20, -12.05), "stands on the floor");
        True(on(0, -0.9) && !on(0, -0.8) && on(1.85, -1.7) && !on(1.95, -1.7) && !on(1.6, -1) && on(1.1, -1) && on(0, foot + 0.1) && !on(0, foot - 0.1) && on(1.1, foot + 0.1) && !on(1.3, foot + 0.1), "outline of the body");
    }

    static void PeekMix()
    {
        double low = 9, high = 0, shortest = 9, corr = 0;
        int n = 0, sameSide = 0, pairs = 0, leftFirst = 0;
        List<double> waits = new List<double>();
        for (int seed = 0; seed < 60; seed++)
        {
            RunOptions calm = new RunOptions(); calm.HoldFire = true;
            RunRecord r = Idle(seed, calm);
            int left = 0, tight = 0, wide = 0, shoulder = 0;
            double last = 0;
            for (int i = 0; i < 15; i++)
            {
                TargetTrack t = r.Targets[i];
                bool l = t.Points[0].Yaw < 0;
                if (l) left++;
                if (i == 0 && l) leftFirst++;
                if (i > 0) { pairs++; if (l == r.Targets[i - 1].Points[0].Yaw < 0) sameSide++; }
                double far = 0, edge = l ? r.Occluders[0].YawRight : r.Occluders[1].YawLeft;
                foreach (TargetPoint p in t.Points) far = Math.Max(far, Math.Abs(p.Yaw - edge) * ((p.Yaw > edge) == l ? 1 : -1));
                if (far < 1) shoulder++; else if (far < 2.5) tight++; else wide++;
                True(far > 0.2, "the head comes out too");
                double wait = t.VisibleT - t.SpawnT;
                low = Math.Min(low, wait); high = Math.Max(high, wait); waits.Add(wait);
                if (i > 0) corr += (wait - 2.2) * (last - 2.2);
                last = wait; n++;
                shortest = Math.Min(shortest, t.EndT - t.VisibleT);
            }
            True((left == 7 || left == 8) && tight == 6 && wide == 6 && shoulder == 3, "{0} left, {1} tight, {2} wide, {3} shoulder", left, tight, wide, shoulder);
        }
        corr /= n * Spread(waits.ToArray()) * Spread(waits.ToArray());
        Note("waits {0:0.00} to {1:0.00} s, one says nothing about the next ({2:0.00}); same side again {3:0.00}; never visible for less than {4:0.00} s", low, high, corr, (double)sameSide / pairs, shortest);
        True(low < 0.95 && high > 3.5 && high < 3.8, "range"); Near(corr, 0, 0.1, "rhythm");
        Near((double)sameSide / pairs, 7 / 15.0, 0.06, "sides cannot be guessed"); True(leftFirst > 18 && leftFirst < 42, "first side");
        True(shortest > 0.75, "too short to be fair");

        // Somebody in the middle hits nearly all of them, also the shoulder peeks.
        int hit = 0;
        for (int seed = 0; seed < 20; seed++)
        {
            SimPlayer p = new SimPlayer(seed);
            p.ReactionMs = 270; p.Slow = 1.3; p.Over = 0.2; p.Under = 0.2; p.BodyShare = 0.5;
            hit += Analyzer.Analyze(p.Play(New("react_peek", 60, seed))).Rounds.Hit;
        }
        Note("an average player hits {0:0.0} of 15", hit / 20.0);
        True(hit >= 13 * 20, "only {0} of 300", hit);
    }

    /// <summary>Degrees between the aim at two moments.</summary>
    static double Moved(RunRecord r, double from, double to)
    {
        AimSample a = r.Samples[0], b = a;
        foreach (AimSample s in r.Samples) { if (s.T <= from) a = s; if (s.T <= to) b = s; }
        return Math.Sqrt((b.Yaw - a.Yaw) * (b.Yaw - a.Yaw) + (b.Pitch - a.Pitch) * (b.Pitch - a.Pitch));
    }

    static void PeekTruth()
    {
        foreach (TargetShape shape in Shapes)
            foreach (double hz in new double[] { 125, 1000, 8000 })
            {
                double off = 0, worst = 0;
                int n = 0, missing = 0, tiny = 0;
                for (int seed = 0; seed < 6; seed++)
                {
                    SimPlayer p = new SimPlayer(seed);
                    p.PollHz = hz; p.BodyShare = 0.4; p.ReactionMs = 200 + 20 * seed; p.ReactionSpread = 30;
                    p.Script = new List<double[]>();
                    RunRecord r = p.Play(Scenarios.Create("react_peek", 60, seed, GameId.Valorant, Look(shape)));
                    RunAnalysis a = Analyzer.Analyze(r);
                    Dictionary<int, double> move = new Dictionary<int, double>();
                    // An enemy can walk into the crosshair. A hand that then moves by less than half a degree is slower than
                    // the drift of a resting one, so that movement cannot be seen.
                    foreach (SimTruth t in p.Truth) if (Moved(r, t.MoveT, t.MoveT + 0.12) >= 0.5) move[t.TargetId] = t.MoveT; else tiny++;
                    List<double> times = new List<double>();
                    foreach (PeekResult k in a.Peeks)
                    {
                        TargetTrack t = r.Targets[k.TargetId];
                        if (k.End == TryEnd.Hit)
                        {
                            // The hit is the last click the player sent before the next enemy.
                            double sent = 0;
                            foreach (double[] s in p.Script) if (s[0] == 2 && s[1] > t.VisibleT && s[1] <= t.EndT + 1e-6) sent = s[1];
                            Near(k.HitMs, 1000 * (sent - t.VisibleT), 0.01, "time to hit");
                            times.Add(1000 * (sent - t.VisibleT));
                        }
                        double m;
                        if (!move.TryGetValue(k.TargetId, out m)) continue;
                        if (k.ReactionMs == 0) { missing++; continue; }
                        double d = k.ReactionMs - 1000 * (m - t.VisibleT);
                        off += d; worst = Math.Max(worst, Math.Abs(d)); n++;
                    }
                    times.Sort();
                    int c = times.Count;
                    Near(a.Rounds.MedianMs, (times[(c - 1) / 2] + times[c / 2]) / 2, 0.01, "median"); Near(a.Rounds.BestMs, times[0], 0.01, "best");
                    Near(a.Rounds.SpreadMs, Spread(times.ToArray()), 0.01, "spread");
                    Near(a.Score, 1000 - a.Rounds.MedianMs - 25 * (15 - c), 0.06, "score");
                    True(a.Flicks.Count == 0 && a.Peeks.Count == 15 && a.MedianReactionMs == a.Rounds.ReactionMs && a.MedianTotalMs == a.Rounds.MedianMs, "result");
                }
                Note("{0} at {1} Hz: reaction off by {2:0.0} ms on average, {3:0} at most, {4} measured, {5} not, {6} too small to see", shape, hz, off / n, worst, n, missing, tiny);
                // A slow start of one or two degrees takes some 8 ms reports before it can be told from rest.
                Near(off / n, 0, 4, "reaction"); True(tiny <= 8, "{0} tiny movements", tiny); True(worst < (hz < 500 ? 40 : 20) && missing <= 2 && n > 80, "worst {0}, missing {1}", worst, missing);
            }
    }

    /// <summary>
    /// Moves by a given plan around every peek: {start, end, degrees} in seconds after the first visible part, towards the enemy,
    /// and shoots once, wherever that is. Returns the analysis.
    /// </summary>
    static RunAnalysis Moves(int seed, double click, params double[][] plan)
    {
        LiveTarget[] live = new LiveTarget[1];
        RunRecord when = Idle(seed, new RunOptions());      // the same seed always peeks at the same time, relative to the last end
        IScenarioRun run = New("react_peek", 60, seed);
        double yaw = 0, from = 0;
        int round = -1, shot = -1;
        double seen = 0, side = 1, back = -1;
        for (int k = 1; !run.Finished; k++)
        {
            double t = k * 0.001;
            run.Advance(t);
            if (run.Finished) break;
            if (run.GetTargets(live) == 0)
            {
                // Between two peeks the hand goes back to the middle.
                if (back < 0) { back = t; from = yaw; }
                double u = Math.Min(1, (t - back) / 0.4);
                yaw = from * (1 - u * u * u * (10 - 15 * u + 6 * u * u));
                run.OnMouse(t, (float)yaw, 0);
                continue;
            }
            back = -1;
            if (run.RoundsDone != round)
            {
                round = run.RoundsDone; from = yaw;
                TargetTrack w = when.Targets[round];
                seen = t + w.VisibleT - w.SpawnT; side = w.Points[0].Yaw < 0 ? -1 : 1;
            }
            double x = from;
            foreach (double[] m in plan)
            {
                double u = Math.Max(0, Math.Min(1, (t - seen - m[0]) / (m[1] - m[0])));
                x += side * m[2] * u * u * u * (10 - 15 * u + 6 * u * u);
            }
            if (x != yaw) { yaw = x; run.OnMouse(t, (float)yaw, 0); }
            if (t >= seen + click && shot != round) { shot = round; run.OnClick(t, (float)yaw, 0); }
        }
        return Analyzer.Analyze(run.Finish());
    }

    static void PeekPreMove()
    {
        // At rest until 220 ms after the first glimpse
        RunAnalysis a = Moves(1, 0.45, new double[] { 0.22, 0.36, 4 });
        Near(a.Rounds.ReactionMs, 225, 12, "normal"); True(a.Rounds.ReactionCount >= 13, "{0} measured", a.Rounds.ReactionCount);
        // Already moving when it shows, stops, then answers: only the second movement counts.
        a = Moves(1, 0.5, new double[] { -0.05, 0.09, 1.5 }, new double[] { 0.26, 0.40, 3 });
        Near(a.Rounds.ReactionMs, 265, 12, "movement before it showed");
        // Starts 40 ms after it shows, which nobody can do on purpose, and stops again
        a = Moves(1, 0.5, new double[] { 0.04, 0.16, 1.5 }, new double[] { 0.28, 0.42, 3 });
        Near(a.Rounds.ReactionMs, 285, 12, "a lucky movement");
        // The two run into each other
        a = Moves(1, 0.5, new double[] { -0.06, 0.2, 3 }, new double[] { 0.19, 0.4, 3 });
        True(a.Rounds.ReactionMs == 0 || Math.Abs(a.Rounds.ReactionMs - 205) < 30, "run together: {0}", a.Rounds.ReactionMs);
        // One long sweep right through: honest answer is none
        a = Moves(1, 0.4, new double[] { -0.3, 0.8, 9 });
        True(a.Rounds.ReactionMs == 0 && a.Rounds.ReactionCount == 0, "sweeping gives {0} ms", a.Rounds.ReactionMs);
        // Never moves: the click is the answer.
        a = Moves(1, 0.3);
        Near(a.Rounds.ReactionMs, 300, 1.1, "click only");
    }

    static void PeekEnds()
    {
        LiveTarget[] live = new LiveTarget[1];
        RunOptions calm = new RunOptions(); calm.HoldFire = true;
        IScenarioRun run = Scenarios.Create("react_peek", 60, 4, GameId.Valorant, calm);
        int stage = -1;
        double seen = 0;
        TryEnd[] want = { TryEnd.TooSoon, TryEnd.TooSoon, TryEnd.Missed, TryEnd.TooLate, TryEnd.Hit };
        int ended = 0;
        for (int k = 1; !run.Finished; k++)
        {
            double t = k * 0.001;
            run.Advance(t);
            if (run.RoundsDone > ended)
            {
                True(run.LastEnd == want[ended % 5], "round {0}: {1}", ended, run.LastEnd);
                True(run.LastMs > 0 == (run.LastEnd == TryEnd.Hit), "time only for hits");
                ended = run.RoundsDone;
            }
            if (run.GetTargets(live) == 0) { True(!run.OnClick(t, 0, 0) && run.RoundsDone == ended, "a click between two peeks costs nothing"); continue; }
            int what = run.RoundsDone % 5;
            if (live[0].State == TargetState.Waiting) { seen = 0; stage = -1; if (what == 0) run.OnClick(t, live[0].Yaw, live[0].Pitch); continue; }
            if (seen == 0) seen = t;
            if (stage == run.RoundsDone) continue;
            if (what == 1 && t > seen + 0.05) run.OnClick(t, live[0].Yaw, live[0].Pitch);
            if (what == 2 && t > seen + 0.3) { True(!run.OnClick(t, live[0].Yaw + 8, 3), "beside"); stage = run.RoundsDone; }
            if (what == 4 && t > seen + 0.35) True(run.OnClick(t, live[0].Yaw, live[0].Pitch), "hit");
        }
        double score = run.LiveScore;
        RunAnalysis a = Analyzer.Analyze(run.Finish());
        True(a.Rounds.FalseStarts == 6 && a.Rounds.Missed == 3 && a.Rounds.TooLate == 6 && a.Rounds.Hit == 3 && a.Rounds.Won == 3, "counts");
        for (int i = 0; i < 15; i++) True(a.Peeks[i].End == want[i % 5], "peek {0}: {1}", i, a.Peeks[i].End);
        True(a.Score == 0 && score == 0 && a.SkillScore == 0, "three hits are no median");

        int found = 0;
        for (int seed = 0; seed < 20; seed++)
        {
            SimPlayer p = new SimPlayer(seed);
            p.FalseStart = 0.3;
            a = Analyzer.Analyze(p.Play(New("react_peek", 60, seed)));
            found += a.Rounds.FalseStarts;
        }
        Note("a player who jumps the gun in 30 % of peeks: {0} of 300 found", found);
        Near(found / 300.0, 0.3, 0.06, "rate");
        run = New("react_peek", 60, 1);
        for (int k = 1; !run.Finished; k++) if (k % 60 == 0) run.OnClick(k * 0.001, 0, 0); else run.Advance(k * 0.001);
        True(Analyzer.Analyze(run.Finish()).Score == 0, "clicking all the time scores nothing");
        // The score counts from the first hit on
        run = New("react_peek", 60, 1);
        seen = 0;
        for (int k = 1; run.RoundsDone == 0; k++)
        {
            run.Advance(k * 0.001);
            if (run.GetTargets(live) == 0 || live[0].State == TargetState.Waiting) continue;
            if (seen == 0) seen = k * 0.001;
            if (k * 0.001 > seen + 0.4) run.OnClick(k * 0.001, live[0].Yaw, live[0].Pitch);
        }
        Near(run.LiveScore, 1000 - run.LastMs, 0.06, "score after one hit");
        run = New("react_peek", 60, 1);
        run.Advance(5);
        a = Analyzer.Analyze(run.Finish());
        True(a.Rounds.Played <= 2 && a.Peeks.Count == a.Rounds.Played, "left early");
    }

    static void PeekSides()
    {
        int named = 0, wrong = 0;
        const int runs = 200;
        for (int seed = 0; seed < runs; seed++)
        {
            if (Analyzer.Analyze(new SimPlayer(seed).Play(New("react_peek", 60, seed))).Rounds.LeftMs > 0) wrong++;
            SimPlayer p = new SimPlayer(seed);
            p.SlowLeftMs = 160;
            RunAnalysis a = Analyzer.Analyze(p.Play(New("react_peek", 60, seed)));
            if (a.Rounds.LeftMs > a.Rounds.RightMs) named++;
            True(!(a.Rounds.RightMs > a.Rounds.LeftMs), "the wrong side");
            True(Found(a, "one_side") == a.Rounds.LeftMs > 0, "finding");
        }
        Note("same on both sides: a difference is claimed in {0} of {1} runs; 160 ms slower on the left: found in {2}", wrong, runs, named);
        True(wrong <= 0.03 * runs, "{0} claims without a reason", wrong); True(named >= 0.7 * runs, "found only {0}", named);
    }

    static void PeekFindings()
    {
        Profile q = new Profile();
        Func<SimPlayer, RunAnalysis> play = delegate(SimPlayer s) { return Analyzer.Analyze(s.Play(New("react_peek", 60, 3))); };
        Action<RunAnalysis, string, string> says = delegate(RunAnalysis a, string id, string drill)
        {
            Finding f = a.Findings.Find(delegate(Finding x) { return x.Id == id; });
            True(f != null, "{0} is missing", id);
            Note(f.Detail);
            True(Coach.AfterRound(q, a).Exists(delegate(Suggestion x) { return x.FindingId == id && x.ScenarioId == drill; }), "{0} leads to {1}", id, drill);
        };
        SimPlayer p = new SimPlayer(1); p.HeightError = -3;
        RunAnalysis r = play(p);
        True(r.PlacementCount == 15 && Math.Abs(r.PlacementUpDeg + 3) < 0.3, "crosshair height {0}", r.PlacementUpDeg);
        says(r, "crosshair_height", "angle_hold");
        p = new SimPlayer(1); p.ReactionMs = 390; says(play(p), "slow_reaction", "react_simple");
        p = new SimPlayer(1); p.FalseStart = 0.4; says(play(p), "false_start", "react_simple");

        // Shoots beside them every time, or never
        foreach (bool shoots in new bool[] { true, false })
        {
            LiveTarget[] live = new LiveTarget[1];
            IScenarioRun run = New("react_peek", 60, 2);
            int shot = -1;
            double seen = 0;
            for (int k = 1; !run.Finished; k++)
            {
                run.Advance(k * 0.001);
                if (run.GetTargets(live) == 0 || live[0].State == TargetState.Waiting) { seen = 0; continue; }
                if (seen == 0) seen = k * 0.001;
                if (k * 0.001 < seen + 0.4 || shot == run.RoundsDone) continue;
                shot = run.RoundsDone;
                if (shot % 2 == 0) run.OnClick(k * 0.001, live[0].Yaw, live[0].Pitch);
                else if (shoots) run.OnClick(k * 0.001, live[0].Yaw + 7, 2);
            }
            says(Analyzer.Analyze(run.Finish()), shoots ? "peek_missed" : "peek_late", shoots ? "one_tap" : "react_simple");
        }
        // Good all round: strengths only, and the next step is the same drill, harder
        p = new SimPlayer(1); p.ReactionMs = 185; p.ReactionSpread = 10; p.Over = p.Under = p.Off = 0;
        r = play(p);
        True(Found(r, "fast_reaction") && Found(r, "heads") && Found(r, "none_away") && Found(r, "level_crosshair") && r.Findings.TrueForAll(delegate(Finding x) { return x.IsStrength; }), "strengths");
        Note("good player: {0:0} ms to hit, reaction {1:0} ms, score {2:0}, skill {3:0}", r.Rounds.MedianMs, r.Rounds.ReactionMs, r.Score, r.SkillScore);
        Suggestion next = Coach.AfterRound(q, r)[0];
        True(next.ScenarioId == "react_peek" && next.Options.Adaptive, "next: {0}", next.Title);
        // The coach sees it in the long run as well.
        for (int d = 1; d < 5; d++) { RunSummary s = Past("react_peek", d, 30); s.MedianReactionMs = 380; s.MedianMs = s.MedianTotalMs = 700; q.History.Add(s); }
        True(Coach.Report(q).TopFindings.Exists(delegate(Finding x) { return x.Id == "slow_reaction"; }), "coach");
    }

    static void PeekAdaptive()
    {
        foreach (bool strong in new bool[] { true, false })
        {
            double end = 0;
            for (int seed = 0; seed < 6; seed++)
            {
                RunOptions o = new RunOptions(); o.Adaptive = true; o.StartDifficulty = 1;
                SimPlayer p = new SimPlayer(seed);
                if (strong) p.Over = p.Under = p.Off = 0.02; else { p.ReactionMs = 420; p.Slow = 3; p.EarlyClick = 1; p.Over = 0.5; }
                RunRecord r = p.Play(Scenarios.Create("react_peek", 60, seed, GameId.Valorant, o));
                True(r.Adaptive && r.Rounds == 15 && !Scenarios.IsRanked(r), "adaptive runs are not ranked");
                float first = r.Targets[0].RadiusDeg, last = r.Targets[14].RadiusDeg;
                True(strong ? last < first : last > first, "size {0} to {1}", first, last);
                end += r.EndDifficulty / 6;
            }
            Note("{0} player ends at {1:0.00}", strong ? "strong" : "weak", end);
            True(strong ? end > 1.4 : end < 0.8, "difficulty {0}", end);
        }
        // The easiest and slowest there is still ends, and every enemy still hides completely.
        foreach (double d in new double[] { 0.2, 10 })
            foreach (double speed in new double[] { 0.4, 2.5 })
            {
                RunOptions o = new RunOptions(); o.Adaptive = true; o.StartDifficulty = d;
                o.Style.SizeScale = d < 1 ? 2.5 : 0.4; o.Style.SpeedScale = speed;
                RunRecord r = Idle(1, o);
                foreach (TargetTrack t in r.Targets)
                {
                    True(!PastEdge(r, t, t.VisibleT - 0.0005, 0.0003), "seen too soon");
                    float x, y;
                    t.PositionAt(t.SpawnT, out x, out y);
                    double reach = Hit.BodyReach(y, t.RadiusDeg);
                    Occluder w = r.Occluders[x < 0 ? 0 : 1];
                    True(x - reach > w.YawLeft && x + reach < w.YawRight && -12.1 > w.PitchBottom && y + 2 * t.RadiusDeg < w.PitchTop, "sticks out behind the wall");
                }
            }
    }

    static void PeekFiles()
    {
        string dir = Folder("peeks");
        try
        {
            Store s = new Store(dir);
            SimPlayer p = new SimPlayer(5); p.BodyShare = 0.5; p.FalseStart = 0.1;
            RunRecord r = p.Play(New("react_peek", 60, 5));
            s.SaveRun(r);
            RunRecord q = s.LoadRun(r.Id);
            Same(r, q, "peeks");
            RunAnalysis a = Analyzer.Analyze(r), b = Analyzer.Analyze(q);
            True(a.Rounds.Heads > 2 && a.Rounds.Heads < a.Rounds.Hit && a.Rounds.Heads == b.Rounds.Heads && a.Rounds.ReactionMs == b.Rounds.ReactionMs && q.Targets[3].Body, "same analysis");
            Profile f = s.CreateProfile("Kim");
            f.History.Add(Analyzer.Summarize(r, a));
            s.SaveProfile(f);
            True(new Store(dir).LoadProfiles()[0].History[0].Heads == a.Rounds.Heads, "heads in the summary");

            File.WriteAllBytes(Path.Combine(dir, "runs", "roldhold.run"), Convert.FromBase64String(OldRun3));
            RunRecord old = s.LoadRun("roldhold");
            True(old != null, "version 3: {0}", string.Join("; ", s.LoadWarnings.ToArray()));
            True(old.Samples.Count == OldSamples3 && old.Targets.Count == OldTargets3 && old.Rounds == 20 && old.Occluders.Count == 1, "version 3 lost something");
            True(old.Targets.TrueForAll(delegate(TargetTrack t) { return !t.Body; }) && old.Clicks.TrueForAll(delegate(ClickEvent c) { return !c.Head; }), "no bodies then");
            Near(Analyzer.Analyze(old).Score, OldScore3, 0, "old score");
            s.SaveRun(old);
            Same(old, s.LoadRun("roldhold"), "old run saved again");
        }
        finally { Directory.Delete(dir, true); }
    }

    static void ShotBack()
    {
        // The fourth version of the run file still loads, with the same score.
        string dir = Folder("shots");
        try
        {
            Store s = new Store(dir);
            Directory.CreateDirectory(Path.Combine(dir, "runs"));
            File.WriteAllBytes(Path.Combine(dir, "runs", "roldpeek.run"), Convert.FromBase64String(OldRun4));
            RunRecord old = s.LoadRun("roldpeek");
            True(old != null, "version 4: {0}", string.Join("; ", s.LoadWarnings.ToArray()));
            True(old.Samples.Count == OldSamples4 && old.Targets.Count == OldTargets4 && !old.HoldFire && Scenarios.IsRanked(old), "version 4 lost something");
            True(old.Targets.TrueForAll(delegate(TargetTrack t) { return t.ShotT == 0; }), "nobody shot back then");
            Near(Analyzer.Analyze(old).Score, OldScore4, 0, "old score");

            // A player who shoots a chosen time after the first glimpse: right on time, a bit late, or never.
            int shot = 0, away = 0, hits = 0;
            double first = 9, last = 0, worst = 0;
            foreach (double wait in new double[] { 0.7, 1.4, 9 })
                for (int seed = 0; seed < 6; seed++)
                {
                    LiveTarget[] live = new LiveTarget[1];
                    IScenarioRun run = New("react_peek", 60, seed);
                    double seen = 0, clicked = 0, told = -1;
                    List<double> late = new List<double>();
                    for (int k = 1; !run.Finished; k++)
                    {
                        double t = k * 0.001;
                        int before = run.RoundsDone;
                        run.Advance(t);
                        if (run.ShotAt != told) { told = run.ShotAt; True(Math.Abs(told - t) <= 0.0011 && seen > 0, "told at once"); first = Math.Min(first, told - seen); last = Math.Max(last, told - seen); }
                        if (run.GetTargets(live) == 0 || live[0].State == TargetState.Waiting) { seen = 0; continue; }
                        if (seen == 0) { seen = t; clicked = 0; }
                        bool dead = told > seen;
                        if ((clicked > 0 && !dead) || t < seen + wait) continue;
                        clicked = t;
                        bool hit = run.OnClick(t, live[0].Yaw, live[0].Pitch);
                        True(!hit || !dead, "a hit after being shot");
                        if (!dead || run.RoundsDone == before) continue;       // the head can be behind the wall again
                        True(run.LastEnd == TryEnd.Shot && run.RoundsDone == before + 1, "over with the shot: {0}", run.LastEnd);
                        worst = Math.Max(worst, Math.Abs(run.LastLateMs - 1000 * (t - told)));
                        late.Add(1000 * (t - told));
                    }
                    double score = run.LiveScore;
                    RunRecord r = run.Finish();
                    RunAnalysis a = Analyzer.Analyze(r);
                    Near(a.Score, score, 0, "live score");
                    True(a.Peeks.Count == 15 && a.Peeks.FindAll(delegate(PeekResult p) { return p.End == TryEnd.Shot; }).Count == a.Rounds.ShotFirst, "every round counted");
                    int early = r.Clicks.FindAll(delegate(ClickEvent c) { return !c.Late; }).Count;
                    True(a.Shots == early && a.Hits == a.Rounds.Hit, "late shots are no misses");
                    late.Sort();
                    if (late.Count > 0) Near(a.Rounds.LateMs, (late[(late.Count - 1) / 2] + late[late.Count / 2]) / 2, 0.2, "how late"); else True(a.Rounds.LateMs == 0, "never shot");
                    if (wait > 1) True(Found(a, "peek_late"), "says so");
                    if (wait > 1 && seed == 0) Note(a.Findings.Find(delegate(Finding f) { return f.Id == "peek_late"; }).Detail);
                    shot += a.Rounds.ShotFirst; hits += a.Rounds.Hit; away += a.Rounds.TooLate - a.Rounds.ShotFirst;
                    s.SaveRun(Named(r, "rshot" + seed));
                    Same(r, s.LoadRun(r.Id), "saved");
                }
            Note("they shoot {0:0.00} to {1:0.00} s after the first glimpse; {2} hits, {3} times shot, {4} got away; lateness off by {5:0.000} ms at most", first, last, hits, shot, away, worst);
            True(first > 0.95 && last < 1.35 && shot > 100 && worst < 0.01, "times");
        }
        finally { Directory.Delete(dir, true); }

        // The better the player, the sooner they shoot.
        double[] time = new double[2];
        foreach (double d in new double[] { 0.3, 3 })
        {
            RunOptions o = new RunOptions(); o.Adaptive = true; o.StartDifficulty = d;
            IScenarioRun run = Scenarios.Create("react_peek", 60, 2, GameId.Valorant, o);
            for (int k = 1; run.ShotAt < 0; k++) run.Advance(k * 0.001);
            RunRecord r = run.Finish();
            TargetTrack t = r.Targets.Find(delegate(TargetTrack x) { return x.ShotT > 0; });
            time[d > 1 ? 1 : 0] = t.ShotT - t.VisibleT;
        }
        Note("difficulty 0.3: {0:0.00} s, difficulty 3: {1:0.00} s", time[0], time[1]);
        True(time[0] > 1.4 * time[1], "depends on the difficulty");
    }

    static RunRecord Named(RunRecord r, string id)
    {
        r.Id = id; r.ProfileId = "p1"; r.StartedUtc = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
        return r;
    }

    static void ShotBackOff()
    {
        RunOptions o = new RunOptions(); o.HoldFire = true;
        RunRecord off = Idle(3, o), on = Idle(3, new RunOptions());
        True(off.HoldFire && off.Targets.TrueForAll(delegate(TargetTrack t) { return t.ShotT == 0; }), "nobody shoots");
        True(on.Targets.Exists(delegate(TargetTrack t) { return t.ShotT > 0; }), "they shoot");
        True(!Scenarios.IsRanked(off) && Scenarios.IsRanked(on), "ranked only when they shoot back");
        for (int i = 0; i < 15; i++) Near(off.Targets[i].VisibleT - off.Targets[i].SpawnT, on.Targets[i].VisibleT - on.Targets[i].SpawnT, 1e-6, "the same enemies");
        RunRecord ball = Scenarios.Create("wide_flick", 60, 1, GameId.Valorant, o).Finish();
        ball.Duration = 60;
        True(Scenarios.IsRanked(ball) && !Scenarios.Get("wide_flick").ShootsBack && Scenarios.Get("react_peek").ShootsBack, "other drills don't care");
    }
}
