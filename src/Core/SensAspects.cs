// What each scenario of the sensitivity test says on its own, how they add up, and where they disagree.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    public static partial class SensFinder
    {
        /// <summary>
        /// The scenarios worth playing in the refinement: those that disagree with the rest or are still uncertain, the important ones
        /// first. One bit each, 0 = all.
        /// </summary>
        public static int Unsure(SensResult r)
        {
            const int Most = 4;
            if (r.Aspects.Count == 0) return 0;
            List<int> order = new List<int>();
            double[] need = new double[r.Aspects.Count];
            for (int i = 0; i < need.Length; i++)
            {
                SensAspect a = r.Aspects[i];
                need[i] = -(a.Weight * a.Open * (1 + Math.Min(4, Math.Abs(a.Against)) / 2));
                order.Add(i);
            }
            order.Sort(delegate(int a, int b) { int c = need[a].CompareTo(need[b]); return c != 0 ? c : a.CompareTo(b); });
            int mask = 0;
            for (int i = 0; i < Most && i < order.Count; i++) mask |= 1 << order[i];
            return mask;
        }

        /// <summary>The scores of all scenarios in all rounds.</summary>
        sealed class Table
        {
            // Nine questions at once, so each must be far from chance: together about one wrong answer in twenty tests.
            const double Sure = 0.995;
            // One kind of mistake rules one scenario, so its curve is more lopsided than the whole one and its top further off.
            const double Skew = 0.1;

            readonly List<SensPoint> l;
            readonly int[] test;
            readonly double current;
            readonly DateTime now;
            readonly double[] weight;
            readonly double[][] score;              // scenario, round; NaN = not played
            readonly Curve[] fit;
            /// <summary>Per round: the whole score, and how much of its weight was really played.</summary>
            public readonly double[] Total, Share;

            public Table(List<SensPoint> l, int[] test, double current, DateTime now, GameId game)
            {
                this.l = l; this.test = test; this.current = current; this.now = now;
                weight = SensScenarios.Weights(game);
                int kinds = SensScenarios.All.Length;
                score = new double[kinds][];
                fit = new Curve[kinds];
                for (int j = 0; j < kinds; j++)
                {
                    score[j] = Scores(SensScenarios.All[j]);
                    fit[j] = Parabola(Take(l, test, current, now, score[j], null));
                }
                Total = new double[l.Count]; Share = new double[l.Count];
                Sum(-1, Total, Share);
            }

            /// <summary>
            /// A part that could not be measured in one round gets the average of its test: it then says nothing, instead of moving
            /// the score.
            /// </summary>
            double[] Scores(SensScenario s)
            {
                double[] r = new double[l.Count];
                for (int i = 0; i < l.Count; )
                {
                    int j = i;
                    double[] sum = new double[SensScore.Kinds], n = new double[SensScore.Kinds];
                    List<float[]> v = new List<float[]>();
                    for (; j < l.Count && test[j] == test[i]; j++)
                    {
                        SensParts p = SensScore.Find(l[j], s.Id);
                        float[] f = p == null ? null : SensScore.List(p);
                        v.Add(f);
                        if (f != null) for (int m = 0; m < f.Length; m++) if (f[m] >= 0) { sum[m] += f[m]; n[m]++; }
                    }
                    for (int k = i; k < j; k++)
                    {
                        float[] f = v[k - i];
                        double a = 0, all = 0;
                        if (f != null)
                            for (int m = 0; m < f.Length; m++)
                                if (n[m] > 0 && s.Parts[m] > 0) { a += s.Parts[m] * (f[m] >= 0 ? f[m] : sum[m] / n[m]); all += s.Parts[m]; }
                        r[k] = all > 0 ? a / all : double.NaN;
                    }
                    i = j;
                }
                return r;
            }

            /// <summary>
            /// All scenarios but one, by their weights. Where a round left one out (the refinement does), its curve from the other
            /// tests stands in, and the round counts for less.
            /// </summary>
            void Sum(int without, double[] total, double[] share)
            {
                for (int i = 0; i < l.Count; i++)
                {
                    double x = Math.Log(l[i].Cm360 / current), sum = 0, all = 0, played = 0, mean = 0;
                    for (int j = 0; j < score.Length; j++)
                        if (j != without && !double.IsNaN(score[j][i])) { mean += weight[j] * score[j][i]; played += weight[j]; }
                    for (int j = 0; j < score.Length; j++)
                    {
                        if (j == without) continue;
                        all += weight[j];
                        if (!double.IsNaN(score[j][i])) sum += weight[j] * score[j][i];
                        else if (played > 0) sum += weight[j] * (mean / played + (fit[j] != null ? Value(fit[j].B, fit[j].C, x) : 0));
                    }
                    total[i] = played > 0 ? sum / all : double.NaN;
                    share[i] = played > 0 ? played / all : 0;
                }
            }

            public void Speak(SensResult res, double current, GameId game)
            {
                double sum = 0;
                foreach (double w in weight) sum += w;
                for (int j = 0; j < score.Length; j++)
                {
                    double[] own = score[j];
                    SensAspect a = new SensAspect();
                    a.Id = SensScenarios.All[j].Id; a.Name = SensScenarios.All[j].Name; a.Follows = SensScenarios.All[j].Follows;
                    a.Weight = 100 * weight[j] / sum;
                    foreach (double y in own) if (!double.IsNaN(y)) a.Rounds++;
                    Dictionary<SensPoint, double> of = new Dictionary<SensPoint, double>();
                    for (int i = 0; i < l.Count; i++) of[l[i]] = own[i];
                    List<SensStep> steps = Steps(l, test, now, delegate(SensPoint p) { return of[p]; }, delegate(SensPoint p) { return SensScore.Find(p, a.Id); });
                    a.Parts = steps.ConvertAll(delegate(SensStep s) { return s.Parts; }).ToArray();
                    a.Counts = SensScenarios.All[j].Parts;
                    a.Cm = steps.ConvertAll(delegate(SensStep s) { return s.Cm360; }).ToArray();
                    a.Score = steps.ConvertAll(delegate(SensStep s) { return s.Score; }).ToArray();
                    a.Open = 1;
                    res.Aspects.Add(a);
                    Curve c = fit[j];
                    if (c == null || c.Free < 2) continue;
                    double t = TQuantile(c.Free, Sure), lo = c.Lo, hi = c.Hi, cut = TQuantile95(c.Free);
                    double from = lo, to = hi;
                    if (c.Inside) Range(c.B, c.C, c.Vbb, c.Vbc, c.Vcc, cut, ref from, ref to);
                    a.Open = (to - from) / (hi - lo);
                    if (c.Chance < 1 - Sure && c.Gap >= WorthIt)
                    {
                        a.Clear = true;
                        a.Edge = !c.Inside;
                        if (a.Edge) { if (c.Best == lo) to = (lo + hi) / 2; else from = (lo + hi) / 2; }
                        else { from = Math.Max(lo, from - Skew); to = Math.Min(hi, to + Skew); }
                        a.BestCm360 = current * Math.Exp(c.Best); a.LowCm360 = current * Math.Exp(from); a.HighCm360 = current * Math.Exp(to);
                    }

                    // Would it still get better at the point where all the others together are at their best?
                    double[] rest = new double[l.Count], share = new double[l.Count];
                    Sum(j, rest, share);
                    Curve o = Parabola(Take(l, test, current, now, rest, share));
                    if (o == null || o.Free < 2 || !o.Inside || o.Chance > 0.01) continue;
                    double top = -o.B / (2 * o.C), db = 1 / (2 * o.C), dc = o.B / (2 * o.C * o.C);
                    double vt = db * db * o.Vbb - 2 * db * dc * o.Vbc + dc * dc * o.Vcc;
                    double slope = c.B + 2 * c.C * top, v = c.Vbb + 4 * top * c.Vbc + 4 * top * top * c.Vcc + 4 * c.C * c.C * vt;
                    a.Against = v > 0 ? slope / Math.Sqrt(v) : 0;
                    if (Math.Abs(a.Against) > t && Math.Abs(c.Best - top) > 2 * Skew && c.Best > top == a.Against > 0) a.Pull = a.Against > 0 ? 1 : -1;
                }
            }

            static string Names(List<SensAspect> l)
            {
                string s = "";
                for (int i = 0; i < l.Count; i++) s += (i == 0 ? "" : i == l.Count - 1 ? " and " : ", ") + (i == 0 ? l[i].Name : l[i].Name.ToLowerInvariant());
                return s;
            }

            /// <summary>Empty when nothing disagrees.</summary>
            public static string PullText(SensResult r)
            {
                List<SensAspect> fast = r.Aspects.FindAll(delegate(SensAspect a) { return a.Pull < 0; }), slow = r.Aspects.FindAll(delegate(SensAspect a) { return a.Pull > 0; });
                if (fast.Count + slow.Count == 0) return "";
                double f = 0, s = 0;
                foreach (SensAspect a in fast) f += a.Weight;
                foreach (SensAspect a in slow) s += a.Weight;
                bool both = fast.Count > 0 && slow.Count > 0;
                string t = both
                    ? FindingWriter.F(" {0}: better with a faster sensitivity. {1}: better with a slower one.", Names(fast), Names(slow))
                    : FindingWriter.F(" {0}: better with a {1} sensitivity than everything else.", Names(fast.Count > 0 ? fast : slow), fast.Count > 0 ? "faster" : "slower");
                if (r.Flat) return t;
                return t + (both
                    ? FindingWriter.F(" {0:0} cm is the compromise: the first make up {1:0} % of the score in your game, the second {2:0} %, and the rest wants the middle.", r.BestCm360, f, s)
                    : FindingWriter.F(" That is {0:0} % of the score in your game, so {1:0} cm loses least overall.", f + s, r.BestCm360));
            }
        }
    }
}
