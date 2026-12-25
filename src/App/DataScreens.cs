// Progress graphs, the leaderboard and the sensitivity finder.
using System;
using System.Collections.Generic;
using AimTrainer.Core;
using AimTrainer.Online;

namespace AimTrainer.App
{
    /// <summary>A button with the drill's name that opens a list of all drills over the page.</summary>
    public sealed class DrillPicker
    {
        public string Id;
        public bool Open;
        public DrillPicker(string id) { Id = id; }

        /// <summary>Call first in the frame: the page below must not react while the list is open.</summary>
        public void Begin(Ui u) { u.Blocked = Open; }

        public void Button(Ui u, float x, float y)
        {
            string s = Scenarios.Get(Id).Name;
            float w = u.TextW(s, Theme.Body, true) + 52;
            bool over = u.Over(x, y, w, Theme.Low);
            u.Round(x, y, w, Theme.Low, Theme.RoundControl, over ? Theme.Hover : Theme.Raised);
            u.TextMid(s, x + 16, y + 16, Theme.Body, Theme.Text, true);
            float ax = x + w - 20;
            u.Line(ax - 5, y + 14, ax, y + 19, 1.8f, Theme.Muted);
            u.Line(ax, y + 19, ax + 5, y + 14, 1.8f, Theme.Muted);
            if (over && u.In.Pressed) { Open = true; u.In.Pressed = false; }
        }

        /// <summary>Call last. True when another drill was picked.</summary>
        public bool List(App a, Ui u, float x, float y)
        {
            if (!Open) return false;
            u.Blocked = false;
            const float col = 230, row = 30;
            float w = col * 4 + 32, h = 0;
            List<string> groups = LibraryScreen.Groups(false);
            int[] cols = LibraryScreen.Split(groups, 4, 1.2f);
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1) { u.Rect(0, 0, u.W, u.H, Theme.Shade); u.Border(x, y, w, h, Theme.RoundPanel, Theme.Line, Theme.Panel); }
                float cy = y + 12;
                for (int i = 0; i < groups.Count; i++)
                {
                    string g = groups[i];
                    if (i > 0 && cols[i] != cols[i - 1]) cy = y + 12;
                    float cx = x + 16 + cols[i] * col;
                    if (pass == 1) u.Text(g, cx + 10, cy + 8, Theme.Tiny, Theme.Faint);
                    cy += 30;
                    foreach (ScenarioInfo s in Scenarios.All)
                    {
                        if (LibraryScreen.GroupOf(s) != g) continue;
                        if (pass == 1)
                        {
                            bool over = u.Over(cx, cy, col - 8, row);
                            if (over || s.Id == Id) u.Round(cx, cy, col - 8, row, Theme.RoundInner, over ? Theme.Hover : Theme.Raised);
                            u.TextMid(s.Name, cx + 10, cy + row / 2, Theme.Body, a.Best(s.Id) == null ? Theme.Muted : Theme.Text);
                            if (over && u.In.Pressed) { Open = false; Id = s.Id; return true; }
                        }
                        cy += row;
                    }
                    cy += 6;
                    h = Math.Max(h, cy - y + 10);
                }
            }
            if (u.In.Escape || (u.In.Pressed && !u.Over(x, y, w, h))) Open = false;
            return false;
        }
    }

    public sealed class ProgressScreen : Screen
    {
        /// <summary>Flicks of several runs added up.</summary>
        sealed class Detail
        {
            public int Runs;
            public int[] Count = new int[8], Over = new int[8], Under = new int[8], Off = new int[8];
            public string[] DistNames = new string[0];
            public double[] DistHit = new double[0];
            public string[] DistShown = new string[0];
            public readonly List<PeekResult> Peeks = new List<PeekResult>();
            public RunRecord LastRun;
            public RunAnalysis LastAnalysis;
        }

        DrillPicker pick;
        int range = 2;
        List<RunSummary> runs = new List<RunSummary>();
        string[] labels = new string[0];
        Detail detail;
        int asked;

        public ProgressScreen(string id) { pick = new DrillPicker(id); }
        public DrillPicker Picker { get { return pick; } }

        public override void Enter(App a)
        {
            if (pick.Id == null)
            {
                pick.Id = "wide_flick";
                for (int i = a.P.History.Count - 1; i >= 0; i--)
                {
                    ScenarioInfo s = Scenarios.Get(a.P.History[i].ScenarioId);
                    if (s != null && !s.IsWarmup && !Drills.IsTest(s.Id)) { pick.Id = s.Id; break; }
                }
            }
            Load(a);
        }

        void Load(App a)
        {
            DateTime from = range == 0 ? a.UtcNow.AddDays(-7) : range == 1 ? a.UtcNow.AddDays(-30) : DateTime.MinValue;
            runs = new List<RunSummary>();
            foreach (RunSummary s in a.P.History)
                if (s.ScenarioId == pick.Id && s.StartedUtc >= from && s.Mode != "warmup") runs.Add(s);
            if (runs.Count > 120) runs.RemoveRange(0, runs.Count - 120);
            labels = new string[runs.Count];
            for (int i = 0; i < labels.Length; i++) labels[i] = Num.Date(runs[i].StartedUtc);
            detail = null;
            int ticket = ++asked;
            List<RunSummary> list = runs;
            a.Work.Post(delegate { return ReadDetail(a, list); }, delegate(object o, Exception e)
            {
                if (ticket != asked) return;
                detail = e == null ? (Detail)o : new Detail();
            });
        }

        /// <summary>Directions and distances are not in the summaries, so the last runs are read again.</summary>
        static Detail ReadDetail(App a, List<RunSummary> list)
        {
            Detail d = new Detail();
            List<FlickResult> all = new List<FlickResult>();
            for (int i = list.Count - 1; i >= 0 && d.Runs < 10; i--)
            {
                RunRecord r = a.Data.LoadRun(list[i].RunId);
                if (r == null) continue;
                RunAnalysis an = Analyzer.Analyze(r);
                if (d.LastRun == null) { d.LastRun = r; d.LastAnalysis = an; }
                d.Runs++;
                all.AddRange(an.Flicks);
                d.Peeks.AddRange(an.Peeks);
            }
            float lo = float.MaxValue, hi = 0;
            foreach (FlickResult f in all)
            {
                int k = (((int)Math.Floor((f.DirectionDeg + 22.5f) / 45)) % 8 + 8) % 8;
                d.Count[k]++;
                if (f.Class == FlickClass.Overshoot) d.Over[k]++;
                else if (f.Class == FlickClass.Undershoot) d.Under[k]++;
                else if (f.Class == FlickClass.OffAxis) d.Off[k]++;
                lo = Math.Min(lo, f.DistanceDeg); hi = Math.Max(hi, f.DistanceDeg);
            }
            if (all.Count < 8) return d;
            const int bins = 4;
            d.DistNames = new string[bins]; d.DistHit = new double[bins]; d.DistShown = new string[bins];
            double step = Math.Max(0.1, (hi - lo) / bins);
            int dec = step < 2 ? 1 : 0;
            for (int b = 0; b < bins; b++)
            {
                int n = 0, first = 0;
                foreach (FlickResult f in all)
                {
                    if (Math.Min(bins - 1, (int)((f.DistanceDeg - lo) / step)) != b) continue;
                    n++;
                    if (f.Killed && f.Misses == 0) first++;
                }
                d.DistNames[b] = Num.F(lo + b * step, dec) + " to " + Num.F(lo + (b + 1) * step, dec) + "\u00B0";
                d.DistHit[b] = n == 0 ? double.NaN : 100.0 * first / n;
                d.DistShown[b] = n == 0 ? "\u2013" : Num.F(d.DistHit[b], 0) + "%";
            }
            return d;
        }

        delegate double Pick(RunSummary s);
        double[] Values(Pick p)
        {
            double[] v = new double[runs.Count];
            for (int i = 0; i < v.Length; i++) v[i] = p(runs[i]);
            return v;
        }
        static double Pos(double v) { return v > 0 ? v : double.NaN; }

        public override void Draw(App a, Ui u)
        {
            pick.Begin(u);
            float x = u.X0, right = x + Ui.ContentW;
            if (u.Header("Progress", null)) { a.Home(); return; }
            pick.Button(u, x, 88);
            int r = u.Segments(new string[] { "7 days", "30 days", "All" }, range, right - 240, 88, 240, Theme.Low);
            if (r != range) { range = r; Load(a); }
            ScenarioInfo info = Scenarios.Get(pick.Id);
            if (runs.Count == 0)
            {
                bool any = false;
                foreach (RunSummary s in a.P.History) if (s.ScenarioId == pick.Id) any = true;
                u.Text(any ? "Nothing in this time range" : "No runs of this drill yet", x, 230, Theme.Title, Theme.Text, true);
                u.Text(any ? "Pick a longer range above." : "Play it once and your first values show up here.", x, 270, Theme.Body, Theme.Muted);
                if (!any && u.Button("Start " + info.Name, x, 318, u.TextW("Start " + info.Name, Theme.Lead, true) + 56, Theme.Big, Kind.Primary)) { Flows.Drill(a, info.Id, null); return; }
            }
            else
            {
                u.TextMid(Num.Count(runs.Count, "run", "runs"), x + u.TextW(info.Name, Theme.Body, true) + 68, 104, Theme.Small, Theme.Faint);
                if (runs.Count == 1) { if (OneRun(a, u, info, x, 140)) return; }
                else Charts(a, u, info, x, 140);
                Side(a, u, info, x + 790, 140, 330);
            }
            if (pick.List(a, u, x, 126)) Load(a);
        }

        /// <summary>A chart with one point says nothing, so the numbers of that run are shown instead. True when the screen changed.</summary>
        bool OneRun(App a, Ui u, ScenarioInfo info, float x, float y)
        {
            RunSummary s = runs[0];
            int all = 0;
            foreach (RunSummary h in a.P.History) if (h.ScenarioId == pick.Id && h.Mode != "warmup") all++;
            u.Text(all > 1 ? "One run in this time range" : "One run so far", x, y, Theme.Title, Theme.Text, true);
            u.Text(all > 1 ? "Pick a longer range above to see a trend." : "Play it again to see a trend.", x, y + 36, Theme.Body, Theme.Muted);
            List<string> n = new List<string>(), v = new List<string>();
            n.Add(info.ScoreRule == ScoreRule.Reaction ? "Median" : "Score"); v.Add(RoundView.Score(info, s));
            n.Add("Skill, 0 to 100"); v.Add(Num.F(s.SkillScore, 0));
            if (info.IsTracking)
            {
                n.Add("On target"); v.Add(Num.F(s.OnTargetPct, 0) + "%");
                n.Add("Following late"); v.Add(Num.F(Math.Max(0, s.LagMs), 0) + " ms");
                n.Add("Tremble"); v.Add(Some(s.ShakeDegS, 1, "\u00B0/s"));
            }
            else if (info.Rounds > 0)
            {
                if (info.IsSpray) { n.Add("First bullets"); v.Add(s.FirstHits + " of " + s.FirstShots); n.Add("Later bullets"); v.Add(s.Won - s.FirstHits + " of " + (s.Rounds - s.FirstShots)); }
                else if (info.ScoreRule != ScoreRule.Reaction) { n.Add("Until the hit"); v.Add(Some(s.MedianMs, 0, " ms")); }
                if (info.ScoreRule != ScoreRule.Count) { n.Add(info.ScoreRule == ScoreRule.Reaction ? "Good tries" : info.Fight > 0 ? "Enemies hit" : "Rounds won"); v.Add(s.Won + " of " + info.Rounds); }
                if (!info.IsSpray) n.Add("Fastest"); if (!info.IsSpray) v.Add(Some(s.BestMs, 0, " ms"));
                if (info.Walk > 1) { n.Add("Corners left open"); v.Add(s.LeftOpen + " of " + s.Corners); n.Add("Opened too wide"); v.Add(s.WideCorners.ToString(Num.Inv)); }
                if (info.Walk == 1) { n.Add("Stood at the first shot"); v.Add(s.StillShots + " of " + s.StepShots); }
                if (info.IsPeek) { n.Add("Reaction"); v.Add(Some(s.MedianReactionMs, 0, " ms")); n.Add("On the head"); v.Add(info.HasFriends ? s.Heads.ToString(Num.Inv) : s.Heads + " of " + s.Won); }
                if (info.IsFlash) { n.Add("Flashes dodged"); v.Add(s.Dodged + " of " + s.Flashes); n.Add("Blind, average"); v.Add(Num.F(s.BlindMs, 0) + " ms"); n.Add("Looking back after"); v.Add(Some(s.BackMs, 0, " ms")); }
                if (s.PlacementCount > 0) { n.Add("Crosshair away from head height"); v.Add(Num.F(s.PlacementHeightDeg, 1) + "\u00B0"); }
            }
            else
            {
                n.Add("Too far"); v.Add(Num.F(s.OvershootPct, 0) + "%");
                n.Add("Too short"); v.Add(Num.F(s.UndershootPct, 0) + "%");
                n.Add("Time per target"); v.Add(Some(s.MedianTotalMs, 0, " ms"));
                n.Add("Accuracy"); v.Add(Num.F(s.AccuracyPct, 0) + "%");
            }
            const float w = 720, row = 40;
            y += 84;
            for (int i = 0; i < n.Count; i++, y += row)
            {
                u.Rect(x, y, w, 1, Theme.Line);
                u.TextMid(n[i], x, y + row / 2, Theme.Body, Theme.Muted);
                u.TextMid(v[i], x + w, y + row / 2, Theme.Body, Theme.Text, true, 1);
            }
            u.Rect(x, y, w, 1, Theme.Line);
            if (!u.Button("Play again", x, y + 24, 160, Theme.Big, Kind.Primary)) return false;
            Flows.Drill(a, info.Id, null);
            return true;
        }
        static string Some(double v, int dec, string unit) { return v > 0 ? Num.F(v, dec) + unit : "\u2013"; }

        void Charts(App a, Ui u, ScenarioInfo info, float x, float y)
        {
            const float w = 360, gap = 34;
            float h = (u.H - y - 24 - 26) / 2;
            FlickClass dot = FlickClass.Clean;
            u.LineChart("Skill, 0 to 100", new Series[] { new Series("Skill", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.SkillScore; })) }, labels, x, y, w, h, "", 0, false, 100);
            float x2 = x + w + gap, y2 = y + h + 26;
            if (info.IsTracking)
            {
                u.LineChart("On target", new Series[] { new Series("On target", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.OnTargetPct; })) }, labels, x2, y, w, h, "%", 0, true, 100);
                u.LineChart("Following late, ms", new Series[] { new Series("Late", Theme.Accent, dot, Values(delegate(RunSummary s) { return Math.Max(0, s.LagMs); })) }, labels, x, y2, w, h, " ms", 0, true, 0);
                u.LineChart("Tremble, degrees per second", new Series[] { new Series("Tremble", Theme.Accent, dot, Values(delegate(RunSummary s) { return Pos(s.ShakeDegS); })) }, labels, x2, y2, w, h, "\u00B0/s", 1, true, 0);
                return;
            }
            if (info.IsFlash)
            {
                u.LineChart("Rounds won", new Series[] { new Series("Won", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.Won; })) }, labels, x2, y, w, h, "", 0, true, info.Rounds);
                u.LineChart("Blind on average, ms", new Series[] { new Series("Blind", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.BlindMs; })) }, labels, x, y2, w, h, " ms", 0, true, 0);
                u.LineChart("Looking back after the flash, ms", new Series[] { new Series("Back", Theme.Accent, dot, Values(delegate(RunSummary s) { return Pos(s.BackMs); })) }, labels, x2, y2, w, h, " ms", 0, false, 0);
                return;
            }
            if (info.IsSpray)
            {
                u.LineChart("Bullets that hit", new Series[] { new Series("Hit", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.Won; })) }, labels, x2, y, w, h, "", 0, true, info.Rounds);
                u.LineChart("First " + SpraySummary.First + " bullets, %", new Series[] { new Series("First", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.FirstShots > 0 ? 100.0 * s.FirstHits / s.FirstShots : double.NaN; })) }, labels, x, y2, w, h, "%", 0, true, 100);
                u.LineChart("Later bullets, %", new Series[] { new Series("Later", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.Rounds > s.FirstShots ? 100.0 * (s.Won - s.FirstHits) / (s.Rounds - s.FirstShots) : double.NaN; })) }, labels, x2, y2, w, h, "%", 0, true, 100);
                return;
            }
            if (info.Rounds > 0)
            {
                u.LineChart("Until the hit, ms", new Series[] { new Series("Median", Theme.Accent, dot, Values(delegate(RunSummary s) { return Pos(s.MedianMs); })) }, labels, x2, y, w, h, " ms", 0, false, 0);
                if (info.IsPeek) u.LineChart("Reaction, ms", new Series[] { new Series("Reaction", Theme.Accent, dot, Values(delegate(RunSummary s) { return Pos(s.MedianReactionMs); })) }, labels, x, y2, w, h, " ms", 0, false, 0);
                else u.LineChart(info.ScoreRule == ScoreRule.Reaction ? "Good tries" : info.Sequences > 0 ? "Targets hit in the right order" : "Rounds won", new Series[] { new Series("Won", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.Won; })) }, labels, x, y2, w, h, "", 0, true, info.Rounds);
                if (info.Walk > 1) u.LineChart("Corners checked in time, %", new Series[] { new Series("Checked", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.Corners > 0 ? 100.0 * (s.Corners - s.LeftOpen) / s.Corners : double.NaN; })) }, labels, x2, y2, w, h, "%", 0, true, 100);
                else if (info.Walk > 0) u.LineChart("Stood at the first shot, %", new Series[] { new Series("Stood", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.StepShots > 0 ? 100.0 * s.StillShots / s.StepShots : double.NaN; })) }, labels, x2, y2, w, h, "%", 0, true, 100);
                else if (info.Id == "angle_hold" || info.IsPeek) u.LineChart("Crosshair away from head height, degrees", new Series[] { new Series("Away", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.PlacementCount > 0 ? s.PlacementHeightDeg : double.NaN; })) }, labels, x2, y2, w, h, "\u00B0", 1, true, 0);
                else u.LineChart("Fastest, ms", new Series[] { new Series("Fastest", Theme.Accent, dot, Values(delegate(RunSummary s) { return Pos(s.BestMs); })) }, labels, x2, y2, w, h, " ms", 0, false, 0);
                return;
            }
            u.LineChart("Missed first movements, %", new Series[] {
                new Series("Too far", Theme.Over, FlickClass.Overshoot, Values(delegate(RunSummary s) { return s.OvershootPct; })),
                new Series("Too short", Theme.Under, FlickClass.Undershoot, Values(delegate(RunSummary s) { return s.UndershootPct; })) }, labels, x2, y, w, h, "%", 0, true, 100);
            u.LineChart("Time per target, ms", new Series[] { new Series("Time", Theme.Accent, dot, Values(delegate(RunSummary s) { return Pos(s.MedianTotalMs); })) }, labels, x, y2, w, h, " ms", 0, false, 0);
            u.LineChart("Accuracy, %", new Series[] { new Series("Accuracy", Theme.Accent, dot, Values(delegate(RunSummary s) { return Pos(s.AccuracyPct); })) }, labels, x2, y2, w, h, "%", 0, false, 100);
        }

        /// <summary>The last runs of a drill with peeking enemies, added up.</summary>
        void PeekSide(Ui u, float x, float y, float w)
        {
            int hit = 0, head = 0, soon = 0, friends = 0, shot = 0, over = 0, all = detail.Peeks.Count;
            List<double> left = new List<double>(), right = new List<double>();
            foreach (PeekResult k in detail.Peeks)
            {
                if (k.End == TryEnd.TooSoon) soon++;
                if (k.End == TryEnd.LeftAlone || k.End == TryEnd.WrongShot) friends++;
                if (k.End == TryEnd.WrongShot) shot++;
                if (k.End == TryEnd.FightOver) over++;
                if (k.End != TryEnd.Hit) continue;
                hit++;
                if (k.Head) head++;
                (k.FromLeft ? left : right).Add(k.HitMs);
            }
            u.Text("Every peek", x, y, Theme.Body, Theme.Text, true);
            u.Text("Last " + Num.Count(detail.Runs, "run", "runs"), x, y + 20, Theme.Tiny, Theme.Faint);
            all -= friends;
            string[] n = { "Hit", "On the head", friends > 0 ? "Friends shot" : over > 0 ? "Fight already lost" : "Shot too soon", "Missed", "From the left", "From the right" };
            string[] v = { hit + " of " + all, head + " of " + hit, friends > 0 ? shot + " of " + friends : (over > 0 ? over : soon).ToString(Num.Inv), (all - hit - soon - over).ToString(Num.Inv), Middle(left), Middle(right) };
            y += 46;
            for (int i = 0; i < n.Length; i++, y += 36)
            {
                u.Divider(x, y, w);
                u.TextMid(n[i], x, y + 18, Theme.Body, Theme.Muted);
                u.TextMid(v[i], x + w, y + 18, Theme.Body, Theme.Text, false, 1);
            }
        }

        /// <summary>The last runs of the flash drill, added up.</summary>
        void FlashSide(Ui u, float x, float y, float w)
        {
            int from = Math.Max(0, runs.Count - 10), count = 0, flashes = 0, dodged = 0, won = 0, rounds = 0, first = 0;
            List<double> away = new List<double>(), back = new List<double>(), head = new List<double>();
            for (int i = from; i < runs.Count; i++)
            {
                RunSummary s = runs[i];
                count++; flashes += s.Flashes; dodged += s.Dodged; won += s.Won; rounds += s.Rounds; first += s.ShotFirst;
                if (s.AwayMs != 0) away.Add(s.AwayMs);
                if (s.BackMs > 0) back.Add(s.BackMs);
                if (s.MedianMs > 0) head.Add(s.MedianMs);
            }
            u.Text("Every flash", x, y, Theme.Body, Theme.Text, true);
            u.Text("Last " + Num.Count(count, "run", "runs"), x, y + 20, Theme.Tiny, Theme.Faint);
            string[] n = { "Rounds won", "Flashes dodged", "Safe before the flash", "Looking back after", "Until the head hit", "Enemy shot first" };
            string[] v = { won + " of " + rounds, dodged + " of " + flashes, away.Count == 0 ? "\u2013" : Middle(away), Middle(back), Middle(head), first.ToString(Num.Inv) };
            y += 46;
            for (int i = 0; i < n.Length; i++, y += 36)
            {
                u.Divider(x, y, w);
                u.TextMid(n[i], x, y + 18, Theme.Body, Theme.Muted);
                u.TextMid(v[i], x + w, y + 18, Theme.Body, Theme.Text, false, 1);
            }
        }

        static string Middle(List<double> ms)
        {
            if (ms.Count == 0) return "\u2013";
            ms.Sort();
            return Num.F((ms[(ms.Count - 1) / 2] + ms[ms.Count / 2]) / 2, 0) + " ms";
        }

        void Side(App a, Ui u, ScenarioInfo info, float x, float y, float w)
        {
            RunSummary best = a.Best(info.Id);
            u.Text("Best score", x, y, Theme.Body, Theme.Text, true);
            u.Text(best == null ? "No ranked run yet" : RoundView.Score(info, best) + ", " + Num.Ago(best.StartedUtc, a.UtcNow), x + w, y, Theme.Body, Theme.Muted, false, 1);
            if (u.Link("How your hand moves", x + w, y + 26, Theme.Small, Theme.Accent, 1)) { a.Go(new MovementScreen(info.Id, delegate { a.Go(this); })); return; }
            if (detail == null) { u.Text("Reading your last runs", x, y + 40, Theme.Small, Theme.Faint); return; }
            if (detail.LastRun != null && ReplayScreen.Has(detail.LastRun, detail.LastAnalysis) && u.Link("Replay the last run", x, y + 26, Theme.Small, Theme.Accent))
            {
                Detail d = detail;
                a.Go(new ReplayScreen(d.LastRun, d.LastAnalysis, delegate { a.Go(this); }));
                return;
            }
            if (info.IsPeek) { PeekSide(u, x, y + 66, w); return; }
            if (info.IsFlash) { FlashSide(u, x, y + 66, w); return; }
            int flicks = 0;
            foreach (int n in detail.Count) flicks += n;
            if (info.IsTracking || flicks == 0) { u.Para("Directions and distances are measured in drills where you flick to single targets.", x, y + 70, w, Theme.Body, Theme.Faint); return; }
            u.Text("Where first movements miss", x, y + 66, Theme.Body, Theme.Text, true);
            u.Text("Last " + Num.Count(detail.Runs, "run", "runs"), x, y + 86, Theme.Tiny, Theme.Faint);
            u.DirectionChart(detail.Count, detail.Over, detail.Under, detail.Off, x + w / 2, y + 206, 82);
            float ly = y + 324, lx = x;
            FlickClass[] k = { FlickClass.Overshoot, FlickClass.Undershoot, FlickClass.OffAxis };
            string[] names = { "too far", "too short", "sideways" };
            for (int i = 0; i < 3; i++)
            {
                u.Marker(k[i], lx + 6, ly, 5, Ui.ClassColor(k[i]));
                u.TextMid(names[i], lx + 17, ly, Theme.Tiny, Theme.Muted);
                lx += u.TextW(names[i], Theme.Tiny, false) + 38;
            }
            u.Text("Hit with the first shot, by distance", x, y + 352, Theme.Body, Theme.Text, true);
            if (detail.DistNames.Length == 0) u.Text("Needs a few more flicks", x, y + 380, Theme.Small, Theme.Faint);
            else u.Bars(detail.DistNames, detail.DistHit, detail.DistShown, 100, Theme.Accent, x, y + 378, w, 27, 92);
        }
    }

    public sealed class LeaderboardScreen : Screen
    {
        readonly DrillPicker pick;
        IList<LeaderboardRow> rows;
        int asked;
        float scroll;
        bool online;
        double askedAt = -1000;

        public LeaderboardScreen(string id) { pick = new DrillPicker(id); }
        public LeaderboardScreen(string id, bool online) : this(id) { this.online = online; tabChosen = true; }
        readonly bool tabChosen;

        public override void Enter(App a)
        {
            if (pick.Id == null)
            {
                pick.Id = "wide_flick";
                for (int i = a.P.History.Count - 1; i >= 0; i--) if (a.P.History[i].Ranked) { pick.Id = a.P.History[i].ScenarioId; break; }
            }
            if (!a.OnlineThere) online = false;
            else if (!tabChosen) online = a.OnlineOn || !a.OnlineAsked;
            Load(a);
        }

        void Load(App a)
        {
            rows = null;
            scroll = 0;
            askedAt = -1000;
            int ticket = ++asked;
            string id = pick.Id;
            a.Work.Post(delegate { return a.Data.Leaderboard(id); }, delegate(object o, Exception e)
            {
                if (ticket != asked) return;
                rows = e == null ? (IList<LeaderboardRow>)o : new List<LeaderboardRow>();
                if (e != null) a.Tell("The leaderboard could not be read: " + e.Message);
            });
        }

        public override void Draw(App a, Ui u)
        {
            pick.Begin(u);
            float x = u.X0, right = x + Ui.ContentW;
            const float w = 720;
            if (u.Header("Leaderboard", null)) { a.Home(); return; }
            pick.Button(u, x, 88);
            if (a.OnlineThere)
            {
                int tab = u.Segments(new string[] { "Online", "Friends" }, online ? 0 : 1, x + w - 210, 88, 200, Theme.Low);
                if ((tab == 0) != online) { online = tab == 0; scroll = 0; }
                if (online && u.Link("Copy public link", right, 39, Theme.Body, Theme.Accent, 1)) a.CopyBoardLink(pick.Id);
            }
            if (online && !a.OnlineOn) Ask(a, u, x);
            else if (online) OnlineTab(a, u, x, w);
            else if (!FriendsTab(a, u, x, w)) return;
            if (pick.List(a, u, x, 126)) Load(a);
        }

        /// <summary>The one question before anything is sent: what, under which name, who sees it.</summary>
        void Ask(App a, Ui u, float x)
        {
            float y = 168;
            u.Text("Compare your scores with everybody?", x, y, Theme.Title, Theme.Text, true);
            if (a.OnlineAddress != null || a.DemoBoard != null)
            {
                u.Text("Leaderboard address", x + 710, y + 3, Theme.Lead, Theme.Text, true);
                string address = a.OnlineAddress ?? "https://leaderboard.example";
                float height = 0;
                // Long addresses have no spaces. Show the complete destination, including any path.
                for (int i = 0; i < address.Length; )
                {
                    int count = Math.Min(72, address.Length - i);
                    while (count > 1 && u.TextW(address.Substring(i, count), Theme.Body, false) > 395) count--;
                    u.Text(address.Substring(i, count), x + 710, y + 44 + height, Theme.Body, Theme.Accent);
                    height += 23;
                    i += count;
                }
                u.Para("Each board has its own sharing setting. If you played online in an older version, confirm your original board first to reconnect your scores.",
                    x + 710, y + 66 + height, 395, Theme.Body, Theme.Muted);
            }
            y += 44 + u.Para("Your next ranked runs will go to the online leaderboard. Anyone can see your display name and best scores on the web. Players can race against your best runs in the trainer.", x, y + 44, 640, Theme.Body, Theme.Muted) + 24;
            string[] what = { "Your name", "A player number and key", "Each ranked run" };
            string[] how = { a.P.Name + ". You can change it in Settings.", "Made up at random, so your scores belong together.", "Drill, score, accuracy, time, and the score at each second." };
            u.Text("This is sent", x, y, Theme.Small, Theme.Faint);
            y += 28;
            for (int i = 0; i < what.Length; i++)
            {
                u.Divider(x, y, 640);
                u.TextMid(what[i], x, y + 20, Theme.Body, Theme.Text);
                u.TextMid(u.Fit(how[i], 440, Theme.Body), x + 200, y + 20, Theme.Body, Theme.Muted);
                y += 40;
            }
            u.Divider(x, y, 640);
            y += 16;
            y += u.Para("Never your mouse movements, your settings or anything else about your PC. In Settings you can turn it off and delete your online scores at any time.", x, y, 640, Theme.Body, Theme.Muted) + 28;
            if (u.Button("Turn on", x, y, 200, Theme.Big, Kind.Primary)) { a.AnswerOnline(true); askedAt = -1000; return; }
            if (u.Button("Not now", x + 212, y, 120, Theme.Big, Kind.Quiet)) { a.AnswerOnline(false); online = false; }
        }

        void OnlineTab(App a, Ui u, float x, float w)
        {
            BoardState b = a.OnlineRows(pick.Id);
            // Fresh when it opens and once a minute while it is looked at
            if (a.Time - askedAt > 60) { askedAt = a.Time; a.RefreshOnline(pick.Id); b = a.OnlineRows(pick.Id); }
            bool known = b.FetchedUtc > DateTime.MinValue;
            string problem = b.Error ?? a.OnlineProblem;

            float sx = x + 800, sw = 320;
            u.Text("Your place", sx, 92, Theme.Small, Theme.Faint);
            RunSummary best = a.Best(pick.Id);
            u.Text(b.MyRank > 0 ? Num.Score(b.MyRank) + (b.MyRankIsAtLeast ? "+" : "") : known ? "None yet" : "Not known", sx, 114, Theme.Hero, b.MyRank > 0 ? Theme.Text : Theme.Faint, true);
            string about = best == null ? "Play a ranked run to get one." : "Your best on this PC is " + RoundView.Score(Scenarios.Get(pick.Id), best)
                + (Scenarios.Get(pick.Id).ScoreRule == ScoreRule.Reaction ? ", " + Num.Score(best.Score) + " points." : ".")
                + (known && b.MyRank == 0 ? " Only runs from after you turned this on are sent." : "");
            float y = 164 + u.Para(about, sx, 164, sw, Theme.Body, Theme.Muted) + 20;
            if (known) { u.Text(b.Loading ? "Updating" : "Updated " + Num.Ago(b.FetchedUtc, a.UtcNow), sx, y, Theme.Small, Theme.Faint); y += 24; }
            if (known && problem != null) y += u.Para(problem, sx, y, sw, Theme.Small, Theme.Warn) + 8;
            u.Para("Scores come from the players' own PCs, so take a surprising one with a grain of salt.", sx, y, sw, Theme.Small, Theme.Faint);

            if (b.Rows.Count > 0) { Table(a, u, x, w, b.Rows, pick.Id); return; }
            if (!known && problem == null) { u.Text("One moment", x, 164, Theme.Body, Theme.Faint); return; }
            u.Text(known ? "Nobody is on this board yet" : "No board to show right now", x, 230, Theme.Title, Theme.Text, true);
            u.Para(known ? "Your next ranked run could be the first." : problem + " New ranked runs are kept and sent later.", x, 270, 640, Theme.Body, Theme.Muted);
            if (known) StartButton(a, u, x);
            else if (u.Button("Try again", x, 330, 160, Theme.Big, Kind.Normal, !b.Loading)) askedAt = -1000;
        }

        bool StartButton(App a, Ui u, float x)
        {
            string label = "Start " + Scenarios.Get(pick.Id).Name;
            if (!u.Button(label, x, 318, u.TextW(label, Theme.Lead, true) + 56, Theme.Big, Kind.Primary)) return false;
            a.RunSeconds = 60;
            a.Adaptive = false;
            Flows.Drill(a, pick.Id, null);
            return true;
        }

        /// <summary>False when another page was opened.</summary>
        bool FriendsTab(App a, Ui u, float x, float w)
        {
            // Sharing
            float sx = x + 800, sw = 320;
            u.Text("Play against friends", sx, 92, Theme.Lead, Theme.Text, true);
            u.Para("Send them your score code in any chat. Paste theirs here, and you see each other's best scores. Nothing is uploaded.", sx, 124, sw, Theme.Body, Theme.Muted);
            u.Para("Only ranked runs count: full length, normal target size and speed.", sx, 196, sw, Theme.Small, Theme.Faint);
            if (u.Button("Copy my score code", sx, 250, sw, Theme.Mid, Kind.Normal))
            {
                bool any = false;
                foreach (RunSummary s in a.P.History) any |= s.Ranked;
                if (!any) a.Tell("Play one ranked run first, then there is a score to share.");
                else if (a.Headless || a.Win.SetClipboardText(ScoreCode.Export(a.P))) a.Tell("Copied. Paste it into a chat with your friend.");
                else a.Tell("Another program is using the clipboard. Try again.");
            }
            if (u.Button("Paste a friend's code", sx, 304, sw, Theme.Mid, Kind.Normal)) Import(a, a.Headless ? "" : a.Win.GetClipboardText());

            float y = 144;
            if (rows == null) u.Text("One moment", x, y + 20, Theme.Body, Theme.Faint);
            else if (rows.Count == 0)
            {
                u.Text("Nobody has a score here yet", x, 230, Theme.Title, Theme.Text, true);
                u.Text("A ranked run puts you on the board: full length, normal size and speed.", x, 270, Theme.Body, Theme.Muted);
                if (StartButton(a, u, x)) return false;
            }
            else return Table(a, u, x, w, rows, null);
            return true;
        }

        /// <summary>boardId null = the list on this PC. False when a race was opened.</summary>
        bool Table(App a, Ui u, float x, float w, IList<LeaderboardRow> rows, string boardId)
        {
            Predicate<LeaderboardRow> can = delegate(LeaderboardRow r) { return boardId == null || a.OnlineRows(boardId).HasCourse(r); };
            int hit = ScoreTable.Draw(a, u, Scenarios.Get(pick.Id), rows, x, 144, w, u.H - 174, ref scroll, can);
            if (hit < 0) return true;
            a.Go(new RaceScreen(Race.Against(a, pick.Id, rows[hit], boardId), delegate { a.Go(this); }));
            return false;
        }

        void Import(App a, string text)
        {
            ScoreCard card;
            if (string.IsNullOrEmpty(text) || !ScoreCode.TryImport(text, out card)) { a.Tell("There is no valid score code in the clipboard. Copy the whole line your friend sent."); return; }
            if (card.ProfileId == a.P.Id) { a.Tell("That is your own code. Send it to a friend."); return; }
            a.Work.Post(delegate { a.Data.SaveImport(card); return null; }, delegate(object o, Exception e)
            {
                a.Tell(e == null ? "Added " + Num.Count(card.Rows.Count, "score", "scores") + " from " + card.Name + "." : "The code could not be saved: " + e.Message);
                Load(a);
            });
        }
    }
}
