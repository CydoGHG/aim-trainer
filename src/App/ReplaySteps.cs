// Walking drills in the replay: how fast the player was, when a shot was exact, and when the shot came.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed partial class ReplayScreen
    {
        const double BeforeStep = 0.35, AfterStep = 0.25;
        WalkPath walk;

        /// <summary>Every round as a flick, so that the strip, the filter and the speed graph work the same. Its first part ends with the first shot.</summary>
        static List<FlickResult> StepItems(RunRecord r, RunAnalysis a)
        {
            List<FlickResult> l = new List<FlickResult>();
            foreach (StepResult q in a.Steps.Rounds)
            {
                TargetTrack k = r.Targets[q.TargetId];
                FlickResult f = new FlickResult();
                f.TargetId = k.Id;
                f.StartT = Math.Max(k.SpawnT, q.GoT - BeforeStep); f.PrimaryEndT = q.ShotT > 0 ? q.ShotT : q.EndT; f.EndT = Math.Min(r.Duration, q.EndT + AfterStep);
                k.PositionAt(q.EndT, out f.TargetYaw, out f.TargetPitch);
                f.TargetRadius = k.RadiusDeg;
                f.Class = q.End == TryEnd.Hit ? FlickClass.Clean : q.ShotT > 0 && q.Moving ? FlickClass.Overshoot : q.End == TryEnd.Missed ? FlickClass.OffAxis : FlickClass.Undershoot;
                l.Add(f);
            }
            return l;
        }

        string Explain(StepResult q)
        {
            bool peek = Drills.Get(rec.ScenarioId).Fire > 0;
            string s;
            if (q.ShotT == 0) s = q.End == TryEnd.Shot ? "You did not shoot, and they shot you." : "You did not shoot in time.";
            else if (q.Again) s = "You had already stood, but you held the opposite key and were moving again when you shot.";
            else if (q.Moving) s = "You were still moving at the first shot. It came " + Num.F(-q.SlackMs, 0) + " ms too early.";
            else s = "You stood for " + Num.F(q.SlackMs, 0) + " ms before the first shot" + (q.FirstHit ? ", and it hit." : ". It went beside the target.");
            if (!peek) return s;
            if (q.End == TryEnd.Hit) return s + (q.BackMs > 0 ? " " + Num.F(q.BackMs, 0) + " ms after the hit you were behind the wall." : "");
            if (q.End == TryEnd.Shot && q.ShotT > 0) return s + (q.HitT > 0 ? " You hit, but were not back behind the wall in time." : " They shot you before you hit.");
            return s;
        }

        void StepNumbers(out string[] names, out string[] vals)
        {
            StepResult q = an.Steps.Rounds[selected];
            const string none = "\u2013";
            bool peek = Drills.Get(rec.ScenarioId).Fire > 0;
            List<string> n = new List<string>(), v = new List<string>();
            n.Add(peek ? "Stepped out" : "Ran"); v.Add(q.ToRight ? "to the right" : "to the left");
            n.Add(peek ? "Key changed after it was in view" : "Key changed after the light"); v.Add(q.BrakeT > q.GoT ? Num.F(1000 * (q.BrakeT - q.GoT), 0) + " ms" : none);
            n.Add("Stopped with"); v.Add(q.BrakeT == 0 ? none : q.Counter ? "the opposite key" : "letting go");
            n.Add("Until you stood"); v.Add(q.BrakeT > 0 && q.StillT > q.BrakeT ? Num.F(1000 * (q.StillT - q.BrakeT), 0) + " ms" : none);
            n.Add("Speed at the first shot"); v.Add(q.ShotT > 0 ? Num.F(q.Speed, 1) + " m/s" : none);
            n.Add(peek ? "In view until the hit" : "Light until the hit"); v.Add(q.HitT > 0 ? Num.F(1000 * (q.HitT - q.GoT), 0) + " ms" : none);
            if (peek) { n.Add("Hit until behind the wall"); v.Add(q.BackMs > 0 ? Num.F(q.BackMs, 0) + " ms" : none); }
            names = n.ToArray(); vals = v.ToArray();
        }

        /// <summary>Speed over time: right is up, left is down, and the band in the middle is where a shot is exact.</summary>
        void StepView(Ui u, float x, float y, float w, float h)
        {
            StepResult q = an.Steps.Rounds[selected];
            bool peek = Drills.Get(rec.ScenarioId).Fire > 0;
            u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
            u.Text("How fast you were", x + 16, y + 10, Theme.Small, Theme.Muted);
            float left = x + 64, right = x + w - 20, top = y + 56, foot = y + h - 100, mid = (top + foot) / 2;
            float k = (foot - top) / 2 / (float)(1.08 * Walker.Full), band = (float)walk.Threshold * k;
            double len = t1 - t0;
            u.Rect(left, mid - band, right - left, 2 * band, Theme.Alpha(Theme.Accent, 0.13f));
            u.TextMid("exact", left - 10, mid, Theme.Tiny, Theme.Accent, false, 1);
            u.TextMid("right", left - 10, mid - (float)Walker.Full * k, Theme.Tiny, Theme.Faint, false, 1);
            u.TextMid("left", left - 10, mid + (float)Walker.Full * k, Theme.Tiny, Theme.Faint, false, 1);
            u.Rect(left, mid, right - left, 1, Theme.Line);

            Mark(u, left, right, top, foot, q.GoT, len, Theme.Muted, peek ? "in view" : "light", -20);
            if (peek && t >= q.EndT) Mark(u, left, right, top, foot, q.EndT, len, q.End == TryEnd.Shot ? Theme.Over : Theme.Muted, q.End == TryEnd.Shot ? "shot by them" : "back", -20);

            for (int pass = 0; pass < 2; pass++)
            {
                int n = 0;
                double to = pass == 0 ? t1 : t;
                for (int i = 0; i < N; i++)
                {
                    double at = t0 + len * i / (N - 1);
                    if (at > to + 1e-6) break;
                    pts[2 * n] = left + (right - left) * i / (N - 1); pts[2 * n + 1] = mid - (float)walk.Speed(at) * k;
                    n++;
                }
                if (n > 1) u.Lines(pts, n, pass == 0 ? 1.5f : 2.5f, pass == 0 ? Theme.Hover : Theme.Text);
            }
            foreach (ClickEvent c in rec.Clicks)
            {
                if (c.TargetId != q.TargetId || c.T < t0 || c.T > t) continue;
                float cx = left + (right - left) * (float)((c.T - t0) / len), cy = mid - (float)walk.Speed(c.T) * k;
                if (c.Hit) { u.Ring(cx, cy, 8, 2, Theme.Accent); u.Circle(cx, cy, 2.5f, Theme.Accent); }
                else { u.Line(cx - 5, cy - 5, cx + 5, cy + 5, 2, Theme.Warn); u.Line(cx - 5, cy + 5, cx + 5, cy - 5, 2, Theme.Warn); }
            }
            // The two keys, as bars while they were down
            for (int side = 0; side < 2; side++)
            {
                float ky = foot + 22 + side * 20;
                u.TextMid(side == 0 ? "key right" : "key left", left - 10, ky, Theme.Tiny, Theme.Muted, false, 1);
                u.Rect(left, ky, right - left, 1, Theme.Line);
                int bit = side == 0 ? MoveKeys.Right : MoveKeys.Left;
                for (int i = 0; i < rec.Keys.Count; i++)
                {
                    if ((rec.Keys[i].Keys & bit) == 0) continue;
                    double from = Math.Max(t0, rec.Keys[i].T), until = Math.Min(t, i + 1 < rec.Keys.Count ? rec.Keys[i + 1].T : rec.Duration);
                    uint ink = (rec.Keys[i].Keys & MoveKeys.Walk) != 0 ? Theme.Under : Theme.Text;
                    if (until > from) u.Rect(left + (right - left) * (float)((from - t0) / len), ky - 5, (right - left) * (float)((until - from) / len), 10, ink);
                }
            }
            float hx = left + (right - left) * (float)((t - t0) / len);
            u.Rect(hx - 0.5f, top - 4, 2, foot - top + 54, Theme.Accent);
            Scrub(u, left, top, right - left, foot - top + 50, t0, t1, 2);

            float lx = x + 16, ly = y + h - 16;
            lx = Key(u, lx, ly, Theme.Text, "your speed");
            lx = Key(u, lx, ly, Theme.Under, "walking");
            u.Round(lx, ly - 5, 14, 10, 2, Theme.Alpha(Theme.Accent, 0.3f));
            u.TextMid("a shot is exact", lx + 21, ly, Theme.Tiny, Theme.Muted);
            lx += 37 + u.TextW("a shot is exact", Theme.Tiny, false);
            u.Ring(lx + 6, ly, 6, 1.5f, Theme.Accent);
            u.TextMid("hit", lx + 17, ly, Theme.Tiny, Theme.Muted);
            lx += 46;
            u.Line(lx + 2, ly - 4, lx + 10, ly + 4, 1.8f, Theme.Warn); u.Line(lx + 2, ly + 4, lx + 10, ly - 4, 1.8f, Theme.Warn);
            u.TextMid("missed shot", lx + 17, ly, Theme.Tiny, Theme.Muted);
        }

        void Mark(Ui u, float left, float right, float top, float foot, double at, double len, uint c, string s, float up)
        {
            float x = left + (right - left) * (float)((at - t0) / len);
            u.Rect(x, top - 4, 1, foot - top + 4, c);
            u.Text(s, x, top + up, Theme.Tiny, c, false, 0.5f);
        }
    }
}
