// The memory drill in the replay: one picture for each sequence, with the right order and the player's own way on top of it.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed partial class ReplayScreen
    {
        /// <summary>Every sequence as a flick, so that the strip, the filter and the speed graph work the same. Its first part ends when the targets may be shot.</summary>
        static List<FlickResult> SequenceItems(RunRecord r, RunAnalysis a)
        {
            List<FlickResult> l = new List<FlickResult>();
            foreach (SequenceResult q in a.Sequences)
            {
                TargetTrack k = r.Targets[q.First];
                FlickResult f = new FlickResult();
                f.TargetId = k.Id;
                f.StartT = q.StartT; f.PrimaryEndT = q.GoT; f.EndT = q.EndT;
                f.TargetYaw = k.Points[0].Yaw; f.TargetPitch = k.Points[0].Pitch; f.TargetRadius = k.RadiusDeg;
                f.Class = q.End == TryEnd.Hit ? FlickClass.Clean : q.End == TryEnd.WrongShot ? FlickClass.OffAxis : FlickClass.Undershoot;
                l.Add(f);
            }
            return l;
        }

        static string Explain(SequenceResult q)
        {
            if (q.End == TryEnd.Hit) return "All " + q.Length + " in the right order.";
            string s = q.Done == 0 ? "Already the first shot" : q.Done == 1 ? "The first one was right, then your shot" : "The first " + q.Done + " were right, then your shot";
            if (q.End == TryEnd.WrongShot) return s + " went to number " + (q.Instead + 1) + " instead of number " + (q.Done + 1) + ".";
            return (q.Done == 0 ? "You didn't hit the first one in time." : q.Done == 1 ? "The first one was right, then the time ran out." : "The first " + q.Done + " were right, then the time ran out.");
        }

        void SequenceNumbers(out string[] names, out string[] vals)
        {
            SequenceResult q = an.Sequences[selected];
            const string none = "\u2013";
            int beside = 0;
            foreach (ClickEvent c in rec.Clicks) if (!c.Hit && c.T >= q.GoT && c.T <= q.EndT) beside++;
            if (q.End == TryEnd.WrongShot) beside--;
            double first = 0, rest = 0;
            for (int i = 0; i < q.Done; i++)
            {
                TargetTrack k = rec.Targets[q.First + i];
                if (i == 0) first = k.EndT - k.GoT; else rest += k.EndT - k.GoT;
            }
            names = new string[] { "Targets", "Hit in the right order", "Until the first hit", "Each one after it", "Shots beside", "Top speed" };
            vals = new string[] { q.Length.ToString(Num.Inv), q.Done + " of " + q.Length, q.Done > 0 ? Num.F(first * 1000, 0) + " ms" : none,
                q.Done > 1 ? Num.F(rest * 1000 / (q.Done - 1), 0) + " ms" : none, beside.ToString(Num.Inv), Num.F(vMax, 0) + "\u00B0/s" };
        }

        /// <summary>The view holds all targets of the sequence.</summary>
        void FrameSequence(SequenceResult q, ref float minX, ref float maxX, ref float minY, ref float maxY)
        {
            for (int i = 0; i < q.Length; i++)
            {
                TargetTrack k = rec.Targets[q.First + i];
                float r = 1.3f * k.RadiusDeg, x = k.Points[0].Yaw, y = k.Points[0].Pitch;
                minX = Math.Min(minX, x - r); maxX = Math.Max(maxX, x + r); minY = Math.Min(minY, y - r); maxY = Math.Max(maxY, y + r);
            }
        }

        void SequenceView(Ui u, float x, float y, float w, float h)
        {
            SequenceResult q = an.Sequences[selected];
            double speed = rec.SpeedScale;
            u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
            float k = Math.Min((w - 60) / span, (h - 84) * 2.1f / span), ox = x + w / 2, oy = y + (h - 32) / 2;
            u.Clip(x, y, w, h - 34);
            for (int i = 0; i < q.Length; i++)
            {
                TargetPoint p = rec.Targets[q.First + i].Points[0];
                pts[2 * i] = ox + (p.Yaw - cx) * k; pts[2 * i + 1] = oy - (p.Pitch - cy) * k;
            }
            if (t >= q.GoT) u.Lines(pts, q.Length, 6, Theme.Faint);
            for (int i = 0; i < q.Length; i++)
            {
                TargetTrack o = rec.Targets[q.First + i];
                TargetPoint p = o.Points[0];
                float px = ox + (p.Yaw - cx) * k, py = oy - (p.Pitch - cy) * k, r = o.RadiusDeg * k;
                bool lit = Memory.Lit(i, (t - q.StartT) * speed), hit = o.Killed && t >= o.EndT - 1e-6;
                bool wrong = i == q.Instead && t >= q.EndT - 1e-6, missed = i == q.Done && q.End != TryEnd.Hit && t >= q.EndT - 1e-6;
                uint fill = lit ? Theme.Accent : hit ? Theme.Tint : t < q.GoT ? Theme.Waiting : Theme.Raised;
                uint rim = wrong ? Theme.Over : hit || lit ? Theme.Accent : missed ? Theme.Text : Theme.Muted;
                if (o.Shape != TargetShape.Ball) { u.Rect(px - r, py - r, 2 * r, 2 * r, fill); u.Outline(px - r, py - r, 2 * r, 2 * r, 0, wrong || missed ? 2.5f : 1.5f, rim); }
                else { u.Circle(px, py, r, fill); u.Ring(px, py, r, wrong || missed ? 2.5f : 1.5f, rim); }
                // Beside the target, where neither the way nor a shot covers it
                u.Text((i + 1).ToString(Num.Inv), px + r + 7, py - r - 8, Theme.Lead, wrong ? Theme.Over : Theme.Text, true);
            }
            double dt = (t1 - t0) / (N - 1);
            int head = Math.Max(0, Math.Min(N - 1, (int)Math.Round((t - t0) / dt))), go = Math.Max(0, Math.Min(N - 1, (int)Math.Round((q.GoT - t0) / dt)));
            if (head > go) Path(u, go, head, k, ox, oy, 2.5f, Theme.Text);
            foreach (ClickEvent c in rec.Clicks)
            {
                if (c.T < t0 - 1e-6 || c.T > t1 || c.T > t) continue;
                float qx = ox + (c.Yaw - cx) * k, qy = oy - (c.Pitch - cy) * k;
                if (c.Hit) { u.Ring(qx, qy, 6, 2, Theme.Accent); u.Circle(qx, qy, 2.5f, Theme.Accent); }
                else { u.Line(qx - 5, qy - 5, qx + 5, qy + 5, 2, Theme.Warn); u.Line(qx - 5, qy + 5, qx + 5, qy - 5, 2, Theme.Warn); }
            }
            float hx = ox + (ax[head] - cx) * k, hy = oy - (ay[head] - cy) * k;
            if (t < t1 - 1e-6) { u.Circle(hx, hy, 6, Theme.Bg); u.Circle(hx, hy, 4.5f, Theme.Text); }
            u.Unclip();
            float lx = x + 16, ly = y + h - 16;
            lx = Key(u, lx, ly, Theme.Faint, "right order");
            lx = Key(u, lx, ly, Theme.Text, "your way");
            u.Ring(lx + 6, ly, 6, 1.5f, Theme.Accent);
            u.TextMid("right", lx + 17, ly, Theme.Tiny, Theme.Muted);
            lx += 56;
            u.Line(lx + 2, ly - 4, lx + 10, ly + 4, 1.8f, Theme.Warn); u.Line(lx + 2, ly + 4, lx + 10, ly - 4, 1.8f, Theme.Warn);
            u.TextMid("wrong or beside", lx + 17, ly, Theme.Tiny, Theme.Muted);
        }
    }
}
