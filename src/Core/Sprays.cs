// Spray control: where the bullets of a held trigger go, and what the player did about it.
// The patterns are made by hand to feel like known kinds of rifles. They are approximate and taken from no game.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    /// <summary>Bullet i lands X[i] to the right of and Y[i] above the crosshair, in degrees. The same in every spray.</summary>
    internal sealed class Pattern
    {
        public readonly double PerMinute;
        public readonly float[] X, Y;
        public int Length { get { return X.Length; } }
        public double Gap { get { return 60 / PerMinute; } }

        Pattern(double perMinute, float[] x, float[] y) { PerMinute = perMinute; X = x; Y = y; }

        /// <summary>For RunRecord.Rules: a number for each set of patterns, so that old runs are never read with new ones.</summary>
        public const int Rules = 1;

        /// <summary>Straight up at first, then wide to the right, far to the left and back.</summary>
        public static readonly Pattern Heavy = new Pattern(600,
            new float[] { 0, 0, -0.1f, 0.1f, 0.2f, 0, -0.3f, -0.5f, -0.2f, 0.6f, 1.6f, 2.5f, 3.1f, 3.2f, 2.6f, 1.4f, 0, -1.4f, -2.6f, -3.4f, -3.8f, -3.6f, -3.1f, -2.8f, -2.9f, -2.4f, -1.3f, 0, 0.9f, 1.4f },
            new float[] { 0, 0.35f, 1.1f, 2.1f, 3.3f, 4.5f, 5.7f, 6.8f, 7.7f, 8.3f, 8.6f, 8.8f, 8.9f, 9, 9, 8.9f, 9, 9, 8.8f, 8.7f, 8.8f, 9, 9.1f, 9, 9.1f, 9.2f, 9.2f, 9.1f, 9.2f, 9.2f });

        /// <summary>Climbs less, a small bow to the left, then right and left again.</summary>
        public static readonly Pattern Light = new Pattern(690,
            new float[] { 0, 0, 0.1f, 0.15f, 0, -0.3f, -0.6f, -0.9f, -0.8f, -0.3f, 0.4f, 1.1f, 1.7f, 2.1f, 2.2f, 1.8f, 1.1f, 0.3f, -0.5f, -1.2f, -1.6f, -1.7f, -1.4f, -0.9f, -0.5f },
            new float[] { 0, 0.25f, 0.7f, 1.35f, 2.1f, 2.9f, 3.7f, 4.4f, 5, 5.4f, 5.7f, 5.9f, 6, 6.1f, 6.1f, 6.2f, 6.2f, 6.1f, 6.2f, 6.3f, 6.3f, 6.2f, 6.3f, 6.3f, 6.4f });

        /// <summary>Very quick, climbs slowly and snakes from side to side.</summary>
        public static readonly Pattern Quick = new Pattern(850,
            new float[] { 0, 0.05f, 0.15f, 0.35f, 0.6f, 0.9f, 1.1f, 1.2f, 1, 0.6f, 0, -0.7f, -1.4f, -1.9f, -2.2f, -2.1f, -1.7f, -1.1f, -0.4f, 0.3f, 0.9f, 1.3f, 1.5f, 1.4f, 1, 0.5f, 0, -0.4f, -0.6f, -0.6f },
            new float[] { 0, 0.2f, 0.5f, 0.95f, 1.5f, 2.1f, 2.7f, 3.3f, 3.8f, 4.2f, 4.6f, 4.9f, 5.1f, 5.3f, 5.4f, 5.5f, 5.6f, 5.6f, 5.7f, 5.8f, 5.8f, 5.9f, 6, 6, 6, 6.1f, 6.1f, 6.2f, 6.2f, 6.3f });

        /// <summary>Where bullet i goes with the crosshair at this place.</summary>
        public void Land(int i, float yaw, float pitch, out float toYaw, out float toPitch)
        {
            toYaw = (float)(yaw + X[i] / Geo.Cos(pitch));
            toPitch = pitch + Y[i];
        }
    }

    internal static class SprayJudge
    {
        const int MinShots = 3;                 // sprays that got this far, for an average of one bullet
        const double Off = 0.6;                 // of the target's radius: from here on a bullet counts as drifting

        public static void Judge(RunRecord run, Drill d, RunAnalysis a)
        {
            Pattern p = d.Spray;
            SpraySummary s = a.Spray = new SpraySummary();
            int n = s.Magazine = p.Length;
            s.PerMinute = p.PerMinute;
            s.PatternX = (float[])p.X.Clone(); s.PatternY = (float[])p.Y.Clone();
            s.Shots = new int[n]; s.Hits = new int[n];
            s.OffX = new float[n]; s.OffY = new float[n]; s.HandX = new float[n]; s.HandY = new float[n];
            int left = run.Rounds / n;              // finished sprays; one that was cut off by leaving does not count
            double upNeed = 0, upDid = 0, sideNeed = 0, sideDid = 0;
            int c = 0;
            foreach (TargetTrack t in run.Targets)
            {
                if (left-- == 0) break;
                TargetPoint mid = t.Points[0];
                s.RadiusDeg = t.RadiusDeg;
                SprayResult r = new SprayResult();
                r.TargetId = t.Id; r.StartT = r.EndT = t.EndT;
                while (c < run.Clicks.Count && run.Clicks[c].TargetId < t.Id) c++;
                for (; c < run.Clicks.Count && run.Clicks[c].TargetId == t.Id && r.Fired < n; c++)
                {
                    ClickEvent k = run.Clicks[c];
                    int i = r.Fired++;
                    if (i == 0) r.StartT = k.T;
                    r.EndT = k.T;
                    float x = (float)((k.Yaw - mid.Yaw) * Geo.Cos(mid.Pitch)), y = k.Pitch - mid.Pitch, hx = x - p.X[i], hy = y - p.Y[i];
                    r.X.Add(x); r.Y.Add(y);
                    s.Shots[i]++;
                    if (k.Hit) { s.Hits[i]++; r.Hits++; }
                    s.OffX[i] += x; s.OffY[i] += y; s.HandX[i] += hx; s.HandY[i] += hy;
                    upNeed += p.Y[i] * p.Y[i]; upDid -= hy * p.Y[i];
                    sideNeed += p.X[i] * p.X[i]; sideDid -= hx * p.X[i];
                }
                s.Fired += r.Fired;
                if (r.Fired > 0 && r.Fired < n) s.LetGo++;
                s.Sprays.Add(r);
            }
            for (int i = 0; i < n; i++)
            {
                if (i < SpraySummary.First) { s.FirstShots += s.Shots[i]; s.FirstHits += s.Hits[i]; } else { s.RestShots += s.Shots[i]; s.RestHits += s.Hits[i]; }
                if (s.Shots[i] == 0) continue;
                s.OffX[i] /= s.Shots[i]; s.OffY[i] /= s.Shots[i]; s.HandX[i] /= s.Shots[i]; s.HandY[i] /= s.Shots[i];
            }
            if (upNeed > 20) s.PullPct = (float)(100 * upDid / upNeed);
            if (sideNeed > 20) s.SidePct = (float)(100 * sideDid / sideNeed);
            Drift(s);
        }

        /// <summary>The way a bullet is off on average: 1 right, 2 up, 3 left, 4 down, 0 = near enough.</summary>
        static int Way(SpraySummary s, int i)
        {
            double x = s.OffX[i], y = s.OffY[i];
            if (s.Shots[i] < MinShots || Math.Sqrt(x * x + y * y) < Off * s.RadiusDeg) return 0;
            return Math.Abs(x) > Math.Abs(y) ? (x > 0 ? 1 : 3) : y > 0 ? 2 : 4;
        }

        /// <summary>
        /// Do most sprays go that way there, or was it chance? The bullets of one spray hang together, so each spray counts
        /// once: its average along the direction, against how much the sprays differ.
        /// </summary>
        static bool Clear(SpraySummary s, int from, int to, double x, double y)
        {
            double len = Math.Sqrt(x * x + y * y), sum = 0, sq = 0;
            int n = 0;
            foreach (SprayResult r in s.Sprays)
            {
                double v = 0;
                int end = Math.Min(to, r.Fired);
                if (end <= from) continue;
                for (int i = from; i < end; i++) v += (r.X[i] * x + r.Y[i] * y) / len;
                v /= end - from;
                n++; sum += v; sq += v * v;
            }
            if (n < MinShots || len == 0) return false;
            double mean = sum / n, sd = Math.Sqrt(Math.Max(0, sq / n - mean * mean) * n / (n - 1));
            return mean > 3.5 * sd / Math.Sqrt(n);
        }

        /// <summary>The stretch of bullets that goes furthest to one side, at least three in a row and not by chance.</summary>
        static void Drift(SpraySummary s)
        {
            double worst = 0;
            for (int from = 0; from < s.Magazine; )
            {
                int way = Way(s, from), to = from + 1;
                while (to < s.Magazine && Way(s, to) == way) to++;
                double sum = 0, x = 0, y = 0;
                for (int i = from; i < to; i++) { x += s.OffX[i]; y += s.OffY[i]; sum += Math.Sqrt(s.OffX[i] * s.OffX[i] + s.OffY[i] * s.OffY[i]) - Off * s.RadiusDeg; }
                if (way != 0 && to - from >= 3 && sum > worst && Clear(s, from, to, x, y))
                {
                    worst = sum;
                    s.DriftFrom = from + 1; s.DriftTo = to;
                    s.DriftX = (float)(x / (to - from)); s.DriftY = (float)(y / (to - from));
                }
                from = to;
            }
        }
    }
}
