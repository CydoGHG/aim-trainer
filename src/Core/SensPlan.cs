// Which rounds a sensitivity test is made of, and what is left of one that was stopped.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    public class SensRound
    {
        public double Cm360;
        public double Seconds;
        public int Seed;
        public string ScenarioId;
    }

    public enum SensKind { None, Quick, Full, Refine }

    /// <summary>
    /// A test is made of parts, and every part is complete in itself: each value twice, the second half mirroring the first, and
    /// every scenario in every round. The quick test is one part. The full test is three, and its first part is a quick test, so
    /// one can become the other. Everything follows from the seed in the runs, so a test can be continued at any time.
    /// </summary>
    public class SensTestPlan
    {
        public const double RoundSeconds = 33, RefineSeconds = 24;
        public const int PartRounds = 10, Parts = 3;
        const int IdBits = 22, RoundBits = 6, KindAt = IdBits + RoundBits, AgainBit = 30;
        static readonly double[] Steps = { 0.70, 0.84, 1.00, 1.19, 1.41 };
        static readonly double[] Near = { 1 / 1.15, 1.00, 1.15 };

        /// <summary>What is still to be played, in order.</summary>
        public List<SensRound> Rounds = new List<SensRound>();
        public SensKind Kind;
        /// <summary>Rounds played before, and rounds of the whole test.</summary>
        public int Done, Total;

        /// <summary>Ten rounds of 33 s: five and a half minutes of play.</summary>
        public static SensTestPlan Quick(double currentCm360, int seed) { return Build(SensKind.Quick, SensFinder.Sane(currentCm360), NewId(seed), PartRounds, null); }

        /// <summary>Three times as much, to be played in parts.</summary>
        public static SensTestPlan Full(double currentCm360, int seed) { return Build(SensKind.Full, SensFinder.Sane(currentCm360), NewId(seed), Parts * PartRounds, null); }

        /// <summary>The middle and its neighbours 15 % away, twice each, only with some scenarios (one bit each, 0 = all).</summary>
        public static SensTestPlan Refine(double middleCm360, int seed, int scenarios)
        {
            SensTestPlan p = Build(SensKind.Refine, SensFinder.Sane(middleCm360), NewId(seed), 2 * Near.Length, null);
            int mask = scenarios & SensScenarios.Everything;
            foreach (SensRound r in p.Rounds) { r.Seconds = RefineSeconds; r.ScenarioId = SensScenarios.RoundId(mask == 0 ? SensScenarios.Everything : mask); }
            return p;
        }

        /// <summary>
        /// The rest of the last quick or full test, or null when it is finished, too old, or was followed by another test.
        /// </summary>
        public static SensTestPlan Open(IList<SensPoint> points, DateTime nowUtc) { return Rest(points, nowUtc, false); }

        /// <summary>Two more parts after a finished quick test, or null when the last test was none.</summary>
        public static SensTestPlan Extend(IList<SensPoint> points, DateTime nowUtc) { return Rest(points, nowUtc, true); }

        static SensTestPlan Rest(IList<SensPoint> points, DateTime now, bool extend)
        {
            const double KeepDays = 14;
            SensPoint last = null;
            if (points != null) foreach (SensPoint p in points) if (p != null && Kinds(p.Seed) != SensKind.None && (last == null || p.WhenUtc >= last.WhenUtc)) last = p;
            if (last == null || (now - last.WhenUtc).TotalDays > KeepDays ) return null;
            SensKind kind = Kinds(last.Seed);
            if (kind == SensKind.Refine || (extend && kind != SensKind.Quick)) return null;
            HashSet<int> done = new HashSet<int>();
            foreach (SensPoint p in points)
                if (p != null && Kinds(p.Seed) != SensKind.None && Kinds(p.Seed) != SensKind.Refine && Id(p.Seed) == Id(last.Seed)) done.Add(Round(p.Seed));
            if (extend && done.Count < PartRounds) return null;
            if (extend) kind = SensKind.Full;
            int round = Round(last.Seed);
            double middle = last.Cm360 / Step(SensKind.Full, Id(last.Seed), round);
            SensTestPlan r = Build(kind, middle, Id(last.Seed), kind == SensKind.Full ? Parts * PartRounds : PartRounds, done);
            return r.Rounds.Count == 0 ? null : r;
        }

        static SensTestPlan Build(SensKind kind, double middle, int id, int rounds, HashSet<int> done)
        {
            SensTestPlan p = new SensTestPlan();
            p.Kind = kind; p.Total = rounds;
            for (int i = 0; i < rounds; i++)
            {
                if (done != null && done.Contains(i)) { p.Done++; continue; }
                SensRound r = new SensRound();
                r.Cm360 = middle * Step(kind, id, i);
                r.Seconds = RoundSeconds;
                r.Seed = (int)kind << KindAt | id << RoundBits | i;
                r.ScenarioId = SensScenarios.RoundId(SensScenarios.Everything);
                p.Rounds.Add(r);
            }
            return p;
        }

        static double[] StepsOf(SensKind k) { return k == SensKind.Refine ? Near : Steps; }

        /// <summary>The value of a round, relative to the middle. The second half of a part mirrors the first, so getting warm or tired hits all equally.</summary>
        static double Step(SensKind kind, int id, int round)
        {
            double[] s = (double[])StepsOf(kind).Clone();
            int n = s.Length, part = round / (2 * n), k = round % (2 * n);
            Rng rng = new Rng(id * 4 + part);
            for (int i = n - 1; i > 0; i--) { int j = rng.Int(i + 1); double t = s[i]; s[i] = s[j]; s[j] = t; }
            return s[k < n ? k : 2 * n - 1 - k];
        }

        // ---- what a run's seed says ----

        static int NewId(int seed) { return new Rng(seed).Int(1 << IdBits); }
        static int Id(int seed) { return seed >> RoundBits & (1 << IdBits) - 1; }
        static int Round(int seed) { return seed & (1 << RoundBits) - 1; }
        static SensKind Kinds(int seed) { return seed < 0 ? SensKind.None : (SensKind)(seed >> KindAt & 3); }

        /// <summary>The same round with other targets, for a player who starts it again.</summary>
        public static int Again(int seed) { return Kinds(seed) == SensKind.None ? unchecked(seed + 1) : seed ^ 1 << AgainBit; }

        /// <summary>A number that only rounds of the same part of the same test share; -1 for others.</summary>
        internal static long Where(int seed)
        {
            SensKind k = Kinds(seed);
            return k == SensKind.None ? -1 : (k == SensKind.Refine ? 1L << 40 : 0) + Id(seed) * 8L + Round(seed) / (2 * StepsOf(k).Length);
        }

        /// <summary>Dice for the order of the scenarios, the same for both rounds at one value; back: this is the second.</summary>
        internal static int OrderSeed(int seed, out bool back)
        {
            back = false;
            SensKind kind = Kinds(seed);
            if (kind == SensKind.None) return seed;
            int n = StepsOf(kind).Length, round = Round(seed), k = round % (2 * n);
            back = k >= n;
            return Id(seed) * 64 + round - k + (back ? 2 * n - 1 - k : k);
        }
    }
}
