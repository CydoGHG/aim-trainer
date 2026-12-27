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

        // Use the clicks associated with this target, including their recorded times
        // and hit tests. Reconstructing from RPM drifts on variable-speed sprays.
        readonly List<ClickEvent> bullets = new List<ClickEvent>(30);

        void LoadBullets(SprayResult q)
        {
            bullets.Clear();
            foreach (ClickEvent c in rec.Clicks)
            {
                if (bullets.Count >= q.Fired) break;
                if (c.TargetId == q.TargetId) bullets.Add(c);
            }
        }

        internal int CurrentBullet
        {
            get
            {
                int i = 0;
                while (i < bullets.Count && bullets[i].T <= t + 0.0000001) i++;
                return i - 1;
            }
        }

        void BulletControls(Ui u, float x, float y, float w)
        {
            if (bullets.Count == 0) return;
            int current = CurrentBullet;
            SprayResult q = an.Spray.Sprays[selected];
            float left = x + 16, right = x + w - 16;
            u.Round(x, y, w, 185, Theme.RoundPanel, Theme.Panel);
            if (current < 0)
            {
                u.TextMid("Before the first shot", left, y + 25, Theme.Lead, Theme.Text, true);
                u.TextMid("Choose a bullet below to see where it landed.", left, y + 55, Theme.Small, Theme.Muted);
            }
            else
            {
                ClickEvent c = bullets[current];
                RecoilFeedback.Point(u, left + 6, y + 25, 4.7f, c.Hit, 1);
                string title = "Bullet " + (current + 1) + " of " + bullets.Count + (c.Hit ? "   Hit" : "   Miss");
                u.TextMid(title, left + 22, y + 25, Theme.Lead, Theme.Text, true);
                u.TextMid("+" + Num.F(1000 * (c.T - q.StartT), 0) + " ms", right, y + 25, Theme.Body, Theme.Muted, false, 1);
                float dx = q.X[current], dy = q.Y[current];
                string across = Math.Abs(dx) < 0.005f ? "Centred" : Num.F(Math.Abs(dx), 2) + (dx > 0 ? "° right" : "° left");
                string height = Math.Abs(dy) < 0.005f ? "level" : Num.F(Math.Abs(dy), 2) + (dy > 0 ? "° high" : "° low");
                u.TextMid(across + "   /   " + height, left, y + 55, Theme.Body, Theme.Muted);
            }

            // The strip keeps the same spacing for a full magazine and an early release.
            float step = (right - left) / an.Spray.Magazine;
            for (int i = 0; i < an.Spray.Magazine; i++)
            {
                float px = left + i * step;
                bool fired = i < bullets.Count, hot = fired && u.Over(px, y + 73, step, 38);
                uint c = !fired ? Theme.Line : bullets[i].Hit ? RecoilFeedback.On : RecoilFeedback.Off;
                float height = hot || i == current ? 27 : 17;
                u.Round(px + 1, y + 92 - height / 2, step - 2, height, 2, Theme.Alpha(c, i <= current || hot || !fired ? 1 : 0.5f));
                if (i == current) u.Circle(px + step / 2, y + 113, 2.4f, Theme.Text);
                if (hot && u.In.Pressed) SeekTime(bullets[i].T);
            }
            float bw = (right - left - 10) / 2;
            if (u.Button("Previous bullet", left, y + 130, bw, Theme.Mid, Kind.Normal, current > 0)) SeekTime(bullets[current - 1].T);
            if (u.Button("Next bullet", right - bw, y + 130, bw, Theme.Mid, Kind.Normal, current + 1 < bullets.Count)) SeekTime(bullets[current + 1].T);
        }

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
            for (int i = 0, n = 0; i < bullets.Count && gone < 0; i++)
            {
                n = bullets[i].Hit ? 0 : n + 1;
                if (n == 3) gone = i - 2;
            }
            if (gone == 0) s += " It started beside the target.";
            else if (gone > 0) s += " Three misses in a row started at bullet " + (gone + 1) + ".";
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
            for (int i = 0; i < bullets.Count && i < SpraySummary.First; i++) if (bullets[i].Hit) first++;
            names = new string[] { "Bullets fired", "Hit", "First " + SpraySummary.First + " bullets", "Top speed" };
            vals = new string[] { q.Fired + " of " + s.Magazine, q.Hits.ToString(Num.Inv), first + " hit", Num.F(vMax, 0) + "\u00B0/s" };
        }

        void SprayView(Ui u, float x, float y, float w, float h)
        {
            const float gap = 12;
            float half = (w - gap) / 2;
            SpraySummary s = an.Spray;
            // Both pictures at the same scale, large enough for the pattern and everything the player did
            float radius = View == 1 ? s.RadiusDeg : items[selected].TargetRadius;
            float reach = radius * 1.5f, up = reach, down = reach;
            SprayResult q = View == 1 ? null : s.Sprays[selected];
            for (int i = 0; i < s.Magazine; i++)
            {
                reach = Math.Max(reach, Math.Abs(s.PatternX[i]));
                up = Math.Max(up, s.PatternY[i]);
                // Include loose groups too. Reflect the hand chart around its origin so the
                // two panels can share a scale without cutting off a low or wide shot.
                if (q == null ? s.Shots[i] == 0 : i >= q.Fired) continue;
                float px = q == null ? s.OffX[i] : q.X[i], py = q == null ? s.OffY[i] : q.Y[i];
                float hx = q == null ? s.HandX[i] : px - s.PatternX[i], hy = q == null ? s.HandY[i] : py - s.PatternY[i];
                reach = Math.Max(reach, Math.Max(Math.Abs(px), Math.Abs(hx)));
                up = Math.Max(up, Math.Max(py, -hy));
                down = Math.Max(down, Math.Max(-py, hy));
            }
            float k = Math.Min((half - 40) / (2 * reach), (h - 100) / (up + down));
            float offset = (h + (up - down) * k) * 0.5f;
            SprayPart(u, x, y, half, h, k, y + offset, radius * k, true);
            SprayPart(u, x + half + gap, y, half, h, k, y + h - offset, radius * k, false);
        }

        /// <summary>holes: where the bullets went, around the target. Otherwise the way of the hand from the target downwards.</summary>
        void SprayPart(Ui u, float x, float y, float w, float h, float k, float oy, float r, bool holes)
        {
            SpraySummary s = an.Spray;
            bool all = View == 1;
            SprayResult q = all ? null : s.Sprays[selected];
            u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
            u.Text(holes ? "Where the bullets went" : "Your hand against the recoil", x + 16, y + 10, Theme.Small, Theme.Muted);
            float ox = x + w / 2;
            u.Clip(x, y + 30, w, h - 64);
            if (Track(items[selected].TargetId).Shape == TargetShape.Ball)
            {
                u.Circle(ox, oy, r, Theme.Tint);
                u.Ring(ox, oy, r, 1.5f, Theme.Muted);
            }
            else u.Border(ox - r, oy - r, 2 * r, 2 * r, 1, Theme.Muted, Theme.Tint);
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
                    if (i >= bullets.Count || bullets[i].T > t + 0.0000001) break;
                    px = q.X[i] - (holes ? 0 : s.PatternX[i]); py = q.Y[i] - (holes ? 0 : s.PatternY[i]);
                }
                pts[2 * i] = ox + px * k; pts[2 * i + 1] = oy - py * k;
                n++;
            }
            if (n > 1) u.Lines(pts, n, holes ? 1.4f : 2.5f, holes ? Theme.Alpha(Theme.Text, 0.36f) : Theme.Text);
            if (!all && holes)
                for (int i = Math.Max(1, n - 5); i < n; i++)
                    RecoilFeedback.Link(u, pts[2 * i - 2], pts[2 * i - 1], pts[2 * i], pts[2 * i + 1],
                        bullets[i].Hit ? RecoilFeedback.On : RecoilFeedback.Off, 1 - 0.13f * (n - 1 - i));
            for (int i = 0; i < n; i++)
            {
                float px = pts[2 * i], py = pts[2 * i + 1];
                bool drift = i + 1 >= s.DriftFrom && i < s.DriftTo && all;
                float d = (float)Math.Sqrt((px - ox) * (px - ox) + (py - oy) * (py - oy));
                uint c = drift ? Theme.Over : !holes ? Theme.Text : d <= r ? Theme.Accent : Theme.Warn;
                if (!all && holes) RecoilFeedback.Point(u, px, py, i == n - 1 ? 4.4f : 3.6f, bullets[i].Hit, 1);
                else u.Circle(px, py, holes || drift ? 3.5f : 2.5f, c);
                if (!all && i == n - 1)
                {
                    u.Ring(px, py, 9.5f, 2, Theme.Text);
                    u.TextMid("#" + n, px + (px > x + w - 54 ? -15 : 15), py < y + 55 ? py + 16 : py - 15,
                        Theme.Small, Theme.Text, true, px > x + w - 54 ? 1 : 0);
                }
                if (all && s.DriftFrom > 0 && (i + 1 == s.DriftFrom || i + 1 == s.DriftTo))
                    u.Text((i + 1).ToString(Num.Inv), px + 8, py - 9, Theme.Small, Theme.Over, true);
            }
            u.Unclip();
            float lx = x + 16, ly = y + h - 16;
            lx = Key(u, lx, ly, Theme.Faint, holes ? "no pull" : "perfect pull");
            lx = Key(u, lx, ly, holes ? all ? Theme.Accent : RecoilFeedback.On : Theme.Text, holes ? "on target" : "yours");
            if (holes) lx = Key(u, lx, ly, all ? Theme.Warn : RecoilFeedback.Off, "beside");
            if (all && s.DriftFrom > 0) Key(u, lx, ly, Theme.Over, "worst part");
        }
    }
}
