// The sensitivity finder: which rounds to play, how a round is scored, and what the scores allow us to say.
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

    public class SensTestPlan
    {
        public List<SensRound> Rounds = new List<SensRound>();

        /// <summary>Five steps, twice each, 25 s per round: a bit over four minutes of play.</summary>
        public static SensTestPlan Full(double currentCm360, int seed)
        {
            return Build(currentCm360, seed, new double[] { 0.70, 0.84, 1.00, 1.19, 1.41 }, 25);
        }

        /// <summary>The current value and its neighbours 8 % away, twice each, 20 s per round.</summary>
        public static SensTestPlan Refine(double currentCm360, int seed)
        {
            return Build(currentCm360, seed, new double[] { 1 / 1.08, 1.00, 1.08 }, 20);
        }

        static SensTestPlan Build(double current, int seed, double[] steps, double seconds)
        {
            current = SensFinder.Sane(current);
            Rng rng = new Rng(seed);
            for (int i = steps.Length - 1; i > 0; i--)
            {
                int j = rng.Int(i + 1);
                double t = steps[i]; steps[i] = steps[j]; steps[j] = t;
            }
            // Mirrored second half: getting warm or tired hits every step equally.
            SensTestPlan p = new SensTestPlan();
            for (int i = 0; i < steps.Length * 2; i++)
            {
                SensRound r = new SensRound();
                r.Cm360 = current * steps[i < steps.Length ? i : steps.Length * 2 - 1 - i];
                r.Seconds = seconds;
                r.Seed = unchecked((int)(rng.Next() * int.MaxValue));
                r.ScenarioId = Drills.MixId;
                p.Rounds.Add(r);
            }
            return p;
        }
    }

    public static class SensFinder
    {
        const double HalfLifeDays = 14;
        const double SameSitting = 2;           // hours; a longer break starts a new sitting with its own form
        const double WorthIt = 1.5;             // points between best and worst; less is not worth a change

        internal static double Sane(double cm) { return cm >= 5 && cm <= 500 ? cm : 40; }

        /// <summary>
        /// Half flicks, half tracking. Flicks count as difficulty of the movement per second, so an unlucky row of far
        /// targets does not lower the score. Score 0 means the round had too little in it, and Fit leaves it out.
        /// </summary>
        public static SensPoint ScoreRound(RunRecord run, RunAnalysis a)
        {
            SensPoint p = new SensPoint();
            p.WhenUtc = run.StartedUtc;
            p.Cm360 = run.Cm360;
            p.OvershootPct = a.OvershootPct;
            p.UndershootPct = a.UndershootPct;

            double bits = 0, secs = 0;
            int n = 0;
            foreach (FlickResult f in a.Flicks)
            {
                if (!f.Killed) continue;
                bits += Math.Log(f.DistanceDeg / (2 * f.TargetRadius) + 1, 2);
                secs += f.TotalMs / 1000 + 0.15 * f.Misses;
                n++;
            }
            bool flick = n >= 4 && secs > 0, track = a.Tracking != null && a.Tracking.MeanErrorDeg > 0;
            double fs = flick ? 100 * (1 - Math.Pow(2, -(bits / secs) / 3.5)) : 0;
            double ts = track ? Scoring.TrackSkill(0.5, a.Tracking.OnTargetPct) : 0;
            p.Score = flick && track ? (fs + ts) / 2 : flick ? fs : ts;
            return p;
        }

        sealed class Obs { public double X, Q, Y, W; public DateTime When; }

        /// <summary>
        /// A parabola over log(cm/360), each sitting with its own level, older sittings counting less. The answer only
        /// becomes confident when flat scores with this much scatter could hardly have produced the curve.
        /// </summary>
        public static SensResult Fit(IList<SensPoint> points, double currentCm360, DateTime nowUtc)
        {
            double current = Sane(currentCm360);
            SensResult res = new SensResult();
            res.BestCm360 = res.LowCm360 = res.HighCm360 = current;

            List<Obs> obs = new List<Obs>();
            if (points != null)
                foreach (SensPoint p in points)
                {
                    if (p == null || !(p.Score > 0) || p.Score > 100 || !(p.Cm360 >= 5) || p.Cm360 > 500) continue;
                    Obs o = new Obs();
                    o.X = Math.Log(p.Cm360 / current);
                    o.Y = p.Score;
                    o.When = p.WhenUtc;
                    obs.Add(o);
                }
            obs.Sort(delegate(Obs l, Obs r) { return l.When.CompareTo(r.When); });

            // Take each sitting's average out, so a good day does not look like a good sensitivity.
            double lo = double.MaxValue, hi = double.MinValue;
            double dofRaw = 0, dofW = 0, dofW2 = 0;
            for (int i = 0; i < obs.Count; )
            {
                int j = i + 1;
                while (j < obs.Count && (obs[j].When - obs[j - 1].When).TotalHours <= SameSitting) j++;
                double age = Math.Max(0, (nowUtc - obs[j - 1].When).TotalDays), w = Math.Pow(0.5, age / HalfLifeDays);
                double mx = 0, mq = 0, my = 0;
                for (int k = i; k < j; k++) { mx += obs[k].X; mq += obs[k].X * obs[k].X; my += obs[k].Y; }
                int n = j - i;
                for (int k = i; k < j; k++)
                {
                    Obs o = obs[k];
                    lo = Math.Min(lo, o.X); hi = Math.Max(hi, o.X);
                    o.Q = o.X * o.X - mq / n;
                    o.Y -= my / n;
                    o.X -= mx / n;
                    o.W = w;
                }
                dofRaw += n - 1; dofW += w * (n - 1); dofW2 += w * w * (n - 1);
                i = j;
            }

            double a11 = 0, a12 = 0, a22 = 0, r1 = 0, r2 = 0, b11 = 0, b12 = 0, b22 = 0;
            foreach (Obs o in obs)
            {
                a11 += o.W * o.X * o.X; a12 += o.W * o.X * o.Q; a22 += o.W * o.Q * o.Q;
                r1 += o.W * o.X * o.Y; r2 += o.W * o.Q * o.Y;
                b11 += o.W * o.W * o.X * o.X; b12 += o.W * o.W * o.X * o.Q; b22 += o.W * o.W * o.Q * o.Q;
            }
            double det = a11 * a22 - a12 * a12;
            if (dofRaw < 4 || !(det > 1e-9 * a11 * a22) || a11 <= 0)
            {
                res.Explanation = "Not enough rounds yet. Play the full sensitivity test to get a result.";
                return res;
            }
            double i11 = a22 / det, i12 = -a12 / det, i22 = a11 / det;
            double b = i11 * r1 + i12 * r2, c = i12 * r1 + i22 * r2;
            double left = 0;
            foreach (Obs o in obs) { double e = o.Y - b * o.X - c * o.Q; left += o.W * e * e; }

            // Old points count less but scatter just as much, so the usual formula would be too sure of itself.
            double used = i11 * b11 + 2 * i12 * b12 + i22 * b22;
            double free = dofW * dofW / dofW2 - 2;
            if (free < 2 || dofW - used <= 0)
            {
                res.Explanation = "Most of your test rounds are old. Play a new test to get a fresh result.";
                return res;
            }
            double var = Math.Max(left / (dofW - used), 0.05);
            double t11 = i11 * b11 + i12 * b12, t12 = i11 * b12 + i12 * b22, t21 = i12 * b11 + i22 * b12, t22 = i12 * b12 + i22 * b22;
            double vbb = var * (t11 * i11 + t12 * i12), vbc = var * (t11 * i12 + t12 * i22), vcc = var * (t21 * i12 + t22 * i22);

            // How likely is a curve like this if sensitivity made no difference at all?
            double vd = vbb * vcc - vbc * vbc;
            double f = vd > 0 ? (b * b * vcc - 2 * b * c * vbc + c * c * vbb) / vd / 2 : 0;
            double chance = Math.Pow(1 + 2 * f / free, -free / 2);

            double top = c < 0 ? -b / (2 * c) : double.NaN;
            bool inside = c < 0 && top > lo && top < hi;
            double best = inside ? top : Value(b, c, lo) > Value(b, c, hi) ? lo : hi;
            double worst = Math.Min(Value(b, c, lo), Value(b, c, hi));
            if (!inside && c > 0 && -b / (2 * c) > lo && -b / (2 * c) < hi) worst = Value(b, c, -b / (2 * c));
            double gap = Value(b, c, best) - worst;

            res.HasResult = true;
            double trust = Math.Max(0, Math.Min(1, (-Math.Log10(Math.Max(chance, 1e-12)) - 1) / 3));     // 0.01 -> 0.33, 0.0001 -> 1
            if (chance > 0.05 || gap < WorthIt)
            {
                res.Flat = true;
                res.LowCm360 = current * Math.Exp(lo); res.HighCm360 = current * Math.Exp(hi);
                res.Confidence = Math.Min(0.15, trust);
                res.Explanation = FindingWriter.F("No clear winner between {0:0} and {1:0} cm/360: the differences are no bigger than "
                    + "your normal ups and downs. Keep your current sensitivity.", res.LowCm360, res.HighCm360);
                return res;
            }

            double from = lo, to = hi;
            if (inside) Range(b, c, vbb, vbc, vcc, TQuantile95(free), ref from, ref to);
            res.BestCm360 = current * Math.Exp(best);
            res.LowCm360 = current * Math.Exp(from); res.HighCm360 = current * Math.Exp(to);
            if (!inside)
            {
                // The curve still rises at the edge of what was tried, so the real best is not known.
                double edge = current * Math.Exp((lo + hi) / 2);
                if (best == lo) { res.LowCm360 = res.BestCm360; res.HighCm360 = edge; }
                else { res.LowCm360 = edge; res.HighCm360 = res.BestCm360; }
                res.Confidence = Math.Min(0.4, trust * 0.5);
                res.Explanation = FindingWriter.F("You got better towards {0} sensitivity, right up to the edge of the test. "
                    + "Try {1:0} cm/360 and test again from there.", best == lo ? "higher" : "lower", res.BestCm360);
                return res;
            }
            res.Confidence = Math.Min(0.95, trust * (1 - 0.6 * (to - from) / (hi - lo)));
            bool fine = 0 >= from && 0 <= to && Value(b, c, best) - Value(b, c, 0) < 1;
            res.Explanation = fine
                ? FindingWriter.F("Your best range is about {0:0} to {1:0} cm/360, and your current {2:0} is already in it. No need to change.",
                    res.LowCm360, res.HighCm360, current)
                : FindingWriter.F("You play best around {0:0} cm/360, somewhere between {1:0} and {2:0}. Your current value is {3:0}.",
                    res.BestCm360, res.LowCm360, res.HighCm360, current);
            return res;
        }

        static double Value(double b, double c, double x) { return b * x + c * x * x; }

        /// <summary>All tops of the curve that fit the data (Fieller, 90 %). Stays the whole tested range if that is open.</summary>
        static void Range(double b, double c, double vbb, double vbc, double vcc, double t, ref double from, ref double to)
        {
            double t2 = t * t, qa = 4 * (c * c - t2 * vcc), qb = 4 * (b * c - t2 * vbc), qc = b * b - t2 * vbb;
            double disc = qb * qb - 4 * qa * qc;
            if (qa <= 0 || disc < 0) return;
            double root = Math.Sqrt(disc);
            from = Math.Max(from, (-qb - root) / (2 * qa));
            to = Math.Min(to, (-qb + root) / (2 * qa));
        }

        /// <summary>The 95 % point of Student's t. With t = sqrt(free) tan(a) its density becomes cos(a)^(free-1).</summary>
        internal static double TQuantile95(double free)
        {
            const int n = 4000;
            double step = Math.PI / 2 / n, total = 0, sum = 0;
            for (int i = 0; i < n; i++) total += Math.Pow(Math.Cos((i + 0.5) * step), free - 1);
            for (int i = 0; i < n; i++)
            {
                double next = sum + Math.Pow(Math.Cos((i + 0.5) * step), free - 1);
                if (next >= 0.9 * total)
                    return Math.Sqrt(free) * Math.Tan((i + (0.9 * total - sum) / (next - sum)) * step);
                sum = next;
            }
            return 1e6;
        }
    }
}
