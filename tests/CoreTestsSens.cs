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
        public double Apart;                    // small flicks want a value this much faster, wide ones as much slower (log)
        public Hand(string name) { Name = name; }

        public RunRecord Play(double cm, double best, double seconds, int seed)
        {
            Random g = new Random(seed * 7919 + 17);
            double x = Math.Log(cm / best) / Math.Log(1.41), fast = Math.Min(2, Math.Max(0, -x) * Math.Max(0, -x)), slow = Math.Min(2, Math.Max(0, x) * Math.Max(0, x));
            SimPlayer p = new SimPlayer(seed);
            // No two rounds are played in quite the same form.
            p.Over = (Over + FastOver * fast) * Math.Exp(0.25 * Gauss(g)); p.Under = (Under + SlowUnder * slow) * Math.Exp(0.25 * Gauss(g));
            p.Off = 0.04; p.EarlyClick = 0.35;
            p.Slow = Slow * Math.Exp(0.04 * Gauss(g)); p.SlowWide = SlowWide * slow;
            p.ReactionMs = 230 + 12 * Gauss(g);
            p.TremorDeg = (Tremor + FastShake * fast) * Math.Exp(0.15 * Gauss(g)); p.HandTremorDeg = p.TremorDeg / 4;
            p.LagMs = (Lag + SlowLag * slow) * Math.Exp(0.08 * Gauss(g));
            p.Wander = 0.3;
            if (Apart > 0)
                p.At = delegate(double d)
                {
                    double y = x + (d < 8 ? Apart : d > 18 ? -Apart : 0) / Math.Log(1.41), f = Math.Min(2, Math.Max(0, -y) * Math.Max(0, -y)), w = Math.Min(2, Math.Max(0, y) * Math.Max(0, y));
                    return new double[] { 0.3 * f, 0.3 * w, 0.5 * w };
                };
            RunRecord r = p.Play(New("sens_mix", seconds, seed));
            r.Cm360 = cm; r.Mode = "sens"; r.Game = GameId.Valorant;
            return r;
        }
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
                RunRecord r = h.Play(43 * steps[i % 5], 43, 25, 1000 + i);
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

    /// <summary>The score as it was before the parts: half flick time with misses, half time on target.</summary>
    static double ScoreBefore(RunAnalysis a)
    {
        double bits = 0, secs = 0;
        int n = 0;
        foreach (FlickResult f in a.Flicks)
        {
            if (!f.Killed) continue;
            bits += Math.Log(f.DistanceDeg / (2 * f.TargetRadius) + 1, 2);
            secs += f.TotalMs / 1000 + 0.15 * f.Misses;
            n++;
        }
        double fs = n >= 4 ? 100 * (1 - Math.Pow(2, -(bits / secs) / 3.5)) : 0;
        double ts = a.Tracking != null && a.Tracking.MeanErrorDeg > 0 ? 100 * a.Tracking.OnTargetPct / 100 : 0;
        return fs > 0 && ts > 0 ? (fs + ts) / 2 : fs + ts;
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

    static List<SensPoint>[] Bank(Hand h, int tests, bool flat, double[] best, List<SensPoint>[] old, int first)
    {
        List<SensPoint>[] all = new List<SensPoint>[tests];
        Parallel.For(0, tests, delegate(int k)
        {
            Random g = new Random(k + first + 31);
            best[k] = flat ? 43 : 43 * Math.Exp(0.36 * g.NextDouble() - 0.18);
            all[k] = new List<SensPoint>();
            if (old != null) old[k] = new List<SensPoint>();
            SensTestPlan plan = SensTestPlan.Full(43, k + first);
            for (int i = 0; i < plan.Rounds.Count; i++)
            {
                RunRecord r = h.Play(plan.Rounds[i].Cm360, best[k], 25, (k + first) * 100 + i + 1);
                r.StartedUtc = Noon.AddSeconds(35 * i);
                RunAnalysis a = Analyzer.Analyze(r);
                all[k].Add(SensFinder.ScoreRound(r, a));
                if (old == null) continue;
                SensPoint q = new SensPoint();
                q.WhenUtc = r.StartedUtc; q.Cm360 = r.Cm360; q.Score = ScoreBefore(a);
                old[k].Add(q);
            }
        });
        return all;
    }

    /// <summary>--sens-study: which part finds how much, and what each weight is good for. Takes some minutes.</summary>
    static void Ablate()
    {
        const int n = 300;
        Hand[] hands = Hands();
        double[][] best = new double[8][];
        List<SensPoint>[][] bank = new List<SensPoint>[8][];
        for (int h = 0; h < 8; h++) { best[h] = new double[n]; bank[h] = Bank(h < 4 ? hands[h] : Same(hands[h - 4]), n, h >= 4, best[h], null, 0); }
        foreach (GameId game in new GameId[] { GameId.Valorant, GameId.Apex })
        {
            foreach (List<SensPoint>[] b in bank) foreach (List<SensPoint> t in b) foreach (SensPoint p in t) p.Game = game;
            double[] w = SensScore.Weights(game);
            string[] names = { "speed", "first", "landing", "corrections", "balance", "straight", "steady", "ontarget", "error", "lag", "shake", "turns" };
            for (int k = -1; k < 12; k++)
            {
                double was = k < 0 ? 0 : w[k];
                if (k >= 0) w[k] = was > 0 ? 0 : 8;
                Marks m = new Marks(), z = new Marks();
                string each = "";
                for (int h = 0; h < 8; h++)
                {
                    Marks o = new Marks();
                    for (int t = 0; t < n; t++) { SensResult r = SensFinder.Fit(bank[h][t], 43, Noon.AddMinutes(7)); (h < 4 ? m : z).Add(r, best[h][t]); if (h < 4) o.Add(r, best[h][t]); }
                    if (h < 4) each += S(" {0:0.0}/{1:0.0}", 100.0 * o.Answered / n, 100 * o.Off / o.Answered);
                }
                Note("{0} {1,-22} {2}; none {3:0.0} % {4:0.0}; answered/off each{5}", game, k < 0 ? "as it is" : (was > 0 ? "without " : "with ") + names[k], m.Text(), 100.0 * z.Answered / z.N, 100.0 * z.Sure / z.N, each);
                if (k >= 0) w[k] = was;
            }
        }
        foreach (double apart in new double[] { 0.1, 0.2, 0.3 })
        {
            Hand a = new Hand("apart"); a.Apart = apart;
            double[] b = new double[200];
            Marks m = new Marks();
            double small = 0, wide = 0;
            foreach (List<SensPoint> t in Bank(a, 200, true, b, null, 0)) { SensResult r = SensFinder.Fit(t, 43, Noon.AddMinutes(7)); m.Add(r, 43); if (r.Split) { small += r.SmallBestCm360; wide += r.WideBestCm360; } }
            Note("apart {0}: {1}; small {2:0.0} wide {3:0.0}", apart, m.Text(), small / Math.Max(1, m.Split), wide / Math.Max(1, m.Split));
        }
        List<SensPoint> e1 = bank[3][0];
        for (int k = 0; k < 6; k++)
        {
            SensResult r = SensFinder.Fit(bank[k % 4][k], 43, Noon.AddMinutes(7));
            Note("best {0:0} -> {1:0} ({2:0.00}) {3}", best[k % 4][k], r.BestCm360, r.Confidence, r.Explanation);
            foreach (string x in r.Reasons) Note("    + {0}", x);
            foreach (string x in r.Against) Note("    - {0}", x);
        }
    }

    static void CompareScores()
    {
        problems = new List<string>();
        const int n = 150, none = 200, first = 5000;        // other players than the weights were chosen with
        Hand[] hands = Hands();
        double[][] best = new double[8][];
        List<SensPoint>[][] now = new List<SensPoint>[8][], old = new List<SensPoint>[8][];
        for (int h = 0; h < 8; h++)
        {
            int many = h < 4 ? n : none;
            best[h] = new double[many]; old[h] = new List<SensPoint>[many];
            now[h] = Bank(h < 4 ? hands[h] : Same(hands[h - 4]), many, h >= 4, best[h], old[h], first);
        }
        Marks[] before = new Marks[5];
        for (int h = 0; h < 5; h++) before[h] = new Marks();
        for (int h = 0; h < 8; h++) for (int t = 0; t < best[h].Length; t++) before[Math.Min(4, h)].Add(SensFinder.Fit(old[h][t], 43, Noon.AddMinutes(7)), best[h][t]);
        for (int h = 0; h < 5; h++) Note("{0,-11} {1,-14} {2}", "before", h < 4 ? hands[h].Name : "no difference", before[h].Text());
        foreach (GameId game in new GameId[] { GameId.Valorant, GameId.Fortnite, GameId.Apex })
        {
            Marks[] m = new Marks[5];
            for (int h = 0; h < 5; h++) m[h] = new Marks();
            for (int h = 0; h < 8; h++)
                for (int t = 0; t < best[h].Length; t++)
                {
                    foreach (SensPoint p in now[h][t]) p.Game = game;
                    m[Math.Min(4, h)].Add(SensFinder.Fit(now[h][t], 43, Noon.AddMinutes(7)), best[h][t]);
                }
            for (int h = 0; h < 5; h++) Note("{0,-11} {1,-14} {2}", game, h < 4 ? hands[h].Name : "no difference", m[h].Text());
            double offNow = 0, offOld = 0;
            int nNow = 0, nOld = 0;
            for (int h = 0; h < 4; h++)
            {
                Expect(m[h].Answered > before[h].Answered, "{0} {1}: fewer answers", game, hands[h].Name);
                Expect(m[h].Off / m[h].Answered < before[h].Off / before[h].Answered, "{0} {1}: not closer", game, hands[h].Name);
                offNow += m[h].Off; nNow += m[h].Answered; offOld += before[h].Off; nOld += before[h].Answered;
                Expect(m[h].Held >= 0.85 * m[h].Answered, "{0} {1}: range holds {2} of {3}", game, hands[h].Name, m[h].Held, m[h].Answered);
            }
            Note("{0}: all players off by {1:0.0} % in {2} answers, before {3:0.0} % in {4}", game, 100 * offNow / nNow, nNow, 100 * offOld / nOld, nOld);
            Expect(offNow / nNow < 0.6 * offOld / nOld, "{0}: not closer overall", game);
            Expect(m[4].Answered <= 0.06 * m[4].N && m[4].Sure <= 0.012 * m[4].N && m[4].Split <= 0.03 * m[4].N, "{0}: false winners {1}, sure {2}, split {3}", game, m[4].Answered, m[4].Sure, m[4].Split);
        }
        Settle();
    }

    static void EnoughOfAll()
    {
        foreach (double seconds in new double[] { 20, 25 })
        {
            int least = 99, tracking = 99, rounds = 60;
            double[] all = new double[3];
            for (int s = 0; s < rounds; s++)
            {
                SimPlayer p = new SimPlayer(s);
                RunRecord r = p.Play(New("sens_mix", seconds, s));
                int[] k = new int[3];
                foreach (FlickResult f in Analyzer.Analyze(r).Flicks) k[f.DistanceDeg < 8 ? 0 : f.DistanceDeg <= 18 ? 1 : 2]++;
                double follow = 0;
                foreach (TargetTrack t in r.Targets) if (t.Points.Count > 1) follow += t.EndT - t.SpawnT;
                for (int i = 0; i < 3; i++) { all[i] += (double)k[i] / rounds; least = Math.Min(least, k[i]); }
                tracking = Math.Min(tracking, (int)Math.Round(follow));
            }
            Note("{0} s: {1:0.0} small, {2:0.0} medium, {3:0.0} wide flicks, never fewer than {4} of a kind, {5} s of tracking", seconds, all[0], all[1], all[2], least, tracking);
            True(least >= 3 && tracking >= 9, "too few: {0}", least);
        }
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
            foreach (SensRound q in SensTestPlan.Full(43, 3).Rounds)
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
        foreach (SensRound q in SensTestPlan.Full(43, 8).Rounds) { SensPoint p = Made(q, old.Count, 0, 0, 0); p.Parts = null; p.Mode = null; p.Score = 40 + 40 * Math.Log(q.Cm360 / 43); p.WhenUtc = Noon.AddDays(-1).AddSeconds(35 * old.Count); old.Add(p); }
        SensResult o = SensFinder.Fit(old, 43, Noon);
        True(o.HasResult && !o.Flat && o.BestCm360 > 55 && o.Steps.Count == 5 && o.Steps[0].Parts == null, "old points alone");
        List<SensPoint> fresh = new List<SensPoint>();
        foreach (SensRound q in SensTestPlan.Full(43, 3).Rounds) fresh.Add(Made(q, fresh.Count, (float)(70 - 60 * Math.Pow(Math.Log(q.Cm360 / 43), 2)), 5, 5));
        both = new List<SensPoint>(old); both.AddRange(fresh);
        True(SensFinder.Fit(both, 43, Noon).BestCm360 == SensFinder.Fit(fresh, 43, Noon).BestCm360, "old and new mixed");
        // The profile's game decides, not the one of the last round.
        foreach (SensPoint p in fresh) { p.Game = GameId.Valorant; p.Parts.Speed = 90; }
        double shooter = SensFinder.Fit(fresh, 43, Noon).Steps[0].Score, asked = SensFinder.Fit(fresh, 43, Noon, GameId.Apex).Steps[0].Score;
        foreach (SensPoint p in fresh) p.Game = GameId.Apex;
        True(shooter > asked + 1 && asked == SensFinder.Fit(fresh, 43, Noon).Steps[0].Score, "weights of the asked game");
        foreach (GameId id in Enum.GetValues(typeof(GameId))) { double sum = 0; foreach (double w in SensScore.Weights(id)) sum += w; Near(sum, 100, 1e-9, "weights of " + id); }
    }

    static void WristAndArm()
    {
        double[] b = new double[60];
        int right = 0;
        double small = 0, wide = 0;
        Hand h = new Hand("apart"); h.Apart = 0.2;
        string text = "";
        foreach (List<SensPoint> t in Bank(h, b.Length, true, b, null, 0))
        {
            SensResult r = SensFinder.Fit(t, 43, Noon.AddMinutes(7));
            if (!r.Split) continue;
            True(r.SmallBestCm360 < r.WideBestCm360 && r.SplitNote.Contains("wrist") && r.Explanation.EndsWith(r.SplitNote), "the wrong way round");
            right++; small += r.SmallBestCm360; wide += r.WideBestCm360; text = r.Explanation;
        }
        Note("small flicks best at 35, wide at 53 cm: said so in {0} of {1} tests, on average {2:0} and {3:0} cm. {4}", right, b.Length, small / right, wide / right, text);
        True(right > 0.7 * b.Length, "found {0}", right);
    }
}
