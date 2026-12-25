// Warm-ups, training programmes and the plan for today.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    public class RoutineStep
    {
        public string ScenarioId;
        public double Seconds;
        public RunOptions Options;
    }

    public class Routine
    {
        public string Id;
        public string Name;
        public string Blurb;
        public List<RoutineStep> Steps = new List<RoutineStep>();
        public double TotalSeconds { get { double s = 0; foreach (RoutineStep r in Steps) s += r.Seconds; return s; } }
    }

    /// <summary>What a day asks for, checked against the runs of that day.</summary>
    public enum GoalKind { Finish, Accuracy, CleanFlicks, OnTarget, MaxOvershoot, MaxReaction, Won }

    public class ProgramDay
    {
        public string Title;
        public string Goal;
        public GoalKind Kind;
        /// <summary>Null for GoalKind.Finish.</summary>
        public string GoalScenarioId;
        public double GoalValue;
        public List<RoutineStep> Steps = new List<RoutineStep>();
    }

    public class TrainingProgram
    {
        public string Id;
        public string Name;
        public string Blurb;
        /// <summary>Null = for every game.</summary>
        public GameId? Game;
        public List<ProgramDay> Days = new List<ProgramDay>();
    }

    public class DailyStep
    {
        public RoutineStep Step;
        public bool Done;
    }

    public class DailyPlan
    {
        public TrainingProgram Program;
        /// <summary>False when the player has not picked a programme; then this is our suggestion, at day 1.</summary>
        public bool Chosen;
        /// <summary>Counts from 1.</summary>
        public int DayNumber;
        public ProgramDay Day;
        public Routine Warmup;
        public List<DailyStep> Steps = new List<DailyStep>();
        public int StepsDone;
        public bool Completed;
        public bool GoalReached;
        /// <summary>All days of the programme are done. The last day stays playable.</summary>
        public bool ProgramFinished;
        /// <summary>Days in a row with at least one run, today or yesterday included.</summary>
        public int StreakDays;
        public double MinutesToday;
    }

    /// <summary>The lists are shared: read them, do not change them.</summary>
    public static class Training
    {
        static readonly IList<Routine> warmups = Array.AsReadOnly(new Routine[]
        {
            Warmup("warmup_3", "Quick warm-up", "Three minutes to wake up your hand before a match.",
                Step("warm_flick", 45, 1.3, 0.8), Step("warm_track", 45, 1.2, 0.8), Step("wide_flick", 45, 1.3, 1), Step("speed_grid", 45, 1, 1)),
            Warmup("warmup_6", "Full warm-up", "Six minutes: loosen up, then tracking, small corrections and speed.",
                Step("warm_flick", 60, 1.4, 0.7), Step("warm_track", 60, 1.3, 0.7), Step("warm_micro", 60, 1.2, 1),
                Step("track_react", 60, 1.4, 0.8), Step("wide_flick", 60, 1.2, 1), Step("switch", 60, 1, 1)),
            Warmup("warmup_10", "Long warm-up", "Ten minutes for training days. Ends at your normal pace.",
                Step("warm_track", 90, 1.4, 0.6), Step("warm_flick", 90, 1.4, 0.7), Step("warm_micro", 60, 1.3, 1),
                Step("track_smooth", 60, 1.3, 0.8), Step("wide_flick", 60, 1.3, 1), Step("track_react", 60, 1.2, 0.9),
                Step("micro", 60, 1.2, 1), Step("switch", 60, 1.1, 1), Step("speed_grid", 60, 1, 1))
        });

        static readonly Routine tactical = Warmup("warmup_tactical", "Tactical warm-up", "Five minutes before a Valorant match: wake up, react to peeks, then first shots, head height and an angle.",
            Step("warm_flick", 45, 1.4, 0.8), Step("warm_micro", 45, 1.2, 1), Step("react_peek", 0, 1.2, 1), Step("one_tap", 45, 1.4, 1),
            Step("range_easy", 0, 1.2, 1), Step("angle_hold", 0, 1, 1), Step("site_clear", 30, 1, 1));

        static readonly Routine firstBullet = Warmup("warmup_first", "First bullet warm-up", "Under five minutes before a match: land on the target, stop, and let the first shot count.",
            Step("warm_micro", 45, 1.4, 0.8), Step("warm_flick", 45, 1.2, 0.8), Step("wide_flick", 45, 1.2, 1), Step("micro", 45, 1.1, 1),
            Step("one_tap", 60, 1.3, 1), Step("one_tap", 45, 1, 1));

        /// <summary>The programme for players who miss with the first shot. While it is chosen, the coach looks at first shots first.</summary>
        public const string FirstBullet = "first_bullet";

        static readonly IList<TrainingProgram> programs = Array.AsReadOnly(new TrainingProgram[]
        {
            Program("basics", "Solid basics", "One week through every kind of aiming, about ten minutes a day.", null,
                Day("Straight flicks", GoalKind.CleanFlicks, "wide_flick", 45, "wide_flick", "flick_long", "wide_flick", "micro"),
                Day("Calm tracking", GoalKind.OnTarget, "track_smooth", 55, "track_smooth", "track_strafe", "track_smooth", "track_react"),
                Day("Small corrections", GoalKind.Accuracy, "micro", 80, "micro", "micro_tiny", "peek", "micro"),
                Day("From target to target", GoalKind.Accuracy, "switch", 80, "switch", "switch_wide", "switch_move", "speed_single"),
                Day("Direction changes", GoalKind.OnTarget, "track_react", 45, "track_react", "track_air", "track_strafe", "track_react"),
                Day("The right moment", GoalKind.Accuracy, "timing_strafe", 70, "timing_strafe", "timing_cross", "timing_arc", "reflex"),
                Day("Everything together", GoalKind.Finish, null, 0, "wide_flick", "track_smooth", "micro", "track_react", "switch", "speed_grid")),
            Program("valorant", "Valorant: ten days", "Ten days for tactical shooters: level crosshair, one clean shot, angles, duels and scopes.", GameId.Valorant,
                Day("Head height", GoalKind.Won, "range_easy", 24, "range_easy", "peek", "angle_hold", "range_easy"),
                Day("One tap", GoalKind.Accuracy, "one_tap", 80, "one_tap", "micro", "micro_tiny", "one_tap"),
                Day("Swing and stop", GoalKind.CleanFlicks, "wide_flick", 50, "wide_flick", "peek", "flick_long", "wide_flick"),
                Day("Jiggle and strafe", GoalKind.Accuracy, "timing_strafe", 75, "timing_strafe", "track_strafe", "timing_strafe", "peek"),
                Day("Operator", GoalKind.Accuracy, "scope_flick", 75, "scope_flick", "scope_quick", "timing_cross", "scope_flick"),
                Day("Hold the angle", GoalKind.Won, "angle_hold", 16, "react_simple", "angle_hold", "react_peek", "angle_hold"),
                Day("Clear the corners", GoalKind.Accuracy, "site_clear", 80, "site_clear", "switch", "peek", "site_clear"),
                Day("Shoot first", GoalKind.Won, "duel", 13, "react_choice", "duel", "react_gonogo", "duel"),
                Day("No overshooting", GoalKind.MaxOvershoot, "wide_flick", 25, "wide_flick", "micro", "wide_flick", "scope_quick"),
                Day("Match day", GoalKind.Finish, null, 0, "range_medium", "one_tap", "duel", "site_clear", "range_hard")),
            Program(FirstBullet, "First bullet", "Seven days for players who are in time but miss with the first shot: land, stop, then shoot.", null,
                Day("Head height", GoalKind.Won, "range_easy", 24, "range_easy", "peek", "angle_hold", "range_easy"),
                Day("Land on it", GoalKind.CleanFlicks, "wide_flick", 50, "wide_flick", "flick_vertical", "micro", "wide_flick"),
                Day("Stop, then shoot", GoalKind.Accuracy, "one_tap", 80, "one_tap", "micro_tiny", "one_tap"),
                Day("No second correction", GoalKind.MaxOvershoot, "micro", 25, "micro", "wide_flick", "micro"),
                Day("First shot at a peek", GoalKind.Won, "react_peek", 12, "react_peek", "one_tap", "react_peek"),
                Day("After a flash", GoalKind.Won, "flash", 12, "flash", "flick_long", "flash"),
                Day("Match day", GoalKind.Finish, null, 0, "range_medium", "one_tap", "react_peek", "flash")),
            Program("tracking", "Tracking week", "Seven days for long fights: Apex, Overwatch and other games with a lot of following.", null,
                Day("Smooth start", GoalKind.OnTarget, "track_smooth", 55, "track_smooth", "track_strafe", "track_smooth"),
                Day("Strafes", GoalKind.OnTarget, "track_strafe", 45, "track_strafe", "track_react", "track_strafe"),
                Day("In the air", GoalKind.OnTarget, "track_air", 45, "track_air", "track_smooth", "track_air"),
                Day("Up close", GoalKind.OnTarget, "track_close", 50, "track_close", "track_strafe", "track_close"),
                Day("Through the scope", GoalKind.OnTarget, "scope_track", 45, "scope_track", "track_smooth", "scope_track"),
                Day("Surprises", GoalKind.OnTarget, "track_react", 50, "track_react", "track_air", "track_react"),
                Day("Test yourself", GoalKind.Finish, null, 0, "track_smooth", "track_react", "track_strafe", "track_air", "track_close")),
            Program("speed", "Faster hands", "Five days to get quicker without spraying.", null,
                Day("Find a rhythm", GoalKind.Accuracy, "speed_single", 85, "speed_single", "speed_grid", "speed_single"),
                Day("Start sooner", GoalKind.MaxReaction, "reflex", 290, "reflex", "speed_single", "reflex"),
                Day("Tight grid", GoalKind.Accuracy, "speed_cluster", 80, "speed_cluster", "speed_grid", "speed_cluster"),
                Day("Plan ahead", GoalKind.Accuracy, "switch", 85, "switch", "switch_wide", "switch"),
                Day("Full speed", GoalKind.Finish, null, 0, "speed_grid", "speed_cluster", "switch", "speed_single"))
        });

        public static IList<Routine> Warmups { get { return warmups; } }
        /// <summary>For Valorant and other tactical shooters. Not in Warmups, which are for every game.</summary>
        public static Routine TacticalWarmup { get { return tactical; } }
        /// <summary>For players who are in time but miss with the first shot. Not in Warmups either.</summary>
        public static Routine FirstBulletWarmup { get { return firstBullet; } }
        public static IList<TrainingProgram> Programs { get { return programs; } }

        static Routine Warmup(string id, string name, string blurb, params RoutineStep[] steps)
        {
            Routine r = new Routine();
            r.Id = id; r.Name = name; r.Blurb = blurb;
            r.Steps.AddRange(steps);
            return r;
        }

        static RoutineStep Step(string id, double seconds, double size, double speed)
        {
            RoutineStep s = new RoutineStep();
            s.ScenarioId = id; s.Seconds = Length(id, seconds);
            s.Options = Options(null, id, size, speed);
            return s;
        }

        /// <summary>Drills that end by count take the time they take; this is the usual one.</summary>
        static double Length(string id, double seconds)
        {
            ScenarioInfo i = Drills.Get(id).Info;
            return i.Rounds > 0 ? i.DefaultSeconds : seconds;
        }

        static TrainingProgram Program(string id, string name, string blurb, GameId? game, params ProgramDay[] days)
        {
            TrainingProgram p = new TrainingProgram();
            p.Id = id; p.Name = name; p.Blurb = blurb; p.Game = game;
            p.Days.AddRange(days);
            return p;
        }

        static ProgramDay Day(string title, GoalKind kind, string goalId, double value, params string[] drills)
        {
            ProgramDay d = new ProgramDay();
            d.Title = title; d.Kind = kind; d.GoalScenarioId = goalId; d.GoalValue = value;
            foreach (string id in drills) d.Steps.Add(Step(id, 60, 1, 1));
            int rounds = goalId == null ? 0 : Drills.Get(goalId).Info.Rounds;
            string name = goalId == null ? null : Drills.Get(goalId).Info.Name;
            switch (kind)
            {
                case GoalKind.Accuracy: d.Goal = FindingWriter.F("Hit {0:0} % of your shots in one run of {1}.", value, name); break;
                case GoalKind.CleanFlicks: d.Goal = FindingWriter.F("Land {0:0} % of first movements on the target in one run of {1}.", value, name); break;
                case GoalKind.OnTarget: d.Goal = FindingWriter.F("Stay on the target {0:0} % of the time in one run of {1}.", value, name); break;
                case GoalKind.MaxOvershoot: d.Goal = FindingWriter.F("Fly past at most {0:0} % of targets in one run of {1}.", value, name); break;
                case GoalKind.MaxReaction: d.Goal = FindingWriter.F("Start moving within {0:0} ms on average in one run of {1}.", value, name); break;
                case GoalKind.Won: d.Goal = FindingWriter.F("Win at least {0:0} of the {1} rounds in one run of {2}.", value, rounds, name); break;
                default: d.Goal = "Finish every drill of the day."; break;
            }
            return d;
        }

        /// <summary>The player's own look with the given size and speed, and an optic for scoped drills.</summary>
        internal static RunOptions Options(Profile p, string id, double size, double speed)
        {
            RunOptions o = new RunOptions();
            if (p != null && p.Style != null)
            {
                o.Style.Shape = p.Style.Shape;
                o.Style.Color = p.Style.Color; o.Style.HotColor = p.Style.HotColor;
                o.Style.Outline = p.Style.Outline; o.Style.OutlineColor = p.Style.OutlineColor;
            }
            o.Style.SizeScale = size;
            o.Style.SpeedScale = speed;
            if (p != null && Drills.Get(id).Info.IsScoped) o.OpticId = Optics.For(p.Game)[0].Id;
            return o;
        }

        /// <summary>About five minutes that end in the skill the player is weakest at.</summary>
        public static Routine WarmupFor(Profile p)
        {
            CoachReport r = Coach.Report(p);
            if (!r.HasEnoughData) return ForPlayer(p, warmups[1]);
            string main;
            switch (r.Weakest)
            {
                case Skill.Micro: main = "micro"; break;
                case Skill.Switching: main = "switch"; break;
                case Skill.Tracking: main = "track_react"; break;
                case Skill.Speed: main = "speed_grid"; break;
                case Skill.Timing: main = "timing_strafe"; break;
                case Skill.Scoped: main = "scope_flick"; break;
                case Skill.Reaction: main = "reflex"; break;
                default: main = "wide_flick"; break;
            }
            string easy = r.Weakest == Skill.Tracking ? "warm_track" : r.Weakest == Skill.Micro || r.Weakest == Skill.Scoped ? "warm_micro" : "warm_flick";
            Routine w = Warmup("warmup_you", "Your warm-up", "Made for you: it builds up to " + Coach.Name(r.Weakest).ToLowerInvariant()
                + ", your weakest skill right now.");
            w.Steps.Add(Mine(p, "warm_flick", 45, 1.4, 0.7));
            w.Steps.Add(Mine(p, "warm_track", 45, 1.3, 0.7));
            w.Steps.Add(Mine(p, easy, 60, 1.1, 0.9));
            w.Steps.Add(Mine(p, main, 60, 1.3, 0.8));
            w.Steps.Add(Mine(p, main, 60, 1, 1));
            return w;
        }

        /// <summary>A copy of a ready-made routine with the player's own target look and optic.</summary>
        public static Routine ForPlayer(Profile p, Routine r)
        {
            Routine c = Warmup(r.Id, r.Name, r.Blurb);
            foreach (RoutineStep s in r.Steps)
                c.Steps.Add(Mine(p, s.ScenarioId, s.Seconds, s.Options.Style.SizeScale, s.Options.Style.SpeedScale));
            return c;
        }

        static RoutineStep Mine(Profile p, string id, double seconds, double size, double speed)
        {
            RoutineStep s = new RoutineStep();
            s.ScenarioId = id; s.Seconds = Length(id, seconds); s.Options = Options(p, id, size, speed);
            return s;
        }

        static TrainingProgram Find(string id)
        {
            foreach (TrainingProgram t in programs) if (t.Id == id) return t;
            return null;
        }

        static TrainingProgram Recommended(GameId g)
        {
            foreach (TrainingProgram t in programs) if (t.Game == g) return t;
            return Find(g == GameId.Apex || g == GameId.Overwatch2 ? "tracking" : "basics");
        }

        /// <summary>
        /// A programme moves on by days played, not by the calendar: a day is done once all its drills were played on one
        /// date, and the next one starts the next time the player trains on another date. To start a programme, set
        /// Profile.ProgramId and Profile.ProgramStartedUtc. History times are converted with this PC's time zone.
        /// </summary>
        public static DailyPlan Today(Profile p, DateTime localNow)
        {
            DailyPlan d = new DailyPlan();
            DateTime today = localNow.Date;
            TrainingProgram prog = Find(p.ProgramId);
            d.Chosen = prog != null;
            d.Program = prog ?? Recommended(p.Game);

            // Runs by local date, oldest first
            SortedDictionary<DateTime, List<RunSummary>> days = new SortedDictionary<DateTime, List<RunSummary>>();
            foreach (RunSummary s in p.History)
            {
                DateTime at = DateTime.SpecifyKind(s.StartedUtc, DateTimeKind.Utc).ToLocalTime().Date;
                if (at > today) continue;
                List<RunSummary> l;
                if (!days.TryGetValue(at, out l)) days[at] = l = new List<RunSummary>();
                l.Add(s);
            }

            int day = 0;
            List<RunSummary> todays = new List<RunSummary>();
            foreach (KeyValuePair<DateTime, List<RunSummary>> k in days)
            {
                List<RunSummary> l = k.Value;
                if (d.Chosen) l = l.FindAll(delegate(RunSummary s) { return s.StartedUtc >= p.ProgramStartedUtc; });
                if (k.Key == today) { todays = l; continue; }
                if (d.Chosen && day < d.Program.Days.Count && DoneCount(p, d.Program.Days[day], l, null) == d.Program.Days[day].Steps.Count) day++;
            }
            d.ProgramFinished = day >= d.Program.Days.Count;
            day = Math.Min(day, d.Program.Days.Count - 1);
            d.DayNumber = day + 1;
            d.Day = d.Program.Days[day];
            d.StepsDone = DoneCount(p, d.Day, todays, d.Steps);
            d.Completed = d.StepsDone == d.Day.Steps.Count;
            if (d.Completed && d.DayNumber == d.Program.Days.Count) d.ProgramFinished = true;
            d.GoalReached = d.Day.Kind == GoalKind.Finish ? d.Completed : todays.Exists(delegate(RunSummary s) { return Reached(d.Day, s); });
            d.Warmup = d.Chosen && d.Program.Id == FirstBullet ? ForPlayer(p, firstBullet) : d.Chosen && d.Program.Game == GameId.Valorant ? ForPlayer(p, tactical) : WarmupFor(p);

            List<RunSummary> all;
            if (days.TryGetValue(today, out all)) foreach (RunSummary s in all) d.MinutesToday += Math.Max(0, s.Duration) / 60;
            DateTime back = days.ContainsKey(today) ? today : today.AddDays(-1);
            while (days.ContainsKey(back)) { d.StreakDays++; back = back.AddDays(-1); }
            return d;
        }

        /// <summary>Each run ticks off one step, so a drill that is planned twice has to be played twice.</summary>
        static int DoneCount(Profile p, ProgramDay day, List<RunSummary> runs, List<DailyStep> into)
        {
            bool[] used = new bool[runs.Count];
            int done = 0;
            foreach (RoutineStep s in day.Steps)
            {
                DailyStep t = new DailyStep();
                t.Step = Mine(p, s.ScenarioId, s.Seconds, 1, 1);
                for (int i = 0; i < runs.Count && !t.Done; i++)
                    if (!used[i] && runs[i].ScenarioId == s.ScenarioId && Whole(runs[i], s.Seconds)) used[i] = t.Done = true;
                if (t.Done) done++;
                if (into != null) into.Add(t);
            }
            return done;
        }

        static bool Whole(RunSummary r, double seconds)
        {
            ScenarioInfo i = Drills.Get(r.ScenarioId).Info;
            return i.Rounds > 0 ? Scenarios.Ended(i, r.Rounds, r.Won) : r.Duration >= 0.9 * seconds;
        }

        static bool Reached(ProgramDay d, RunSummary s)
        {
            if (s.ScenarioId != d.GoalScenarioId || !s.Ranked) return false;
            switch (d.Kind)
            {
                case GoalKind.Accuracy: return s.AccuracyPct >= d.GoalValue;
                case GoalKind.CleanFlicks: return s.CleanPct >= d.GoalValue;
                case GoalKind.OnTarget: return s.OnTargetPct >= d.GoalValue;
                case GoalKind.MaxOvershoot: return s.MedianTotalMs > 0 && s.OvershootPct <= d.GoalValue;
                case GoalKind.Won: return s.Won >= d.GoalValue;
                case GoalKind.MaxReaction: return s.MedianReactionMs > 0 && s.MedianReactionMs <= d.GoalValue;
                default: return false;
            }
        }
    }
}
