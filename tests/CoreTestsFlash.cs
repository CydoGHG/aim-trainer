// Tests for "Flash dodge". The made-up player here only sees what a real one sees, and notes itself what it did when.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectFlash(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "flash: angle, wall and the soft light", FlashLight);
        Add(l, "flash: safe distance, mix and fake rounds", FlashMix);
        Add(l, "flash: finds the true times", FlashTruth);
        Add(l, "flash: names the one thing to work on", FlashFocus);
        Add(l, "flash: scores, body hits and shots at nobody", FlashScore);
        Add(l, "flash: fair for slow, average and good players", FlashFair);
        Add(l, "flash: adaptive, saved and damaged files", FlashFiles);
    }

    sealed class FlashPlayer
    {
        public double React = 0.25, Spread = 0.03, Turn = 100, Slow = 1, BackAfter = 0.17, Body, Beside, Hasty, Late, Low;
        /// <summary>Per flash: when it went off, since when the view was safe, when it was back, and how far it turned.</summary>
        public class Did { public double Pop, Safe = -1, Back = -1, Far; }
        public List<Did> Log = new List<Did>();
        readonly Random dice;
        public FlashPlayer(int seed) { dice = new Random(seed); }
        double R(double a, double b) { return a + (b - a) * dice.NextDouble(); }
        double Wait() { return Math.Max(0.13, React + Spread * (dice.NextDouble() + dice.NextDouble() + dice.NextDouble() - 1.5) * 2); }

        static double Angle(double yaw, double pitch, double x, double y)
        {
            double k = Math.PI / 180;
            return Math.Acos(Math.Max(-1, Math.Min(1, Math.Sin(pitch * k) * Math.Sin(y * k) + Math.Cos(pitch * k) * Math.Cos(y * k) * Math.Cos((yaw - x) * k)))) / k;
        }

        public RunRecord Play(IScenarioRun run)
        {
            LiveTarget[] live = new LiveTarget[4];
            Occluder[] w = new Occluder[4];
            run.GetOccluders(w);
            double x = 0, y = 0, fx = 0, fy = 0, tx = 0, ty = 0, from = 0, secs = 1, shot = -1, seen = -1, turnAt = -1, backAt = -1, away = 0;
            bool moving = false, body = false;
            int pops = 0, orbs = 0, target = -1;
            bool flew = false;
            Did d = null;
            double middle = (w[0].YawRight + (double)w[1].YawLeft) / 2;
            List<double[]> path = new List<double[]>();      // where the view was since the orb flew
            float lastX = 0, lastY = 0;
            for (int k = 1; !run.Finished; k++)
            {
                double t = k * 0.001;
                run.Advance(t);
                LiveFlash f;
                run.GetFlash(out f);
                bool orb = f.Flying && !(f.Pitch < w[0].PitchTop && (f.Yaw < w[0].YawRight || f.Yaw > w[1].YawLeft));
                if (f.Flying) { lastX = f.Yaw; lastY = f.Pitch; }
                if (orb && !flew) { orbs++; turnAt = t + Wait() + Late; away = f.Yaw > 0 ? -Turn : Turn; }
                flew = f.Flying && (flew || orb);
                if (turnAt > 0 && t >= turnAt) { turnAt = -1; seen = -1; shot = -1; if (Turn > 0) { Go(out fx, out fy, x, y, out from, t); tx = away + R(-4, 4); ty = -Low; secs = Time(Math.Abs(tx - x)); moving = true; if (backAt > 0) backAt = Math.Max(backAt, t + secs + 0.05); } }     // nobody stays turned away
                if (d == null && f.Flying) { d = new Did(); Log.Add(d); path.Clear(); }
                if (f.Pops > pops) { pops = f.Pops; backAt = t + BackAfter + R(-0.02, 0.02); if (turnAt > 0 && turnAt + 0.02 > backAt) backAt = turnAt + Time(Turn) + 0.05; else if (moving) backAt = Math.Max(backAt, from + secs); }
                if (backAt > 0 && t >= backAt && turnAt < 0) { backAt = -1; if (Math.Abs(x) > 20) { Go(out fx, out fy, x, y, out from, t); tx = R(-1, 1); ty = -Low + R(-0.3, 0.3); secs = Time(Math.Abs(x)); moving = true; } }

                int n = run.GetTargets(live);
                bool there = n > 0 && f.Cover < 0.5 && Math.Abs(x) < 25 && live[0].State == TargetState.Normal;
                if (there && !moving && target != live[0].Id && shot < 0)
                {
                    if (seen < 0) seen = t + Wait();
                    if (t >= seen)
                    {
                        target = live[0].Id; body = dice.NextDouble() < Body;
                        Go(out fx, out fy, x, y, out from, t); secs = Time(Math.Abs(live[0].Yaw - x)); moving = true; shot = t + secs + 0.06;
                    }
                }
                if (!there && !moving) seen = -1;
                double u = Math.Min(1, (t - from) / secs), j = u * u * u * (10 - 15 * u + 6 * u * u);
                if (shot > 0 && n > 0) { tx = live[0].Yaw; ty = live[0].Pitch - (body ? 4 * live[0].RadiusDeg : 0); }
                if (moving || shot > 0) { x = fx + (tx - fx) * j; y = fy + (ty - fy) * j; if (u >= 1) moving = false; }
                run.OnMouse(t, (float)x, (float)y);
                if (d != null)
                {
                    path.Add(new double[] { t, x, y });
                    if (d.Pop == 0 && f.Pops >= Log.Count)
                    {
                        d.Pop = t;
                        foreach (double[] q in path) if (Angle(q[1], q[2], lastX, lastY) < 80) d.Safe = -1; else if (d.Safe < 0) d.Safe = q[0];
                    }
                    else if (d.Pop > 0 && d.Safe < 0 && Angle(x, y, lastX, lastY) >= 80) d.Safe = t;
                    d.Far = Math.Max(d.Far, Math.Abs(x - middle));
                    if (d.Pop > 0 && d.Back < 0 && d.Far > 30 && Math.Abs(x - middle) <= 8 && !(turnAt > 0) && !(moving && Math.Abs(tx) > 30)) d.Back = t;
                    if (d.Pop > 0 && !f.Flying && t > d.Pop + 3) d = null;
                    else if (d.Pop > 0 && f.Flying) d = null;
                }
                if (Hasty > 0 && dice.NextDouble() < Hasty * 0.001) run.OnClick(t, (float)x, (float)y);
                if (shot > 0 && t >= shot)
                {
                    shot = -1; target = -1; seen = t + 0.15;
                    if (n > 0 && live[0].State == TargetState.Normal) run.OnClick(t, (float)(x + (dice.NextDouble() < Beside ? 4 : 0)), (float)y);
                }
            }
            return run.Finish();
        }

        static void Go(out double fx, out double fy, double x, double y, out double from, double t) { fx = x; fy = y; from = t; }
        double Time(double deg) { return (0.11 + 0.0017 * deg) * Slow; }
    }

    static RunRecord FlashIdle(int seed, RunOptions o)
    {
        IScenarioRun run = Scenarios.Create("flash", 60, seed, GameId.Valorant, o);
        run.Advance(run.Duration);
        True(run.RoundsDone == 16 && run.Finished, "ends after {0}", run.RoundsDone);
        return run.Finish();
    }

    static void FlashLight()
    {
        foreach (FlashKind kind in new FlashKind[] { FlashKind.Quick, FlashKind.Curve, FlashKind.High })
        {
            Near(Flash.BlindSeconds(0, false, kind), kind == FlashKind.Curve ? 1.5 : 2.25, 1e-9, "looking at it");
            Near(Flash.BlindSeconds(0, false, kind, 0), 1.7, 1e-9, "before the new times");
            Near(Flash.BlindSeconds(80, false, kind), 0, 1e-9, "turned away"); Near(Flash.BlindSeconds(170, false, kind), 0, 0, "behind you"); Near(Flash.BlindSeconds(0, true, kind), 0, 0, "a wall between");
            for (int a = 1; a <= 180; a++) True(Flash.BlindSeconds(a, false, kind) <= Flash.BlindSeconds(a - 1, false, kind), "further away is never worse");
        }
        // Safe for sensitive eyes: up once, down once, and no jump between two pictures of a 60 Hz screen.
        double jump = 0;
        for (double b = 0.05; b <= 2.3; b += 0.05)
        {
            double last = 0; bool falling = false;
            for (double s = 0; s < 2.5; s += 0.001)
            {
                double c = Flash.Cover(b, s);
                True(c >= 0 && c <= 0.97, "range");
                if (c < last - 1e-12) falling = true; else if (c > last + 1e-12) True(!falling, "it rises twice");
                jump = Math.Max(jump, Math.Abs(Flash.Cover(b, s + 1 / 60.0) - c));
                last = c;
            }
            True(last == 0, "gone at the end");
        }
        Note("the biggest step within one picture at 60 Hz is {0:0.00} of the view", jump);
        True(jump < 0.25, "too sudden: {0}", jump);
        // The live picture follows the same curve
        IScenarioRun run = Scenarios.Create("flash", 60, 3, GameId.Valorant, null);
        LiveFlash f;
        double most = 0;
        int pops = 0, muffled = 0;
        HashSet<FlashModel> models = new HashSet<FlashModel>();
        FlashModel flying = default(FlashModel);
        for (int k = 1; !run.Finished; k++)
        {
            run.Advance(k * 0.001);
            run.GetFlash(out f);
            if (f.Flying)
            {
                True(f.Fuse >= 0 && f.Fuse <= 1, "flash animation in range");
                True(f.UntilPop > 0 && f.UntilPop < 3, "sound has a finite fuse");
                models.Add(f.Model);
                flying = f.Model;
            }
            if (f.Pops > pops)
            {
                True(f.PoppedModel == flying, "wash matches the model that popped");
                if (f.PoppedBehind) muffled++;
                Near(f.BlindSeconds, f.PoppedBehind ? 0 : f.BlindSeconds < 2 ? 1.5 : 2.25, 1e-5, "sound matches the exposure");
            }
            most = Math.Max(most, f.Cover);
            pops = f.Pops;
        }
        True(models.Count == 8, "all eight flash models in one set");
        True(muffled == 2, "two muffled detonations");
        True(most > 0.9 && pops == 14, "staring at 14 flashes: cover {0}, {1} pops", most, pops);
        run = New("wide_flick", 5, 1); run.Advance(2); run.GetFlash(out f);
        True(!f.Flying && f.Cover == 0 && f.Pops == 0, "other drills have none");
    }

    static void FlashMix()
    {
        double[] seenMin = { 9, 9, 9 }, seenMax = new double[3];
        double closest = 99, shortest = 99, longest = 0, wmin = 9, wmax = 0;
        HashSet<string> orders = new HashSet<string>();
        foreach (double speed in new double[] { 0.4, 1, 2.5 })
            for (int seed = 0; seed < 40; seed++)
            {
                RunOptions o = new RunOptions(); o.Style.SpeedScale = speed;
                RunRecord r = FlashIdle(seed, o);
                int none = 0, behind = 0, left = 0;
                int[] kinds = new int[3];
                string order = "";
                for (int i = 0; i < r.Flashes.Count; i++)
                {
                    FlashTrack f = r.Flashes[i];
                    if (i > 0) closest = Math.Min(closest, f.PopT - r.Flashes[i - 1].PopT);
                    True(f.PopT > f.SpawnT + 0.2 && f.Points[f.Points.Count - 1].T == f.PopT && f.Points[0].T == f.SpawnT, "path");
                    float x, y; bool open = false; double first = 0;
                    foreach (TargetPoint p in f.Points) if (!Hit.Covered(r.Occluders, p.Yaw, p.Pitch)) { if (!open) first = p.T; open = true; }
                    f.PositionAt(f.SpawnT, out x, out y);
                    True(open && Hit.Covered(r.Occluders, x, y), "comes out from behind a wall");
                    f.PositionAt(f.PopT, out x, out y);
                    if (Hit.Covered(r.Occluders, x, y)) { behind++; Near(f.BlindS, 0, 0, "through the wall"); }
                    else { True(f.BlindS > 1.45, "staring blinds"); if (speed == 1) { wmin = Math.Min(wmin, f.PopT - first); wmax = Math.Max(wmax, f.PopT - first); seenMin[(int)f.Kind] = Math.Min(seenMin[(int)f.Kind], f.PopT - first); seenMax[(int)f.Kind] = Math.Max(seenMax[(int)f.Kind], f.PopT - first); } }
                    kinds[(int)f.Kind]++;
                    if (speed != 1) continue;
                    double wind = f.PopT - f.SpawnT;
                    True(Math.Abs(wind - (f.Kind == FlashKind.Quick ? 0.5 : f.Kind == FlashKind.Curve ? 0.6 : wind < 1.3 ? 1 : 1.6)) < 1e-6, "always the same time, not {0}", wind);
                }
                foreach (TargetTrack t in r.Targets)
                {
                    FlashTrack f = r.Flashes.Find(delegate(FlashTrack q) { return q.TargetId == t.Id; });
                    order += t.Kind == TargetState.Leave ? "n" : f == null ? "o" : "f";
                    if (t.Kind == TargetState.Leave) { none++; True(f != null && t.EndT > f.PopT + 1, "nobody comes"); continue; }
                    if (t.Points[0].Yaw < 0) left++;
                    if (f != null && speed == 1) { shortest = Math.Min(shortest, t.VisibleT - f.PopT); longest = Math.Max(longest, t.VisibleT - f.PopT); }
                }
                orders.Add(order);
                True(r.Targets.Count == 16 && r.Flashes.Count == 14 && none == 2 && behind == 2 && left == 7 && kinds[0] > 2 && kinds[1] > 2 && kinds[2] > 2, "mix: {0} {1} {2} {3}", r.Flashes.Count, none, behind, left);
            }
        Note("flashes at least {0:0.00} s apart; seen for {1:0.00} to {2:0.00} s; the enemy shows {3:0.00} to {4:0.00} s after it; {5} different orders in 40 runs", closest, wmin, wmax, shortest, longest, orders.Count);
        True(closest >= 4, "too close for sensitive eyes: {0}", closest);
        for (int i = 0; i < 3; i++) Note("{0}: in view for {1:0.00} to {2:0.00} s before the pop", (FlashKind)i, seenMin[i], seenMax[i]);
        True(seenMin[0] > 0.42 && seenMin[1] > 0.5 && seenMin[2] > 0.8, "in view for too short");
        True(wmin > 0.35 && wmax < 1.6 && shortest > 0.3 && longest < 1.2 && orders.Count >= 38, "times");
    }

    static void FlashTruth()
    {
        double worstAway = 0, worstBack = 0, worstFar = 0;
        int n = 0;
        foreach (double turn in new double[] { 95, 120, 160 })
            for (int seed = 0; seed < 8; seed++)
            {
                FlashPlayer p = new FlashPlayer(seed);
                p.Turn = turn; p.Late = seed % 2 == 0 ? 0 : 0.3;
                RunRecord r = p.Play(New("flash", 60, seed));
                RunAnalysis a = Analyzer.Analyze(r);
                True(a.Flashes.Count == 16 && p.Log.Count == r.Flashes.Count, "{0} rounds, {1} flashes seen of {2}", a.Flashes.Count, p.Log.Count, r.Flashes.Count);
                int count = 0, dodged = 0;
                double total = 0;
                foreach (ThrowSummary path in a.Flash.ByKind)
                {
                    count += path.Count; dodged += path.Dodged; total += path.TotalBlindMs;
                    True(path.Count == 0 || a.Flashes[path.WorstRound].BlindMs >= path.TotalBlindMs / path.Count, "review the worst throw");
                }
                True(count == a.Flash.Flashes && dodged == a.Flash.Dodged, "throw counts exclude covered flashes");
                Near(total / count, a.Flash.BlindMs, 0.001, "throw averages");
                for (int i = 0; i < r.Flashes.Count; i++)
                {
                    FlashTrack f = r.Flashes[i];
                    FlashPlayer.Did d = p.Log[i];
                    FlashResult q = a.Flashes.Find(delegate(FlashResult z) { return z.TargetId == f.TargetId; });
                    if (f.PopT == 0) continue;
                    Near(d.Pop, f.PopT, 0.0011, "pop");
                    Near(q.BlindMs, 1000 * f.BlindS, 0.01, "the analysis and the live run agree on the blindness");
                    TargetTrack target = r.Targets.Find(delegate(TargetTrack z) { return z.Id == f.TargetId; });
                    double visible = q.HasEnemy ? Math.Max(0, Math.Min(target.EndT, f.PopT + f.BlindS) - Math.Max(target.VisibleT, f.PopT)) : 0;
                    Near(q.EnemyBlindMs, 1000 * visible, 0.01, "blind while the enemy was visible");
                    if (!q.Turned || d.Far < 32) continue;
                    if (d.Back < 0 || q.BackMs == 0 || d.Safe < 0) continue;
                    n++;
                    worstAway = Math.Max(worstAway, Math.Abs(q.AwayMs - 1000 * (f.PopT - d.Safe)));
                    worstBack = Math.Max(worstBack, Math.Abs(q.BackMs - 1000 * (d.Back - f.PopT)));
                    worstFar = Math.Max(worstFar, Math.Abs(q.TurnDeg - d.Far));
                }
            }
        Note("{0} turns: safe off by {1:0.0} ms at most, back by {2:0.0} ms, how far by {3:0.0} degrees", n, worstAway, worstBack, worstFar);
        True(n > 200 && worstAway <= 1.5 && worstBack <= 1.5 && worstFar < 0.5, "not the true times");
    }

    static void FlashFocus()
    {
        Action<string, Action<FlashPlayer>, string> check = delegate(string id, Action<FlashPlayer> habit, string drill)
        {
            int named = 0, others = 0;
            Finding say = null;
            for (int seed = 0; seed < 20; seed++)
            {
                FlashPlayer p = new FlashPlayer(seed);
                habit(p);
                RunAnalysis a = Analyzer.Analyze(p.Play(New("flash", 60, seed)));
                List<Finding> bad = a.Findings.FindAll(delegate(Finding f) { return !f.IsStrength; });
                True(bad.Count <= 1, "more than one thing at once");
                if (a.Flash.Focus == id) named++; else if (a.Flash.Focus != null) others++;
                if (bad.Count == 1 && bad[0].Id == id)
                {
                    say = bad[0];
                    True(Lessons.Get(id) != null, "lesson");
                    List<Suggestion> next = Coach.AfterRound(new Profile(), a);
                    True(next[0].FindingId == id && next[0].ScenarioId == drill, "leads to {0}", next[0].ScenarioId);
                }
            }
            Note("{0}: named in {1} of 20 runs, something else in {2}. {3}", id ?? "nothing wrong", named, others, say == null ? "" : say.Detail);
            True(named >= 17, "{0} only {1} times", id, named);
        };
        check(null, delegate(FlashPlayer p) { p.React = 0.21; p.Turn = 98; }, null);
        check("flash_late", delegate(FlashPlayer p) { p.Turn = 0; }, "react_simple");
        check("flash_late", delegate(FlashPlayer p) { p.Late = 0.35; }, "react_simple");
        check("flash_far", delegate(FlashPlayer p) { p.React = 0.21; p.Turn = 175; }, "flick_long");
        check("flash_back", delegate(FlashPlayer p) { p.React = 0.21; p.BackAfter = 0.65; }, "flick_long");
        check("flash_head", delegate(FlashPlayer p) { p.React = 0.21; p.Body = 0.7; }, "one_tap");
        check("flash_head", delegate(FlashPlayer p) { p.React = 0.21; p.Body = 0.7; p.Turn = 172; }, "one_tap");     // lost rounds count more than a long way
        check("false_start", delegate(FlashPlayer p) { p.React = 0.21; p.Hasty = 0.25; }, "react_simple");
        FlashPlayer low = new FlashPlayer(1); low.Low = 3;
        RunAnalysis h = Analyzer.Analyze(low.Play(New("flash", 60, 1)));
        Note("a crosshair held 3 degrees too low is measured as {0:0.0}", h.PlacementUpDeg);
        Near(h.PlacementUpDeg, -3, 0.4, "crosshair height");
    }

    static void FlashScore()
    {
        // Head, body, nobody, and a click into the empty gap, by hand
        LiveTarget[] live = new LiveTarget[1];
        IScenarioRun run = New("flash", 60, 5);
        double seen = 0;
        int heads = 0, bodies = 0, nobody = 0, round = -1;
        TryEnd want = TryEnd.Hit;
        for (int k = 1; !run.Finished; k++)
        {
            double t = k * 0.001;
            int before = run.RoundsDone;
            run.Advance(t);
            if (run.RoundsDone > before && run.LastEnd == TryEnd.LeftAlone) nobody++;
            if (run.GetTargets(live) == 0 || live[0].State != TargetState.Normal) { seen = 0; continue; }
            if (seen == 0) { seen = t; round++; }
            if (t < seen + 0.4) continue;
            bool head = round % 2 == 0;
            want = head ? TryEnd.Hit : TryEnd.Body;
            before = run.RoundsDone;
            True(run.OnClick(t, live[0].Yaw, (float)(live[0].Pitch - (head ? 0 : 4 * live[0].RadiusDeg))), "hit");
            True(run.RoundsDone == before + 1 && run.LastEnd == want && run.LastMs > 0 == head, "round {0}: {1}", round, run.LastEnd);
            if (head) heads++; else bodies++;
        }
        double live0 = run.LiveScore;
        RunRecord r = run.Finish();
        RunAnalysis a = Analyzer.Analyze(r);
        double speed = 0;
        foreach (PeekResult p in a.Peeks) if (p.End == TryEnd.Hit) speed += 1 - p.HitMs / 1300;
        True(a.Rounds.Hit == heads && a.Rounds.Bodies == bodies && a.Rounds.Won == heads + nobody && nobody == 2 && heads == 7 && bodies == 7, "{0} heads, {1} bodies, {2} left", heads, bodies, nobody);
        Near(a.Score, 50 * heads + 50 * speed + 25 * bodies + 50 * nobody, 0.06, "score"); Near(a.Score, live0, 0, "live score");
        True(a.Rounds.Won == heads + nobody, "won");
        Near(Scenarios.Get("flash").MaxScore, 1500, 0, "limit"); True(Scenarios.IsRanked(r), "ranked");

        run = New("flash", 60, 5);
        for (int k = 1; !run.Finished; k++) { run.Advance(k * 0.001); if (k % 100 == 0 && !run.Finished) run.OnClick(k * 0.001, 0, 0); }
        a = Analyzer.Analyze(run.Finish());
        True(a.Score == 0 && a.Rounds.Won == 0 && a.Rounds.WrongShots == 2, "clicking all the time wins nothing");
        a = Analyzer.Analyze(FlashIdle(5, new RunOptions()));
        Note("doing nothing at all: {0} points, {1} times shot", a.Score, a.Rounds.ShotFirst);
        True(a.Rounds.Won == 2 && a.Rounds.ShotFirst == 14 && a.Score == 100, "doing nothing");
        RunOptions calm = new RunOptions(); calm.HoldFire = true;
        True(!Scenarios.IsRanked(FlashIdle(5, calm)), "enemies that hold fire are not ranked");
    }

    static void FlashFair()
    {
        string[] names = { "stares at every flash", "slow", "average", "good" };
        double[] won = new double[4], skill = new double[4], blind = new double[4], shot = new double[4], least = { 99, 99, 99, 99 }, most = new double[4];
        const int runs = 60;
        for (int w = 0; w < 4; w++)
            for (int seed = 0; seed < runs; seed++)
            {
                FlashPlayer p = new FlashPlayer(seed);
                if (w == 0) p.Turn = 0;
                if (w < 2) { p.React = 0.33; p.Slow = 1.35; p.Body = 0.35; p.Beside = 0.2; p.BackAfter = 0.25; }
                if (w == 2) { p.React = 0.26; p.Slow = 1.1; p.Body = 0.25; p.Beside = 0.12; }
                if (w == 3) { p.React = 0.2; p.Slow = 0.85; p.Body = 0.08; p.Beside = 0.04; p.BackAfter = 0.12; }
                RunAnalysis a = Analyzer.Analyze(p.Play(New("flash", 60, seed)));
                won[w] += (double)a.Rounds.Won / runs; skill[w] += a.SkillScore / runs; blind[w] += a.Flash.BlindMs / runs; shot[w] += (double)a.Rounds.ShotFirst / runs;
                least[w] = Math.Min(least[w], a.Rounds.Won); most[w] = Math.Max(most[w], a.Rounds.Won);
            }
        for (int w = 0; w < 4; w++) Note("{0}: wins {1:0.0} of 16 ({2} to {3}), shot {4:0.0} times, blind {5:0} ms, skill {6:0}", names[w], won[w], least[w], most[w], shot[w], blind[w], skill[w]);
        True(won[1] > 3 && won[2] > won[1] + 1 && won[3] > won[2] + 1 && won[3] < 15.8 && won[0] < won[1], "nobody always wins or always loses");
        True(skill[2] > 40 && skill[2] < 60, "an average player is around 50: {0}", skill[2]);
    }

    static void FlashFiles()
    {
        foreach (bool strong in new bool[] { true, false })
        {
            double end = 0;
            for (int seed = 0; seed < 5; seed++)
            {
                RunOptions o = new RunOptions(); o.Adaptive = true;
                FlashPlayer p = new FlashPlayer(seed);
                if (strong) { p.React = 0.2; p.Slow = 0.8; } else { p.React = 0.36; p.Slow = 1.5; p.Beside = 0.4; }
                RunRecord r = p.Play(Scenarios.Create("flash", 60, seed, GameId.Valorant, o));
                True(r.Rounds == 16 && !Scenarios.IsRanked(r), "adaptive");
                end += r.EndDifficulty / 5;
            }
            Note("{0} player ends at difficulty {1:0.00}", strong ? "good" : "slow", end);
            True(strong ? end > 1.15 : end < 0.85, "difficulty {0}", end);
        }
        foreach (double d in new double[] { 0.2, 10 })
            foreach (double speed in new double[] { 0.4, 2.5 })
            {
                RunOptions o = new RunOptions(); o.Adaptive = true; o.StartDifficulty = d; o.Style.SpeedScale = speed;
                RunRecord r = FlashIdle(2, o);
                for (int i = 1; i < r.Flashes.Count; i++) True(r.Flashes[i].PopT - r.Flashes[i - 1].PopT >= 4, "apart at every speed");
            }
        string dir = Folder("flash");
        try
        {
            Store s = new Store(dir);
            RunRecord r = Named(new FlashPlayer(4).Play(New("flash", 60, 4)), "rflash");
            s.SaveRun(r);
            RunRecord q = s.LoadRun("rflash");
            Same(r, q, "flash");
            True(q.Flashes.Count == r.Flashes.Count && q.Flashes.Count == 14, "flashes");
            for (int i = 0; i < 14; i++)
            {
                FlashTrack a = r.Flashes[i], b = q.Flashes[i];
                True(a.TargetId == b.TargetId && a.Kind == b.Kind && a.SpawnT == b.SpawnT && a.PopT == b.PopT && a.AngleDeg == b.AngleDeg && a.BlindS == b.BlindS && a.Points.Count == b.Points.Count, "flash {0}", i);
                for (int k = 0; k < a.Points.Count; k++) True(a.Points[k].Equals(b.Points[k]), "point");
            }
            RunAnalysis x = Analyzer.Analyze(r), y = Analyzer.Analyze(q);
            True(x.Score == y.Score && x.Flash.BlindMs == y.Flash.BlindMs && x.Flash.BackMs == y.Flash.BackMs, "same analysis");
            RunSummary m = Analyzer.Summarize(r, x);
            True(m.Flashes == x.Flash.Flashes && m.Dodged == x.Flash.Dodged && m.BlindMs == x.Flash.BlindMs && m.BackMs == x.Flash.BackMs, "summary");
            // From before the new times: read as it was, but no longer in the rankings
            r.Rules = 0; r.Id = "rflashold";
            foreach (FlashTrack f in r.Flashes) f.BlindS = (float)Flash.BlindSeconds(f.AngleDeg, f.BlindS == 0, f.Kind, 0);
            s.SaveRun(r);
            q = s.LoadRun(r.Id);
            y = Analyzer.Analyze(q);
            True(q.Rules == 0 && !Scenarios.IsRanked(q), "not ranked");
            foreach (FlashResult f in y.Flashes) if (f.HasFlash) Near(f.BlindMs, 1000 * r.Flashes.Find(delegate(FlashTrack z) { return z.TargetId == f.TargetId; }).BlindS, 0.01, "as blind as it was then");
            Profile p = s.CreateProfile("Old");
            RunSummary before = Analyzer.Summarize(q, y), today = m;
            before.Ranked = today.Ranked = true;
            p.History.Add(before); p.History.Add(today);
            s.SaveProfile(p);
            p = s.LoadProfiles().Find(delegate(Profile z) { return z.Name == "Old"; });
            True(p.History.Count == 2 && !p.History[0].Ranked && p.History[1].Ranked, "old scores stay in the history, but are not compared");
            // A run that was left early, and one whose flash never went off
            foreach (double stop in new double[] { 0.5, 2, 2.5, 9 }) { IScenarioRun run = New("flash", 60, 4); run.Advance(stop); Analyzer.Analyze(run.Finish()); }
        }
        finally { Directory.Delete(dir, true); }
    }
}
