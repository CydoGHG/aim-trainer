// Graphs for a single flash, comparisons across the set, and target-relative aim maps.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed partial class ReplayScreen
    {
        readonly float[] angles = new float[N];
        float burstYaw, burstPitch, angleMax;

        void PrepareFlash()
        {
            burstYaw = burstPitch = 0;
            if (orb != null && orb.PopT > 0) orb.PositionAt(orb.PopT, out burstYaw, out burstPitch);
            angleMax = 100;
            for (int i = 0; i < N; i++)
            {
                angles[i] = (float)Geo.Dist(ax[i], ay[i], burstYaw, burstPitch);
                angleMax = Math.Max(angleMax, angles[i]);
            }
            angleMax = (float)Math.Ceiling(angleMax / 20) * 20;
        }

        internal void JumpToPop()
        {
            if (orb == null || !an.Flashes[selected].HasFlash) return;
            View = 0;
            playing = false;
            t = orb.PopT;
        }

        void FlashView(Ui u, float x, float y, float w, float h)
        {
            u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
            FlashResult f = an.Flashes[selected];
            TargetTrack k = Track(f.TargetId);
            bool pop = orb != null && f.HasFlash, open = pop && !f.Behind;
            float left = x + 54, width = w - 80, right = left + width;
            float top = y + 68, bottom = y + h - 58, height = bottom - top;
            Scrub(u, left, top - 23, width, height + 46, t0, t1, 2);
            Func<double, float> at = delegate(double s) { return left + width * (float)Math.Max(0, Math.Min(1, (s - t0) / (t1 - t0))); };
            Func<double, float> deg = delegate(double d) { return bottom - height * (float)Math.Min(1, d / angleMax); };
            float cursor = at(t);
            int now = (int)Math.Round((N - 1) * (t - t0) / (t1 - t0));
            bool atPop = pop && Math.Abs(t - orb.PopT) < 1e-6;
            float angle = atPop ? f.AngleDeg : angles[now];
            u.TextMid(pop ? "Angle to the burst point" : "Angle from the gap", x + 20, y + 24, Theme.Lead, Theme.Text, true);
            u.TextMid(Num.F(angle, 1) + "°", right, y + 24, Theme.Lead, open && angle >= Flash.SafeDeg ? Theme.Accent : Theme.Text, true, 1);
            if (pop) u.TextMid(atPop ? "At pop" : Num.F(Math.Abs(t - orb.PopT) * 1000, 0) + (t < orb.PopT ? " ms before pop" : " ms after pop"), right - 78, y + 24, Theme.Small, Theme.Muted, false, 1);

            if (open) u.Rect(left, top, width, deg(Flash.SafeDeg) - top, Theme.Alpha(Theme.Accent, 0.075f));
            for (int d = 0; d <= angleMax; d += angleMax > 120 ? 40 : 20)
            {
                float dy = deg(d);
                bool safe = open && d == Flash.SafeDeg;
                if (safe) for (float dx = left; dx < right; dx += 9) u.Rect(dx, dy, 5, 1, Theme.Accent);
                else u.Rect(left, dy, width, 1, Theme.Line);
                u.TextMid(d + "°", left - 9, dy, Theme.Tiny, safe ? Theme.Accent : Theme.Faint, false, 1);
            }
            if (f.HasEnemy && k.VisibleT < k.EndT)
                u.Rect(at(k.VisibleT), top, at(k.EndT) - at(k.VisibleT), height, Theme.Alpha(Theme.Under, 0.16f));
            if (pop)
            {
                float p = at(orb.PopT);
                if (f.BlindMs > 0)
                {
                    float end = at(orb.PopT + f.BlindMs / 1000.0);
                    u.Rect(p, top, end - p, height, Theme.Alpha(Theme.Over, 0.18f));
                    u.Rect(p, top, end - p, 3, Theme.Over);
                }
                u.Rect(p - 1, top - 4, 2, height + 4, Theme.Orb);
                u.TextMid(f.Behind ? "Behind cover" : "Pop", Math.Max(left + 32, Math.Min(p, right - 32)), top - 14, Theme.Tiny, Theme.Orb, true, 0.5f);
            }
            for (int i = 0; i < N; i++) { pts[2*i] = left + width * i / (N-1); pts[2*i+1] = deg(angles[i]); }
            u.Lines(pts, N, 2, Theme.Faint);
            if (now > 0) u.Lines(pts, now + 1, 2.5f, Theme.Text);
            if (k.ShotT > 0) u.Rect(at(k.ShotT), top, 2, height, Theme.Over);
            if (open)
            {
                u.Circle(at(orb.PopT), deg(f.AngleDeg), 7, Theme.Panel);
                u.Circle(at(orb.PopT), deg(f.AngleDeg), 4.5f, f.AngleDeg >= Flash.SafeDeg ? Theme.Accent : Theme.Over);
            }
            u.Rect(cursor - 0.75f, top, 1.5f, height, Theme.Text);
            u.Ring(cursor, deg(angle), 7, 2, Theme.Text);
            foreach (ClickEvent c in rec.Clicks)
            {
                if (c.T < t0 || c.T > t || c.T > k.EndT) continue;
                float px = at(c.T), py = deg(Geo.Dist(c.Yaw, c.Pitch, burstYaw, burstPitch));
                if (c.Hit) u.Ring(px, py, 7, 2, c.Head ? Theme.Accent : Theme.Warn);
                else { u.Line(px - 5, py - 5, px + 5, py + 5, 2, Theme.Warn); u.Line(px - 5, py + 5, px + 5, py - 5, 2, Theme.Warn); }
            }
            double tick = t1 - t0 > 5 ? 1 : 0.5;
            for (double s = 0; s <= t1 - t0; s += tick)
                u.Text(Num.F(s, 1) + " s", at(t0 + s), bottom + 7, Theme.Tiny, Theme.Faint, false, 0.5f);
            float lx = x + 20, ly = y + h - 16;
            if (open) lx = Key(u, lx, ly, Theme.Accent, "safe at 80°");
            if (f.BlindMs > 0) lx = Key(u, lx, ly, Theme.Over, "blind");
            if (f.HasEnemy && k.VisibleT < k.EndT) lx = Key(u, lx, ly, Theme.Under, "enemy visible");
            if (k.ShotT > 0) Key(u, lx, ly, Theme.Over, "enemy shot");
            u.TextMid("Drag to replay", right, ly, Theme.Tiny, Theme.Muted, false, 1);
        }

        struct Stop
        {
            public bool Valid;
            public float X, Y, Distance;
        }

        Stop[] stops;

        // Express the miss in target radii, with the original screen directions preserved.
        // Moving targets and aim are sampled at the same instant.
        void PrepareStops()
        {
            stops = new Stop[items.Count];
            Dictionary<int, TargetTrack> tracks = new Dictionary<int, TargetTrack>();
            foreach (TargetTrack k in rec.Targets) tracks[k.Id] = k;
            for (int i = 0; i < items.Count; i++)
            {
                FlickResult f = items[i];
                TargetTrack k;
                if (!tracks.TryGetValue(f.TargetId, out k) || k.RadiusDeg <= 0 ||
                    (peeks && (k.VisibleT >= k.EndT || k.Kind == TargetState.Leave))) continue;
                double at = peeks ? k.VisibleT : f.PrimaryEndT;
                float tx, ty, mx, my;
                k.PositionAt(at, out tx, out ty);
                AimAt(at, out mx, out my);
                if (peeks)
                {
                    stops[i] = new Stop { Valid = true, Y = (my - ty) / k.RadiusDeg };
                    continue;
                }
                double yaw = (mx - tx) * Geo.Rad, pitch = my * Geo.Rad, centre = ty * Geo.Rad;
                double dx = Math.Cos(pitch) * Math.Sin(yaw);
                double dy = Math.Cos(centre) * Math.Sin(pitch) - Math.Sin(centre) * Math.Cos(pitch) * Math.Cos(yaw);
                double distance = Geo.Dist(mx, my, tx, ty) / k.RadiusDeg;
                double factor = distance / Math.Max(1e-10, Math.Sqrt(dx * dx + dy * dy));
                stops[i] = new Stop { Valid = true, X = (float)(dx * factor), Y = (float)(dy * factor), Distance = (float)distance };
            }
        }

        static string HeightBias(double sum, int n)
        {
            if (n == 0) return "–";
            double mean = sum / n;
            if (Math.Abs(mean) < 0.005) return "centred";
            return Num.F(Math.Abs(mean), 2) + "° " + (mean > 0 ? "high" : "low");
        }

        void PeekHeights(Ui u, float x, float y, float w, float h)
        {
            if (stops == null) PrepareStops();
            u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
            float left = x + 70, right = x + w - 24, top = y + 66, bottom = y + h - 106;
            float mid = (top + bottom) / 2, cell = (right - left) / stops.Length, max = 1.65f;
            int n = 0, inside = 0, fromLeft = 0;
            double l = 0, r = 0;
            for (int i = 0; i < stops.Length; i++)
            {
                if (!Shown(i) || !stops[i].Valid) continue;
                float height = stops[i].Y;
                n++;
                if (Math.Abs(height) <= 1) inside++;
                max = Math.Max(max, Math.Abs(height) * 1.1f);
                if (an.Peeks[i].FromLeft) { l += height * items[i].TargetRadius; fromLeft++; }
                else r += height * items[i].TargetRadius;
            }
            u.TextMid("Crosshair height at reveal", x + 20, y + 25, Theme.Lead, Theme.Text, true);
            u.TextMid(n == 0 ? "No visible peeks" : inside + " of " + n + " within head height", right, y + 25, Theme.Body, Theme.Accent, true, 1);
            float unit = (mid - top) / max;
            u.Rect(left, mid - unit, right - left, 2 * unit, Theme.Alpha(Theme.Accent, 0.1f));
            u.Rect(left, mid, right - left, 1, Theme.Alpha(Theme.Accent, 0.55f));
            u.TextMid("High", left - 12, top, Theme.Small, Theme.Muted, false, 1);
            u.TextMid("Centre", left - 12, mid, Theme.Small, Theme.Accent, false, 1);
            u.TextMid("Low", left - 12, bottom, Theme.Small, Theme.Muted, false, 1);
            int hover = -1;
            for (int i = 0; i < stops.Length; i++)
            {
                float px = left + cell * (i + 0.5f);
                if (Shown(i) && u.Over(px - cell / 2, top - 5, cell, bottom - top + 32))
                {
                    hover = i;
                    if (u.In.Pressed) Select(i);
                }
                if (i == selected || i == hover) u.Round(px - cell * 0.45f, top - 5, cell * 0.9f, bottom - top + 29, 6, Theme.Alpha(Theme.Text, 0.07f));
                if (Shown(i) && stops[i].Valid)
                {
                    float py = mid - stops[i].Y * unit;
                    uint c = Ui.ClassColor(items[i].Class);
                    u.Line(px, mid, px, py, 2, Theme.Alpha(c, 0.6f));
                    u.Marker(items[i].Class, px, py, 5, c);
                }
                if (cell >= 22 || i % 5 == 0) u.TextMid((i + 1).ToString(Num.Inv), px, bottom + 14, Theme.Tiny, i == selected ? Theme.Text : Theme.Faint, false, 0.5f);
            }
            int pick = hover < 0 ? selected : hover;
            u.TextMid("Peek " + (pick + 1) + "     " + (stops[pick].Valid ? HeightBias(stops[pick].Y * items[pick].TargetRadius, 1) : "Shot before reveal"), x + 20, bottom + 44, Theme.Small, Theme.Text);
            u.TextMid("Green band shows head height", right, bottom + 44, Theme.Tiny, Theme.Muted, false, 1);
            u.Divider(x + 20, bottom + 62, w - 40);
            u.TextMid("Average from left     " + HeightBias(l, fromLeft), x + 20, bottom + 83, Theme.Body, Theme.Muted);
            u.TextMid("Average from right     " + HeightBias(r, n - fromLeft), right, bottom + 83, Theme.Body, Theme.Muted, false, 1);
        }

        void StopMap(Ui u, float x, float y, float w, float h)
        {
            if (stops == null) PrepareStops();
            u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
            float cx = x + 192, cy = y + h / 2, radius = (h - 54) / 6;
            u.Rect(cx - 3 * radius, cy, 6 * radius, 1, Theme.Hover);
            u.Rect(cx, cy - 3 * radius, 1, 6 * radius, Theme.Hover);
            u.Circle(cx, cy, radius, Theme.Alpha(Theme.Accent, 0.1f));
            for (int j = 1; j <= 3; j++) u.Ring(cx, cy, j * radius, 1.4f, j == 1 ? Theme.Accent : Theme.Hover);
            u.Line(cx - 5, cy, cx + 5, cy, 1.5f, Theme.Accent);
            u.Line(cx, cy - 5, cx, cy + 5, 1.5f, Theme.Accent);
            int n = 0, inside = 0, outside = 0, closest = -1;
            double best = 13 * 13, sum = 0;
            for (int i = 0; i < stops.Length; i++)
            {
                Stop s = stops[i];
                if (!s.Valid || !Shown(i)) continue;
                n++;
                if (s.Distance <= 1) inside++;
                if (s.Distance > 3) outside++;
                sum += s.Distance;
                float k = 3 * radius / Math.Max(3, s.Distance), px = cx + s.X * k, py = cy - s.Y * k;
                u.Marker(items[i].Class, px, py, 4.5f, Theme.Alpha(Ui.ClassColor(items[i].Class), 0.88f));
                float dx = u.In.MouseX - px, dy = u.In.MouseY - py;
                if (dx * dx + dy * dy < best) { best = dx * dx + dy * dy; closest = i; }
            }
            int pick = closest < 0 ? selected : closest;
            Stop point = stops[pick];
            if (point.Valid)
            {
                float k = 3 * radius / Math.Max(3, point.Distance);
                u.Ring(cx + point.X * k, cy - point.Y * k, 9, 2, Theme.Text);
            }
            if (closest >= 0 && u.In.Pressed) Select(closest);

            float rx = x + 388, right = x + w - 24, row = cy - 124;
            u.TextMid("First stop accuracy", rx, row, Theme.Lead, Theme.Text, true);
            if (n == 0) { u.TextMid("No visible targets in this selection.", rx, cy, Theme.Body, Theme.Muted); return; }
            u.TextMid(Num.F(100.0 * inside / n, 0) + "%", rx, row + 44, Theme.Hero, Theme.Accent, true);
            u.TextMid(inside + " of " + n + " within one radius", rx, row + 78, Theme.Body, Theme.Muted);
            u.Divider(rx, row + 103, right - rx);
            u.TextMid("Mean distance", rx, row + 124, Theme.Small, Theme.Muted);
            u.TextMid(Num.F(sum / n, 2) + " radii", right, row + 124, Theme.Small, Theme.Text, false, 1);
            u.TextMid("Beyond three radii", rx, row + 150, Theme.Small, Theme.Muted);
            u.TextMid(outside + " on rim", right, row + 150, Theme.Small, Theme.Text, false, 1);
            u.Divider(rx, row + 171, right - rx);
            u.TextMid("Flick " + (pick + 1), rx, row + 197, Theme.Body, Theme.Text, true);
            u.TextMid(point.Valid ? Num.F(point.Distance, 2) + " radii" : "–", right, row + 197, Theme.Body, Theme.Text, false, 1);
            u.TextMid("Select a point and press Play.", rx, row + 232, Theme.Small, Theme.Muted);
        }

        void FlashRounds(Ui u, float x, float y, float w, float h)
        {
            u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
            float left = x + 54, right = x + w - 18, top = y + 66, bottom = y + h - 152;
            float cell = (right - left) / items.Count, bw = cell * 0.57f;
            float scale = (bottom - top) / (float)(Flash.MaxBlind * 1000);
            u.TextMid("Blind time by round", x + 20, y + 23, Theme.Lead, Theme.Text, true);
            float lx = Key(u, x + 236, y + 24, Theme.Accent, "dodged");
            lx = Key(u, lx, y + 24, Theme.Warn, "blind");
            lx = Key(u, lx, y + 24, Theme.Over, "during peek");
            Key(u, lx, y + 24, Theme.Faint, "no threat");
            for (int i = 0; i <= 4; i++)
            {
                float gy = bottom - i * 500 * scale;
                u.Rect(left, gy, right - left, 1, Theme.Line);
                u.TextMid(Num.F(i * 0.5, 1) + " s", left - 8, gy, Theme.Tiny, Theme.Faint, false, 1);
            }
            int hover = -1;
            for (int i = 0; i < items.Count; i++)
            {
                FlashResult f = an.Flashes[i];
                float px = left + cell * (i + 0.5f);
                bool on = Shown(i);
                if (on && u.Over(px - cell / 2, top - 8, cell, bottom - top + 32))
                {
                    hover = i;
                    if (u.In.Pressed) Select(i);
                }
                if (i == selected || i == hover) u.Round(px - cell * 0.45f, top - 6, cell * 0.9f, bottom - top + 30, 6, Theme.Hover);
                float alpha = on ? 1 : 0.19f;
                if (!f.HasFlash || f.Behind) u.Rect(px - 5, bottom - 6, 10, 2, Theme.Alpha(Theme.Faint, alpha));
                else
                {
                    float bar = Math.Max(5, f.BlindMs * scale);
                    uint color = f.BlindMs < Flash.Dodged * 1000 ? Theme.Accent : Theme.Warn;
                    u.Round(px - bw / 2, bottom - bar, bw, bar, 3, Theme.Alpha(color, alpha));
                    if (f.EnemyBlindMs > 0)
                        u.Round(px - bw / 2, bottom - bar, bw, Math.Max(3, f.EnemyBlindMs * scale), 3, Theme.Alpha(Theme.Over, alpha));
                }
                u.TextMid((i + 1).ToString(Num.Inv), px, bottom + 13, Theme.Tiny, Theme.Alpha(i == selected ? Theme.Text : Theme.Muted, alpha), i == selected, 0.5f);
            }
            int index = hover < 0 ? selected : hover;
            FlashResult chosen = an.Flashes[index];
            string detail = !chosen.HasFlash ? "No flash" : chosen.Behind ? "Behind cover" :
                RoundView.ThrowNames[(int)chosen.Kind] + "    " + Num.F(chosen.BlindMs, 0) + " ms blind    " + Num.F(chosen.EnemyBlindMs, 0) + " ms during peek";
            u.TextMid("Round " + (index + 1) + "     " + detail, x + 20, bottom + 46, Theme.Small, Theme.Text);
            u.TextMid("Select a round to review", right, bottom + 46, Theme.Tiny, Theme.Muted, false, 1);
            int pick = RoundView.Throws(u, an.Flash, x + 14, y + h - 84, w - 28, 72);
            if (pick >= 0) { filter = 0; Select(pick); JumpToPop(); }
        }
    }
}
