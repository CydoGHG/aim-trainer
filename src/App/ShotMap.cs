using System;
using System.Collections.Generic;
using AimTrainer.Core;
using Impact = AimTrainer.Core.RunBreakdown.Impact;

namespace AimTrainer.App
{
    public sealed partial class ResultScreen
    {
        readonly List<Impact> filteredShots = new List<Impact>();
        const uint BodyInk = Theme.Under;
        static uint ShotColour(Impact p)
        {
            return p.Click.Late ? Theme.Warn : !p.Click.Hit ? Theme.Over : p.Body && !p.Click.Head ? BodyInk : Theme.Accent;
        }
        static string ShotName(Impact p)
        {
            return p.Click.Late ? "Late" : !p.Click.Hit ? "Miss" : p.Click.Head ? "Head" : p.Body ? "Body" : "Hit";
        }
        static void Marker(Ui u, float x, float y, Impact p, bool selected)
        {
            uint ink = ShotColour(p);
            if (selected) { u.Circle(x, y, 10, Theme.Panel); u.Ring(x, y, 10, 1.6f, Theme.Text); }
            if (p.Miss)
            {
                u.Line(x - 4, y - 4, x + 4, y + 4, 2.4f, ink);
                u.Line(x - 4, y + 4, x + 4, y - 4, 2.4f, ink);
            }
            else if (p.Click.Late) u.Ring(x, y, 4, 2, ink);
            else { u.Circle(x, y, 5, Theme.Panel); u.Circle(x, y, 4, ink); }
        }

        static string OffsetOf(double n, string negative, string positive)
        {
            return Math.Abs(n) < 0.005 ? "Centred" : Num.F(Math.Abs(n), 2) + (n < 0 ? negative : positive);
        }

        void ShotMap(App a, Ui u, ScenarioInfo info)
        {
            float x = u.X0, right = x + PlotWidth, detail = x + Ui.ContentW - DetailWidth;
            int heads = 0, hits = 0, misses = 0, late = 0;
            u.Round(x, PlotTop, PlotWidth, PlotHeight, 12, Theme.Panel);
            u.Text("Impact relative to the target", x + 19, PlotTop + 18, Theme.Lead, Theme.Text, true);
            int next = u.Segments(focusShots, shotFilter, right - 360, PlotTop + 12, 342, 34);
            if (next != shotFilter) { shotFilter = next; activeShot = -1; }
            filteredShots.Clear();
            int[] directions = new int[4];
            foreach (Impact p in review.Impacts)
            {
                if (p.Click.Late) late++;
                else if (p.Click.Hit) { hits++; if (p.Click.Head) heads++; }
                else
                {
                    misses++;
                    directions[Math.Abs(p.X) > Math.Abs(p.Y) ? (p.X < 0 ? 0 : 1) : p.Y > 0 ? 2 : 3]++;
                }
                if (shotFilter == 0 || (shotFilter == 1 && p.Click.Hit) || (shotFilter == 2 && p.Miss) || (shotFilter == 3 && p.Click.Late))
                    filteredShots.Add(p);
            }
            Stat(u, 0, "Shot accuracy", Percent(run.Analysis.Hits, run.Analysis.Shots), Theme.Accent);
            Stat(u, 1, review.HasBodies ? "Head / body" : "Mapped hits", review.HasBodies ? heads + " / " + (hits - heads) : hits.ToString(Num.Inv));
            Stat(u, 2, "Mapped misses", misses.ToString(Num.Inv), misses > 0 ? Theme.Over : Theme.Text);
            Stat(u, 3, "Late shots", late.ToString(Num.Inv));
            const float size = 34, bound = 109;
            float cx = x + PlotWidth / 2, cy = PlotTop + (review.HasBodies ? 144 : 177), mid = PlotTop + 177;
            u.Clip(x + 18, mid - bound - 9, PlotWidth - 36, bound * 2 + 18);
            for (int i = -10; i <= 10; i++)
            {
                u.Rect(cx + size * i, mid - bound - 9, 1, 2 * bound + 18, i == 0 ? Theme.Faint : Theme.Line);
                u.Rect(x + 18, cy + size * i, PlotWidth - 36, 1, i == 0 ? Theme.Faint : Theme.Line);
            }
            if (review.HasBodies)
            {
                float neck = size * (float)Hit.BodyNeck, shoulder = size * (float)Hit.BodyHalf;
                float high = cy - (float)Hit.BodyTop * size, low = cy - (float)Hit.BodyShoulder * size;
                for (int d = -1; d <= 1; d += 2)
                {
                    u.Line(cx + d * neck, high, cx + d * shoulder, low, 1.6f, Theme.Muted);
                    u.Line(cx + d * shoulder, low, cx + d * (shoulder - 6), mid + 125, 1.6f, Theme.Muted);
                }
                u.Line(cx - neck, high, cx + neck, high, 1.6f, Theme.Muted);
            }
            if (review.Impacts.Count > 0 && review.Impacts[0].Shape != TargetShape.Ball)
                u.Border(cx - size, cy - size, size * 2, size * 2, 1, Theme.Muted, 0x1847CBA8);
            else { u.Circle(cx, cy, size, 0x1847CBA8); u.Ring(cx, cy, size, 1.6f, Theme.Muted); }
            u.Ring(cx, cy, size * 2, 1, 0x44597F83);
            if (activeShot < 0 || activeShot >= filteredShots.Count) activeShot = 0;
            float closest = 15 * 15;
            int pick = -1, outside = 0;
            for (int i = 0; i < filteredShots.Count; i++)
            {
                Impact p = filteredShots[i];
                float px, py;
                if (MapPoint(p, cx, cy, mid, size, bound, out px, out py)) outside++;
                Marker(u, px, py, p, false);
                float dx = u.In.MouseX - px, dy = u.In.MouseY - py, dist = dx * dx + dy * dy;
                if (dist < closest && u.Over(px - 15, py - 15, 30, 30)) { pick = i; closest = dist; }
            }
            if (pick >= 0 && u.In.Pressed) activeShot = pick;
            if (filteredShots.Count > 0)
            {
                if (u.In.Left || u.In.Right) activeShot = (activeShot + (u.In.Left ? -1 : 1) + filteredShots.Count) % filteredShots.Count;
                float px, py;
                Impact chosen = filteredShots[activeShot];
                MapPoint(chosen, cx, cy, mid, size, bound, out px, out py);
                Marker(u, px, py, chosen, true);
                if (pick >= 0 && pick != activeShot)
                {
                    MapPoint(filteredShots[pick], cx, cy, mid, size, bound, out px, out py);
                    u.Ring(px, py, 8, 1.4f, Theme.Muted);
                }
            }
            u.Unclip();
            Legend(u, x + 21, review.HasBodies ? "Head" : "Hit", Theme.Accent);
            if (review.HasBodies) Legend(u, x + 114, "Body", BodyInk);
            Legend(u, x + 208, "Miss", Theme.Over);
            Legend(u, x + 307, "Late", Theme.Warn);
            u.TextMid(outside > 0 ? outside + " shown at the edge" : "1 square = 1 target radius", right - 20, PlotTop + 323, Theme.Small, Theme.Muted, false, 1);

            u.Round(detail, PlotTop, DetailWidth, PlotHeight, 12, Theme.Panel);
            if (filteredShots.Count > 0)
            {
                if (u.Button("‹", detail + 230, PlotTop + 11, 36, 32, Kind.Normal)) activeShot = (activeShot + filteredShots.Count - 1) % filteredShots.Count;
                if (u.Button("›", detail + 274, PlotTop + 11, 36, 32, Kind.Normal)) activeShot = (activeShot + 1) % filteredShots.Count;
                Impact p = filteredShots[activeShot];
                u.Text("Shot " + p.Number + "   /   " + ShotName(p), detail + 18, PlotTop + 16, Theme.Lead, ShotColour(p), true);
                Details(u, detail, 0, "In the run", Num.F(p.Click.T, 3) + " s");
                Details(u, detail, 1, "After start", Millis(p.DelayMs));
                Details(u, detail, 2, "Distance to centre", Num.F(p.Error, 2) + "°");
                Details(u, detail, 3, "Horizontal", OffsetOf(p.X, " left", " right"));
                Details(u, detail, 4, "Vertical", OffsetOf(p.Y, " low", " high"));
                Details(u, detail, 5, Unit(info), p.Attempt == null ? "—" : p.Attempt.Ordinal.ToString(Num.Inv));
                ReplayButton(a, u, detail, p.Attempt, p.Click.T, "Replay this shot");
            }
            else
            {
                u.Text("No shots in this filter", detail + 19, PlotTop + 20, Theme.Lead, Theme.Text, true);
                u.Para("Only shots with a recorded target have a position on this map.", detail + 19, PlotTop + 66, 280, Theme.Body, Theme.Muted);
            }
            string message = misses > 0 ? "Misses by direction     " + directions[0] + " left     ·     " + directions[1] + " right     ·     " + directions[2] + " high     ·     " + directions[3] + " low" : "Select a shot or use the arrow keys to inspect it";
            if (review.Unmapped > 0) message += "      ·      " + review.Unmapped + " without a target";
            Tip(u, message, "Offsets are in target radii at the instant of the shot. Each miss counts on its larger axis. Late shots are excluded from accuracy.");
        }

        static bool MapPoint(Impact shot, float x, float y, float mid, float scale, float bound, out float px, out float py)
        {
            float dx = (float)shot.X * scale, dy = (float)-shot.Y * scale;
            float k = Math.Max(1, Math.Max(Math.Abs(dx) / (PlotWidth / 2 - 33), Math.Abs(dy) / (bound + (dy > 0 ? mid - y : y - mid))));
            px = x + dx / k; py = y + dy / k;
            return k > 1;
        }
    }
}
