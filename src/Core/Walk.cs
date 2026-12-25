// Walking. The player is moved in whole steps of 1 ms, so frame rate and polling rate change nothing, and a replay gets the
// same way again from the keys alone.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    /// <summary>Where the player stands and how fast they go. Metres to the right of the start.</summary>
    internal struct Walker
    {
        public const double Step = 0.001;
        /// <summary>Full speed, in metres per second, and the speed up to which a shot is exact.</summary>
        public const double Full = 5.4, Still = Full * 0.275, Slow = Full * 0.6;
        // Trainer tuning, m/s². Start in 100 ms. From a run the first accurate step is at
        // 87 ms on release and 80 ms with the opposite key. Retain the old curve for saved paths.
        const double Start = 54, Slide = 45, Counter = 49.5;
        public bool Legacy;
        internal static double Rate(bool none, bool against, bool legacy)
        {
            if (legacy) return none ? 40 : against ? 80 : 45;
            return none ? Slide : against ? Counter : Start;
        }
        internal static double Limit(int keys) { return (keys & MoveKeys.Walk) != 0 ? Slow : Full; }
        internal static double Threshold(bool legacy) { return legacy ? 1.4 : Still + 1e-9; }

        public double X, Vx;

        public bool Exact { get { return Math.Abs(Vx) <= Threshold(Legacy); } }

        /// <summary>Seconds until a shot is exact with the opposite key.</summary>
        public static double StopTime(double speed, bool legacy) { return Math.Max(0, speed - Threshold(legacy)) / Rate(false, true, legacy); }

        /// <summary>One step with these keys held.</summary>
        public void Move(int keys)
        {
            double x = ((keys & MoveKeys.Right) != 0 ? 1 : 0) - ((keys & MoveKeys.Left) != 0 ? 1 : 0);
            double most = Rate(x == 0, Vx * x < 0, Legacy) * Step, to = x * (Legacy ? Full : Limit(keys)) - Vx;
            // The opposite key stops first and only then goes the other way
            if (x != 0 && Vx * x < 0) to = -Vx;
            Vx += Math.Max(-most, Math.Min(most, to));
            X += Vx * Step;
        }
    }

    /// <summary>The way of a whole run again, from its keys: one entry for each step.</summary>
    internal sealed class WalkPath
    {
        readonly float[] x, v;
        public readonly bool Legacy;
        public double Threshold { get { return Walker.Threshold(Legacy); } }
        public int Length { get { return x.Length; } }

        public WalkPath(RunRecord r, double lane)
        {
            int n = Math.Max(1, (int)Math.Floor(Math.Min(3700, r.Duration) / Walker.Step + 1e-6) + 1);
            x = new float[n]; v = new float[n];
            Legacy = r.Rules < WalkRun.Rules;
            Walker w = new Walker { Legacy = Legacy };
            int keys = 0, next = 0;
            for (int i = 1; i < n; i++)
            {
                while (next < r.Keys.Count && r.Keys[next].T < i * Walker.Step - 1e-9) keys = r.Keys[next++].Keys;
                w.Move(keys);
                Limit(ref w, lane);
                x[i] = (float)w.X; v[i] = (float)w.Vx;
            }
        }

        public static void Limit(ref Walker w, double lane)
        {
            if (Math.Abs(w.X) <= lane) return;
            // Running against the end of the lane is still running: it must not be a way to stop
            w.X = Math.Sign(w.X) * lane;
        }

        public static int Index(double t) { return (int)Math.Floor(t / Walker.Step + 1e-6); }
        int At(double t) { return Math.Max(0, Math.Min(x.Length - 1, Index(t))); }
        public double X(double t) { return x[At(t)]; }
        /// <summary>To the right positive.</summary>
        public double Speed(double t) { return v[At(t)]; }
        public bool Exact(int i) { return Math.Abs(v[i]) <= (float)Threshold; }
        public bool Exact(double t) { return Exact(At(t)); }
    }

    /// <summary>What all walking drills share: the clock in steps of 1 ms, the keys, the record and the count of the rounds.</summary>
    internal abstract class Walking : IScenarioRun
    {
        protected readonly Drill d;
        protected readonly Rng rng;
        protected readonly RunRecord rec = new RunRecord();
        protected readonly Tally tally;
        protected readonly TargetShape shape;
        protected readonly double size, speed, duration;
        protected readonly bool holdFire;
        protected readonly TargetTrack[] pool;

        protected int keys, step;               // steps done so far
        protected int footfalls;
        double toNextStep = 0.62;

        // A short first step, then roughly three steps per second at full speed.
        // Sideways wall slides count only the distance along the wall. Walking stays quiet.
        protected void Stride(double dx, double dz)
        {
            double distance = Math.Sqrt(dx * dx + dz * dz);
            if (distance < Walker.Still * Walker.Step || (keys & MoveKeys.Walk) != 0)
            {
                toNextStep = 0.62;
                return;
            }
            if (distance <= Walker.Slow * Walker.Step + 1e-10) return;
            toNextStep -= distance;
            if (toNextStep <= 0) { footfalls++; toNextStep += 1.64; }
        }
        protected double now, last;             // last: time of the newest frame
        protected float aimYaw, aimPitch;
        protected bool over;

        protected TargetTrack t;                // null = between two rounds
        protected double nextAt = 0.4, shotAt = -1;
        protected bool fired, moved, movedShot;
        protected int misses;

        protected const int PointEvery = 4;     // steps between two saved places of a target

        /// <summary>each: the longest a round can take, in seconds.</summary>
        protected Walking(Drill drill, int seed, GameId game, RunOptions o, int rules, double each)
        {
            d = drill;
            rng = new Rng(seed);
            holdFire = o.HoldFire;
            TargetStyle style = o.Style ?? new TargetStyle();
            shape = style.Shape;
            size = Limit(style.SizeScale);
            speed = Limit(style.SpeedScale);
            tally = new Tally(d);
            int rounds = d.Info.Rounds;
            duration = Math.Ceiling(rounds * (d.GapMax + each)) + 1;

            rec.ScenarioId = d.Info.Id;
            rec.Seed = seed;
            rec.Duration = duration;
            rec.Mode = "train";
            rec.Game = game;
            rec.SizeScale = size; rec.SpeedScale = speed; rec.HoldFire = holdFire; rec.Rules = rules;
            OpticInfo optic = Optics.Get(game, o.OpticId);
            if (optic != null) { rec.OpticId = optic.Id; rec.ScopeSensRatio = Optics.SensRatio(game, optic.Id, optic.SettingDefault); }
            rec.Samples = new List<AimSample>((int)Math.Min(1000000, 8000 * duration) + 16);
            rec.Clicks = new List<ClickEvent>((int)Math.Min(20000, 20 * duration) + 16);
            rec.Scope = new List<ScopeEvent>((int)Math.Min(20000, 10 * duration) + 16);
            rec.Keys = new List<KeyPress>(20000);
            rec.Targets = new List<TargetTrack>(rounds + 2);
            pool = new TargetTrack[rounds + 1];
            int points = (int)(each / PointEvery / Walker.Step) + 8;
            for (int i = 0; i < pool.Length; i++) { pool[i] = new TargetTrack(); pool[i].Points = new List<TargetPoint>(points); }
        }

        /// <summary>One step of the clock. at: the time after it.</summary>
        protected abstract void Tick(double at);
        public abstract bool OnClick(double at, float yaw, float pitch);
        public abstract int GetTargets(LiveTarget[] buffer);
        public abstract int GetOccluders(Occluder[] buffer);
        public abstract void GetWalk(out LiveWalk w);

        protected static double Quant(double v) { return Math.Round(v * 1e7) / 1e7; }
        protected static double Limit(double v) { return double.IsNaN(v) ? 1 : Math.Max(0.4, Math.Min(2.5, v)); }

        protected void End(double at, bool won, bool shot)
        {
            t.EndT = at;
            t.Killed = won;
            movedShot = !won && moved;
            if (shot) { t.ShotT = at; shotAt = at; }
            if (won) tally.Hit(at - Scoring.Start(t), false); else tally.Lost(t, false, fired);
            t = null;
            rec.Rounds = tally.Rounds;
            nextAt = Quant(at + rng.Range(d.GapMin, d.GapMax));
            if (tally.Rounds >= d.Info.Rounds) { over = true; rec.Duration = at; }
        }

        protected void MoveTo(double at)
        {
            if (at > duration) at = duration;
            while (!over && (step + 1) * Walker.Step <= at + 1e-9) { step++; Tick(Quant(step * Walker.Step)); }
            if (at > now) now = at;
            if (!over && now >= duration) { over = true; rec.Duration = duration; }
        }

        // ---- input ----

        public void OnKeys(double at, int held)
        {
            held &= d.Info.Walk == 1 ? MoveKeys.Left | MoveKeys.Right | MoveKeys.Walk : MoveKeys.All;
            if (rec.Rules == 1) held &= ~MoveKeys.Walk;
            if (over || held == keys) return;
            at = Quant(Math.Max(at, now));
            MoveTo(at);
            if (over || rec.Keys.Count == rec.Keys.Capacity) return;
            // A key works from the next step on, here and in WalkPath
            KeyPress k = new KeyPress();
            k.T = at; k.Keys = keys = held;
            rec.Keys.Add(k);
        }

        public void OnMouse(double at, float yaw, float pitch)
        {
            if (over) return;
            at = Quant(Math.Max(at, now));
            MoveTo(at);
            if (over) return;
            aimYaw = yaw; aimPitch = pitch;
            if (rec.Samples.Count < rec.Samples.Capacity) rec.Samples.Add(new AimSample(at, yaw, pitch));
        }

        public void OnRelease(double at) { }

        public void OnScope(double at, bool on)
        {
            if (over) return;
            at = Quant(Math.Max(at, now));
            MoveTo(at);
            if (over || rec.Scope.Count == rec.Scope.Capacity) return;
            ScopeEvent e = new ScopeEvent();
            e.T = at; e.On = on;
            rec.Scope.Add(e);
        }

        public void Advance(double at) { if (at > last) last = at; if (!over) MoveTo(at); }

        // ---- what the screen asks ----

        public ScenarioInfo Info { get { return d.Info; } }
        public ScenarioInfo Current { get { return d.Info; } }
        public double Duration { get { return duration; } }
        public int RoundsDone { get { return tally.Rounds; } }
        public double LastMs { get { return tally.Last * 1000; } }
        public TryEnd LastEnd { get { return tally.End; } }
        public double LastLateMs { get { return 0; } }
        public double ShotAt { get { return shotAt; } }
        public bool Finished { get { return over; } }
        public double LiveScore { get { return tally.Score(misses, true); } }
        public double Difficulty { get { return 1; } }
        public int BulletsFired { get { return 0; } }
        public int BulletsHit { get { return 0; } }
        public bool LastHitHead { get { return rec.Clicks.Count > 0 && rec.Clicks[rec.Clicks.Count - 1].Head; } }
        public int GetMarks(BulletMark[] buffer) { return 0; }
        public void GetFlash(out LiveFlash flash) { flash = new LiveFlash(); }

        public RunRecord Finish()
        {
            if (!over)
            {
                // Left early: the open round does not count
                over = true;
                rec.Duration = Quant(Math.Max(now, 0));
            }
            if (rec.Samples.Count == 0) rec.Samples.Add(new AimSample(0, aimYaw, aimPitch));
            if (t != null) { t.EndT = Math.Max(t.SpawnT, rec.Duration); t.VisibleT = Math.Min(t.VisibleT, t.EndT); t.GoT = Math.Min(t.GoT, t.EndT); t = null; }
            rec.Rounds = tally.Rounds;
            return rec;
        }
    }

    /// <summary>
    /// Drills in which the player walks: counter_strafe and peek_out. Everything stands in the room at a place in metres, and
    /// the angles follow from where the player is.
    /// </summary>
    internal sealed class WalkRun : Walking
    {
        const double Far = 8;                   // to all targets, straight ahead; the figure of a head and a body is made for this
        const double RunLimit = 5;              // seconds to get going before a round is lost
        const double AtSpeed = 0.85;            // of full speed: from here on the player counts as running
        internal const double PeekLimit = 9;    // seconds for one enemy, however often the player looks
        const double Home = 0.45;               // metres from the middle of the wall: behind it
        const double WaitHome = 5;              // then the next enemy comes anyway
        /// <summary>The wall of peek_out: metres in front of the player, and half its width.</summary>
        internal const double WallAt = 1.2, WallHalf = 1;

        readonly bool peek;
        Walker me;
        double tx, ty, half;                    // place and half size of the target, metres
        double hold, runSince, dieAt, seenAt, fireAt;
        int side;                               // the way to run, or the side to step out: 1 right, -1 left
        bool lit, dead;

        public WalkRun(Drill drill, int seed, GameId game, RunOptions o)
            : base(drill, seed, game, o, Rules, Each(drill, o))
        {
            peek = d.Fire > 0;
        }

        /// <summary>The longest a round can take.</summary>
        static double Each(Drill d, RunOptions o) { return d.Fire > 0 ? PeekLimit + WaitHome : RunLimit + d.Life / Limit((o.Style ?? new TargetStyle()).SpeedScale); }

        /// <summary>For RunRecord.Rules: how walking works. Raise it when a number of Walker changes.</summary>
        internal const int Rules = 2;

        // ---- the world ----

        /// <summary>How the target is seen from this place.</summary>
        void See(double x, out float yaw, out float pitch, out float radius)
        {
            double dx = tx - x, flat = Math.Sqrt(dx * dx + Far * Far);
            yaw = (float)(Math.Atan2(dx, Far) / Geo.Rad);
            pitch = (float)(Math.Atan2(ty, flat) / Geo.Rad);
            radius = (float)(Math.Atan(half / Math.Sqrt(flat * flat + ty * ty)) / Geo.Rad);
        }

        internal static Occluder Wall(double x)
        {
            Occluder w = new Occluder();
            w.YawLeft = (float)(Math.Atan2(-WallHalf - x, WallAt) / Geo.Rad); w.YawRight = (float)(Math.Atan2(WallHalf - x, WallAt) / Geo.Rad);
            w.PitchBottom = -89; w.PitchTop = 89;
            return w;
        }

        /// <summary>Anything of the enemy beside the wall.</summary>
        bool Open()
        {
            float yaw, pitch, radius;
            See(me.X, out yaw, out pitch, out radius);
            Occluder w = Wall(me.X);
            double reach = Hit.BodyReach(pitch, radius);
            return yaw - reach < w.YawLeft || yaw + reach > w.YawRight;
        }

        double Between(double at) { return Math.Max(-d.Lane, Math.Min(d.Lane, me.X + me.Vx * Math.Max(0, Math.Min(Walker.Step, at - step * Walker.Step)))); }

        void Spawn(double at)
        {
            t = pool[rec.Targets.Count];
            t.Id = rec.Targets.Count;
            half = Far * Math.Tan(d.Radius * size * Geo.Rad);
            ty = rng.Range(-d.Pitch, d.Pitch);
            lit = dead = fired = moved = false;
            runSince = seenAt = -1;
            if (peek)
            {
                side = rng.Next() < 0.5 ? -1 : 1;
                tx = side * rng.Range(0.4, 2.4);
                dieAt = Quant(at + PeekLimit);
            }
            else
            {
                side = Math.Abs(me.X) > 0.7 ? -Math.Sign(me.X) : rng.Next() < 0.5 ? -1 : 1;
                hold = rng.Range(d.SignalMin, d.SignalMax);
                // About where the player will stop, and then to any side of that
                tx = Math.Max(-7.5, Math.Min(7.5, me.X + side * (1.3 + hold * Walker.Full) + rng.Range(-d.Yaw, d.Yaw)));
                dieAt = Quant(at + RunLimit);
            }
            float yaw, pitch;
            See(me.X, out yaw, out pitch, out t.RadiusDeg);
            t.SpawnT = at;
            t.VisibleT = peek ? dieAt : at;
            t.GoT = peek ? at : dieAt;
            t.Kind = TargetState.Normal;
            t.Shape = shape;
            t.Body = peek;
            t.Points.Add(new TargetPoint(at, yaw, pitch));
            rec.Targets.Add(t);
        }

        /// <summary>One step of the clock.</summary>
        protected override void Tick(double at)
        {
            double old = me.X;
            me.Move(keys);
            WalkPath.Limit(ref me, d.Lane);
            Stride(me.X - old, 0);
            if (t == null)
            {
                if (at < nextAt || (peek && Math.Abs(me.X) > Home && at < nextAt + WaitHome)) return;
                Spawn(at);
                return;
            }
            if (step % PointEvery == 0)
            {
                float yaw, pitch, radius;
                See(me.X, out yaw, out pitch, out radius);
                t.Points.Add(new TargetPoint(at, yaw, pitch));
            }
            if (!peek)
            {
                if (lit) { if (at >= dieAt) End(at, false, false); return; }
                if (me.Vx * side < AtSpeed * Walker.Full) runSince = -1; else if (runSince < 0) runSince = at;
                if (runSince >= 0 && at >= runSince + hold) { lit = true; t.GoT = at; dieAt = Quant(at + d.Life / speed); }
                else if (at >= dieAt) End(at, false, false);
                return;
            }
            bool open = Open();
            if (!open)
            {
                seenAt = -1;
                if (dead) End(at, true, false); else if (at >= dieAt) End(at, false, false);
                return;
            }
            if (seenAt < 0) { seenAt = at; if (!dead) t.VisibleT = at; fireAt = Quant(at + d.Fire / speed); }
            if (at >= fireAt && !holdFire) End(at, false, true);
            else if (at >= dieAt) End(at, false, false);
        }

        public override bool OnClick(double at, float yaw, float pitch)
        {
            if (over) return false;
            at = Quant(Math.Max(at, now));
            MoveTo(at);
            aimYaw = yaw; aimPitch = pitch;
            if (over || rec.Clicks.Count == rec.Clicks.Capacity) return false;
            ClickEvent c = new ClickEvent();
            c.T = at; c.Yaw = yaw; c.Pitch = pitch; c.TargetId = t == null ? -1 : t.Id;
            bool shootable = t != null && !dead && (peek ? seenAt >= 0 : lit);
            if (shootable)
            {
                float ty0, tp0, r0;
                double x = Between(at);
                See(x, out ty0, out tp0, out r0);
                Occluder w = Wall(x);
                bool wall = peek && yaw > w.YawLeft && yaw < w.YawRight;
                bool head = !wall && Hit.Contains(shape, ty0, tp0, r0, yaw, pitch), body = !wall && t.Body && Hit.OnBody(ty0, tp0, r0, yaw, pitch);
                moved = !me.Exact;
                c.Hit = (head || body) && me.Exact;
                c.Head = c.Hit && head && t.Body;
            }
            if (!c.Hit && t != null) fired = true;
            rec.Clicks.Add(c);
            // Running, the first shot decides the round; behind a wall the player may shoot again
            if (!c.Hit) { misses++; if (shootable && !peek) End(at, false, false); return false; }
            if (peek) dead = true; else End(at, true, false);
            return true;
        }

        // ---- what the screen asks ----

        public override int GetTargets(LiveTarget[] buffer)
        {
            if (t == null || buffer == null || buffer.Length == 0) return 0;
            LiveTarget l = new LiveTarget();
            l.Id = t.Id; l.Shape = shape; l.Body = t.Body;
            See(Between(last), out l.Yaw, out l.Pitch, out l.RadiusDeg);
            l.State = peek ? (dead ? TargetState.Waiting : TargetState.Normal) : lit ? TargetState.Go : TargetState.Waiting;
            buffer[0] = l;
            return 1;
        }

        public override int GetOccluders(Occluder[] buffer)
        {
            if (!peek || buffer == null || buffer.Length == 0) return 0;
            buffer[0] = Wall(Between(last));
            return 1;
        }

        public override void GetWalk(out LiveWalk w)
        {
            w = new LiveWalk();
            w.X = Between(last);
            w.Exact = me.Exact;
            w.Speed = Math.Abs(me.Vx);
            w.Footfalls = footfalls;
            w.Walking = (keys & MoveKeys.Walk) != 0;
            w.Arrow = t == null || lit ? 0 : dead ? -Math.Sign(me.X) : seenAt < 0 ? side : 0;
            w.MovedShot = movedShot;
        }
    }
}
