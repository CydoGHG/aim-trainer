// Results remain available when a selected round, individual shot or tracking window is opened in replay.
using System;
using System.Collections.Generic;
using AimTrainer.Core;
using Attempt = AimTrainer.Core.RunBreakdown.Attempt;

namespace AimTrainer.App
{
    public sealed partial class ResultScreen
    {
        const int PerPage = 18;
        const float PlotWidth = 771, DetailWidth = 330, PlotTop = 207, PlotHeight = 353;
        static readonly string[] timingModes = { "All", "Left", "Right" };
        static readonly string[] focusShots = { "All shots", "Hits", "Misses", "Late" };
        internal int Tab;
        int selection, window, page, side, shotFilter, activeShot = -1;
        string[] labels;
        RunBreakdown review;
        List<RunSummary> recent;

        void DrawResultTabs(App a, Ui u, ScenarioInfo info, RunAnalysis an)
        {
            if (labels == null)
            {
                List<string> l = new List<string>();
                l.Add("Overview");
                if (info.IsTracking) { l.Add("Accuracy"); l.Add("Aim error"); }
                else
                {
                    if (!info.IsSpray) l.Add("Timing");
                    if (info.Id != "react_simple") l.Add("Shot map");
                    if (an.Flash != null) l.Add("Flashes");
                    if (an.Steps != null) l.Add("Stops");
                }
                l.Add("Splits"); l.Add("History");
                labels = l.ToArray();
            }
            float x = u.X0;
            float left = Math.Max(240, u.TextW(info.Name, Theme.Title, true) + 52);
            Tab = u.Segments(labels, Math.Min(Tab, labels.Length - 1), x + left, 28, Math.Min(567, Ui.ContentW - left - 290), 40);
            if (Tab == 0) { Overview(a, u, info, an, x, x + Ui.ContentW); return; }
            if (review == null) review = new RunBreakdown(record, an);
            switch (labels[Tab])
            {
                case "Shot map": ShotMap(a, u, info); break;
                case "Splits": Splits(u, info); break;
                case "History": History(a, u, info); break;
                case "Accuracy": case "Aim error": TrackingDetail(a, u, labels[Tab] == "Aim error"); break;
                default: Timing(a, u, info, labels[Tab]); break;
            }
        }

        static string Millis(double? n) { return n.HasValue ? Num.F(n.Value, 0) + " ms" : "—"; }
        static string Percent(double n, double all) { return all > 0 ? Num.F(n * 100 / all, 0) + "%" : "—"; }
        static string DeltaTime(double ms) { return (ms > 0 ? "+" : "") + Millis(ms); }
        static string Unit(ScenarioInfo info)
        {
            return info.IsPeek ? "Peek" : info.Walk == 2 ? "Room" : info.IsSpray ? "Spray" : info.Sequences > 0 ? "Sequence" : info.Rounds == 0 ? "Target" : "Round";
        }
        static string Outcome(Attempt t)
        {
            switch (t.End)
            {
                case TryEnd.Hit: return "Hit";
                case TryEnd.LeftAlone: return "Held fire";
                case TryEnd.TooSoon: return "Too soon";
                case TryEnd.WrongShot: return "Wrong shot";
                case TryEnd.Missed: return "Missed";
                case TryEnd.TooLate: return "Timed out";
                case TryEnd.Shot: return "Shot first by enemy";
                case TryEnd.Body: return "Body hit";
                default: return "Fight over";
            }
        }

        static void Stat(Ui u, int index, string title, string value, uint ink = Theme.Text)
        {
            const float stride = (Ui.ContentW + 12) / 4;
            float left = u.X0 + stride * index;
            u.Round(left, 94, stride - 12, 93, Theme.RoundPanel, Theme.Panel);
            u.Text(title, left + 19, 109, Theme.Small, Theme.Muted);
            u.Text(u.Fit(value, stride - 46, Theme.Title, true), left + 18, 135, Theme.Title, ink, true);
        }
        static void Details(Ui u, float left, int row, string label, string value, uint ink = Theme.Text)
        {
            float y = PlotTop + 72 + 36 * row;
            u.Divider(left + 18, y - 18, DetailWidth - 36);
            u.TextMid(label, left + 18, y, Theme.Small, Theme.Muted);
            u.TextMid(value, left + DetailWidth - 18, y, Theme.Body, ink, true, 1);
        }
        static void Tip(Ui u, string title, string note)
        {
            u.Text(title, u.X0, 579, Theme.Body, Theme.Text, true);
            u.Text(u.Fit(note, Ui.ContentW, Theme.Body), u.X0, 605, Theme.Body, Theme.Muted);
        }
        static void Legend(Ui u, float x, string text, uint color)
        {
            u.Circle(x + 5, PlotTop + 323, 4, color);
            u.TextMid(text, x + 17, PlotTop + 323, Theme.Small, Theme.Muted);
        }

        void ReplayButton(App a, Ui u, float left, Attempt at, double? seconds, string label)
        {
            if (at == null || at.Replay < 0 || !ReplayScreen.Has(record, run.Analysis)) return;
            if (u.Button(label, left + 18, PlotTop + PlotHeight - 60, DetailWidth - 36, Theme.Mid, Kind.Primary))
            {
                ReplayScreen p = new ReplayScreen(record, run.Analysis, delegate { a.Go(this); });
                p.Select(at.Replay);
                if (seconds.HasValue) p.SeekTime(seconds.Value);
                a.Go(p);
            }
        }

        static double? Median(List<Attempt> rows, Func<Attempt, double?> get)
        {
            return RunBreakdown.Quantile(rows, get, 0.5);
        }
        static double? Response(Attempt t) { return t.ReactionMs; }
        static double? First(Attempt t) { return t.FirstMs; }
        static double? Finish(Attempt t) { return t.HitMs; }
        static double? Blind(Attempt t) { return t.Flash != null && t.Flash.HasFlash && !t.Flash.Behind ? (double?)t.Flash.BlindMs : null; }
        static double? Return(Attempt t) { return t.Flash != null && t.Flash.BackMs > 0 ? (double?)t.Flash.BackMs : null; }
        static double? Slack(Attempt t) { return t.Step != null && t.Step.ShotT > 0 && !t.Step.Again ? (double?)t.Step.SlackMs : null; }
        internal static double? FirstAfterCue(Attempt t)
        {
            return t.Step != null && t.Step.ShotT > 0 ? (double?)(1000 * (t.Step.ShotT - t.Step.GoT)) : null;
        }

        readonly List<Attempt> visible = new List<Attempt>();
        void Timing(App a, Ui u, ScenarioInfo info, string mode)
        {
            bool flash = mode == "Flashes", steps = mode == "Stops";
            bool split = review.Attempts.Count > 0 && review.Attempts[0].HasSide;
            float x = u.X0, right = x + PlotWidth, detail = x + Ui.ContentW - DetailWidth;
            u.Round(x, PlotTop, PlotWidth, PlotHeight, 12, Theme.Panel);
            string title = flash ? "Blind time and return" : steps ? "First shot relative to your stop" : "Time to first shot and hit";
            u.Text(title, x + 19, PlotTop + 18, Theme.Lead, Theme.Text, true);
            if (split)
            {
                int next = u.Segments(timingModes, side, right - 218, PlotTop + 12, 202, 34);
                if (next != side) { side = next; selection = page = 0; }
            }
            visible.Clear();
            int won = 0, fired = 0, moving = 0, dodged = 0, exposed = 0;
            foreach (Attempt t in review.Attempts)
            {
                if (side > 0 && split && (side == 1) != t.Left) continue;
                visible.Add(t);
                if (t.Won) won++;
                // Stops judges the first shot after the cue. Timing and the shot map also show early clicks.
                if (FirstAfterCue(t).HasValue) { fired++; if (t.Step.Moving) moving++; }
                if (Blind(t).HasValue) { exposed++; if (t.Flash.BlindMs < Flash.Dodged * 1000) dodged++; }
            }
            if (visible.Count == 0)
            {
                u.Text("No completed attempts in this selection.", x + 22, PlotTop + 110, Theme.Body, Theme.Muted);
                return;
            }
            if (flash)
            {
                Stat(u, 0, "Dodged in view", dodged + " / " + exposed, Theme.Accent);
                Stat(u, 1, "Median blind time", Millis(Median(visible, Blind)));
                Stat(u, 2, "Median return", Millis(Median(visible, Return)));
                Stat(u, 3, "Rounds won", Percent(won, visible.Count));
            }
            else if (steps)
            {
                Stat(u, 0, "Accurate on first shot after cue", Percent(fired - moving, fired), Theme.Accent);
                Stat(u, 1, "Shots while moving", moving + " / " + fired, moving > 0 ? Theme.Over : Theme.Text);
                Stat(u, 2, "Median stop margin", Millis(Median(visible, Slack)));
                Stat(u, 3, "Rounds won", Percent(won, visible.Count));
            }
            else
            {
                double? reaction = Median(visible, Response);
                Stat(u, 0, reaction.HasValue ? "Median reaction" : "Won", reaction.HasValue ? Millis(reaction) : won + " / " + visible.Count, Theme.Accent);
                Stat(u, 1, "Median first shot", Millis(Median(visible, First)));
                Stat(u, 2, "Median hit", Millis(Median(visible, Finish)));
                Stat(u, 3, "90th percentile hit", Millis(RunBreakdown.Quantile(visible, Finish, 0.9)));
            }

            int pages = (visible.Count + PerPage - 1) / PerPage;
            if (u.In.Left || u.In.Right)
            {
                selection = Math.Max(0, Math.Min(visible.Count - 1, selection + (u.In.Left ? -1 : 1)));
                page = selection / PerPage;
            }
            if (pages > 1)
            {
                float px = right - (split ? 369 : 155);
                int startPage = page;
                if (u.Button("‹", px, PlotTop + 12, 32, 34, Kind.Normal, page > 0)) page--;
                if (u.Button("›", px + 97, PlotTop + 12, 32, 34, Kind.Normal, page + 1 < pages)) page++;
                u.TextMid((page + 1) + " / " + pages, px + 65, PlotTop + 29, Theme.Small, Theme.Text, false, 0.5f);
                if (startPage != page) selection = page * PerPage;
            }
            int begin = page * PerPage, end = Math.Min(visible.Count, begin + PerPage);
            float top = PlotTop + 73, bottom = PlotTop + 273, left = x + 65, width = right - 22 - left;
            float stride = width / (end - begin), bw = Math.Min(stride * 0.56f, 35);
            double max = 100;
            for (int i = begin; i < end; i++)
            {
                Attempt t = visible[i];
                double v = flash ? Math.Max(Blind(t) ?? 0, Return(t) ?? 0) : steps ? Math.Abs(Slack(t) ?? 0)
                    : Math.Max(Math.Max(t.FirstMs ?? 0, t.ReactionMs ?? 0), t.HitMs ?? 0);
                max = Math.Max(max, v);
            }
            max = Math.Ceiling(max / 100) * 100;
            float zero = steps ? (top + bottom) / 2 : bottom, scale = (float)((zero - top) / max);
            for (int i = 0; i <= 4; i++)
            {
                float yy = top + (bottom - top) * i / 4;
                u.TextMid(Num.F(max * (1 - i / (steps ? 2.0 : 4.0)), 0), left - 11, yy, Theme.Tiny, Theme.Muted, false, 1);
                u.Rect(left, yy, width, 1, yy == zero ? Theme.Faint : Theme.Line);
            }
            u.TextMid("ms", left - 11, top - 24, Theme.Tiny, Theme.Faint, false, 1);
            for (int i = begin; i < end; i++)
            {
                Attempt t = visible[i];
                float cx = left + (i - begin + 0.5f) * stride;
                bool over = u.Over(cx - stride / 2, top - 10, stride, bottom - top + 44);
                if (over && u.In.Pressed) selection = i;
                if (i == selection || over) u.Round(cx - stride / 2 + 2, top - 9, stride - 4, bottom - top + 38, 6, i == selection ? 0x2547CBA8 : Theme.Tint);
                if (steps)
                {
                    double? slack = Slack(t);
                    float value = (float)(slack ?? 0) * scale;
                    if (slack.HasValue) u.Rect(cx - bw / 2, zero - Math.Max(0, value), bw, Math.Max(2, Math.Abs(value)), t.Moving ? Theme.Over : Theme.Accent);
                    else u.Ring(cx, zero, 4, 1.6f, t.Moving ? Theme.Over : Theme.Faint);
                }
                else if (flash)
                {
                    double? blind = Blind(t), back = Return(t);
                    if (blind.HasValue)
                    {
                        float h = (float)blind.Value * scale;
                        u.Rect(cx - bw / 2, zero - Math.Max(2, h), bw, Math.Max(2, h), blind.Value >= 1000 * Flash.Dodged ? Theme.Over : Theme.Accent);
                    }
                    else u.Ring(cx, zero - 3, 3, 1.5f, Theme.Faint);
                    if (back.HasValue) u.Circle(cx, zero - (float)back.Value * scale, 4, Theme.Text);
                }
                else
                {
                    float total = (float)Math.Max(0, t.HitMs ?? t.FirstMs ?? t.ReactionMs ?? 0) * scale;
                    float react = (float)Math.Max(0, t.ReactionMs ?? 0) * scale;
                    if (total > 0) u.Rect(cx - bw / 2, zero - total, bw, total, t.Won ? Theme.Accent : Theme.Over);
                    if (react > 0) u.Rect(cx - bw / 2, zero - react, bw, react, Theme.Under);
                    if (t.FirstMs.HasValue)
                    {
                        float py = zero - (float)Math.Max(0, t.FirstMs.Value) * scale;
                        u.Circle(cx, py, 5, Theme.Panel);
                        u.Circle(cx, py, 3, t.FirstMs.Value < 0 ? Theme.Over : Theme.Text);
                    }
                    else u.Ring(cx, zero - 4, 3, 1.5f, Theme.Faint);
                }
                u.TextMid(t.Ordinal.ToString(Num.Inv), cx, bottom + 16, Theme.Tiny, selection == i ? Theme.Text : Theme.Muted, i == selection, 0.5f);
            }
            Legend(u, x + 22, steps ? "After stop" : flash ? "Dodged" : "Reaction", steps || flash ? Theme.Accent : Theme.Under);
            Legend(u, x + 163, steps ? "Before stop" : flash ? "Blinded" : "Hit", steps || flash ? Theme.Over : Theme.Accent);
            if (!steps) Legend(u, x + 311, flash ? "Looked back" : "First shot", Theme.Text);
            if (!steps && !flash) Legend(u, x + 445, "Lost", Theme.Over);
            u.TextMid("Select a bar   /   ←   →", right - 21, PlotTop + 323, Theme.Small, Theme.Faint, false, 1);
            Attempt selected = visible[selection];
            AttemptPanel(a, u, info, detail, selected, flash, steps);
            if (flash) Tip(u, "Turn back on the pop", "Return time starts at the pop. Flashes behind cover and rounds without a throw are excluded from blind-time statistics.");
            else if (steps) Tip(u, "Read the zero line", "Negative margins show shots taken before accurate speed. A hollow marker means no shot or movement resumed before the shot.");
            else Tip(u, "First shot and hit time are measured separately", "White dots mark first shots. A hit above the dot took a follow-up shot. Missing times stay blank. Select an attempt to open its replay.");
        }

        void AttemptPanel(App a, Ui u, ScenarioInfo info, float left, Attempt t, bool flash, bool steps)
        {
            u.Round(left, PlotTop, DetailWidth, PlotHeight, 12, Theme.Panel);
            u.Text(Unit(info) + " " + t.Ordinal, left + 18, PlotTop + 16, Theme.Lead, Theme.Text, true);
            u.TextMid(Outcome(t), left + DetailWidth - 18, PlotTop + 27, Theme.Body, t.Won ? Theme.Accent : Theme.Over, true, 1);
            if (flash && t.Flash != null)
            {
                FlashResult f = t.Flash;
                Details(u, left, 0, "Throw", !f.HasFlash ? "No flash" : f.Behind ? "Behind cover" : f.Kind.ToString());
                Details(u, left, 1, "Turn angle", f.HasFlash ? Num.F(f.TurnDeg, 0) + "°" : "—");
                Details(u, left, 2, "Safe before pop", f.Turned && f.HasFlash ? DeltaTime(f.AwayMs) : "—");
                Details(u, left, 3, "Blind time", Millis(Blind(t)));
                Details(u, left, 4, "Back on angle", Millis(Return(t)));
                Details(u, left, 5, "Head hit", f.HeadMs > 0 ? Millis(f.HeadMs) : "—");
            }
            else if (steps && t.Step != null)
            {
                StepResult q = t.Step;
                Details(u, left, 0, "Direction", q.ToRight ? "Right" : "Left");
                Details(u, left, 1, "Brake", q.BrakeT <= 0 ? "—" : q.Counter ? "Opposite key" : "Release");
                Details(u, left, 2, "Speed at shot", q.ShotT > 0 ? Num.F(q.Speed, 2) + " m/s" : "—");
                Details(u, left, 3, "Stop margin", q.Again ? "Moving again" : Millis(Slack(t)), q.Moving ? Theme.Over : Theme.Accent);
                Details(u, left, 4, "First shot after cue", Millis(FirstAfterCue(t)));
                Details(u, left, 5, "Time to hit", Millis(t.HitMs));
            }
            else
            {
                Details(u, left, 0, t.HasSide ? "Direction" : "Started at", t.HasSide ? (t.Left ? "Left" : "Right") : Num.F(t.Start, 2) + " s");
                Details(u, left, 1, "Reaction", Millis(t.ReactionMs));
                Details(u, left, 2, "First shot", Millis(t.FirstMs));
                Details(u, left, 3, "Time to hit", Millis(t.HitMs), Theme.Accent);
                Details(u, left, 4, "After first shot", t.HitMs.HasValue && t.FirstMs.HasValue ? Millis(Math.Max(0, t.HitMs.Value - t.FirstMs.Value)) : "—");
                Details(u, left, 5, "Shots fired", t.Shots.ToString(Num.Inv));
            }
            ReplayButton(a, u, left, t, null, "Review " + Unit(info).ToLowerInvariant() + " " + t.Ordinal);
        }
    }
}
