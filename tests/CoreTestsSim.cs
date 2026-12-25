// A made-up player whose mistakes are chosen by dice before the movement is made, so the truth never comes from the
// analyzer. It only sees what a real player sees: live targets.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

public class SimTruth
{
    public int TargetId;
    public FlickClass Class;
    public double Along, Across, MoveT, Distance, Direction;
    /// <summary>Shot at and left for another target / hit after another one was given up / shot while still moving.</summary>
    public bool GaveUp, AfterGivingUp, Moving;
}

public class SimPlayer
{
    public double Over = 0.1, Under = 0.1, Off = 0.05;     // share of first movements
    public Func<double, double, double> OverAt;            // optional: distance, direction -> overshoot share
    public double ReactionMs = 230, ReactionSpread = 25;
    public double PauseMin = 0, PauseMax = 80, DwellMs = 70;
    public double Slow = 1;
    public double EarlyClick;                              // chance of a shot before the correction
    public double LagMs = 100, LeadDeg, TremorDeg, TremorHz = 9, Wander = 0.2;
    public double HandTremorDeg, JitterShare;              // tremble while flicking; uneven report times
    public double PollHz = 1000, DegPerCount = 0.0133;     // 1600 DPI, Valorant 0.19
    public List<SimTruth> Truth = new List<SimTruth>();
    public double StopShort, StopAt = 0.5;                // share of movements that stop at this part of the way, rest, and go on
    public double ShootMoving;                             // share of clean movements shot as soon as the crosshair is on the target
    public double GiveUp;                                  // with several targets: share shot at beside the edge and then left for another
    public Func<double, double[]> At;                       // optional: distance -> extra share too far, too short, extra time
    public double SlowWide;                                // how much longer a movement of 25 degrees or more takes
    public double MinReaction = 0.12;
    public double FalseStart, WrongShot;                   // chance per try to click before the signal, per wrong target to shoot it
    public double HeightError;                             // how far too high the crosshair waits beside an edge
    public double BodyShare;                               // enemies with a body: share aimed at the chest instead of the head
    public double SlowLeftMs;                              // hesitates this much longer when the target is to the left
    public List<double> Answers = new List<double>();      // reaction test: ms from the first moment it showed to the click
    public Action<ScenarioInfo> OnPart;                    // optional: told what is played next, to change the player's habits
    public List<double[]> Script;                          // optional: every input as {kind, t, yaw, pitch}

    readonly Random dice;
    public SimPlayer(int seed) { dice = new Random(seed); }

    double R(double a, double b) { return a + (b - a) * dice.NextDouble(); }
    double Normal() { return Math.Sqrt(-2 * Math.Log(1 - dice.NextDouble())) * Math.Cos(2 * Math.PI * dice.NextDouble()); }
    static double Jerk(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * x * (10 - 15 * x + 6 * x * x); }

    public RunRecord Play(IScenarioRun run)
    {
        if (run.Info.Walk == 2) return Clearer.Of(ReactionMs > 300 ? 0 : 1, dice.Next()).Play(run);
        if (run.Info.Walk > 0) return Strafer.Of(ReactionMs > 300 ? 0 : 1, dice.Next()).Play(run);
        LiveTarget[] live = new LiveTarget[4];
        double yaw = 0, pitch = 0;                          // where the hand is
        long cx = 0, cy = 0;                                // counts sent
        int plan = -1, seen = -1;
        Occluder[] walls = new Occluder[run.GetOccluders(new Occluder[8])];
        bool fresh = run.Info.Rounds > 0 || run.Info.Id == "one_tap", holds = run.Info.Id == "angle_hold" || run.Info.IsPeek, presses = run.Info.Id == "react_simple";
        Dictionary<int, bool> fooled = new Dictionary<int, bool>();
        int waiting = -1;
        ScenarioInfo part = null;
        double press = -1, answer = -1, restAt = -1;
        double edge = holds && walls.Length == 1 ? (walls[0].YawRight < 30 ? walls[0].YawRight + 1 : walls[0].YawLeft - 1) : 0;
        // What is left of the last movement when it was shot on the way: the hand cannot stop dead.
        double kx = 0, ky = 0, k0 = 0, k1 = 1;
        int avoid = -1;
        bool giving = false, moveShot = false, after = false;
        double t0 = 0, t1 = 0, t2 = 0, t3 = 0, shot = 0, early = 0;
        double ax = 0, ay = 0, bx = 0, by = 0, ex = 0, ey = 0;
        bool started = false, scoped = false, low = false;
        double slower = 0;
        double scopeAt = -1;
        List<double> ht = new List<double>(), hx = new List<double>(), hy = new List<double>();
        int follow = -1, tail = 0;
        double followStart = 0;
        double p1 = R(0, 6), p2 = R(0, 6), p3 = R(0, 6), p4 = R(0, 6);

        for (long k = 1; !run.Finished; k++)
        {
            double t = (k + JitterShare * (dice.NextDouble() - 0.5)) / PollHz;
            run.Advance(t);
            int n = run.GetTargets(live);
            if (n > 0 && live[0].State == TargetState.Waiting && live[0].Id != waiting && press < 0)
            {
                bool all = true;
                for (int i = 0; i < n; i++) all &= live[i].State == TargetState.Waiting;
                if (all) { waiting = live[0].Id; if (dice.NextDouble() < FalseStart) press = t + R(0.2, 0.7); }
            }
            // A target behind a wall is not there for the player until some part of it shows.
            if (run.Info.Fight > 0)
            {
                int shown = 0;
                for (int i = 0; i < n; i++) if (live[i].State != TargetState.Waiting && Shows(live[i], walls)) live[shown++] = live[i];
                n = shown;
            }
            else if (run.GetOccluders(walls) > 0 && n > 0 && live[0].Id != seen) { if (Shows(live[0], walls)) seen = live[0].Id; else n = 0; }
            // Only what may be shot is worth moving to, or what fools the player.
            int keep = 0;
            for (int i = 0; i < n; i++)
            {
                bool want = live[i].State == TargetState.Normal || live[i].State == TargetState.Go;
                if (live[i].State == TargetState.Leave)
                {
                    if (!fooled.ContainsKey(live[i].Id)) fooled[live[i].Id] = dice.NextDouble() < WrongShot;
                    want = fooled[live[i].Id];
                }
                if (want) live[keep++] = live[i];
            }
            n = keep;
            if (press > 0 && t >= press)
            {
                press = -1;
                run.OnClick(t, (float)(cx * DegPerCount), (float)(cy * DegPerCount));
                Log(2, t, (float)(cx * DegPerCount), (float)(cy * DegPerCount));
            }
            if (presses)
            {
                if (n == 0) { answer = -1; continue; }
                if (answer < 0) { answer = t + Math.Max(0.12, (ReactionMs + ReactionSpread * Normal()) / 1000); Answers.Add((answer - t) * 1000); }
                if (t < answer) continue;
                answer = 1e9;
                run.OnClick(t, (float)(cx * DegPerCount), (float)(cy * DegPerCount));
                Log(2, t, (float)(cx * DegPerCount), (float)(cy * DegPerCount));
                continue;
            }
            int at = -1;
            for (int i = 0; i < n; i++) if (live[i].Id == plan) at = i;
            bool moving = n > 0 && (run.Info.IsTracking || run.Current.IsTracking);
            if (OnPart != null && part != run.Current) { part = run.Current; OnPart(part); }
            if (run.Info.IsScoped && !scoped && scopeAt < 0) scopeAt = t + 0.05;
            if (scopeAt > 0 && t >= scopeAt) { scoped = true; scopeAt = -1; run.OnScope(t, true); Log(4, t, 0, 0); }

            if (moving)
            {
                plan = -1;
                if (follow < 0) { followStart = t; ht.Clear(); hx.Clear(); hy.Clear(); tail = 0; ax = yaw; ay = pitch; }
                follow = live[0].Id;
                ht.Add(t); hx.Add(live[0].Yaw); hy.Add(live[0].Pitch);
                double then = t - LagMs / 1000;
                while (tail + 1 < ht.Count && ht[tail + 1] <= then) tail++;
                int prev = Math.Max(0, tail - (int)(PollHz * 0.008) - 1);
                double vx = hx[tail] - hx[prev], vy = hy[tail] - hy[prev], v = Math.Sqrt(vx * vx + vy * vy);
                double gx = hx[tail], gy = hy[tail];
                if (v > 0) { gx += LeadDeg * vx / v; gy += LeadDeg * vy / v; }
                gx += Wander * (Math.Sin(4.1 * t + p1) + Math.Sin(2.3 * t + p2));
                gy += Wander * (Math.Sin(3.7 * t + p3) + Math.Sin(1.9 * t + p4));
                gx += TremorDeg * Math.Sin(2 * Math.PI * TremorHz * t);
                double j = Jerk((t - followStart) / 0.25);      // gets onto the target first
                yaw = ax + (gx - ax) * j; pitch = ay + (gy - ay) * j;
            }
            else
            {
                follow = -1;
                if (n > 0 && at < 0)
                {
                    // A new plan: the nearest target
                    at = n > 1 && live[0].Id == avoid ? 1 : 0;
                    for (int i = 0; i < n; i++) if (live[i].Id != avoid && Far(live[i], yaw, pitch) < Far(live[at], yaw, pitch)) at = i;
                    plan = live[at].Id;
                    low = live[at].Body && BodyShare > 0 && dice.NextDouble() < BodyShare;
                    slower = live[at].Yaw < yaw ? SlowLeftMs / 1000 : 0;
                    t0 = t + Math.Max(MinReaction, (ReactionMs + ReactionSpread * Normal()) / 1000);
                    started = false;
                    if (run.Info.IsScoped)
                    {
                        if (scoped) { run.OnScope(t, false); Log(3, t, 0, 0); scoped = false; }
                        scopeAt = t + 0.06;
                    }
                }
                if (holds && n == 0)
                {
                    if (restAt < 0) { restAt = t; ax = yaw; ay = pitch; }
                    double j = Jerk((t - restAt) / 0.35);
                    yaw = ax + (edge - ax) * j; pitch = ay + (HeightError - ay) * j;
                }
                else restAt = -1;
                if (n > 0 && t >= t0)
                {
                    LiveTarget g = live[at];
                    if (low) g.Pitch -= 3 * g.RadiusDeg;
                    double cos = Math.Cos(g.Pitch * Math.PI / 180);
                    if (!started)
                    {
                        started = true;
                        ax = (yaw - g.Yaw) * cos; ay = pitch - g.Pitch;
                        double d = Math.Sqrt(ax * ax + ay * ay), r = g.RadiusDeg;
                        SimTruth s = new SimTruth();
                        s.TargetId = g.Id; s.Distance = d; s.MoveT = t0;
                        double ux = d > 0 ? -ax / d : 1, uy = d > 0 ? -ay / d : 0;
                        s.Direction = Math.Atan2(uy, ux) * 180 / Math.PI;
                        double scale = Math.Max(0.15, Math.Min(1, d / 15)), u = dice.NextDouble();
                        double over = OverAt != null ? OverAt(d, s.Direction) : Over, under = Under, late = 0;
                        if (At != null) { double[] e = At(d); over += e[0]; under += e[1]; late = e[2]; }
                        double extra = R(0.3, 1.5) * scale;
                        if (u < over) { s.Class = FlickClass.Overshoot; s.Along = r + extra; s.Across = R(-0.3, 0.3) * r; }
                        else if (u < over + under) { s.Class = FlickClass.Undershoot; s.Along = -(r + extra); s.Across = R(-0.3, 0.3) * r; }
                        else if (u < over + under + Off)
                        {
                            s.Class = FlickClass.OffAxis; s.Along = R(-0.4, 0.4) * r;
                            s.Across = (dice.Next(2) == 0 ? -1 : 1) * (r + extra);
                        }
                        else { s.Class = FlickClass.Clean; s.Along = R(-0.5, 0.5) * r; s.Across = R(-0.4, 0.4) * r; }
                        double more = 0;
                        giving = GiveUp > 0 && n > 1 && avoid < 0 && dice.NextDouble() < GiveUp;
                        if (giving) { s.Class = FlickClass.Overshoot; s.Along = 1.4 * r; s.Across = 0; s.GaveUp = true; }
                        else if (StopShort > 0 && (1 - StopAt) * d > 1.3 * r && dice.NextDouble() < StopShort)
                        { s.Class = FlickClass.Undershoot; s.Along = -(1 - StopAt) * d; s.Across = 0; more = 0.09; }
                        moveShot = ShootMoving > 0 && s.Class == FlickClass.Clean && dice.NextDouble() < ShootMoving;
                        s.Moving = moveShot;
                        s.AfterGivingUp = after;
                        Truth.Add(s);
                        bx = ux * s.Along - uy * s.Across; by = uy * s.Along + ux * s.Across;
                        ex = R(-0.25, 0.25) * r; ey = R(-0.25, 0.25) * r;
                        t1 = t0 + (0.08 + 0.022 * Math.Log(d / r + 1, 2)) * Slow * (1 + SlowWide * Math.Min(1, d / 25) + late);
                        t2 = t1 + more + R(PauseMin, PauseMax) / 1000;
                        t3 = t2 + R(0.09, 0.14) * Slow;
                        if (s.Class == FlickClass.Clean || giving) { t3 = t2; ex = bx; ey = by; }
                        shot = t3 + slower + R(0.6, 1.4) * DwellMs / 1000;
                        early = s.Class != FlickClass.Clean && dice.NextDouble() < EarlyClick ? t1 : -1;
                    }
                    double j1 = Jerk((t - t0) / (t1 - t0)), j2 = t3 > t2 ? Jerk((t - t2) / (t3 - t2)) : 0;
                    double ox = ax + (bx - ax) * j1 + (ex - bx) * j2, oy = ay + (by - ay) * j1 + (ey - by) * j2;
                    ox += HandTremorDeg * Math.Sin(2 * Math.PI * TremorHz * t + p1); oy += HandTremorDeg * Math.Sin(2 * Math.PI * (TremorHz + 1.3) * t + p2);
                    yaw = g.Yaw + ox / cos; pitch = g.Pitch + oy;
                }
            }

            double rest = kx == 0 && ky == 0 ? 0 : 1 - Jerk((t - k0) / (k1 - k0));
            long nx = (long)Math.Round((yaw - kx * rest) / DegPerCount), ny = (long)Math.Round((pitch - ky * rest) / DegPerCount);
            if (nx != cx || ny != cy)
            {
                cx = nx; cy = ny;
                run.OnMouse(t, (float)(cx * DegPerCount), (float)(cy * DegPerCount));
                Log(1, t, (float)(cx * DegPerCount), (float)(cy * DegPerCount));
            }
            if (!moving && started && plan >= 0 && (n > 0 || !fresh))
            {
                bool now = t >= shot, soon = early > 0 && t >= early;
                if (moveShot && at >= 0 && t < t1 && rest == 0)
                {
                    LiveTarget g = live[at];
                    double c = Math.Cos(g.Pitch * Math.PI / 180), dx = (cx * DegPerCount - g.Yaw) * c, dy = cy * DegPerCount - g.Pitch;
                    if (dx * dx + dy * dy < 0.64 * g.RadiusDeg * g.RadiusDeg)
                    {
                        now = true;
                        if (run.OnClick(t, (float)(cx * DegPerCount), (float)(cy * DegPerCount)))
                        {
                            Log(2, t, (float)(cx * DegPerCount), (float)(cy * DegPerCount));
                            kx = (bx - ax) / c; ky = by - ay; k0 = t0; k1 = t1;
                            yaw = g.Yaw + bx / c; pitch = g.Pitch + by;
                            plan = -1; started = false; avoid = -1; after = false;
                            continue;
                        }
                    }
                }
                if (now || soon)
                {
                    bool hit = run.OnClick(t, (float)(cx * DegPerCount), (float)(cy * DegPerCount));
                    Log(2, t, (float)(cx * DegPerCount), (float)(cy * DegPerCount));
                    if (soon) early = -1;
                    if (hit) { plan = -1; started = false; avoid = -1; after = false; }
                    else if (now && giving) { avoid = plan; plan = -1; started = false; after = true; }
                    else if (now) shot = t + 0.15;
                }
            }
        }
        RunRecord rec = run.Finish();
        rec.PollingHz = PollHz;
        return rec;
    }

    void Log(double kind, double t, double yaw, double pitch) { if (Script != null) Script.Add(new double[] { kind, t, yaw, pitch }); }

    /// <summary>Looks at a grid of points over the target and asks for each whether it is on it and not behind a wall.</summary>
    public static bool Shows(LiveTarget g, Occluder[] walls)
    {
        if (walls.Length == 1 && walls[0].Spherical)
            return !SmokeCover.Hides(walls[0], g.Yaw, g.Pitch, g.RadiusDeg, g.Shape, g.Body);
        // All of it inside one wall: nothing to look for
        double wide = 2.2 * g.RadiusDeg;
        foreach (Occluder w in walls)
            if (g.Yaw - wide > w.YawLeft && g.Yaw + wide < w.YawRight && g.Pitch + wide < w.PitchTop && (g.Body ? -12.1 : g.Pitch - wide) > w.PitchBottom) return false;
        const int n = 40;
        double size = (g.Body ? 2 : 1.8) * g.RadiusDeg;
        if (g.Body)
            for (int i = -n; i <= n; i++)
            {
                double x = g.Yaw + size * i / n, y = g.Pitch - 1.65 * g.RadiusDeg;     // the widest place
                bool behind = false;
                foreach (Occluder w in walls) if (x >= w.YawLeft && x <= w.YawRight && y >= w.PitchBottom && y <= w.PitchTop) behind = true;
                if (!behind && Hit.OnBody(g.Yaw, g.Pitch, g.RadiusDeg, x, y)) return true;
            }
        for (int i = -n; i <= n; i++)
            for (int j = -n; j <= n; j += 4)
            {
                double x = g.Yaw + size * i / n, y = g.Pitch + size * j / n;
                bool behind = false;
                foreach (Occluder w in walls) if (x >= w.YawLeft && x <= w.YawRight && y >= w.PitchBottom && y <= w.PitchTop) behind = true;
                if (!behind && Hit.Contains(g.Shape, g.Yaw, g.Pitch, g.RadiusDeg, x, y)) return true;
            }
        return false;
    }

    static double Far(LiveTarget g, double yaw, double pitch)
    {
        double a = g.Yaw - yaw, b = g.Pitch - pitch;
        return a * a + b * b;
    }
}
