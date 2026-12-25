// Racing against a run that is already over: another player's, or the own best. Only its course is needed, the score at
// each second. The page before the race and after it is the same, with one line more.
using System;
using System.Collections.Generic;
using AimTrainer.Core;
using AimTrainer.Online;

namespace AimTrainer.App
{
    /// <summary>The run to beat.</summary>
    public sealed class Race
    {
        public string ScenarioId;
        /// <summary>Null = the player's own best.</summary>
        public string Name;
        public double Score;
        /// <summary>For the reaction test, which is shown in milliseconds. 0 = not known.</summary>
        public double Ms;
        /// <summary>The score at second 0, 1, 2 and so on; null until it is there.</summary>
        public int[] Points;
        /// <summary>The course is not known, so Points go up evenly.</summary>
        public bool Steady;
        /// <summary>Saved on this PC, or null.</summary>
        public string RunId;
        /// <summary>On the online board, or null.</summary>
        public string BoardId, ProfileId;
        /// <summary>Above 0: a try of that day's challenge, so it is played with the same targets. See Daily.DayNumber.</summary>
        public int Day;

        public static Race Own(string scenarioId, RunSummary best)
        {
            Race r = new Race();
            r.ScenarioId = scenarioId; r.Score = best.Score; r.Ms = best.MedianMs; r.RunId = best.RunId;
            return r;
        }

        /// <summary>
        /// Somebody on a leaderboard. boardId null = the list on this PC. Null when an online run has no course.
        /// </summary>
        public static Race Against(App a, string scenarioId, LeaderboardRow row, string boardId)
        {
            Race r = new Race();
            r.ScenarioId = scenarioId; r.Score = row.Score;
            if (row.ProfileId != a.P.Id) r.Name = row.Name;
            if (boardId != null)
            {
                if (!a.OnlineRows(boardId).HasCourse(row)) return null;
                r.BoardId = boardId; r.ProfileId = row.ProfileId;
                DateTime day;
                if (Daily.TryDay(boardId, out day)) r.Day = Daily.DayNumber(day);
                return r;
            }
            Profile p = a.Profiles.Find(delegate(Profile x) { return x.Id == row.ProfileId; });
            RunSummary best = p == null ? null : ScoreCode.Best(p, scenarioId);
            if (best != null) { r.RunId = best.RunId; r.Ms = best.MedianMs; }
            return r;
        }

        /// <summary>Points ahead of the other run at this second; whole hits in drills that count them.</summary>
        public int Ahead(ScenarioInfo info, double score, int second) { return Ahead(info, score, (double)Course.At(Points, second)); }

        public static int Ahead(ScenarioInfo info, double mine, double theirs)
        {
            return info.ScoreRule == ScoreRule.Count ? RoundView.Hits(mine) - RoundView.Hits(theirs) : (int)Math.Round(mine) - (int)Math.Round(theirs);
        }

        /// <summary>"You beat Lena by 120", after the run.</summary>
        public string Outcome(ScenarioInfo info, double mine)
        {
            int d = Ahead(info, mine, Score);
            string by = info.ScoreRule == ScoreRule.Count ? Num.Count(Math.Abs(d), "hit", "hits") : Num.Score(Math.Abs(d)) + (info.ScoreRule == ScoreRule.Reaction ? " points" : "");
            if (d == 0) return Name == null ? "Exactly your best" : "A draw with " + Name;
            if (d > 0) return Name == null ? "New best, " + by + " more" : "You beat " + Name + " by " + by;
            return Name == null ? by + " short of your best" : Name + " stays " + by + " ahead";
        }
    }

    public sealed class RaceScreen : Screen
    {
        readonly Race race;
        readonly Action back;
        readonly ScenarioInfo info;
        readonly int[] mine;
        readonly double myScore;
        int[] best;                 // the player's own best, before the race and against somebody else
        bool loading, started;
        string problem;

        public RaceScreen(Race race, Action back) : this(race, back, null, 0) { }

        /// <summary>After the race: with the run that was just played.</summary>
        public RaceScreen(Race race, Action back, int[] mine, double myScore)
        {
            this.race = race; this.back = back; this.mine = mine; this.myScore = myScore;
            info = Scenarios.Get(race.ScenarioId);
        }

        public override void Enter(App a)
        {
            if (started) return;
            started = true;
            if (race.Points == null) Load(a);
            RunSummary own = race.Name == null || mine != null ? null : a.Best(race.ScenarioId);
            if (own != null) Course(a, own.RunId, own.Score, delegate(int[] c) { best = c; });
        }

        void Load(App a)
        {
            problem = null;
            loading = true;
            if (race.BoardId != null) a.RefreshCourse(race.BoardId, race.ProfileId);
            else if (race.RunId != null) Course(a, race.RunId, race.Score, delegate(int[] c) { loading = false; race.Points = c; if (c == null) Steady(); });
            else Steady();
        }

        void Steady()
        {
            loading = false;
            race.Steady = true;
            race.Points = AimTrainer.Core.Course.Steady(info, race.Score);
        }

        static void Course(App a, string runId, double score, Action<int[]> done)
        {
            a.Work.Post(delegate { return AimTrainer.Core.Course.Of(a.Data.LoadRun(runId), score); },
                delegate(object o, Exception e) { done(e == null ? (int[])o : null); });
        }

        /// <summary>The course of an online run arrives in the board's own thread.</summary>
        void Look(App a)
        {
            if (!loading || race.BoardId == null) return;
            CourseState c = a.CourseOf(race.BoardId, race.ProfileId);
            if (c.Loading) return;
            loading = false;
            if (c.Points != null) { race.Points = c.Points; race.Score = c.Score; }
            else problem = c.Error ?? "This run could not be loaded.";
        }

        public override void Draw(App a, Ui u)
        {
            Look(a);
            float x = u.X0, right = x + Ui.ContentW;
            if (u.Header(race.Day > 0 ? "Race, daily challenge" : "Race", info.Name)) { back(); return; }
            bool after = After;
            string head = after ? race.Outcome(info, myScore) : race.Name == null ? "You against your best" : "You against " + race.Name;
            u.Text(u.Fit(head, Ui.ContentW, Theme.Hero, true), x, 104, Theme.Hero, Theme.Text, true);
            string to = race.Name == null ? "Your best is " : "To beat: ";
            u.Text(after ? "Your score " + Shown(myScore, 0) + ", " + (race.Name == null ? "your best was " : u.Fit(race.Name, 300, Theme.Lead) + " has ") + Shown(race.Score, race.Ms)
                : to + Shown(race.Score, race.Ms), x, 158, Theme.Lead, Theme.Muted);

            const float top = 216, h = 260;
            if (race.Points != null && after) Lead(u, x, top, Ui.ContentW, h);
            else if (race.Points != null) Chart(u, x, top, Ui.ContentW, h);
            else if (loading) u.TextMid("Loading the run", x + Ui.ContentW / 2, top + h / 2, Theme.Body, Theme.Faint, false, 0.5f);
            else
            {
                u.Text("The run is not here yet", x, top + 20, Theme.Title, Theme.Text, true);
                u.Para(problem + " You can race against a steady pace to the same score instead.", x, top + 58, 640, Theme.Body, Theme.Muted);
                if (u.Button("Try again", x, top + 124, 130, Theme.Mid, Kind.Normal)) Load(a);
                if (u.Button("Steady pace", x + 142, top + 124, 130, Theme.Mid, Kind.Normal)) { problem = null; Steady(); }
            }
            float y = top + h + 34;
            if (race.Points != null && race.Steady)
                u.Text(race.RunId != null ? "How this run went is not known any more, so the line is a steady pace." : "A score code only holds the final score, so the line is a steady pace.", x, y, Theme.Small, Theme.Faint);
            y += 44;
            u.TextMid("While playing, show how far ahead or behind you are", x, y, Theme.Body, Theme.Text);
            bool show = u.Toggle("racenumber", !a.Settings.HideRace, x + 390, y - 12);
            if (show == a.Settings.HideRace) { a.Settings.HideRace = !show; a.SaveSettings(); }

            y = u.H - 84;
            float w;
            if (u.Button(after ? "Race again" : "Start", x, y, 200, Theme.Big, Kind.Primary, race.Points != null) || (u.In.Enter && race.Points != null)) { Flows.Race(a, race, back); return; }
            if (u.ButtonAuto("Back", x + 212, y, Theme.Big, Kind.Quiet, out w)) back();
        }

        string Shown(double score, double ms)
        {
            // Online there are only points, also for the reaction test.
            return info.ScoreRule == ScoreRule.Reaction && ms <= 0 ? Num.Score(score) + " points" : RoundView.Score(info, score, ms);
        }

        void Chart(Ui u, float x, float y, float w, float h)
        {
            int[] other = best;
            int n = Math.Max(race.Points.Length, other == null ? 0 : other.Length) - 1, top = 1;
            foreach (int v in race.Points) top = Math.Max(top, v);
            if (other != null) foreach (int v in other) top = Math.Max(top, v);
            const float room = 170;     // for the names at the ends
            float cw = w - room;
            u.Rect(x, y + h, cw, 1, Theme.Line);
            Seconds(u, x, y + h, cw, n);
            float a = Line(u, race.Points, n, top, x, y, cw, h, Theme.Muted);
            float ny = a, my = 0;
            if (other != null)
            {
                my = Line(u, other, n, top, x, y, cw, h, Theme.Accent);
                // Names of close ends must not cover each other.
                if (Math.Abs(my - ny) < 18) { float mid = (my + ny) / 2; bool above = my <= ny; my = mid + (above ? -9 : 9); ny = mid + (above ? 9 : -9); }
                u.TextMid("Your best", x + cw + 14, my, Theme.Small, Theme.Accent);
            }
            u.TextMid(u.Fit(race.Name ?? "Your best", room - 14, Theme.Small), x + cw + 14, ny, Theme.Small, Theme.Text);
        }

        static void Seconds(Ui u, float x, float y, float w, int n)
        {
            for (int s = 0; s <= n; s += n > 90 ? 30 : n > 20 ? 15 : 5) u.Text(s + " s", x + w * s / Math.Max(1, n), y + 6, Theme.Tiny, Theme.Faint, false, s == 0 ? 0 : 0.5f);
        }

        /// <summary>After the race: how far ahead at each second. The other run is the line in the middle.</summary>
        void Lead(Ui u, float x, float y, float w, float h)
        {
            const float room = 170;
            float cw = w - room, mid = y + h / 2;
            int n = Math.Max(mine.Length, race.Points.Length) - 1, most = 1;
            float[] xy = new float[2 * (n + 1)];
            for (int s = 0; s <= n; s++) most = Math.Max(most, Math.Abs(Difference(s)));
            for (int s = 0; s <= n; s++)
            {
                xy[2 * s] = x + cw * s / Math.Max(1, n);
                xy[2 * s + 1] = mid - (h / 2 - 8) * Difference(s) / most;
            }
            u.Rect(x, mid, cw, 1, Theme.Muted);
            u.Text("ahead", x, y, Theme.Tiny, Theme.Faint);
            u.Text("behind", x, y + h - 18, Theme.Tiny, Theme.Faint);
            Seconds(u, x, y + h, cw, n);
            if (n > 0) u.Lines(xy, n + 1, 2, Theme.Accent);
            u.Circle(xy[2 * n], xy[2 * n + 1], 4, Theme.Accent);
            float you = xy[2 * n + 1], other = mid;
            if (Math.Abs(you - other) < 18) { bool above = you <= other; you = mid + (above ? -10 : 10); other = mid + (above ? 10 : -10); }
            u.TextMid("You", x + cw + 14, you, Theme.Small, Theme.Accent);
            u.TextMid(u.Fit(race.Name ?? "Your best", room - 14, Theme.Small), x + cw + 14, other, Theme.Small, Theme.Text);
        }

        int Difference(int second) { return AimTrainer.Core.Course.At(mine, second) - AimTrainer.Core.Course.At(race.Points, second); }

        bool After { get { return mine != null; } }

        /// <summary>Returns the height of its end.</summary>
        static float Line(Ui u, int[] c, int n, int top, float x, float y, float w, float h, uint color)
        {
            float[] xy = new float[c.Length * 2];
            for (int i = 0; i < c.Length; i++) { xy[2 * i] = x + w * i / Math.Max(1, n); xy[2 * i + 1] = y + h - h * c[i] / top; }
            if (c.Length > 1) u.Lines(xy, c.Length, 2, color);
            u.Circle(xy[xy.Length - 2], xy[xy.Length - 1], 4, color);
            return xy[xy.Length - 1];
        }
    }
}
