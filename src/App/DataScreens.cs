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
                    if (s != null && !s.IsWarmup && s.Id != "sens_mix") { pick.Id = s.Id; break; }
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
                if (info.ScoreRule != ScoreRule.Reaction) { n.Add("Until the hit"); v.Add(Some(s.MedianMs, 0, " ms")); }
                if (info.ScoreRule != ScoreRule.Count) { n.Add(info.ScoreRule == ScoreRule.Reaction ? "Good tries" : "Rounds won"); v.Add(s.Won + " of " + info.Rounds); }
                n.Add("Fastest"); v.Add(Some(s.BestMs, 0, " ms"));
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
            if (info.Rounds > 0)
            {
                u.LineChart("Until the hit, ms", new Series[] { new Series("Median", Theme.Accent, dot, Values(delegate(RunSummary s) { return Pos(s.MedianMs); })) }, labels, x2, y, w, h, " ms", 0, false, 0);
                u.LineChart(info.ScoreRule == ScoreRule.Reaction ? "Good tries" : "Rounds won", new Series[] { new Series("Won", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.Won; })) }, labels, x, y2, w, h, "", 0, true, info.Rounds);
                if (info.Id == "angle_hold") u.LineChart("Crosshair away from head height, degrees", new Series[] { new Series("Away", Theme.Accent, dot, Values(delegate(RunSummary s) { return s.PlacementCount > 0 ? s.PlacementHeightDeg : double.NaN; })) }, labels, x2, y2, w, h, "\u00B0", 1, true, 0);
                else u.LineChart("Fastest, ms", new Series[] { new Series("Fastest", Theme.Accent, dot, Values(delegate(RunSummary s) { return Pos(s.BestMs); })) }, labels, x2, y2, w, h, " ms", 0, false, 0);
                return;
            }
            u.LineChart("Missed first movements, %", new Series[] {
                new Series("Too far", Theme.Over, FlickClass.Overshoot, Values(delegate(RunSummary s) { return s.OvershootPct; })),
                new Series("Too short", Theme.Under, FlickClass.Undershoot, Values(delegate(RunSummary s) { return s.UndershootPct; })) }, labels, x2, y, w, h, "%", 0, true, 100);
            u.LineChart("Time per target, ms", new Series[] { new Series("Time", Theme.Accent, dot, Values(delegate(RunSummary s) { return Pos(s.MedianTotalMs); })) }, labels, x, y2, w, h, " ms", 0, false, 0);
            u.LineChart("Accuracy, %", new Series[] { new Series("Accuracy", Theme.Accent, dot, Values(delegate(RunSummary s) { return Pos(s.AccuracyPct); })) }, labels, x2, y2, w, h, "%", 0, false, 100);
        }

        void Side(App a, Ui u, ScenarioInfo info, float x, float y, float w)
        {
            RunSummary best = a.Best(info.Id);
            u.Text("Best score", x, y, Theme.Body, Theme.Text, true);
            u.Text(best == null ? "No ranked run yet" : RoundView.Score(info, best) + ", " + Num.Ago(best.StartedUtc, a.UtcNow), x + w, y, Theme.Body, Theme.Muted, false, 1);
            if (detail == null) { u.Text("Reading your last runs", x, y + 40, Theme.Small, Theme.Faint); return; }
            if (detail.LastRun != null && (info.IsTracking || detail.LastAnalysis.Flicks.Count > 0) && u.Link("Replay the last run", x, y + 26, Theme.Small, Theme.Accent))
            {
                Detail d = detail;
                a.Go(new ReplayScreen(d.LastRun, d.LastAnalysis, delegate { a.Go(this); }));
                return;
            }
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
            y += 44 + u.Para("Your ranked runs from now on go to the online leaderboard. Anyone with this trainer can see it.", x, y + 44, 640, Theme.Body, Theme.Muted) + 24;
            string[] what = { "Your name", "A player number and key", "Each ranked run" };
            string[] how = { a.P.Name + ". You can change it in Settings.", "Made up at random, so your scores belong together.", "Drill, score, accuracy and time." };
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

            if (b.Rows.Count > 0) { Table(a, u, x, w, b.Rows); return; }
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
            else Table(a, u, x, w, rows);
            return true;
        }

        void Table(App a, Ui u, float x, float w, IList<LeaderboardRow> rows)
        {
            float y = 144;
            u.Text("Name", x + 60, y, Theme.Tiny, Theme.Faint);
            u.Text("Score", x + 440, y, Theme.Tiny, Theme.Faint, false, 1);
            u.Text("Accuracy", x + 550, y, Theme.Tiny, Theme.Faint, false, 1);
            u.Text("When", x + w - 20, y, Theme.Tiny, Theme.Faint, false, 1);
            y += 26;
            const float row = 46;
            ScenarioInfo shown = Scenarios.Get(pick.Id);
            bool count = shown.ScoreRule == ScoreRule.Count;
            float h = u.H - y - 30, off = u.BeginScroll(ref scroll, x, y, w, h, rows.Count * row);
            for (int i = 0; i < rows.Count; i++)
            {
                LeaderboardRow r = rows[i];
                float ry = y + i * row - off, cy = ry + row / 2;
                if (ry > y + h || ry + row < y) continue;
                bool me = r.ProfileId == a.P.Id;
                if (me) u.Round(x, ry + 2, w - 10, row - 4, Theme.RoundControl, Theme.Raised);
                u.TextMid((i + 1).ToString(Num.Inv), x + 34, cy, Theme.Body, i == 0 ? Theme.Accent : Theme.Faint, i == 0, 1);
                float room = r.Imported ? 190 : 270;
                string name = u.Fit(r.Name, room, Theme.Body, me);
                u.TextMid(name, x + 60, cy, Theme.Body, Theme.Text, me);
                if (r.Imported) u.TextMid("from a code", x + 72 + u.TextW(name, Theme.Body, me), cy, Theme.Tiny, Theme.Faint);
                u.TextMid(count ? RoundView.Score(shown, r.Score, 0) : Num.Score(r.Score), x + 440, cy, Theme.Body, Theme.Text, true, 1);
                u.TextMid(Scenarios.Get(pick.Id).IsTracking ? "\u2013" : Num.F(r.AccuracyPct, 0) + "%", x + 550, cy, Theme.Body, Theme.Muted, false, 1);
                u.TextMid(Num.Ago(r.WhenUtc, a.UtcNow), x + w - 20, cy, Theme.Small, Theme.Muted, false, 1);
            }
            u.EndScroll();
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

    public sealed class SensScreen : Screen
    {
        SensResult res;
        double[] cms, scores;       // average per tested value
        public override void Enter(App a)
        {
            res = SensFinder.Fit(a.P.SensPoints, a.Cm360, a.UtcNow);
            // Average per value, for the drawing
            List<double> c = new List<double>(), s = new List<double>();
            List<int> n = new List<int>();
            foreach (SensPoint p in a.P.SensPoints)
            {
                if (!(p.Score > 0) || (a.UtcNow - p.WhenUtc).TotalDays > 60) continue;
                int at = -1;
                for (int i = 0; i < c.Count; i++) if (Math.Abs(Math.Log(c[i] / p.Cm360)) < 0.025) at = i;
                if (at < 0) { c.Add(p.Cm360); s.Add(p.Score); n.Add(1); }
                else { s[at] += p.Score; n[at]++; }
            }
            cms = c.ToArray(); scores = s.ToArray();
            for (int i = 0; i < scores.Length; i++) scores[i] /= n[i];
            Array.Sort(cms, scores);
        }

        public override void Draw(App a, Ui u)
        {
            float x = u.X0, right = x + Ui.ContentW;
            if (u.Header("Sensitivity finder", null)) { a.Home(); return; }
            if (a.P.SensPoints.Count == 0)
            {
                u.Text("Which sensitivity do you aim best with?", x, 130, Theme.Hero, Theme.Text, true);
                u.Para("You play ten short rounds, each with a slightly different sensitivity, slower and faster than yours. You are not told which one is which, so habit and expectation stay out of it.", x, 188, 640, Theme.Lead, Theme.Muted);
                u.Para("Every value comes twice, in mirrored order, so getting warm or tired cancels out. You can stop at any time and the finished rounds are kept.", x, 284, 640, Theme.Lead, Theme.Muted);
                if (u.Button("Start the test", x, 378, 200, Theme.Big, Kind.Primary) || u.In.Enter) { Flows.Sens(a, false); return; }
                u.TextMid("About 5 minutes. Warm up first for the best result.", x + 220, 402, Theme.Small, Theme.Faint);
                return;
            }
            const float lw = 640;
            string head;
            if (!res.HasResult) head = "Not finished yet";
            else if (res.Flat) head = "Keep what you have";
            else head = Num.F(res.LowCm360, 0) + " to " + Num.F(res.HighCm360, 0) + " cm/360";
            u.Text(head, x, 92, Theme.Hero, Theme.Text, true);
            if (res.HasResult)
            {
                string sure = res.Flat ? "no clear winner" : res.Confidence >= 0.65 ? "quite sure" : res.Confidence >= 0.35 ? "fairly sure" : "a first hint, not sure yet";
                u.Text(sure + (res.Flat ? "" : " (" + Num.F(res.Confidence * 100, 0) + "%)"), x + u.TextW(head, Theme.Hero, true) + 18, 108, Theme.Body, Theme.Muted);
            }
            float y = 142 + u.Para(res.Explanation, x, 142, lw, Theme.Body, Theme.Muted) + 24;
            Curve(a, u, x, y, lw, u.H - y - 110);

            float by = u.H - 74, bx = x, w;
            GameInfo g = Games.Get(a.P.Game);
            double best = Games.SensFromCm360(a.P.Game, res.BestCm360, a.P.Dpi);
            bool change = res.HasResult && !res.Flat && Math.Abs(best - a.P.Sens) > Math.Pow(10, -g.Decimals) * 0.5;
            if (change)
            {
                if (u.ButtonAuto("Use " + Num.F(best, g.Decimals), bx, by, Theme.Big, Kind.Primary, out w))
                {
                    a.P.Sens = best;
                    a.SaveProfile();
                    a.Tell("Set to " + Num.F(best, g.Decimals) + " here. Now change it in " + g.Name + " too.");
                    Enter(a);
                    return;
                }
                bx += w + 12;
            }
            if (!res.HasResult)
            {
                if (u.ButtonAuto("Play the test", bx, by, Theme.Big, Kind.Primary, out w)) { Flows.Sens(a, false); return; }
            }
            else
            {
                if (u.ButtonAuto("Refine, 2 minutes", bx, by, Theme.Big, change ? Kind.Normal : Kind.Primary, out w)) { Flows.Sens(a, true); return; }
                bx += w + 12;
                if (u.ButtonAuto("Full test again", bx, by, Theme.Big, Kind.Quiet, out w)) { Flows.Sens(a, false); return; }
            }

            // The same feel in every game
            float tx = x + 710, tw = 410;
            y = 100;
            double cm = res.HasResult ? res.BestCm360 : a.Cm360;
            u.Text(res.HasResult && !res.Flat ? "Best guess in every game" : "Your sensitivity in every game", tx, y, Theme.Lead, Theme.Text, true);
            u.Text(Num.F(cm, 1) + " cm/360 at " + Num.F(a.P.Dpi, 0) + " DPI", tx, y + 28, Theme.Small, Theme.Faint);
            y += 62;
            foreach (GameInfo k in Games.All)
            {
                u.Divider(tx, y, tw);
                bool mine = k.Id == a.P.Game;
                u.TextMid(k.Name, tx, y + 24, Theme.Body, mine ? Theme.Text : Theme.Muted, mine);
                u.TextMid(Num.F(Games.SensFromCm360(k.Id, cm, a.P.Dpi), k.Decimals), tx + tw, y + 24, Theme.Lead, Theme.Text, mine, 1);
                y += 48;
            }
            u.Divider(tx, y, tw);
            u.Text("Now: " + Num.Short(a.P.Sens, 5) + " in " + g.Name + ", " + Num.F(a.Cm360, 1) + " cm/360", tx, y + 14, Theme.Small, Theme.Muted);
        }

        void Curve(App a, Ui u, float x, float y, float w, float h)
        {
            u.Text("Average score at each sensitivity", x, y, Theme.Body, Theme.Text, true);
            float left = x + 40, right = x + w - 10, top = y + 48, bottom = y + h - 42;
            if (cms.Length == 0) { u.Text("No scored rounds yet", left, top + 20, Theme.Small, Theme.Faint); return; }
            double lo = Math.Log(cms[0]) - 0.06, hi = Math.Log(cms[cms.Length - 1]) + 0.06, min = 100, max = 0;
            foreach (double s in scores) { min = Math.Min(min, s); max = Math.Max(max, s); }
            // Never zoom in so far that noise looks like a mountain.
            double mid = (min + max) / 2, half = Math.Max(8, (max - min) * 0.65);
            min = Math.Max(0, mid - half); max = Math.Min(100, mid + half);
            for (int i = 0; i <= 2; i++)
            {
                double g = min + (max - min) * i / 2;
                float gy = bottom - (bottom - top) * i / 2;
                u.Rect(left, gy, right - left, 1, Theme.Line);
                u.TextMid(Num.F(g, 0), left - 8, gy, Theme.Tiny, Theme.Faint, false, 1);
            }
            Func<double, float> px = delegate(double cm) { return left + (float)((Math.Max(lo, Math.Min(hi, Math.Log(cm))) - lo) / (hi - lo)) * (right - left); };
            if (res.HasResult && !res.Flat)
            {
                float a0 = px(res.LowCm360), a1 = px(res.HighCm360);
                u.Rect(a0, top, Math.Max(2, a1 - a0), bottom - top, Theme.Alpha(Theme.Accent, 0.16f));
                u.Text("recommended", Math.Max(left + 36, Math.Min(right - 36, (a0 + a1) / 2)), top - 20, Theme.Tiny, Theme.Accent, false, 0.5f);
            }
            float[] p = new float[cms.Length * 2];
            for (int i = 0; i < cms.Length; i++)
            {
                p[i * 2] = px(cms[i]);
                p[i * 2 + 1] = bottom - (float)((scores[i] - min) / (max - min)) * (bottom - top);
            }
            if (cms.Length > 1) u.Lines(p, cms.Length, 2, Theme.Text);
            float lastLabel = -100;
            for (int i = 0; i < cms.Length; i++)
            {
                u.Circle(p[i * 2], p[i * 2 + 1], 7, Theme.Bg);
                u.Circle(p[i * 2], p[i * 2 + 1], 5, Theme.Text);
                if (p[i * 2] - lastLabel > 34) { u.Text(Num.F(cms[i], 0), p[i * 2], bottom + 6, Theme.Tiny, Theme.Faint, false, 0.5f); lastLabel = p[i * 2]; }
                if (u.Over(p[i * 2] - 14, top, 28, bottom - top))
                    u.Tooltip(new string[] { Num.F(cms[i], 1) + " cm/360", "Score " + Num.F(scores[i], 0) }, p[i * 2], p[i * 2 + 1] - 30);
            }
            float now = px(a.Cm360);
            u.Marker(FlickClass.Undershoot, now, top - 2, 5, Theme.Text);
            u.Rect(now - 0.5f, top, 1, bottom - top, Theme.Alpha(Theme.Text, 0.7f));
            u.Text("cm of mouse travel for a full turn. Left = faster, right = slower.", left, bottom + 24, Theme.Tiny, Theme.Faint);
            u.Marker(FlickClass.Undershoot, right - 58, y + 9, 4.5f, Theme.Text);
            u.Text("you now", right, y + 1, Theme.Tiny, Theme.Muted, false, 1);
        }
    }
}
