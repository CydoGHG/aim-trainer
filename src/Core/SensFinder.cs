// The sensitivity finder: what the scores of the rounds allow us to say.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    public static partial class SensFinder
    {
        const double HalfLifeDays = 14;
        const double SameSitting = 2;           // hours; a longer break always starts a new test
        const double Shape = 0.05;              // real curves are steeper on one side, which moves the top of a parabola this far
        const double WorthIt = 1.5;             // points between best and worst; less is not worth a change

        internal static double Sane(double cm) { return cm >= 5 && cm <= 500 ? cm : 40; }

        /// <summary>
        /// Everything measured in the round, weighted for the game (SensScore.cs). Score 0 means the round had too little
        /// in it, and Fit leaves it out.
        /// </summary>
        public static SensPoint ScoreRound(RunRecord run, RunAnalysis a) { return SensScore.Measure(run, a); }

        /// <summary>A round, with the level and the trend of its test taken out of every column.</summary>
        sealed class Obs { public SensPoint P; public int Test; public double X, Q, W, Y; }

        /// <summary>The rounds that carry one measurement, ready for a line or a curve through them.</summary>
        sealed class Sample
        {
            public List<Obs> L = new List<Obs>();
            public double Lo = double.MaxValue, Hi = double.MinValue, DofRaw, DofW, DofW2;
        }

        sealed class Curve
        {
            public double B, C, Vbb, Vbc, Vcc, Free, Chance = 1, Lo, Hi, Best, Gap;
            public bool Inside;
        }

        /// <summary>
        /// Splits the rounds into tests, each with its own level and trend. Newer rounds carry the part they belong to; one that was
        /// continued after a longer break counts as two. In older ones every value comes twice, the second half mirrors the first,
        /// and what does not fit in that order, or comes after a complete test, belongs to the next one.
        /// </summary>
        static int[] Tests(List<SensPoint> l)
        {
            if (l.Count > 0 && l[0].Sections != null)
            {
                int[] part = new int[l.Count];
                for (int i = 1; i < l.Count; i++)
                    part[i] = part[i - 1] + (SensTestPlan.Where(l[i].Seed) != SensTestPlan.Where(l[i - 1].Seed)
                        || (l[i].WhenUtc - l[i - 1].WhenUtc).TotalHours > SameSitting ? 1 : 0);
                return part;
            }
            int[] test = new int[l.Count];
            List<double> first = new List<double>();
            int back = 0, id = 0;
            for (int i = 0; i < l.Count; i++)
            {
                double cm = l[i].Cm360;
                bool next = i > 0 && ((l[i].WhenUtc - l[i - 1].WhenUtc).TotalHours > SameSitting || l[i].Mode != l[i - 1].Mode);
                if (!next && back > 0) next = back == first.Count || !Same(cm, first[first.Count - 1 - back]);
                else if (!next && first.Exists(delegate(double v) { return Same(v, cm); })) next = !Same(cm, first[first.Count - 1]);
                if (next) { id++; first.Clear(); back = 0; }
                if (back > 0 || (first.Count > 0 && Same(cm, first[first.Count - 1]))) back++; else first.Add(cm);
                test[i] = id;
            }
            return test;
        }

        static bool Same(double a, double b) { return Math.Abs(a / b - 1) < 0.002; }

        /// <summary>
        /// Takes each test's average and its steady rise or fall over the rounds out, so neither a good day nor getting
        /// warm looks like a good sensitivity. value: NaN = not measured in this round.
        /// </summary>
        static Sample Take(List<SensPoint> l, int[] test, double current, DateTime now, Func<SensPoint, double> value)
        {
            double[] v = new double[l.Count];
            for (int i = 0; i < v.Length; i++) v[i] = value(l[i]);
            return Take(l, test, current, now, v, null);
        }

        /// <summary>share: how much of what is asked each round really measured, null = all.</summary>
        static Sample Take(List<SensPoint> l, int[] test, double current, DateTime now, double[] value, double[] share)
        {
            Sample s = new Sample();
            for (int i = 0; i < l.Count; )
            {
                int j = i;
                List<Obs> g = new List<Obs>();
                List<double> at = new List<double>();
                for (; j < l.Count && test[j] == test[i]; j++)
                {
                    double y = value[j];
                    if (double.IsNaN(y)) continue;
                    Obs o = new Obs();
                    o.P = l[j]; o.Test = test[j]; o.Y = y;
                    o.X = Math.Log(l[j].Cm360 / current); o.Q = o.X * o.X;
                    s.Lo = Math.Min(s.Lo, o.X); s.Hi = Math.Max(s.Hi, o.X);
                    g.Add(o); at.Add(j - i);
                }
                double w = Math.Pow(0.5, Math.Max(0, (now - l[j - 1].WhenUtc).TotalDays) / HalfLifeDays) * (share == null ? 1 : share[i]);
                i = j;
                int n = g.Count;
                if (n == 0) continue;
                double mt = 0, mx = 0, mq = 0, my = 0, tt = 0, tx = 0, tq = 0, ty = 0;
                for (int k = 0; k < n; k++) { mt += at[k] / n; mx += g[k].X / n; mq += g[k].Q / n; my += g[k].Y / n; }
                for (int k = 0; k < n; k++)
                {
                    double t = at[k] - mt;
                    tt += t * t; tx += t * g[k].X; tq += t * g[k].Q; ty += t * g[k].Y;
                }
                bool trend = n >= 4;
                for (int k = 0; k < n; k++)
                {
                    double t = trend ? (at[k] - mt) / tt : 0;
                    g[k].X -= mx + t * tx; g[k].Q -= mq + t * tq; g[k].Y -= my + t * ty;
                    g[k].W = w;
                }
                s.L.AddRange(g);
                int dof = n - (trend ? 2 : 1);
                s.DofRaw += dof; s.DofW += w * dof; s.DofW2 += w * w * dof;
            }
            return s;
        }

        /// <summary>A parabola over log(cm/360). Null with too few rounds; Free below 2 when they are too old.</summary>
        static Curve Parabola(Sample s)
        {
            double a11 = 0, a12 = 0, a22 = 0, r1 = 0, r2 = 0, b11 = 0, b12 = 0, b22 = 0;
            foreach (Obs o in s.L)
            {
                a11 += o.W * o.X * o.X; a12 += o.W * o.X * o.Q; a22 += o.W * o.Q * o.Q;
                r1 += o.W * o.X * o.Y; r2 += o.W * o.Q * o.Y;
                b11 += o.W * o.W * o.X * o.X; b12 += o.W * o.W * o.X * o.Q; b22 += o.W * o.W * o.Q * o.Q;
            }
            double det = a11 * a22 - a12 * a12;
            if (s.DofRaw < 4 || !(det > 1e-9 * a11 * a22) || a11 <= 0) return null;
            Curve r = new Curve();
            double i11 = a22 / det, i12 = -a12 / det, i22 = a11 / det;
            double b = r.B = i11 * r1 + i12 * r2, c = r.C = i12 * r1 + i22 * r2;
            double left = 0;
            foreach (Obs o in s.L) { double e = o.Y - b * o.X - c * o.Q; left += o.W * e * e; }

            // Old points count less but scatter just as much, so the usual formula would be too sure of itself.
            double used = i11 * b11 + 2 * i12 * b12 + i22 * b22;
            r.Free = s.DofW - used > 0 ? s.DofW * s.DofW / s.DofW2 - 2 : 0;
            if (r.Free < 2) return r;
            double var = Math.Max(left / (s.DofW - used), 0.05);
            double t11 = i11 * b11 + i12 * b12, t12 = i11 * b12 + i12 * b22, t21 = i12 * b11 + i22 * b12, t22 = i12 * b12 + i22 * b22;
            r.Vbb = var * (t11 * i11 + t12 * i12); r.Vbc = var * (t11 * i12 + t12 * i22); r.Vcc = var * (t21 * i12 + t22 * i22);

            // How likely is a curve like this if sensitivity made no difference at all?
            double vd = r.Vbb * r.Vcc - r.Vbc * r.Vbc;
            double f = vd > 0 ? (b * b * r.Vcc - 2 * b * c * r.Vbc + c * c * r.Vbb) / vd / 2 : 0;
            r.Chance = Math.Pow(1 + 2 * f / r.Free, -r.Free / 2);

            double lo = r.Lo = s.Lo, hi = r.Hi = s.Hi, top = c != 0 ? -b / (2 * c) : double.NaN;
            r.Inside = c < 0 && top > lo && top < hi;
            r.Best = r.Inside ? top : Value(b, c, lo) > Value(b, c, hi) ? lo : hi;
            double worst = Math.Min(Value(b, c, lo), Value(b, c, hi));
            if (c > 0 && top > lo && top < hi) worst = Value(b, c, top);
            r.Gap = Value(b, c, r.Best) - worst;
            return r;
        }

        /// <summary>How surely the values rise towards slow (above 0) or fast (below 0), as Student's t.</summary>
        static double Slope(Sample s, out double free)
        {
            double xx = 0, xy = 0, ww = 0, left = 0;
            foreach (Obs o in s.L) { xx += o.W * o.X * o.X; xy += o.W * o.X * o.Y; ww += o.W * o.W * o.X * o.X; }
            free = s.DofW2 > 0 ? s.DofW * s.DofW / s.DofW2 - 1 : 0;
            if (free < 3 || !(xx > 1e-9)) return 0;
            double b = xy / xx, dof = s.DofW - ww / xx;
            foreach (Obs o in s.L) { double e = o.Y - b * o.X; left += o.W * e * e; }
            double sd = Math.Sqrt(left / Math.Max(1e-9, dof) * ww) / xx;
            return sd > 1e-12 ? b / sd : 0;
        }

        /// <summary>
        /// A parabola over log(cm/360), each test with its own level and trend, older tests counting less. The answer only
        /// becomes confident when flat scores with this much scatter could hardly have produced the curve.
        /// playedGame: whose weights to use, normally the profile's; without it, those of the last round.
        /// </summary>
        public static SensResult Fit(IList<SensPoint> points, double currentCm360, DateTime nowUtc, GameId? playedGame = null)
        {
            double current = Sane(currentCm360);
            SensResult res = new SensResult();
            res.BestCm360 = res.LowCm360 = res.HighCm360 = current;

            List<SensPoint> l = new List<SensPoint>();
            if (points != null)
                foreach (SensPoint p in points)
                {
                    if (p == null || !(p.Score >= 0) || p.Score > 100 || !(p.Cm360 >= 5) || p.Cm360 > 500) continue;
                    l.Add(p);
                }
            // Three generations of points on three scales, never mixed: the newest that is enough for an answer, or the newest there is.
            List<SensPoint> every = Sorted(l);
            for (int scale = 2; scale >= 0; scale--)
            {
                List<SensPoint> own = every.FindAll(delegate(SensPoint p) { return Scale(p) == scale; });
                if (own.Count == 0) continue;
                SensResult r = Fit(own, current, nowUtc, playedGame, scale);
                if (r.HasResult) return r;
                if (res.Steps.Count == 0) res = r;
            }
            if (res.Steps.Count == 0) res.Explanation = NotEnough;
            return res;
        }

        const string NotEnough = "Not enough rounds yet. Play the sensitivity test to get a result.";

        static int Scale(SensPoint p) { return !(p.Score > 0) || p.Parts == null ? 0 : p.Sections == null ? 1 : 2; }

        static SensResult Fit(List<SensPoint> l, double current, DateTime nowUtc, GameId? playedGame, int scale)
        {
            SensResult res = new SensResult();
            res.BestCm360 = res.LowCm360 = res.HighCm360 = current;
            bool parts = scale > 0;
            int[] test = Tests(l);
            GameId game = playedGame != null ? playedGame.Value : l[l.Count - 1].Game;
            Table table = scale == 2 ? new Table(l, test, current, nowUtc, game) : null;
            Dictionary<SensPoint, double> total = new Dictionary<SensPoint, double>();
            for (int i = 0; i < l.Count; i++)
            {
                double v = table != null ? table.Total[i] : l[i].Parts != null ? SensScore.Total(l[i].Parts, game) : l[i].Score;
                total[l[i]] = l[i].Score > 0 && v > 0 ? v : double.NaN;
            }
            Func<SensPoint, double> score = delegate(SensPoint p) { return total[p]; };
            Sample all = table != null ? Take(l, test, current, nowUtc, table.Total, table.Share) : Take(l, test, current, nowUtc, score);
            res.Steps = Steps(l, test, nowUtc, score, delegate(SensPoint p) { return p.Parts; });

            Curve q = Parabola(all);
            if (q == null)
            {
                res.Explanation = NotEnough;
                return res;
            }
            if (q.Free < 2)
            {
                res.Explanation = "Most of your test rounds are old. Play a new test to get a fresh result.";
                return res;
            }
            double b = q.B, c = q.C, lo = q.Lo, hi = q.Hi, best = q.Best;
            res.HasResult = true;
            if (scale == 1) SplitBySize(res, l, test, current, nowUtc);
            double trust = Math.Max(0, Math.Min(1, (-Math.Log10(Math.Max(q.Chance, 1e-12)) - 1) / 3));     // 0.01 -> 0.33, 0.0001 -> 1
            if (q.Chance > 0.05 || q.Gap < WorthIt)
            {
                res.Flat = true;
                res.LowCm360 = current * Math.Exp(lo); res.HighCm360 = current * Math.Exp(hi);
                res.Confidence = Math.Min(0.15, trust);
                res.Explanation = FindingWriter.F("No clear winner between {0:0} and {1:0} cm/360: the differences are no bigger than "
                    + "your normal ups and downs. Keep your current sensitivity.", res.LowCm360, res.HighCm360);
                if (table != null) table.Speak(res, current, game);
                res.Explanation += res.SplitNote = SplitText(res);
                return res;
            }

            double from = lo, to = hi;
            if (q.Inside)
            {
                Range(b, c, q.Vbb, q.Vbc, q.Vcc, TQuantile95(q.Free), ref from, ref to);
                from = Math.Max(lo, from - Shape); to = Math.Min(hi, to + Shape);
            }
            res.BestCm360 = current * Math.Exp(best);
            res.LowCm360 = current * Math.Exp(from); res.HighCm360 = current * Math.Exp(to);
            if (!q.Inside)
            {
                // The curve still rises at the edge of what was tried, so the real best is not known.
                double edge = current * Math.Exp((lo + hi) / 2);
                if (best == lo) { res.LowCm360 = res.BestCm360; res.HighCm360 = edge; }
                else { res.LowCm360 = edge; res.HighCm360 = res.BestCm360; }
                res.Confidence = Math.Min(0.4, trust * 0.5);
                res.Explanation = FindingWriter.F("You got better towards {0} sensitivity, right up to the edge of the test. "
                    + "Try {1:0} cm/360 and test again from there.", best == lo ? "higher" : "lower", res.BestCm360);
            }
            else
            {
                res.Confidence = Math.Min(0.95, trust * (1 - 0.6 * (to - from) / (hi - lo)));
                res.Fine = 0 >= from && 0 <= to && Value(b, c, best) - Value(b, c, 0) < 1;
                res.Explanation = res.Fine
                    ? FindingWriter.F("Your best range is about {0:0} to {1:0} cm/360, and your current {2:0} is already in it. No need to change.",
                        res.LowCm360, res.HighCm360, current)
                    : FindingWriter.F("You play best around {0:0} cm/360, somewhere between {1:0} and {2:0}. Your current value is {3:0}.",
                        res.BestCm360, res.LowCm360, res.HighCm360, current);
            }
            if (table != null) table.Speak(res, current, game);
            Explain(res, q, l, test, current, nowUtc, parts);
            res.Explanation += res.SplitNote = SplitText(res);
            return res;
        }

        static List<SensPoint> Sorted(List<SensPoint> l)
        {
            // Rounds with the same time keep their order.
            List<KeyValuePair<int, SensPoint>> k = new List<KeyValuePair<int, SensPoint>>();
            for (int i = 0; i < l.Count; i++) k.Add(new KeyValuePair<int, SensPoint>(i, l[i]));
            k.Sort(delegate(KeyValuePair<int, SensPoint> a, KeyValuePair<int, SensPoint> b)
            {
                int c = a.Value.WhenUtc.CompareTo(b.Value.WhenUtc);
                return c != 0 ? c : a.Key.CompareTo(b.Key);
            });
            return k.ConvertAll(delegate(KeyValuePair<int, SensPoint> v) { return v.Value; });
        }

        // ---- the reasons ----

        /// <summary>Averages per tested value. Every test is moved to the common level first, so a good day adds nothing.</summary>
        static List<SensStep> Steps(List<SensPoint> l, int[] test, DateTime now, Func<SensPoint, double> score, Func<SensPoint, SensParts> parts)
        {
            Dictionary<int, double[]> level = new Dictionary<int, double[]>();      // sum, count per test
            double sum = 0;
            int count = 0;
            for (int i = 0; i < l.Count; i++)
            {
                double y = score(l[i]);
                if (double.IsNaN(y)) continue;
                double[] v;
                if (!level.TryGetValue(test[i], out v)) level[test[i]] = v = new double[2];
                v[0] += y; v[1]++; sum += y; count++;
            }
            List<SensStep> steps = new List<SensStep>();
            List<List<int>> of = new List<List<int>>();
            for (int i = 0; i < l.Count; i++)
            {
                if (double.IsNaN(score(l[i]))) continue;
                int k = steps.FindIndex(delegate(SensStep s) { return Math.Abs(s.Cm360 / l[i].Cm360 - 1) < 0.01; });
                if (k < 0) { k = steps.Count; SensStep s = new SensStep(); s.Cm360 = l[i].Cm360; steps.Add(s); of.Add(new List<int>()); }
                of[k].Add(i);
            }
            for (int k = 0; k < steps.Count; k++)
            {
                SensStep s = steps[k];
                s.Rounds = of[k].Count;
                double[] v = new double[SensScore.Kinds], n = new double[SensScore.Kinds];
                bool any = false;
                double shake = 0, wide = 0;
                int ns = 0, nw = 0;
                foreach (int i in of[k])
                {
                    SensPoint p = l[i];
                    double[] own = level[test[i]];
                    s.Score += (score(p) - own[0] / own[1] + sum / count) / s.Rounds;
                    s.OvershootPct += p.OvershootPct / s.Rounds; s.UndershootPct += p.UndershootPct / s.Rounds;
                    if (p.ShakeDegS > 0) { shake += p.ShakeDegS; ns++; }
                    if (p.WideMs > 0) { wide += p.WideMs; nw++; }
                    SensParts made = parts(p);
                    if (made == null) continue;
                    any = true;
                    float[] f = SensScore.List(made);
                    for (int m = 0; m < SensScore.Kinds; m++) if (f[m] >= 0) { v[m] += f[m]; n[m]++; }
                }
                if (ns > 0) s.ShakeDegS = (float)(shake / ns);
                if (nw > 0) s.WideMs = (float)(wide / nw);
                if (!any) continue;
                for (int m = 0; m < SensScore.Kinds; m++) v[m] = n[m] > 0 ? v[m] / n[m] : -1;
                s.Parts = SensScore.Pack(v);
            }
            steps.Sort(delegate(SensStep a, SensStep b) { return a.Cm360.CompareTo(b.Cm360); });
            return steps;
        }

        /// <summary>A mistake that belongs to one side: Fast = should get more common towards fast sensitivities.</summary>
        sealed class Sign
        {
            public bool Fast;
            public double Times, Plus;              // worse means at least this much worse; less is not worth a word
            public string Text;                     // {0} cm where it is worse, {1} how bad, {2} cm where it is better, {3} how bad
            public Func<SensPoint, double> Of;
            public Func<SensStep, double> At;
        }

        static readonly Sign[] signs =
        {
            Make(true, 1, 8, "At {0:0} cm you flew past {1:0} % of targets, at {2:0} cm {3:0} %.",
                delegate(SensPoint p) { return p.OvershootPct; }, delegate(SensStep s) { return s.OvershootPct; }),
            Make(true, 1.2, 0, "While following a target your aim shook more at {0:0} cm ({1:0.0} degrees per second) than at {2:0} cm ({3:0.0}).",
                delegate(SensPoint p) { return p.ShakeDegS > 0 ? p.ShakeDegS : double.NaN; }, delegate(SensStep s) { return s.ShakeDegS; }),
            Make(false, 1, 8, "At {0:0} cm you stopped short of {1:0} % of targets, at {2:0} cm {3:0} %.",
                delegate(SensPoint p) { return p.UndershootPct; }, delegate(SensStep s) { return s.UndershootPct; }),
            Make(false, 1.08, 0, "On wide flicks your hand was under way for {1:0} ms at {0:0} cm and {3:0} ms at {2:0} cm.",
                delegate(SensPoint p) { return p.WideMs > 0 ? p.WideMs : double.NaN; }, delegate(SensStep s) { return s.WideMs; })
        };

        static Sign Make(bool fast, double times, double plus, string text, Func<SensPoint, double> of, Func<SensStep, double> at)
        {
            Sign s = new Sign();
            s.Fast = fast; s.Times = times; s.Plus = plus; s.Text = text; s.Of = of; s.At = at;
            return s;
        }

        /// <summary>
        /// The kind of mistakes on each side. They can make the answer of the scores more or less sure, never change it.
        /// </summary>
        static void Explain(SensResult res, Curve q, List<SensPoint> l, int[] test, double current, DateTime now, bool parts)
        {
            SensStep near = res.Steps[0], worst = res.Steps[0];
            foreach (SensStep s in res.Steps)
            {
                if (Math.Abs(Math.Log(s.Cm360 / res.BestCm360)) < Math.Abs(Math.Log(near.Cm360 / res.BestCm360))) near = s;
                if (s.Score < worst.Score) worst = s;
            }
            List<KeyValuePair<double, string>> good = new List<KeyValuePair<double, string>>(), bad = new List<KeyValuePair<double, string>>();
            bool fast = false, slow = false;        // mistakes that speak against going faster, slower
            int wrong = 0;
            if (parts)
                foreach (Sign g in signs)
                {
                    double free, t = Slope(Take(l, test, current, now, g.Of), out free);
                    if (free < 3 || Math.Abs(t) < TQuantile95(free)) continue;
                    SensStep a = res.Steps[0], z = res.Steps[res.Steps.Count - 1];
                    if (t > 0) { SensStep x = a; a = z; z = x; }        // a: where it is worse
                    if (!(g.At(a) > g.At(z) * g.Times + g.Plus)) continue;
                    string text = FindingWriter.F(g.Text, a.Cm360, g.At(a), z.Cm360, g.At(z));
                    bool expected = t < 0 == g.Fast;
                    if (!expected) { wrong++; bad.Add(new KeyValuePair<double, string>(Math.Abs(t), text + " Usually it is the other way round.")); continue; }
                    if (g.Fast) fast = true; else slow = true;
                    bool against = !q.Inside && (g.Fast ? q.Best == q.Lo : q.Best == q.Hi);
                    (against ? bad : good).Add(new KeyValuePair<double, string>(Math.Abs(t), text));
                    if (against) wrong++;
                }
            Comparison<KeyValuePair<double, string>> order = delegate(KeyValuePair<double, string> x, KeyValuePair<double, string> y) { return y.Key.CompareTo(x.Key); };
            good.Sort(order); bad.Sort(order);
            if (near != worst && near.Score - worst.Score >= 1)
                res.Reasons.Add(FindingWriter.F("Counting everything, you scored {0:0} of 100 at {1:0} cm and {2:0} at {3:0} cm.", near.Score, near.Cm360, worst.Score, worst.Cm360));
            for (int i = 0; i < good.Count && res.Reasons.Count < 3; i++) res.Reasons.Add(good[i].Value);
            for (int i = 0; i < bad.Count && i < 2; i++) res.Against.Add(bad[i].Value);
            if (!q.Inside && res.Against.Count < 2) res.Against.Add("The best value is at the edge of what you tried, so the real one may lie further out.");
            else if (res.HighCm360 / res.LowCm360 > 1.3 && res.Against.Count < 2)
                res.Against.Add(FindingWriter.F("The scores fit anything from {0:0} to {1:0} cm. Another test makes that narrower.", res.LowCm360, res.HighCm360));

            if (wrong > 0) res.Confidence *= Math.Pow(0.6, wrong);
            else if (q.Chance < 0.01 && (q.Inside ? fast && slow : q.Best == q.Hi ? fast : slow))
                res.Confidence += 0.3 * ((q.Inside ? 0.95 : 0.4) - res.Confidence);
        }

        // ---- wrist and arm ----

        /// <summary>
        /// If small and wide flicks want the same value, their scores differ by the same amount everywhere. A clear slope
        /// in the difference means they do not.
        /// </summary>
        static void SplitBySize(SensResult res, List<SensPoint> l, int[] test, double current, DateTime now)
        {
            Func<SensPoint, bool> both = delegate(SensPoint p) { return p.SmallScore > 0 && p.WideScore > 0; };
            double free, t = Slope(Take(l, test, current, now, delegate(SensPoint p) { return both(p) ? p.SmallScore - p.WideScore : double.NaN; }), out free);
            if (free < 3 || Math.Abs(t) < TQuantile(free, 0.99)) return;
            Curve small = Parabola(Take(l, test, current, now, delegate(SensPoint p) { return both(p) ? p.SmallScore : double.NaN; }));
            Curve wide = Parabola(Take(l, test, current, now, delegate(SensPoint p) { return both(p) ? p.WideScore : double.NaN; }));
            if (small == null || wide == null || small.Free < 2 || wide.Free < 2) return;
            if (Math.Abs(small.Best - wide.Best) < 0.15 || small.Best > wide.Best != t > 0) return;
            if (Math.Min(small.Chance, wide.Chance) > 0.05) return;
            res.Split = true;
            res.SmallBestCm360 = current * Math.Exp(small.Best);
            res.WideBestCm360 = current * Math.Exp(wide.Best);
        }

        static string SplitText(SensResult r)
        {
            if (r.Aspects.Count > 0) return Table.PullText(r);
            return !r.Split ? "" : FindingWriter.F(" Your small corrections (wrist) go best around {0:0} cm, your wide flicks (arm) around {1:0} cm. {2:0} cm is the compromise.",
                r.SmallBestCm360, r.WideBestCm360, r.BestCm360);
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

        internal static double TQuantile95(double free) { return TQuantile(free, 0.9); }

        /// <summary>|t| stays below it with this chance (Student's t). With t = sqrt(free) tan(a) its density becomes cos(a)^(free-1).</summary>
        static double TQuantile(double free, double inside)
        {
            const int n = 4000;
            double step = Math.PI / 2 / n, total = 0, sum = 0;
            for (int i = 0; i < n; i++) total += Math.Pow(Math.Cos((i + 0.5) * step), free - 1);
            for (int i = 0; i < n; i++)
            {
                double next = sum + Math.Pow(Math.Cos((i + 0.5) * step), free - 1);
                if (next >= inside * total)
                    return Math.Sqrt(free) * Math.Tan((i + (inside * total - sum) / (next - sum)) * step);
                sum = next;
            }
            return 1e6;
        }
    }
}
