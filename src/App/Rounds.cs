// Drills that end by count and drills with a signal: how their targets look, what their numbers are called, every single try.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    /// <summary>One round of a drill that ends by count.</summary>
    public struct Try
    {
        public TryEnd End;
        /// <summary>Only for hits.</summary>
        public double Ms;
        /// <summary>Only for drills with peeking enemies.</summary>
        public PeekResult Peek;
        /// <summary>Only for the flash drill.</summary>
        public FlashResult Flash;
        public bool Won { get { return End == TryEnd.Hit || End == TryEnd.LeftAlone; } }
    }

    public static class RoundView
    {
        /// <summary>Range test: the score is 100 per hit, and below 100 more for speed, which only decides ties.</summary>
        public static int Hits(double score) { return (int)Math.Floor(score / 100 + 1e-9); }

        /// <summary>The score in the drill's own words. ms = the median, for the reaction test.</summary>
        public static string Score(ScenarioInfo info, double score, double ms)
        {
            if (info.ScoreRule == ScoreRule.Count) return Hits(score) + " of " + info.Rounds;
            if (info.ScoreRule == ScoreRule.Reaction) return ms > 0 ? Num.F(ms, 0) + " ms" : "\u2013";
            return Num.Score(score);
        }
        public static string Score(ScenarioInfo info, RunSummary s) { return Score(info, s.Score, s.MedianMs); }

        public static string Length(ScenarioInfo info, double seconds)
        {
            return info.Rounds > 0 ? info.Rounds + (info.IsPeek ? " peeks" : info.ScoreRule == ScoreRule.Reaction ? " tries" : " rounds") : Num.F(seconds, 0) + " s";
        }

        /// <summary>What to do, for the countdown. Null when the drill explains itself.</summary>
        public static string Hint(ScenarioInfo info)
        {
            switch (info.Id)
            {
                case "react_simple": return "Click when the target changes from grey to teal.";
                case "react_gonogo": return "Shoot teal, leave orange. They also have different shapes.";
                case "react_choice": return "Shoot the one that turns teal.";
                case "react_peek": return "Someone peeks out, left or right. Shoot when you see them.";
                case "flash": return "See the orb, look away, come back, hit the head.";
                case "one_tap": return "Only the first shot counts.";
                case "angle_hold": return "Keep the crosshair at head height beside the edge.";
            }
            return info.IsScoped ? "Right mouse button scopes in" : info.IsTracking ? "Stay on the target. No clicking." : null;
        }

        /// <summary>
        /// Signals always have the same colours, whatever the player chose for normal targets, so that they cannot become
        /// alike. The one to leave has another shape as well.
        /// </summary>
        public static uint StateColor(TargetState s, uint normal)
        {
            switch (s)
            {
                case TargetState.Waiting: return Theme.Waiting;
                case TargetState.Go: return Theme.Accent;
                case TargetState.Leave: return Theme.Over;
                default: return normal;
            }
        }

        /// <summary>Every finished round, in order, by the same rules as the analysis.</summary>
        public static List<Try> Tries(RunRecord r, RunAnalysis a)
        {
            List<Try> l = new List<Try>();
            if (a.Rounds == null) return l;
            Dictionary<int, double> end = new Dictionary<int, double>();
            foreach (TargetTrack t in r.Targets) end[t.Id] = t.EndT;
            HashSet<int> shot = new HashSet<int>(), fired = new HashSet<int>(), head = new HashSet<int>();     // ended by a wrong or early click / shot at / hit on the head
            bool only = Drills.Get(r.ScenarioId).HeadOnly;
            foreach (ClickEvent c in r.Clicks)
            {
                double e;
                if (c.Head) head.Add(c.TargetId);
                if (c.Hit) continue;
                if (!c.Late) fired.Add(c.TargetId);
                if (end.TryGetValue(c.TargetId, out e) && e == c.T) shot.Add(c.TargetId);
            }
            foreach (TargetTrack t in r.Targets)
            {
                if (l.Count >= a.Rounds.Played) break;
                if (t.Kind == TargetState.Waiting) continue;
                Try x = new Try();
                if (t.Killed && only && !head.Contains(t.Id)) x.End = TryEnd.Body;
                else if (t.Killed) { x.End = TryEnd.Hit; x.Ms = 1000 * (t.EndT - Scoring.Start(t)); }
                else x.End = Tally.EndOf(t, shot.Contains(t.Id), fired.Contains(t.Id));
                if (l.Count < a.Flashes.Count) x.Flash = a.Flashes[l.Count];
                if (l.Count < a.Peeks.Count) x.Peek = a.Peeks[l.Count];
                l.Add(x);
            }
            return l;
        }

        /// <summary>The numbers beside the score.</summary>
        public static void Numbers(ScenarioInfo info, RunAnalysis a, out string[] names, out string[] vals)
        {
            RoundsResult r = a.Rounds;
            List<string> n = new List<string>(), v = new List<string>();
            if (info.IsPeek)
            {
                n.Add("fastest"); v.Add(Ms(r.BestMs));
                n.Add("reaction"); v.Add(Ms(r.ReactionMs));
                n.Add("spread"); v.Add(r.Hit < 2 ? "\u2013" : "\u00B1" + Num.F(r.SpreadMs, 0) + " ms");
                n.Add("too soon"); v.Add(r.FalseStarts.ToString(Num.Inv));
                n.Add("missed"); v.Add(r.TooLate.ToString(Num.Inv));
                n.Add("on the head"); v.Add(r.Heads + " of " + r.Hit);
            }
            else if (a.Flash != null)
            {
                n.Add("won"); v.Add(r.Won + " of " + r.Played);
                n.Add("flashes dodged"); v.Add(a.Flash.Dodged + " of " + a.Flash.Flashes);
                n.Add("blind, average"); v.Add(Num.F(a.Flash.BlindMs / 1000, 2) + " s");
                n.Add("looking back after"); v.Add(a.Flash.BackMs > 0 ? Num.F(a.Flash.BackMs / 1000, 2) + " s" : "\u2013");
                n.Add("until the head hit"); v.Add(Ms(r.MedianMs));
                n.Add("enemy shot first"); v.Add(r.ShotFirst.ToString(Num.Inv));
            }
            else if (info.ScoreRule == ScoreRule.Reaction)
            {
                n.Add("fastest"); v.Add(Ms(r.BestMs));
                n.Add("average"); v.Add(Ms(r.AverageMs));
                n.Add("spread"); v.Add(r.Hit < 2 ? "\u2013" : "\u00B1" + Num.F(r.SpreadMs, 0) + " ms");
                n.Add("too soon"); v.Add(r.FalseStarts.ToString(Num.Inv));
            }
            else
            {
                if (info.ScoreRule != ScoreRule.Count) { n.Add(r.LeaveShown > 0 ? "right" : "won"); v.Add(r.Won + " of " + r.Played); }
                n.Add("until the hit"); v.Add(Ms(r.MedianMs));
                if (r.LeaveShown > 0) { n.Add("wrong shots"); v.Add(r.WrongShots.ToString(Num.Inv)); }
                else if (info.ScoreRule == ScoreRule.Count) { n.Add("accuracy"); v.Add(Num.F(a.AccuracyPct, 0) + "%"); }
                n.Add("best streak"); v.Add(r.BestStreak.ToString(Num.Inv));
                if (a.PlacementCount > 0) { n.Add("from head height"); v.Add(Num.F(a.PlacementHeightDeg, 1) + "\u00B0"); }
                else { n.Add("too late"); v.Add(r.TooLate.ToString(Num.Inv)); }
            }
            names = n.ToArray(); vals = v.ToArray();
        }

        static string Ms(double v) { return v > 0 ? Num.F(v, 0) + " ms" : "\u2013"; }

        /// <summary>One bar per try, as high as it took long. Lost tries are a cross, targets rightly left alone a dot.</summary>
        public static void Chart(Ui u, List<Try> l, RoundsResult all, float x, float y, float w, float h)
        {
            double top = 0;
            bool lost = false, left = false, heads = false, bodies = false;
            double median = all.MedianMs;
            foreach (Try t in l) { heads |= t.Flash == null && t.Peek != null && t.Peek.Head; bodies |= t.End == TryEnd.Body; top = Math.Max(top, t.Ms); lost |= !t.Won && t.End != TryEnd.Body; left |= t.End == TryEnd.LeftAlone; }
            top = Math.Max(100, Math.Ceiling(top / 100) * 100);
            const float axis = 50;
            float px = x + axis, pw = w - axis, foot = y + h, cell = pw / Math.Max(1, l.Count), bw = Math.Min(36, cell * 0.62f);
            u.TextMid(Num.F(top, 0) + " ms", px - 8, y, Theme.Tiny, Theme.Faint, false, 1);
            u.Rect(px, y, pw, 1, Theme.Line);
            u.Rect(px, foot, pw, 1, Theme.Line);
            int over = -1;
            for (int i = 0; i < l.Count; i++)
            {
                Try t = l[i];
                float cx = px + (i + 0.5f) * cell;
                if (u.Over(px + i * cell, y - 8, cell, h + 28)) over = i;
                if (t.End == TryEnd.Hit)
                {
                    float bh = Math.Max(3, (float)(t.Ms / top) * h);
                    u.Round(cx - bw / 2, foot - bh, bw, bh, 3, over == i ? Theme.AccentHover : Theme.Accent);
                    if (t.Flash == null && t.Peek != null && t.Peek.Head) u.Circle(cx, foot - bh + 9, 4, Theme.OnAccent);
                    if (cell >= 44 && bh >= 22) u.Text(Num.F(t.Ms, 0), cx, foot - 19, Theme.Tiny, Theme.OnAccent, false, 0.5f);
                }
                else if (t.End == TryEnd.Body) u.Ring(cx, foot - 9, 5, 2, Theme.Warn);
                else if (t.End == TryEnd.LeftAlone) u.Circle(cx, foot - 9, 4, Theme.Clean);
                else { u.Line(cx - 5, foot - 14, cx + 5, foot - 4, 2, Theme.Over); u.Line(cx - 5, foot - 4, cx + 5, foot - 14, 2, Theme.Over); }
                if (cell >= 26 || i % 5 == 4 || i == 0) u.Text((i + 1).ToString(Num.Inv), cx, foot + 5, Theme.Tiny, Theme.Faint, false, 0.5f);
            }
            if (median > 0)
            {
                float my = foot - (float)(median / top) * h;
                u.Rect(px, my, pw, 1, Theme.Text);
                u.TextMid("median", px - 8, Math.Max(y + 14, Math.Min(foot - 8, my)), Theme.Tiny, Theme.Text, false, 1);
            }
            // What the signs mean, only for those that are there
            float lx = px, ly = foot + 34;
            if (left) { u.Circle(lx + 5, ly, 4, Theme.Clean); u.TextMid("rightly left alone", lx + 16, ly, Theme.Tiny, Theme.Muted); lx += 36 + u.TextW("rightly left alone", Theme.Tiny, false); }
            if (lost) { u.Line(lx, ly - 5, lx + 10, ly + 5, 2, Theme.Over); u.Line(lx, ly + 5, lx + 10, ly - 5, 2, Theme.Over); u.TextMid("lost", lx + 18, ly, Theme.Tiny, Theme.Muted); lx += 38 + u.TextW("lost", Theme.Tiny, false); }
            if (bodies) { u.Ring(lx + 5, ly, 5, 2, Theme.Warn); u.TextMid("body, not the head", lx + 18, ly, Theme.Tiny, Theme.Muted); lx += 38 + u.TextW("body, not the head", Theme.Tiny, false); }
            if (heads) { u.Round(lx, ly - 7, 14, 14, 3, Theme.Accent); u.Circle(lx + 7, ly, 4, Theme.OnAccent); u.TextMid("on the head", lx + 21, ly, Theme.Tiny, Theme.Muted); }
            if (all.LeftMs > 0) u.TextMid("From the left " + Num.F(all.LeftMs, 0) + " ms, from the right " + Num.F(all.RightMs, 0) + " ms", x + w, ly, Theme.Tiny, Theme.Text, false, 1);
            if (over >= 0)
            {
                Try t = l[over];
                string s = t.End == TryEnd.Hit ? Num.F(t.Ms, 0) + " ms" : t.End == TryEnd.LeftAlone ? "Rightly left alone" : t.End == TryEnd.TooSoon ? "Clicked too soon"
                    : t.End == TryEnd.WrongShot ? (t.Flash != null ? "Shot at nobody" : "Shot the one to leave") : t.End == TryEnd.Body ? "Hit the body, not the head"
                    : t.End == TryEnd.Shot ? (t.Peek != null && t.Peek.LateMs > 0 ? Num.F(t.Peek.LateMs / 1000, 2) + " s too late, they shot first" : "They shot first") : t.End == TryEnd.Missed ? "Missed" : "Not hit in time";
                string[] tip = { "Round " + (over + 1), s };
                if (t.Flash != null)
                {
                    FlashResult f = t.Flash;
                    string g = !f.HasFlash ? "No flash" : f.Behind ? "The flash went off behind a wall" : f.BlindMs >= 1000 * Flash.Dodged ? "Blind for " + Num.F(f.BlindMs / 1000, 1) + " s" : "Flash dodged";
                    tip = new string[] { tip[0], t.End == TryEnd.LeftAlone ? "Nobody came" : s, g };
                }
                else if (t.Peek != null)
                {
                    tip[0] = "Peek " + (over + 1) + (t.Peek.FromLeft ? ", from the left" : ", from the right");
                    if (t.Peek.Head) tip[1] += ", head";
                    if (t.Peek.ReactionMs > 0) tip = new string[] { tip[0], tip[1], "Reaction " + Num.F(t.Peek.ReactionMs, 0) + " ms" };
                }
                u.Tooltip(tip, px + (over + 0.5f) * cell, y);
            }
        }

        /// <summary>A head to scale and the height at which the crosshair waited.</summary>
        public static void Height(Ui u, RunAnalysis a, float radiusDeg, float x, float y, float w, float h)
        {
            u.Round(x, y, w, h, Theme.RoundControl, Theme.Panel);
            float cy = y + h / 2, cx = x + 52, off = Math.Abs(a.PlacementUpDeg);
            float scale = (h / 2 - 12) / Math.Max(off, radiusDeg * 1.6f), r = radiusDeg * scale, ay = cy - a.PlacementUpDeg * scale;
            for (float dx = x + 10; dx < x + 94; dx += 8) u.Rect(dx, cy, 4, 1, Theme.Faint);
            u.Circle(cx, cy, r, Theme.Hover);
            u.Ring(cx, cy, r, 1.5f, Theme.Muted);
            u.Rect(cx - 9, ay - 1, 18, 2, Theme.Accent);
            u.Rect(cx - 1, ay - 9, 2, 18, Theme.Accent);
            string deg = Num.F(off, 1) + "\u00B0";
            // Inside the head it is a small thing, outside it costs the shot.
            string said = off < 0.1f ? "at head height" : off < radiusDeg ? deg + (a.PlacementUpDeg > 0 ? " above" : " below") + " the middle" : deg + " too " + (a.PlacementUpDeg > 0 ? "high" : "low");
            u.Text("Your crosshair waited", x + 112, cy - 30, Theme.Small, Theme.Muted);
            u.Text(said, x + 112, cy - 8, Theme.Lead, Theme.Text, true);
        }
    }
}
