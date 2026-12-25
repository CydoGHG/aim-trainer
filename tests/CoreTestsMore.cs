// Tests for the sensitivity finder, the coach, training plans, score codes and files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AimTrainer.Core;

public static partial class CoreTests
{
    static readonly DateTime Noon = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    static void CollectMore(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "sens: plans", Plans);
        Add(l, "sens: finds a real peak", FindsPeak);
        Add(l, "sens: noise is never sure of itself", NoiseIsUnsure);
        Add(l, "sens: old and new sittings", Sittings);
        Add(l, "sens: round score of the simulated player", RoundScore);
        Add(l, "coach: report", CoachReports);
        Add(l, "coach: suggestions match the mistake", Suggestions);
        Add(l, "coach: gives up on a drill that does not help", NotHelping);
        Add(l, "lessons: one for every finding", AllLessons);
        Add(l, "training: warm-ups and programmes", Routines);
        Add(l, "training: first bullet", FirstBullet);
        Add(l, "training: today", TodayPlan);
        Add(l, "codes: round trip and tampering", Codes);
        Add(l, "storage: round trip", StorageRoundTrip);
        Add(l, "storage: damaged files", Damaged);
        Add(l, "storage: ids cannot leave the folder", Traversal);
        Add(l, "storage: leaderboard", Leaders);
    }

    // ---- sensitivity ----

    static void Plans()
    {
        SensTestPlan p = SensTestPlan.Quick(43, 5);
        True(p.Rounds.Count == 10, "{0} rounds", p.Rounds.Count);
        for (int i = 0; i < 5; i++) Near(p.Rounds[i].Cm360, p.Rounds[9 - i].Cm360, 0, "mirrored");
        List<double> c = new List<double>();
        for (int i = 0; i < 5; i++) c.Add(p.Rounds[i].Cm360);
        c.Sort();
        double[] want = { 30.1, 36.12, 43, 51.17, 60.63 };
        for (int i = 0; i < 5; i++) Near(c[i], want[i], 0.001, "step");
        bool shuffled = false;
        for (int s = 0; s < 5; s++) if (SensTestPlan.Quick(43, s).Rounds[0].Cm360 != p.Rounds[0].Cm360) shuffled = true;
        True(shuffled, "always the same order");
        True(p.Rounds[0].ScenarioId == "sens_1ff" && p.Rounds[0].Seconds == SensTestPlan.RoundSeconds && p.Rounds[0].Seed != p.Rounds[9].Seed, "round");
        True(SensTestPlan.Refine(43, 1, 0).Rounds.Count == 6, "refine");
        bool forty = SensTestPlan.Quick(double.NaN, 1).Rounds.Exists(delegate(SensRound r) { return Math.Abs(r.Cm360 - 40) < 1e-9; });
        True(forty, "40 cm when unknown");
    }

    static double Gauss(Random r) { return Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble()); }

    /// <summary>Scores of one sitting: a hill in log(cm), noise, and getting warm.</summary>
    static List<SensPoint> Sitting(SensTestPlan plan, double peak, double drop, double noise, double warm, double level, DateTime when, Random r)
    {
        List<SensPoint> l = new List<SensPoint>();
        for (int i = 0; i < plan.Rounds.Count; i++)
        {
            double x = Math.Log(plan.Rounds[i].Cm360 / peak) / 0.35;
            SensPoint p = new SensPoint();
            p.Cm360 = plan.Rounds[i].Cm360;
            p.WhenUtc = when.AddSeconds(30 * i);
            p.Score = level - drop * x * x + noise * Gauss(r) + warm * i;
            l.Add(p);
        }
        return l;
    }

    static void FindsPeak()
    {
        const int n = 1000;
        foreach (double noise in new double[] { 1.5, 3 })
        {
            int inside = 0, answered = 0, near = 0, sure = 0;
            double off = 0, conf = 0;
            for (int s = 0; s < n; s++)
            {
                Random r = new Random(s);
                double peak = 43 * Math.Exp(0.4 * r.NextDouble() - 0.2);        // 35 to 53 cm
                SensResult f = SensFinder.Fit(Sitting(SensTestPlan.Quick(43, s), peak, 12, noise, 0.3, 60, Noon, r), 43, Noon);
                True(f.HasResult, "no result");
                conf += f.Confidence;
                if (f.Flat) continue;
                answered++;
                double e = Math.Abs(Math.Log(f.BestCm360 / peak));
                off += e;
                if (e < 0.10) near++;
                if (peak >= f.LowCm360 && peak <= f.HighCm360) inside++;
                if (f.Confidence >= 0.6) sure++;
            }
            Note("noise {0}: answered {1:0.0} %, off by {2:0.0} % on average, within 10 % in {3:0.0} %, range holds the truth {4:0.0} %, "
                + "mean confidence {5:0.00}, 0.6 or more in {6:0.0} %", noise, 100.0 * answered / n, 100 * off / answered,
                100.0 * near / answered, 100.0 * inside / answered, conf / n, 100.0 * sure / n);
            True(answered > (noise < 2 ? 0.95 : 0.6) * n, "answered {0}", answered);
            True(off / answered < (noise < 2 ? 0.05 : 0.09), "off by {0}", off / answered);
            True(inside >= 0.85 * answered, "range holds the truth in {0} of {1}", inside, answered);
        }
    }

    static void NoiseIsUnsure()
    {
        const int n = 4000;
        foreach (string kind in new string[] { "one test", "test and three refinements" })
        {
            int flat = 0, third = 0, sure = 0;
            double top = 0;
            for (int s = 0; s < n; s++)
            {
                Random r = new Random(s + 50000);
                List<SensPoint> l = Sitting(SensTestPlan.Quick(43, s), 43, 0, 3, 0.3, 60, Noon, r);
                if (kind != "one test")
                    for (int k = 1; k <= 3; k++) l.AddRange(Sitting(SensTestPlan.Refine(43, s + k, 0), 43, 0, 3, 0.3, 60 + 5 * Gauss(r), Noon.AddDays(5 * k), r));
                SensResult f = SensFinder.Fit(l, 43, Noon.AddDays(16));
                if (f.Flat) { flat++; Near(f.BestCm360, 43, 1e-9, "flat keeps the current value"); }
                if (f.Confidence >= 0.33) third++;
                if (f.Confidence >= 0.6) sure++;
                top = Math.Max(top, f.Confidence);
            }
            Note("{0}, no real difference: flat {1:0.0} %, confidence 0.33 or more {2:0.00} %, 0.6 or more {3:0.00} %, highest {4:0.00}",
                kind, 100.0 * flat / n, 100.0 * third / n, 100.0 * sure / n, top);
            True(flat >= 0.93 * n, "flat only {0}", flat);
            True(third <= 0.01 * n && sure <= 0.002 * n, "confident without reason: {0}, {1}", third, sure);
        }
        True(!SensFinder.Fit(null, 43, Noon).HasResult && !SensFinder.Fit(new List<SensPoint>(), 43, Noon).HasResult, "no points");
        List<SensPoint> three = Sitting(SensTestPlan.Quick(43, 1), 43, 20, 0, 0, 60, Noon, new Random(1)).GetRange(0, 3);
        True(!SensFinder.Fit(three, 43, Noon).HasResult, "three points");
    }

    static void Sittings()
    {
        // The player got 15 points better since the old test. That must not pull the answer to the newer steps.
        double off = 0, single = 0, conf = 0, conf1 = 0;
        const int n = 300;
        for (int s = 0; s < n; s++)
        {
            Random r = new Random(s);
            List<SensPoint> l = Sitting(SensTestPlan.Quick(43, s), 50, 12, 2, 0, 50, Noon.AddDays(-10), r);
            SensResult a = SensFinder.Fit(l, 43, Noon.AddDays(-10));
            l.AddRange(Sitting(SensTestPlan.Refine(50, s, 0), 50, 12, 2, 0, 65, Noon, r));
            l.AddRange(Sitting(SensTestPlan.Quick(43, s + 999), 50, 12, 2, 0, 65, Noon.AddDays(-1), r));
            SensResult b = SensFinder.Fit(l, 43, Noon);
            single += Math.Abs(Math.Log(a.BestCm360 / 50)) / n; off += Math.Abs(Math.Log(b.BestCm360 / 50)) / n;
            conf1 += a.Confidence / n; conf += b.Confidence / n;
        }
        Note("one test: off by {0:0.0} %, confidence {1:0.00}; pooled: {2:0.0} %, {3:0.00}", 100 * single, conf1, 100 * off, conf);
        True(off < single && off < 0.05 && conf > conf1, "pooling must help");

        SensResult edge = SensFinder.Fit(Sitting(SensTestPlan.Quick(43, 2), 120, 3, 0.5, 0, 90, Noon, new Random(2)), 43, Noon);
        True(edge.HasResult && !edge.Flat && edge.Confidence <= 0.4, "peak outside: confidence {0}", edge.Confidence);
        Near(edge.BestCm360, 43 * 1.41, 0.1, "clamped to the tested range");
        SensResult old = SensFinder.Fit(Sitting(SensTestPlan.Quick(43, 2), 50, 12, 1, 0, 60, Noon, new Random(2)), 43, Noon.AddDays(365));
        True(!double.IsNaN(old.Confidence), "a year later");
    }

    static void RoundScore()
    {
        double[] good = new double[24], bad = new double[24];
        for (int s = 0; s < good.Length; s++)
        {
            SimPlayer p = new SimPlayer(s);
            RunRecord r = p.Play(New("sens_1ff", 33, s));
            r.Cm360 = 43;
            good[s] = SensFinder.ScoreRound(r, Analyzer.Analyze(r)).Score;
            SimPlayer q = new SimPlayer(s);
            q.Over = 0.4; q.Slow = 1.3; q.LagMs = 170;
            r = q.Play(New("sens_1ff", 33, s));
            r.Cm360 = 43;
            bad[s] = SensFinder.ScoreRound(r, Analyzer.Analyze(r)).Score;
        }
        double mg = Mean(good), mb = Mean(bad);
        Note("steady player {0:0.0} (spread {1:0.0}), clumsy player {2:0.0} (spread {3:0.0})", mg, Spread(good), mb, Spread(bad));
        True(mg > mb + 5 && mg < 95 && mb > 5, "scores {0} and {1}", mg, mb);
        True(SensFinder.ScoreRound(new RunRecord(), Analyzer.Analyze(new RunRecord())).Score == 0, "empty round");
    }

    static double Mean(double[] v) { double s = 0; foreach (double x in v) s += x; return s / v.Length; }
    static double Spread(double[] v) { double m = Mean(v), s = 0; foreach (double x in v) s += (x - m) * (x - m); return Math.Sqrt(s / (v.Length - 1)); }

    // ---- coach ----

    static RunSummary Past(string id, double daysAgo, double skill)
    {
        RunSummary s = new RunSummary();
        s.RunId = "r" + Guid.NewGuid().ToString("N");
        s.ScenarioId = id; s.Mode = "train"; s.Duration = 60; s.Ranked = true;
        s.StartedUtc = Noon.AddDays(-daysAgo);
        s.Rounds = Scenarios.Get(id).Rounds;
        s.SkillScore = skill; s.Score = skill * 100; s.AccuracyPct = 88;
        ScenarioInfo i = Scenarios.Get(id);
        if (i.IsTracking) { s.OnTargetPct = 60; s.LagMs = 60; s.ShakeDegS = 5; } else { s.MedianTotalMs = 800; s.MedianReactionMs = 230; s.CleanPct = 70; }
        return s;
    }

    static void CoachReports()
    {
        CoachReport r = Coach.Report(new Profile());
        True(!r.HasEnoughData && r.NextScenarioId == "wide_flick" && r.SkillScores.Count == 0, "new player");
        Profile p = new Profile();
        for (int d = 1; d <= 6; d++)
        {
            p.History.Add(Past("wide_flick", d, 70)); p.History.Add(Past("micro", d, 60)); p.History.Add(Past("switch", d, 65));
            p.History.Add(Past("track_react", d, d <= 3 ? 40 : 30));
        }
        p.History.Add(Past("warm_flick", 0, 99));
        foreach (RunSummary s in p.History) if (s.ScenarioId == "wide_flick") s.OvershootPct = 45;
        r = Coach.Report(p);
        True(r.HasEnoughData && r.Weakest == Skill.Tracking && r.NextScenarioId == "track_react", "weakest {0}", r.Weakest);
        True(r.SkillScores[Skill.Tracking] > 35 && r.SkillScores[Skill.Tracking] < 40, "newer runs weigh more: {0}", r.SkillScores[Skill.Tracking]);
        Near(r.SkillScores[Skill.Flicking], 70, 0.1, "flicking");
        True(!r.SkillScores.ContainsKey(Skill.Scoped), "no data, no score");
        True(r.RecentTrendPct > 2, "trend {0}", r.RecentTrendPct);
        True(r.TopFindings.Count > 0 && r.TopFindings[0].Id == "overshoot", "top finding");
        Note("{0} | {1}", r.Headline, r.Why);
    }

    static void Suggestions()
    {
        Profile p = new Profile();
        SimPlayer over = new SimPlayer(1); over.Over = 0.6; over.Under = 0.02;
        List<Suggestion> l = Coach.AfterRound(p, Analyzer.Analyze(over.Play(New("wide_flick", 60, 1))));
        True(l.Count >= 1 && l.Count <= 3 && l[0].FindingId == "overshoot" && l[0].ScenarioId == "wide_flick", "overshoot: {0}", l[0].FindingId);
        Note("{0}: {1}", l[0].Title, l[0].Why);
        SimPlayer slow = new SimPlayer(1); slow.ReactionMs = 420; slow.Over = slow.Under = slow.Off = 0.02;
        l = Coach.AfterRound(p, Analyzer.Analyze(slow.Play(New("wide_flick", 60, 1))));
        True(l[0].FindingId == "slow_reaction" && l[0].ScenarioId == "reflex", "slow: {0}", l[0].FindingId);
        SimPlayer shaky = new SimPlayer(1); shaky.TremorDeg = 0.5; shaky.LagMs = 30;
        l = Coach.AfterRound(p, Analyzer.Analyze(shaky.Play(New("track_smooth", 60, 1))));
        True(l[0].FindingId == "shaky_tracking", "shaky: {0}", l[0].FindingId);
        SimPlayer late = new SimPlayer(1); late.LagMs = 280;
        l = Coach.AfterRound(p, Analyzer.Analyze(late.Play(New("track_react", 60, 1))));
        True(l.Exists(delegate(Suggestion s) { return s.FindingId == "slow_turns" || s.FindingId == "tracking_lag"; }), "late");

        SimPlayer fine = new SimPlayer(1); fine.Over = fine.Under = fine.Off = 0.02;
        l = Coach.AfterRound(p, Analyzer.Analyze(fine.Play(New("wide_flick", 60, 1))));
        True(l.Count >= 1 && l.Count <= 3 && l[0].FindingId == null, "no mistake still gives an idea");
        foreach (ScenarioInfo i in Scenarios.All)
        {
            SimPlayer any = new SimPlayer(2); any.Over = 0.4; any.EarlyClick = 0.5; any.LagMs = 250; any.TremorDeg = 0.3;
            l = Coach.AfterRound(p, Analyzer.Analyze(any.Play(New(i.Id, 60, 1))));
            True(l.Count >= 1 && l.Count <= 3, "{0}: {1} suggestions", i.Id, l.Count);
            foreach (Suggestion s in l)
                Scenarios.Create(s.ScenarioId, 60, 1, p.Game, s.Options);
        }
    }

    static void NotHelping()
    {
        Profile p = new Profile();
        SimPlayer over = new SimPlayer(1); over.Over = 0.6; over.Under = 0.02;
        RunAnalysis a = Analyzer.Analyze(over.Play(New("wide_flick", 60, 1)));
        for (int d = 1; d <= 5; d++) { RunSummary s = Past("wide_flick", d, 50); s.OvershootPct = 40; p.History.Add(s); }
        True(Coach.AfterRound(p, a)[0].ScenarioId == "wide_flick", "five runs are too few to give up");
        RunSummary six = Past("wide_flick", 6, 50); six.OvershootPct = 40; p.History.Add(six);
        Suggestion g = Coach.AfterRound(p, a)[0];
        True(g.ScenarioId == "micro" && g.Why.Contains("has not helped") && g.Options.Adaptive, "another drill: {0}, {1}", g.ScenarioId, g.Why);
        Note(g.Why);
        foreach (RunSummary s in p.History) if (s.StartedUtc > Noon.AddDays(-3.5)) s.OvershootPct = 25;
        True(Coach.AfterRound(p, a)[0].ScenarioId == "wide_flick", "it helps, so stay with it");
    }

    static void AllLessons()
    {
        string[] ids = { "overshoot", "undershoot", "off_axis", "slow_reaction", "hesitation", "many_corrections", "curved_path", "low_accuracy",
            "vanished", "early_click", "late_click", "low_tracking", "tracking_lag", "tracking_ahead", "shaky_tracking", "slow_turns",
            "false_start", "wrong_target", "uneven_reaction", "crosshair_height", "peek_missed", "peek_late", "one_side", "flash_late", "flash_far", "flash_back", "flash_head", "slow_turn", "order_lost", "order_slow",
            "spray_start", "spray_high", "spray_low", "spray_side", "spray_uneven", "spray_short",
            "step_early", "step_again", "step_late", "step_slide", "step_beside", "step_stay", "step_out",
            "room_open", "room_wide", "room_moving", "room_beside", "room_late" };
        foreach (string id in ids)
        {
            Lesson l = Lessons.Get(id);
            True(l != null && l.What.Length > 20 && l.Why.Length > 20 && l.Fix.Length > 20, "lesson {0}", id);
        }
        True(Lessons.All.Count == ids.Length && Lessons.Get("clean_flicks") == null, "count");
    }

    // ---- training ----

    static void Routines()
    {
        double[] want = { 180, 360, 600 };
        True(Training.Warmups.Count == 3, "three warm-ups");
        for (int i = 0; i < 3; i++)
        {
            Routine r = Training.Warmups[i];
            Near(r.TotalSeconds, want[i], 0, r.Name);
            RoutineStep a = r.Steps[0], z = r.Steps[r.Steps.Count - 1];
            True(Scenarios.Get(a.ScenarioId).IsWarmup && a.Options.Style.SizeScale > 1 && a.Options.Style.SpeedScale < 1, "{0} starts gently", r.Name);
            True(!z.Options.Style.ChangesDifficulty, "{0} ends at normal pace", r.Name);
        }
        HashSet<string> ids = new HashSet<string>();
        bool valorant = false;
        foreach (TrainingProgram t in Training.Programs)
        {
            True(ids.Add(t.Id) && t.Days.Count >= 5, "{0}", t.Id);
            if (t.Game == GameId.Valorant) valorant = true;
            foreach (ProgramDay d in t.Days)
            {
                foreach (RoutineStep s in d.Steps) Scenarios.Create(s.ScenarioId, s.Seconds, 1, GameId.Valorant, s.Options);
                True(d.Goal.Length > 10, "goal");
                if (d.Kind != GoalKind.Finish)
                    True(d.Steps.Exists(delegate(RoutineStep s) { return s.ScenarioId == d.GoalScenarioId; }), "{0}: goal without its drill", d.Title);
            }
        }
        True(valorant, "a programme for Valorant");

        Profile p = new Profile();
        for (int d = 1; d < 4; d++) { p.History.Add(Past("wide_flick", d, 70)); p.History.Add(Past("scope_flick", d, 20)); p.History.Add(Past("micro", d, 60)); }
        p.Style.Shape = TargetShape.Cube;
        Routine mine = Training.WarmupFor(p);
        RoutineStep last = mine.Steps[mine.Steps.Count - 1];
        True(last.ScenarioId == "scope_flick" && last.Options.OpticId == "rifle" && last.Options.Style.Shape == TargetShape.Cube, "warm-up for the weak skill");
        True(mine.TotalSeconds >= 240 && mine.TotalSeconds <= 360, "{0} s", mine.TotalSeconds);
        True(Training.WarmupFor(new Profile()).TotalSeconds == 360, "new player");
    }

    static void FirstBullet()
    {
        Routine w = Training.FirstBulletWarmup;
        True(w.TotalSeconds >= 240 && w.TotalSeconds <= 300 && Scenarios.Get(w.Steps[0].ScenarioId).IsWarmup && !w.Steps[w.Steps.Count - 1].Options.Style.ChangesDifficulty, "{0} s", w.TotalSeconds);
        True(new List<TrainingProgram>(Training.Programs).Exists(delegate(TrainingProgram t) { return t.Id == Training.FirstBullet; }), "programme");

        // Slow and overshooting: normally the slow start comes first, in the programme the landing.
        Profile p = new Profile();
        for (int d = 1; d < 5; d++)
        {
            RunSummary r = Past("one_tap", d, 60); r.AccuracyPct = 70; r.OvershootPct = 24; r.MedianReactionMs = 480; p.History.Add(r);
            r = Past("switch", d, 30); r.AccuracyPct = 92; p.History.Add(r);
            p.History.Add(Past("track_smooth", d, 70));
        }
        CoachReport usual = Coach.Report(p);
        True(usual.TopFindings[0].Id == "slow_reaction" && usual.Weakest == Skill.Switching && usual.NextScenarioId == "switch", "usual: {0}, {1}", usual.TopFindings[0].Id, usual.NextScenarioId);
        p.ProgramId = Training.FirstBullet; p.ProgramStartedUtc = DateTime.UtcNow.AddDays(-1);
        CoachReport c = Coach.Report(p);
        True(c.Headline == "Work on your first shot" && c.TopFindings[0].Id != "slow_reaction" && c.NextScenarioId == c.TopFindings[0].TrainScenarioId, "{0}: {1}", c.Headline, c.TopFindings[0].Id);
        Note("{0} | {1}", c.Headline, c.Why);
        True(Training.Today(p, DateTime.Now).Warmup.Id == "warmup_first", "its own warm-up");

        RunAnalysis a = new RunAnalysis();
        a.ScenarioId = "wide_flick";
        foreach (string id in new string[] { "slow_reaction", "overshoot" })
        {
            Finding f = new Finding(); f.Id = id; f.Severity = id == "overshoot" ? 0.3f : 0.6f; f.Title = f.Detail = id;
            a.Findings.Add(f);
        }
        True(Coach.AfterRound(p, a)[0].FindingId == "overshoot" && a.Findings[0].Id == "slow_reaction", "after a round, without changing the analysis");
        p.ProgramId = null;
        True(Coach.AfterRound(p, a)[0].FindingId == "slow_reaction", "without the programme nothing changes");
    }

    static void TodayPlan()
    {
        Profile p = new Profile();
        DateTime now = new DateTime(2026, 12, 24, 18, 0, 0, DateTimeKind.Local);
        DailyPlan d = Training.Today(p, now);
        True(!d.Chosen && d.Program.Id == "valorant" && d.DayNumber == 1 && d.StepsDone == 0 && d.StreakDays == 0, "new player");
        p.ProgramId = "basics";
        p.ProgramStartedUtc = now.AddDays(-5).ToUniversalTime();
        PlayDay(p, Training.Programs[0].Days[0], now.AddDays(-9));      // before the start: does not count
        PlayDay(p, Training.Programs[0].Days[0], now.AddDays(-4));
        PlayDay(p, Training.Programs[0].Days[1], now.AddDays(-1));
        d = Training.Today(p, now);
        True(d.Chosen && d.DayNumber == 3 && !d.Completed && d.StreakDays == 1, "day {0}, streak {1}", d.DayNumber, d.StreakDays);
        p.History.Add(At(Past("micro", 0, 50), now.AddHours(-1)));
        d = Training.Today(p, now);
        True(d.StepsDone == 1 && d.Steps[0].Done && !d.Steps[3].Done && d.StreakDays == 2, "micro is planned twice, played once: {0}", d.StepsDone);
        True(d.GoalReached, "88 % accuracy reaches 80");
        Near(d.MinutesToday, 1, 0, "minutes");
        PlayDay(p, Training.Programs[0].Days[2], now.AddMinutes(-30));
        d = Training.Today(p, now);
        True(d.Completed && d.DayNumber == 3, "done today, the next day waits for tomorrow");
        True(Training.Today(p, now.AddDays(1)).DayNumber == 4, "tomorrow");
        for (int i = 3; i < 7; i++) PlayDay(p, Training.Programs[0].Days[i], now.AddDays(i));
        d = Training.Today(p, now.AddDays(9));
        True(d.ProgramFinished && d.DayNumber == 7, "finished");
    }

    static RunSummary At(RunSummary s, DateTime local) { s.StartedUtc = local.ToUniversalTime(); return s; }
    static void PlayDay(Profile p, ProgramDay d, DateTime local)
    {
        foreach (RoutineStep s in d.Steps) p.History.Add(At(Past(s.ScenarioId, 0, 50), local));
    }

    // ---- codes ----

    static void Codes()
    {
        Profile p = new Profile();
        p.Id = "pabc123"; p.Name = "Jörg Ω";
        p.History.Add(Past("wide_flick", 3, 41.25)); p.History.Add(Past("wide_flick", 2, 60)); p.History.Add(Past("track_air", 1, 33));
        RunSummary shortRun = Past("micro", 1, 90); shortRun.Duration = 30; p.History.Add(shortRun);
        RunSummary easy = Past("switch", 1, 90); easy.Ranked = false; p.History.Add(easy);
        string code = ScoreCode.Export(p);
        Note("{0} characters: {1}", code.Length, code);
        ScoreCard c;
        True(ScoreCode.TryImport("  " + code.Insert(20, "\r\n ") + "\n", out c), "round trip");
        True(c.Name == "Jörg Ω" && c.ProfileId == "pabc123" && c.Rows.Count == 2, "{0}, {1} rows", c.Name, c.Rows.Count);
        ImportedScore w = c.Rows.Find(delegate(ImportedScore r) { return r.ScenarioId == "wide_flick"; });
        True(w.Score == 6000 && w.AccuracyPct == 88 && w.WhenUtc == Noon.AddDays(-2), "best row {0} {1}", w.Score, w.WhenUtc);

        int slipped = 0;
        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
        for (int i = 0; i < code.Length; i++)
            foreach (char x in letters)
                if (x != code[i] && ScoreCode.TryImport(code.Substring(0, i) + x + code.Substring(i + 1), out c)) slipped++;
        for (int i = 0; i < code.Length; i++)
        {
            if (ScoreCode.TryImport(code.Substring(0, i), out c)) slipped++;
            if (ScoreCode.TryImport(code.Remove(i, 1), out c)) slipped++;
            if (i + 1 < code.Length && code[i] != code[i + 1]
                && ScoreCode.TryImport(code.Substring(0, i) + code[i + 1] + code[i] + code.Substring(i + 2), out c)) slipped++;
        }
        Random dice = new Random(1);
        for (int i = 0; i < 20000; i++)
        {
            StringBuilder b = new StringBuilder("AIM1-");
            for (int k = dice.Next(200); k > 0; k--) b.Append(letters[dice.Next(64)]);
            if (ScoreCode.TryImport(b.ToString(), out c)) slipped++;
        }
        True(slipped == 0, "{0} damaged codes accepted", slipped);
        foreach (string s in new string[] { null, "", "AIM1-", "hello", new string('A', 100000), "AIM1-äöü", "AIM1-====" })
            True(!ScoreCode.TryImport(s, out c) && c == null, "accepted {0}", s);

        // A well-formed code with a bad id or an impossible score, checksum included
        True(!ScoreCode.TryImport(Forge("..\\evil", "micro", 100), out c), "path as id");
        True(!ScoreCode.TryImport(Forge("pabc", "micro", 4000000000), out c), "impossible score");
        True(ScoreCode.TryImport(Forge("pabc", "micro", 100), out c) && c.Rows.Count == 1, "the forger itself works");
        True(ScoreCode.TryImport(Forge("pabc", "future_drill", 100), out c) && c.Rows.Count == 0, "unknown drills are left out");
        Profile empty = new Profile(); empty.Id = "p1"; empty.Name = null;
        True(ScoreCode.TryImport(ScoreCode.Export(empty), out c) && c.Name == "Player" && c.Rows.Count == 0, "no scores yet");
    }

    static string Forge(string id, string drill, uint score)
    {
        List<byte> b = new List<byte>();
        b.Add(1);
        foreach (string s in new string[] { id, "Eve" }) { b.Add((byte)s.Length); b.AddRange(Encoding.UTF8.GetBytes(s)); }
        b.Add(1);
        b.Add((byte)drill.Length); b.AddRange(Encoding.UTF8.GetBytes(drill));
        b.AddRange(BitConverter.GetBytes(score)); b.Add(100); b.AddRange(BitConverter.GetBytes(1000u));
        uint c = 0xFFFFFFFF;
        foreach (byte x in b) { c ^= x; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? (c >> 1) ^ 0xEDB88320 : c >> 1; }
        b.AddRange(BitConverter.GetBytes(~c));
        return "AIM1-" + Convert.ToBase64String(b.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    // ---- files ----

    static string Folder(string name)
    {
        string d = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data-" + name + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
        Directory.CreateDirectory(d);
        return d;
    }

    static void StorageRoundTrip()
    {
        string dir = Folder("trip");
        try
        {
            Store s = new Store(dir);
            True(s.LoadProfiles().Count == 0 && s.LoadSettings().Fullscreen, "empty folder");
            Profile p = s.CreateProfile("Alex\r\n<b>");
            True(p.Name == "Alex<b>" && !p.SettingsConfirmed, "name {0}", p.Name);
            p.Game = GameId.CS2; p.Dpi = 1600; p.Sens = 0.605; p.ProgramId = "basics"; p.ProgramStartedUtc = Noon;
            p.Style.Shape = TargetShape.Cube; p.Style.SizeScale = 1.25; p.StylePresets.Add(new TargetStyle()); p.ScopeSens["awp_1"] = 0.82;

            foreach (double hz in new double[] { 1000, 8000 })
            {
                SimPlayer sim = new SimPlayer(1); sim.PollHz = hz; sim.EarlyClick = 0.3;
                RunRecord r = sim.Play(New("sens_mix", 60, 1));
                r.ProfileId = p.Id; r.StartedUtc = Noon; r.Dpi = 1600; r.Sens = 0.19; r.Cm360 = 42.97;
                RunAnalysis a = Analyzer.Analyze(r);
                s.SaveRun(r);
                p.History.Add(Analyzer.Summarize(r, a));
                RunRecord q = s.LoadRun(r.Id);
                True(q != null, "run did not load: {0}", string.Join("; ", s.LoadWarnings.ToArray()));
                Same(r, q, "run");
                True(q.Cm360 == r.Cm360 && q.StartedUtc == r.StartedUtc && q.Game == r.Game && q.Seed == r.Seed && q.PollingHz == hz, "fields");
                RunAnalysis b = Analyzer.Analyze(q);
                True(b.Score == a.Score && b.OvershootPct == a.OvershootPct && b.Tracking.LagMs == a.Tracking.LagMs, "same analysis");
                Note("60 s at {0} Hz: {1} reports in {2} KB", hz, r.Samples.Count, new FileInfo(Path.Combine(dir, "runs", r.Id + ".run")).Length / 1024);
            }
            RunRecord sc = new SimPlayer(1).Play(New("scope_quick", 20, 1));
            s.SaveRun(sc);
            Same(sc, s.LoadRun(sc.Id), "scoped run");
            SensPoint pt = new SensPoint(); pt.WhenUtc = Noon; pt.Cm360 = 43; pt.Score = 55.5; p.SensPoints.Add(pt);
            s.SaveProfile(p);
            s.SaveProfile(p);
            Profile g = s.LoadProfiles()[0];
            True(g.Id == p.Id && g.Game == GameId.CS2 && g.Sens == 0.605 && g.History.Count == 2 && g.SensPoints[0].Score == 55.5
                && g.SensPoints[0].WhenUtc == Noon && g.History[0].StartedUtc == Noon && g.Style.SizeScale == 1.25
                && g.Style.Shape == TargetShape.Cube && g.StylePresets.Count == 1 && g.ScopeSens["awp_1"] == 0.82
                && g.ProgramStartedUtc == Noon && g.History[0].Score == p.History[0].Score, "profile fields");
            AppSettings set = new AppSettings(); set.Volume = 0.25; set.FrameCap = 240; set.CrosshairColor = "nope"; set.Fullscreen = false;
            s.SaveSettings(set);
            set = s.LoadSettings();
            True(set.Volume == 0.25 && set.FrameCap == 240 && set.CrosshairColor == "#47CBA8" && !set.Fullscreen, "settings");
            set.MoveKeys = new int[] { 0x14B, 0x14D, 0x2A, 0x150 };
            set.FlashVolume = 0.4; set.RingVolume = 0.1; set.StillSmoke = true; set.WalkByDefault = true;
            set.LibraryLayout = 2; set.MovementCrosshair = true;
            s.SaveSettings(set);
            set = s.LoadSettings();
            True(set.MoveKeys.Length == 5 && set.MoveKeys[0] == 0x14B && set.MoveKeys[2] == 0x2A && set.MoveKeys[4] == 0x36, "keeps custom keys and finds a free walk key");
            True(set.FlashVolume == 0.4 && set.RingVolume == 0.1 && set.StillSmoke && set.WalkByDefault && set.LibraryLayout == 2 && set.MovementCrosshair, "advanced settings");
            True(s.LoadWarnings.Count == 0, "warnings: {0}", string.Join("; ", s.LoadWarnings.ToArray()));
            True(Directory.GetFiles(dir, "*.tmp", SearchOption.AllDirectories).Length == 0, "temporary files left");
        }
        finally { Directory.Delete(dir, true); }
    }

    static void Damaged()
    {
        string dir = Folder("bad");
        try
        {
            Store s = new Store(dir);
            Profile good = s.CreateProfile("Good"), half = s.CreateProfile("Half");
            string file = Path.Combine(dir, "profiles", half.Id + ".json");
            byte[] whole = File.ReadAllBytes(file), cut = new byte[whole.Length / 2];
            Array.Copy(whole, cut, cut.Length);
            File.WriteAllBytes(file, cut);
            string[] junk = { "", "null", "[]", "42", "{\"Version\":1}", "{\"Version\":\"x\"}", "{\"Version\":99,\"Profile\":{}}", "{{{{", "\0\0\0",
                "{\"Version\":1,\"Profile\":{\"Id\":\"junk9\",\"History\":7}}", "{\"Version\":1,\"Profile\":{\"Id\":\"junk10\",\"CreatedUtc\":\"never\"}}",
                new string('[', 5000) };
            for (int i = 0; i < junk.Length; i++) File.WriteAllText(Path.Combine(dir, "profiles", "junk" + i + ".json"), junk[i]);
            File.Copy(Path.Combine(dir, "profiles", good.Id + ".json"), Path.Combine(dir, "profiles", good.Id + " (copy).json"));
            List<Profile> l = s.LoadProfiles();
            True(l.Count == 1 && l[0].Name == "Good", "{0} profiles", l.Count);
            True(s.LoadWarnings.Count == junk.Length + 2, "{0} warnings: {1}", s.LoadWarnings.Count, string.Join("; ", s.LoadWarnings.ToArray()));
            Note("e.g. {0}", s.LoadWarnings[s.LoadWarnings.Count - 1]);
            for (int i = 0; i < junk.Length; i++) True(File.ReadAllText(Path.Combine(dir, "profiles", "junk" + i + ".json")) == junk[i], "junk {0} changed", i);
            True(Equal(File.ReadAllBytes(file), cut), "damaged file was touched");

            // Saving over a damaged file keeps the old bytes beside it.
            s.SaveProfile(half);
            string[] kept = Directory.GetFiles(Path.Combine(dir, "profiles"), "*.unreadable");
            True(kept.Length == 1 && Equal(File.ReadAllBytes(kept[0]), cut), "old bytes lost");
            True(s.LoadProfiles().Count == 2, "saved again");

            // Values out of range
            string wild = "{\"Version\":1,\"Profile\":{\"Id\":\"wild\",\"Name\":null,\"Game\":99,\"Dpi\":-5,\"Sens\":1e300,\"History\":[null,{\"ScenarioId\":\"../x\"},"
                + "{\"ScenarioId\":\"micro\",\"RunId\":\"..\\\\..\\\\x\",\"Duration\":60}],\"SensPoints\":null,\"Style\":null,\"StylePresets\":[null],\"ScopeSens\":null}}";
            File.WriteAllText(Path.Combine(dir, "profiles", "wild.json"), wild);
            Profile w = s.LoadProfiles().Find(delegate(Profile x) { return x.Id == "wild"; });
            True(w != null && w.Name == "Player" && w.Game == GameId.Valorant && w.Dpi == 800 && w.Sens == 0.4 && w.History.Count == 1
                && w.History[0].RunId == null && w.SensPoints.Count == 0 && w.Style != null && w.StylePresets.Count == 0 && w.ScopeSens.Count == 0, "repaired");
            Coach.Report(w); Training.Today(w, DateTime.Now); ScoreCode.Export(w);

            // Runs: every cut and many flipped bits
            RunRecord r = new SimPlayer(1).Play(New("switch", 5, 1));
            s.SaveRun(r);
            string rf = Path.Combine(dir, "runs", r.Id + ".run");
            byte[] full = File.ReadAllBytes(rf);
            Random dice = new Random(3);
            for (int i = 0; i < 400; i++)
            {
                byte[] b = (byte[])full.Clone();
                if (i % 2 == 0) Array.Resize(ref b, dice.Next(full.Length)); else b[dice.Next(b.Length)] ^= (byte)(1 << dice.Next(8));
                File.WriteAllBytes(rf, b);
                True(s.LoadRun(r.Id) == null, "damaged run {0} accepted", i);
            }
            File.WriteAllBytes(rf, full);
            Same(r, s.LoadRun(r.Id), "the original still loads");
            int warnings = s.LoadWarnings.Count;
            True(s.LoadRun("missing") == null && s.LoadWarnings.Count == warnings, "a missing run is no damage");
            File.WriteAllText(Path.Combine(dir, "settings.json"), "{oops");
            True(s.LoadSettings().Volume == 0.5 && s.LoadWarnings.Count == warnings + 1, "settings fall back");
        }
        finally { Directory.Delete(dir, true); }
    }

    static bool Equal(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static void Traversal()
    {
        string dir = Folder("ids");
        try
        {
            string data = Path.Combine(dir, "data");
            Store s = new Store(data);
            string[] bad = { "..", "../x", "..\\x", "a/b", "a\\b", "C:\\x", "C:x", "x.json", "", null, " ", "a b", "con", "NUL", "com1", "lpt9",
                "x\0y", "x:stream", new string('a', 65), "é", "%2e%2e" };
            foreach (string id in bad)
            {
                Profile p = new Profile(); p.Id = id; p.Name = "x";
                Refused(delegate { s.SaveProfile(p); }, id);
                RunRecord r = new RunRecord(); r.Id = id; r.ScenarioId = "micro";
                if (!string.IsNullOrEmpty(id)) Refused(delegate { s.SaveRun(r); }, id);
                ScoreCard c = new ScoreCard(); c.ProfileId = id; c.Name = "x";
                Refused(delegate { s.SaveImport(c); }, id);
                True(s.LoadRun(id) == null, "loaded {0}", id);
            }
            True(!Directory.Exists(data) || Directory.GetFiles(data, "*", SearchOption.AllDirectories).Length == 0, "something was written");
            True(Directory.GetFiles(dir).Length == 0, "something was written outside");
        }
        finally { Directory.Delete(dir, true); }
    }

    static void Refused(Action a, string id)
    {
        try { a(); }
        catch (ArgumentException) { return; }
        True(false, "id accepted: {0}", id);
    }

    static void Leaders()
    {
        string dir = Folder("board");
        try
        {
            Store s = new Store(dir);
            Profile a = s.CreateProfile("Anna"), b = s.CreateProfile("Ben");
            a.History.Add(Past("micro", 5, 50)); a.History.Add(Past("micro", 4, 70)); a.History.Add(Past("switch", 4, 99));
            b.History.Add(Past("micro", 1, 60));
            RunSummary half = Past("micro", 1, 95); half.Duration = 30; half.Mode = "balanced"; half.Ranked = false; b.History.Add(half);
            RunSummary lied = Past("micro", 1, 97); lied.Duration = 120; b.History.Add(lied);
            s.SaveProfile(a); s.SaveProfile(b);

            Profile friend = new Profile(); friend.Id = "pfriend"; friend.Name = "Cem";
            friend.History.Add(Past("micro", 2, 65));
            ScoreCard c;
            True(ScoreCode.TryImport(ScoreCode.Export(friend), out c), "code");
            s.SaveImport(c);
            friend.History.Add(Past("micro", 1, 80));
            ScoreCode.TryImport(ScoreCode.Export(friend), out c);
            s.SaveImport(c);
            ScoreCode.TryImport(ScoreCode.Export(a), out c);
            s.SaveImport(c);        // your own code
            IList<LeaderboardRow> l = s.Leaderboard("micro");
            True(l.Count == 3, "{0} rows", l.Count);
            True(l[0].Name == "Cem" && l[0].Score == 8000 && l[0].Imported, "first {0}", l[0].Name);
            True(l[1].Name == "Anna" && l[1].Score == 7000 && !l[1].Imported && l[1].WhenUtc == Noon.AddDays(-4), "second {0}", l[1].Name);
            True(l[2].Name == "Ben" && l[2].Score == 6000, "third {0} {1}", l[2].Name, l[2].Score);
            True(s.Leaderboard("warm_flick").Count == 0 && s.Leaderboard("nonsense").Count == 0, "no board");
            True(s.LoadProfiles().Count == 2 && s.LoadWarnings.Count == 0, "friends are not profiles");
        }
        finally { Directory.Delete(dir, true); }
    }
}
