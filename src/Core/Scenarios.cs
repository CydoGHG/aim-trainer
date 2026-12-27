// Runs a drill. Targets move in 4 ms steps and everything happens at times that do not depend on the frame rate, so 60
// and 500 fps give the same record.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    /// <summary>Score rules, shared by the live run and the analyzer so both always agree.</summary>
    internal static class Scoring
    {
        /// <summary>Targets move and tracking is judged every 4 ms.</summary>
        public const double Step = 0.004;

        /// <summary>100 per kill, 25 off per miss, 100 per second on a tracking target.</summary>
        public static double Score(int kills, int misses, int hotSteps)
        {
            return Math.Max(0, Math.Round(100.0 * kills - 25.0 * misses + 100.0 * Step * hotSteps, 1));
        }

        /// <summary>
        /// Highest believable score: four times a regular player's hits in timed drills, otherwise what the rule allows. The
        /// only place for this, also for imports and the online leaderboard.
        /// </summary>
        public static double MaxScore(Drill d, int rounds)
        {
            switch (d.Info.ScoreRule)
            {
                case ScoreRule.Tracking: return 100 * d.Info.DefaultSeconds;
                case ScoreRule.Count: return 100 * rounds + 99.9;
                case ScoreRule.Points: return 100 * rounds - 50 * Math.Min(rounds, d.Leaves);
                case ScoreRule.Reaction: return 1000 - 1000 * TooSoon;
                default: return 400 * d.Mid * d.Info.DefaultSeconds / 60;
            }
        }

        /// <summary>Nobody answers a signal within 100 ms, so an earlier click was a guess.</summary>
        public const double TooSoon = 0.1;

        /// <summary>A click before the signal, or too soon after it to be an answer.</summary>
        public static bool Early(TargetTrack t, double at) { return t.GoT > t.SpawnT && at < t.GoT + TooSoon; }

        /// <summary>From when on the target could be shot.</summary>
        public static double Start(TargetTrack t) { return Math.Max(t.SpawnT, Math.Max(t.VisibleT, t.GoT)); }

        /// <summary>0..100 where 50 is meant to be a regular player.</summary>
        public static double FlickSkill(double mid, double kills, double shots, double seconds)
        {
            if (kills <= 0 || seconds <= 0) return 0;
            double rate = kills * 60 / seconds * (kills / Math.Max(kills, shots));
            return 100 * (1 - Math.Pow(2, -rate / mid));
        }

        public static double TrackSkill(double mid, double onTargetPct)
        {
            double p = Math.Max(0, Math.Min(1, onTargetPct / 100));
            return 100 * Math.Pow(p, Math.Log(0.5) / Math.Log(mid));
        }

        /// <summary>Makes easier and harder versions of a drill comparable. Difficulty 1 changes nothing.</summary>
        public static double AtDifficulty(double skill, double difficulty)
        {
            if (difficulty == 1 || !(difficulty > 0)) return skill;
            return 100 * (1 - Math.Pow(1 - Math.Min(0.9999, skill / 100), Math.Sqrt(difficulty)));
        }
    }

    /// <summary>
    /// The memory drill: when each target of a sequence lights up. The same for every run, so a replay can work it out again.
    /// Times are seconds from the first moment the targets can be seen, before RunRecord.SpeedScale.
    /// </summary>
    internal static class Memory
    {
        public const int Most = 6;
        const double Lead = 0.6, Every = 0.6, On = 0.42;

        public static bool Lit(int place, double since) { double t = since - Lead - place * Every; return t >= 0 && t < On; }
        /// <summary>When they may be shot.</summary>
        public static double Go(int length) { return Lead + length * Every + 0.2; }

        /// <summary>The sequence a round belongs to, and the first round of it.</summary>
        public static int Of(Drill d, int round, out int first)
        {
            first = 0;
            for (int i = 0; i < d.Order.Length; i++) { if (round < first + d.Order[i]) return i; first += d.Order[i]; }
            return d.Order.Length;
        }
    }

    /// <summary>What happened in the rounds so far. Counted the same way in the live run and in the analyzer.</summary>
    internal sealed class Tally
    {
        const int MinTries = 5;         // a median of fewer tries is luck

        readonly Drill d;
        readonly double[] times;        // seconds, sorted
        double speed;
        int streak;
        public double Last;             // seconds of the last round, 0 when it was lost
        public double LastLate;         // seconds the player was later than the enemy, 0 = never shot
        public TryEnd End;
        public int Bodies;              // hit, but only the head is a win
        public int Rounds, Hits, Left, Wrong, Early, Late, Missed, Shot, Over, BestStreak;

        public Tally(Drill drill) { d = drill; times = new double[drill.Info.Rounds]; }

        public int Streak { get { return streak; } }

        void Round(bool won)
        {
            Rounds++;
            streak = won ? streak + 1 : 0;
            BestStreak = Math.Max(BestStreak, streak);
        }

        public void Hit(double seconds, bool head)
        {
            LastLate = 0;
            if (d.HeadOnly && !head)
            {
                Bodies++;
                End = TryEnd.Body;
                Last = 0;
                Round(false);
                return;
            }
            if (Hits == times.Length) return;
            int i = Hits++;
            for (; i > 0 && times[i - 1] > seconds; i--) times[i] = times[i - 1];
            times[i] = Last = seconds;
            if (d.SlowAt > 0) speed += Math.Max(0, 1 - seconds / d.SlowAt);
            End = TryEnd.Hit;
            Round(true);
        }

        /// <summary>How a round without a hit ended. shot: by a click. fired: at least one shot at the target missed.</summary>
        /// <param name="lost">the player had already been shot by somebody in this fight</param>
        public static TryEnd EndOf(Drill d, TargetTrack t, bool shot, bool fired, bool lost)
        {
            if (t.ShotT > 0) return TryEnd.Shot;
            if (lost) return TryEnd.FightOver;
            if (shot && d.Order != null) return TryEnd.WrongShot;
            if (t.Kind == TargetState.Leave) return shot ? TryEnd.WrongShot : TryEnd.LeftAlone;
            return shot && d.Info.Walk == 0 && Scoring.Early(t, t.EndT) ? TryEnd.TooSoon : fired ? TryEnd.Missed : TryEnd.TooLate;
        }

        /// <summary>
        /// Targets in a fight or sequence that was already lost, for EndOf. Those of one fight or sequence follow each other in
        /// the list; in a sequence the first one without a hit is the one it was lost with.
        /// </summary>
        public static HashSet<int> LostBefore(RunRecord r, Drill d)
        {
            HashSet<int> l = new HashSet<int>(), fights = new HashSet<int>();
            if (d.Fight > 0)
            {
                foreach (TargetTrack t in r.Targets) if (t.ShotT > 0) fights.Add(t.Id / d.Fight);
                foreach (TargetTrack t in r.Targets) if (fights.Contains(t.Id / d.Fight)) l.Add(t.Id);
            }
            if (d.Order != null)
                foreach (TargetTrack t in r.Targets)
                {
                    int first, k = Memory.Of(d, t.Id, out first);
                    if (!t.Killed && !fights.Add(k)) l.Add(t.Id);
                }
            return l;
        }

        /// <summary>The run was left while this enemy was still alive, so it counts for nothing.</summary>
        public static bool Open(RunRecord r, Drill d, TargetTrack t)
        {
            return d.Fight > 0 && !t.Killed && r.Rounds < d.Info.Rounds && t.EndT >= r.Duration;
        }

        /// <summary>Spray: bullets that missed or were never fired.</summary>
        public void Skip(int n) { for (int i = 0; i < n; i++) Round(false); Last = 0; End = TryEnd.Missed; }

        /// <summary>A round that ended without a hit.</summary>
        public void Lost(TargetTrack t, bool shot, bool fired, bool lost = false)
        {
            End = EndOf(d, t, shot, fired, lost);
            if (End == TryEnd.WrongShot) Wrong++;
            else if (End == TryEnd.LeftAlone) Left++;
            else if (End == TryEnd.TooSoon) Early++;
            else if (End == TryEnd.FightOver) Over++;
            else { Late++; if (fired) Missed++; if (End == TryEnd.Shot) Shot++; }
            LastLate = End == TryEnd.Shot && shot ? t.EndT - t.ShotT : 0;
            Last = 0;
            Round(End == TryEnd.LeftAlone);
        }

        public double Median { get { return Hits == 0 ? 0 : (times[(Hits - 1) / 2] + times[Hits / 2]) / 2; } }
        public double Best { get { return Hits == 0 ? 0 : times[0]; } }
        public double Average { get { double s = 0; for (int i = 0; i < Hits; i++) s += times[i]; return Hits == 0 ? 0 : s / Hits; } }
        public double Spread
        {
            get
            {
                double m = Average, s = 0;
                for (int i = 0; i < Hits; i++) s += (times[i] - m) * (times[i] - m);
                return Hits < 2 ? 0 : Math.Sqrt(s / (Hits - 1));
            }
        }

        /// <summary>live: the run still goes on, so the first hits count although they are too few for a result.</summary>
        public double Score(int misses, bool live)
        {
            double v;
            switch (d.Info.ScoreRule)
            {
                case ScoreRule.Count: v = Hits == 0 ? 0 : 100 * Hits + 99.9 * speed / Hits; break;
                case ScoreRule.Reaction: v = Hits < (live ? 1 : MinTries) ? 0 : 1000 - 1000 * Median - 25 * (Rounds - Hits); break;
                // Shooting the wrong kind loses the 50 for leaving it, 25 as a miss and 25 more: guessing never pays.
                default: v = 50 * Hits + 25 * Bodies + 50 * speed + 50 * Left - 25 * Wrong - 25 * misses; break;
            }
            return Math.Max(0, Math.Round(v, 1));
        }
    }

    public static class Scenarios
    {
        static readonly IList<ScenarioInfo> all = Infos();
        static readonly IList<string> order = Array.AsReadOnly(new string[]
            { "wide_flick", "track_smooth", "micro", "track_react", "switch", "speed_grid" });

        static IList<ScenarioInfo> Infos()
        {
            ScenarioInfo[] a = new ScenarioInfo[Drills.All.Length];
            for (int i = 0; i < a.Length; i++) a[i] = Drills.All[i].Info;
            return Array.AsReadOnly(a);
        }

        /// <summary>Every drill the player can pick, warm-ups last. "sens_mix" is left out.</summary>
        public static IList<ScenarioInfo> All { get { return all; } }
        public static IList<string> BalancedOrder { get { return order; } }

        /// <summary>The x in "x of 30", for drills with ScoreRule.Count; -1 for others.</summary>
        public static int HitsFromScore(string id, double score)
        {
            Drill d = Drills.Get(id);
            if (d == null || d.Info.ScoreRule != ScoreRule.Count) return -1;
            return Math.Max(0, Math.Min(d.Info.Rounds, (int)Math.Floor((score + 0.01) / 100)));
        }

        /// <summary>Null for an unknown id (a file may come from a newer version).</summary>
        public static ScenarioInfo Get(string id)
        {
            Drill d = Drills.Get(id);
            return d == null ? null : d.Info;
        }

        /// <summary>A complete run: all rounds in drills that end by count, the default length in the others.</summary>
        internal static bool FullLength(ScenarioInfo i, double duration, int rounds)
        {
            if (i.Lives > 0) return rounds >= i.Lives && rounds <= i.Rounds;     // a longer run is a better one
            return i.Rounds > 0 ? rounds == i.Rounds : Math.Abs(duration - i.DefaultSeconds) < 0.01;
        }

        /// <summary>Played to its end, not left early. won: rounds that were won.</summary>
        internal static bool Ended(ScenarioInfo i, int rounds, int won)
        {
            return rounds >= i.Rounds || (i.Lives > 0 && rounds - won >= i.Lives);
        }

        static bool Ended(ScenarioInfo i, RunRecord r)
        {
            if (i.Lives == 0) return true;      // see FullLength
            int won = 0;
            foreach (TargetTrack t in r.Targets) if (t.Killed) won++;
            return Ended(i, r.Rounds, won);
        }

        /// <summary>
        /// Drills that end by count ignore seconds, and unless ScenarioInfo.CanAdapt they are never adaptive, so every run of
        /// one is the same test.
        /// options may be null. A scoped drill without an optic gets the game's first one. The record's ScopeSensRatio is
        /// set for the game's default setting; overwrite it when the player has their own.
        /// </summary>
        public static IScenarioRun Create(string id, double seconds, int seed, GameId game, RunOptions options)
        {
            Drill d = Drills.Get(id);
            if (d == null) throw new ArgumentException("Unknown scenario: " + id, "id");
            if (!(seconds > 0) || seconds > 3600) throw new ArgumentOutOfRangeException("seconds");
            if (d.Info.Walk == 2) return new RoomsRun(d, seed, game, options ?? new RunOptions());
            if (d.Info.Walk > 0) return new WalkRun(d, seed, game, options ?? new RunOptions());
            return new ScenarioRun(d, seconds, seed, game, options ?? new RunOptions());
        }

        /// <summary>
        /// Counts for the leaderboard: the drill's own size, speed and length (or all of its rounds), not adaptive, enemies
        /// shoot back, no warm-up, mode "train" or "balanced".
        /// </summary>
        public static bool IsRanked(RunRecord r)
        {
            Drill d = Drills.Get(r.ScenarioId);
            return d != null && !Drills.IsTest(r.ScenarioId) && !d.Info.IsWarmup && !r.Adaptive && r.SizeScale == 1 && r.SpeedScale == 1
                && !(r.HoldFire && d.Fire > 0) && !(d.Flash && r.Rules < Flash.Rules) && FullLength(d.Info, r.Duration, r.Rounds) && Ended(d.Info, r) && (r.Mode == "train" || r.Mode == "balanced");
        }
    }

    internal sealed class ScenarioRun : IScenarioRun
    {
        const double Never = double.MaxValue;
        const double AdaptSegment = 4;          // an adaptive tracking target changes size this often
        const double AdaptLife = 2.2;           // still targets vanish in adaptive runs, or speed would not matter
        const double FarLife = 1.1;             // the furthest targets stay this much longer, the nearest as much shorter
        const double PeekMargin = 0.3;          // degrees behind the edge, so that no outline shows
        const double MaxPeek = 1.75;            // the walls hide nothing bigger
        const double MaxFight = 1.4;            // the pillars of a fight are narrower
        const double ShoulderLife = 0.65;       // a shoulder peek is this much shorter than a full one
        const double UpStep = 0.05;             // four ups per down hold 80 % success
        const double EasyEnd = 0.2;             // difficulty never goes below this
        const double AfterShot = 0.6;           // an enemy that fired stays this long, to see how late the player was

        sealed class Slot
        {
            public TargetTrack T;               // null = waiting for RespawnAt
            public readonly Mover M = new Mover();
            public double Speed, DieAt, RespawnAt, FireAt = Never;
            public bool Fired;                  // shot at, without a hit
        }

        readonly Drill main;
        readonly double duration;
        readonly Rng rng;
        readonly RunRecord rec = new RunRecord();
        readonly TargetShape shape;
        readonly double sizeScale, speedScale;
        readonly bool adaptive, holdFire;

        // Phases: one for normal drills, flicks and tracking in turn in the sensitivity test.
        readonly double[] phaseStart;
        readonly Drill[] phaseDrill;
        readonly int[] bands = { 0, 1, 2 };
        int bandAt;
        int phase = -1;
        Drill cur;

        // In drills with a choice slot 0 holds the target that lights up and the others only stand there.
        readonly Slot[] slots = { new Slot(), new Slot(), new Slot(), new Slot(), new Slot(), new Slot() };
        int slotCount;
        readonly TargetTrack[] pool, trackPool;     // trackPool: the long tracks of the mix's tracking phases
        int poolNext, trackPoolNext;
        double fromYaw, fromPitch;              // last target's position
        bool seenOne;
        int peekEdge = -1;
        int holdSide, corner = -1;
        readonly Tally tally;                   // null in drills that end by time
        readonly int[] mix;                     // per round: which size and life, or which side and kind of peek
        readonly bool swap;                     // peeks: swaps the sides of the mix
        readonly FlashTrack[] flashPool = new FlashTrack[0];
        FlashTrack flash;                       // in the air, or the last one that went off
        FlashModel flashModel, poppedModel;
        float popYaw;
        bool poppedBehind;
        double popAt = Never, lastPop = -1, lastBlind;
        int pops;
        readonly bool[] leave;                  // per round: show the kind to leave alone
        bool fightLost;                         // somebody in this fight has shot the player
        readonly int[] places = { 0, 1, 2, 3 }; // walls of a fight, the first ones are used
        readonly BulletMark[] marks = new BulletMark[0];
        int fired, firedAll, hitAll;            // spray: bullets of this spray, and of the whole run
        bool firing;
        double fireStart, bulletAt = Never;
        TargetTrack sprayed;                    // the last target, shown grey until the next one comes
        int next;                               // memory: the slot to hit now; those before it are done
        double seqStart, seqGo;                 // memory: first light, and when they may be shot
        readonly int[] cells = { 0, 1, 2, 3, 4, 5, 6, 7 };
        bool over;

        TargetTrack track;                      // current target to follow
        readonly Mover trackMover = new Mover();
        int trackIdx;                           // next step to judge
        double trackOrigin;                     // start of this path and number of steps since then
        int trackSteps;

        int hotSteps, kills, misses, missesHere;
        double difficulty = 1;
        double now, shotAt = -1;
        float aimYaw, aimPitch;
        bool scoped, finished;
        double scopedSince;

        public ScenarioRun(Drill drill, double seconds, int seed, GameId game, RunOptions o)
        {
            main = drill;
            rng = new Rng(seed);
            TargetStyle style = o.Style ?? new TargetStyle();
            shape = style.Shape;
            sizeScale = Limit(style.SizeScale);
            speedScale = Limit(style.SpeedScale);
            int rounds = drill.Info.Rounds;
            adaptive = o.Adaptive && drill.Info.CanAdapt;
            holdFire = o.HoldFire;
            double slowest = speedScale * (adaptive ? Math.Pow(EasyEnd, 0.4) : 1);
            if (rounds > 0)
            {
                tally = new Tally(drill);
                double longest = drill.GapMax + drill.SignalMax + (drill.Flash ? Flash.Apart + 5 : 0) + (drill.Fight > 0 ? 5 : 0) + (FarLife * drill.Life + drill.Duel + 2 * Mover.PeekSlide) / slowest;
                seconds = Math.Ceiling(rounds * longest) + 1;
                if (drill.Spray != null)
                {
                    marks = new BulletMark[drill.Spray.Length];
                    seconds = 1 + rounds / marks.Length * (drill.GapMax + (drill.Life + marks.Length * drill.Spray.Gap) / speedScale);
                }
                if (drill.Order != null)
                {
                    seconds = 1;
                    foreach (int n in drill.Order) seconds += drill.GapMax + (Memory.Go(n) + n * drill.Life) / speedScale;
                }
            }
            duration = Quant(seconds);
            if (drill.LifeMin > 0 || drill.Figure)
            {
                int parts = drill.Fight > 0 ? rounds / drill.Fight : rounds;
                mix = new int[parts];
                for (int i = 0; i < parts; i++) mix[i] = i;
                if (drill.Ramp > 0)
                {
                    // Nobody plays all of these rounds, so every ten of them hold both sides and all ways to step out.
                    int tens = parts / 10;
                    for (int i = 0; i < parts; i++) mix[i] = i % 10 * tens + (i / 10 + i % 10) % tens;
                    for (int i = 0; i < parts; i++) { int first = i / 10 * 10, k = i + rng.Int(first + 10 - i), x = mix[i]; mix[i] = mix[k]; mix[k] = x; }
                }
                else for (int i = parts - 1; i > 0; i--) { int k = rng.Int(i + 1), x = mix[i]; mix[i] = mix[k]; mix[k] = x; }
            }
            if (drill.Figure) swap = rng.Next() < 0.5;
            if (drill.Flash)
            {
                flashPool = new FlashTrack[rounds];
                for (int i = 0; i < rounds; i++) { flashPool[i] = new FlashTrack(); flashPool[i].Points.Capacity = (int)(Flash.MaxWindUp / Flash.PointStep) + 4; }
                rec.Flashes = new List<FlashTrack>(rounds);
            }
            else if (drill.Leaves > 0)
            {
                leave = new bool[rounds];
                for (int i = 0; i < drill.Leaves; i++) leave[i] = true;
                for (int i = rounds - 1; i > 0; i--) { int k = rng.Int(i + 1); bool x = leave[i]; leave[i] = leave[k]; leave[k] = x; }
            }
            if (adaptive) difficulty = Clamp(o.StartDifficulty);

            rec.ScenarioId = drill.Info.Id;
            rec.Seed = seed;
            rec.Duration = duration;
            rec.Mode = "train";
            rec.Game = game;
            rec.SizeScale = sizeScale; rec.SpeedScale = speedScale; rec.Adaptive = adaptive; rec.EndDifficulty = difficulty; rec.HoldFire = holdFire; rec.Rules = drill.Flash ? Flash.Rules : drill.Spray != null ? Pattern.Rules : 0;
            OpticInfo optic = Optics.Get(game, o.OpticId);
            if (optic == null && drill.Info.IsScoped) optic = Optics.For(game)[0];
            if (optic != null)
            {
                rec.OpticId = optic.Id;
                rec.ScopeSensRatio = Optics.SensRatio(game, optic.Id, optic.SettingDefault);
            }
            rec.Samples = new List<AimSample>((int)Math.Min(1000000, 8000 * seconds) + 16);
            rec.Clicks = new List<ClickEvent>((int)Math.Min(20000, 20 * seconds) + 16);
            rec.Scope = new List<ScopeEvent>((int)Math.Min(20000, 10 * seconds) + 16);

            if (drill == Drills.Mix)
            {
                int pairs = Math.Max(1, (int)Math.Round(duration / 12.5));
                phaseStart = new double[pairs * 2];
                phaseDrill = new Drill[pairs * 2];
                for (int i = 0; i < phaseStart.Length; i++)
                {
                    phaseStart[i] = Quant(Math.Round(duration * i / phaseStart.Length / Scoring.Step) * Scoring.Step);
                    phaseDrill[i] = i % 2 == 0 ? Drills.Mix : i % 4 == 1 ? Drills.MixGlide : Drills.MixStrafe;
                }
            }
            else if (drill.Parts != null) SensScenarios.Order(drill, seed, duration, out phaseDrill, out phaseStart);
            else
            {
                phaseStart = new double[] { 0 };
                phaseDrill = new Drill[] { drill };
            }

            int count, points;
            if (drill.Info.IsTracking)
            {
                count = adaptive ? (int)(duration / AdaptSegment) + 2 : 1;
                points = (int)Math.Ceiling((adaptive ? AdaptSegment : duration) / Scoring.Step) + 4;
            }
            else
            {
                count = rounds > 0 ? rounds * Math.Max(1, drill.Choices) + 4 : (int)Math.Min(20000, 10 * seconds) + 8;
                points = drill.Figure ? (int)(FarLife * drill.Life / slowest / Scoring.Step) + 8 : drill.Moves ? 1000 : 1;
                if (drill.Moves && rounds == 0) count = (int)Math.Min(20000, 4 * seconds) + 8;      // room for 4 seconds each, nobody hits more a second
            }
            pool = new TargetTrack[count];
            for (int i = 0; i < count; i++) pool[i] = NewTrack(points);
            trackPool = new TargetTrack[drill.Mixed ? phaseStart.Length : 0];
            for (int i = 0; i < trackPool.Length; i++) trackPool[i] = NewTrack((int)Math.Ceiling(duration / (drill.Parts != null ? Math.Min(2, trackPool.Length) : trackPool.Length) / Scoring.Step) + 8);
            rec.Targets = new List<TargetTrack>(count + 8);
            if (drill.Layout == Layout.Peek) BuildWalls();
            EnterPhase(0);
        }

        /// <summary>All stored times are whole 0.1 microseconds, so saving a run and loading it changes nothing.</summary>
        static double Quant(double t) { return Math.Round(t * 1e7) / 1e7; }
        static double Limit(double v) { return double.IsNaN(v) ? 1 : Math.Max(0.4, Math.Min(2.5, v)); }
        static double Clamp(double v) { return double.IsNaN(v) ? 1 : Math.Max(EasyEnd, Math.Min(10, v)); }

        static TargetTrack NewTrack(int points)
        {
            TargetTrack t = new TargetTrack();
            t.Points = new List<TargetPoint>(points);
            return t;
        }

        double SizeNow { get { return sizeScale * Math.Pow(difficulty, -0.6); } }
        double SpeedNow { get { return speedScale * Math.Pow(difficulty, 0.4) * (cur.Ramp > 0 ? Math.Pow(cur.Ramp, tally.Rounds) : 1); } }

        void Learn(double steps) { if (adaptive) difficulty = Clamp(difficulty * Math.Exp(steps * UpStep)); }

        // ---- targets ----

        /// <summary>Walls with an edge on each side. They stand still all run long, so they announce nothing.</summary>
        void BuildWalls()
        {
            if (main.Walls == 1) holdSide = rng.Next() < 0.5 ? -1 : 1;
            if (main.Figure && main.Fight == 0)
            {
                // A wide gap between two walls: both edges are equally far from the middle, where the crosshair waits.
                if (main.Smoke)
                {
                    rec.Rules = SmokeCover.Rules;
                    rec.Occluders.Add(SmokeCover.Create(rng.Range(11.25, 12.25)));
                    return;
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    double edge = side * rng.Range(5.6, 6.4), end = edge + side * rng.Range(14, 17);
                    Occluder g = new Occluder();
                    g.YawLeft = (float)Math.Min(edge, end); g.YawRight = (float)Math.Max(edge, end);
                    g.PitchBottom = -25; g.PitchTop = 8;
                    rec.Occluders.Add(g);
                }
                return;
            }
            for (int i = 1 - main.Walls; i < main.Walls; i += 2)
            {
                double middle = i * 13 + rng.Range(-3, 3), half = rng.Range(3.8, 4.5);
                if (main.Walls == 1) { half = 45; middle = rng.Range(-3, 3) - holdSide * half; }    // its other end is out of sight
                else if (main.Walls == 4) { middle = i * 11 + rng.Range(-2, 2); half = rng.Range(3, 3.6); }
                Occluder w = new Occluder();
                w.YawLeft = (float)(middle - half); w.YawRight = (float)(middle + half);
                w.PitchBottom = -25; w.PitchTop = 8;
                rec.Occluders.Add(w);
            }
        }

        /// <summary>A hidden place behind one of the edges, never the last one again unless there is only one.</summary>
        void PickPeek(double radius, out double yaw, out double pitch, out double way, out double slide)
        {
            int edges = rec.Occluders.Count * 2;
            int e = holdSide != 0 ? (holdSide < 0 ? 0 : 1) : peekEdge < 0 ? rng.Int(edges) : (peekEdge + 1 + rng.Int(edges - 1)) % edges;
            peekEdge = e;
            int side = e % 2 == 0 ? -1 : 1;
            Occluder w = rec.Occluders[e / 2];
            double edge = side < 0 ? w.YawLeft : w.YawRight;
            pitch = rng.Range(-cur.Pitch, cur.Pitch);
            // Far enough in that nothing shows, and out by as much, so that all of it does.
            double gap = Hit.Reach(shape, edge, pitch, radius, side) + PeekMargin;
            yaw = edge - side * gap;
            way = side * 2 * gap;
            slide = Mover.PeekSlide;
            if (holdSide != 0 && rng.Next() < 0.5) { way = side * (gap + rng.Range(5, 8)); slide = 2 * Mover.PeekSlide; }     // a wide swing
        }

        /// <summary>
        /// The next peek of the mix. total: seconds until it is back where it started. shows: seconds until the first part is
        /// past the edge. The shoulders reach further than any head, and at a steady speed, so that moment is exact.
        /// </summary>
        void PickSwing(double radius, out double yaw, out double pitch, out double way, out double slide, out double total, out double shows)
        {
            int k = mix[tally.Rounds], kind = cur.Flash || cur.Smoke ? k / 2 % 2 : 5 * k < 2 * mix.Length ? 0 : 5 * k < 4 * mix.Length ? 1 : 2;
            int side = (k % 2 == 0) == swap ? 1 : -1;               // the way it steps: right from the left wall
            int from = side > 0 ? 0 : rec.Occluders.Count - 1;      // the same cloud for both sides
            double edge = side > 0 ? rec.Occluders[from].YawRight : rec.Occluders[from].YawLeft;
            double other = cur.Smoke ? edge + side * 90 : side > 0 ? rec.Occluders[1].YawLeft : rec.Occluders[0].YawRight;
            pitch = rng.Range(-cur.Pitch, cur.Pitch);
            double reach = Hit.BodyReach(pitch, radius), gap = reach + PeekMargin, far = rng.Range(4.5, 7);
            // The first visible point on a round cloud may be a head, shoulder or foot.
            if (cur.Smoke) edge = SmokeCover.Opening(rec.Occluders[from], side, pitch, radius, shape) + side * reach;
            total = cur.Life;
            way = 2 * gap;
            double speed = 17;
            if (kind == 1) { way = Math.Max(way, Math.Min(gap + far, Math.Abs(other - edge) + PeekMargin)); speed = 22; }
            if (kind == 2) { way = gap + 0.3 * reach; speed = 7; total = ShoulderLife * cur.Life; }
            yaw = edge - side * gap;
            slide = Math.Min(way / speed, 0.45 * total);
            shows = PeekMargin / way * slide;
            way *= side;
        }

        /// <summary>
        /// All enemies of the next fight at once, each behind another wall. In half of the fights they come one by one, in the
        /// others two of them together.
        /// </summary>
        void SpawnFight(double t)
        {
            int pairs = mix[tally.Rounds / cur.Fight] % 4;
            for (int i = places.Length - 1; i > 0; i--) { int k = rng.Int(i + 1), x = places[i]; places[i] = places[k]; places[k] = x; }
            fightLost = false;
            double go = t + rng.Range(0.1, 0.4), radius = Math.Min(cur.Radius * SizeNow, MaxFight);
            for (int i = 0; i < cur.Fight; i++)
            {
                Slot s = slots[i];
                bool together = (pairs == 2 && i == 1) || (pairs == 3 && i == 2);
                if (i > 0) go += together ? rng.Range(0.03, 0.12) : rng.Range(0.6, 1.0) / SpeedNow;
                Occluder w = rec.Occluders[places[i]];
                int side = rng.Next() < 0.5 ? -1 : 1;
                double pitch = rng.Range(-cur.Pitch, cur.Pitch), gap = Hit.BodyReach(pitch, radius) + PeekMargin, way = 2 * gap, slide = way / 17;
                double yaw = (side > 0 ? w.YawRight : w.YawLeft) - side * gap;
                s.Speed = SpeedNow * rng.Range(0.88, 1.12);
                s.M.Start(cur, 0, yaw, pitch);
                s.M.StepOut(side * way, slide, 0);
                s.T = Place(t, yaw, pitch, radius);
                s.T.Points[0] = new TargetPoint(Quant(go), (float)yaw, (float)pitch);
                s.T.Body = true;
                s.T.VisibleT = s.T.GoT = Quant(go + PeekMargin / way * slide / s.Speed);
                s.DieAt = holdFire ? Quant(s.T.VisibleT + cur.Life / s.Speed) : Never;
                s.FireAt = holdFire ? Never : Quant(s.T.VisibleT + cur.Fire / s.Speed);
                s.RespawnAt = Never;
                s.Fired = false;
            }
            seenOne = true;
            missesHere = 0;
        }

        /// <summary>
        /// All targets of the next sequence at once, in the order in which they light up. Every one stands in another cell of
        /// a loose grid, so none is near another and the places are new each time.
        /// </summary>
        void SpawnSequence(double t)
        {
            int first, n = cur.Order[Memory.Of(cur, tally.Rounds, out first)];
            double radius = Math.Min(cur.Radius * SizeNow, 2.3);
            for (int i = cells.Length - 1; i > 0; i--) { int k = rng.Int(i + 1), x = cells[i]; cells[i] = cells[k]; cells[k] = x; }
            seqStart = t;
            seqGo = Quant(t + Memory.Go(n) / SpeedNow);
            for (int i = 0; i < n; i++)
            {
                Slot s = slots[i];
                double yaw = (cells[i] % 4 - 1.5) * cur.Yaw / 2 + rng.Range(-2.8, 2.8), pitch = (cells[i] / 4 - 0.5) * cur.Pitch + rng.Range(-2.2, 2.2);
                s.T = Place(t, yaw, pitch, radius);
                s.T.GoT = i == 0 ? seqGo : duration;        // the others when it is their turn
                s.DieAt = i == 0 ? Quant(seqGo + cur.Life / SpeedNow) : Never;
                s.RespawnAt = Never;
                s.Fired = false;
            }
            next = 0;
            seenOne = true;
            missesHere = 0;
        }

        void Bullet(double t)
        {
            int i = fired++;
            TargetTrack k = slots[0].T;
            TargetPoint mid = k.Points[0];
            ClickEvent c = new ClickEvent();
            c.T = t; c.TargetId = k.Id;
            cur.Spray.Land(i, aimYaw, aimPitch, out c.Yaw, out c.Pitch);
            c.Hit = Hit.Contains(k.Shape, mid.Yaw, mid.Pitch, k.RadiusDeg, c.Yaw, c.Pitch);
            rec.Clicks.Add(c);
            marks[i].T = c.T; marks[i].Yaw = c.Yaw; marks[i].Pitch = c.Pitch; marks[i].Hit = c.Hit;
            firedAll++;
            if (c.Hit) { hitAll++; kills++; tally.Hit(0, false); } else { misses++; tally.Skip(1); }
            // Counted from the first one, so that rounding never adds up
            bulletAt = Quant(fireStart + fired * cur.Spray.Gap / SpeedNow);
            if (fired == marks.Length) EndSpray(t);
        }

        void EndSpray(double t)
        {
            firing = false;
            bulletAt = Never;
            tally.Skip(marks.Length - fired);
            sprayed = slots[0].T;
            Remove(slots[0], t, false);
            Next(slots[0], t);
        }

        public void OnRelease(double t)
        {
            if (!firing || Closed(t)) return;
            t = Quant(Math.Max(t, now));
            MoveTo(t);
            if (firing) EndSpray(t);
        }

        public void OnKeys(double t, int keys) { }
        public void GetWalk(out LiveWalk walk) { walk = new LiveWalk(); }

        public int BulletsFired { get { return firedAll; } }
        public int BulletsHit { get { return hitAll; } }
        public bool LastHitHead { get { return rec.Clicks.Count > 0 && rec.Clicks[rec.Clicks.Count - 1].Head; } }
        public int GetMarks(BulletMark[] buffer)
        {
            if (buffer == null || marks.Length == 0) return 0;
            int n = Math.Min(fired, buffer.Length);
            for (int i = 0; i < n; i++) buffer[i] = marks[i];
            return n;
        }

        /// <summary>Only the next one of the order counts. Another one ends the sequence, a shot beside all of them does not.</summary>
        bool ClickSequence(double t, float yaw, float pitch)
        {
            Slot s = slots[next];
            bool open = s.T != null && t >= seqGo, wrong = false;
            ClickEvent c = new ClickEvent();
            c.T = t; c.Yaw = yaw; c.Pitch = pitch;
            c.TargetId = open ? s.T.Id : -1;
            for (int i = next; open && i < slotCount; i++)
            {
                TargetTrack k = slots[i].T;
                if (k == null || !Hit.Contains(k.Shape, k.Points[0].Yaw, k.Points[0].Pitch, k.RadiusDeg, yaw, pitch)) continue;
                if (i == next) c.Hit = true; else wrong = true;
            }
            rec.Clicks.Add(c);
            if (!c.Hit)
            {
                misses++;
                if (open) missesHere++;
                if (wrong) Lose(s, t, true);
                return false;
            }
            kills++;
            tally.Hit(t - Scoring.Start(s.T), false);
            missesHere = 0;
            Remove(s, t, true);
            if (++next < slotCount && slots[next].T != null)
            {
                slots[next].T.GoT = t;
                slots[next].DieAt = Quant(t + cur.Life / SpeedNow);
            }
            else { next = 0; Next(slots[0], t); }
            return true;
        }

        TargetTrack Place(double t, double yaw, double pitch, double radius)
        {
            TargetTrack n;
            if (cur.Info.IsTracking && trackPoolNext < trackPool.Length) n = trackPool[trackPoolNext++];
            else n = poolNext < pool.Length ? pool[poolNext++] : NewTrack(1);
            n.Id = rec.Targets.Count;
            n.SpawnT = t;
            n.GoT = t;
            n.VisibleT = t;
            n.EndT = duration;
            n.RadiusDeg = (float)Math.Min(30, radius);
            n.Shape = shape;
            n.Points.Add(new TargetPoint(t, (float)yaw, (float)pitch));
            rec.Targets.Add(n);
            return n;
        }

        void Spawn(Slot s, double t)
        {
            if (cur.Fight > 0) { SpawnFight(t); return; }
            if (cur.Order != null) { SpawnSequence(t); return; }
            double yaw = 0, pitch = 0, radius = cur.Radius * SizeNow;
            double way = 0, slide = 0, far = 0.5, total = 0, shows = 0;
            if (cur.RadiusFar > 0) { far = Part(mix[tally.Rounds] * 7 % mix.Length); radius /= 1 - far + far * cur.Radius / cur.RadiusFar; }
            if (cur.Layout == Layout.Peek)
            {
                radius = Math.Min(radius, MaxPeek);
                if (cur.Figure) PickSwing(radius, out yaw, out pitch, out way, out slide, out total, out shows);
                else PickPeek(radius, out yaw, out pitch, out way, out slide);
            }
            else if (cur.Behind)
            {
                // Beside (50 degrees) to straight behind (180), the same angles in every run, the sides in turn over the mix
                int k = mix[tally.Rounds];
                yaw = aimYaw + ((k % 2 == 0) == swap ? 1 : -1) * (50 + 130 * Part(k));
                pitch = rng.Range(-cur.Pitch, cur.Pitch);
                radius = Math.Min(radius, MaxPeek);
            }
            else if (cur.Layout == Layout.Here) { yaw = aimYaw; pitch = aimPitch; }
            else if (cur.Layout == Layout.Level) PickLevel(radius, out yaw, out pitch);
            else if (cur.Layout == Layout.Corners) PickCorner(t, radius, out yaw, out pitch);
            else if (cur.Layout == Layout.Grid) PickCell(out yaw, out pitch);
            else if (cur.Motion != Motion.Cross && cur.Motion != Motion.Arc) PickSpot(t, radius, out yaw, out pitch);
            s.Speed = SpeedNow;
            double life = cur.Life;
            if (cur.LifeMin > 0) life = cur.LifeMin * Math.Pow(cur.Life / cur.LifeMin, Part(mix[tally.Rounds])) * (1 + (FarLife - 1) * (2 * far - 1));
            if (cur.Moves)
            {
                s.M.Start(cur, rng.Int(int.MaxValue), yaw, pitch);
                if (way != 0) s.M.StepOut(way, slide);
                yaw = s.M.X; pitch = s.M.Y;
                if (s.M.OwnLife > 0) life = s.M.OwnLife;
            }
            if (life == 0 && adaptive && cur.Count == 1) life = AdaptLife;
            s.T = Place(t, yaw, pitch, radius);
            if (way != 0) s.T.VisibleT = Quant(t + PeekMargin / Math.Abs(way) * slide / s.Speed);
            if (cur.SignalMax > 0) { s.T.Kind = TargetState.Go; s.T.GoT = Quant(t + rng.Range(cur.SignalMin, cur.SignalMax)); }
            if (cur.Behind) s.T.Body = true;
            else if (cur.Figure)
            {
                // Nothing moves during the wait, so the path starts with the first step.
                double go = cur.Flash ? ThrowFlash(s.T, t) : s.T.GoT;
                s.Speed *= rng.Range(0.88, 1.12);
                s.M.StepOut(way, slide, total);
                s.T.Points[0] = new TargetPoint(go, (float)yaw, (float)pitch);
                s.T.Body = true;
                s.T.Kind = TargetState.Normal;
                s.T.VisibleT = s.T.GoT = Quant(go + shows / s.Speed);
                // Save the last smoke sample just inside the tangent so rounding its time and yaw cannot leave a sliver exposed.
                life = total - 2 * shows + (cur.Smoke ? 0.0005 : 0);
                if (cur.Flash && !cur.FlashRush && Nobody(mix[tally.Rounds]))
                {
                    // It stays behind the wall, and any shot was at nobody.
                    s.T.VisibleT = s.T.GoT = Quant(go + rng.Range(1.2, 1.8));
                    s.T.Points[0] = new TargetPoint(s.T.GoT, (float)yaw, (float)pitch);
                    s.T.Kind = TargetState.Leave;
                    life = 0;
                }
            }
            if (leave != null)
            {
                s.T.Kind = leave[tally.Rounds] ? TargetState.Leave : TargetState.Go;
                if (s.T.Kind == TargetState.Leave) s.T.Shape = shape == TargetShape.Ball ? TargetShape.Square : TargetShape.Ball;
            }
            s.DieAt = life > 0 ? Quant(s.T.GoT + life / s.Speed) : cur.Flash ? s.T.GoT : Never;
            if (cur.Duel > 0) s.DieAt = Quant(s.T.VisibleT + Math.Max(cur.DuelMin, cur.Duel * Math.Pow(0.93, tally.Streak)) / s.Speed);
            if (cur.Fire > 0 && !holdFire && s.T.Kind != TargetState.Leave) s.FireAt = Quant(s.T.VisibleT + cur.Fire / s.Speed);
            s.RespawnAt = Never;
            s.Fired = false;
            seenOne = true;
            missesHere = 0;
            fired = 0;
            sprayed = null;
        }

        /// <summary>Of the 16 rounds of the mix: two without a flash, two without an enemy, and two flashes behind the wall.</summary>
        static bool Nobody(int k) { return k == 12 || k == 13; }
        static bool NoFlash(int k) { return k == 14 || k == 15; }

        // Indexed by the shuffled round, so every set includes all eight models
        // without consuming any random numbers used for timing or placement.
        static readonly FlashModel[] FlashModels = {
            FlashModel.Flare, FlashModel.Ember, FlashModel.Kite,
            FlashModel.Shadow, FlashModel.Capsule, FlashModel.Jelly,
            FlashModel.Iris, FlashModel.Shard, FlashModel.Capsule,
            FlashModel.Kite, FlashModel.Ember, FlashModel.Kite,
            FlashModel.Flare, FlashModel.Shard
        };

        /// <summary>The flash of this round, if it has one. Returns when the enemy starts to move.</summary>
        double ThrowFlash(TargetTrack t, double now)
        {
            int k = mix[tally.Rounds];
            if (!cur.FlashRush && NoFlash(k)) return Quant(now + rng.Range(1.6, 3.6));
            FlashTrack f = flashPool[tally.Rounds];
            f.TargetId = t.Id;
            bool behind = !cur.FlashRush && (k == 4 || k == 9);
            f.Kind = behind ? FlashKind.High : (FlashKind)(k % 3);
            double wind = Flash.WindUp(f.Kind, k == 2 || k == 8 || k == 9, SpeedNow), start = now + rng.Range(cur.SignalMin, cur.SignalMax);
            if (lastPop >= 0) start = Math.Max(start, lastPop + Flash.Apart - wind + 0.001);
            f.SpawnT = Quant(start); f.PopT = Quant(start + wind);
            Flash.Fly(f, rng, rec.Occluders, rng.Next() < 0.5 ? -1 : 1, behind);
            flash = f;
            flashModel = cur.FlashRush ? (FlashModel)(k % 8) : FlashModels[k];
            popAt = f.PopT;
            rec.Flashes.Add(f);
            return Quant(popAt + (cur.FlashRush ? rng.Range(0.15, 0.4) : rng.Range(0.35, 0.95)));
        }

        void Pop()
        {
            float x, y;
            flash.PositionAt(popAt, out x, out y);
            flash.AngleDeg = (float)Geo.Dist(aimYaw, aimPitch, x, y);
            popYaw = x;
            poppedBehind = Hit.Covered(rec.Occluders, x, y);
            flash.BlindS = (float)Flash.BlindSeconds(flash.AngleDeg, poppedBehind, flash.Kind);
            lastPop = popAt;
            poppedModel = flashModel;
            lastBlind = flash.BlindS;
            popAt = Never;
            pops++;
        }

        /// <summary>To the left or right of the last target, at head height.</summary>
        void PickLevel(double radius, out double yaw, out double pitch)
        {
            double min = Math.Max(cur.MinDist, 2 * radius), way = rng.Range(min, Math.Max(cur.MaxDist, 1.5 * min));
            if (rng.Next() < 0.5) way = -way;
            if (Math.Abs(fromYaw + way) > cur.Yaw) way = -way;
            yaw = fromYaw + way;
            if (Math.Abs(yaw) > cur.Yaw) yaw = fromYaw > 0 ? rng.Range(-cur.Yaw, fromYaw - min) : rng.Range(fromYaw + min, cur.Yaw);
            pitch = rng.Range(-cur.Pitch, cur.Pitch);
        }

        /// <summary>One target in every corner. Returns the one that will light up, never the last corner again.</summary>
        void PickCorner(double t, double radius, out double yaw, out double pitch)
        {
            int n = cur.Choices, lit = corner < 0 ? rng.Int(n) : (corner + 1 + rng.Int(n - 1)) % n, free = 1;
            corner = lit;
            yaw = pitch = 0;
            for (int i = 0; i < n; i++)
            {
                double x = (i % 2 == 0 ? -1 : 1) * rng.Range(cur.Yaw - 4, cur.Yaw), y = (i < 2 ? -1 : 1) * rng.Range(cur.Pitch - 2, cur.Pitch);
                if (i == lit) { yaw = x; pitch = y; continue; }
                Slot s = slots[free++];
                s.T = Place(t, x, y, radius);
                s.T.Kind = TargetState.Waiting;
                s.DieAt = s.RespawnAt = Never;
            }
        }

        /// <summary>0..1 for the k-th of the mix. Seven shares no factor with 30, so sizes and lives are paired evenly.</summary>
        double Part(int k) { return k / (mix.Length - 1.0); }

        void PickCell(out double yaw, out double pitch)
        {
            int cells = cur.Cols * cur.Rows, cell = rng.Int(cells);
            while (true)
            {
                yaw = (cell % cur.Cols - (cur.Cols - 1) / 2.0) * cur.CellX;
                pitch = (cell / cur.Cols - (cur.Rows - 1) / 2.0) * cur.CellY;
                bool taken = seenOne && Same(yaw, fromYaw) && Same(pitch, fromPitch);
                for (int i = 0; i < slotCount; i++)
                    if (slots[i].T != null && Same(slots[i].T.Points[0].Yaw, yaw) && Same(slots[i].T.Points[0].Pitch, pitch))
                        taken = true;
                if (!taken) return;
                cell = (cell + 1) % cells;
            }
        }

        static bool Same(double a, double b) { return Math.Abs(a - b) < 0.01; }

        void PickSpot(double t, double radius, out double yaw, out double pitch)
        {
            for (int i = 0; i < slotCount; i++) Extend(slots[i], t);
            // Never so close that a large target already sits under the aim.
            double min = Math.Max(cur.MinDist, 2 * radius), max = Math.Max(cur.MaxDist, 1.5 * min);
            if (cur == Drills.Mix)
            {
                // Every three targets hold one small, one medium and one wide flick, so each round has enough of all.
                if (bandAt == 0) for (int i = 2; i > 0; i--) { int k = rng.Int(i + 1), b = bands[i]; bands[i] = bands[k]; bands[k] = b; }
                int band = bands[bandAt];
                bandAt = (bandAt + 1) % 3;
                min = band == 0 ? 3 : band == 1 ? SensScore.SmallDeg : SensScore.WideDeg;
                max = band == 0 ? SensScore.SmallDeg : band == 1 ? SensScore.WideDeg : cur.MaxDist;
            }
            for (int tries = 0; tries < 400; tries++)
            {
                double d = rng.Range(min, max), ang = rng.Range(0, 2 * Math.PI);
                if (cur.Layout == Layout.Upright) ang = (ang < Math.PI ? 0.5 : 1.5) * Math.PI + rng.Range(-0.45, 0.45);
                yaw = fromYaw + d * Math.Cos(ang) / Geo.Cos(fromPitch);
                pitch = fromPitch + d * Math.Sin(ang);
                if (Math.Abs(yaw) > cur.Yaw || Math.Abs(pitch) > cur.Pitch) continue;
                double real = Geo.Dist(fromYaw, fromPitch, yaw, pitch);
                if (real < min || real > max) continue;
                bool close = false;
                for (int i = 0; i < slotCount && !close; i++)
                {
                    if (slots[i].T == null) continue;
                    float x, y;
                    slots[i].T.PositionAt(t, out x, out y);
                    close = Geo.Dist(yaw, pitch, x, y) < 4 * cur.Radius;
                }
                if (!close) return;
            }
            // Rare: step back towards the middle.
            yaw = fromYaw > 0 ? Math.Max(-cur.Yaw, fromYaw - min) : Math.Min(cur.Yaw, fromYaw + min);
            pitch = 0;
        }

        void Remove(Slot s, double t, bool killed)
        {
            float y, p;
            s.T.PositionAt(t, out y, out p);
            fromYaw = y; fromPitch = p;
            s.T.EndT = t;
            s.T.Killed = killed;
            s.T = null;
            s.DieAt = s.FireAt = Never;
            if (popAt != Never) { flash.PopT = 0; popAt = Never; }      // the round is over, the orb is gone
            for (int i = 1; i < cur.Choices; i++)
                if (slots[i].T != null) { slots[i].T.EndT = t; slots[i].T = null; }
        }

        /// <summary>A round is over without a hit; shot = because of a click.</summary>
        void Lose(Slot s, double t, bool shot)
        {
            if (cur.Spray != null) { EndSpray(t); return; }
            TargetTrack k = s.T;
            Remove(s, t, false);
            if (cur.Fight > 0)
            {
                // The one who shot is counted last, so that its lateness is what the player reads.
                for (int i = 0; i < slotCount && fightLost; i++)
                {
                    TargetTrack o = slots[i].T;
                    if (o == null) continue;
                    Remove(slots[i], t, false);
                    tally.Lost(o, false, slots[i].Fired, true);
                }
                tally.Lost(k, shot, s.Fired, fightLost);
            }
            else if (cur.Order != null)
            {
                for (int i = next + 1; i < slotCount; i++)
                {
                    TargetTrack o = slots[i].T;
                    if (o == null) continue;
                    Remove(slots[i], t, false);
                    o.GoT = t;                  // its turn never came
                    tally.Lost(o, false, false, true);
                }
                tally.Lost(k, shot, missesHere > 0);        // last, so that this is what the player reads
                next = 0;
                s = slots[0];
            }
            else if (tally != null) tally.Lost(k, shot, missesHere > 0);
            Next(s, t);
        }

        /// <summary>The enemy hits the player: the round is lost, whatever happens in it from now on.</summary>
        void Fire(Slot s, double t)
        {
            s.T.ShotT = shotAt = t;
            s.FireAt = Never;
            if (cur.Fight > 0) { fightLost = true; for (int i = 0; i < slotCount; i++) slots[i].FireAt = Never; }
            s.DieAt = Math.Min(s.DieAt, Quant(t + AfterShot));
        }

        void Next(Slot s, double t)
        {
            for (int i = 0; i < cur.Fight; i++) if (slots[i].T != null) return;      // the fight goes on
            if (tally != null && Scenarios.Ended(main.Info, tally.Rounds, tally.Hits)) { over = true; return; }
            if (cur.GapMax > 0) s.RespawnAt = Quant(t + rng.Range(cur.GapMin, cur.GapMax)); else Spawn(s, t);
        }

        /// <summary>Moves a clickable target far enough that its position at t is known.</summary>
        void Extend(Slot s, double t)
        {
            if (s.T == null || !cur.Moves) return;
            List<TargetPoint> p = s.T.Points;
            while (p[p.Count - 1].T < t)
            {
                s.M.Step(Scoring.Step * s.Speed);
                p.Add(new TargetPoint(Quant(p[0].T + p.Count * Scoring.Step), (float)s.M.X, (float)s.M.Y));
            }
        }

        // ---- time ----

        void EnterPhase(int i)
        {
            phase = i;
            cur = phaseDrill[i];
            double t = phaseStart[i];
            slotCount = cur.Info.IsTracking ? 0 : cur.Order != null ? Memory.Most : Math.Max(cur.Fight, Math.Max(cur.Count, cur.Choices));
            for (int k = 0; k < slots.Length; k++) { slots[k].T = null; slots[k].DieAt = slots[k].RespawnAt = Never; }
            track = null;
            if (cur.Info.IsTracking)
            {
                double x = 0, y = 0;
                if (main == Drills.Mix) { x = rng.Range(-10, 10); y = rng.Range(-4, 4); }
                else if (main.Parts != null)
                {
                    // Near the aim, so that hardly any of the short time is spent on getting there
                    x = Math.Max(-8, Math.Min(8, aimYaw)); y = Math.Max(-4, Math.Min(4, aimPitch));
                    if (cur.Pitch == 0) y = 0;
                }
                trackMover.Start(cur, rng.Int(int.MaxValue), x, y);
                trackOrigin = t;
                trackSteps = 0;
                NewTrackPart(t);
                return;
            }
            for (int k = 0; k < cur.Count && k < slotCount; k++) Next(slots[k], t);
        }

        void NewTrackPart(double t)
        {
            track = Place(t, trackMover.X, trackMover.Y, cur.Radius * SizeNow);
            trackIdx = 0;
        }

        void LeavePhase(double t)
        {
            if (track != null)
            {
                float y, p;
                track.PositionAt(t, out y, out p);
                fromYaw = y; fromPitch = p;
                track.EndT = t;
                track = null;
            }
            for (int k = 0; k < slotCount; k++)
                if (slots[k].T != null) { Extend(slots[k], t); if (cur.Order != null) slots[k].T.GoT = Math.Min(slots[k].T.GoT, t); Remove(slots[k], t, false); }
        }

        /// <summary>
        /// Judges every step before t with the aim as it was then, and keeps the path one step ahead so the position at t
        /// is known.
        /// </summary>
        void JudgeUntil(double t)
        {
            if (track == null) return;
            while (track.Points[trackIdx].T < t)
            {
                TargetPoint p = track.Points[trackIdx];
                if (adaptive && p.T - track.SpawnT >= AdaptSegment - 1e-6)
                {
                    track.EndT = p.T;
                    NewTrackPart(p.T);      // same place, new size
                    continue;
                }
                bool hot = (scoped || !cur.Info.IsScoped)
                    && Hit.Contains(shape, p.Yaw, p.Pitch, track.RadiusDeg, aimYaw, aimPitch);
                if (hot) hotSteps++;
                Learn((hot ? 1 : -4) * Scoring.Step * 0.8);     // balances at 80 % on target
                if (trackIdx + 1 >= track.Points.Count) MoveTrack();
                trackIdx++;
            }
        }

        void MoveTrack()
        {
            trackMover.Step(Scoring.Step * SpeedNow);
            trackSteps++;
            track.Points.Add(new TargetPoint(Quant(trackOrigin + trackSteps * Scoring.Step), (float)trackMover.X, (float)trackMover.Y));
        }

        void MoveTo(double t)
        {
            if (t > duration) t = duration;
            while (true)
            {
                double at = Never;
                Slot who = null;
                if (phase + 1 < phaseStart.Length) at = phaseStart[phase + 1];
                for (int i = 0; i < slotCount; i++)
                {
                    double e = Math.Min(slots[i].FireAt, Math.Min(slots[i].DieAt, slots[i].RespawnAt));
                    if (e < at) { at = e; who = slots[i]; }
                }
                bool pop = popAt < at;
                if (pop) at = popAt;
                bool bullet = bulletAt < at;
                if (bullet) at = bulletAt;
                if (at > t || at >= duration) break;
                JudgeUntil(at);
                if (bullet)
                {
                    Bullet(at);
                    if (over) { now = at; return; }
                }
                else if (pop) Pop();
                else if (who == null)
                {
                    LeavePhase(at);
                    EnterPhase(phase + 1);
                }
                else if (who.T == null) Spawn(who, at);
                else if (who.FireAt < who.DieAt) Fire(who, at);
                else
                {
                    Extend(who, at);
                    if (who.T.Kind != TargetState.Leave) Learn(-4);
                    Lose(who, at, false);
                    if (over) { now = at; return; }
                }
            }
            JudgeUntil(t);
            for (int i = 0; i < slotCount; i++) Extend(slots[i], t);
            if (t > now) now = t;
        }

        // ---- interface ----

        public ScenarioInfo Info { get { return main.Info; } }
        public ScenarioInfo Current { get { return cur.Info; } }
        public double Duration { get { return duration; } }
        public int RoundsDone { get { return tally == null ? 0 : tally.Rounds; } }
        public TryEnd LastEnd { get { return tally == null ? TryEnd.Hit : tally.End; } }
        public double LastLateMs { get { return tally == null ? 0 : 1000 * tally.LastLate; } }
        public double ShotAt { get { return shotAt; } }
        public double LastMs { get { return tally == null ? 0 : 1000 * tally.Last; } }
        public bool Finished { get { return finished || over || now >= duration; } }
        public double LiveScore { get { return tally != null ? tally.Score(misses, !Finished) : Scoring.Score(kills, misses, hotSteps); } }
        public double Difficulty { get { return difficulty; } }

        public int GetTargets(LiveTarget[] buffer)
        {
            if (buffer == null || Finished) return 0;
            int n = 0;
            if (track != null && buffer.Length > 0)
            {
                Fill(ref buffer[n++], track);
                buffer[0].Hot = (scoped || !cur.Info.IsScoped)
                    && Hit.Contains(shape, buffer[0].Yaw, buffer[0].Pitch, track.RadiusDeg, aimYaw, aimPitch);
            }
            for (int i = 0; i < slotCount && n < buffer.Length; i++)
            {
                if (slots[i].T == null) continue;
                Fill(ref buffer[n], slots[i].T);
                if (cur.Order != null)
                {
                    // All look alike, or the next one would give itself away.
                    buffer[n].State = now < seqGo ? TargetState.Waiting : TargetState.Normal;
                    buffer[n].Hot = Memory.Lit(i, (now - seqStart) * SpeedNow);
                }
                n++;
            }
            if (sprayed != null && n < buffer.Length) { Fill(ref buffer[n], sprayed); buffer[n++].State = TargetState.Waiting; }
            return n;
        }

        public int GetOccluders(Occluder[] buffer)
        {
            if (buffer == null) return 0;
            int n = Math.Min(buffer.Length, rec.Occluders.Count);
            for (int i = 0; i < n; i++) buffer[i] = rec.Occluders[i];
            return n;
        }

        public void GetFlash(out LiveFlash f)
        {
            f = new LiveFlash();
            if (flash == null) return;
            f.Pops = pops;
            f.PoppedModel = poppedModel;
            f.PoppedBehind = poppedBehind;
            f.PopYaw = popYaw;
            f.BlindSeconds = (float)lastBlind;
            if (popAt != Never && now >= flash.SpawnT)
            {
                f.Flying = true;
                f.Model = flashModel;
                f.Fuse = (float)((now - flash.SpawnT) / (popAt - flash.SpawnT));
                flash.PositionAt(now, out f.Yaw, out f.Pitch);
                f.Hidden = Hit.Covered(rec.Occluders, f.Yaw, f.Pitch);
                f.UntilPop = popAt - now;
                double trail = Math.Min(flash.Kind == FlashKind.Curve ? 0.39 : 0.24, now - flash.SpawnT);
                flash.PositionAt(now - trail * 0.5, out f.MidYaw, out f.MidPitch);
                flash.PositionAt(now - trail, out f.TrailYaw, out f.TrailPitch);
            }
            f.Cover = lastPop < 0 ? 0 : Flash.Cover(lastBlind, now - lastPop);
        }

        void Fill(ref LiveTarget v, TargetTrack t)
        {
            t.PositionAt(now, out v.Yaw, out v.Pitch);
            v.Id = t.Id;
            v.RadiusDeg = t.RadiusDeg;
            v.Shape = t.Shape;
            v.Body = t.Body;
            v.State = t.StateAt(now);
            v.Hot = false;
        }

        bool Closed(double t) { return Finished || t >= duration || double.IsNaN(t); }

        /// <summary>
        /// Reports from before the start only move the aim. A report stamped earlier than the last Advance counts as
        /// arriving at that moment.
        /// </summary>
        public void OnMouse(double t, float yaw, float pitch)
        {
            if (Closed(t)) return;
            if (t < 0) { aimYaw = yaw; aimPitch = pitch; return; }
            t = Quant(Math.Max(t, now));
            MoveTo(t);
            if (over) return;
            if (rec.Samples.Count == 0) rec.Samples.Add(new AimSample(0, aimYaw, aimPitch));
            aimYaw = yaw;
            aimPitch = pitch;
            rec.Samples.Add(new AimSample(t, yaw, pitch));
        }

        public void OnScope(double t, bool on)
        {
            if (Closed(t) || on == scoped || rec.OpticId == null) return;
            t = Quant(Math.Max(t, now));
            MoveTo(t);
            if (over) return;
            scoped = on;
            if (on) scopedSince = t;
            ScopeEvent e = new ScopeEvent();
            e.T = t; e.On = on;
            rec.Scope.Add(e);
        }

        public bool OnClick(double t, float yaw, float pitch)
        {
            if (Closed(t) || t < 0) return false;
            if (yaw != aimYaw || pitch != aimPitch) OnMouse(t, yaw, pitch);
            t = Quant(Math.Max(t, now));
            MoveTo(t);
            if (track != null || over) return false;    // tracking needs no clicks
            if (cur.Order != null) return ClickSequence(t, yaw, pitch);
            if (cur.Spray != null)
            {
                if (firing || slots[0].T == null) return false;     // nothing there to shoot at: the magazine stays full
                firing = true;
                fireStart = t;
                slots[0].DieAt = Never;
                Bullet(t);
                return hitAll > 0 && marks[0].Hit;
            }
            Slot best = null;
            bool bestIn = false, onHead = false;
            double bestDist = double.MaxValue;
            for (int i = 0; i < slotCount; i++)
            {
                TargetTrack k = slots[i].T;
                if (k == null) continue;
                float ky, kp;
                k.PositionAt(t, out ky, out kp);
                double d = Geo.Dist(yaw, pitch, ky, kp);
                bool head = Hit.Contains(k.Shape, ky, kp, k.RadiusDeg, yaw, pitch);
                bool inside = head || (k.Body && Hit.OnBody(ky, kp, k.RadiusDeg, yaw, pitch));
                if (best != null && (bestIn == inside ? d >= bestDist : bestIn)) continue;
                best = slots[i]; bestIn = inside; bestDist = d; onHead = head && k.Body;
            }
            // In a round with a signal, a click before it answers nothing, whatever it was aimed at.
            Slot lead = slots[0];
            bool early = cur.Fight == 0 && lead.T != null && Scoring.Early(lead.T, t);
            if (lead.T != null && (early || cur.AnyClick)) { best = lead; bestIn = true; }
            TargetState state = best == null ? TargetState.Normal : best.T.StateAt(t);
            bool right = !early && (state == TargetState.Normal || state == TargetState.Go);
            bool armed = !cur.Info.IsScoped || (scoped && (!cur.FreshScope || best == null || scopedSince >= best.T.SpawnT));
            ClickEvent c = new ClickEvent();
            c.T = t; c.Yaw = yaw; c.Pitch = pitch;
            c.TargetId = best != null ? best.T.Id : -1;
            bool on = bestIn && armed && right && !Hit.Covered(rec.Occluders, yaw, pitch);
            c.Late = cur.Fight > 0 ? best != null && fightLost : best != null && best.T.ShotT > 0;
            c.Hit = on && !c.Late;
            c.Head = c.Hit && onHead;
            rec.Clicks.Add(c);
            if (c.Late)
            {
                if (on && best.T.ShotT > 0) { Learn(-4); Lose(best, t, true); }
                return false;
            }
            if (!c.Hit)
            {
                misses++; missesHere++;
                if (best != null) best.Fired = true;
                if (early || (bestIn && state == TargetState.Leave)) Lose(best, t, true);
                else if (cur.OneShot && best != null) { Learn(-4); Lose(best, t, true); }
                return false;
            }
            kills++;
            if (tally != null) tally.Hit(t - Scoring.Start(best.T), onHead);
            Learn(missesHere == 0 && !(cur.HeadOnly && !onHead) ? 1 : -4);
            missesHere = 0;
            Remove(best, t, true);
            Next(best, t);
            return true;
        }

        public void Advance(double t)
        {
            if (finished || over || double.IsNaN(t) || t <= now) return;
            MoveTo(t >= duration ? duration : Quant(t));
        }

        /// <summary>Ends the run. Stopped early, the record's Duration is the time actually played.</summary>
        public RunRecord Finish()
        {
            if (finished) return rec;
            finished = true;
            rec.Duration = now;
            rec.EndDifficulty = difficulty;
            rec.Rounds = RoundsDone;
            if (rec.Samples.Count == 0) rec.Samples.Add(new AimSample(0, aimYaw, aimPitch));
            LeavePhase(now);
            return rec;
        }
    }
}
