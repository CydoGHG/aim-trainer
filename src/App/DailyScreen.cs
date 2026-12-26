// The daily challenge: one drill a day with the same targets for everybody. The best try counts.
using System;
using System.Collections.Generic;
using AimTrainer.Core;
using AimTrainer.Online;

namespace AimTrainer.App
{
    public sealed class DailyScreen : Screen
    {
        DailyLog log;
        int day;
        double askedAt = -1000;
        float scroll;

        public override void Enter(App a) { Read(a); askedAt = -1000; }

        void Read(App a) { log = new DailyLog(a.P, a.UtcNow); day = Daily.DayNumber(a.UtcNow); }

        /// <summary>"in 7 h 20 min", in whole minutes so that nothing on the page runs.</summary>
        public static string Next(DateTime now)
        {
            int m = (int)Math.Ceiling(DailyLog.Left(now).TotalMinutes);
            return "in " + (m >= 60 ? m / 60 + " h" + (m % 60 > 0 ? " " + m % 60 + " min" : "") : m + " min");
        }

        /// <summary>One quiet row for the home screen. True when it was clicked.</summary>
        public static bool Card(App a, Ui u, DailyLog log, float x, float y, float w, float h)
        {
            ScenarioInfo info = Scenarios.Get(Daily.DrillId(a.UtcNow));
            const float pad = 24;
            float cy = y + h / 2, right = x + w - pad;
            u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
            u.TextMid("Daily challenge", x + pad, cy, Theme.Lead, Theme.Text, true);
            float at = x + pad + u.TextW("Daily challenge", Theme.Lead, true) + 20;
            u.TextMid(info.Name, at, cy, Theme.Body, Theme.Muted);
            at += u.TextW(info.Name, Theme.Body, false) + 32;
            if (log.Best != null) u.TextMid("Best try " + RoundView.Score(info, log.Best), at, cy, Theme.Body, Theme.Accent);
            bool hit = u.Button("Open", right - 84, cy - Theme.Mid / 2, 84, Theme.Mid, Kind.Normal);
            string s = "Next " + Next(a.UtcNow);
            if (log.Streak > 1) s = log.Streak + " days in a row   \u00B7   " + s;
            u.TextMid(s, right - 104, cy, Theme.Small, Theme.Faint, false, 1);
            return hit;
        }

        public override void Draw(App a, Ui u)
        {
            if (Daily.DayNumber(a.UtcNow) != day) { Read(a); askedAt = -1000; }     // midnight went by
            ScenarioInfo info = Scenarios.Get(Daily.DrillId(a.UtcNow));
            string board = Daily.BoardId(a.UtcNow);
            float x = u.X0, right = x + Ui.ContentW;
            const float w = 500;
            if (u.Header("Daily challenge", a.UtcNow.ToString("d MMMM yyyy", Num.Inv))) { a.MenuBack(); return; }
            if (a.OnlineThere && u.Link("Copy public link", right - 160, 40, Theme.Small, Theme.Accent, 1)) a.CopyBoardLink(board);
            u.Text(info.Name, x, 104, Theme.Hero, Theme.Text, true);
            float y = 160 + u.Para(info.Blurb, x, 160, w, Theme.Lead, Theme.Muted) + 10;
            y += u.Para("Today everybody gets the same targets. Play as often as you like, your best try counts.", x, y, w, Theme.Body, Theme.Faint) + 24;
            string label = log.Best == null ? "Play" : "Play again";
            if (u.Button(label, x, y, 200, Theme.Big, Kind.Primary) || u.In.Enter || u.In.Space) { Flows.Daily(a); return; }
            if (log.Best != null && u.Button("Race your best try", x + 212, y, 200, Theme.Big, Kind.Normal))
            {
                Race r = Race.Own(info.Id, log.Best);
                r.Day = day;
                a.Go(new RaceScreen(r, delegate { a.Go(new DailyScreen()); }));
                return;
            }
            y += Theme.Big + 36;
            string[] names = { "best try", "tries today", "next challenge" };
            string[] vals = { log.Best == null ? "\u2013" : RoundView.Score(info, log.Best), log.Tries.Count.ToString(Num.Inv), Next(a.UtcNow) };
            for (int i = 0; i < 3; i++)
            {
                u.Text(vals[i], x + i * 170, y, Theme.Title, Theme.Text, true);
                u.Text(names[i], x + i * 170, y + 38, Theme.Small, Theme.Muted);
            }
            y += 92;
            u.Divider(x, y, w);
            y += 26;
            for (int i = 0; i < 7; i++)
            {
                float cx = x + 12 + i * 40;
                bool now = i == 6;
                if (log.Week[i]) u.Circle(cx, y + 8, 7, Theme.Accent); else u.Ring(cx, y + 8, 7, 1.5f, now ? Theme.Text : Theme.Faint);
                u.Text(a.UtcNow.AddDays(i - 6).ToString("ddd", Num.Inv).Substring(0, 2), cx, y + 24, Theme.Tiny, now ? Theme.Text : Theme.Faint, false, 0.5f);
            }
            if (log.Streak > 1) u.TextMid(log.Streak + " days in a row", x + w, y + 8, Theme.Body, Theme.Text, false, 1);

            float bx = x + 580, bw = Ui.ContentW - 580;
            if (a.OnlineThere && a.OnlineOn) Ranking(a, u, info, board, bx, bw);
            else Mine(a, u, info, bx, bw);
        }

        void Mine(App a, Ui u, ScenarioInfo info, float x, float w)
        {
            u.Text("Your tries today", x, 108, Theme.Lead, Theme.Text, true);
            float y = 148;
            if (log.Tries.Count == 0) { u.Text("None yet.", x, y, Theme.Body, Theme.Muted); y += 32; }
            for (int i = 0; i < log.Tries.Count && i < 9; i++)
            {
                RunSummary s = log.Tries[i];
                u.TextMid(RoundView.Score(info, s), x, y + 18, Theme.Body, s == log.Best ? Theme.Accent : Theme.Text, s == log.Best);
                u.TextMid(s.StartedUtc.ToLocalTime().ToString("HH:mm", Num.Inv), x + w, y + 18, Theme.Small, Theme.Muted, false, 1);
                y += 36;
                u.Divider(x, y, w);
            }
            if (log.Tries.Count > 9) u.Text("and " + (log.Tries.Count - 9) + " more", x, y + 10, Theme.Small, Theme.Faint);
            if (!a.OnlineThere) return;
            u.Para("With online scores you also see how everybody else did today.", x, u.H - 110, w - 160, Theme.Body, Theme.Muted);
            if (u.Button("See what is sent", x + w - 140, u.H - 112, 140, Theme.Mid, Kind.Normal)) a.Navigate(new LeaderboardScreen(null, true));
        }

        void Ranking(App a, Ui u, ScenarioInfo info, string board, float x, float w)
        {
            BoardState b = a.OnlineRows(board);
            if (a.Time - askedAt > 60) { askedAt = a.Time; a.RefreshOnline(board); b = a.OnlineRows(board); }
            bool known = b.FetchedUtc > DateTime.MinValue;
            string problem = b.Error ?? a.OnlineProblem;
            u.Text("Today's ranking", x, 108, Theme.Lead, Theme.Text, true);
            if (b.MyRank > 0) u.Text("You are number " + Num.Score(b.MyRank) + (b.MyRankIsAtLeast ? " or later" : ""), x + w, 111, Theme.Small, Theme.Muted, false, 1);
            else if (known) u.Text(b.Loading ? "Updating" : "Updated " + Num.Ago(b.FetchedUtc, a.UtcNow), x + w, 111, Theme.Small, Theme.Faint, false, 1);
            if (b.Rows.Count > 0)
            {
                float room = problem == null ? 0 : u.ParaH(problem, w, Theme.Small) + 12;
                int hit = ScoreTable.Draw(a, u, info, b.Rows, x, 140, w, u.H - 170 - room, ref scroll, b.HasCourse);
                if (problem != null) u.Para(problem, x, u.H - 18 - room, w, Theme.Small, Theme.Warn);
                if (hit >= 0) a.Go(new RaceScreen(Race.Against(a, info.Id, b.Rows[hit], board), delegate { a.Go(new DailyScreen()); }));
                return;
            }
            if (!known && problem == null) { u.Text("One moment", x, 148, Theme.Body, Theme.Faint); return; }
            float y = 148 + u.Para(known ? "Nobody has played it yet. Your try could be the first." : problem + " Your tries are kept and sent later today.", x, 148, w, Theme.Body, Theme.Muted) + 20;
            if (!known && u.Button("Try again", x, y, 130, Theme.Mid, Kind.Normal, !b.Loading)) askedAt = -1000;
        }
    }

    /// <summary>Names and scores, best first. Rows that can be raced against say so.</summary>
    public static class ScoreTable
    {
        /// <summary>Returns the row whose Race was clicked, or -1.</summary>
        public static int Draw(App a, Ui u, ScenarioInfo info, IList<LeaderboardRow> rows, float x, float y, float w, float h, ref float scroll, Predicate<LeaderboardRow> canRace)
        {
            const float row = 46;
            bool wide = w > 600, count = info.ScoreRule == ScoreRule.Count;
            float score = x + (wide ? 440 : 300), acc = x + 540, race = x + w - 20, when = race - 56;
            u.Text("Name", x + 60, y, Theme.Tiny, Theme.Faint);
            u.Text("Score", score, y, Theme.Tiny, Theme.Faint, false, 1);
            if (wide) u.Text("Accuracy", acc, y, Theme.Tiny, Theme.Faint, false, 1);
            u.Text("When", when, y, Theme.Tiny, Theme.Faint, false, 1);
            y += 26; h -= 26;
            int hit = -1;
            float off = u.BeginScroll(ref scroll, x, y, w, h, rows.Count * row);
            for (int i = 0; i < rows.Count; i++)
            {
                LeaderboardRow r = rows[i];
                float ry = y + i * row - off, cy = ry + row / 2;
                if (ry > y + h || ry + row < y) continue;
                bool me = r.ProfileId == a.P.Id;
                if (me) u.Round(x, ry + 2, w - 10, row - 4, Theme.RoundControl, Theme.Raised);
                u.TextMid((i + 1).ToString(Num.Inv), x + 34, cy, Theme.Body, i == 0 ? Theme.Accent : Theme.Faint, i == 0, 1);
                float room = score - x - 60 - (r.Imported ? 190 : 100);
                string name = u.Fit(r.Name, room, Theme.Body, me);
                u.TextMid(name, x + 60, cy, Theme.Body, Theme.Text, me);
                if (r.Imported) u.TextMid("from a code", x + 72 + u.TextW(name, Theme.Body, me), cy, Theme.Tiny, Theme.Faint);
                u.TextMid(count ? RoundView.Score(info, r.Score, 0) : Num.Score(r.Score), score, cy, Theme.Body, Theme.Text, true, 1);
                if (wide) u.TextMid(info.IsTracking ? "\u2013" : Num.F(r.AccuracyPct, 0) + "%", acc, cy, Theme.Body, Theme.Muted, false, 1);
                u.TextMid(Num.Ago(r.WhenUtc, a.UtcNow), when, cy, Theme.Small, Theme.Muted, false, 1);
                if (canRace(r) && u.Link("Race", race, cy - 8, Theme.Small, Theme.Accent, 1)) hit = i;
            }
            u.EndScroll();
            return hit;
        }
    }
}
