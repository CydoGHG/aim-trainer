// Tests for the walking drills. The made-up player presses keys with known mistakes, and the tests work out the way for
// themselves, with formulas instead of steps.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;

public class Strafer
{
    /// <summary>From the light, or the first sight of the enemy, until the keys change; and how uneven that is.</summary>
    public double ReactMs = 230, Spread = 35;
    /// <summary>The shot, measured from the moment of standing; below 0 it comes too early.</summary>
    public double AfterMs = 65, AfterSpread = 60;
    /// <summary>Holds the opposite key this long; 0 = only lets go.</summary>
    public double TapMs = 65, TapSpread = 6;
    /// <summary>How far beside the middle the first shot goes, in target radii (spread), and the time until the next one.</summary>
    public double Beside = 0.75, AgainMs = 260;
    /// <summary>peek_out: from the hit until the key back is pressed.</summary>
    public double BackMs = 150;
    /// <summary>Every input as {kind, t, yaw, pitch}: 1 mouse, 2 click, 5 keys (third number).</summary>
    public readonly List<double[]> Script = new List<double[]>();
    readonly Random dice;
    public Strafer(int seed) { dice = new Random(seed); }

    public static Strafer Of(int kind, int seed)
    {
        Strafer s = new Strafer(seed);
        if (kind == 0) { s.ReactMs = 330; s.Spread = 60; s.AfterMs = 100; s.AfterSpread = 100; s.TapMs = 75; s.TapSpread = 20; s.Beside = 1.05; s.AgainMs = 380; s.BackMs = 300; }
        if (kind == 2) { s.ReactMs = 190; s.Spread = 18; s.AfterMs = 45; s.AfterSpread = 26; s.TapMs = 58; s.TapSpread = 4; s.Beside = 0.5; s.AgainMs = 200; s.BackMs = 70; }
        return s;
    }

    double Normal() { return Math.Sqrt(-2 * Math.Log(1 - dice.NextDouble())) * Math.Cos(2 * Math.PI * dice.NextDouble()); }

    void Keys(IScenarioRun run, double t, int mask, ref int held)
    {
        if (mask == held) return;
        held = mask;
        run.OnKeys(t, mask);
        Script.Add(new double[] { 5, t, mask });
    }

    public RunRecord Play(IScenarioRun run)
    {
        bool peek = run.GetOccluders(new Occluder[8]) > 0;
        LiveTarget[] live = new LiveTarget[4];
        Occluder[] wall = new Occluder[1];
        LiveWalk w;
        int target = -1, held = 0, run1 = 0, back = 0;
        double go = 0, brake = 0, free = 0, shot = 0, home = 0, yaw = 0, pitch = 0, ox = 0, oy = 0, fx = 0, fy = 0, turn = 0;
        bool seen = false, returning = false;
        for (int k = 1; !run.Finished; k++)
        {
            double t = k * 0.001;
            run.Advance(t);
            int n = run.GetTargets(live);
            run.GetWalk(out w);
            if (n == 0)
            {
                // Between two rounds: behind the wall again, otherwise stand
                Keys(run, t, peek && Math.Abs(w.X) > 0.3 ? (w.X > 0 ? MoveKeys.Left : MoveKeys.Right) : 0, ref held);
                seen = returning = false;
                continue;
            }
            LiveTarget g = live[0];
            if (g.Id != target)
            {
                target = g.Id; seen = returning = false;
                go = t + (ReactMs + Spread * Normal()) / 1000; run1 = 0;
                fx = yaw - g.Yaw; fy = pitch - g.Pitch; turn = t + 0.15;
                double a = dice.NextDouble() * 2 * Math.PI, r = Math.Min(2.5, Math.Abs(Beside * Normal())) * g.RadiusDeg;
                ox = r * Math.Cos(a); oy = r * Math.Sin(a);
            }
            if (!seen && t >= go && w.Arrow != 0) { run1 = w.Arrow > 0 ? MoveKeys.Right : MoveKeys.Left; back = MoveKeys.Right + MoveKeys.Left - run1; }
            bool now = peek ? run.GetOccluders(wall) > 0 && SimPlayer.Shows(g, wall) : g.State == TargetState.Go;
            if (!seen && now)
            {
                seen = true;
                brake = t + Math.Max(0.1, (ReactMs + Spread * Normal()) / 1000);
                free = TapMs > 0 ? brake + Math.Max(0.02, (TapMs + TapSpread * Normal()) / 1000) : brake;
                // From full speed: 4 m/s to lose, at 80 or 40 m/s each second
                shot = brake + (TapMs > 0 ? 0.082 : 0.087) + (AfterMs + AfterSpread * Normal()) / 1000;
            }
            int keys = !seen || t < brake ? run1 : t < free ? back : 0;
            if (peek && g.State == TargetState.Waiting)
            {
                if (!returning) { returning = true; home = t + BackMs / 1000; }
                keys = t >= home ? back : 0;
            }
            Keys(run, t, keys, ref held);
            double u = Math.Max(0, Math.Min(1, (t - turn) / 0.35)), j = 1 - u * u * u * (10 - 15 * u + 6 * u * u);
            yaw = g.Yaw + fx * j + ox / Math.Cos(g.Pitch * Math.PI / 180); pitch = g.Pitch + fy * j + oy;
            run.OnMouse(t, (float)yaw, (float)pitch);
            Script.Add(new double[] { 1, t, yaw, pitch });
            if (seen && !returning && now && t >= shot)
            {
                Script.Add(new double[] { 2, t, yaw, pitch });
                if (!run.OnClick(t, (float)yaw, (float)pitch)) { shot = t + AgainMs / 1000; ox *= 0.45; oy *= 0.45; }
            }
        }
        RunRecord rec = run.Finish();
        rec.PollingHz = 1000;
        return rec;
    }
}

public static partial class CoreTests
{
    static void CollectSteps(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "walking: speed, stopping, standing", StepSpeed);
        Add(l, "walking: Shift, diagonal speed and old recordings", WalkModifier);
        Add(l, "walking: footsteps use distance, stop at walls and stay quiet at a walk", FootstepDistance);
        Add(l, "walking: only shots while standing are exact", StepRules);
        Add(l, "walking: out, shoot, and back behind the wall", PeekOutRules);
        Add(l, "walking: the same at any frame rate", StepFrames);
        Add(l, "walking: the result finds the true timing", StepTruth);
        Add(l, "walking: fair for slow, average and good players", StepFair);
        Add(l, "walking: one clear thing to work on", StepFocus);
        Add(l, "walking: can be raced", StepCourse);
        Add(l, "walking: saved, left early, other sizes and speeds", StepFiles);
    }

    static readonly string[] StepIds = { "counter_strafe", "peek_out" };

    static double WalkX(IScenarioRun run) { LiveWalk w; run.GetWalk(out w); return w.X; }
    static bool Stands(IScenarioRun run) { LiveWalk w; run.GetWalk(out w); return w.Exact; }

    static void StepSpeed()
    {
        // Starting: 54 m/s each second up to 5.4 m/s, so 0.1 s and 0.27 m, then even
        IScenarioRun run = New("counter_strafe", 60, 1);
        run.OnKeys(0, MoveKeys.Right);
        run.Advance(0.10); Near(WalkX(run), 0.27, 0.004, "start");
        run.Advance(0.62); Near(WalkX(run), 0.27 + 0.52 * 5.4, 0.004, "even speed");
        // Letting go reaches the accuracy threshold after 87 ms.
        run.OnKeys(0.62, 0);
        run.Advance(0.7065); True(!Stands(run), "not yet");
        run.Advance(0.7075); True(Stands(run), "stands 87 ms after letting go");
        run.Advance(1.5); Near(WalkX(run), 3.078 + 5.4 * 5.4 / 90, 0.004, "slides to a stop");
        // The opposite key reaches it 7 ms sooner. Held on, the player runs the other way.
        run = New("counter_strafe", 60, 1);
        run.OnKeys(0, MoveKeys.Left); run.Advance(0.5);
        double x = WalkX(run); True(x < -2, "left is left");
        run.OnKeys(0.5, MoveKeys.Right);
        run.Advance(0.5795); True(!Stands(run), "not yet");
        run.Advance(0.5805); True(Stands(run), "stands 80 ms after the opposite key");
        run.Advance(0.66); True(!Stands(run) && WalkX(run) > x - 0.25, "held on: moving again");
        // Both keys, and keys that do nothing here
        run = New("counter_strafe", 60, 1);
        run.OnKeys(0, MoveKeys.Left | MoveKeys.Right | MoveKeys.Forward); run.Advance(0.5);
        True(WalkX(run) == 0 && Stands(run), "both keys: stands");
        // Smooth between two steps, and never beyond the end of the lane
        run.OnKeys(0.5, MoveKeys.Right);
        double last = 0;
        for (double t = 0.5; t < 4; t += 0.00037) { run.Advance(t); double now = WalkX(run); True(now >= last && now - last < 5.5 * 0.00137, "smooth"); last = now; }
        Near(WalkX(run), 7, 1e-6, "end of the lane");
        True(!Stands(run), "running against the end is not standing");
    }

    static void FootstepDistance()
    {
        LiveWalk w;
        IScenarioRun run = New("counter_strafe", 60, 2);
        run.OnKeys(0, MoveKeys.Right | MoveKeys.Walk); run.Advance(0.65); run.GetWalk(out w);
        True(w.Footfalls == 0 && w.X > 1.8, "silent walk");
        run.OnKeys(0.65, MoveKeys.Right); run.Advance(0.9); run.GetWalk(out w);
        True(w.Footfalls == 1, "first step on switching to a run");
        run.Advance(2); run.GetWalk(out w);
        True(w.Footfalls == 3 && w.X == 7, "footfalls are based on distance");
        run.Advance(3); run.GetWalk(out w);
        True(w.Footfalls == 3, "no footsteps through a wall");
        IScenarioRun rooms = New("rooms", 60, 1);
        rooms.OnKeys(0, MoveKeys.Right); rooms.Advance(1.5); rooms.GetWalk(out w);
        int n = w.Footfalls;
        rooms.Advance(2.4); rooms.GetWalk(out w);
        True(n > 0 && w.Footfalls == n, "walls silence steps in rooms");
    }

    static void WalkModifier()
    {
        LiveWalk w;
        foreach (string id in new string[] { "counter_strafe", "peek_out", "rooms" })
        {
            IScenarioRun run = New(id, 60, 3);
            int keys = MoveKeys.Right | MoveKeys.Forward;
            run.OnKeys(0, keys | MoveKeys.Walk);
            run.Advance(0.25); run.GetWalk(out w);
            True(w.Walking && !w.Exact, "walk modifier still needs a stop");
            Near(w.Speed, 3.24, 1e-6, "walk speed with " + id);
            run.OnKeys(0.25, keys);
            run.Advance(0.35); run.GetWalk(out w);
            True(!w.Walking, "released");
            Near(w.Speed, 5.4, 1e-6, "run speed with " + id);
            run.OnKeys(0.35, MoveKeys.Walk);
            run.Advance(0.5); run.GetWalk(out w);
            True(w.Exact && w.Speed == 0, "holding walk alone is stationary");
            RunRecord r = run.Finish();
            True(r.Rules == 2 && (r.Keys[0].Keys & MoveKeys.Walk) != 0, "walk recorded");
            if (id == "rooms")
            {
                RoomsRun again = RoomsRun.Again(r, true);
                Near(again.TraceX[500], w.X, 0.0001, "room recording X");
                Near(again.TraceZ[500], w.Z, 0.0001, "room recording Z");
            }
            else
            {
                WalkPath path = new WalkPath(r, 7);
                Near(path.X(0.5), w.X, 0.0001, "lane recording");
                True(!path.Exact(0.436) && path.Exact(0.437), "accuracy threshold reproduced");
            }
        }
        RunRecord old = new RunRecord { Duration = 0.9, Rules = 1, ScenarioId = "rooms", SizeScale = 1, SpeedScale = 1 };
        old.Keys.Add(new KeyPress { T = 0, Keys = MoveKeys.Right });
        old.Keys.Add(new KeyPress { T = 0.5, Keys = 0 });
        WalkPath saved = new WalkPath(old, 7);
        Near(saved.X(0.12), 0.3267, 0.00001, "old acceleration");
        True(!saved.Exact(0.599) && saved.Exact(0.6), "old release");
        RoomsRun legacy = RoomsRun.Again(old, true);
        Near(legacy.TraceX[120], saved.X(0.12), 0.00001, "old rooms use the original curve");
    }

    static double NextRound(IScenarioRun run, double t, LiveTarget[] live)
    {
        for (; run.GetTargets(live) == 0; t += 0.001) run.Advance(t);
        return t;
    }

    static void StepRules()
    {
        LiveTarget[] live = new LiveTarget[2];
        IScenarioRun run = New("counter_strafe", 60, 5);
        double t = NextRound(run, 0, live);
        LiveWalk w; run.GetWalk(out w);
        True(w.Arrow != 0 && live[0].State == TargetState.Waiting, "an arrow, and the target is grey");
        True(!run.OnClick(t += 0.01, live[0].Yaw, live[0].Pitch) && run.RoundsDone == 0, "a shot before the light does nothing");
        run.Advance(t += 1);
        run.GetTargets(live);
        True(live[0].State == TargetState.Waiting, "no light without running");
        run.OnKeys(t, w.Arrow > 0 ? MoveKeys.Left : MoveKeys.Right); run.Advance(t += 0.8);
        run.GetTargets(live);
        True(live[0].State == TargetState.Waiting, "nor for the wrong way");
        run.OnKeys(t, w.Arrow > 0 ? MoveKeys.Right : MoveKeys.Left);
        for (; live[0].State == TargetState.Waiting; t += 0.001) { run.Advance(t); True(run.GetTargets(live) == 1, "still there"); }
        True(!run.OnClick(t, live[0].Yaw, live[0].Pitch) && run.RoundsDone == 1 && run.LastEnd == TryEnd.Missed, "on the target, but moving: the first shot decides");
        run.GetWalk(out w); True(w.MovedShot, "says so");
        for (int round = 1; round < 7; round++)
        {
            run.OnKeys(t, 0);
            t = NextRound(run, t, live);
            run.GetWalk(out w);
            run.OnKeys(t, w.Arrow > 0 ? MoveKeys.Right : MoveKeys.Left);
            for (; live[0].State == TargetState.Waiting; t += 0.001) { run.Advance(t); True(run.GetTargets(live) == 1, "still there"); }
            run.OnKeys(t, 0); run.Advance(t += 0.11); run.GetTargets(live);
            bool on = round % 2 == 0;
            True(run.OnClick(t, live[0].Yaw, live[0].Pitch + (on ? 0 : 1.3f) * live[0].RadiusDeg) == on && run.RoundsDone == round + 1 && run.LastEnd == (on ? TryEnd.Hit : TryEnd.Missed), "standing: only the aim counts");
            run.GetWalk(out w); True(!w.MovedShot, "stood");
        }
        // Nothing done at all
        RunRecord idle = Nobody("counter_strafe", 2, new RunOptions());
        True(idle.Targets.Count == 30 && idle.Rounds == 30 && Analyzer.Analyze(idle).Score == 0, "nobody plays: it ends");
    }

    static void PeekOutRules()
    {
        LiveTarget[] live = new LiveTarget[2];
        Occluder[] wall = new Occluder[1];
        for (int seed = 0; seed < 20; seed++)
        {
            IScenarioRun run = New("peek_out", 60, seed);
            double t = NextRound(run, 0, live);
            LiveWalk w; run.GetWalk(out w);
            int side = w.Arrow, out1 = side > 0 ? MoveKeys.Right : MoveKeys.Left, in1 = side > 0 ? MoveKeys.Left : MoveKeys.Right;
            run.GetOccluders(wall);
            True(side != 0 && !SimPlayer.Shows(live[0], wall), "hidden from the middle");
            True(!run.OnClick(t, live[0].Yaw, live[0].Pitch), "not through the wall");
            run.Advance(t += 2); True(run.RoundsDone == 0, "nobody shoots at a hidden player");
            run.OnKeys(t, out1);
            for (; ; t += 0.001) { run.Advance(t); run.GetTargets(live); run.GetOccluders(wall); if (SimPlayer.Shows(live[0], wall)) break; }
            double seen = t;
            run.Advance(t += 0.12); run.OnKeys(t, in1); run.Advance(t += 0.082); run.OnKeys(t, 0); run.Advance(t += 0.01);
            run.GetTargets(live);
            if (seed % 2 == 0)
            {
                True(run.OnClick(t, live[0].Yaw, live[0].Pitch) && run.RoundsDone == 0, "hit, but the round goes on");
                run.GetWalk(out w); True(w.Arrow == -side, "back behind the wall");
                if (seed % 4 == 0)
                {
                    run.OnKeys(t, in1);
                    for (; run.RoundsDone == 0; t += 0.001) run.Advance(t);
                    True(run.LastEnd == TryEnd.Hit && t < seen + 1.4 && run.LiveScore > 50 && run.LiveScore < 100, "won behind the wall");
                    continue;
                }
            }
            run.Advance(seen + 1.39); True(run.RoundsDone == 0, "still time");
            run.Advance(seen + 1.41); True(run.RoundsDone == 1 && run.LastEnd == TryEnd.Shot && run.LiveScore == 0, "stayed in the open: shot");
        }
        // Looking again starts the time again, and one enemy does not take forever
        IScenarioRun two = New("peek_out", 60, 3);
        double at = NextRound(two, 0, live), start = at;
        LiveWalk v; two.GetWalk(out v);
        int go = v.Arrow > 0 ? MoveKeys.Right : MoveKeys.Left, back = MoveKeys.Left + MoveKeys.Right - go;
        while (two.RoundsDone == 0 && at < 30)
        {
            two.OnKeys(at, go); two.Advance(at += 0.6);
            two.OnKeys(at, back); two.Advance(at += 0.6);
        }
        True(two.LastEnd == TryEnd.TooLate && at - start > 8.5 && at - start < 10.5, "peeking without a shot: {0} s", at - start);
        RunOptions o = new RunOptions(); o.HoldFire = true;
        True(!Scenarios.IsRanked(Nobody("peek_out", 3, o)), "no shooting back is not ranked");
        RunRecord idle = Nobody("peek_out", 2, new RunOptions());
        True(idle.Rounds == 20 && Analyzer.Analyze(idle).Score == 0, "nobody plays: it ends");
    }

    static void StepFrames()
    {
        for (int seed = 0; seed < 8; seed++)
        {
            string id = StepIds[seed % 2];
            Strafer s = Strafer.Of(seed % 3, seed);
            RunRecord want = s.Play(New(id, 60, seed));
            foreach (double frame in new double[] { 0.0021, 0.0069, 0.0333 })
            {
                IScenarioRun run = New(id, 60, seed);
                int at = 0;
                for (int k = 1; !run.Finished; k++)
                {
                    for (; at < s.Script.Count && s.Script[at][1] <= k * frame; at++)
                    {
                        double[] e = s.Script[at];
                        if (e[0] == 1) run.OnMouse(e[1], (float)e[2], (float)e[3]);
                        else if (e[0] == 2) run.OnClick(e[1], (float)e[2], (float)e[3]);
                        else run.OnKeys(e[1], (int)e[2]);
                    }
                    run.Advance(k * frame);
                }
                Same(want, run.Finish(), id + ", frame of " + frame + " s");
            }
        }
    }

    /// <summary>The speed at every ms from the keys alone, worked out here once more.</summary>
    static double[] SpeedsOf(RunRecord r)
    {
        double[] v = new double[(int)(r.Duration * 1000) + 2];
        double now = 0;
        for (int i = 1; i < v.Length; i++)
        {
            int keys = 0;
            foreach (KeyPress k in r.Keys) { if (k.T >= i * 0.001 - 1e-9) break; keys = k.Keys; }
            int way = (keys & 2) / 2 - (keys & 1);
            if (way == 0) now = Math.Sign(now) * Math.Max(0, Math.Abs(now) - 0.045);
            else if (now * way < 0) now = Math.Sign(now) * Math.Max(0, Math.Abs(now) - 0.0495);
            else now = way * Math.Min(5.4, Math.Abs(now) + 0.054);
            v[i] = now;
        }
        return v;
    }

    static void StepTruth()
    {
        int shots = 0, early = 0;
        double worst = 0;
        for (int seed = 0; seed < 24; seed++)
        {
            string id = StepIds[seed % 2];
            Strafer p = Strafer.Of(seed % 3, seed);
            if (seed % 4 > 1) p.AfterMs = -15;
            if (seed % 5 == 4) p.TapMs = 0;
            RunRecord r = p.Play(New(id, 60, seed));
            StepSummary s = Analyzer.Analyze(r).Steps;
            double[] v = SpeedsOf(r);
            True(s.Rounds.Count == r.Rounds, "every round");
            foreach (StepResult q in s.Rounds)
            {
                if (q.ShotT == 0) continue;
                shots++;
                int at = (int)Math.Floor(q.ShotT * 1000 + 1e-6);
                Near(q.Speed, Math.Abs(v[at]), 1e-3, "speed at the shot");
                True(q.Moving == Math.Abs(v[at]) > 1.4850001, "moving");
                if (q.Moving && !q.Again)
                {
                    early++;
                    int k = at; while (k < v.Length - 1 && Math.Abs(v[k]) > 1.4850001) k++;
                    if (k < v.Length - 1 && k - at < 400) Near(-q.SlackMs, k - at, 1.01, "too early by");
                }
                if (!q.Moving)
                {
                    int k = at; while (k > 0 && Math.Abs(v[k - 1]) <= 1.4850001) k--;
                    double from = Math.Max(k * 0.001, q.GoT);
                    worst = Math.Max(worst, Math.Abs(q.SlackMs - 1000 * (q.ShotT - from)));
                }
            }
            if (p.TapMs == 0) True(s.Counter == 0 && s.Stops > 8, "{0}: only lets go", id); else True(s.Counter > 0.8 * s.Stops, "{0}: {1} of {2} with the opposite key", id, s.Counter, s.Stops);
        }
        Note("{0} first shots, {1} while moving, worst error {2:0.00} ms", shots, early, worst);
        True(shots > 400 && early > 60 && worst < 1.01, "standing before the shot");
    }

    static void StepFair()
    {
        string[] names = { "slow", "average", "good" };
        const int runs = 40;
        string wrong = null;
        foreach (string id in StepIds)
        {
            ScenarioInfo info = Scenarios.Get(id);
            double[] won = new double[3], skill = new double[3], secs = new double[3], ms = new double[3];
            for (int w = 0; w < 3; w++)
            {
                for (int seed = 0; seed < runs; seed++)
                {
                    IScenarioRun run = New(id, 60, seed);
                    RunRecord r = Strafer.Of(w, seed).Play(run);
                    RunAnalysis a = Analyzer.Analyze(r);
                    RunSummary s = Analyzer.Summarize(r, a);
                    Near(a.Score, run.LiveScore, 0, "live score");
                    True(s.Ranked && a.Score <= info.MaxScore && s.Rounds == info.Rounds && s.StepShots >= s.StillShots, "ranked");
                    won[w] += (double)s.Won / runs; skill[w] += s.SkillScore / runs; secs[w] += r.Duration / runs; ms[w] += a.Rounds.AverageMs / runs;
                }
                Note("{0}, {1}: {2:0.0} of {3} rounds, {4:0} ms, skill {5:0}, {6:0} s", id, names[w], won[w], info.Rounds, ms[w], skill[w], secs[w]);
            }
            if (!(won[0] > 0.12 * info.Rounds && won[1] > won[0] && won[2] >= won[1])) wrong = id + ": rounds";
            if (!(skill[1] > 38 && skill[1] < 62 && skill[0] < skill[1] - 8 && skill[2] > skill[1] + 8 && skill[2] < 95)) wrong = id + ": an average player should be around 50";
            if (Math.Abs(secs[1] - info.DefaultSeconds) > 0.2 * info.DefaultSeconds) wrong = id + ": usual length";
        }
        True(wrong == null, "{0}", wrong);
    }

    static void StepFocus()
    {
        Action<string, string, Action<Strafer>> check = delegate(string id, string want, Action<Strafer> habit)
        {
            int named = 0;
            string say = "", other = "";
            for (int seed = 0; seed < 20; seed++)
            {
                Strafer p = Strafer.Of(2, seed);
                p.Beside = 0.3; p.AfterSpread = 12;
                habit(p);
                RunAnalysis a = Analyzer.Analyze(p.Play(New(id, 60, seed)));
                Finding top = a.Findings.Find(delegate(Finding f) { return !f.IsStrength; });
                if ((top == null ? null : top.Id) == want) { named++; say = top == null ? a.Findings[0].Detail : top.Detail; } else other += " " + (top == null ? "nothing" : top.Id);
                if (top != null) True(Lessons.Get(top.Id) != null && Coach.AfterRound(new Profile(), a)[0].FindingId == top.Id, "lesson and suggestion for {0}", top.Id);
            }
            Note("{0}, {1}: first in {2} of 20. {3}{4}", id, want ?? "nothing wrong", named, say, other == "" ? "" : " Otherwise" + other + ".");
            True(named >= 17, "{0}: {1} only {2} times", id, want, named);
        };
        foreach (string id in StepIds)
        {
            check(id, null, delegate(Strafer p) { });
            check(id, "step_early", delegate(Strafer p) { p.AfterMs = -20; p.AfterSpread = 15; });
            check(id, "step_again", delegate(Strafer p) { p.TapMs = 170; p.AfterMs = 70; });
            check(id, "step_late", delegate(Strafer p) { p.AfterMs = 330; p.AfterSpread = 40; });
            check(id, "step_slide", delegate(Strafer p) { p.TapMs = 0; });
            check(id, "step_beside", delegate(Strafer p) { p.Beside = 1.8; });
        }
        check("peek_out", "step_stay", delegate(Strafer p) { p.BackMs = 1100; });
        check("peek_out", "step_out", delegate(Strafer p) { p.ReactMs = 420; p.Spread = 40; p.AfterMs = 180; p.Beside = 1.0; p.AgainMs = 600; });
    }

    static void StepCourse()
    {
        for (int seed = 0; seed < 12; seed++)
        {
            string id = StepIds[seed % 2];
            RunRecord r = Strafer.Of(seed % 3, seed).Play(New(id, 60, seed));
            int[] c = Course.Of(r, Analyzer.Analyze(r).Score);
            True(c != null, "seed {0} has a course", seed);
            for (int t = 0; t < c.Length - 1; t++)
            {
                int won = 0;
                double points = 0;
                foreach (TargetTrack g in r.Targets) if (g.Killed && g.EndT <= t) { won++; points += 100 - 50 * (g.EndT - g.VisibleT) / 1.4; }
                foreach (ClickEvent e in r.Clicks) if (!e.Hit && e.T <= t) points -= 25;
                if (id == "peek_out") True(Math.Abs(c[t] - Math.Max(0, points)) <= 1, "seed {0} at {1} s: {2}, by hand {3}", seed, t, c[t], points);
                else True(c[t] / 100 == won, "seed {0} at {1} s: {2}, won by hand {3}", seed, t, c[t], won);
            }
        }
    }

    static void StepFiles()
    {
        string dir = Folder("steps");
        try
        {
            Store s = new Store(dir);
            foreach (string id in StepIds)
            {
                RunRecord r = Named(Strafer.Of(0, 4).Play(New(id, 60, 4)), "r" + id.Replace("_", ""));
                True(r.Keys.Count > 60, "keys: {0}", r.Keys.Count);
                s.SaveRun(r);
                RunRecord back = s.LoadRun(r.Id);
                Same(r, back, id);
                RunAnalysis a = Analyzer.Analyze(r), b = Analyzer.Analyze(back);
                True(a.Score == b.Score && a.Steps.LateMs == b.Steps.LateMs && a.Findings.Count == b.Findings.Count && a.Flicks.Count == 0, "same analysis");
                Note("{0}: {1} keys, file {2} KB", id, r.Keys.Count, new FileInfo(Directory.GetFiles(dir, r.Id + "*", SearchOption.AllDirectories)[0]).Length / 1024);
            }
        }
        finally { Directory.Delete(dir, true); }
        foreach (string id in StepIds)
            foreach (double scale in new double[] { 0.4, 2.5 })
            {
                RunOptions o = new RunOptions(); o.Style.SpeedScale = scale; o.Style.SizeScale = scale;
                RunRecord r = Strafer.Of(1, 3).Play(Scenarios.Create(id, 60, 3, GameId.Valorant, o));
                True(!Scenarios.IsRanked(r) && r.Rounds == Scenarios.Get(id).Rounds, "own speed: ends, not ranked");
            }
        for (int seed = 0; seed < 40; seed++)
        {
            // Left early at any moment, also in the middle of a round
            string id = StepIds[seed % 2];
            Strafer p = Strafer.Of(1, seed);
            p.Play(New(id, 60, seed));
            IScenarioRun run = New(id, 60, seed);
            double stop = 0.3 + 0.9 * seed;
            foreach (double[] e in p.Script)
            {
                if (e[1] > stop) break;
                if (e[0] == 1) run.OnMouse(e[1], (float)e[2], (float)e[3]); else if (e[0] == 2) run.OnClick(e[1], (float)e[2], (float)e[3]); else run.OnKeys(e[1], (int)e[2]);
            }
            RunRecord r = run.Finish();
            RunAnalysis a = Analyzer.Analyze(r);
            True(a.Rounds.Played == run.RoundsDone && a.Steps.Rounds.Count == run.RoundsDone, "rounds");
            Near(a.Score, run.LiveScore, 0, "left early");
        }
    }
}
