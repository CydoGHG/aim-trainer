// What each drill is made of: how many targets, how big, where, how they move and how long they stay.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    internal enum Layout { Free, Upright, Peek, Grid, Level, Here, Corners }
    internal enum Motion { None, Glide, Strafe, Air, Cross, Arc, Peek }

    /// <summary>Speeds in degrees per second, times in seconds, all at difficulty 1.</summary>
    internal sealed class Drill
    {
        public ScenarioInfo Info;
        public Layout Layout = Layout.Free;
        public Motion Motion = Motion.None;
        public int Count = 1;
        public double Radius;
        /// <summary>Above 0: sizes from Radius down to this, as if at different distances.</summary>
        public double RadiusFar;
        public double MinDist, MaxDist;
        /// <summary>Targets stay inside +-Yaw, +-Pitch.</summary>
        public double Yaw, Pitch;
        public int Cols, Rows;
        public double CellX, CellY;
        /// <summary>0 = stays until hit.</summary>
        public double Life;
        /// <summary>
        /// Above 0: every run has the same mix of lives from this up to Life, combined with the same mix of sizes, in shuffled order.
        /// </summary>
        public double LifeMin;
        /// <summary>Random pause before the next target.</summary>
        public double GapMin, GapMax;
        public double SpeedMin, SpeedMax, TurnMin, TurnMax, RiseMax;
        /// <summary>Glide only: how far it swings.</summary>
        public double Swing = 1;
        /// <summary>The shot only counts when scoped in after the target appeared.</summary>
        public bool FreshScope;
        /// <summary>Peek: number of walls; 1 = one long wall with a single edge to hold.</summary>
        public int Walls = 2;
        /// <summary>All targets are at head height, so the height of the crosshair can be judged.</summary>
        public bool Level;
        /// <summary>You wait for the target instead of moving to it, so first movements are not judged.</summary>
        public bool Waits;
        /// <summary>Above 0: the target can be seen this long before it may be shot.</summary>
        public double SignalMin, SignalMax;
        /// <summary>Above 0: this many targets wait and one lights up.</summary>
        public int Choices;
        /// <summary>This many of the rounds show a target to leave alone.</summary>
        public int Leaves;
        /// <summary>Any click answers the signal, wherever the aim is.</summary>
        public bool AnyClick;
        /// <summary>Only the first shot at each target counts.</summary>
        public bool OneShot;
        /// <summary>Above 0: seconds until the target shoots back; shorter with every win in a row, down to DuelMin.</summary>
        public double Duel, DuelMin;
        /// <summary>
        /// Enemies with head and body come from two inner edges. Every run has the same mix of sides, tight and wide swings and
        /// shoulder peeks, in shuffled order. SignalMin and SignalMax are then the wait before one starts to move.
        /// </summary>
        public bool Figure;
        /// <summary>
        /// Figure: a flash flies in before the enemy, see Flash.cs. SignalMin and SignalMax are then the wait before the orb. Two
        /// rounds of 16 have no flash and two no enemy.
        /// </summary>
        public bool Flash;
        /// <summary>Points rule: a hit on the body gets 25 points and is no win.</summary>
        public bool HeadOnly;
        /// <summary>Above 0: an enemy that has been visible this long shoots the player.</summary>
        public double Fire;
        /// <summary>Points rule: a hit after this many seconds or later gets nothing for speed.</summary>
        public double SlowAt;
        /// <summary>
        /// Skill score 50: hits per minute times accuracy, the share of time on target, or the share of the highest score in
        /// drills that end by count. Estimates, not measured on many players.
        /// </summary>
        public double Mid;
        public bool Moves { get { return Motion != Motion.None; } }
    }

    internal static class Drills
    {
        public const string MixId = "sens_mix";
        const string Delay = "The time includes the delay of your monitor and mouse.";

        public static readonly Drill[] All;
        public static readonly Drill Mix, MixGlide, MixStrafe;

        static Drills()
        {
            List<Drill> d = new List<Drill>();

            // Flicking
            d.Add(Flick("wide_flick", "Wide flicks", "One target at a time, far apart. Snap to it and click.",
                Skill.Flicking, 1.1, 12, 40, 40, 14, 55));
            d.Add(With(Flick("flick_vertical", "Vertical flicks", "Mostly up and down, the direction most players neglect.",
                Skill.Flicking, 1.2, 8, 28, 20, 18, 55), Layout.Upright, Motion.None));
            d.Add(Flick("flick_long", "Long flicks", "Big turns only. Use your whole arm.",
                Skill.Flicking, 1.4, 32, 70, 44, 14, 48));

            // Micro
            d.Add(Flick("micro", "Micro adjust", "Small targets close to your aim. Tiny, exact corrections.",
                Skill.Micro, 0.55, 1.6, 6, 14, 8, 70));
            d.Add(Flick("micro_tiny", "Pinpoint", "Very small targets, very close. Slow is fine, exact is the goal.",
                Skill.Micro, 0.3, 1, 3.5, 10, 6, 50));
            Drill peek = Brief(With(Flick("peek", "Head-height peeks", "Someone steps out from behind a wall for a moment, on any side. Keep your aim level.",
                Skill.Micro, 0.7, 0, 0, 24, 1, 24), Layout.Peek, Motion.Peek), 1.7, 0.3, 0.9);
            d.Add(peek);

            // Switching
            d.Add(Many(Flick("switch", "Target switch", "Three targets at once. Kill one, move straight to the next.",
                Skill.Switching, 1.2, 8, 26, 30, 12, 65)));
            d.Add(Many(Flick("switch_wide", "Wide switch", "Three targets far apart. Plan the next one while you shoot.",
                Skill.Switching, 1.5, 16, 45, 42, 14, 55)));
            Drill sm = Many(With(Flick("switch_move", "Moving switch", "Three targets that walk left and right. Pick, hit, move on.",
                Skill.Switching, 1.5, 8, 26, 28, 10, 45), Layout.Free, Motion.Strafe));
            Speeds(sm, 4, 9, 0.7, 1.6, 0);
            d.Add(sm);

            // Tracking
            d.Add(Track("track_smooth", "Smooth tracking", "Stay on a target that glides around. No clicking.",
                Skill.Tracking, Motion.Glide, 1.6, 33, 9, 0.55));
            d.Add(Speeds(Track("track_react", "Reactive tracking", "The target changes direction without warning. Stay on it.",
                Skill.Tracking, Motion.Strafe, 2.0, 28, 8, 0.45), 9, 18, 0.35, 1.2, 4));
            d.Add(Speeds(Track("track_strafe", "Strafe tracking", "Left, right, left, at head height, like a dodging player.",
                Skill.Tracking, Motion.Strafe, 1.4, 24, 0, 0.45), 8, 15, 0.25, 0.8, 0));
            d.Add(Speeds(Track("track_air", "Air tracking", "A jumping target. Follow the rise and the fall.",
                Skill.Tracking, Motion.Air, 2.0, 28, 9, 0.45), 6, 15, 0, 0, 0));
            d.Add(Speeds(Track("track_close", "Close and fast", "A big target right in front of you that dashes from side to side.",
                Skill.Tracking, Motion.Strafe, 4.5, 42, 6, 0.5), 25, 48, 0.3, 0.8, 5));

            // Speed
            d.Add(Grid("speed_grid", "Speed grid", "Three big targets on a grid. As many hits as you can.", 2.0, 5, 3, 6.5, 6, 125));
            d.Add(Grid("speed_cluster", "Speed cluster", "A tight grid. Quick wrist, short moves.", 1.1, 4, 4, 3.4, 3.4, 105));
            d.Add(Flick("speed_single", "Quick pops", "One big target after the other, never far away. Find a rhythm.",
                Skill.Speed, 2.0, 5, 16, 22, 12, 80));

            // Timing
            Drill cross = Brief(With(Flick("timing_cross", "Crossing targets", "Targets run across the screen. Click the moment you are on them.",
                Skill.Timing, 1.4, 0, 0, 26, 7, 24), Layout.Free, Motion.Cross), 0, 0.2, 0.6);
            Speeds(cross, 16, 30, 0, 0, 0);
            d.Add(cross);
            d.Add(Speeds(With(Flick("timing_strafe", "Strafe clicks", "One target walks left and right. One click, no spraying.",
                Skill.Timing, 1.2, 6, 20, 26, 8, 45), Layout.Free, Motion.Strafe), 7, 14, 0.4, 1.2, 0));
            Drill arc = Brief(With(Flick("timing_arc", "Clay shooting", "Targets fly up and fall down again. The top is the easy moment.",
                Skill.Timing, 1.5, 0, 0, 32, 14, 22), Layout.Free, Motion.Arc), 0, 0.2, 0.6);
            Speeds(arc, 5, 11, 0, 0, 0);
            d.Add(arc);

            // Scoped
            d.Add(Scoped(Flick("scope_flick", "Scoped flicks", "Stay scoped in and flick between small targets.",
                Skill.Scoped, 0.5, 2, 9, 15, 8, 50)));
            d.Add(Scoped(Speeds(Track("scope_track", "Scoped tracking", "Follow a slow, small target through the scope.",
                Skill.Scoped, Motion.Strafe, 0.8, 14, 4, 0.45), 3, 7, 0.6, 1.6, 1.5)));
            Drill quick = Scoped(Flick("scope_quick", "Quick scope", "Flick, scope in, shoot. Scope in again for every target.",
                Skill.Scoped, 0.9, 6, 20, 24, 8, 32));
            quick.FreshScope = true;
            d.Add(quick);

            // Reaction
            Drill go = Signal(Brief(Flick("react_simple", "Reaction test", "Click the moment the target changes, wherever you aim. Ten tries; clicking too soon loses the try. " + Delay,
                Skill.Reaction, 5, 0, 0, 0, 0, 0.81), 1.0, 0.5, 0.8), 1, 3.5);
            go.Layout = Layout.Here; go.AnyClick = true;
            d.Add(ByCount(go, 10, ScoreRule.Reaction, 32));
            Drill no = Brief(Flick("react_gonogo", "Shoot or leave", "Shoot one kind of target, leave the other alone. They differ in colour and shape. " + Delay,
                Skill.Reaction, 1.7, 4, 13, 13, 6, 0.6), 1.1, 0.6, 1.4);
            no.Leaves = 8; no.SlowAt = 1.1;
            d.Add(ByCount(no, 24, ScoreRule.Points, 45));
            Drill choice = Signal(Brief(Flick("react_choice", "Pick the signal", "Four targets wait. One lights up: flick to it and shoot. " + Delay,
                Skill.Reaction, 1.7, 0, 0, 16, 7, 0.55), 1.5, 0.3, 0.5), 0.8, 2.2);
            choice.Layout = Layout.Corners; choice.Choices = 4; choice.SlowAt = 1.5;
            d.Add(ByCount(choice, 16, ScoreRule.Points, 45));
            Drill peeks = Signal(Brief(With(Flick("react_peek", "Peek reaction", "Someone peeks out, left or right. Shoot the moment you see them, head or body. Shooting too soon loses the peek, and if you wait too long they shoot first. " + Delay,
                Skill.Reaction, 0.8, 0, 0, 12, 0.3, 0.45), Layout.Peek, Motion.Peek), 1.5, 0.5, 0.8), 0.8, 3.6);
            peeks.Figure = peeks.Level = peeks.Info.IsPeek = peeks.Info.CanAdapt = true;
            peeks.Fire = 1.15;
            d.Add(ByCount(peeks, 15, ScoreRule.Reaction, 50));
            d.Add(Brief(Flick("reflex", "Reflex", "Targets pop up without warning and vanish again. Be quick.",
                Skill.Reaction, 1.5, 5, 22, 26, 12, 24), 1.0, 0.3, 1.0));

            // Tactical
            d.Add(Range("range_easy", "Head range, easy", "Thirty heads at different distances, one after the other. Most stay long enough to be careful, some do not.", 0.75, 2.2, 0.8));
            d.Add(Range("range_medium", "Head range, medium", "Thirty heads. Some stay a while, some are gone in a blink. How many do you get?", 0.52, 1.4, 0.6));
            d.Add(Range("range_hard", "Head range, hard", "Thirty heads, most gone in well under a second. Nobody gets them all at first.", 0.42, 1.15, 0.35));
            Drill duel = Tactical(Brief(With(Flick("duel", "Duel", "A target steps out and shoots back if you are too slow. Every win in a row makes the next one faster.",
                Skill.Reaction, 0.8, 0, 0, 24, 0.3, 0.45), Layout.Peek, Motion.Peek), 0, 0.6, 1.5));
            duel.Duel = 1.4; duel.DuelMin = 0.7; duel.SlowAt = 1.4;
            d.Add(ByCount(duel, 20, ScoreRule.Points, 45));
            Drill hold = Tactical(Brief(With(Flick("angle_hold", "Angle hold", "Keep your crosshair at head height beside the edge. They swing out tight or wide, and you never know when.",
                Skill.Reaction, 0.7, 0, 0, 12, 0.3, 0.5), Layout.Peek, Motion.Peek), 1.5, 1.0, 3.0));
            hold.Walls = 1; hold.Waits = true; hold.SlowAt = 1.2;
            d.Add(ByCount(hold, 20, ScoreRule.Points, 60));
            Drill clear = Tactical(Brief(With(Flick("site_clear", "Corner clearing", "Four walls, eight corners, one target after the other in random order. Clear them as fast as you can.",
                Skill.Switching, 0.9, 0, 0, 42, 0.3, 45), Layout.Peek, Motion.Peek), 0, 0.05, 0.15));
            clear.Walls = 4;
            d.Add(clear);
            Drill tap = Tactical(Brief(With(Flick("one_tap", "One tap", "One small head, one bullet. Only the first shot counts, so be sure and then be quick.",
                Skill.Micro, 0.55, 3, 16, 18, 0.5, 38), Layout.Level, Motion.None), 0, 0.2, 0.4));
            tap.OneShot = true;
            d.Add(tap);

            // Situations
            Drill flash = Signal(Brief(With(Flick("flash", "Flash dodge", "A flash flies in. Look away before it goes off, turn back and hit the head. Sometimes there is no flash, sometimes nobody comes.",
                Skill.Reaction, 0.8, 0, 0, 12, 0.3, 0.62), Layout.Peek, Motion.Peek), 2.6, 0.5, 0.8), 0.6, 1.8);
            flash.Figure = flash.Flash = flash.HeadOnly = flash.Info.IsFlash = flash.Info.CanAdapt = true;
            flash.Leaves = 2; flash.Fire = flash.SlowAt = 1.3;
            flash.Info.Group = "Situations";
            d.Add(ByCount(flash, 16, ScoreRule.Points, 80));

            // Warm-up
            d.Add(Warm(Flick("warm_flick", "Easy flicks", "Large targets, short way. Loosen up, no hurry.",
                Skill.Flicking, 2.6, 6, 20, 24, 10, 60)));
            d.Add(Warm(Track("warm_track", "Easy tracking", "A large, slow target. Breathe and follow.",
                Skill.Tracking, Motion.Glide, 3.2, 22, 6, 0.75)));
            d[d.Count - 1].Swing = 0.6;
            d.Add(Warm(Flick("warm_micro", "Easy corrections", "Medium targets close by. Small, calm movements.",
                Skill.Micro, 1.1, 2.2, 7, 14, 8, 65)));

            All = d.ToArray();
            foreach (Drill x in All)
            {
                if (x.Info.Group == null) x.Info.Group = x.Info.IsWarmup ? "Warm-up" : Coach.Name(x.Info.Skill);
                if (x.Info.IsTracking) x.Info.ScoreRule = ScoreRule.Tracking;
                if (x.Info.Rounds == 0) x.Info.CanAdapt = true;
                x.Info.ShootsBack = x.Fire > 0;
                x.Info.MaxScore = Scoring.MaxScore(x, x.Info.Rounds);
            }

            Mix = Flick(MixId, "Sensitivity mix", "Flicks and tracking in turn.", Skill.Flicking, 1.1, 4, 32, 32, 12, 55);
            MixGlide = Track(MixId, "", "", Skill.Tracking, Motion.Glide, 1.6, 33, 9, 0.55);
            MixGlide.Swing = 0.6;
            MixStrafe = Speeds(Track(MixId, "", "", Skill.Tracking, Motion.Strafe, 2.0, 28, 8, 0.45), 9, 18, 0.35, 1.2, 4);
        }

        public static Drill Get(string id)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Info.Id == id) return All[i];
            return id == MixId ? Mix : null;
        }

        static Drill Flick(string id, string name, string blurb, Skill skill, double r, double min, double max,
            double yaw, double pitch, double mid)
        {
            Drill d = new Drill();
            ScenarioInfo s = new ScenarioInfo();
            s.Id = id; s.Name = name; s.Blurb = blurb; s.Skill = skill; s.DefaultSeconds = 60;
            d.Info = s; d.Radius = r; d.MinDist = min; d.MaxDist = max; d.Yaw = yaw; d.Pitch = pitch; d.Mid = mid;
            return d;
        }

        static Drill Track(string id, string name, string blurb, Skill skill, Motion m, double r, double yaw, double pitch, double mid)
        {
            Drill d = Flick(id, name, blurb, skill, r, 0, 0, yaw, pitch, mid);
            d.Motion = m;
            d.Info.IsTracking = true;
            return d;
        }

        static Drill Grid(string id, string name, string blurb, double r, int cols, int rows, double cx, double cy, double mid)
        {
            Drill d = Many(Flick(id, name, blurb, Skill.Speed, r, 0, 0, 0, 0, mid));
            d.Layout = Layout.Grid; d.Cols = cols; d.Rows = rows; d.CellX = cx; d.CellY = cy;
            return d;
        }

        static Drill With(Drill d, Layout l, Motion m) { d.Layout = l; d.Motion = m; return d; }
        static Drill Many(Drill d) { d.Count = 3; return d; }
        static Drill Brief(Drill d, double life, double gapMin, double gapMax)
        {
            d.Life = life; d.GapMin = gapMin; d.GapMax = gapMax;
            return d;
        }
        static Drill Speeds(Drill d, double min, double max, double turnMin, double turnMax, double rise)
        {
            d.SpeedMin = min; d.SpeedMax = max; d.TurnMin = turnMin; d.TurnMax = turnMax; d.RiseMax = rise;
            return d;
        }
        /// <summary>Ends after so many rounds. The seconds are what that usually takes.</summary>
        static Drill ByCount(Drill d, int rounds, ScoreRule rule, double seconds)
        {
            d.Info.Rounds = rounds; d.Info.ScoreRule = rule; d.Info.DefaultSeconds = seconds;
            return d;
        }
        static Drill Signal(Drill d, double min, double max) { d.SignalMin = min; d.SignalMax = max; return d; }
        static Drill Tactical(Drill d) { d.Info.Group = "Tactical"; d.Level = true; return d; }
        static Drill Range(string id, string name, string blurb, double lifeMin, double life, double mid)
        {
            Drill d = Tactical(Brief(With(Flick(id, name, blurb, Skill.Flicking, 1.2, 6, 30, 30, 0.3, mid), Layout.Level, Motion.None), life, 0.3, 0.6));
            d.RadiusFar = 0.5; d.LifeMin = lifeMin; d.SlowAt = life;
            return ByCount(d, 30, ScoreRule.Count, 40);
        }
        static Drill Scoped(Drill d) { d.Info.IsScoped = true; return d; }
        static Drill Warm(Drill d) { d.Info.IsWarmup = true; return d; }
    }

    /// <summary>SplitMix64: small, and the same on every runtime, so a seed always means the same targets.</summary>
    internal sealed class Rng
    {
        ulong s;
        public Rng(int seed) { Seed(seed); }
        public void Seed(int seed) { s = unchecked((ulong)(long)seed * 0x9E3779B97F4A7C15UL + 0x1234567UL); }
        public double Next()
        {
            unchecked
            {
                s += 0x9E3779B97F4A7C15UL;
                ulong z = s;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                return (z >> 11) * (1.0 / 9007199254740992.0);
            }
        }
        public double Range(double a, double b) { return a + (b - a) * Next(); }
        public int Int(int n) { return Math.Min(n - 1, (int)(Next() * n)); }
    }

    /// <summary>
    /// Moves one target. Speed scaling stretches time instead of changing the path, so a faster target stays within the
    /// same limits.
    /// </summary>
    internal sealed class Mover
    {
        const double Gravity = 30;
        /// <summary>Seconds a peeking target needs to step out, and to step back at the end of its life.</summary>
        public const double PeekSlide = 0.16;

        Drill d;
        readonly Rng rng = new Rng(0);      // its own dice: targets may be moved in any order
        double x0, y0, vx, vy, left, time, slide, life;
        readonly double[] amp = new double[5], freq = new double[5];

        public double X, Y;
        /// <summary>Time until it has crossed or fallen, for motions that end by themselves; otherwise 0.</summary>
        public double OwnLife;

        public void Start(Drill drill, int seed, double x, double y)
        {
            d = drill;
            rng.Seed(seed);
            X = x0 = x; Y = y0 = y;
            vx = vy = left = time = OwnLife = 0;
            life = d.Life;
            switch (d.Motion)
            {
                case Motion.Glide:
                    // Sums of sines that all start at zero, so the target starts where the player looks.
                    Sine(0, 20, 0.10, 0.14); Sine(1, 9, 0.22, 0.30); Sine(2, 3, 0.45, 0.60);
                    Sine(3, 5.5, 0.13, 0.19); Sine(4, 2.5, 0.33, 0.45);
                    break;
                case Motion.Strafe:
                    vx = rng.Next() < 0.5 ? -1 : 1;
                    break;
                case Motion.Air:
                    vx = (rng.Next() < 0.5 ? -1 : 1) * rng.Range(d.SpeedMin, d.SpeedMax);
                    break;
                case Motion.Cross:
                {
                    double side = rng.Next() < 0.5 ? -1 : 1;
                    X = side * rng.Range(d.Yaw * 0.7, d.Yaw);
                    Y = rng.Range(-d.Pitch, d.Pitch);
                    vx = -side * rng.Range(d.SpeedMin, d.SpeedMax);
                    OwnLife = 2 * Math.Abs(X / vx);
                    break;
                }
                case Motion.Arc:
                {
                    X = rng.Range(-18, 18);
                    Y = -d.Pitch;
                    vx = (X > 0 ? -1 : 1) * rng.Range(d.SpeedMin, d.SpeedMax);
                    vy = Math.Sqrt(2 * Gravity * rng.Range(d.Pitch, 2 * d.Pitch));
                    OwnLife = 2 * vy / Gravity;
                    break;
                }
            }
        }

        /// <summary>After Start: how far to step out, right positive, and in how many seconds.</summary>
        public void StepOut(double way, double seconds) { vx = way; slide = seconds; }
        /// <summary>The same, back behind the wall after total seconds.</summary>
        public void StepOut(double way, double seconds, double total) { StepOut(way, seconds); life = total; }

        void Sine(int i, double a, double lo, double hi)
        {
            freq[i] = 2 * Math.PI * rng.Range(lo, hi);
            amp[i] = d.Swing * (rng.Next() < 0.5 ? -a : a);
        }

        public void Step(double dt)
        {
            time += dt;
            switch (d.Motion)
            {
                case Motion.Glide:
                    X = x0 + amp[0] * Math.Sin(freq[0] * time) + amp[1] * Math.Sin(freq[1] * time) + amp[2] * Math.Sin(freq[2] * time);
                    Y = y0 + amp[3] * Math.Sin(freq[3] * time) + amp[4] * Math.Sin(freq[4] * time);
                    return;
                case Motion.Strafe:
                    // Turns at their exact moment, so the path does not depend on the step size.
                    while (left < dt)
                    {
                        X += vx * left; Y += vy * left;
                        dt -= left;
                        Turn();
                    }
                    left -= dt;
                    break;
                case Motion.Air:
                    vy -= Gravity * dt;
                    if (Y <= -d.Pitch && vy < 0)
                    {
                        vy = Math.Sqrt(2 * Gravity * rng.Range(0.6 * d.Pitch, 1.9 * d.Pitch));
                        double way = rng.Range(d.SpeedMin, d.SpeedMax) * (rng.Next() < 0.6 ? -Math.Sign(vx) : Math.Sign(vx));
                        if (Math.Abs(X + way * 2 * vy / Gravity) > d.Yaw) way = -Math.Sign(X) * Math.Abs(way);
                        vx = way;
                    }
                    break;
                case Motion.Arc:
                    vy -= Gravity * dt;
                    break;
                case Motion.Peek:
                    // Without a life of its own it stays out.
                    X = x0 + vx * Math.Max(0, Math.Min(1, (life > 0 ? Math.Min(time, life - time) : time) / slide));
                    return;
            }
            X += vx * dt;
            Y += vy * dt;
        }

        void Turn()
        {
            double secs = rng.Range(d.TurnMin, d.TurnMax), speed = rng.Range(d.SpeedMin, d.SpeedMax);
            left = secs;
            // Mostly a full turn, sometimes only a change of speed, so it cannot be guessed.
            double dir = rng.Next() < 0.75 ? -Math.Sign(vx) : Math.Sign(vx);
            if (Math.Abs(X + dir * speed * secs) > d.Yaw) dir = X > 0 ? -1 : 1;
            vx = dir * speed;
            vy = rng.Range(-d.RiseMax, d.RiseMax);
            if (Math.Abs(Y + vy * secs) > d.Pitch) vy = Y > 0 ? -Math.Abs(vy) : Math.Abs(vy);
        }
    }
}
