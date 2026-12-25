// Tests for the drill with rooms. What can be seen, and where the player may stand, is worked out here once more by walking
// along every line in small steps, not with the formulas of the drill.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;

/// <summary>Walks through the rooms by the way of each room, with known habits.</summary>
public class Clearer
{
    /// <summary>From the first sight of somebody until the keys change, how long after standing the shot comes, the next one after a miss.</summary>
    public double ReactMs = 260, Spread = 40, AfterMs = 110, AfterSpread = 50, AgainMs = 280;
    /// <summary>Time constant of a turn, and how long an empty corner is looked at.</summary>
    public double TurnMs = 65, CheckMs = 200;
    /// <summary>How far beside the middle the first shot goes, in head radii.</summary>
    public double Beside = 1.3;
    /// <summary>Never looks at this kind of corner.</summary>
    public CornerPlace? Skip;
    /// <summary>Walks straight into the room first, and looks at the corners beside the door only then.</summary>
    public bool Rush;
    /// <summary>Never uses the opposite key and shoots at once.</summary>
    public bool Running;
    public readonly List<double[]> Script = new List<double[]>();
    readonly Random dice;
    public Clearer(int seed) { dice = new Random(seed); }

    public static Clearer Of(int kind, int seed)
    {
        Clearer p = new Clearer(seed);
        if (kind == 0) { p.ReactMs = 380; p.Spread = 80; p.AfterMs = 230; p.AfterSpread = 110; p.AgainMs = 420; p.TurnMs = 110; p.CheckMs = 330; p.Beside = 1.9; }
        if (kind == 2) { p.ReactMs = 200; p.Spread = 20; p.AfterMs = 60; p.AfterSpread = 25; p.AgainMs = 210; p.TurnMs = 40; p.CheckMs = 120; p.Beside = 0.8; }
        return p;
    }

    double Normal() { return Math.Sqrt(-2 * Math.Log(1 - dice.NextDouble())) * Math.Cos(2 * Math.PI * dice.NextDouble()); }

    /// <summary>The keys that come closest to this direction in the world.</summary>
    public static int Toward(double dx, double dz, double yawDeg)
    {
        double a = (Math.Atan2(dx, dz) * 180 / Math.PI - yawDeg) / 45;
        int k = ((int)Math.Round(a) % 8 + 8) % 8;
        int[] keys = { 4, 6, 2, 10, 8, 9, 1, 5 };
        return keys[k];
    }

    public RunRecord Play(IScenarioRun run)
    {
        LiveTarget[] live = new LiveTarget[2];
        LiveWalk w;
        double yaw = 0, pitch = 0, x = 0, z = 0, since = 0, react = 0, shot = 0, ox = 0, oy = 0;
        int held = 0, room = -1, leg = 0;
        bool seen = false;
        for (int k = 1; !run.Finished; k++)
        {
            double t = k * 0.001;
            run.Advance(t);
            run.GetWalk(out w);
            double vx = (w.X - x) * 1000, vz = (w.Z - z) * 1000;
            x = w.X; z = w.Z;
            bool busy = run.RoundsDone < w.Open;
            if (busy && w.Open - 1 != room) { room = w.Open - 1; leg = 0; since = 0; seen = false; }
            double gx = 0, gz = RoomPlan.Start(w.Open + 1) - 0.8, wantYaw = Math.Atan2(gx - x, gz + 3 - z) * 180 / Math.PI, wantPitch = 0;
            int keys = 0;
            bool click = false;
            if (busy && run.GetTargets(live) > 0 && !Blind(w, room, live[0]) && (seen || Math.Abs(Off(live[0].Yaw - yaw)) < 48))
            {
                LiveTarget g = live[0];
                if (!seen)
                {
                    seen = true;
                    react = t + Math.Max(0.1, (ReactMs + Spread * Normal()) / 1000);
                    // Opposite-key stops take 80 ms at full speed plus a few ms if they turn during the brake.
                    shot = react + (Running ? 0.02 : 0.085 + Math.Max(0.01, (AfterMs + AfterSpread * Normal()) / 1000));
                    ox = Beside * Normal(); oy = 0.5 * Beside * Normal();
                }
                wantYaw = t < react ? yaw : g.Yaw + ox * g.RadiusDeg; wantPitch = t < react ? pitch : g.Pitch + oy * g.RadiusDeg;
                keys = held;
                if (t >= react)
                {
                    double v = Math.Sqrt(vx * vx + vz * vz);
                    keys = Running ? held : v > 1 ? Toward(-vx, -vz, yaw) : 0;
                }
                click = t >= shot && Math.Abs(Off(g.Yaw + ox * g.RadiusDeg - yaw)) < 0.4 * g.RadiusDeg + 0.1;
            }
            else if (busy)
            {
                double[] way = w.Plan.WayOf(room);
                RoomCorner[] c = w.Plan.CornersOf(room);
                int to = Rush && leg == 0 ? 1 : leg;
                double px = way[2 * to], pz = way[2 * to + 1];
                if (w.Plan.CellAt(z) <= room && z < RoomPlan.Start(room + 1) - 1.4) Next(w, room, out px, out pz);
                double far = Math.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z));
                if (far > 0.12) keys = Toward(px - x, pz - z, yaw);
                if (leg < 3)
                {
                    bool skip = Skip != null && c[leg].Place == Skip.Value;
                    bool runs = Rush && leg == 0 && z < way[3] - 0.3;
                    if (runs) wantYaw = 0;
                    else if (!skip) wantYaw = Math.Atan2(c[leg].X - x, c[leg].Z - z) * 180 / Math.PI;
                    bool looks = !runs && CoreTests.Looks(w, x, z, c[leg].X, c[leg].Z) && Math.Abs(Off(wantYaw - yaw)) < 5;
                    since = looks ? since + 1 : 0;
                    if (skip ? far < 0.3 : since > CheckMs) { leg++; since = 0; }
                }
            }
            else
            {
                seen = false;
                double sx, sz;
                Next(w, w.Open, out sx, out sz);
                if (Math.Abs(sx - x) > 0.12 || Math.Abs(sz - z) > 0.12) keys = Toward(sx - x, sz - z, yaw);
            }
            if (keys != held) { held = keys; run.OnKeys(t, keys); Script.Add(new double[] { 5, t, keys }); }
            double f = 1 - Math.Exp(-1 / TurnMs);
            yaw += Off(wantYaw - yaw) * f; pitch += (wantPitch - pitch) * f;
            run.OnMouse(t, (float)yaw, (float)pitch);
            Script.Add(new double[] { 1, t, yaw, pitch });
            if (!click) continue;
            Script.Add(new double[] { 2, t, yaw, pitch });
            if (!run.OnClick(t, (float)yaw, (float)pitch)) { shot = t + AgainMs / 1000; ox *= 0.4; oy *= 0.4; }
        }
        RunRecord r = run.Finish();
        r.PollingHz = 1000;
        return r;
    }

    /// <summary>Somebody at a place that this player never thinks of.</summary>
    bool Blind(LiveWalk w, int room, LiveTarget g)
    {
        if (Skip == null) return false;
        foreach (RoomCorner c in w.Plan.CornersOf(room)) if (c.Place == Skip.Value && c.X == g.X && c.Z == g.Z) return true;
        return false;
    }

    /// <summary>The next place on the way to the door of a room: along the good way of every room before it.</summary>
    static void Next(LiveWalk w, int door, out double x, out double z)
    {
        x = 0; z = RoomPlan.Start(door + 1) - 0.8;
        int here = w.Plan.CellAt(w.Z) - 1;
        if (here >= door || here < 0) return;
        double[] way = w.Plan.WayOf(here);
        double inside = w.Z - RoomPlan.Start(here + 1);
        // From the walls back to the middle first
        for (int i = 2; i < 8; i += 2) if (way[i + 1] > w.Z + 0.2) { x = way[i]; z = way[i + 1]; return; }
        x = 0; z = inside > 7.2 && Math.Abs(w.X) > 0.8 ? w.Z : RoomPlan.Start(here + 2) + (here + 1 < door ? 0.8 : -0.8);
    }

    public static double Off(double d) { return d - 360 * Math.Round(d / 360); }
}

public static partial class CoreTests
{
    static void CollectRooms(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "rooms: every corner can be opened on its own, in a good order", RoomLayouts);
        Add(l, "rooms: nobody walks through walls or gets stuck", RoomWalls);
        Add(l, "rooms: nobody sees or shoots through walls", RoomSight);
        Add(l, "rooms: how a room goes", RoomRules);
        Add(l, "rooms: the same at any frame rate", RoomFrames);
        Add(l, "rooms: the result finds the corners that were left open", RoomTruth);
        Add(l, "rooms: fair for slow, average and good players", RoomFair);
        Add(l, "rooms: one clear thing to work on", RoomFocus);
        Add(l, "rooms: saved, raced, left early, other sizes", RoomFiles);
    }

    static List<RoomBox> Solid(RoomPlan p, int shut, int open)
    {
        List<RoomBox> l = new List<RoomBox>();
        for (int i = 0; i < p.Cells; i++) l.AddRange(p.Boxes(i));
        for (int i = 0; i < p.Count; i++) if (i < shut || i >= open) l.Add(new RoomBox(-1.2, 1.2, 8 * i + 0.1, 8 * i + 0.2));
        return l;
    }

    static bool Inside(List<RoomBox> l, double x, double z, double wide)
    {
        foreach (RoomBox b in l) if (x + wide > b.X0 && x - wide < b.X1 && z + wide > b.Z0 && z - wide < b.Z1) return true;
        return false;
    }

    static bool Line(List<RoomBox> l, double x, double z, double tx, double tz)
    {
        int n = (int)Math.Ceiling(Math.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z)) / 0.02);
        for (int i = 0; i <= n; i++) if (Inside(l, x + (tx - x) * i / n, z + (tz - z) * i / n, 0)) return false;
        return true;
    }

    /// <summary>Somebody at (tx, tz) can be seen. sure: 1 yes, 0 no, -1 hardly to say, right at an edge.</summary>
    static int InView(List<RoomBox> l, double x, double z, double tx, double tz)
    {
        double dx = tx - x, dz = tz - z, far = Math.Sqrt(dx * dx + dz * dz);
        bool wide = false, slim = false;
        foreach (double half in new double[] { 0.28, 0.2 })
            for (int i = -1; i <= 1; i++)
                if (Line(l, x, z, tx + i * half * dz / far, tz - i * half * dx / far)) { if (half > 0.25) wide = true; else slim = true; }
        return wide && slim ? 1 : !wide && !slim ? 0 : -1;
    }

    internal static bool Looks(LiveWalk w, double x, double z, double tx, double tz)
    {
        return Line(Near(w), x, z, tx, tz);
    }

    static RoomPlan nearOf; static int nearShut, nearOpen, nearCell; static List<RoomBox> near;
    /// <summary>The boxes around the player: enough for one line of sight.</summary>
    static List<RoomBox> Near(LiveWalk w)
    {
        int cell = w.Plan.CellAt(w.Z);
        if (near != null && nearOf == w.Plan && nearShut == w.Shut && nearOpen == w.Open && nearCell == cell) return near;
        near = Solid(w.Plan, w.Shut, w.Open).FindAll(delegate(RoomBox b) { return b.Z1 > (Math.Min(cell, w.Open) - 3) * 8 && b.Z0 < Math.Max(cell + 2, w.Open + 1) * 8; });
        nearOf = w.Plan; nearShut = w.Shut; nearOpen = w.Open; nearCell = cell;
        return near;
    }

    static RoomPlan PlanOf(int seed) { LiveWalk w; New("rooms", 60, seed).GetWalk(out w); return w.Plan; }

    static void RoomLayouts()
    {
        RoomPlan p = PlanOf(1);
        True(p.Count == 16 && p.Cells == 18, "rooms");
        HashSet<int> kinds = new HashSet<int>();
        string wrong = "";
        for (int room = 0; room < p.Count; room++)
        {
            if (!kinds.Add(p.LayoutOf(room))) continue;
            List<RoomBox> l = Solid(p, room, room + 1).FindAll(delegate(RoomBox b) { return b.Z1 > 8 * room - 9 && b.Z0 < 8 * room + 9; });
            RoomCorner[] c = p.CornersOf(room);
            double[] way = p.WayOf(room);
            double x = 0, z = 8 * room - 1.5, gone = 0;
            double[] at = { -1, -1, -1 };
            foreach (RoomCorner k in c) { True(!Inside(l, k.X, k.Z, 0.3), "layout {0}: room to stand", p.LayoutOf(room)); }
            for (int leg = 0; leg < 4; leg++)
            {
                double dx = way[2 * leg] - x, dz = way[2 * leg + 1] - z, far = Math.Sqrt(dx * dx + dz * dz);
                for (double s = 0; s < far; s += 0.02, gone += 0.02)
                {
                    double nx = x + dx * s / far, nz = z + dz * s / far;
                    if (Inside(l, nx, nz, 0.29)) wrong += string.Format(" layout {0}: the way hits a wall at {1:0.0}, {2:0.0}.", p.LayoutOf(room), nx, nz - 8 * room);
                    for (int i = 0; i < 3; i++) if (at[i] < 0 && InView(l, nx, nz, c[i].X, c[i].Z) != 0) at[i] = gone;
                }
                x = way[2 * leg]; z = way[2 * leg + 1];
                if (leg < 3 && !Line(l, x, z, c[leg].X, c[leg].Z)) wrong += string.Format(" layout {0}: corner {1} not in view from its place.", p.LayoutOf(room), leg);
            }
            // The next door is reached in a straight line
            for (double s = 0; s < 1; s += 0.02) if (Inside(l.FindAll(delegate(RoomBox b) { return b.Z0 < 8 * room + 8; }), x + (0 - x) * s, z + (8 * room + 7.6 - z) * s, 0.29)) { wrong += " layout " + p.LayoutOf(room) + ": no way to the door."; break; }
            Note("layout {0}: {1} at {2:0.0} m, {3} at {4:0.0} m, {5} at {6:0.0} m", p.LayoutOf(room), c[0].Place, at[0], c[1].Place, at[1], c[2].Place, at[2]);
            if (!(at[0] > 0 && at[1] > at[0] + 0.3 && at[2] > at[1] + 0.3)) wrong += " layout " + p.LayoutOf(room) + ": corners open together.";
        }
        True(kinds.Count == 8, "all kinds");
        True(wrong == "", "{0}", wrong);
        for (int seed = 0; seed < 30; seed++)
        {
            RoomPlan q = PlanOf(seed);
            int[] n = new int[8];
            for (int i = 0; i < 16; i++) n[q.LayoutOf(i)]++;
            foreach (int k in n) True(k == 2, "every kind twice");
        }
    }

    static void RoomWalls()
    {
        for (int seed = 0; seed < 30; seed++)
        {
            // Runs around without any plan, always at full speed
            Random dice = new Random(seed);
            IScenarioRun run = New("rooms", 60, seed);
            double yaw = 0, turn = 0;
            LiveWalk w;
            List<RoomBox> l = null;
            int shut = -1, open = -1;
            for (int k = 1; k < 60000 && !run.Finished; k++)
            {
                double t = k * 0.001;
                if (k % 150 == 1) { run.OnKeys(t, dice.Next(1, 16)); turn = dice.Next(3) == 0 ? 0.5 * (dice.NextDouble() - 0.5) : 0; }
                run.OnMouse(t, (float)(yaw += turn), 0);
                run.Advance(t);
                run.GetWalk(out w);
                if (w.Shut != shut || w.Open != open) { shut = w.Shut; open = w.Open; l = Solid(w.Plan, shut, open); }
                if (k % 7 == 0) True(!Inside(l, w.X, w.Z, 0.29), "seed {0} at {1} s: inside a wall at {2}, {3}", seed, t, w.X, w.Z);
            }
        }
        // Along a wall: at an angle of 45 degrees the player slides on with that part of the speed, past the door frame too
        IScenarioRun s = New("rooms", 60, 2);
        LiveWalk a, b;
        s.OnMouse(0.001, 90, 0); s.OnKeys(0.001, MoveKeys.Forward); s.Advance(1.2); s.GetWalk(out a);
        Near(a.X, 4.2, 1e-6, "stopped by the wall"); True(!a.Exact, "running against a wall is not standing");
        s.OnMouse(1.2, 135, 0); s.Advance(1.4); s.GetWalk(out a); s.Advance(1.5); s.GetWalk(out b);
        Near(a.Z - b.Z, 0.1 * 5.4 * Math.Sqrt(0.5), 0.01, "slides along the wall");
        True(b.X == a.X, "without shaking");
        // Into every corner, and out again at once
        s.OnMouse(1.5, 45, 0); s.Advance(3); s.GetWalk(out a);
        s.OnKeys(3, MoveKeys.Back); s.Advance(3.5); s.GetWalk(out b);
        True(a.X - b.X > 1 && a.Z - b.Z > 1, "out of the corner: {0}, {1}", a.X - b.X, a.Z - b.Z);
        // Same speed in every direction, and the same stop as with A and D
        foreach (int keys in new int[] { 4, 5, 6, 8 })
        {
            IScenarioRun v = New("rooms", 60, 2);
            v.OnKeys(0, keys == 4 || keys == 5 || keys == 6 ? 8 : 4); v.Advance(0.2);
            v.OnKeys(0.2, keys); v.Advance(0.45); v.GetWalk(out a); v.Advance(0.46); v.GetWalk(out b);
            Near(Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z)), 0.054, 0.003, "speed with keys " + keys);
        }
        IScenarioRun e = New("rooms", 60, 2);
        e.OnKeys(0, 8); e.Advance(0.2); e.OnKeys(0.2, 4);
        e.Advance(0.2795); e.GetWalk(out a); True(!a.Exact, "not yet"); e.Advance(0.2805); e.GetWalk(out a); True(a.Exact, "stands after 80 ms with the opposite key");
    }

    static void RoomSight()
    {
        int looks = 0, visible = 0, edge = 0, shots = 0;
        LiveTarget[] live = new LiveTarget[2];
        for (int seed = 0; seed < 24; seed++)
        {
            Clearer p = Clearer.Of(seed % 3, seed);
            p.Rush = seed % 4 == 1; p.Beside = 9;       // rarely hits, so there is a lot to see
            IScenarioRun run = New("rooms", 60, seed), again = New("rooms", 60, seed);
            p.Play(run);
            int n = 0;
            LiveWalk w = new LiveWalk();
            foreach (double[] e in p.Script)
            {
                if (e[0] == 5) again.OnKeys(e[1], (int)e[2]); else if (e[0] == 2) again.OnClick(e[1], (float)e[2], (float)e[3]); else again.OnMouse(e[1], (float)e[2], (float)e[3]);
                if (e[0] != 1 || ++n % 40 != 0) continue;
                again.Advance(e[1]);
                again.GetWalk(out w);
                bool shown = again.GetTargets(live) > 0;
                if (again.RoundsDone >= w.Open) { True(!shown, "nobody between two rooms"); continue; }
                double ex = 0, ez = 0;
                RoomsRun inner = (RoomsRun)again;
                foreach (CornerResult c in inner.SeenIn(w.Open - 1)) if (c.Enemy) { ex = c.X; ez = c.Z; }
                int want = InView(Near(w), w.X, w.Z, ex, ez);
                looks++;
                if (want < 0) { edge++; continue; }
                True(shown == (want == 1), "seed {0} at {1}: shown {2}, by hand {3}, from {4}, {5} to {6}, {7}", seed, e[1], shown, want, w.X, w.Z, ex, ez);
                if (!shown) continue;
                visible++;
                Near(live[0].X, ex, 1e-9, "place"); Near(live[0].Yaw, Math.Atan2(ex - w.X, ez - w.Z) * 180 / Math.PI, 0.01, "direction");
                Near(Math.Tan(live[0].RadiusDeg * Math.PI / 180) * Math.Sqrt((ex - w.X) * (ex - w.X) + (ez - w.Z) * (ez - w.Z)), 0.126, 0.002, "as large as it is far away");
            }
        }
        // Bullets: around the edge of a wall the enemy can be hit exactly where the line is free
        for (int seed = 0; seed < 60; seed++)
            for (int part = -4; part <= 4; part++)
            {
                IScenarioRun run = New("rooms", 60, seed);
                LiveWalk w;
                run.GetWalk(out w);
                double t = 0.5;
                run.Advance(t); run.GetWalk(out w);
                double[] way = w.Plan.WayOf(0);
                for (; t < 4 && run.GetTargets(live) == 0; t += 0.001)
                {
                    run.GetWalk(out w);
                    int leg = w.Z < way[1] - 0.1 ? 0 : w.Z < way[3] - 0.1 ? 1 : w.Z < way[5] - 0.1 ? 2 : 3;
                    run.OnKeys(t, Clearer.Toward(way[2 * leg] - w.X, way[2 * leg + 1] - w.Z, 0)); run.Advance(t);
                }
                if (t >= 4) continue;
                run.OnKeys(t, 0); run.Advance(t += 0.2);
                if (run.GetTargets(live) == 0) continue;
                run.GetWalk(out w);
                double far = Math.Sqrt((live[0].X - w.X) * (live[0].X - w.X) + (live[0].Z - w.Z) * (live[0].Z - w.Z));
                double off = part / 4.4 * 0.2, yaw = live[0].Yaw + Math.Atan(off / far) * 180 / Math.PI, pitch = -Math.Atan(0.35 / far) * 180 / Math.PI;
                double s = Math.Sin(yaw * Math.PI / 180), c = Math.Cos(yaw * Math.PI / 180), reach = far - 0.03;
                bool free = Line(Near(w), w.X, w.Z, w.X + s * reach, w.Z + c * reach);
                // Within a centimetre of an edge both answers are fine
                if (Line(Near(w), w.X + 0.01 * c, w.Z - 0.01 * s, w.X + s * reach + 0.01 * c, w.Z + c * reach - 0.01 * s) != free || Line(Near(w), w.X - 0.01 * c, w.Z + 0.01 * s, w.X + s * reach - 0.01 * c, w.Z + c * reach + 0.01 * s) != free) continue;
                shots++;
                True(run.OnClick(t, (float)yaw, (float)pitch) == free, "seed {0}, part {1}: free {2}", seed, part, free);
            }
        Note("{0} looks, enemy in view in {1}, {2} right at an edge; {3} shots", looks, visible, edge, shots);
        True(looks > 5000 && visible > 500 && edge < 0.1 * looks && shots > 200, "enough");
    }

    static void RoomRules()
    {
        LiveTarget[] live = new LiveTarget[2];
        LiveWalk w;
        // Nobody plays: every room is lost and it ends
        RunRecord idle = Nobody("rooms", 2, new RunOptions());
        RunAnalysis ia = Analyzer.Analyze(idle);
        True(idle.Rounds == 16 && ia.Score == 0 && idle.Duration < 185, "ends after {0} s", idle.Duration);
        True(ia.Rooms != null && ia.Rooms.Rooms.Count == 16, "still analysed");
        IScenarioRun run = New("rooms", 60, 4);
        run.GetWalk(out w); True(w.Open == 0 && w.Z == -2.5, "starts in front of a closed door");
        run.Advance(0.5); run.GetWalk(out w); True(w.Open == 1 && w.Shut == 0 && run.RoundsDone == 0, "the first door opens");
        // The enemy shoots after 1.4 s in view, and the next door opens
        RoomsRun inner = (RoomsRun)run;
        double t = 0.5;
        double[] way = w.Plan.WayOf(0);
        for (int leg = 0; run.GetTargets(live) == 0; t += 0.001)
        {
            True(t < 9, "never came into view");
            run.GetWalk(out w);
            double dx = way[2 * leg] - w.X, dz = way[2 * leg + 1] - w.Z;
            if (dx * dx + dz * dz < 0.02 && leg < 3) leg++;
            run.OnKeys(t, Clearer.Toward(dx, dz, 0)); run.Advance(t);
        }
        double seen = t;
        run.OnKeys(t, 0); run.Advance(seen + 1.38);
        True(run.RoundsDone == 0, "still time");
        run.Advance(seen + 1.41);
        True(run.RoundsDone == 1 && run.LastEnd == TryEnd.Shot && run.ShotAt > seen + 1.39, "they shot");
        run.Advance(seen + 2.5); run.GetWalk(out w);
        True(w.Open == 2 && w.Shut == 1, "the next door opens, and the one behind closes");
        True(run.LiveScore == 0, "no points");
        RunOptions o = new RunOptions(); o.HoldFire = true;
        True(!Scenarios.IsRanked(Nobody("rooms", 3, o)), "without shooting back not ranked");
        foreach (CornerResult c in inner.SeenIn(5)) True(c.OpenT == 0, "a closed room shows nothing");
    }

    static void RoomFrames()
    {
        for (int seed = 0; seed < 6; seed++)
        {
            Clearer p = Clearer.Of(seed % 3, seed);
            RunRecord want = p.Play(New("rooms", 60, seed));
            foreach (double frame in new double[] { 0.0021, 0.0069, 0.0333 })
            {
                IScenarioRun run = New("rooms", 60, seed);
                int at = 0;
                for (int k = 1; !run.Finished; k++)
                {
                    for (; at < p.Script.Count && p.Script[at][1] <= k * frame; at++)
                    {
                        double[] e = p.Script[at];
                        if (e[0] == 1) run.OnMouse(e[1], (float)e[2], (float)e[3]); else if (e[0] == 2) run.OnClick(e[1], (float)e[2], (float)e[3]); else run.OnKeys(e[1], (int)e[2]);
                    }
                    run.Advance(k * frame);
                }
                Same(want, run.Finish(), "frame of " + frame + " s");
            }
        }
    }

    /// <summary>The way of a run is read off the live run every ms; what was in view is worked out by hand.</summary>
    static void RoomTruth()
    {
        int corners = 0, open = 0, wide = 0, unsure = 0;
        for (int seed = 0; seed < 18; seed++)
        {
            Clearer p = Clearer.Of(seed % 3, seed);
            if (seed % 3 == 1) p.Skip = (CornerPlace)(seed / 3 % 4);
            p.Rush = seed % 3 == 2;
            RunRecord r = p.Play(New("rooms", 60, seed));
            RoomSummary s = Analyzer.Analyze(r).Rooms;
            True(s.Rooms.Count == r.Rounds, "every room");
            double[,] first = new double[16, 3], late = new double[16, 3], look = new double[16, 3], both = new double[16, 3];
            IScenarioRun run = New("rooms", 60, seed);
            double yaw = 0, pitch = 0;
            double[,] began = new double[16, 3];
            int at = 0;
            LiveWalk w;
            for (int k = 1; k * 0.001 <= r.Duration; k++)
            {
                double t = k * 0.001;
                for (; at < p.Script.Count && p.Script[at][1] < t - 1e-9; at++)
                {
                    double[] e = p.Script[at];
                    if (e[0] == 1) { run.OnMouse(e[1], (float)e[2], (float)e[3]); yaw = e[2]; pitch = e[3]; } else if (e[0] == 2) run.OnClick(e[1], (float)e[2], (float)e[3]); else run.OnKeys(e[1], (int)e[2]);
                }
                run.Advance(t);
                if (k % 5 != 0) continue;
                run.GetWalk(out w);
                int room = w.Open - 1;
                if (room < 0 || run.RoundsDone >= w.Open) continue;
                int waiting = 0;
                for (int i = 0; i < 3; i++)
                {
                    RoomCorner c = w.Plan.CornersOf(room)[i];
                    if (look[room, i] > 0) continue;
                    int v = InView(Near(w), w.X, w.Z, c.X, c.Z);
                    if (v != 0 && first[room, i] == 0) first[room, i] = t;
                    if (v == 1 && late[room, i] == 0) late[room, i] = t;
                    if (v == 0) { began[room, i] = 0; continue; }
                    if (Math.Abs(Clearer.Off(Math.Atan2(c.X - w.X, c.Z - w.Z) * 180 / Math.PI - yaw)) <= 9 && Math.Abs(pitch) <= 12)
                    {
                        if (began[room, i] == 0) began[room, i] = t;
                        if (t - began[room, i] >= 0.05) look[room, i] = began[room, i];
                    }
                    else { began[room, i] = 0; waiting |= 1 << i; }
                }
                for (int i = 0; i < 3; i++) if ((waiting >> i & 1) != 0 && waiting != 1 << i) both[room, i] += 0.005;
            }
            for (int n = 0; n < r.Rounds; n++)
                for (int i = 0; i < 3; i++)
                {
                    CornerResult c = s.Rooms[n].Corners[i];
                    double end = r.Targets[n].EndT;
                    if (first[n, i] == 0) { True(c.OpenT == 0 || end - c.OpenT < 0.02, "seed {0} room {1}: never in view", seed, n); continue; }
                    // How long it waited, at least and at most: at an edge "in view" can be a few steps earlier or later
                    double until = look[n, i] > 0 ? look[n, i] : end, most = until - first[n, i], least = late[n, i] == 0 ? 0 : until - late[n, i];
                    corners++;
                    if (Math.Abs(most - 1) < 0.03 || Math.Abs(least - 1) < 0.03 || (most > 1) != (least > 1)) unsure++;
                    else if (c.Wide && look[n, i] > 0) True(!c.LeftOpen, "one mistake, not two");
                    else True(c.LeftOpen == most > 1, "seed {0} room {1} corner {2}: {3}, waited {4:0.00} to {5:0.00} s", seed, n, i, c.LeftOpen, least, most);
                    if (c.LeftOpen) open++;
                    if (c.Wide) { wide++; True(both[n, i] > 0.2, "seed {0} room {1} corner {2}: together with another one for {3} s", seed, n, i, both[n, i]); }
                }
        }
        Note("{0} corners, {1} left open, {2} too wide, {3} too close to say", corners, open, wide, unsure);
        True(corners > 500 && open > 25 && wide > 25 && unsure < 0.08 * corners, "enough of everything");
    }

    static void RoomFair()
    {
        string[] names = { "slow", "average", "good" };
        const int runs = 24;
        ScenarioInfo info = Scenarios.Get("rooms");
        double[] won = new double[3], skill = new double[3], secs = new double[3];
        for (int k = 0; k < 3; k++)
        {
            double ms = 0, open = 0, wide = 0, corners = 0;
            for (int seed = 0; seed < runs; seed++)
            {
                IScenarioRun run = New("rooms", 60, seed);
                RunRecord r = Clearer.Of(k, seed).Play(run);
                RunAnalysis a = Analyzer.Analyze(r);
                RunSummary s = Analyzer.Summarize(r, a);
                Near(a.Score, run.LiveScore, 0, "live score");
                True(s.Ranked && a.Score <= info.MaxScore && s.Rounds == 16 && s.Corners == a.Rooms.Corners, "ranked");
                won[k] += (double)s.Won / runs; skill[k] += s.SkillScore / runs; secs[k] += r.Duration / runs; ms += a.Rounds.AverageMs / runs;
                open += (double)a.Rooms.LeftOpen / runs; wide += (double)a.Rooms.Wide / runs; corners += (double)a.Rooms.Corners / runs;
            }
            Note("{0}: {1:0.0} of 16 rooms, {2:0} ms, skill {3:0}, {4:0} s, {5:0.0} corners, {6:0.0} left open, {7:0.0} too wide", names[k], won[k], ms, skill[k], secs[k], corners, open, wide);
        }
        True(won[0] > 3 && won[1] > won[0] && won[2] >= won[1] - 0.4, "rooms won");
        True(skill[1] > 38 && skill[1] < 62 && skill[0] < skill[1] - 8 && skill[2] > skill[1] + 8 && skill[2] < 95, "an average player should be around 50");
        True(Math.Abs(secs[1] - info.DefaultSeconds) < 0.2 * info.DefaultSeconds, "usual length: {0}", secs[1]);
    }

    static void RoomFocus()
    {
        Action<string, Action<Clearer>, string> check = delegate(string want, Action<Clearer> habit, string word)
        {
            int named = 0;
            string say = "", other = "";
            for (int seed = 0; seed < 16; seed++)
            {
                Clearer p = Clearer.Of(2, seed);
                p.Beside = 0.4;
                habit(p);
                RunAnalysis a = Analyzer.Analyze(p.Play(New("rooms", 60, seed)));
                Finding top = a.Findings.Find(delegate(Finding f) { return !f.IsStrength; });
                if ((top == null ? null : top.Id) == want) { named++; say = top == null ? a.Findings.Count > 0 ? a.Findings[0].Detail : "" : top.Detail; if (word != null) True(top.Detail.Contains(word), "names the corner: {0}", top.Detail); }
                else other += " " + (top == null ? "nothing" : top.Id);
                if (top != null) True(Lessons.Get(top.Id) != null && Coach.AfterRound(new Profile(), a)[0].FindingId == top.Id, "lesson and suggestion for {0}", top.Id);
            }
            Note("{0}: first in {1} of 16. {2}{3}", want ?? "nothing wrong", named, say, other == "" ? "" : " Otherwise" + other + ".");
            True(named >= 13, "{0} only {1} times", want, named);
        };
        check(null, delegate(Clearer p) { }, null);
        check("room_open", delegate(Clearer p) { p.Skip = CornerPlace.Left; }, "left of the door");
        check("room_open", delegate(Clearer p) { p.Skip = CornerPlace.Box; }, "behind the box");
        check("room_wide", delegate(Clearer p) { p.Rush = true; }, null);
        check("room_moving", delegate(Clearer p) { p.Running = true; }, null);
        check("room_late", delegate(Clearer p) { p.ReactMs = 700; p.AfterMs = 900; }, null);
        check("room_beside", delegate(Clearer p) { p.Beside = 3.4; }, null);
    }

    static void RoomFiles()
    {
        string dir = Folder("rooms");
        try
        {
            Store s = new Store(dir);
            RunRecord r = Named(Clearer.Of(1, 4).Play(New("rooms", 60, 4)), "rrooms");
            s.SaveRun(r);
            RunRecord back = s.LoadRun(r.Id);
            Same(r, back, "rooms");
            RunAnalysis a = Analyzer.Analyze(r), b = Analyzer.Analyze(back);
            True(a.Score == b.Score && a.Rooms.Corners == b.Rooms.Corners && a.Rooms.LookMs == b.Rooms.LookMs && a.Flicks.Count == 0, "same analysis");
            Note("{0} keys, file {1} KB", r.Keys.Count, new FileInfo(Directory.GetFiles(dir, r.Id + "*", SearchOption.AllDirectories)[0]).Length / 1024);
            // Rules of another version: the score stays, the corners are not guessed
            back.Rules = 99;
            RunAnalysis old = Analyzer.Analyze(back);
            True(old.Rooms == null && old.Score == a.Score, "other rules");
        }
        finally { Directory.Delete(dir, true); }
        for (int seed = 0; seed < 6; seed++)
        {
            RunRecord r = Clearer.Of(seed % 3, seed).Play(New("rooms", 60, seed));
            int[] c = Course.Of(r, Analyzer.Analyze(r).Score);
            True(c != null && c[c.Length - 1] == (int)Math.Round(Analyzer.Analyze(r).Score), "can be raced");
            for (int t = 0; t < c.Length - 1; t++)
            {
                double points = 0;
                foreach (TargetTrack g in r.Targets) if (g.Killed && g.EndT <= t) points += 100 - 50 * (g.EndT - g.VisibleT) / 1.4;
                foreach (ClickEvent e in r.Clicks) if (!e.Hit && e.T <= t) points -= 25;
                True(Math.Abs(c[t] - Math.Max(0, points)) <= 1, "seed {0} at {1} s: {2}, by hand {3}", seed, t, c[t], points);
            }
        }
        foreach (double scale in new double[] { 0.4, 2.5 })
        {
            RunOptions o = new RunOptions(); o.Style.SpeedScale = scale; o.Style.SizeScale = scale;
            RunRecord r = Clearer.Of(1, 3).Play(Scenarios.Create("rooms", 60, 3, GameId.Valorant, o));
            True(!Scenarios.IsRanked(r) && r.Rounds == 16 && Analyzer.Analyze(r).Rooms != null, "own speed: ends, not ranked");
        }
        for (int seed = 0; seed < 20; seed++)
        {
            Clearer p = Clearer.Of(1, seed);
            p.Play(New("rooms", 60, seed));
            IScenarioRun run = New("rooms", 60, seed);
            double stop = 0.2 + 2.3 * seed;
            foreach (double[] e in p.Script)
            {
                if (e[1] > stop) break;
                if (e[0] == 1) run.OnMouse(e[1], (float)e[2], (float)e[3]); else if (e[0] == 2) run.OnClick(e[1], (float)e[2], (float)e[3]); else run.OnKeys(e[1], (int)e[2]);
            }
            RunRecord r = run.Finish();
            RunAnalysis a = Analyzer.Analyze(r);
            True(a.Rounds.Played == run.RoundsDone && a.Rooms != null && a.Rooms.Rooms.Count == run.RoundsDone, "rooms");
            Near(a.Score, run.LiveScore, 0, "left early");
        }
    }
}
