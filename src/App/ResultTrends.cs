using System;
using System.Collections.Generic;
using AimTrainer.Core;
using Attempt = AimTrainer.Core.RunBreakdown.Attempt;

namespace AimTrainer.App
{
    public sealed partial class ResultScreen
    {
        static readonly string[] historyMetrics = { "Score", "Accuracy" };
        int historyMode, previous = -1;

        static void Grid(Ui u, float left, float top, float w, float height, double max, string unit)
        {
            for (int i = 0; i <= 4; i++)
            {
                float y = top + height * i / 4;
                u.Rect(left, y, w, 1, Theme.Line);
                u.TextMid(Num.Short((4 - i) * max / 4, max < 10 ? 2 : 0) + unit, left - 11, y, Theme.Tiny, Theme.Muted, false, 1);
            }
        }

        void TrackingDetail(App a, Ui u, bool error)
        {
            TrackingWindows track = review.Tracking;
            TrackingWindows.Window[] parts = track.Parts;
            float x = u.X0, detail = x + Ui.ContentW - DetailWidth;
            int best = -1, worst = -1;
            double ceiling = error ? 1 : 100;
            for (int i = 0; i < parts.Length; i++)
            {
                TrackingWindows.Window q = parts[i];
                if (q.Accuracy >= 0)
                {
                    if (best < 0 || q.Accuracy > parts[best].Accuracy) best = i;
                    if (worst < 0 || q.Accuracy < parts[worst].Accuracy) worst = i;
                }
                if (error) ceiling = Math.Max(ceiling, Math.Ceiling(q.Error));
            }
            TrackingResult result = run.Analysis.Tracking;
            Stat(u, 0, "On target", Num.F(result.OnTargetPct, 1) + "%", Theme.Accent);
            Stat(u, 1, "Best interval", best < 0 ? "—" : Num.F(parts[best].Accuracy, 1) + "%");
            Stat(u, 2, "Lowest interval", worst < 0 ? "—" : Num.F(parts[worst].Accuracy, 1) + "%");
            Stat(u, 3, "Tracking lag", Millis(result.LagMs));
            u.Round(x, PlotTop, PlotWidth, PlotHeight, 12, Theme.Panel);
            u.Text(error ? "Mean distance from centre" : "Time on target", x + 20, PlotTop + 17, Theme.Lead, Theme.Text, true);
            u.TextMid("Intervals of " + Num.Short(track.Width, 2) + " s", x + PlotWidth - 20, PlotTop + 29, Theme.Small, Theme.Muted, false, 1);
            float left = x + 78, top = PlotTop + 76, width = PlotWidth - 100, height = 192, stride = width / parts.Length;
            Grid(u, left, top, width, height, ceiling, error ? "°" : "%");
            if (u.In.Left || u.In.Right) window = Math.Max(0, Math.Min(parts.Length - 1, window + (u.In.Left ? -1 : 1)));
            for (int i = 0; i < parts.Length; i++)
            {
                float cx = left + (i + 0.5f) * stride;
                bool over = u.Over(cx - stride / 2, top - 8, stride, height + 40);
                if (over && u.In.Pressed) window = i;
                double n = error ? parts[i].Error : parts[i].Accuracy;
                float h = (float)(height * Math.Max(0, n) / ceiling);
                if (i == window || over) u.Round(cx - stride / 2 + 1, top - 10, stride - 2, height + 40, 6, Theme.Hover);
                float w = Math.Min(58, stride * 0.54f);
                if (n >= 0) u.Rect(cx - w / 2, top + height - Math.Max(2, h), w, Math.Max(2, h), error ? Theme.Under : Theme.Accent);
                if (i % 2 == 0 || parts.Length <= 10)
                    u.TextMid(Num.Short(i * track.Width, 1) + "s", cx, top + height + 16, Theme.Tiny, i == window ? Theme.Text : Theme.Muted, false, 0.5f);
            }
            Legend(u, x + 21, error ? "Mean angular error in degrees" : "Share of samples on target", error ? Theme.Under : Theme.Accent);
            u.TextMid("Select a bar   /   ←   →", x + PlotWidth - 21, PlotTop + 323, Theme.Small, Theme.Faint, false, 1);
            u.Round(detail, PlotTop, DetailWidth, PlotHeight, 12, Theme.Panel);
            TrackingWindows.Window w0 = parts[window];
            u.Text("Interval " + (window + 1), detail + 18, PlotTop + 16, Theme.Lead, Theme.Text, true);
            Details(u, detail, 0, "From", Num.F(window * track.Width, 2) + " s");
            Details(u, detail, 1, "To", Num.F((window + 1) * track.Width, 2) + " s");
            Details(u, detail, 2, "On target", Percent(w0.Hot, w0.Samples), Theme.Accent);
            Details(u, detail, 3, "On target samples", w0.Hot + " / " + w0.Samples);
            Details(u, detail, 4, "Mean error", w0.Error < 0 ? "—" : Num.F(w0.Error, 2) + "°");
            Details(u, detail, 5, "Out of scope or no data", (w0.Samples - w0.Measured).ToString(Num.Inv));
            if (u.Button("Open interval in replay", detail + 18, PlotTop + PlotHeight - 60, DetailWidth - 36, Theme.Mid, Kind.Primary))
            {
                ReplayScreen p = new ReplayScreen(record, run.Analysis, delegate { a.Go(this); });
                p.SeekTime(window * track.Width); a.Go(p);
            }
            Tip(u, "Find the part where you lost the target", "The chart uses the same 4 ms samples as the score. Unscoped samples in scoped drills count as off target and have no measured aim error.");
        }

        // A split always retains its sample count. Do not average percentages of groups with different sizes.
        sealed class Split
        {
            public string Name;
            public int Total, Hits, Tries, First, Measured;
            public double Error;
            public List<Attempt> Rows = new List<Attempt>();
            public Split(string name) { Name = name; }
            public void Include(Attempt t)
            {
                Rows.Add(t);
                Total += t.Shots; Hits += t.Hits;
                if (t.Shots > 0) Tries++;
                if (t.FirstHit) First++;
            }
            public void Include(TrackingWindows.Window w)
            {
                Total += w.Samples; Hits += w.Hot;
                Measured += w.Measured; Error += w.ErrorSum;
            }
        }

        List<Split> splits;
        void MakeSplits()
        {
            splits = new List<Split>();
            Split all = new Split("Entire run"), first = new Split("First half"), last = new Split("Second half");
            splits.Add(all); splits.Add(first); splits.Add(last);
            if (review.Tracking != null)
            {
                TrackingWindows.Window[] parts = review.Tracking.Parts;
                for (int i = 0; i < parts.Length; i++) { all.Include(parts[i]); (2 * i < parts.Length ? first : last).Include(parts[i]); }
                if (parts.Length >= 4)
                {
                    Split start = new Split("Opening quarter"), end = new Split("Closing quarter");
                    for (int i = 0; i < parts.Length / 4; i++) { start.Include(parts[i]); end.Include(parts[parts.Length - 1 - i]); }
                    splits.Add(start); splits.Add(end);
                }
                return;
            }
            Split l = new Split("Left"), r = new Split("Right");
            for (int i = 0; i < review.Attempts.Count; i++)
            {
                Attempt t = review.Attempts[i];
                all.Include(t);
                (2 * i < review.Attempts.Count ? first : last).Include(t);
                if (t.HasSide) (t.Left ? l : r).Include(t);
            }
            if (l.Rows.Count + r.Rows.Count > 0) { splits.Add(l); splits.Add(r); }
        }

        void Splits(Ui u, ScenarioInfo info)
        {
            if (splits == null) MakeSplits();
            bool track = info.IsTracking;
            Split all = splits[0], early = splits[1], late = splits[2];
            string change = "—";
            if (early.Total > 0 && late.Total > 0)
            {
                double d = 100.0 * late.Hits / late.Total - 100.0 * early.Hits / early.Total;
                change = (d >= 0.05 ? "+" : "") + Num.F(d, 1) + " pp";
            }
            Stat(u, 0, track ? "Scored samples" : "Attempts", Num.Score(track ? all.Total : all.Rows.Count));
            Stat(u, 1, "First half accuracy", Percent(early.Hits, early.Total));
            Stat(u, 2, "Second half accuracy", Percent(late.Hits, late.Total));
            Stat(u, 3, "Accuracy change", change, change.StartsWith("-") ? Theme.Over : Theme.Accent);
            float x = u.X0;
            u.Round(x, PlotTop, Ui.ContentW, PlotHeight, Theme.RoundPanel, Theme.Panel);
            u.Text("Run comparison", x + 21, PlotTop + 19, Theme.Lead, Theme.Text, true);
            u.TextMid(track ? "Scored time slices" : "In order of play", x + Ui.ContentW - 23, PlotTop + 31, Theme.Small, Theme.Muted, false, 1);
            float y = PlotTop + 73;
            u.TextMid("Section", x + 21, y, Theme.Small, Theme.Muted);
            u.TextMid("Accuracy", x + 224, y, Theme.Small, Theme.Muted);
            string[] headings = track ? new string[] { "Samples", "On target", "Off target", "Mean error" }
                : new string[] { info.IsSpray ? "Sprays" : "Attempts", "First shot hit", "Reaction", info.Sequences > 0 ? "Completion" : "Hit time" };
            for (int k = 0; k < 4; k++) u.TextMid(headings[k], x + 644 + k * 150, y, Theme.Small, Theme.Muted, false, 1);
            for (int i = 0; i < splits.Count; i++)
            {
                Split part = splits[i];
                float cy = y + 42 + i * 50;
                u.Divider(x + 21, cy - 25, Ui.ContentW - 42);
                u.TextMid(part.Name, x + 21, cy, Theme.Body, Theme.Text, i == 0);
                u.Round(x + 224, cy - 4, 192, 8, 4, Theme.Hover);
                if (part.Hits > 0) u.Round(x + 224, cy - 4, Math.Max(4, 192f * part.Hits / part.Total), 8, 4, i == 0 ? Theme.Accent : i < 3 ? Theme.Under : Theme.OffAxis);
                u.TextMid(Percent(part.Hits, part.Total), x + 483, cy, Theme.Body, Theme.Text, true, 1);
                string[] cells = track ? new string[] { Num.Score(part.Total), Num.Score(part.Hits), Num.Score(part.Total - part.Hits), part.Measured > 0 ? Num.F(part.Error / part.Measured, 2) + "°" : "—" }
                    : new string[] { part.Rows.Count.ToString(Num.Inv), Percent(part.First, part.Tries), Millis(Median(part.Rows, Response)), Millis(Median(part.Rows, Finish)) };
                for (int k = 0; k < cells.Length; k++) u.TextMid(cells[k], x + 644 + k * 150, cy, Theme.Body, Theme.Text, i == 0, 1);
            }
            Tip(u, "Change is shown in percentage points", track ? "Accuracy is the share of all scored samples on target. Compare the opening and closing parts of your run for a drop in precision."
                : "Accuracy covers shots linked to these attempts. First-shot rates count attempts with a shot. Times are medians of measured values only.");
        }

        void LoadHistory(App a, ScenarioInfo info)
        {
            recent = new List<RunSummary>();
            foreach (RunSummary row in a.P.History)
            {
                if (row.ScenarioId != info.Id || row.RunId == run.Summary.RunId || row.StartedUtc > record.StartedUtc || row.Ranked != run.Summary.Ranked) continue;
                if (row.Rules != record.Rules || row.OpticId != record.OpticId) continue;
                if (info.Rounds == 0 && Math.Abs(row.Duration - record.Duration) > 0.1) continue;
                recent.Add(row);
            }
            recent.Sort(delegate(RunSummary l, RunSummary r) { return l.StartedUtc.CompareTo(r.StartedUtc); });
            if (recent.Count > 11) recent.RemoveRange(0, recent.Count - 11);
            recent.Add(run.Summary);
            previous = recent.Count - 1;
        }

        void History(App a, Ui u, ScenarioInfo info)
        {
            if (recent == null) LoadHistory(a, info);
            double best = 0;
            List<double> v = new List<double>();
            foreach (RunSummary item in recent) { v.Add(item.Score); best = Math.Max(best, item.Score); }
            double median = Analyzer.Median(v);
            string diff = "—";
            if (recent.Count > 1)
            {
                double delta = run.Summary.Score - recent[recent.Count - 2].Score;
                diff = (delta > 0.5 ? "+" : "") + Num.Score(delta);
            }
            Stat(u, 0, "Current points", Num.Score(run.Summary.Score), Theme.Accent);
            Stat(u, 1, "Change since last run", diff);
            Stat(u, 2, "Median points", Num.Score(median));
            Stat(u, 3, "Best in this chart", Num.Score(best));
            float x = u.X0, detail = x + Ui.ContentW - DetailWidth;
            u.Round(x, PlotTop, PlotWidth, PlotHeight, 12, Theme.Panel);
            u.Text(run.Summary.Ranked ? "Recent ranked runs" : "Recent practice runs", x + 19, PlotTop + 18, Theme.Lead, Theme.Text, true);
            historyMode = u.Segments(historyMetrics, historyMode, x + PlotWidth - 226, PlotTop + 13, 208, 34);
            bool points = historyMode == 0;
            double max = points ? Math.Max(100, Math.Ceiling(best / 100) * 100) : 100;
            float left = x + 80, top = PlotTop + 76, width = PlotWidth - 105, height = 197;
            Grid(u, left, top, width, height, max, points ? "" : "%");
            if (u.In.Left || u.In.Right) previous = Math.Max(0, Math.Min(recent.Count - 1, previous + (u.In.Left ? -1 : 1)));
            float stride = width / recent.Count, px = 0, py = 0;
            for (int i = 0; i < recent.Count; i++)
            {
                RunSummary s = recent[i];
                double value = points ? s.Score : s.AccuracyPct;
                float cx = left + stride * (i + 0.5f), cy = top + height * (1 - (float)(value / max));
                bool over = u.Over(cx - stride / 2, top - 12, stride, height + 36);
                if (over && u.In.Pressed) previous = i;
                if (over || i == previous) u.Rect(cx - 1, top - 8, 2, height + 16, Theme.Hover);
                if (i > 0) u.Line(px, py, cx, cy, 2, Theme.Accent);
                u.Circle(cx, cy, 5, Theme.Panel); u.Circle(cx, cy, 3.8f, Theme.Accent);
                if (i == previous) u.Ring(cx, cy, 8, 2, Theme.Text);
                u.TextMid(i == recent.Count - 1 ? "Now" : (i + 1).ToString(Num.Inv), cx, top + height + 19, Theme.Tiny, Theme.Muted, false, 0.5f);
                px = cx; py = cy;
            }
            u.TextMid("Oldest to newest     /     Select a point to inspect a run", x + 20, PlotTop + 324, Theme.Small, Theme.Muted);
            u.Round(detail, PlotTop, DetailWidth, PlotHeight, 12, Theme.Panel);
            RunSummary pick = recent[previous];
            u.Text(pick == run.Summary ? "This run" : "Run " + (previous + 1), detail + 18, PlotTop + 16, Theme.Lead, Theme.Text, true);
            Details(u, detail, 0, "Date", Num.Date(pick.StartedUtc));
            Details(u, detail, 1, "Points", Num.Score(pick.Score), Theme.Accent);
            Details(u, detail, 2, "Accuracy", Num.F(pick.AccuracyPct, 1) + "%");
            Details(u, detail, 3, info.IsTracking ? "Lag" : "Reaction", info.IsTracking ? Millis(pick.LagMs) : pick.MedianReactionMs > 0 ? Millis(pick.MedianReactionMs) : "—");
            Details(u, detail, 4, "Duration", Num.F(pick.Duration, 1) + " s");
            Details(u, detail, 5, "Sensitivity", Num.F(pick.Cm360, 1) + " cm/360");
            if (u.Button("All progress", detail + 18, PlotTop + PlotHeight - 60, DetailWidth - 36, Theme.Mid, Kind.Normal))
                a.Navigate(new ProgressScreen(info.Id));
            Tip(u, recent.Count == 1 ? "Play again to start a trend" : recent.Count + " recent runs in this drill",
                "The chart separates practice and ranked scores. It matches the rules and optic, plus duration for timed drills. Scores are in points.");
        }
    }
}
