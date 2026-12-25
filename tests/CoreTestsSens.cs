// Does the finder find it? Players whose best sensitivity is known because they were built around it.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AimTrainer.Core;

public static partial class CoreTests
{
    /// <summary>
    /// Every weakness is smallest at the player's best value and grows with the square of the distance on one side only:
    /// flying past and shaking on the fast side, stopping short, slow wide flicks and lag on the slow side. So the best
    /// value is the same whatever a score is made of.
    /// </summary>
    sealed class Hand
    {
        public string Name;
        public double Over = 0.06, Under = 0.06, Slow = 1, Tremor = 0.08, Lag = 95;             // at the best value
        public double FastOver, FastShake, SlowUnder, SlowWide, SlowLag;                          // added 41 % away from it
        public Hand(string name) { Name = name; }

        /// <summary>A scenario of the test that wants another value than the rest: its id and how much slower (log).</summary>
        public Dictionary<string, double> Own = new Dictionary<string, double>();

        public RunRecord Play(string id, double cm, double best, double seconds, int seed)
        {
            Random g = new Random(seed * 7919 + 17);
            SimPlayer p = new SimPlayer(seed);
            // No two rounds are played in quite the same form.
            double over = Math.Exp(0.25 * Gauss(g)), under = Math.Exp(0.25 * Gauss(g)), time = Math.Exp(0.04 * Gauss(g)),
                reaction = 12 * Gauss(g), shake = Math.Exp(0.15 * Gauss(g)), lag = Math.Exp(0.08 * Gauss(g));
            p.Off = 0.04; p.EarlyClick = 0.35; p.Slow = Slow * time; p.ReactionMs = 230 + reaction; p.Wander = 0.3;
            Action<double> habits = delegate(double x)
            {
                double fast = Side(-x), slow = Side(x);
                p.Over = (Over + FastOver * fast) * over; p.Under = (Under + SlowUnder * slow) * under;
                p.SlowWide = SlowWide * slow;
                p.TremorDeg = (Tremor + FastShake * fast) * shake; p.HandTremorDeg = p.TremorDeg / 4;
                p.LagMs = (Lag + SlowLag * slow) * lag;
            };
            double off = Math.Log(cm / best) / Math.Log(1.41);
            habits(off);
            if (Own.Count > 0)
                p.OnPart = delegate(ScenarioInfo part)
                {
                    double d;
                    Own.TryGetValue(part.Id.Substring(5), out d);
                    habits(off - d / Math.Log(1.41));
                };
            RunRecord r = p.Play(New(id, seconds, seed));
            r.Cm360 = cm; r.Mode = "sens"; r.Game = GameId.Valorant;
            return r;
        }

        static double Side(double x) { return Math.Min(2, Math.Max(0, x) * Math.Max(0, x)); }
    }

    static Hand[] Hands()
    {
        Hand o = new Hand("overshooter"); o.Over = 0.18; o.FastOver = 0.35; o.FastShake = 0.05; o.SlowUnder = 0.12; o.SlowWide = 0.3; o.SlowLag = 25;
        Hand s = new Hand("shaky tracker"); s.Tremor = 0.2; s.FastOver = 0.06; s.FastShake = 0.35; s.SlowUnder = 0.06; s.SlowWide = 0.12; s.SlowLag = 70;
        Hand w = new Hand("slow arm"); w.Slow = 1.15; w.FastOver = 0.15; w.FastShake = 0.05; w.SlowUnder = 0.3; w.SlowWide = 0.7; w.SlowLag = 30;
        Hand a = new Hand("all-rounder"); a.FastOver = 0.18; a.FastShake = 0.12; a.SlowUnder = 0.18; a.SlowWide = 0.3; a.SlowLag = 40;
        return new Hand[] { o, s, w, a };
    }

    static float[] PartList(SensParts p)
    {
        return new float[] { p.Speed, p.FirstShot, p.Landing, p.Balance, p.Corrections, p.Straight, p.Steady, p.OnTarget, p.TrackError, p.Lag, p.Shake, p.Turns };
    }
    static readonly string[] PartNames = { "speed", "first", "land", "balance", "correct", "straight", "steady", "ontarget", "error", "lag", "shake", "turns" };

    static void ExploreParts()
    {
        double[] steps = { 0.70, 0.84, 1.00, 1.19, 1.41 };
        const int n = 120;
        foreach (Hand h in Hands())
        {
            float[][][] v = new float[5][][];
            for (int k = 0; k < 5; k++) v[k] = new float[n][];
            int[] small = new int[1], wide = new int[1], all = new int[1];
            Parallel.For(0, 5 * n, delegate(int i)
            {
                RunRecord r = h.Play("sens_mix", 43 * steps[i % 5], 43, 25, 1000 + i);
                RunAnalysis a = Analyzer.Analyze(r);
                float[] f = PartList(SensFinder.ScoreRound(r, a).Parts);
                v[i % 5][i / 5] = f;
                lock (small) foreach (FlickResult q in a.Flicks) { all[0]++; if (q.DistanceDeg < 8) small[0]++; if (q.DistanceDeg > 18) wide[0]++; }
            });
            Note("{0}: per round {1:0.0} flicks, {2:0.0} small, {3:0.0} wide", h.Name, all[0] / 5.0 / n, small[0] / 5.0 / n, wide[0] / 5.0 / n);
            double[,] corr = new double[12, 12];
            double[][] res = new double[12][];
            for (int p = 0; p < 12; p++)
            {
                double[] mean = new double[5]; double sd = 0;
                res[p] = new double[5 * n];
                for (int k = 0; k < 5; k++) { for (int i = 0; i < n; i++) mean[k] += v[k][i][p] / n; for (int i = 0; i < n; i++) { res[p][k * n + i] = v[k][i][p] - mean[k]; sd += Math.Pow(v[k][i][p] - mean[k], 2); } }
                sd = Math.Sqrt(sd / (5 * n - 5));
                double curve = (mean[2] - (mean[0] + mean[4]) / 2);
                Note("  {0,-9} {1,5:0.0} {2,5:0.0} {3,5:0.0} {4,5:0.0} {5,5:0.0}  noise {6,4:0.0}  drop/noise {7,5:0.00}", PartNames[p], mean[0], mean[1], mean[2], mean[3], mean[4], sd, curve / sd);
            }
            for (int p = 0; p < 12; p++)
            {
                string line = "";
                for (int q = 0; q < 12; q++) { double a = 0, b = 0, c = 0; for (int i = 0; i < 5 * n; i++) { a += res[p][i] * res[q][i]; b += res[p][i] * res[p][i]; c += res[q][i] * res[q][i]; } line += S("{0,6:0.00}", a / Math.Sqrt(b * c + 1e-9)); }
                if (h.Name == "all-rounder") Note("  {0,-9}{1}", PartNames[p], line);
            }
        }
    }

    sealed class Marks
    {
        public int N, Answered, Held, Sure, Split, Near;
        public double Off, Conf, Bias;
        public void Add(SensResult r, double best)
        {
            lock (this)
            {
                N++; Conf += r.Confidence;
                if (r.Split) Split++;
                if (!r.HasResult || r.Flat) return;
                Answered++;
                double e = Math.Log(r.BestCm360 / best);
                Off += Math.Abs(e); Bias += e;
                if (Math.Abs(e) < 0.1) Near++;
                if (best >= r.LowCm360 && best <= r.HighCm360) Held++;
                if (r.Confidence >= 0.33) Sure++;
            }
        }
        public string Text()
        {
            double a = Math.Max(1, Answered);
            return S("answered {0,5:0.0} %, off by {1,4:0.0} % ({2:+0.0;-0.0}), within 10 % {3,5:0.0} %, range holds it {4,5:0.0} %, confidence {5:0.00}, 0.33 or more {6:0.0} %, split {7:0.0} %",
                100.0 * Answered / N, 100 * Off / a, 100 * Bias / a, 100 * Near / a, 100 * Held / a, Conf / N, 100.0 * Sure / N, 100.0 * Split / N);
        }
    }

    static Hand Same(Hand h) { Hand z = new Hand(h.Name); z.Over = h.Over; z.Under = h.Under; z.Slow = h.Slow; z.Tremor = h.Tremor; z.Lag = h.Lag; return z; }

    static void EnoughOfAll()
    {
        const int rounds = 60;
        int kinds = SensScenarios.All.Length;
        double[] flicks = new double[kinds];
        int[] missing = new int[kinds];
        for (int s = 0; s < rounds; s++)
        {
            RunRecord r = new SimPlayer(s).Play(New("sens_1ff", SensTestPlan.RoundSeconds, s));
            List<RunRecord> cut = SensScenarios.Cut(r);
            True(cut.Count == kinds, "{0} scenarios", cut.Count);
            int targets = 0, clicks = 0;
            double time = 0;
            foreach (RunRecord c in cut)
            {
                int k = Array.FindIndex(SensScenarios.All, delegate(SensScenario q) { return "sens_" + q.Id == c.ScenarioId; });
                RunAnalysis a = Analyzer.Analyze(c);
                True((a.Tracking != null) == SensScenarios.All[k].Follows, "{0} is analysed as the wrong kind", c.ScenarioId);
                flicks[k] += (double)a.Flicks.Count / rounds;
                targets += c.Targets.Count; clicks += c.Clicks.Count; time += c.Duration;
            }
            True(targets == r.Targets.Count && clicks == r.Clicks.Count, "{0} of {1} targets, {2} of {3} clicks", targets, r.Targets.Count, clicks, r.Clicks.Count);
            Near(time, r.Duration, 1e-6, "nothing left out");
            SensPoint p = SensFinder.ScoreRound(r, Analyzer.Analyze(r));
            for (int k = 0; k < kinds; k++)
            {
                float[] v = SensScore.List(SensScore.Find(p, SensScenarios.All[k].Id));
                for (int m = 0; m < v.Length; m++) if (SensScenarios.All[k].Parts[m] > 0 && m != 11 && v[m] < 0) { missing[k]++; break; }
            }
        }
        string text = "";
        for (int k = 0; k < kinds; k++)
        {
            text += S(" {0} {1:0.0}/{2}", SensScenarios.All[k].Id, flicks[k], missing[k]);
            True(missing[k] <= rounds / 10, "{0}: {1} of {2} rounds lack a part", SensScenarios.All[k].Id, missing[k], rounds);
        }
        Note("flicks per round / rounds that lack a part:{0}", text);
    }

    static SensPoint Made(SensRound q, int i, float skill, double over, double under)
    {
        SensPoint p = new SensPoint();
        p.Cm360 = q.Cm360; p.WhenUtc = Noon.AddSeconds(35 * i); p.Mode = "sens";
        p.Parts = new SensParts();
        p.Parts.Speed = p.Parts.Landing = p.Parts.OnTarget = p.Parts.Shake = skill;
        p.Score = skill; p.OvershootPct = (float)over; p.UndershootPct = (float)under;
        return p;
    }

    static void ReasonsFit()
    {
        double[] conf = new double[3];
        SensResult r = null;
        for (int kind = 0; kind < 3; kind++)        // mistakes that fit, none, mistakes the wrong way round
        {
            Random g = new Random(4);
            List<SensPoint> l = new List<SensPoint>();
            foreach (SensRound q in SensTestPlan.Quick(43, 3).Rounds)
            {
                double x = Math.Log(q.Cm360 / 43), side = kind == 0 ? 1 : kind == 1 ? 0 : -1;
                l.Add(Made(q, l.Count, (float)(70 - 60 * x * x + 1.2 * Gauss(g)), 20 - side * 40 * x + Gauss(g), 20 + side * 30 * x + Gauss(g)));
            }
            SensResult f = SensFinder.Fit(l, 43, Noon.AddMinutes(7));
            conf[kind] = f.Confidence;
            True(f.HasResult && !f.Flat && f.Steps.Count == 5 && f.Steps[0].Rounds == 2 && f.Steps[0].Parts != null && f.Steps[0].Parts.Lag == -1, "steps");
            True(f.Fine && f.Explanation.Contains("No need to change"), "43 is already right");
            if (kind == 0) r = f; else Near(f.BestCm360, r.BestCm360, 1e-9, "mistakes never move the answer");
            foreach (string s in f.Reasons) Note("+ {0}", s);
            foreach (string s in f.Against) Note("- {0}", s);
            if (kind == 0) True(f.Reasons.Count == 3 && f.Reasons.Exists(delegate(string s) { return s.Contains("At 30 cm you flew past 33 % of targets, at 61 cm 6 %."); }), "reasons");
            if (kind == 2) True(f.Against.Count == 2, "against");
        }
        Note("confidence: {0:0.00} with fitting mistakes, {1:0.00} without, {2:0.00} with contradicting ones", conf[0], conf[1], conf[2]);
        True(conf[0] > conf[1] && conf[1] > 1.5 * conf[2], "confidence");

        // Old points without parts: still good on their own, ignored next to new ones, whatever they say.
        List<SensPoint> old = new List<SensPoint>(), both;
        foreach (SensRound q in SensTestPlan.Quick(43, 8).Rounds) { SensPoint p = Made(q, old.Count, 0, 0, 0); p.Parts = null; p.Mode = null; p.Score = 40 + 40 * Math.Log(q.Cm360 / 43); p.WhenUtc = Noon.AddDays(-1).AddSeconds(35 * old.Count); old.Add(p); }
        SensResult o = SensFinder.Fit(old, 43, Noon);
        True(o.HasResult && !o.Flat && o.BestCm360 > 55 && o.Steps.Count == 5 && o.Steps[0].Parts == null, "old points alone");
        List<SensPoint> fresh = new List<SensPoint>();
        foreach (SensRound q in SensTestPlan.Quick(43, 3).Rounds) fresh.Add(Made(q, fresh.Count, (float)(70 - 60 * Math.Pow(Math.Log(q.Cm360 / 43), 2)), 5, 5));
        both = new List<SensPoint>(old); both.AddRange(fresh);
        True(SensFinder.Fit(both, 43, Noon).BestCm360 == SensFinder.Fit(fresh, 43, Noon).BestCm360, "old and new mixed");
        // The profile's game decides, not the one of the last round.
        foreach (SensPoint p in fresh) { p.Game = GameId.Valorant; p.Parts.Speed = 90; }
        double shooter = SensFinder.Fit(fresh, 43, Noon).Steps[0].Score, asked = SensFinder.Fit(fresh, 43, Noon, GameId.Apex).Steps[0].Score;
        foreach (SensPoint p in fresh) p.Game = GameId.Apex;
        True(shooter > asked + 1 && asked == SensFinder.Fit(fresh, 43, Noon).Steps[0].Score, "weights of the asked game");
        foreach (GameId id in Enum.GetValues(typeof(GameId))) { double sum = 0; foreach (double w in SensScore.Weights(id)) sum += w; Near(sum, 100, 1e-9, "weights of " + id); }
    }
}
