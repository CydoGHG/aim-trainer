// "Clear the rooms" in the replay: the room from above, the way the player took, where they looked, and every corner.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed partial class ReplayScreen
    {
        RoomsRun again;             // the same run once more, for the way and the walls
        readonly string[] cornerTexts = new string[RoomPlan.Corners];

        /// <summary>Every room as a flick. Its first part ends with the first shot, or when the enemy came into view.</summary>
        static List<FlickResult> RoomItems(RunRecord r, RunAnalysis a)
        {
            List<FlickResult> l = new List<FlickResult>();
            foreach (RoomResult q in a.Rooms.Rooms)
            {
                TargetTrack k = r.Targets[q.TargetId];
                FlickResult f = new FlickResult();
                f.TargetId = k.Id;
                f.StartT = q.StartT; f.EndT = q.EndT;
                f.PrimaryEndT = q.ShotT > 0 ? q.ShotT : q.ViewT > 0 ? q.ViewT : q.EndT;
                k.PositionAt(q.EndT, out f.TargetYaw, out f.TargetPitch);
                f.TargetRadius = k.RadiusDeg;
                bool open = false, wide = false;
                foreach (CornerResult c in q.Corners) { open |= c.LeftOpen; wide |= c.Wide; }
                f.Class = open ? FlickClass.OffAxis : wide ? FlickClass.Overshoot : q.End == TryEnd.Hit ? FlickClass.Clean : FlickClass.Undershoot;
                l.Add(f);
            }
            return l;
        }

        static string StateOf(CornerResult c)
        {
            if (c.OpenT == 0) return "never in view";
            if (c.LeftOpen) return c.SeenT == 0 ? "left open, never looked at" : "left open for " + Num.F(c.SeenT - c.OpenT, 1) + " s";
            if (c.Wide) return "opened too early";
            return c.SeenT == 0 ? "in view only at the end" : c.SeenT - c.OpenT < 0.01 ? "you were already looking" : "looked at after " + Num.F(1000 * (c.SeenT - c.OpenT), 0) + " ms";
        }

        string Explain(RoomResult q)
        {
            string s = "";
            for (int i = 0; i < q.Corners.Count; i++)
            {
                CornerResult c = q.Corners[i];
                cornerTexts[i] = StateOf(c);
                string where = FindingWriter.CornerNames[(int)c.Place];
                if (c.LeftOpen) s += c.SeenT == 0 ? "You never looked into the corner " + where + ". " : "The corner " + where + " was in view for " + Num.F(c.SeenT - c.OpenT, 1) + " s before you looked. ";
                else if (c.Wide) s += "The corner " + where + " came into view before you had checked the one before it. ";
            }
            if (q.End == TryEnd.Hit) return s + "You hit the enemy " + Num.F(1000 * (q.EndT - q.ViewT), 0) + " ms after they came into view.";
            if (q.End == TryEnd.Shot) return s + (q.ShotT == 0 ? "They shot you before you fired." : q.Moving ? "You fired while you were still walking, and they shot you." : "Your shot missed, and they shot you.");
            return s + "The time for this room ran out.";
        }

        void RoomNumbers(out string[] names, out string[] vals)
        {
            RoomResult q = an.Rooms.Rooms[selected];
            const string none = "\u2013";
            int seen = 0, late = 0;
            foreach (CornerResult c in q.Corners) if (c.OpenT > 0) { seen++; if (c.LeftOpen) late++; }
            double way = 0;
            for (int i = Step(q.StartT) + 1; i <= Step(q.EndT); i++) { double dx = again.TraceX[i] - again.TraceX[i - 1], dz = again.TraceZ[i] - again.TraceZ[i - 1]; way += Math.Sqrt(dx * dx + dz * dz); }
            names = new string[] { "Corners checked in time", "Way walked", "Until the enemy was in view", "In view until the first shot", "At the first shot", "In view until the end" };
            vals = new string[] { seen - late + " of " + seen, Num.F(way, 1) + " m", q.ViewT > 0 ? Num.F(q.ViewT - q.StartT, 1) + " s" : none,
                q.ShotT > 0 && q.ShotT >= q.ViewT ? Num.F(1000 * (q.ShotT - q.ViewT), 0) + " ms" : none, q.ShotT == 0 ? none : q.Moving ? "still walking" : q.FirstHit ? "stood, hit" : "stood, missed",
                q.ViewT > 0 ? Num.F(1000 * (q.EndT - q.ViewT), 0) + " ms" : none };
        }

        int Step(double at) { return Math.Max(0, Math.Min(again.TraceX.Count - 1, (int)Math.Round(at / Walker.Step))); }

        static uint CornerColor(CornerResult c) { return c.OpenT == 0 ? Theme.Faint : c.LeftOpen ? Theme.Over : c.Wide ? Theme.Warn : Theme.Accent; }

        /// <summary>From above, the way in at the bottom and the next door at the top.</summary>
        void RoomView(Ui u, float x, float y, float w, float h)
        {
            RoomResult q = an.Rooms.Rooms[selected];
            RoomPlan plan = again.Plan;
            const double before = 1.7, after = 0.4;
            u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
            float k = (h - 28) / (float)(RoomPlan.Length + before + after), mid = x + 18 + (float)(RoomPlan.Half + 0.2) * k, foot = y + h - 14;
            double z0 = RoomPlan.Start(selected + 1) - before, z1 = z0 + before + RoomPlan.Length + after;
            float half = (float)RoomPlan.Half * k;
            u.Rect(mid - half, y + 14, 2 * half, foot - y - 14, Theme.Raised);
            for (int cell = selected; cell <= selected + 2 && cell < plan.Cells; cell++)
                foreach (RoomBox b in plan.Boxes(cell))
                {
                    double lx = Math.Max(b.X0, -RoomPlan.Half - 0.2), hx = Math.Min(b.X1, RoomPlan.Half + 0.2), lz = Math.Max(b.Z0, z0), hz = Math.Min(b.Z1, z1);
                    if (hz > lz) u.Rect(mid + (float)lx * k, foot - (float)(hz - z0) * k, (float)(hx - lx) * k, (float)(hz - lz) * k, Theme.Faint);
                }
            if (selected + 1 < plan.Count)
            {
                RoomBox d = RoomPlan.Door(selected + 1);
                u.Rect(mid + (float)d.X0 * k, foot - (float)(d.Z1 - z0) * k, (float)(d.X1 - d.X0) * k, (float)(d.Z1 - d.Z0) * k, Theme.Muted);
            }

            // The way: all of it thin, and up to now thick
            int s0 = Step(t0), s1 = Step(q.EndT), now = Step(Math.Min(t, q.EndT));
            for (int pass = 0; pass < 2; pass++)
            {
                int n = 0, to = pass == 0 ? s1 : now;
                const int most = 400;
                for (int i = 0; i <= most; i++)
                {
                    int at = s0 + (int)((long)(s1 - s0) * i / most);
                    if (at > to) at = to;
                    // On the way from the room before, the player is not in the drawing yet
                    if (again.TraceZ[at] >= z0) { pts[2 * n] = mid + again.TraceX[at] * k; pts[2 * n + 1] = foot - (float)(again.TraceZ[at] - z0) * k; n++; }
                    if (at == to) break;
                }
                if (n > 1) u.Lines(pts, n, pass == 0 ? 1.5f : 2.5f, pass == 0 ? Theme.Hover : Theme.Text);
            }

            // Where they looked, as far as the next wall
            double px = again.TraceX[now], pz = again.TraceZ[now];
            float yaw, pitch;
            AimAt(Math.Min(t, q.EndT), out yaw, out pitch);
            float mx = mid + (float)px * k, my = foot - (float)Math.Max(0, pz - z0) * k;
            Ray(u, plan, px, pz, yaw, z0, z1, mid, foot, k, 1.5f, Theme.Alpha(Theme.Accent, 0.7f));
            foreach (ClickEvent c in rec.Clicks)
            {
                if (c.TargetId != q.TargetId || c.T > t) continue;
                int at = Step(c.T);
                Ray(u, plan, again.TraceX[at], again.TraceZ[at], c.Yaw, z0, z1, mid, foot, k, 2, c.Hit ? Theme.Accent : Theme.Warn);
            }
            for (int i = 0; i < q.Corners.Count; i++)
            {
                CornerResult c = q.Corners[i];
                float ox = mid + (float)c.X * k, oy = foot - (float)(c.Z - z0) * k;
                if (c.Enemy) u.Circle(ox, oy, 12, Theme.Text);
                u.Ring(ox, oy, 12, 2.5f, CornerColor(c));
                u.TextMid(numbers[i], ox, oy, Theme.Small, c.Enemy ? Theme.Panel : Theme.Text, true, 0.5f);
            }
            if (pz >= z0) u.Circle(mx, my, 6, Theme.Accent);

            // The corners in words, and what the drawing means
            float rx = mid + half + 34, ry = y + 22;
            for (int i = 0; i < q.Corners.Count; i++, ry += 52)
            {
                CornerResult c = q.Corners[i];
                u.Ring(rx + 11, ry + 14, 11, 2.5f, CornerColor(c));
                u.TextMid(numbers[i], rx + 11, ry + 14, Theme.Small, Theme.Text, true, 0.5f);
                u.TextMid(char.ToUpperInvariant(FindingWriter.CornerNames[(int)c.Place][0]) + FindingWriter.CornerNames[(int)c.Place].Substring(1), rx + 34, ry + 5, Theme.Body, Theme.Text);
                u.TextMid(cornerTexts[i], rx + 34, ry + 25, Theme.Small, Theme.Muted);
            }
            ry = y + h - 74;
            u.Circle(rx + 11, ry, 6, Theme.Accent); u.TextMid("you, and where you look", rx + 34, ry, Theme.Small, Theme.Muted);
            u.Circle(rx + 11, ry + 22, 8, Theme.Text); u.TextMid("the enemy stood here", rx + 34, ry + 22, Theme.Small, Theme.Muted);
            u.Rect(rx + 1, ry + 43, 20, 2, Theme.Warn); u.TextMid("missed shot", rx + 34, ry + 44, Theme.Small, Theme.Muted);
        }

        static readonly string[] numbers = { "1", "2", "3" };

        void Ray(Ui u, RoomPlan plan, double px, double pz, double yaw, double z0, double z1, float mid, float foot, float k, float thick, uint c)
        {
            double dx = Math.Sin(yaw * Geo.Rad), dz = Math.Cos(yaw * Geo.Rad), far = plan.Free(px, pz, dx, dz, 20, selected, selected + 1);
            // Not out of the drawing
            if (pz + dz * far > z1) far = (z1 - pz) / dz;
            if (pz + dz * far < z0) far = Math.Max(0, (z0 - pz) / dz);
            if (pz < z0) return;
            u.Line(mid + (float)px * k, foot - (float)(pz - z0) * k, mid + (float)(px + dx * far) * k, foot - (float)(pz + dz * far - z0) * k, thick, c);
        }
    }
}
