// Spray drills in the replay: where the bullets went, and the hand against the recoil, for one spray or for all together.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed partial class ReplayScreen
    {
        static readonly string[] sprayViews = { "One spray", "All together" };
        const double GoodSpray = 0.6;       // share of bullets that hit

        /// <summary>Every spray as a flick, so that the strip, the filter and the speed graph work the same. Its first part ends with the first bullet.</summary>
        static List<FlickResult> SprayItems(RunRecord r, RunAnalysis a)
        {
            List<FlickResult> l = new List<FlickResult>();
            foreach (SprayResult q in a.Spray.Sprays)
            {
                TargetTrack k = r.Targets[q.TargetId];
                FlickResult f = new FlickResult();
                f.TargetId = k.Id;
                f.StartT = Math.Max(k.SpawnT, q.StartT - 0.3); f.PrimaryEndT = q.StartT; f.EndT = Math.Max(q.EndT, k.EndT);
                f.TargetYaw = k.Points[0].Yaw; f.TargetPitch = k.Points[0].Pitch; f.TargetRadius = k.RadiusDeg;
                f.Class = q.Hits >= GoodSpray * a.Spray.Magazine ? FlickClass.Clean : q.Fired < 0.8 * a.Spray.Magazine ? FlickClass.Undershoot : FlickClass.OffAxis;
                l.Add(f);
            }
            return l;
        }

        string Explain(SprayResult q)
        {
            if (q.Fired == 0) return "You did not shoot in time.";
            string s = Num.Count(q.Hits, "bullet", "bullets") + " of " + an.Spray.Magazine + " hit.";
            int gone = -1;
            // The first of three in a row that are beside the target
            for (int i = 0, n = 0; i < q.Fired && gone < 0; i++)
            {
                n = Math.Sqrt(q.X[i] * q.X[i] + q.Y[i] * q.Y[i]) > an.Spray.RadiusDeg ? n + 1 : 0;
                if (n == 3) gone = i - 2;
            }
            if (gone == 0) s += " It started beside the target.";
            else if (gone > 0) s += " From bullet " + (gone + 1) + " on it left the target.";
            if (q.Fired < an.Spray.Magazine) s += " You let go after " + Num.Count(q.Fired, "bullet", "bullets") + ".";
            return s;
        }

        static string Side(float x, float y) { return Math.Abs(x) > Math.Abs(y) ? (x > 0 ? "right" : "left") : y > 0 ? "high" : "low"; }

        string ExplainAll()
        {
            SpraySummary s = an.Spray;
            if (s.Fired == 0) return "No spray in this run.";
            if (s.DriftFrom == 0) return "No part of your sprays drifts to one side.";
            return "From bullet " + s.DriftFrom + " to " + s.DriftTo + " your shots land " + Num.F(Math.Max(Math.Abs(s.DriftX), Math.Abs(s.DriftY)), 1) + "\u00B0 too far " + Side(s.DriftX, s.DriftY).Replace("high", "up").Replace("low", "down") + " on average.";
        }

        void SprayNumbers(out string[] names, out string[] vals)
        {
            SpraySummary s = an.Spray;
            if (View == 1)
            {
                names = new string[] { "Sprays", "First " + SpraySummary.First + " bullets", "Later bullets", "Pulled down", "Pulled to the sides", "Let go early" };
                vals = new string[] { s.Sprays.Count.ToString(Num.Inv), s.FirstHits + " of " + s.FirstShots + " hit", s.RestHits + " of " + s.RestShots + " hit",
                    Num.F(s.PullPct, 0) + "% of the recoil", Num.F(s.SidePct, 0) + "% of the swing", s.LetGo.ToString(Num.Inv) };
                return;
            }
            SprayResult q = s.Sprays[selected];
            int first = 0;
            for (int i = 0; i < q.Fired && i < SpraySummary.First; i++) if (Math.Sqrt(q.X[i] * q.X[i] + q.Y[i] * q.Y[i]) <= s.RadiusDeg) first++;
            names = new string[] { "Bullets fired", "Hit", "First " + SpraySummary.First + " bullets", "Top speed" };
            vals = new string[] { q.Fired + " of " + s.Magazine, q.Hits.ToString(Num.Inv), first + " hit", Num.F(vMax, 0) + "\u00B0/s" };
        }

        void SprayView(Ui u, float x, float y, float w, float h)
        {
            const float gap = 12;
            float half = (w - gap) / 2;
            SpraySummary s = an.Spray;
            // Both pictures at the same scale, large enough for the pattern and everything the player did
            float reach = s.RadiusDeg * 1.5f, up = reach, down = reach;
            for (int i = 0; i < s.Magazine; i++)
            {
                reach = Math.Max(reach, Math.Abs(s.PatternX[i]));
                up = Math.Max(up, s.PatternY[i]);
            }
            down = Math.Max(down, up);
            float k = Math.Min((half - 40) / (2 * reach), (h - 100) / (down + 1.6f * s.RadiusDeg));
            SprayPart(u, x, y, half, h, k, true);
            SprayPart(u, x + half + gap, y, half, h, k, false);
        }

        /// <summary>holes: where the bullets went, around the target. Otherwise the way of the hand from the target downwards.</summary>
        void SprayPart(Ui u, float x, float y, float w, float h, float k, bool holes)
        {
            SpraySummary s = an.Spray;
            bool all = View == 1;
            SprayResult q = all ? null : s.Sprays[selected];
            u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
            u.Text(holes ? "Where the bullets went" : "Your hand against the recoil", x + 16, y + 10, Theme.Small, Theme.Muted);
            float ox = x + w / 2, r = s.RadiusDeg * k, oy = holes ? y + h - 44 - 1.3f * r : y + 44 + 1.3f * r;
            u.Clip(x, y + 30, w, h - 64);
            u.Circle(ox, oy, r, Theme.Tint);
            u.Ring(ox, oy, r, 1.5f, Theme.Muted);
            // Without any pull, or the pull that would put every bullet in the middle
            float sign = holes ? 1 : -1;
            for (int i = 0; i < s.Magazine; i++) { pts[2 * i] = ox + sign * s.PatternX[i] * k; pts[2 * i + 1] = oy - sign * s.PatternY[i] * k; }
            u.Lines(pts, s.Magazine, 2, Theme.Faint);

            int n = 0;
            for (int i = 0; i < s.Magazine; i++)
            {
                float px, py;
                if (all)
                {
                    if (s.Shots[i] == 0) break;
                    px = holes ? s.OffX[i] : s.HandX[i]; py = holes ? s.OffY[i] : s.HandY[i];
                }
                else
                {
                    if (i >= q.Fired || q.StartT + i * 60 / (s.PerMinute * rec.SpeedScale) > t + 1e-6) break;
                    px = q.X[i] - (holes ? 0 : s.PatternX[i]); py = q.Y[i] - (holes ? 0 : s.PatternY[i]);
                }
                pts[2 * i] = ox + px * k; pts[2 * i + 1] = oy - py * k;
                n++;
            }
            if (n > 1) u.Lines(pts, n, holes ? 1 : 2.5f, holes ? Theme.Hover : Theme.Text);
            for (int i = 0; i < n; i++)
            {
                float px = pts[2 * i], py = pts[2 * i + 1];
                bool drift = i + 1 >= s.DriftFrom && i < s.DriftTo && all;
                float d = (float)Math.Sqrt((px - ox) * (px - ox) + (py - oy) * (py - oy));
                uint c = drift ? Theme.Over : !holes ? Theme.Text : d <= r ? Theme.Accent : Theme.Warn;
                u.Circle(px, py, holes || drift ? 3.5f : 2.5f, c);
                if (all && s.DriftFrom > 0 && (i + 1 == s.DriftFrom || i + 1 == s.DriftTo))
                    u.Text((i + 1).ToString(Num.Inv), px + 8, py - 9, Theme.Small, Theme.Over, true);
            }
            u.Unclip();
            float lx = x + 16, ly = y + h - 16;
            lx = Key(u, lx, ly, Theme.Faint, holes ? "no pull" : "perfect pull");
            lx = Key(u, lx, ly, holes ? Theme.Accent : Theme.Text, holes ? "on target" : "yours");
            if (holes) lx = Key(u, lx, ly, Theme.Warn, "beside");
            if (all && s.DriftFrom > 0) Key(u, lx, ly, Theme.Over, "worst part");
        }
    }
}
