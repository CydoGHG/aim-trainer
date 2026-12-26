// What happens around runs: single drills, sequences with short breaks, and results.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    /// <summary>Ways to start playing.</summary>
    public static class Flows
    {
        public static PlaySpec Spec(string id, double seconds, string mode, RunOptions options)
        {
            PlaySpec s = new PlaySpec();
            s.ScenarioId = id; s.Seconds = seconds; s.Mode = mode;
            if (options != null) s.Options = options;
            return s;
        }

        /// <summary>options null = the player's own targets.</summary>
        public static void Drill(App a, string id, RunOptions options, Action back = null)
        {
            RunOptions o = options;
            if (o == null)
            {
                o = new RunOptions();
                o.Style = a.P.Style;
                o.Adaptive = a.Adaptive && Scenarios.Get(id).CanAdapt;
                if (o.Adaptive) o.StartDifficulty = a.StartDifficulty(id);
            }
            if (Scenarios.Get(id).IsScoped && a.LastOptic != null && Optics.Get(a.P.Game, a.LastOptic) != null) o.OpticId = a.LastOptic;
            PlaySpec s = Spec(id, Scenarios.Get(id).Rounds > 0 ? Scenarios.Get(id).DefaultSeconds : a.RunSeconds, "train", o);
            a.Go(new PlayScreen(s, delegate(RunRecord r) { a.Go(new ResultScreen(s, r, back)); }, back ?? a.Home));
        }

        public static void Again(App a, PlaySpec old, Action back = null)
        {
            if (old.Race != null) { Race(a, old.Race, back ?? a.Home); return; }
            if (old.Daily) { Daily(a); return; }
            if (OwnDrills.Is(old.ScenarioId)) { Own(a, old.ScenarioId, back); return; }
            PlaySpec s = Spec(old.ScenarioId, old.Seconds, "train", old.Options);
            a.Go(new PlayScreen(s, delegate(RunRecord r) { a.Go(new ResultScreen(s, r, back)); }, back ?? a.Home));
        }

        /// <summary>The drill as it is ranked, in the player's own colours.</summary>
        static PlaySpec Fair(App a, string id)
        {
            ScenarioInfo info = Scenarios.Get(id);
            PlaySpec s = Spec(id, info.DefaultSeconds, "train", null);
            s.Options.Style = App.CopyStyle(a.P.Style, a.P.Style.Name);
            s.Options.Style.SizeScale = s.Options.Style.SpeedScale = 1;
            if (info.IsScoped && a.LastOptic != null && Optics.Get(a.P.Game, a.LastOptic) != null) s.Options.OpticId = a.LastOptic;
            s.AutoStart = true;
            return s;
        }

        public static void Own(App a, OwnDrill o, Action back = null) { OwnDrills.Name(o.Id, o.Name); Own(a, o.Id, back); }

        static void Own(App a, string id, Action back = null)
        {
            PlaySpec s = Fair(a, id);
            OwnSpec own;
            if (OwnDrills.Read(id, out own) && own.Shape > 0) s.Options.Style.Shape = (TargetShape)(own.Shape - 1);
            if (back == null) back = delegate { a.Go(new OwnDrillsScreen()); };
            a.Go(new PlayScreen(s, delegate(RunRecord r) { a.Go(new ResultScreen(s, r, back)); }, back));
        }

        /// <summary>A try of today's challenge.</summary>
        public static void Daily(App a)
        {
            PlaySpec s = Fair(a, AimTrainer.Online.Daily.DrillId(a.UtcNow));
            s.Seed = AimTrainer.Online.Daily.Seed(a.UtcNow);
            s.Daily = true;
            Action back = delegate { a.Go(new DailyScreen()); };
            a.Go(new PlayScreen(s, delegate(RunRecord r) { a.Go(new ResultScreen(s, r, back)); }, back));
        }

        public static void Race(App a, Race race, Action back)
        {
            int today = AimTrainer.Online.Daily.DayNumber(a.UtcNow);
            if (race.Day > 0 && race.Day != today)
            {
                a.Go(new DailyScreen());
                a.Tell("The day is over, there is a new challenge.");
                return;
            }
            PlaySpec s = Fair(a, race.ScenarioId);
            s.Race = race;
            if (race.Day > 0) { s.Seed = AimTrainer.Online.Daily.Seed(a.UtcNow); s.Daily = true; }
            a.Go(new PlayScreen(s, delegate(RunRecord r) { a.Go(new ResultScreen(s, r, back)); }, back));
        }

        public static void Balanced(App a)
        {
            List<PlaySpec> l = new List<PlaySpec>();
            foreach (string id in Scenarios.BalancedOrder)
            {
                RunOptions o = new RunOptions();
                o.Style = App.CopyStyle(a.P.Style, a.P.Style.Name);
                o.Style.SizeScale = o.Style.SpeedScale = 1;     // the test only means something at the drill's own difficulty
                l.Add(Spec(id, 30, "balanced", o));
            }
            a.Go(new SequenceScreen("Find your weak spot", l, false, delegate(int played)
            {
                if (played >= 4) { a.P.BalancedTestDone = true; a.SaveProfile(); a.Go(new BalancedResultScreen()); }
                else a.Home();
            }));
        }

        public static void Warmup(App a, Routine r)
        {
            List<PlaySpec> l = new List<PlaySpec>();
            foreach (RoutineStep s in r.Steps) l.Add(Spec(s.ScenarioId, s.Seconds, "warmup", Looks(a, s.Options)));
            a.Go(new SequenceScreen(r.Name, l, true, delegate(int played)
            {
                if (played == 0) a.Home(); else a.Go(new WarmScreen());
            }));
        }

        /// <summary>step -1 = everything still open today, or the whole day again when it is done.</summary>
        public static void Plan(App a, DailyPlan plan, int step)
        {
            List<PlaySpec> l = new List<PlaySpec>();
            for (int i = 0; i < plan.Steps.Count; i++)
            {
                if (step >= 0 ? i != step : plan.Steps[i].Done && !plan.Completed) continue;
                RoutineStep s = plan.Steps[i].Step;
                l.Add(Spec(s.ScenarioId, s.Seconds, "train", Looks(a, s.Options)));
            }
            if (l.Count == 1) { Again(a, l[0]); return; }
            a.Go(new SequenceScreen("Day " + plan.DayNumber + ": " + plan.Day.Title, l, true, delegate(int played) { a.Go(new TrainingScreen()); }));
        }

        /// <summary>The routine's size and speed in the player's own colours. Shared options are never changed.</summary>
        static RunOptions Looks(App a, RunOptions from)
        {
            RunOptions o = new RunOptions();
            o.Style = App.CopyStyle(a.P.Style, a.P.Style.Name);
            o.Style.SizeScale = from.Style.SizeScale;
            o.Style.SpeedScale = from.Style.SpeedScale;
            o.OpticId = from.OpticId;
            o.Adaptive = from.Adaptive;
            o.StartDifficulty = from.StartDifficulty;
            return o;
        }

        /// <summary>A new test. of: for the refinement, the result to refine.</summary>
        public static void Sens(App a, SensKind kind, SensResult of = null)
        {
            Sens(a, kind == SensKind.Refine ? SensTestPlan.Refine(of.HasResult && !of.Flat ? of.BestCm360 : a.Cm360, a.NextSeed(), SensFinder.Unsure(of))
                : kind == SensKind.Full ? SensTestPlan.Full(a.Cm360, a.NextSeed()) : SensTestPlan.Quick(a.Cm360, a.NextSeed()));
        }

        /// <summary>Plays a test up to its next break. The rest follows from the saved rounds, see SensTestPlan.Open.</summary>
        public static void Sens(App a, SensTestPlan plan)
        {
            bool refine = plan.Kind == SensKind.Refine;
            int now = Math.Min(plan.Rounds.Count, refine ? plan.Total : SensTestPlan.PartRounds - plan.Done % SensTestPlan.PartRounds);
            string title = plan.Kind == SensKind.Full ? "Sensitivity test, part " + (plan.Done / SensTestPlan.PartRounds + 1) + " of " + SensTestPlan.Parts : "Sensitivity test";
            List<PlaySpec> l = new List<PlaySpec>();
            foreach (SensRound r in plan.Rounds.GetRange(0, now))
            {
                PlaySpec s = Spec(r.ScenarioId, r.Seconds, refine ? "refine" : "sens", null);
                s.Options.Style = App.CopyStyle(a.P.Style, a.P.Style.Name);
                s.Options.Style.SizeScale = s.Options.Style.SpeedScale = 1;
                s.Seed = r.Seed;
                s.Cm360 = r.Cm360;
                s.Blind = true;
                l.Add(s);
            }
            a.Go(new SequenceScreen(title, l, false, delegate(int played) { a.Go(new SensScreen()); }));
        }
    }

    /// <summary>Plays several runs with a short break before each. Every finished run is saved at once.</summary>
    public sealed class SequenceScreen : Screen
    {
        const double AutoSeconds = 8;
        readonly string title;
        readonly List<PlaySpec> specs;
        readonly bool auto;
        readonly Action<int> onEnd;
        int index, played;
        double shownAt;
        bool ending;

        /// <summary>auto: the next run starts by itself after a few seconds.</summary>
        public SequenceScreen(string title, List<PlaySpec> specs, bool auto, Action<int> onEnd)
        {
            this.title = title; this.specs = specs; this.auto = auto; this.onEnd = onEnd;
            for (int i = 0; i < specs.Count; i++)
            {
                specs[i].AutoStart = true;
                specs[i].Step = (specs[i].Blind ? "Round " : "") + (i + 1) + " of " + specs.Count;
            }
        }

        public int Index { get { return index; } }
        /// <summary>For pictures.</summary>
        public void JumpTo(int i) { index = i; }

        public override void Enter(App a) { shownAt = a.Time; }

        void Start(App a)
        {
            a.Go(new PlayScreen(specs[index], delegate(RunRecord r)
            {
                played++;
                index++;
                a.Submit(r, delegate(PlayedRun p) { });
                a.Go(this);
            }, delegate { End(a); }));
        }

        /// <summary>Waits for the last analysis, so the next screen shows everything.</summary>
        void End(App a)
        {
            ending = true;
            if (a.Current != this) a.Go(this);
        }

        public override void Draw(App a, Ui u)
        {
            float x = u.X0;
            if (index >= specs.Count) ending = true;
            if (ending)
            {
                u.Text("One moment, working it out", u.W / 2, u.H / 2 - 20, Theme.Lead, Theme.Muted, false, 0.5f);
                if (a.Work.Idle) onEnd(played);
                return;
            }
            if (u.Header(title, null)) { End(a); return; }
            PlaySpec s = specs[index];
            ScenarioInfo info = Scenarios.Get(s.ScenarioId);
            double left = 0;
            for (int i = index; i < specs.Count; i++) left += specs[i].Seconds + 8;
            HomeScreen.Dots(u, x + 6, 150, specs.Count, index);
            u.Text(s.Step + ", about " + Duration(left) + " left", x, 172, Theme.Small, Theme.Faint);
            u.Text(s.Blind ? (index == 0 ? "Ready?" : "Short break") : info.Name, x, 206, Theme.Hero, Theme.Text, true);
            string text = s.Blind
                ? (index == 0 ? "Every kind of aiming in turn, a few seconds each: click the targets that stand still, stay on those that move. Every round feels a little different, and that is the point."
                    : "Shake out your hand and put the mouse back in the middle of the pad.")
                : info.Blurb;
            u.Para(text, x, 268, 600, Theme.Lead, Theme.Muted);
            if (info.IsFlash) u.Text("Flashes are at least 4 seconds apart. Settings has a darker flash for sensitive eyes.", x, 330, Theme.Body, Theme.Muted);
            if (info.IsScoped) u.Text("The right mouse button scopes in.", x, 330, Theme.Body, Theme.Muted);
            PlayScreen.InexactNote(a, u, x, 442, 0);
            double wait = AutoSeconds - (a.Time - shownAt);
            bool counting = auto && index > 0 && !a.Headless;
            string label = counting ? "Start (" + Math.Max(1, (int)Math.Ceiling(wait)) + ")" : "Start";
            if (u.Button(label, x, 372, 200, Theme.Big, Kind.Primary) || u.In.Enter || u.In.Space || (counting && wait <= 0 && a.Win.Focused)) { Start(a); return; }
            if (!s.Blind && u.Button("Skip", x + 212, 372, 90, Theme.Big, Kind.Quiet)) { index++; shownAt = a.Time; }
            if (u.Button("Stop here", x + (s.Blind ? 212 : 306), 372, 120, Theme.Big, Kind.Quiet)) End(a);
        }

        public static string Duration(double seconds)
        {
            if (seconds < 55) return Num.F(Math.Ceiling(seconds / 10) * 10, 0) + " seconds";
            int half = (int)Math.Round(seconds / 30);
            return (half / 2) + (half % 2 == 1 ? ".5" : "") + (half == 2 ? " minute" : " minutes");
        }
    }

    public sealed class WarmScreen : Screen
    {
        CoachReport report;
        public override void Enter(App a) { report = Coach.Report(a.P); }
        public override void Draw(App a, Ui u)
        {
            float x = u.X0;
            if (u.Header("Warm-up", null)) { a.Home(); return; }
            u.Text("You are warm", x, 170, Theme.Hero, Theme.Text, true);
            u.Para("Good time for your match, or for the drill that helps you most right now.", x, 230, 560, Theme.Lead, Theme.Muted);
            ScenarioInfo n = Scenarios.Get(report.NextScenarioId);
            string label = "Start " + n.Name;
            float w = u.TextW(label, Theme.Lead, true) + 56;
            if (u.Button(label, x, 318, w, Theme.Big, Kind.Primary)) { Flows.Drill(a, n.Id, null); return; }
            if (u.Button("Done", x + w + 12, 318, 100, Theme.Big, Kind.Quiet)) a.Home();
        }
    }

    /// <summary>After the balanced test: strengths, the weak spot, and the one thing to do next.</summary>
    public sealed class BalancedResultScreen : Screen
    {
        CoachReport r;
        public override void Enter(App a) { r = Coach.Report(a.P); }
        public override void Draw(App a, Ui u)
        {
            float x = u.X0, right = x + Ui.ContentW;
            if (u.Header("Your result", null)) { a.Home(); return; }
            u.Text(r.Headline, x, 130, Theme.Hero, Theme.Text, true);
            float y = 190 + u.Para(r.Why, x, 190, 580, Theme.Lead, Theme.Muted) + 28;
            ScenarioInfo n = Scenarios.Get(r.NextScenarioId);
            string label = "Start " + n.Name;
            float bw = Math.Max(220, u.TextW(label, Theme.Lead, true) + 56);
            if (u.Button(label, x, y, bw, Theme.Big, Kind.Primary) || u.In.Enter) { Flows.Drill(a, n.Id, null); return; }
            if (u.Button("Home", x + bw + 12, y, 100, Theme.Big, Kind.Quiet)) { a.Home(); return; }
            u.Text("Your skills, 0 to 100. A regular player is around 50.", right - 400, 136, Theme.Small, Theme.Faint);
            HomeScreen.SkillBars(u, r, right - 400, 166, 400);
            y = Math.Max(y + 90, 400);
            u.Divider(x, y, Ui.ContentW);
            u.Text(r.TopFindings.Count == 0 ? "No clear mistake stood out. Nice." : "What stood out", x, y + 24, Theme.Small, Theme.Faint);
            y += 54;
            float col = (Ui.ContentW - 64) / 3;
            for (int i = 0; i < r.TopFindings.Count && i < 3; i++)
            {
                Finding f = r.TopFindings[i];
                float cx = x + i * (col + 32);
                u.Text(u.Fit(f.Title, col, Theme.Lead, true), cx, y, Theme.Lead, Theme.Text, true);
                float h = u.Para(f.Detail, cx, y + 32, col, Theme.Body, Theme.Muted, false, 4);
                Lesson l = Lessons.Get(f.Id);
                if (l != null && u.Link("Learn more", cx, y + 42 + h, Theme.Small, Theme.Accent)) { a.Go(new LessonScreen(l, f.TrainScenarioId, delegate { a.Go(this); })); return; }
            }
        }
    }

    public sealed partial class ResultScreen : Screen
    {
        readonly PlaySpec spec;
        readonly RunRecord record;
        PlayedRun run;
        List<Try> tries;
        bool sent;

        readonly Action returnTo;
        public ResultScreen(PlaySpec spec, RunRecord r, Action back = null) { this.spec = spec; record = r; returnTo = back; }
        public PlayedRun Run { get { return run; } }

        void Review(App a, int round, bool atPop)
        {
            ReplayScreen replay = new ReplayScreen(record, run.Analysis, delegate { a.Go(this); });
            replay.Select(round);
            if (atPop) replay.JumpToPop();
            a.Go(replay);
        }

        public override void Enter(App a)
        {
            if (sent) return;
            sent = true;
            a.Submit(record, delegate(PlayedRun p) { if (p.Analysis != null) tries = RoundView.Tries(record, p.Analysis); run = p; });
        }

        public override void Draw(App a, Ui u)
        {
            ScenarioInfo info = Scenarios.Get(record.ScenarioId);
            float x = u.X0, right = x + Ui.ContentW;
            if (u.Header(info.Name, Num.F(record.Duration, 0) + " s, " + Num.F(record.Cm360, 1) + " cm/360" + (info.IsFlash ? RoundView.Speed(record) : "")))
            {
                if (returnTo != null) returnTo(); else a.MenuBack();
                return;
            }
            if (run == null) { u.Text("One moment, looking at every movement", u.W / 2, u.H / 2 - 20, Theme.Lead, Theme.Muted, false, 0.5f); return; }
            if (run.Analysis == null)
            {
                u.Text("This run could not be analysed.", x, 140, Theme.Lead, Theme.Text);
                if (u.Button("Play again", x, 190, 160, Theme.Big, Kind.Primary)) Flows.Again(a, spec, returnTo);
                return;
            }
            RunAnalysis an = run.Analysis;
            DrawResultTabs(a, u, info, an);
            if (a.Current == this) ResultActions(a, u, info, an, x, right);
        }

        void Overview(App a, Ui u, ScenarioInfo info, RunAnalysis an, float x, float right)
        {
            // Score and the few numbers that matter
            u.Text(RoundView.Score(info, run.Summary), x, 82, Theme.Score, Theme.Text, true);
            RunSummary before = run.BestBefore;
            string vs;
            bool best = false;
            if (!run.Summary.Ranked && !(OwnDrills.Is(info.Id) && record.Duration > info.DefaultSeconds - 0.01)) vs = before == null ? "Not ranked" : "Not ranked, best " + RoundView.Score(info, before);
            else if (before == null) vs = "Your first score here";
            else if (an.Score > before.Score) { vs = info.ScoreRule == ScoreRule.Count && run.Summary.Won == before.Won ? "New best, as many but faster"
                : info.ScoreRule == ScoreRule.Reaction || info.ScoreRule == ScoreRule.Count ? "New best, before " + RoundView.Score(info, before) : "New best, +" + Num.Score(an.Score - before.Score); best = true; }
            else if (info.ScoreRule == ScoreRule.Reaction && run.Summary.MedianMs < before.MedianMs) vs = "Best stays " + RoundView.Score(info, before) + ", lost tries count too";
            else vs = "Best " + RoundView.Score(info, before);
            if (spec.Race != null) { vs = spec.Race.Outcome(info, an.Score); best = Race.Ahead(info, an.Score, spec.Race.Score) > 0; }
            else if (spec.Daily) vs = DailyLine(info, out best);
            u.Text(vs, x, 150, Theme.Body, best ? Theme.Accent : Theme.Muted);
            string[] names, vals;
            Numbers(an, info, out names, out vals);
            float cw = names.Length > 5 ? 146 : 176, sx = right - cw * names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                u.Text(vals[i], sx + i * cw, 104, Theme.Title, Theme.Text, true);
                u.Text(names[i], sx + i * cw, 142, Theme.Small, Theme.Muted);
            }
            float y = 200;
            if (an.Rounds != null)
            {
                bool height = (info.Id == "angle_hold" || info.IsPeek || info.IsFlash) && an.PlacementCount > 0;
                if (an.Spray != null) RoundView.Bullets(u, an.Spray, x, y, Ui.ContentW, 84);
                int clicked = an.Spray != null ? -1 : RoundView.Chart(u, tries, an.Rounds, x, y, Ui.ContentW - (height ? 320 : 0), 84);
                if (clicked >= 0) { Review(a, clicked, false); return; }
                if (height) RoundView.Height(u, an, record.Targets[0].RadiusDeg, right - 290, y - 4, 290, 112);
                y += 140;
                if (an.Flash != null && an.Flash.Flashes > 0)
                {
                    int round = RoundView.Throws(u, an.Flash, x, y + 4, Ui.ContentW, 74);
                    if (round >= 0) { Review(a, round, true); return; }
                    y += 98;
                }
            }
            else if (!info.IsTracking) { u.ShareBar(an.OvershootPct, an.CleanPct, an.UndershootPct, an.OffAxisPct, x, y, Ui.ContentW); y += 98; }

            // One list: what went wrong, and the drill that helps
            float bottom = u.H - 84;
            u.Divider(x, y, Ui.ContentW);
            y += 20;
            bool wrong = run.Next.Count > 0 && run.Next[0].FindingId != null;
            u.Text(wrong ? "What to work on" : "What next", x, y, Theme.Small, Theme.Faint);
            y += 28;
            for (int i = 0; i < run.Next.Count && i < 3; i++)
            {
                Suggestion s = run.Next[i];
                Finding f = Find(an, s.FindingId);
                float tw = 760;
                string head = f != null ? f.Title : s.Title;
                float h = 30 + u.ParaH(s.Why, tw, Theme.Body);
                if (y + h > bottom) break;
                u.Text(head, x, y, Theme.Lead, Theme.Text, true);
                Lesson l = s.FindingId == null ? null : Lessons.Get(s.FindingId);
                if (l != null && u.Link("Learn more", x + u.TextW(head, Theme.Lead, true) + 18, y + 4, Theme.Small, Theme.Accent))
                {
                    a.Go(new LessonScreen(l, s.ScenarioId, delegate { a.Go(this); }));
                    return;
                }
                u.Para(s.Why, x, y + 28, tw, Theme.Body, Theme.Muted);
                if (u.Button("Start " + s.Title, right - 270, y + 6, 270, Theme.Mid, i == 0 ? Kind.Primary : Kind.Normal) || (i == 0 && u.In.Enter))
                {
                    Flows.Drill(a, s.ScenarioId, s.Options, returnTo);
                    return;
                }
                y += Math.Max(h, 60) + 18;
            }
            string good = null;
            foreach (Finding f in an.Findings) if (f.IsStrength && good == null) good = (f.Title + ". " + f.Detail).Replace(" %", "%");
            if (good != null && y + 40 < bottom)
            {
                TrainingScreen.Check(u, x + 7, y + 13, Theme.Accent);
                u.Text(u.Fit(good, Ui.ContentW - 30, Theme.Body), x + 24, y + 3, Theme.Body, Theme.Muted);
            }

        }

        void ResultActions(App a, Ui u, ScenarioInfo info, RunAnalysis an, float x, float right)
        {
            float by = u.H - 64, w;
            float bx = x;
            if (u.ButtonAuto("Play again", bx, by, Theme.Mid, Kind.Normal, out w) || u.In.Space) { Flows.Again(a, spec, returnTo); return; }
            bx += w + 10;
            w = -10;
            if (ReplayScreen.Has(record, an) && u.ButtonAuto(info.IsTracking ? "Watch the replay" : info.Fight > 0 || info.IsBehind ? "Look at every enemy" : info.IsPeek ? "Look at every peek" : info.IsFlash ? "Look at every round" : info.Walk > 1 ? "Look at every room" : info.Walk > 0 ? "Look at every round" : info.IsSpray ? "Look at every spray" : info.Sequences > 0 ? "Look at every sequence" : "Look at every flick", bx, by, Theme.Mid, Kind.Normal, out w)) { a.Go(new ReplayScreen(record, an, delegate { a.Go(this); })); return; }
            bx += w + 10;
            w = -10;
            if (an.Flicks.Count > 0 && u.ButtonAuto("Movement", bx, by, Theme.Mid, Kind.Normal, out w)) { a.Go(new MovementScreen(record, an, delegate { a.Go(this); })); return; }
            bx += w + 10;
            if (spec.Race != null && spec.Race.Points != null && run.Course != null)
            {
                if (u.ButtonAuto("The race", bx, by, Theme.Mid, Kind.Normal, out w)) { a.Go(new RaceScreen(spec.Race, delegate { a.Go(this); }, run.Course, an.Score)); return; }
            }
            else if (spec.Daily) { if (u.ButtonAuto("Daily challenge", bx, by, Theme.Mid, Kind.Normal, out w)) { a.Go(new DailyScreen()); return; } }
            else if (OwnDrills.Is(info.Id)) { if (u.ButtonAuto("Own drills", bx, by, Theme.Mid, Kind.Normal, out w)) { a.Go(new OwnDrillsScreen()); return; } }
            else if (u.ButtonAuto("Progress", bx, by, Theme.Mid, Kind.Quiet, out w)) { a.Navigate(new ProgressScreen(info.Id)); return; }
            bx += w + 10;
            if (u.ButtonAuto("Home", bx, by, Theme.Mid, Kind.Quiet, out w)) a.Home();
            if (record.Adaptive) u.TextMid("Difficulty reached: " + Num.F(record.EndDifficulty * 100, 0) + "%", right, by + 20, Theme.Small, Theme.Muted, false, 1);
        }

        /// <summary>The best try of the day counts, so a try is compared with that.</summary>
        string DailyLine(ScenarioInfo info, out bool best)
        {
            RunSummary before = run.BestTryBefore;
            best = run.Summary.Day > 0 && (before == null || run.Summary.Score > before.Score);
            if (run.Summary.Day == 0) return "Not a try of today's challenge";
            return before == null ? "Your first try today" : best ? "Your best try today, before " + RoundView.Score(info, before) : "Your best try today stays " + RoundView.Score(info, before);
        }

        static Finding Find(RunAnalysis a, string id)
        {
            foreach (Finding f in a.Findings) if (id != null && f.Id == id) return f;
            return null;
        }

        static void Numbers(RunAnalysis a, ScenarioInfo info, out string[] names, out string[] vals)
        {
            if (info.IsTracking && a.Tracking != null)
            {
                TrackingResult t = a.Tracking;
                names = new string[] { "on target", "average distance", "behind the target", "tremble" };
                vals = new string[] { Num.F(t.OnTargetPct, 0) + "%", Num.F(t.MeanErrorDeg, 1) + "\u00B0", Num.F(Math.Max(0, t.LagMs), 0) + " ms", Num.F(t.ShakeDegS, 1) + "\u00B0/s" };
                return;
            }
            if (a.Rounds != null) { RoundView.Numbers(info, a, out names, out vals); return; }
            names = new string[] { "accuracy", "targets hit", "reaction", "per target" };
            vals = new string[] { Num.F(a.AccuracyPct, 0) + "%", a.Kills.ToString(Num.Inv), Ms(a.MedianReactionMs), Ms(a.MedianTotalMs) };
            if (a.PlacementCount == 0) return;
            Array.Resize(ref names, 5); Array.Resize(ref vals, 5);
            names[4] = "from head height"; vals[4] = Num.F(a.PlacementHeightDeg, 1) + "\u00B0";
        }

        static string Ms(double v) { return v > 0 ? Num.F(v, 0) + " ms" : "\u2013"; }
    }
}
