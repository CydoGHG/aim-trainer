// What the screens ask about the player's data, and saving without holding up a frame.
using System;
using System.Collections.Generic;
using AimTrainer.Core;
using AimTrainer.Online;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    /// <summary>A finished run after analysis.</summary>
    public sealed class PlayedRun
    {
        public RunRecord Record;
        public RunAnalysis Analysis;
        public RunSummary Summary;
        /// <summary>Best ranked score before this run, or null.</summary>
        public RunSummary BestBefore;
        /// <summary>The score at each second, for races. Null when the run is not ranked.</summary>
        public int[] Course;
        /// <summary>A try of the daily challenge: the best one before it, or null.</summary>
        public RunSummary BestTryBefore;
        public List<Suggestion> Next = new List<Suggestion>();
    }

    public sealed partial class App
    {
        /// <summary>Fixed in pictures and tests.</summary>
        public DateTime? FixedNow;
        public DateTime UtcNow { get { return FixedNow ?? DateTime.UtcNow; } }
        public DateTime LocalNow { get { return UtcNow.ToLocalTime(); } }

        public string LastOptic;

        /// <summary>The same words as the headings in the drill list.</summary>
        public static string SkillName(Skill k) { return Coach.Name(k); }

        /// <summary>
        /// Saves a copy on the worker thread, so the disk never holds up a frame and later changes cannot get mixed in.
        /// </summary>
        public void SaveProfile() { SaveProfile(P); }

        void SaveProfile(Profile p)
        {
            Profile copy = Copy(p);
            Work.Post(delegate { Data.SaveProfile(copy); return null; },
                delegate(object r, Exception e) { if (e != null) Tell("Your profile could not be saved: " + e.Message); });
        }

        static Profile Copy(Profile p)
        {
            Profile c = new Profile();
            c.Id = p.Id; c.Name = p.Name; c.CreatedUtc = p.CreatedUtc;
            c.Game = p.Game; c.Dpi = p.Dpi; c.Sens = p.Sens;
            c.SettingsConfirmed = p.SettingsConfirmed; c.BalancedTestDone = p.BalancedTestDone;
            c.History = new List<RunSummary>(p.History);
            c.SensPoints = new List<SensPoint>(p.SensPoints);
            c.Style = CopyStyle(p.Style, p.Style.Name);
            c.StylePresets = new List<TargetStyle>();
            foreach (TargetStyle s in p.StylePresets) c.StylePresets.Add(CopyStyle(s, s.Name));
            c.ScopeSens = new Dictionary<string, double>(p.ScopeSens);
            c.ProgramId = p.ProgramId; c.ProgramStartedUtc = p.ProgramStartedUtc;
            foreach (OwnDrill o in p.OwnDrills) { OwnDrill d = new OwnDrill(); d.Id = o.Id; d.Name = o.Name; c.OwnDrills.Add(d); }
            return c;
        }

        public static TargetStyle CopyStyle(TargetStyle s, string name)
        {
            TargetStyle c = new TargetStyle();
            c.Name = name; c.Shape = s.Shape; c.SizeScale = s.SizeScale; c.SpeedScale = s.SpeedScale;
            c.Color = s.Color; c.HotColor = s.HotColor; c.Outline = s.Outline; c.OutlineColor = s.OutlineColor;
            return c;
        }

        /// <summary>Best ranked run of a drill, or null. Own drills are never ranked, there it is the best full run.</summary>
        public RunSummary Best(string scenarioId)
        {
            RunSummary b = null;
            if (P == null) return null;
            if (OwnDrills.Is(scenarioId)) return OwnDrills.Best(P, scenarioId);
            foreach (RunSummary s in P.History)
                if (s.ScenarioId == scenarioId && s.Ranked && (b == null || s.Score > b.Score)) b = s;
            return b;
        }

        /// <summary>Goes on where the last adaptive run of this drill ended.</summary>
        public double StartDifficulty(string scenarioId)
        {
            for (int i = P.History.Count - 1; i >= 0; i--)
            {
                RunSummary s = P.History[i];
                if (s.ScenarioId == scenarioId && !s.Ranked && Math.Abs(s.EndDifficulty - 1) > 1e-6) return Math.Max(0.5, Math.Min(3, s.EndDifficulty * 0.9));
            }
            return 1;
        }

        public string StyleText(TargetStyle s)
        {
            string t = s.Shape.ToString();
            if (s.SizeScale != 1) t += ", size " + Num.F(s.SizeScale * 100, 0) + "%";
            if (s.SpeedScale != 1) t += ", speed " + Num.F(s.SpeedScale * 100, 0) + "%";
            return t;
        }

        /// <summary>Picks a programme; day 1 starts now unless it is the current one.</summary>
        public void Choose(TrainingProgram t)
        {
            if (P.ProgramId == t.Id) return;
            P.ProgramId = t.Id;
            P.ProgramStartedUtc = UtcNow;
            SaveProfile();
        }

        /// <summary>
        /// Analyses and saves a run in the background, then adds it to the profile. onReady runs on the main thread; its
        /// argument has no Analysis if something went wrong.
        /// </summary>
        public void Submit(RunRecord r, Action<PlayedRun> onReady)
        {
            Profile owner = P, snapshot = Copy(P);
            PlayedRun res = new PlayedRun();
            res.Record = r;
            res.BestBefore = Best(r.ScenarioId);
            bool counts = r.Duration >= 5;
            string saveError = null;
            Work.Post(delegate
            {
                RunAnalysis a = Analyzer.Analyze(r);
                RunSummary s = Analyzer.Summarize(r, a);
                List<Suggestion> next = Coach.AfterRound(snapshot, a);
                s.Day = DailyLog.DayOf(r, s.Ranked);
                if (s.Day > 0) res.BestTryBefore = new DailyLog(snapshot, r.StartedUtc).Best;
                if (s.Ranked) res.Course = Course.Of(r, s.Score);
                if (counts)
                {
                    try { Data.SaveRun(r); }
                    catch (Exception e) { saveError = e.Message; }   // the result is still worth showing
                }
                res.Analysis = a; res.Summary = s; res.Next = next;
                return null;
            }, delegate(object o, Exception e)
            {
                if (e != null)
                {
                    Program.Log(this, e);
                    Tell("This run could not be analysed: " + e.Message);
                }
                else
                {
                    if (saveError != null) Tell("This run could not be saved: " + saveError);
                    if (counts)
                    {
                        owner.History.Add(res.Summary);
                        if (r.Mode == "sens" || r.Mode == "refine") owner.SensPoints.Add(SensFinder.ScoreRound(r, res.Analysis));
                        SaveProfile(owner);
                        SendOnline(owner, res);
                    }
                }
                onReady(res);
            });
        }
    }
}
