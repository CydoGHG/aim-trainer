// First start, profile choice, home, drill library, training plan and lessons.
using System;
using System.Collections.Generic;
using AimTrainer.Core;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    /// <summary>Game, DPI and sensitivity fields with the live cm/360, used at first start and in the settings.</summary>
    public sealed class MouseForm
    {
        public GameId Game;
        public string Dpi = "", Sens = "";

        // DPI helper: hold the button, move 10 cm, let go.
        bool helper, measuring;
        double counts;
        string measured;
        double keep;                // cm/360 to hold while the game is being switched, 0 = typed in

        public static readonly string[] GameNames = Names();
        static string[] Names()
        {
            string[] n = new string[Games.All.Count];
            for (int i = 0; i < n.Length; i++) n[i] = Games.All[i].Name;
            return n;
        }

        public void Load(Profile p)
        {
            keep = 0;
            Game = p.Game;
            Dpi = Num.Short(p.Dpi, 0);
            Sens = Num.Short(p.Sens, 5);
        }

        /// <summary>Slider and settings file together can be less than the slider's lowest step.</summary>
        static double Least(GameInfo g) { return g.Id == GameId.R6 ? 0.01 : g.SensMin; }

        public bool Read(out double dpi, out double sens)
        {
            sens = 0;
            GameInfo g = Games.Get(Game);
            return Num.TryParse(Dpi, out dpi) && dpi >= 50 && dpi <= 50000
                && Num.TryParse(Sens, out sens) && sens >= Least(g) && sens <= g.SensMax;
        }

        public string Problem()
        {
            double d, s;
            GameInfo g = Games.Get(Game);
            if (Dpi.Length > 0 && (!Num.TryParse(Dpi, out d) || d < 50 || d > 50000)) return "DPI is usually between 400 and 6400.";
            if (Sens.Length > 0 && (!Num.TryParse(Sens, out s) || s < Least(g) || s > g.SensMax))
                return g.Name + " allows " + Num.Short(Least(g), 2) + " to " + Num.Short(g.SensMax, 2) + ".";
            return null;
        }

        /// <summary>Draws the form and returns its height. True in changed when a value was edited.</summary>
        public float Draw(App a, Ui u, float x, float y, float w, out bool changed)
        {
            changed = false;
            float top = y;
            u.Text("Game", x, y, Theme.Small, Theme.Muted);
            int gi = (int)Game, half = (GameNames.Length + 1) / 2;
            float cell = (w - 16) / half;
            for (int i = 0; i < GameNames.Length; i++)
            {
                float bx = x + (i % half) * (cell + 8), by = y + 24 + (i / half) * 40;
                bool over = u.Over(bx, by, cell, Theme.Low);
                u.Border(bx, by, cell, Theme.Low, Theme.RoundControl, i == gi ? Theme.Accent : over ? Theme.Faint : Theme.Line, i == gi ? Theme.Raised : Theme.Panel);
                u.TextMid(GameNames[i], bx + cell / 2, by + 16, Theme.Body, i == gi || over ? Theme.Text : Theme.Muted, false, 0.5f);
                if (over && u.In.Pressed && i != gi)
                {
                    // Keep the feel: carry the cm/360 over to the new game's scale.
                    double d, s;
                    bool ok = Read(out d, out s);
                    double cm = !ok ? 0 : keep > 0 ? keep : Games.Cm360(Game, s, d);
                    keep = cm;
                    Game = (GameId)i;
                    if (ok) Sens = Num.Short(Games.SensFromCm360(Game, cm, d), 5);
                    changed = true;
                }
            }
            y += 120;
            GameInfo g = Games.Get(Game);
            float col = (w - 20) / 2;
            u.Text("Mouse DPI", x, y, Theme.Small, Theme.Muted);
            bool typed = u.Field("dpi", ref Dpi, x, y + 22, col, Theme.Mid, 6, "for example 800", true);
            u.Text(u.Fit("In-game: " + g.SensLabel, col, Theme.Small), x + col + 20, y, Theme.Small, Theme.Muted);
            typed |= u.Field("sens", ref Sens, x + col + 20, y + 22, col, Theme.Mid, 8, "", true);
            if (typed) { changed = true; keep = 0; }
            double nd, ns, now = Read(out nd, out ns) ? Games.Cm360(Game, ns, nd) : 0;
            y += 72;
            string problem = Problem();
            if (problem != null) u.Text(problem, x, y, Theme.Small, Theme.Warn);
            else if (keep > 0 && now > 0 && Math.Abs(now / keep - 1) > 0.01) u.Text(g.Name + " has no closer value. Before it was " + Num.F(keep, 1) + " cm.", x, y, Theme.Small, Theme.Warn);
            else if (Game == GameId.R6 && ns != Math.Round(ns)) u.Text("Slider and GameSettings.ini together, as one number.", x, y, Theme.Small, Theme.Faint);
            else u.Text("The DPI is in your mouse software, or on the mouse maker's page.", x, y, Theme.Small, Theme.Faint);
            if (!helper && u.Link("Measure it", x + w, y, Theme.Small, Theme.Accent, 1)) { helper = true; measured = null; }
            y += 30;
            if (helper) y += Helper(a, u, x, y, w, ref changed);
            double dpi, sens;
            bool valid = Read(out dpi, out sens);
            if (valid) u.Text(Num.F(Games.Cm360(Game, sens, dpi), 1) + " cm", x, y, Theme.Title, Theme.Text, true);
            if (valid) u.Text("of mouse travel for a full turn (cm/360)", x + 104, y + 10, Theme.Small, Theme.Muted);
            return y + 48 - top;
        }

        float Helper(App a, Ui u, float x, float y, float w, ref bool changed)
        {
            const float h = 92;
            u.Round(x, y, w, h, Theme.RoundControl, Theme.Panel);
            bool over = u.Over(x, y, w, h);
            InputEvent e;
            if (!measuring && over && u.In.Pressed) { measuring = true; counts = 0; a.Input.Clear(); }
            if (measuring)
            {
                while (a.Input.TryRead(out e)) counts += e.Dx;
                if (!u.In.Down)
                {
                    measuring = false;
                    double dpi = Math.Abs(counts) / (10 / 2.54);
                    if (dpi < 100) measured = "That was too short. Hold the button and move the mouse 10 cm.";
                    else
                    {
                        double nice = Math.Round(dpi / 50) * 50;
                        Dpi = Num.Short(nice, 0);
                        keep = 0;
                        measured = "Measured about " + Num.Short(nice, 0) + " DPI. Do it twice to be sure.";
                        changed = true;
                    }
                }
            }
            u.Text(measuring ? "Keep moving to the right, exactly 10 cm, then let go." : "Hold the left button here, move the mouse 10 cm to the right, let go.",
                x + 16, y + 16, 14, Theme.Text);
            u.Text(measuring ? Num.F(Math.Abs(counts), 0) + " counts" : measured ?? "Put a ruler beside your mouse pad.", x + 16, y + 48, Theme.Small, Theme.Muted);
            return h + 14;
        }
    }

    public sealed class SetupScreen : Screen
    {
        readonly Profile existing;
        string name = "";
        readonly MouseForm form = new MouseForm();
        public SetupScreen(Profile p) { existing = p; }
        public SetupScreen With(string n, string dpi, string sens) { name = n; form.Dpi = dpi; form.Sens = sens; return this; }

        public override void Enter(App a)
        {
            if (existing != null) { name = existing.Name; form.Game = existing.Game; }
            a.U.Focus("name");
        }

        public override void Draw(App a, Ui u)
        {
            const float w = 520;
            float x = u.X0, y = 104;
            bool another = a.Profiles.Count > 0 && existing == null;
            if (!another) u.Text("Welcome", x, 32, Theme.Title, Theme.Text, true);
            else if (u.Header("New profile", null)) { a.Go(new ProfilesScreen()); return; }
            u.Text("Your aim here should feel exactly like in your game, so three things first.", x, y, Theme.Body, Theme.Muted);
            y += 48;
            u.Text("Your name", x, y, Theme.Small, Theme.Muted);
            u.Field("name", ref name, x, y + 22, w, Theme.Mid, 24, "Shown on the leaderboard", false);
            y += 84;
            bool changed;
            y += form.Draw(a, u, x, y, w, out changed) + 14;
            double dpi, sens;
            bool ready = name.Trim().Length > 0 && form.Read(out dpi, out sens);
            if (!u.Button("Continue", x, y, 200, Theme.Big, Kind.Primary, ready) && !(ready && u.In.Enter)) return;
            form.Read(out dpi, out sens);
            try
            {
                Profile p = existing ?? a.Data.CreateProfile(name.Trim());
                p.Name = name.Trim();
                p.Game = form.Game; p.Dpi = dpi; p.Sens = sens;
                p.SettingsConfirmed = true;
                a.Data.SaveProfile(p);
                if (!a.Profiles.Contains(p)) a.Profiles.Add(p);
                a.Use(p);
                a.Home();
            }
            catch (Exception e) { a.Tell("Your profile could not be saved: " + e.Message); }
        }
    }

    public sealed class ProfilesScreen : Screen
    {
        float scroll;
        public override void Draw(App a, Ui u)
        {
            const float w = 520;
            float x = u.X0;
            if (a.P == null) u.Text("Who is playing?", x, 32, Theme.Title, Theme.Text, true);
            else if (u.Header("Who is playing?", null)) { a.Home(); return; }
            float listH = Math.Min(u.H - 300, a.Profiles.Count * 60);
            float off = u.BeginScroll(ref scroll, x, 110, w, listH, a.Profiles.Count * 60);
            for (int i = 0; i < a.Profiles.Count; i++)
            {
                Profile p = a.Profiles[i];
                float y = 110 + i * 60 - off;
                bool over = u.Over(x, y, w, 52);
                u.Round(x, y, w - 10, 52, Theme.RoundControl, over ? Theme.Raised : Theme.Panel);
                u.TextMid(u.Fit(p.Name, 290, Theme.Body, true), x + 18, y + 26, Theme.Body, Theme.Text, true);
                u.TextMid(Games.Get(p.Game).Name, x + w - 28, y + 26, Theme.Small, Theme.Muted, false, 1);
                if (over && u.In.Pressed) { a.Use(p); a.Home(); }
            }
            u.EndScroll();
            if (u.Button("New profile", x, 110 + listH + 20, 150, Theme.Mid, Kind.Normal)) a.Go(new SetupScreen(null));
        }
    }

    public sealed class HomeScreen : Screen
    {
        CoachReport report;
        DailyPlan plan;
        AimTrainer.Online.DailyLog daily;

        public override void Enter(App a)
        {
            daily = new AimTrainer.Online.DailyLog(a.P, a.UtcNow);
            report = Coach.Report(a.P);
            plan = Training.Today(a.P, a.LocalNow);
        }

        public override void Draw(App a, Ui u)
        {
            float x = u.X0, right = x + Ui.ContentW;
            u.Text("Aim Trainer", x, 32, Theme.Body, Theme.Muted, true);
            string who = u.Fit(a.P.Name, 260, Theme.Body);
            if (u.Link(who, right, 32, Theme.Body, Theme.Text, 1)) { a.Go(new ProfilesScreen()); return; }
            u.Text(Games.Get(a.P.Game).Name + ", " + Num.F(a.Cm360, 1) + " cm/360", right, 54, Theme.Small, Theme.Faint, false, 1);

            // Two halves: what to do now | how you are doing, then warm-up | plan below in the same columns
            const float half = 540;
            float rx = right - half, y = 116;
            bool tested = a.P.BalancedTestDone || report.HasEnoughData;
            string head, why, label;
            ScenarioInfo next = tested ? Scenarios.Get(report.NextScenarioId) : null;
            if (tested) { head = report.Headline; why = report.Why; label = "Start " + next.Name; }
            else
            {
                head = "Find your weak spot";
                why = "Six short drills, 30 seconds each. After that you know what costs you the most, and what to train first.";
                label = "Start the test";
            }
            u.Text(head, x, y, Theme.Hero, Theme.Text, true);
            float by = y + 60 + u.Para(why, x, y + 60, half - 40, Theme.Lead, Theme.Muted, false, 3) + 24;
            float bw = Math.Max(200, u.TextW(label, Theme.Lead, true) + 56);
            if (u.Button(label, x, by, bw, Theme.Big, Kind.Primary) || u.In.Enter)
            {
                if (tested) Flows.Drill(a, next.Id, null); else Flows.Balanced(a);
                return;
            }
            string note = !tested ? "About 4 minutes" : Math.Abs(report.RecentTrendPct) < 1 ? ""
                : (report.RecentTrendPct > 0 ? "Up " : "Down ") + Num.F(Math.Abs(report.RecentTrendPct), 0) + "% lately";
            u.TextMid(note, x + bw + 20, by + Theme.Big / 2, Theme.Small, Theme.Faint);
            u.Text("Your skills", rx, y + 12, Theme.Small, Theme.Faint);
            if (u.Link("Ranks", right, y + 12, Theme.Small, Theme.Accent, 1)) { a.Go(new RanksScreen()); return; }
            SkillBars(u, report, rx, y + 40, half);

            const float cardH = 156, pad = 24;
            y = 386;
            u.Round(x, y, half, cardH, Theme.RoundPanel, Theme.Panel);
            u.Text("Warm up", x + pad, y + 20, Theme.Lead, Theme.Text, true);
            u.Text("Easy and large first, normal pace at the end.", x + pad, y + 50, Theme.Body, Theme.Muted);
            float cell = (half - 2 * pad - 48) / 5, bx = x + pad, cy = y + cardH - pad - Theme.Mid;
            const float few = 62;
            for (int i = 0; i < Training.Warmups.Count; i++)
            {
                Routine r = Training.Warmups[i];
                if (u.Button(Num.F(r.TotalSeconds / 60, 0) + " min", bx, cy, few, Theme.Mid, Kind.Normal)) { Flows.Warmup(a, r); return; }
                bx += few + 12;
            }
            float each = (x + half - pad - bx - 24) / 3;
            if (u.Button("Tactical", bx, cy, each - 8, Theme.Mid, Kind.Normal)) { Flows.Warmup(a, Training.TacticalWarmup); return; }
            bx += each + 4;
            if (u.Button("First bullet", bx, cy, each + 16, Theme.Mid, Kind.Normal)) { Flows.Warmup(a, Training.ForPlayer(a.P, Training.FirstBulletWarmup)); return; }
            bx += each + 28;
            if (u.Button("For you", bx, cy, each - 8, Theme.Mid, Kind.Normal)) { Flows.Warmup(a, Training.WarmupFor(a.P)); return; }

            u.Round(rx, y, half, cardH, Theme.RoundPanel, Theme.Panel);
            u.Text("Today's plan", rx + pad, y + 20, Theme.Lead, Theme.Text, true);
            if (plan.Chosen) u.Text(u.Fit(plan.Program.Name, 280, Theme.Small), right - pad, y + 24, Theme.Small, Theme.Faint, false, 1);
            string line = !plan.Chosen ? "Pick a programme and get a small goal for every day."
                : plan.Completed ? "Done for today. " + (plan.GoalReached ? "Goal reached." : "The goal is still open.") : "Day " + plan.DayNumber + ": " + plan.Day.Title;
            u.Text(u.Fit(line, half - 2 * pad, Theme.Body), rx + pad, y + 50, Theme.Body, Theme.Muted);
            if (u.Button(plan.Chosen ? "Open" : "Choose", rx + pad, cy, cell, Theme.Mid, Kind.Normal)) { a.Go(new TrainingScreen()); return; }
            if (plan.Chosen) Dots(u, rx + pad + cell + 24, cy + Theme.Mid / 2, plan.Day.Steps.Count, plan.StepsDone);

            if (DailyScreen.Card(a, u, daily, x, y + cardH + 16, Ui.ContentW, 64)) { a.Go(new DailyScreen()); return; }

            y = 624;
            string[] nav = { "All drills", "Training", "Sensitivity finder", "Progress", "Leaderboard", "Settings" };
            float nx = x;
            for (int i = 0; i < nav.Length; i++)
            {
                if (u.Link(nav[i], nx, y + 26, Theme.Body, Theme.Muted))
                {
                    if (i == 0) a.Go(new LibraryScreen());
                    else if (i == 1) a.Go(new TrainingScreen());
                    else if (i == 2) a.Go(new SensScreen());
                    else if (i == 3) a.Go(new ProgressScreen(null));
                    else if (i == 4) a.Go(new LeaderboardScreen(null));
                    else a.Go(new SettingsScreen());
                    return;
                }
                nx += u.TextW(nav[i], Theme.Body, false) + 44;
            }
            // Full screen has no close button of its own.
            if (u.Link("Quit", right, y + 26, Theme.Body, Theme.Faint, 1)) a.Quit = true;
        }

        public static void Dots(Ui u, float x, float cy, int n, int done)
        {
            for (int i = 0; i < n; i++)
            {
                if (i < done) u.Circle(x + i * 18, cy, 5, Theme.Accent);
                else u.Ring(x + i * 18, cy, 5, 1.5f, Theme.Faint);
            }
        }

        public static void SkillBars(Ui u, CoachReport r, float x, float y, float w)
        {
            Array all = Enum.GetValues(typeof(Skill));
            string[] names = new string[all.Length], shown = new string[all.Length];
            double[] v = new double[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                Skill k = (Skill)all.GetValue(i);
                names[i] = App.SkillName(k);
                double s;
                bool has = r.SkillScores.TryGetValue(k, out s);
                v[i] = has ? s : double.NaN;
                shown[i] = has ? Num.F(s, 0) : "\u2013";
            }
            u.Bars(names, v, shown, 100, Theme.Accent, x, y, w, 26, 120);
        }
    }

    public sealed class LibraryScreen : Screen
    {
        string group;                               // null = all
        readonly List<string> groups;

        public LibraryScreen() : this(null) { }
        public LibraryScreen(string group)
        {
            this.group = group;
            groups = Groups(true);
        }

        /// <summary>The groups in the order of the drills.</summary>
        public static List<string> Groups(bool warmups)
        {
            List<string> all = new List<string>();
            foreach (ScenarioInfo s in Scenarios.All)
                if ((warmups || !s.IsWarmup) && !all.Contains(GroupOf(s))) all.Add(GroupOf(s));
            return all;
        }

        /// <summary>Which column each group goes into, in order, so that the longest column is as short as possible.</summary>
        public static int[] Split(List<string> groups, int columns, float heading)
        {
            int[] col = new int[groups.Count];
            for (float limit = 1; ; limit += 0.5f)
            {
                int c = 0;
                float used = 0;
                bool fits = true;
                for (int i = 0; i < groups.Count; i++)
                {
                    float need = Size(groups[i]) + heading;
                    if (used > 0 && used + need > limit) { c++; used = 0; }
                    fits &= need <= limit;
                    used += need;
                    col[i] = c;
                }
                if (fits && c < columns) return col;
            }
        }

        public static string GroupOf(ScenarioInfo s) { return s.Group; }
        public static int Size(string g)
        {
            int n = 0;
            foreach (ScenarioInfo s in Scenarios.All) if (GroupOf(s) == g) n++;
            return n;
        }

        public override void Draw(App a, Ui u)
        {
            if (u.Header("All drills", null)) { a.Home(); return; }
            float x = u.X0, right = x + Ui.ContentW;
            int li = a.RunSeconds <= 30 ? 0 : a.RunSeconds <= 60 ? 1 : 2;
            li = u.Segments(new string[] { "30 s", "60 s", "2 min" }, li, right - 200, 32, 200, Theme.Low);
            a.RunSeconds = li == 0 ? 30 : li == 1 ? 60 : 120;
            a.Adaptive = u.Toggle("adaptive", a.Adaptive, right - 264, 36);
            u.TextMid("Adaptive", right - 276, 48, Theme.Body, Theme.Muted, false, 1);

            // Filter by group
            float fx = x;
            if (Filter(u, "All", group == null, ref fx)) group = null;
            foreach (string g in groups) if (Filter(u, g, group == g, ref fx)) group = g;

            if (u.Button("Own drills", x + 160, 28, 116, Theme.Mid, Kind.Normal)) { a.Go(new OwnDrillsScreen()); return; }

            string hint = "Numbers are your best ranked runs: full length, normal size and speed.";
            if (group == null) Overview(a, u, x, ref hint); else Rows(a, u, x);
            if (a.Current == this) u.TextMid(hint, x, u.H - 28, Theme.Small, Theme.Faint);
        }

        static bool Filter(Ui u, string s, bool on, ref float x)
        {
            float w = u.TextW(s, Theme.Small, false) + 19;
            bool over = u.Over(x, 88, w, Theme.Low);
            u.Round(x, 88, w, Theme.Low, Theme.RoundControl, on ? Theme.Hover : Theme.Mix(Theme.Panel, Theme.Raised, u.Ease(x, 88, over)));
            u.TextMid(s, x + w / 2, 104, Theme.Small, on || over ? Theme.Text : Theme.Muted, false, 0.5f);
            x += w + 6;
            return over && u.In.Pressed;
        }

        /// <summary>Everything at a glance: names and best scores in three even columns.</summary>
        void Overview(App a, Ui u, float x, ref string hint)
        {
            const int columns = 4;
            const float gap = 36, colW = (Ui.ContentW - (columns - 1) * gap) / columns, top = 144;
            int[] cols = Split(groups, columns, 1.6f);
            float longest = 0, used = 0;
            for (int i = 0; i < groups.Count; i++)
            {
                used = (i > 0 && cols[i] != cols[i - 1] ? 0 : used) + Size(groups[i]) + 1.6f;
                longest = Math.Max(longest, used);
            }
            // Rows are as high as the window allows, so a short list is not cramped and a long one still fits.
            float row = Math.Max(24, Math.Min(32, (u.H - 48 - top) / longest));
            used = 0;
            for (int i = 0; i < groups.Count; i++)
            {
                string g = groups[i];
                if (i > 0 && cols[i] != cols[i - 1]) used = 0;
                float cx = x + cols[i] * (colW + gap), y = top + used * row;
                u.Text(g, cx, y, Theme.Small, Theme.Faint);
                y += row * 0.85f;
                foreach (ScenarioInfo s in Scenarios.All)
                {
                    if (GroupOf(s) != g) continue;
                    bool over = u.Over(cx - 12, y, colW + 24, row);
                    if (over) { u.Round(cx - 12, y, colW + 24, row, Theme.RoundInner, Theme.Raised); hint = s.Blurb; }
                    u.TextMid(s.Name, cx, y + row / 2, Theme.Body, Theme.Text);
                    RunSummary best = s.IsWarmup ? null : a.Best(s.Id);
                    if (best != null) u.TextMid(RoundView.Score(s, best), cx + colW, y + row / 2, Theme.Body, Theme.Muted, false, 1);
                    if (over && u.In.Pressed) { Flows.Drill(a, s.Id, null); return; }
                    y += row;
                }
                used += Size(g) + 1.6f;
            }
        }

        /// <summary>One group with room to say what each drill is about.</summary>
        void Rows(App a, Ui u, float x)
        {
            float y = 144;
            foreach (ScenarioInfo s in Scenarios.All)
            {
                if (GroupOf(s) != group) continue;
                bool over = u.Over(x, y, Ui.ContentW, 56);
                u.Round(x, y, Ui.ContentW, 56, Theme.RoundControl, Theme.Mix(Theme.Panel, Theme.Raised, u.Ease(x, y, over)));
                u.TextMid(s.Name, x + 24, y + 28, Theme.Body, Theme.Text, true);
                u.TextMid(u.Fit(s.Blurb, 730, Theme.Body), x + 264, y + 28, Theme.Body, Theme.Muted);
                RunSummary best = s.IsWarmup ? null : a.Best(s.Id);
                if (!s.IsWarmup) u.TextMid(best == null ? "Not played yet" : RoundView.Score(s, best), x + Ui.ContentW - 24, y + 28, Theme.Body, best == null ? Theme.Faint : Theme.Text, false, 1);
                if (over && u.In.Pressed) { Flows.Drill(a, s.Id, null); return; }
                y += 64;
            }
        }
    }

    public sealed class LessonScreen : Screen
    {
        readonly Lesson lesson;
        readonly Action back;
        readonly string drill;
        public LessonScreen(Lesson l, string drillId, Action back) { lesson = l; drill = drillId; this.back = back; }

        public override void Draw(App a, Ui u)
        {
            const float w = 640;
            if (u.Header(lesson.Title, null)) { back(); return; }
            float x = u.X0, y = 130;
            string[] heads = { "What happens", "Why", "What to do" }, texts = { lesson.What, lesson.Why, lesson.Fix };
            for (int i = 0; i < 3; i++)
            {
                u.Text(heads[i], x, y, Theme.Small, i == 2 ? Theme.Accent : Theme.Faint);
                y += 26 + u.Para(texts[i], x, y + 24, w, Theme.Lead, Theme.Text) + 28;
            }
            ScenarioInfo s = drill == null ? null : Scenarios.Get(drill);
            if (s != null && u.Button("Start " + s.Name, x, y + 8, u.TextW("Start " + s.Name, Theme.Lead, true) + 56, Theme.Big, Kind.Primary))
                Flows.Drill(a, s.Id, null);
        }
    }

    public sealed class TrainingScreen : Screen
    {
        DailyPlan plan;
        public override void Enter(App a) { plan = Training.Today(a.P, a.LocalNow); }

        public override void Draw(App a, Ui u)
        {
            string streak = plan.StreakDays > 1 ? plan.StreakDays + " days in a row" : null;
            if (plan.MinutesToday >= 0.5) streak = (streak == null ? "" : streak + ", ") + Num.F(plan.MinutesToday, 0) + " min today";
            if (u.Header("Training", streak)) { a.Home(); return; }
            float x = u.X0, y = 104;
            const float lw = 600;
            u.Text(plan.Chosen ? "Day " + plan.DayNumber + " of " + plan.Program.Days.Count + ", " + plan.Program.Name : "Our pick for you: " + plan.Program.Name, x, y, Theme.Small, Theme.Muted);
            u.Text(plan.Day.Title, x, y + 24, Theme.Hero, Theme.Text, true);
            string state = plan.GoalReached ? "Goal reached: " : "Goal: ";
            float gw = 0;
            if (plan.GoalReached) { Check(u, x + 7, y + 90, Theme.Accent); gw = 22; }
            float gh = u.Para(state + plan.Day.Goal, x + gw, y + 80, lw - gw, Theme.Body, Theme.Text);
            y += 80 + gh + 20;
            for (int i = 0; i < plan.Steps.Count; i++)
            {
                DailyStep s = plan.Steps[i];
                ScenarioInfo info = Scenarios.Get(s.Step.ScenarioId);
                float cy = y + i * 46 + 23;
                u.Divider(x, y + i * 46, lw);
                if (s.Done) Check(u, x + 9, cy, Theme.Accent); else u.Ring(x + 9, cy, 7, 1.5f, Theme.Faint);
                u.TextMid(info.Name, x + 32, cy, Theme.Body, s.Done ? Theme.Muted : Theme.Text);
                u.TextMid(info.Group, x + 260, cy, Theme.Small, Theme.Faint);
                if (u.Button("Play", x + lw - 74, cy - 16, 74, Theme.Low, Kind.Quiet)) { a.Choose(plan.Program); Flows.Plan(a, plan, i); return; }
                u.TextMid(RoundView.Length(info, s.Step.Seconds), x + lw - 90, cy, Theme.Small, Theme.Faint, false, 1);
            }
            y += plan.Steps.Count * 46;
            u.Divider(x, y, lw);
            y += 24;
            string label = plan.ProgramFinished && plan.Completed ? "Programme finished" : plan.Completed ? "Play today again" : plan.StepsDone > 0 ? "Continue" : "Start day " + plan.DayNumber;
            if (u.Button(label, x, y, 220, Theme.Big, Kind.Primary)) { a.Choose(plan.Program); Flows.Plan(a, plan, -1); return; }
            if (u.Button("Warm up first", x + 236, y, 150, Theme.Big, Kind.Quiet)) { Flows.Warmup(a, plan.Warmup); return; }

            float px = x + 680, py = 104;
            const float pw = 440;
            u.Text("Programmes", px, py, Theme.Small, Theme.Muted);
            py += 28;
            foreach (TrainingProgram t in Training.Programs)
            {
                bool mine = plan.Chosen && plan.Program.Id == t.Id;
                const float h = 96;
                bool over = !mine && u.Over(px, py, pw, h);
                u.Round(px, py, pw, h, Theme.RoundPanel, over ? Theme.Raised : Theme.Panel);
                u.Text(t.Name, px + 20, py + 12, Theme.Lead, Theme.Text, true);
                u.Text(mine ? "Current" : t.Days.Count + " days", px + pw - 20, py + 15, Theme.Small, mine ? Theme.Accent : Theme.Faint, false, 1);
                u.Para(t.Blurb, px + 20, py + 40, pw - 40, Theme.Body, Theme.Muted, false, 2);
                if (over && u.In.Pressed) { a.P.ProgramId = null; a.Choose(t); Enter(a); return; }
                py += h + 10;
            }
        }

        public static void Check(Ui u, float x, float y, uint c)
        {
            u.Line(x - 6, y, x - 2, y + 5, 2.2f, c);
            u.Line(x - 2, y + 5, x + 7, y - 5, 2.2f, c);
        }
    }
}
