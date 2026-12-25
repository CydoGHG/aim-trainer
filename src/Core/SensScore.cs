// The parts of a sensitivity round: fixed scales, and how much each counted in rounds from before the scenarios (SensScenarios.cs).
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    internal static class SensScore
    {
        public const double SmallDeg = 8, WideDeg = 18;
        public const int Kinds = 13;
        const int MinFlicks = 4, MinGroup = 3;

        /// <summary>
        /// Percent, in the order of List. Landing and corrections nearly always move together (0.96 in simulated rounds),
        /// as do time on target and distance (0.82), so each pair shares what one part would get. Steady and Turns are
        /// shown but do not count: over 25 seconds they are mostly chance. First shots count little for the same reason: each is
        /// only yes or no, and what makes them miss is in the landing already.
        /// Shaking favours slow and lag fast sensitivities, whoever plays, so neither may weigh much more than the other.
        /// </summary>
        static readonly double[] Precise = { 20, 8, 15, 15, 6, 5, 0, 12, 6, 6, 7, 0 };
        static readonly double[] Between = { 17, 6, 12, 11, 5, 4, 0, 16, 9, 10, 10, 0 };
        static readonly double[] Following = { 13, 4, 9, 9, 4, 3, 0, 20, 12, 13, 13, 0 };

        internal static double[] Weights(GameId g)
        {
            switch (g)
            {
                case GameId.Apex: case GameId.Overwatch2: return Following;
                case GameId.Fortnite: return Between;
                default: return Precise;        // Valorant, CS2, R6
            }
        }

        internal static float[] List(SensParts p)
        {
            return new float[] { p.Speed, p.FirstShot, p.Landing, p.Corrections, p.Balance, p.Straight, p.Steady,
                p.OnTarget, p.TrackError, p.Lag, p.Shake, p.Turns, p.Line };
        }

        internal static SensParts Pack(double[] v)
        {
            SensParts p = new SensParts();
            p.Speed = (float)v[0]; p.FirstShot = (float)v[1]; p.Landing = (float)v[2]; p.Corrections = (float)v[3];
            p.Balance = (float)v[4]; p.Straight = (float)v[5]; p.Steady = (float)v[6];
            p.OnTarget = (float)v[7]; p.TrackError = (float)v[8]; p.Lag = (float)v[9]; p.Shake = (float)v[10]; p.Turns = (float)v[11]; p.Line = (float)v[12];
            return p;
        }

        /// <summary>0..100, or 0 when nothing was measured.</summary>
        public static double Total(SensParts p, GameId game)
        {
            double[] w = Weights(game);
            float[] v = List(p);
            double sum = 0, all = 0;
            for (int i = 0; i < w.Length; i++) if (v[i] >= 0) { sum += w[i] * v[i]; all += w[i]; }
            return all > 0 ? sum / all : 0;
        }

        /// <summary>The same with the weights of one scenario.</summary>
        public static double Total(SensParts p, double[] w)
        {
            float[] v = List(p);
            double sum = 0, all = 0;
            for (int i = 0; i < w.Length; i++) if (v[i] >= 0 && w[i] > 0) { sum += w[i] * v[i]; all += w[i]; }
            return all > 0 ? sum / all : 0;
        }

        /// <summary>A round on its own. Fit does the same, but also fills what one round lacks from the other rounds of its test.</summary>
        public static double Total(SensPoint p, GameId game)
        {
            if (p.Sections == null) return p.Parts == null ? p.Score : Total(p.Parts, game);
            double[] w = SensScenarios.Weights(game);
            double sum = 0, all = 0;
            for (int j = 0; j < SensScenarios.All.Length; j++)
            {
                SensParts q = Find(p, SensScenarios.All[j].Id);
                double v = q == null ? 0 : Total(q, SensScenarios.All[j].Parts);
                if (v > 0) { sum += w[j] * v; all += w[j]; }
            }
            return all > 0 ? sum / all : 0;
        }

        public static SensParts Find(SensPoint p, string id)
        {
            foreach (SensSection s in p.Sections) if (s.Id == id) return s.Parts;
            return null;
        }

        /// <summary>For files: every number on its scale. Scenarios of a newer version may be in it.</summary>
        public static bool Sound(List<SensSection> l)
        {
            foreach (SensSection s in l)
            {
                if (s == null || s.Id == null || s.Parts == null) return false;
                foreach (float v in List(s.Parts)) if (!(v == -1 || (v >= 0 && v <= 100))) return false;
            }
            return l.Count > 0;
        }

        /// <summary>100 at nothing, 50 at half, 25 at twice that.</summary>
        static double Fall(double v, double half) { return 100 * Math.Pow(2, -Math.Max(0, v) / half); }

        public static SensPoint Measure(RunRecord run, RunAnalysis a)
        {
            SensPoint p = new SensPoint();
            p.WhenUtc = run.StartedUtc;
            p.Cm360 = run.Cm360;
            p.OvershootPct = a.OvershootPct;
            p.UndershootPct = a.UndershootPct;
            p.Mode = run.Mode == "sens" || run.Mode == "refine" ? run.Mode : null;
            p.Game = run.Game;
            p.Parts = new SensParts();
            Flicks(a.Flicks, p.Parts, MinFlicks);
            p.SmallScore = Part(a.Flicks.FindAll(delegate(FlickResult f) { return f.DistanceDeg < SmallDeg; }), run.Game);
            p.WideScore = Part(a.Flicks.FindAll(delegate(FlickResult f) { return f.DistanceDeg > WideDeg; }), run.Game);
            List<FlickResult> wide = a.Flicks.FindAll(delegate(FlickResult f) { return f.DistanceDeg > WideDeg && f.Killed; });
            if (wide.Count >= MinGroup) { double s = 0; foreach (FlickResult f in wide) s += f.PrimaryMs; p.WideMs = (float)(s / wide.Count); }
            if (a.Tracking != null) p.ShakeDegS = a.Tracking.ShakeDegS;
            Tracking(run, a.Tracking, p.Parts);
            p.Score = Total(p.Parts, run.Game);
            List<RunRecord> cut = SensScenarios.Cut(run);
            if (cut.Count == 0) return p;
            p.Seed = run.Seed;
            p.Sections = new List<SensSection>();
            foreach (RunRecord r in cut)
            {
                SensSection s = new SensSection();
                s.Id = r.ScenarioId.Substring(r.ScenarioId.IndexOf('_') + 1);
                s.Parts = new SensParts();
                RunAnalysis b = Analyzer.Analyze(r);
                if (b.Tracking == null) Flicks(b.Flicks, s.Parts, 2);
                else
                {
                    Tracking(r, b.Tracking, s.Parts);
                    if (s.Id == "head") s.Parts.Line = OffLine(r);
                }
                p.Sections.Add(s);
            }
            p.Score = Total(p, run.Game);
            return p;
        }

        static void Tracking(RunRecord run, TrackingResult t, SensParts p)
        {
            if (t == null || !(t.MeanErrorDeg > 0)) return;
            double r = 0;
            int n = 0;
            foreach (TargetTrack k in run.Targets) if (k.Points.Count > 1) { r += k.RadiusDeg; n++; }
            p.OnTarget = (float)Scoring.TrackSkill(0.5, t.OnTargetPct);
            if (n > 0) p.TrackError = (float)Fall(t.MeanErrorDeg / (r / n), 1);
            if (t.LagMs != 0) p.Lag = (float)Fall(Math.Abs(t.LagMs), 150);
            if (t.ShakeDegS > 0) p.Shake = (float)Fall(t.ShakeDegS, 10);
            if (t.TurnReactionMs > 0) p.Turns = (float)Fall(t.TurnReactionMs, 250);
        }

        /// <summary>How well the aim keeps the height of the head: 50 when it is half a head off on average.</summary>
        static float OffLine(RunRecord r)
        {
            double sum = 0;
            int n = 0, j = 0;
            TargetTrack t = r.Targets.Count > 0 ? r.Targets[0] : null;
            if (t == null) return -1;
            foreach (TargetPoint p in t.Points)
            {
                if (p.T < 0.5) continue;        // getting there
                while (j + 1 < r.Samples.Count && r.Samples[j + 1].T <= p.T) j++;
                sum += Math.Abs(r.Samples[j].Pitch - p.Pitch) / t.RadiusDeg;
                n++;
            }
            return n == 0 ? -1 : (float)Fall(sum / n, 0.5);
        }

        static float Part(List<FlickResult> l, GameId game)
        {
            SensParts p = new SensParts();
            Flicks(l, p, MinGroup);
            p.Balance = -1;     // jumps in steps of 20 with so few
            return (float)Total(p, game);
        }

        static void Flicks(List<FlickResult> l, SensParts p, int least)
        {
            double bits = 0, secs = 0, first = 0, land = 0, corr = 0, straight = 0, m = 0, v = 0;
            int kills = 0, over = 0, under = 0;
            foreach (FlickResult f in l)
            {
                double size = f.TargetRadius + 0.03 * f.DistanceDeg;
                land += Fall(Math.Sqrt(f.AlongErrorDeg * f.AlongErrorDeg + f.AcrossErrorDeg * f.AcrossErrorDeg) / size, 1);
                if (f.Class == FlickClass.Overshoot) over++; else if (f.Class == FlickClass.Undershoot) under++;
                corr += Fall(f.Corrections + f.CorrectionMs / 200, 1.5);
                straight += Math.Max(0, Math.Min(1, (f.PathEfficiency - 0.5) / 0.5));
                if (!f.Killed) continue;
                double b = Math.Log(f.DistanceDeg / (2 * f.TargetRadius) + 1, 2), pace = Math.Log(f.TotalMs / 1000 / (b + 1));
                bits += b; secs += f.TotalMs / 1000;
                if (f.Misses == 0) first++;
                m += pace; v += pace * pace;
                kills++;
            }
            int n = l.Count;
            if (kills < least || secs <= 0) return;
            p.Speed = (float)(100 * (1 - Math.Pow(2, -(bits / secs) / 3.5)));
            p.FirstShot = (float)(100 * first / kills);
            p.Landing = (float)(land / n);
            p.Balance = (float)(100 - 100.0 * Math.Abs(over - under) / n);
            p.Corrections = (float)(corr / n);
            p.Straight = (float)(100 * straight / n);
            m /= kills;
            p.Steady = (float)Fall(Math.Sqrt(Math.Max(0, v / kills - m * m)), 0.35);
        }
    }
}
