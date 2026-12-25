// Clear the rooms: a chain of small rooms behind each other, one enemy hidden in each. Walls, doors and boxes are upright
// boxes from the floor to the ceiling. The same boxes stop the player, block the view, stop bullets and are drawn, so
// nobody can see, shoot or walk through something that looks solid.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    /// <summary>An upright box in metres: X to the right, Z forward.</summary>
    public struct RoomBox
    {
        public double X0, X1, Z0, Z1;
        public RoomBox(double x0, double x1, double z0, double z1) { X0 = x0; X1 = x1; Z0 = z0; Z1 = z1; }
    }

    /// <summary>A place where the enemy may stand.</summary>
    public struct RoomCorner
    {
        public CornerPlace Place;
        public double X, Z;
        public RoomCorner(CornerPlace place, double x, double z) { Place = place; X = x; Z = z; }
    }

    /// <summary>
    /// All rooms of a run. The same seed gives the same ones. Cell 0 is the entrance hall, cell 1 the first room, and the
    /// last cell only the wall behind the last room. Door k leads into room k (from 0).
    /// </summary>
    public sealed class RoomPlan
    {
        /// <summary>Metres: from one door to the next, half the width of a room, half a door, how thick the wall with the door is.</summary>
        public const double Length = 8, Half = 4.5, DoorHalf = 1.2, Thick = 0.3;
        public const int Corners = 3;

        readonly RoomBox[][] boxes;
        readonly RoomCorner[][] corners;
        readonly double[][] ways;
        readonly int[] layouts;

        public int Count { get { return corners.Length; } }
        public int Cells { get { return boxes.Length; } }
        /// <summary>The walls and boxes of a cell, without its door.</summary>
        public RoomBox[] Boxes(int cell) { return boxes[cell]; }
        public RoomCorner[] CornersOf(int room) { return corners[room]; }
        /// <summary>
        /// One good way through a room, for made-up players: for every corner, in this order, a place from which it can be
        /// seen, as X, Z. Then a place on the way to the next door.
        /// </summary>
        public double[] WayOf(int room) { return ways[room]; }
        /// <summary>Which of the hand-made rooms it is; odd numbers are mirrored.</summary>
        public int LayoutOf(int room) { return layouts[room]; }
        public static double Start(int cell) { return (cell - 1) * Length; }
        public int CellAt(double z) { return Math.Max(0, Math.Min(boxes.Length - 1, (int)Math.Floor(z / Length) + 1)); }
        public static RoomBox Door(int room) { double z = Start(room + 1); return new RoomBox(-DoorHalf, DoorHalf, z + 0.1, z + 0.2); }

        internal const int Layouts = 8;

        internal RoomPlan(int rooms, Rng rng)
        {
            boxes = new RoomBox[rooms + 2][];
            corners = new RoomCorner[rooms][];
            ways = new double[rooms][];
            layouts = new int[rooms];
            // All kinds equally often, in shuffled order
            for (int i = 0; i < rooms; i++) layouts[i] = i % Layouts;
            for (int i = rooms - 1; i > 0; i--) { int k = rng.Int(i + 1), x = layouts[i]; layouts[i] = layouts[k]; layouts[k] = x; }
            boxes[0] = new RoomBox[] { new RoomBox(-Half - 0.5, -Half, -Length, 0), new RoomBox(Half, Half + 0.5, -Length, 0), new RoomBox(-Half, Half, -4.3, -4) };
            for (int i = 0; i < rooms; i++) Build(i, layouts[i]);
            double end = Start(rooms + 1);
            boxes[rooms + 1] = new RoomBox[] { new RoomBox(-Half - 0.5, Half + 0.5, end, end + Thick) };
        }

        void Build(int room, int layout)
        {
            RoomBox[] inside;
            RoomCorner[] c;
            double[] way;
            switch (layout / 2)
            {
                case 0:     // both corners beside the door, and a box
                    inside = new RoomBox[] { new RoomBox(0.3, 2.7, 3.7, 4.7) };
                    c = new RoomCorner[] { new RoomCorner(CornerPlace.Left, -3.8, 2.1), new RoomCorner(CornerPlace.Right, 3.8, 1), new RoomCorner(CornerPlace.Box, 1.7, 5.9) };
                    way = new double[] { 0.75, -0.6, -0.5, 1.2, -1.6, 4.2, -1.2, 6.5 };
                    break;
                case 1:     // both corners, and a wall from the left with somebody behind it
                    inside = new RoomBox[] { new RoomBox(-Half, -0.7, 4, 4.3) };
                    c = new RoomCorner[] { new RoomCorner(CornerPlace.Right, 3.8, 2.1), new RoomCorner(CornerPlace.Left, -3.8, 1), new RoomCorner(CornerPlace.Wall, -3.4, 5.7) };
                    way = new double[] { -0.75, -0.6, 0.5, 1.2, 1.4, 4.4, 0.9, 6.5 };
                    break;
                case 2:     // one corner, a box on the other side, and a wall at the back
                    inside = new RoomBox[] { new RoomBox(-3.4, -1.4, 2.9, 3.9), new RoomBox(1.5, Half, 5.4, 5.7) };
                    c = new RoomCorner[] { new RoomCorner(CornerPlace.Right, 3.8, 1.4), new RoomCorner(CornerPlace.Box, -2.6, 5.1), new RoomCorner(CornerPlace.Wall, 3.7, 6.8) };
                    way = new double[] { -0.6, 0, 0.6, 3.4, 0.6, 5.6, 0.2, 6.8 };
                    break;
                default:    // a passage first, then a corner behind each of its ends, and a box
                    inside = new RoomBox[] { new RoomBox(-Half, -1.2, 0.3, 1.8), new RoomBox(1.2, Half, 0.3, 1.8), new RoomBox(-2.3, -0.2, 4.6, 5.4) };
                    c = new RoomCorner[] { new RoomCorner(CornerPlace.Right, 3.8, 3.9), new RoomCorner(CornerPlace.Left, -3.8, 2.6), new RoomCorner(CornerPlace.Box, -1.5, 6.6) };
                    way = new double[] { -0.7, 0.9, 0.6, 2.9, 1.2, 5.2, 0.9, 6.6 };
                    break;
            }
            double z = Start(room + 1);
            bool mirror = layout % 2 == 1;
            RoomBox[] all = new RoomBox[4 + inside.Length];
            all[0] = new RoomBox(-Half - 0.5, -Half, z, z + Length); all[1] = new RoomBox(Half, Half + 0.5, z, z + Length);
            all[2] = new RoomBox(-Half, -DoorHalf, z, z + Thick); all[3] = new RoomBox(DoorHalf, Half, z, z + Thick);
            for (int i = 0; i < inside.Length; i++)
            {
                RoomBox b = inside[i];
                all[4 + i] = mirror ? new RoomBox(-b.X1, -b.X0, z + b.Z0, z + b.Z1) : new RoomBox(b.X0, b.X1, z + b.Z0, z + b.Z1);
            }
            for (int i = 0; i < c.Length; i++)
            {
                c[i].Z += z;
                if (!mirror) continue;
                c[i].X = -c[i].X;
                if (c[i].Place == CornerPlace.Left) c[i].Place = CornerPlace.Right; else if (c[i].Place == CornerPlace.Right) c[i].Place = CornerPlace.Left;
            }
            for (int i = 0; i < way.Length; i += 2) { if (mirror) way[i] = -way[i]; way[i + 1] += z; }
            boxes[room + 1] = all; corners[room] = c; ways[room] = way;
        }

        /// <summary>A door is open from the start of its room until the player is in the room and the next one opens.</summary>
        public static bool IsOpen(int door, int shut, int open) { return door >= shut && door < open; }

        /// <summary>
        /// How far along the line from (x, z) in the direction (dx, dz) the first wall is, in lengths of (dx, dz); most if
        /// there is none before that. shut, open: see LiveWalk.
        /// </summary>
        internal double Free(double x, double z, double dx, double dz, double most, int shut, int open)
        {
            int a = CellAt(z), b = CellAt(z + dz * most), way = a <= b ? 1 : -1;
            for (int cell = a; ; cell += way)
            {
                double best = most;
                RoomBox[] l = boxes[cell];
                for (int i = 0; i < l.Length; i++) best = Math.Min(best, Enter(ref l[i], x, z, dx, dz, best));
                if (cell > 0 && cell <= Count && !IsOpen(cell - 1, shut, open)) { RoomBox door = Door(cell - 1); best = Math.Min(best, Enter(ref door, x, z, dx, dz, best)); }
                // The cells follow each other, so nothing behind can be nearer
                if (best < most || cell == b) return best;
            }
        }

        static double Enter(ref RoomBox b, double x, double z, double dx, double dz, double most)
        {
            double from = 0, to = most;
            if (!Slab(b.X0 - x, b.X1 - x, dx, ref from, ref to) || !Slab(b.Z0 - z, b.Z1 - z, dz, ref from, ref to)) return most;
            return from;
        }

        static bool Slab(double low, double high, double d, ref double from, ref double to)
        {
            if (Math.Abs(d) < 1e-12) return low < 0 && high > 0;
            double a = low / d, b = high / d;
            if (a > b) { double k = a; a = b; b = k; }
            from = Math.Max(from, a); to = Math.Min(to, b);
            return from < to;
        }

        /// <summary>Any part of somebody with these shoulders, standing at (tx, tz), can be seen from (x, z).</summary>
        internal bool Sees(double x, double z, double tx, double tz, double shoulder, int shut, int open)
        {
            double dx = tx - x, dz = tz - z, far = Math.Sqrt(dx * dx + dz * dz);
            if (far < 1e-6) return true;
            double sx = dz / far * shoulder, sz = -dx / far * shoulder;
            for (int i = -1; i <= 1; i++)
                if (Free(x, z, dx + i * sx, dz + i * sz, 1, shut, open) >= 1) return true;
            return false;
        }
    }

    /// <summary>The player in a room: any direction, relative to where they look.</summary>
    internal struct Roamer
    {
        /// <summary>Half the width of the player, metres.</summary>
        public const double Body = 0.3;
        public double X, Z, Vx, Vz;
        double oldX, oldZ;

        public bool Legacy;
        public bool Exact { get { double limit = Walker.Threshold(Legacy); return Vx * Vx + Vz * Vz <= limit * limit; } }

        /// <summary>One step with these keys. The same speeds as in the drills with A and D, also when walking at an angle.</summary>
        public void Move(int keys, double yawDeg, RoomPlan plan, int shut, int open, bool enemy, double ex, double ez)
        {
            double side = ((keys & MoveKeys.Right) != 0 ? 1 : 0) - ((keys & MoveKeys.Left) != 0 ? 1 : 0);
            double ahead = ((keys & MoveKeys.Forward) != 0 ? 1 : 0) - ((keys & MoveKeys.Back) != 0 ? 1 : 0);
            double k = Walker.Limit(keys) / Math.Max(1, Math.Sqrt(side * side + ahead * ahead)), s = Math.Sin(yawDeg * Geo.Rad), c = Math.Cos(yawDeg * Geo.Rad);
            double wx = k * (side * c + ahead * s), wz = k * (ahead * c - side * s);
            bool none = side == 0 && ahead == 0, against = wx * Vx + wz * Vz < 0;
            double most = Walker.Rate(none, against, Legacy) * Walker.Step;
            // The opposite key stops first and only then goes the other way
            double dx = wx - Vx, dz = wz - Vz, d = Math.Sqrt(dx * dx + dz * dz);
            if (d <= most) { Vx = wx; Vz = wz; } else { Vx += dx / d * most; Vz += dz / d * most; }
            oldX = X; oldZ = Z;
            // One direction after the other: whoever runs into a wall at an angle slides along it and never sticks. The speed
            // stays what the keys make it, so a wall is no way to stop for a shot.
            X += Vx * Walker.Step;
            Push(plan, shut, open, enemy, ex, ez, true);
            Z += Vz * Walker.Step;
            Push(plan, shut, open, enemy, ex, ez, false);
        }

        void Push(RoomPlan plan, int shut, int open, bool enemy, double ex, double ez, bool alongX)
        {
            int first = plan.CellAt(Z - Body), last = plan.CellAt(Z + Body);
            for (int cell = first; cell <= last; cell++)
            {
                RoomBox[] l = plan.Boxes(cell);
                for (int i = 0; i < l.Length; i++) Out(ref l[i], alongX);
                if (cell > 0 && cell <= plan.Count && !RoomPlan.IsOpen(cell - 1, shut, open)) { RoomBox door = RoomPlan.Door(cell - 1); Out(ref door, alongX); }
            }
            if (enemy) { RoomBox b = new RoomBox(ex - Body, ex + Body, ez - Body, ez + Body); Out(ref b, alongX); }
        }

        void Out(ref RoomBox b, bool alongX)
        {
            if (X + Body <= b.X0 || X - Body >= b.X1 || Z + Body <= b.Z0 || Z - Body >= b.Z1) return;
            if (alongX) { if (Vx > 0) X = b.X0 - Body; else if (Vx < 0) X = b.X1 + Body; }
            else if (Vz > 0) Z = b.Z0 - Body; else if (Vz < 0) Z = b.Z1 + Body;
        }

        /// <summary>Between two steps, by what the player really moved: against a wall that is nothing.</summary>
        public void Between(double part, out double x, out double z) { x = X + (X - oldX) * part; z = Z + (Z - oldZ) * part; }
        public void Stand(double x, double z) { X = oldX = x; Z = oldZ = z; }
    }

    /// <summary>One run of the drill. The analysis plays a saved run once more to learn what could be seen from where.</summary>
    internal sealed class RoomsRun : Walking
    {
        /// <summary>For RunRecord.Rules. Raise it with every change of the rooms, the speeds or the numbers below.</summary>
        internal const int Rules = 2;
        internal const double RoomLimit = 10;   // seconds for one room
        /// <summary>A corner counts as looked at when the crosshair is this close to it while it can be seen, degrees.</summary>
        internal const double LookYaw = 9, LookPitch = 12;
        /// <summary>And it has to stay there this long: sweeping past a corner is no look.</summary>
        internal const double Glance = 0.05;
        /// <summary>Seconds to look at a corner that has come into view. After that it was left open.</summary>
        internal const double LookTime = 1;
        /// <summary>Two unchecked corners in view for this long: taken too wide. Shorter is one turn of the wrist.</summary>
        internal const double WideTime = 0.25;
        const double HeadRadius = 0.126;        // metres, as large as in the drills with figures 8 m away
        const double EyeHeight = 1.7;

        readonly RoomPlan plan;
        readonly int[] enemyAt;
        readonly CornerResult[][] seen;
        readonly ClickEvent[] shots;            // the first one at each enemy, and whether the player moved
        readonly bool[] movedFirst;
        readonly double[] both = new double[RoomPlan.Corners], since = new double[RoomPlan.Corners];     // of this room; since: the look began, 0 = none
        Roamer me;
        int shut, open, room;
        double tx, tz, ty, half, dieAt, seenAt, fireAt;

        /// <summary>Not null: where the player was at every step, for the replay.</summary>
        public List<float> TraceX, TraceZ;

        public RoomsRun(Drill drill, int seed, GameId game, RunOptions o, int rules = Rules)
            : base(drill, seed, game, o, rules, RoomLimit)
        {
            me.Legacy = rules == 1;
            int n = d.Info.Rounds;
            plan = new RoomPlan(n, rng);
            // Every place in the order of a room equally often, as far as that goes
            enemyAt = new int[n];
            for (int i = 0; i < n; i++) enemyAt[i] = i % RoomPlan.Corners;
            for (int i = n - 1; i > 0; i--) { int k = rng.Int(i + 1), x = enemyAt[i]; enemyAt[i] = enemyAt[k]; enemyAt[k] = x; }
            seen = new CornerResult[n][];
            shots = new ClickEvent[n]; movedFirst = new bool[n];
            for (int i = 0; i < n; i++)
            {
                seen[i] = new CornerResult[RoomPlan.Corners];
                for (int k = 0; k < RoomPlan.Corners; k++)
                {
                    RoomCorner c = plan.CornersOf(i)[k];
                    CornerResult r = seen[i][k] = new CornerResult();
                    r.Place = c.Place; r.X = c.X; r.Z = c.Z; r.Enemy = enemyAt[i] == k;
                }
            }
            half = HeadRadius * size;
            me.Stand(0, -2.5);
        }

        public RoomPlan Plan { get { return plan; } }
        /// <summary>What happened to the corners of a room so far.</summary>
        public CornerResult[] SeenIn(int r) { return seen[r]; }
        public void FirstShot(int r, RoomResult q) { q.ShotT = shots[r].T; q.FirstHit = shots[r].Hit; q.Moving = movedFirst[r]; }
        internal double Shoulder { get { return Hit.BodyHalf * half; } }

        void See(double x, double z, out float yaw, out float pitch, out float radius)
        {
            double dx = tx - x, dz = tz - z, flat = Math.Max(0.05, Math.Sqrt(dx * dx + dz * dz));
            yaw = (float)(Math.Atan2(dx, dz) / Geo.Rad);
            pitch = (float)(Math.Atan2(ty, flat) / Geo.Rad);
            radius = (float)(Math.Atan(half / Math.Sqrt(flat * flat + ty * ty)) / Geo.Rad);
        }

        /// <summary>From the head down to the floor, in half heads: LiveTarget.Tall.</summary>
        double Tall { get { return EyeHeight / half; } }

        void Spawn(double at)
        {
            room = open++;
            t = pool[room];
            t.Id = room;
            RoomCorner c = plan.CornersOf(room)[enemyAt[room]];
            tx = c.X; tz = c.Z; ty = rng.Range(-d.Pitch, d.Pitch);
            fired = moved = false;
            seenAt = -1;
            dieAt = Quant(at + RoomLimit);
            Array.Clear(both, 0, both.Length);
            Array.Clear(since, 0, since.Length);
            float yaw, pitch;
            See(me.X, me.Z, out yaw, out pitch, out t.RadiusDeg);
            t.SpawnT = t.GoT = at;
            t.VisibleT = dieAt;
            t.Kind = TargetState.Normal;
            t.Shape = shape;
            t.Body = true;
            t.Points.Add(new TargetPoint(at, yaw, pitch));
            rec.Targets.Add(t);
        }

        protected override void Tick(double at)
        {
            double oldX = me.X, oldZ = me.Z;
            me.Move(keys, aimYaw, plan, shut, open, t != null, tx, tz);
            Stride(me.X - oldX, me.Z - oldZ);
            if (TraceX != null) { TraceX.Add((float)me.X); TraceZ.Add((float)me.Z); }
            // Once a room is done and the player is inside, the door behind them closes
            int behind = t == null ? open : open - 1;
            while (shut < behind && me.Z > RoomPlan.Start(shut + 1) + RoomPlan.Thick + 2 * Roamer.Body) shut++;
            if (t == null)
            {
                if (at >= nextAt) Spawn(at);
                return;
            }
            if (step % PointEvery == 0)
            {
                float yaw, pitch, radius;
                See(me.X, me.Z, out yaw, out pitch, out radius);
                t.Points.Add(new TargetPoint(at, yaw, pitch));
            }
            Look(at);
            if (plan.Sees(me.X, me.Z, tx, tz, Shoulder, shut, open))
            {
                if (seenAt < 0) { seenAt = t.VisibleT = at; fireAt = Quant(at + d.Fire / speed); }
                if (at >= fireAt && !holdFire) { End(at, false, true); return; }
            }
            else seenAt = -1;
            if (at >= dieAt) End(at, false, false);
        }

        /// <summary>Which corners are in view, and which of them the player looks at.</summary>
        void Look(double at)
        {
            CornerResult[] l = seen[room];
            int waiting = 0;
            for (int i = 0; i < l.Length; i++)
            {
                CornerResult c = l[i];
                if (c.SeenT > 0) continue;
                double dx = c.X - me.X, dz = c.Z - me.Z;
                if (!plan.Sees(me.X, me.Z, c.X, c.Z, Shoulder, shut, open)) { since[i] = 0; continue; }
                if (c.OpenT == 0) c.OpenT = at;
                double off = Math.Atan2(dx, dz) / Geo.Rad - aimYaw;
                off -= 360 * Math.Round(off / 360);
                if (Math.Abs(off) > LookYaw || Math.Abs(aimPitch) > LookPitch) { since[i] = 0; waiting |= 1 << i; continue; }
                if (since[i] == 0) since[i] = at;
                if (at - since[i] >= Glance) c.SeenT = since[i];
            }
            // The one that came into view while another one was still waiting was opened too early
            for (int i = 0; i < l.Length; i++)
            {
                if ((waiting >> i & 1) == 0) continue;
                bool other = false;
                for (int k = 0; k < l.Length; k++) other |= k != i && (waiting >> k & 1) != 0 && (l[k].OpenT < l[i].OpenT || (l[k].OpenT == l[i].OpenT && k < i));
                if (other && (both[i] += Walker.Step) >= WideTime) l[i].Wide = true;
            }
        }

        public override bool OnClick(double at, float yaw, float pitch)
        {
            if (over) return false;
            at = Quant(Math.Max(at, now));
            MoveTo(at);
            if (over || rec.Clicks.Count == rec.Clicks.Capacity) return false;
            ClickEvent c = new ClickEvent();
            c.T = at; c.Yaw = yaw; c.Pitch = pitch; c.TargetId = t == null ? -1 : t.Id;
            if (t != null && seenAt >= 0)
            {
                float ty0, tp0, r0;
                double x, z, s = Math.Sin(yaw * Geo.Rad), k = Math.Cos(yaw * Geo.Rad);
                me.Between(Part(at), out x, out z);
                See(x, z, out ty0, out tp0, out r0);
                double far = Math.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z));
                bool wall = plan.Free(x, z, s, k, far, shut, open) < far;
                bool head = !wall && Hit.Contains(shape, ty0, tp0, r0, yaw, pitch), body = !wall && Hit.OnBody(ty0, tp0, r0, yaw, pitch, Tall);
                moved = !me.Exact;
                c.Hit = (head || body) && me.Exact;
                c.Head = c.Hit && head;
                if (shots[room].T == 0) { shots[room] = c; movedFirst[room] = moved; }
            }
            if (!c.Hit && t != null) fired = true;
            rec.Clicks.Add(c);
            if (!c.Hit) { misses++; return false; }
            CornerResult hit = seen[room][enemyAt[room]];
            if (hit.SeenT == 0) hit.SeenT = since[enemyAt[room]] > 0 ? since[enemyAt[room]] : at;
            End(at, true, false);
            return true;
        }

        double Part(double at) { return Math.Max(0, Math.Min(1, (at - step * Walker.Step) / Walker.Step)); }

        // ---- what the screen asks ----

        /// <summary>Only while any part of the enemy can be seen.</summary>
        public override int GetTargets(LiveTarget[] buffer)
        {
            if (t == null || seenAt < 0 || buffer == null || buffer.Length == 0) return 0;
            LiveTarget l = new LiveTarget();
            double x, z;
            me.Between(Part(last), out x, out z);
            l.Id = t.Id; l.Shape = shape; l.Body = true; l.Tall = (float)Tall; l.State = TargetState.Normal;
            See(x, z, out l.Yaw, out l.Pitch, out l.RadiusDeg);
            l.X = tx; l.Z = tz;
            buffer[0] = l;
            return 1;
        }

        public override int GetOccluders(Occluder[] buffer) { return 0; }

        public override void GetWalk(out LiveWalk w)
        {
            w = new LiveWalk();
            me.Between(Part(last), out w.X, out w.Z);
            w.Exact = me.Exact;
            w.Speed = Math.Sqrt(me.Vx * me.Vx + me.Vz * me.Vz);
            w.Footfalls = footfalls;
            w.Walking = (keys & MoveKeys.Walk) != 0;
            w.MovedShot = movedShot;
            w.Plan = plan; w.Shut = shut; w.Open = open;
            // Turned away from the way on, with nobody left here: the side of the next door
            if (t != null && plan.CellAt(me.Z) > room) return;
            double off = Math.Atan2(-me.X, RoomPlan.Start(Math.Min(open, plan.Count) + 1) - (t == null ? 0 : RoomPlan.Length) + 0.6 - me.Z) / Geo.Rad - aimYaw;
            off -= 360 * Math.Round(off / 360);
            if (Math.Abs(off) > 45) w.Arrow = off < 0 ? -1 : 1;
        }

        /// <summary>
        /// The run once more, from what was saved. Null when its rules were other ones. trace: keep the way too.
        /// </summary>
        public static RoomsRun Again(RunRecord r, bool trace)
        {
            Drill d = Drills.Get(r.ScenarioId);
            if (d == null || d.Info.Walk != 2 || (r.Rules != 1 && r.Rules != Rules)) return null;
            RunOptions o = new RunOptions();
            o.Style.SizeScale = r.SizeScale; o.Style.SpeedScale = r.SpeedScale; o.HoldFire = r.HoldFire; o.OpticId = r.OpticId;
            if (r.Targets.Count > 0) o.Style.Shape = r.Targets[0].Shape;
            RoomsRun run = new RoomsRun(d, r.Seed, r.Game, o, r.Rules);
            if (trace) { run.TraceX = new List<float>(100000); run.TraceZ = new List<float>(100000); run.TraceX.Add((float)run.me.X); run.TraceZ.Add((float)run.me.Z); }
            int s = 0, k = 0, c = 0;
            for (;;)
            {
                double ts = s < r.Samples.Count ? r.Samples[s].T : double.MaxValue, tk = k < r.Keys.Count ? r.Keys[k].T : double.MaxValue;
                double tc = c < r.Clicks.Count ? r.Clicks[c].T : double.MaxValue, first = Math.Min(ts, Math.Min(tk, tc));
                if (first > r.Duration) break;
                if (tk == first) { run.OnKeys(tk, r.Keys[k].Keys); k++; }
                else if (ts == first) { run.OnMouse(ts, r.Samples[s].Yaw, r.Samples[s].Pitch); s++; }
                else { run.OnClick(tc, r.Clicks[c].Yaw, r.Clicks[c].Pitch); c++; }
            }
            run.Advance(r.Duration);
            return run;
        }
    }

    /// <summary>What a run of the drill says: which corners were checked, left open or opened together with another one.</summary>
    internal static class RoomJudge
    {
        public static void Judge(RunRecord r, RunAnalysis a)
        {
            RoomsRun run = RoomsRun.Again(r, false);
            if (run == null || run.RoundsDone != r.Rounds) return;
            RoomSummary s = a.Rooms = new RoomSummary();
            List<double> look = new List<double>();
            for (int n = 0; n < r.Rounds; n++)
            {
                TargetTrack t = r.Targets[n];
                RoomResult q = new RoomResult();
                q.TargetId = t.Id; q.StartT = t.SpawnT; q.EndT = t.EndT; q.ViewT = t.VisibleT < t.EndT || t.Killed ? t.VisibleT : 0;
                q.End = t.Killed ? TryEnd.Hit : t.ShotT > 0 ? TryEnd.Shot : TryEnd.TooLate;
                run.FirstShot(n, q);
                if (q.ShotT > 0)
                {
                    s.Shots++;
                    if (q.Moving) s.Moving++;
                    if (q.End == TryEnd.TooLate) q.End = TryEnd.Missed;
                }
                foreach (CornerResult x in run.SeenIn(n))
                {
                    q.Corners.Add(x);
                    if (x.OpenT == 0) continue;
                    // The room was over before there was time to look
                    if (x.SeenT == 0 && t.EndT - x.OpenT < RoomsRun.LookTime) { x.Wide = false; continue; }
                    // Opened together with another one and then looked at late: the step was the mistake, not the look
                    x.LeftOpen = x.SeenT == 0 || (!x.Wide && x.SeenT - x.OpenT > RoomsRun.LookTime);
                    int at = (int)x.Place;
                    s.Corners++; s.At[at]++;
                    if (x.LeftOpen) { s.LeftOpen++; s.OpenAt[at]++; }
                    if (x.Wide) { s.Wide++; s.WideAt[at]++; }
                    if (x.SeenT > 0) look.Add(1000 * (x.SeenT - x.OpenT));
                }
                s.Rooms.Add(q);
            }
            s.LookMs = (float)(look.Count == 0 ? 0 : Analyzer.Median(look));
        }
    }
}
