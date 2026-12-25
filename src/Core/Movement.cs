// The shape of the way from the start to the target: how it bends, how long it is, how the speed rises and falls.
// Only targets that stand still: the way to a moving one is bent by the target, not by the hand.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    /// <summary>
    /// One flick, turned so that it runs from left to right and scaled to the length 1. Flicks to the left are mirrored, not
    /// turned over, so up stays up on the screen. For flicks straight up and down, "up" means to the right on the screen.
    /// </summary>
    public sealed class Move
    {
        public double Distance, Direction;
        /// <summary>0 right, 1 up right, 2 up ... 7 down right. Near, medium, wide.</summary>
        public int Sector, Band;
        /// <summary>Target radius as a share of the distance.</summary>
        public double Size;
        /// <summary>Height above the straight line to the target at Movement.Points places along it; NaN where it never got.</summary>
        public float[] Path;
        /// <summary>The same for the first movement alone, against the line between its own two ends: only the bend, not the miss.</summary>
        public float[] Bow;
        /// <summary>Speed as a share of the peak, over the time of the first movement.</summary>
        public float[] Speed;
        /// <summary>How far it bends as a share of its length, up positive. From all of Bow, so no single point decides.</summary>
        public double Bend;
        /// <summary>First direction, in degrees above the straight line to the target.</summary>
        public double StartDeg;
        /// <summary>Way travelled until the hit, against the straight line; and the part of it after the first movement.</summary>
        public double Length, CorrectionShare;
        public double UpMs, DownMs, PauseMs, HitMs;
        public int Peaks;
        public bool Missed;
    }

    /// <summary>Flicks that belong together, such as all to the upper left.</summary>
    public sealed class MoveGroup
    {
        public int Count;
        /// <summary>Median way and its middle half, NaN where fewer than half of the flicks got. Null with too few flicks.</summary>
        public float[] Mid, Lo, Hi;
        /// <summary>Largest bend of the typical way (share of the length, up positive), and where along the way it is, 0..1.</summary>
        public double Bow, BowAt;
        public double StartDeg;
        /// <summary>Large enough to see, and far more than chance.</summary>
        public bool Clear;
        /// <summary>Up means right on the screen.</summary>
        public bool Upright;
    }

    public sealed class MoveFinding
    {
        public string Title, Detail;
        /// <summary>It costs this player measurable time or hits. Otherwise it is only a description.</summary>
        public bool Costs;
        /// <summary>Only when it costs something.</summary>
        public string TrainScenarioId;
    }

    /// <summary>One run, for the trend.</summary>
    public sealed class MoveRun
    {
        public DateTime When;
        public string ScenarioId;
        public List<Move> Moves = new List<Move>();
        /// <summary>Left out: the target moved / shot in passing, too short or given up.</summary>
        public int Moving, Other;
    }

    public sealed class MovementResult
    {
        public int Count, Moving, Other;
        /// <summary>All sideways and slanted flicks, or the upright ones in a drill that has hardly any others.</summary>
        public MoveGroup All = new MoveGroup();
        public MoveGroup[] Directions, Distances;
        public float[] Speed, SpeedLo, SpeedHi;
        /// <summary>Medians over all flicks, sizes as shares.</summary>
        public double Bend, Length, CorrectionShare, UpMs, DownMs, Spread;
        public double Peaks;
        /// <summary>Share of flicks that stop on the way, and how long those stops are together.</summary>
        public double PauseShare, PauseMs;
        public List<MoveFinding> Findings = new List<MoveFinding>();
        public bool Enough { get { return Count >= Movement.Least; } }
    }

    public static class Movement
    {
        /// <summary>Places along the way, both ends included.</summary>
        public const int Points = 41;
        public const int Least = 12;                // flicks for any statement
        public const int LeastGroup = 6;            // for a typical way of one direction
        const int LeastClaim = 10, LeastCost = 30;
        const double Seen = 0.04;                   // a smaller bend cannot be told from a straight line by eye
        const double Ms = 0.001;

        /// <summary>Drills whose flicks go to targets that stand still. The sensitivity test is left out: it changes the hand.</summary>
        public static bool Fits(string scenarioId)
        {
            Drill d = Drills.Get(scenarioId);
            return d != null && !Drills.IsTest(scenarioId) && !d.Info.IsTracking && !d.Moves && !d.AnyClick;
        }

        // ---- one run ----

        public static MoveRun Read(RunRecord run, RunAnalysis a)
        {
            MoveRun m = new MoveRun();
            m.When = run.StartedUtc; m.ScenarioId = run.ScenarioId;
            if (a == null || a.Flicks.Count == 0) return m;
            Dictionary<int, TargetTrack> byId = new Dictionary<int, TargetTrack>();
            foreach (TargetTrack t in run.Targets) byId[t.Id] = t;
            Analyzer.Path p = null;
            foreach (FlickResult f in a.Flicks)
            {
                TargetTrack t;
                if (!byId.TryGetValue(f.TargetId, out t)) { m.Other++; continue; }
                if (t.Points.Count > 1) { m.Moving++; continue; }
                if (p == null) p = Analyzer.Resample(run);
                Move v = p == null || !f.Killed || Reports(run, f) < 8 ? null : One(p, f);
                if (v == null) m.Other++; else m.Moves.Add(v);
            }
            return m;
        }

        /// <summary>Mouse reports in the first movement.</summary>
        static int Reports(RunRecord run, FlickResult f) { return After(run.Samples, f.PrimaryEndT) - After(run.Samples, f.MoveStartT); }

        static int After(List<AimSample> s, double t)
        {
            int lo = 0, hi = s.Count;
            while (lo < hi) { int mid = (lo + hi) / 2; if (s[mid].T <= t) lo = mid + 1; else hi = mid; }
            return lo;
        }

        static Move One(Analyzer.Path p, FlickResult f)
        {
            int i0 = (int)Math.Round(f.MoveStartT / Ms), i1 = (int)Math.Round(f.PrimaryEndT / Ms), i2 = Math.Min(p.N - 1, (int)Math.Floor(f.EndT / Ms));
            i1 = Math.Min(i1, i2);
            if (i0 < 0 || i1 - i0 < 30) return null;
            double cos = Geo.Cos(f.TargetPitch);
            double dx = (f.TargetYaw - p.Sx[i0]) * cos, dy = f.TargetPitch - p.Sy[i0], d = Math.Sqrt(dx * dx + dy * dy);
            if (d < 2 * f.TargetRadius || d < 0.5) return null;

            int n = i2 - i0 + 1, first = i1 - i0;
            double[] x = new double[n], y = new double[n], v = new double[n];
            double peak = 0;
            int top = 0;
            for (int i = 0; i < n; i++)
            {
                int k = i0 + i, a = Math.Max(0, k - 1), b = Math.Min(p.N - 1, k + 1);
                x[i] = (p.Sx[k] - p.Sx[i0]) * cos; y[i] = p.Sy[k] - p.Sy[i0];
                double vx = (p.Sx[b] - p.Sx[a]) * cos / ((b - a) * Ms), vy = (p.Sy[b] - p.Sy[a]) / ((b - a) * Ms);
                v[i] = Math.Sqrt(vx * vx + vy * vy);
                if (i <= first && v[i] > peak) { peak = v[i]; top = i; }
            }
            // Shot in passing before: the hand was still under way, so there is no start to measure from.
            if (v[0] > 0.25 * peak) return null;

            Move m = new Move();
            m.Distance = d;
            double dir = Math.Atan2(dy, dx) / Geo.Rad;
            m.Direction = dir < 0 ? dir + 360 : dir;
            m.Sector = (int)Math.Floor((m.Direction + 22.5) / 45) % 8;
            m.Band = d < SensScore.SmallDeg ? 0 : d <= SensScore.WideDeg ? 1 : 2;
            m.Size = f.TargetRadius / d;
            // Left of the way is up when it goes right, and down when it goes left.
            double side = m.Sector == 2 ? -1 : m.Sector == 6 ? 1 : dx >= 0 ? 1 : -1;
            m.Path = Along(x, y, n, dx, dy, side, false);
            m.Bow = Along(x, y, first + 1, x[first], y[first], side, true);
            if (m.Bow == null) return null;
            double sum = 0;
            foreach (float b in m.Bow) sum += b;
            m.Bend = sum / (Points - 1) * Math.PI / 2;      // an arc is this much higher than its average
            const int at = (Points - 1) / 10;
            if (float.IsNaN(m.Path[at])) return null;
            m.StartDeg = Math.Atan2(m.Path[at], (double)at / (Points - 1)) / Geo.Rad;

            double one = 0, rest = 0;
            for (int i = 1; i < n; i++)
            {
                double l = Math.Sqrt((x[i] - x[i - 1]) * (x[i] - x[i - 1]) + (y[i] - y[i - 1]) * (y[i] - y[i - 1]));
                if (i <= first) one += l; else rest += l;
            }
            double straight = Math.Sqrt(x[n - 1] * x[n - 1] + y[n - 1] * y[n - 1]);
            if (straight < 0.3 * d) return null;
            m.Length = Math.Max(1, (one + rest) / straight);
            m.CorrectionShare = rest / (one + rest);

            m.Speed = new float[Points];
            for (int k = 0; k < Points; k++)
            {
                double q = (double)first * k / (Points - 1);
                int i = Math.Min(first - 1, (int)q);
                m.Speed[k] = (float)((v[i] + (v[i + 1] - v[i]) * (q - i)) / peak);
            }
            m.UpMs = top; m.DownMs = first - top; m.HitMs = n - 1;
            m.Missed = f.Misses > 0;

            // Humps in the speed that stand out from the dips around them, and standing still before the target is reached
            double floor = Math.Max(6, 0.05 * peak), low = 0, high = 0;
            int onTarget = Math.Max(first, n - 1 - (int)f.HesitationMs), still = 0;
            for (int i = 0; i < n; i++)
            {
                if (high == 0) { low = Math.Min(low, v[i]); if (v[i] > low + floor) high = v[i]; }
                else if (v[i] > high) high = v[i];
                else if (v[i] < high - floor && v[i] < 0.7 * high) { m.Peaks++; high = 0; low = v[i]; }
                bool rests = i > top && i < onTarget && v[i] < Math.Max(3, 0.03 * peak);
                if (rests) still++;
                if (!rests || i == n - 1) { if (still >= 30) m.PauseMs += still; still = 0; }
            }
            if (high > 0) m.Peaks++;
            return m;
        }

        /// <summary>Height over the line from the start to (ex, ey) where the way first passes each place along it.</summary>
        static float[] Along(double[] x, double[] y, int n, double ex, double ey, double side, bool whole)
        {
            double l2 = ex * ex + ey * ey;
            if (l2 < 0.04) return null;
            float[] r = new float[Points];
            double s0 = 0, h0 = 0;
            int k = 1;
            for (int i = 1; i < n && k < Points; i++)
            {
                double s = (x[i] * ex + y[i] * ey) / l2, h = (y[i] * ex - x[i] * ey) / l2 * side;
                for (; k < Points && s >= (double)k / (Points - 1) - 1e-9; k++)
                {
                    double f = s > s0 ? ((double)k / (Points - 1) - s0) / (s - s0) : 1;
                    r[k] = (float)(h0 + (h - h0) * Math.Max(0, Math.Min(1, f)));
                }
                if (s > s0) { s0 = s; h0 = h; }
            }
            for (; k < Points; k++) r[k] = whole ? 0 : float.NaN;
            return r;
        }

        // ---- all together ----

        public static MovementResult Analyze(IEnumerable<MoveRun> runs)
        {
            MovementResult r = new MovementResult();
            List<Move> all = new List<Move>();
            foreach (MoveRun m in runs) { all.AddRange(m.Moves); r.Moving += m.Moving; r.Other += m.Other; }
            r.Count = all.Count;
            List<Move>[] dir = new List<Move>[8], dist = new List<Move>[3];
            for (int i = 0; i < 8; i++) { int k = i; dir[i] = all.FindAll(delegate(Move m) { return m.Sector == k; }); }
            List<Move> upright = all.FindAll(Upright), level = all.FindAll(delegate(Move m) { return !Upright(m); });
            bool turned = level.Count < Least && upright.Count > level.Count;
            List<Move> main = turned ? upright : level;
            for (int i = 0; i < 3; i++) { int k = i; dist[i] = main.FindAll(delegate(Move m) { return m.Band == k; }); }
            r.All = Group(main, turned);
            r.Directions = new MoveGroup[8]; r.Distances = new MoveGroup[3];
            for (int i = 0; i < 8; i++) r.Directions[i] = Group(dir[i], i == 2 || i == 6);
            for (int i = 0; i < 3; i++) r.Distances[i] = Group(dist[i], turned);
            if (all.Count == 0) return r;

            r.Bend = Median(all, delegate(Move m) { return Math.Abs(m.Bend); });
            r.Length = Median(all, delegate(Move m) { return m.Length; });
            r.CorrectionShare = Median(all, delegate(Move m) { return m.CorrectionShare; });
            r.UpMs = Median(all, delegate(Move m) { return m.UpMs; });
            r.DownMs = Median(all, delegate(Move m) { return m.DownMs; });
            foreach (Move m in all) r.Peaks += (double)m.Peaks / all.Count;
            List<Move> stops = all.FindAll(delegate(Move m) { return m.PauseMs > 0; });
            r.PauseShare = (double)stops.Count / all.Count;
            r.PauseMs = Median(stops, delegate(Move m) { return m.PauseMs; });
            r.Spread = Spread(all, dir);
            Quartiles(all, delegate(Move m) { return m.Speed; }, out r.SpeedLo, out r.Speed, out r.SpeedHi);
            if (r.Enough) Findings(r, main, dir, dist);
            return r;
        }

        static bool Upright(Move m) { return m.Sector == 2 || m.Sector == 6; }

        static double Median(List<Move> l, Func<Move, double> of)
        {
            List<double> v = new List<double>(l.Count);
            foreach (Move m in l) v.Add(of(m));
            return Analyzer.Median(v);
        }

        /// <summary>Middle and quarters at every place; NaN where fewer than half have a value.</summary>
        static void Quartiles(List<Move> l, Func<Move, float[]> of, out float[] lo, out float[] mid, out float[] hi)
        {
            lo = new float[Points]; mid = new float[Points]; hi = new float[Points];
            List<float> v = new List<float>(l.Count);
            for (int k = 0; k < Points; k++)
            {
                v.Clear();
                foreach (Move m in l) { float a = of(m)[k]; if (!float.IsNaN(a)) v.Add(a); }
                if (v.Count == 0 || v.Count * 2 < l.Count) { lo[k] = mid[k] = hi[k] = float.NaN; continue; }
                v.Sort();
                lo[k] = Rank(v, 0.25); mid[k] = Rank(v, 0.5); hi[k] = Rank(v, 0.75);
            }
        }

        static float Rank(List<float> sorted, double share)
        {
            double at = share * (sorted.Count - 1);
            int i = Math.Min(sorted.Count - 1, (int)at), j = Math.Min(sorted.Count - 1, i + 1);
            return (float)(sorted[i] + (sorted[j] - sorted[i]) * (at - i));
        }

        static MoveGroup Group(List<Move> l, bool upright)
        {
            MoveGroup g = new MoveGroup();
            g.Count = l.Count; g.Upright = upright;
            if (l.Count < LeastGroup) return g;
            Quartiles(l, delegate(Move m) { return m.Path; }, out g.Lo, out g.Mid, out g.Hi);
            float[] lo, mid, hi;
            Quartiles(l, delegate(Move m) { return m.Bow; }, out lo, out mid, out hi);
            int top = 0;
            for (int k = 1; k < Points; k++) if (Math.Abs(mid[k]) > Math.Abs(mid[top])) top = k;
            g.Bow = mid[top];
            // Near its top an arc is flat, so take the middle of everything above nine tenths.
            int from = top, to = top;
            while (from > 0 && mid[from - 1] / mid[top] > 0.9) from--;
            while (to < Points - 1 && mid[to + 1] / mid[top] > 0.9) to++;
            g.BowAt = (from + to) / 2.0 / (Points - 1);
            g.StartDeg = Median(l, delegate(Move m) { return m.StartDeg; });
            int same = 0;
            foreach (Move m in l) if (m.Bend * g.Bow > 0) same++;
            g.Clear = l.Count >= LeastClaim && Math.Abs(g.Bow) >= Seen && same >= 0.7 * l.Count
                && Math.Abs(Mean(l) / Error(l)) > Limit(l.Count - 1);
            return g;
        }

        static double Mean(List<Move> l) { double s = 0; foreach (Move m in l) s += m.Bend / l.Count; return s; }
        static double Error(List<Move> l)
        {
            double a = Mean(l), s = 0;
            foreach (Move m in l) s += (m.Bend - a) * (m.Bend - a);
            return Math.Sqrt(Math.Max(1e-12, s / (l.Count - 1) / l.Count));
        }

        /// <summary>Student's t that chance exceeds once in a thousand times, because a dozen questions are asked at once.</summary>
        static double Limit(double free)
        {
            const double z = 3.2905, z3 = z * z * z, z5 = z3 * z * z;
            return z + (z3 + z) / (4 * free) + (5 * z5 + 16 * z3 + 3 * z) / (96 * free * free);
        }

        /// <summary>How far a flick usually is from the typical way of its own direction, as a share of its length.</summary>
        static double Spread(List<Move> all, List<Move>[] dir)
        {
            float[][] typical = new float[8][];
            float[] lo, hi;
            for (int i = 0; i < 8; i++) if (dir[i].Count >= LeastGroup) Quartiles(dir[i], delegate(Move m) { return m.Bow; }, out lo, out typical[i], out hi);
            List<double> v = new List<double>();
            foreach (Move m in all)
            {
                float[] t = typical[m.Sector];
                if (t == null) continue;
                double s = 0;
                for (int k = 0; k < Points; k++) s += (m.Bow[k] - t[k]) * (m.Bow[k] - t[k]) / Points;
                // The typical way was made from these flicks too and lies closer to them than to new ones.
                int n = dir[m.Sector].Count;
                v.Add(Math.Sqrt(s * n / (n - 1)));
            }
            return Analyzer.Median(v);
        }

        // ---- words ----

        static readonly string[] To = { "to the right", "to the upper right", "straight up", "to the upper left", "to the left", "to the lower left", "straight down", "to the lower right" };
        static readonly string[] Far = { "Short flicks", "Medium flicks", "Wide flicks" };

        /// <summary>Which way a bend goes on the screen, such as "upwards".</summary>
        public static string Side(double bow, bool upright)
        {
            return upright ? (bow > 0 ? "to the right" : "to the left") : bow > 0 ? "upwards" : "downwards";
        }

        static void Findings(MovementResult r, List<Move> main, List<Move>[] dir, List<Move>[] dist)
        {
            if (r.All.Clear) Tell(r, r.All.Upright ? "Your upright flicks" : "Your flicks", r.All, main);
            // A direction or distance is only worth a word when it is not just more of the same.
            for (int i = 2; i >= 0; i--)
                if (r.Distances[i].Clear && Differs(dist[i], main)) { Tell(r, Far[i], r.Distances[i], dist[i]); if (!r.All.Clear) return; break; }
            List<KeyValuePair<double, Action>> more = new List<KeyValuePair<double, Action>>();
            for (int i = 0; i < 8; i++)
            {
                int k = i;
                bool inMain = (i == 2 || i == 6) == r.All.Upright;
                if (r.Directions[i].Clear && (!r.All.Clear || !inMain || Differs(dir[i], main)))
                    more.Add(new KeyValuePair<double, Action>(Math.Abs(r.Directions[i].Bow), delegate { Tell(r, "Flicks " + To[k], r.Directions[k], dir[k]); }));
            }
            more.Sort(delegate(KeyValuePair<double, Action> a, KeyValuePair<double, Action> b) { return b.Key.CompareTo(a.Key); });
            for (int i = 0; i < more.Count && i < 2; i++) more[i].Value();
        }

        /// <summary>Does this part bend clearly differently from the rest?</summary>
        static bool Differs(List<Move> part, List<Move> whole)
        {
            HashSet<Move> own = new HashSet<Move>(part);
            List<Move> rest = whole.FindAll(delegate(Move m) { return !own.Contains(m); });
            if (rest.Count < LeastClaim || part.Count < LeastClaim) return false;
            double a = Error(part), b = Error(rest), d = Math.Abs(Mean(part) - Mean(rest));
            return d >= Seen && d / Math.Sqrt(a * a + b * b) > Limit(Math.Min(part.Count, rest.Count) - 1);
        }

        static void Tell(MovementResult r, string who, MoveGroup g, List<Move> own)
        {
            MoveFinding f = new MoveFinding();
            f.Title = who + " bow " + Side(g.Bow, g.Upright);
            f.Detail = FindingWriter.F("By {0:0} % of the way, most of all {1}, in {2} flicks.", 100 * Math.Abs(g.Bow),
                g.BowAt < 0.4 ? "early on" : g.BowAt > 0.6 ? "towards the end" : "in the middle", g.Count);
            double ms, misses;
            if (own.Count < LeastCost)
                f.Detail += " A slight curve is normal for a hand. Whether it costs you anything needs more flicks.";
            else if (Cost(own, out ms, out misses))
            {
                f.Costs = true;
                f.Detail += ms > 0 ? FindingWriter.F(" Your most bent flicks took {0:0} ms longer than equally far straight ones", ms) : " Your most bent flicks";
                if (misses > 0) f.Detail += FindingWriter.F("{0} missed first in {1:0} % more cases", ms > 0 ? " and" : "", 100 * misses);
                f.Detail += ".";
                int far = 0;
                foreach (Move m in own) far += m.Band - 1;
                f.TrainScenarioId = g.Upright ? "flick_vertical" : far < -0.4 * own.Count ? "micro" : "wide_flick";
            }
            else f.Detail += " A slight curve is normal for a hand, and yours shows no measurable cost.";
            r.Findings.Add(f);
        }

        /// <summary>
        /// Do the more bent flicks take longer or miss more often? Compared within the same direction and with distance and size
        /// taken out, so that far targets do not make bends look slow. ms, misses: most bent third against the straightest,
        /// 0 when there is no clear difference.
        /// </summary>
        internal static bool Cost(List<Move> l, out double ms, out double misses)
        {
            ms = misses = 0;
            int n = l.Count, groups = 0;
            double[] x = new double[n], id = new double[n], time = new double[n], miss = new double[n];
            for (int i = 0; i < n; i++)
            {
                x[i] = Math.Abs(l[i].Bend); id[i] = Math.Log(1 / l[i].Size + 1, 2);
                time[i] = Math.Log(l[i].HitMs); miss[i] = l[i].Missed ? 1 : 0;
            }
            for (int s = 0; s < 8; s++)
            {
                List<int> g = new List<int>();
                for (int i = 0; i < n; i++) if (l[i].Sector == s) g.Add(i);
                if (g.Count == 0) continue;
                groups++;
                foreach (double[] v in new double[][] { x, id, time, miss })
                {
                    double a = 0;
                    foreach (int i in g) a += v[i] / g.Count;
                    foreach (int i in g) v[i] -= a;
                }
            }
            Without(x, id); Without(time, id); Without(miss, id);
            int free = n - groups - 2;
            if (free < LeastCost / 2) return false;
            int[] order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            Array.Sort(order, delegate(int a, int b) { int c = x[a].CompareTo(x[b]); return c != 0 ? c : a.CompareTo(b); });
            double typical = Median(l, delegate(Move m) { return m.HitMs; });
            if (Slope(x, time, free) > Limit(free)) ms = typical * (Math.Exp(Thirds(order, time)) - 1);
            if (ms < Math.Max(20, 0.05 * typical)) ms = 0;
            if (Slope(x, miss, free) > Limit(free)) misses = Thirds(order, miss);
            if (misses < 0.1) misses = 0;
            return ms > 0 || misses > 0;
        }

        static double Thirds(int[] order, double[] v)
        {
            int k = order.Length / 3;
            double d = 0;
            for (int i = 0; i < k; i++) d += (v[order[order.Length - 1 - i]] - v[order[i]]) / k;
            return d;
        }

        static double Dot(double[] a, double[] b) { double s = 0; for (int i = 0; i < a.Length; i++) s += a[i] * b[i]; return s; }
        static void Without(double[] v, double[] by)
        {
            double bb = Dot(by, by);
            if (bb < 1e-12) return;
            double k = Dot(v, by) / bb;
            for (int i = 0; i < v.Length; i++) v[i] -= k * by[i];
        }

        /// <summary>Student's t of the slope of y over x; both already without their averages.</summary>
        static double Slope(double[] x, double[] y, double free)
        {
            double xx = Dot(x, x), xy = Dot(x, y), yy = Dot(y, y);
            if (xx < 1e-12 || yy < 1e-12) return 0;
            double left = Math.Max(1e-12, yy - xy * xy / xx);
            return xy / xx / Math.Sqrt(left / free / xx);
        }
    }
}
