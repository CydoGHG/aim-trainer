// Looks at a player's recent runs: strongest and weakest skill, what to play next, and whether past advice helped.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    public class CoachReport
    {
        /// <summary>0..100, only the skills with data.</summary>
        public Dictionary<Skill, double> SkillScores = new Dictionary<Skill, double>();
        public bool HasEnoughData;
        /// <summary>Only meaningful when HasEnoughData.</summary>
        public Skill Weakest;
        public string Headline;
        public string Why;
        public string NextScenarioId;
        public List<Finding> TopFindings = new List<Finding>();
        /// <summary>Change of the last runs against the ones before, same drills compared, in percent.</summary>
        public double RecentTrendPct;
    }

    public class Suggestion
    {
        public string ScenarioId;
        public string Title;
        public string Why;
        public RunOptions Options;
        /// <summary>Null when it is general training rather than the answer to a mistake.</summary>
        public string FindingId;
    }

    public static class Coach
    {
        const double Fade = 0.85;       // each older run counts this much of the next newer one
        const int MinSkills = 3;        // before one of them is called the weakest

        // ---- the big picture ----

        public static CoachReport Report(Profile p)
        {
            CoachReport r = new CoachReport();
            List<RunSummary> runs = Recent(p);
            Dictionary<Skill, double> weight = new Dictionary<Skill, double>();
            foreach (RunSummary s in runs)      // newest first
            {
                Skill k = Scenarios.Get(s.ScenarioId).Skill;
                double seen;
                double w = weight.TryGetValue(k, out seen) ? seen : 1;
                double old, sum;
                if (!r.SkillScores.TryGetValue(k, out old)) old = 0;
                sum = old + w * s.SkillScore;
                r.SkillScores[k] = sum;
                weight[k] = w * Fade;
            }
            foreach (Skill k in new List<Skill>(r.SkillScores.Keys))
                r.SkillScores[k] = Math.Round(r.SkillScores[k] * (1 - Fade) / (1 - weight[k]), 1);     // geometric series

            r.HasEnoughData = r.SkillScores.Count >= MinSkills;
            r.RecentTrendPct = Trend(runs);
            Findings(runs, r.TopFindings, p != null && p.ProgramId == Training.FirstBullet);
            if (!r.HasEnoughData)
            {
                r.NextScenarioId = Scenarios.BalancedOrder[0];
                foreach (string id in Scenarios.BalancedOrder)
                    if (!Played(runs, id)) { r.NextScenarioId = id; break; }
                r.Headline = "Play the balanced test first";
                r.Why = "It takes about three minutes and shows where you are strong and where you lose the most.";
                return r;
            }

            double low = double.MaxValue, high = double.MinValue;
            Skill bestSkill = Skill.Flicking;
            foreach (KeyValuePair<Skill, double> k in r.SkillScores)
            {
                if (k.Value < low) { low = k.Value; r.Weakest = k.Key; }
                if (k.Value > high) { high = k.Value; bestSkill = k.Key; }
            }
            Finding first = p.ProgramId != Training.FirstBullet ? null : r.TopFindings.Find(IsFirstShot);
            if (first != null)
            {
                r.Headline = "Work on your first shot";
                r.Why = first.Detail + " " + Reason(first.TrainScenarioId);
                r.NextScenarioId = first.TrainScenarioId;
                return r;
            }
            r.NextScenarioId = Weakest(runs, r.Weakest);
            if (high - low < 5)
            {
                r.Headline = "Well balanced";
                r.Why = FindingWriter.F("All your skills are within {0:0} points of each other. {1} is the lowest by a little.",
                    Math.Max(1, high - low), Name(r.Weakest));
            }
            else
            {
                r.Headline = "Work on " + Name(r.Weakest).ToLowerInvariant();
                r.Why = FindingWriter.F("{0} is at {1:0} of 100, your best skill, {2}, is at {3:0}.",
                    Name(r.Weakest), low, Name(bestSkill).ToLowerInvariant(), high);
            }
            foreach (Finding f in r.TopFindings)
                if (Scenarios.Get(f.TrainScenarioId).Skill == r.Weakest) { r.Why += " " + f.Detail; break; }
            return r;
        }

        internal static string Name(Skill k)
        {
            switch (k)
            {
                case Skill.Flicking: return "Flicking";
                case Skill.Micro: return "Micro adjusting";
                case Skill.Switching: return "Target switching";
                case Skill.Tracking: return "Tracking";
                case Skill.Speed: return "Speed";
                case Skill.Timing: return "Click timing";
                case Skill.Reaction: return "Reaction";
                default: return "Scoped aim";
            }
        }

        /// <summary>Newest first, only normal drills. Warm-ups and sensitivity tests say nothing about skill.</summary>
        static List<RunSummary> Recent(Profile p)
        {
            List<RunSummary> l = new List<RunSummary>();
            if (p == null || p.History == null) return l;
            foreach (RunSummary s in p.History)
            {
                if (s == null || s.Mode == "sens" || s.Mode == "refine") continue;
                ScenarioInfo i = Scenarios.Get(s.ScenarioId);
                if (i != null && (i.Rounds > 0 ? !Scenarios.Ended(i, s.Rounds, s.Won) : s.Duration < 15)) continue;      // broken off
                if (i != null && !i.IsWarmup && !Drills.IsTest(s.ScenarioId)) l.Add(s);
            }
            l.Sort(delegate(RunSummary a, RunSummary b) { return b.StartedUtc.CompareTo(a.StartedUtc); });
            return l;
        }

        static bool Played(List<RunSummary> runs, string id)
        {
            foreach (RunSummary s in runs) if (s.ScenarioId == id) return true;
            return false;
        }

        /// <summary>The drill of a skill with the lowest recent score.</summary>
        static string Weakest(List<RunSummary> runs, Skill k)
        {
            Dictionary<string, double> sum = new Dictionary<string, double>(), n = new Dictionary<string, double>();
            foreach (RunSummary s in runs)
            {
                if (Scenarios.Get(s.ScenarioId).Skill != k) continue;
                double c, v;
                n.TryGetValue(s.ScenarioId, out c); sum.TryGetValue(s.ScenarioId, out v);
                if (c >= 5) continue;
                n[s.ScenarioId] = c + 1; sum[s.ScenarioId] = v + s.SkillScore;
            }
            string best = null;
            foreach (string id in n.Keys)
                if (best == null || sum[id] / n[id] < sum[best] / n[best]) best = id;
            return best;
        }

        static double Trend(List<RunSummary> runs)
        {
            Dictionary<string, List<double>> by = new Dictionary<string, List<double>>();
            foreach (RunSummary s in runs)
            {
                List<double> l;
                if (!by.TryGetValue(s.ScenarioId, out l)) by[s.ScenarioId] = l = new List<double>();
                if (l.Count < 10) l.Add(s.SkillScore);
            }
            double now = 0, before = 0;
            foreach (List<double> l in by.Values)
            {
                if (l.Count < 4) continue;
                int half = l.Count / 2;
                for (int i = 0; i < half; i++) { now += l[i]; before += l[half + i]; }
            }
            return before > 0 ? Math.Round(100 * (now / before - 1), 1) : 0;
        }

        /// <summary>One drill's recent averages.</summary>
        sealed class Clicks { public double W, Flicks, Over, Under, Off, Acc, React, Placed, Height; }

        /// <summary>The same problems as after a run, but from the average of the last runs, for the drill where it is worst.</summary>
        static void Findings(List<RunSummary> runs, List<Finding> to, bool firstShots)
        {
            double lag = 0, shake = 0, on = 0, tw = 0, lw = 0, sw = 0, w = 1;
            Dictionary<string, Clicks> by = new Dictionary<string, Clicks>();
            for (int i = 0; i < runs.Count && i < 30; i++, w *= Fade)
            {
                RunSummary s = runs[i];
                if (Scenarios.Get(s.ScenarioId).IsTracking)
                {
                    on += w * s.OnTargetPct; tw += w;
                    if (s.LagMs != 0) { lag += w * s.LagMs; lw += w; }
                    if (s.ShakeDegS > 0) { shake += w * s.ShakeDegS; sw += w; }
                    continue;
                }
                if (s.MedianTotalMs <= 0) continue;
                Clicks c;
                if (!by.TryGetValue(s.ScenarioId, out c)) by[s.ScenarioId] = c = new Clicks();
                c.W += w; c.Flicks += s.Rounds > 0 ? s.Rounds : s.Duration * 1000 / s.MedianTotalMs;
                if (s.PlacementCount > 0) { c.Placed += w; c.Height += w * s.PlacementHeightDeg; }
                c.Over += w * s.OvershootPct; c.Under += w * s.UndershootPct; c.Off += w * s.OffAxisPct;
                c.Acc += w * s.AccuracyPct; c.React += w * s.MedianReactionMs;
            }
            foreach (KeyValuePair<string, Clicks> k in by)
            {
                Clicks c = k.Value;
                if (c.Flicks < 40) continue;
                Drill d = Drills.Get(k.Key);
                string there = " in " + d.Info.Name + " lately.";
                if (c.Placed > 0 && c.Height / c.Placed > FindingWriter.BadHeight)
                    Put(to, "crosshair_height", (c.Height / c.Placed - 0.4) / 4, "Crosshair not at head height",
                        "Your crosshair is about {0:0.0} degrees off in height when a target appears" + there, c.Height / c.Placed, k.Key);
                if (d.Info.Skill != Skill.Timing && !d.Waits)
                {
                    Rate(to, "overshoot", c.Over / c.W, "Overshooting", "You fly past {0:0} % of targets" + there, k.Key);
                    Rate(to, "undershoot", c.Under / c.W, "Stopping short", "You stop short of {0:0} % of targets" + there, k.Key);
                    Rate(to, "off_axis", c.Off / c.W, "Missing sideways", "You land beside {0:0} % of targets" + there, k.Key);
                    if (d.Count == 1 && c.React / c.W > FindingWriter.SlowMs)
                        Put(to, "slow_reaction", (c.React / c.W - FindingWriter.NormalMs) / 250, d.AnyClick ? "Slow reaction" : "Slow start",
                            (d.AnyClick ? "You need about {0:0} ms, monitor and mouse included, to answer the signal" : "Your hand needs about {0:0} ms to start moving") + there, c.React / c.W, k.Key);
                }
                if (c.Acc / c.W < 78)
                    Put(to, "low_accuracy", (90 - c.Acc / c.W) / 50, "Too many missed shots", "Only {0:0} % of your shots hit" + there, c.Acc / c.W, k.Key);
            }
            if (lw > 0 && lag / lw > 90)
                Put(to, "tracking_lag", lag / lw / 350, "You follow late", "Your aim follows moving targets about {0:0} ms late.", lag / lw, null);
            if (sw > 0 && shake / sw > 9)
                Put(to, "shaky_tracking", (shake / sw - 4) / 20, "Shaky tracking", "Your aim trembles at about {0:0} degrees per second.", shake / sw, null);
            if (tw > 0 && on / tw < 45)
                Put(to, "low_tracking", (65 - on / tw) / 60, "Losing the target", "You stay on moving targets only {0:0} % of the time.", on / tw, null);
            to.Sort(delegate(Finding a, Finding b)
            {
                int c = b.Severity.CompareTo(a.Severity);
                return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
            });
            for (int i = 0; i < to.Count; i++)      // each problem once, from its worst drill
                for (int j = to.Count - 1; j > i; j--) if (to[j].Id == to[i].Id) to.RemoveAt(j);
            if (firstShots) FirstShotsFirst(to);
            if (to.Count > 3) to.RemoveRange(3, to.Count - 3);
        }

        /// <summary>The reasons why a shot that comes in time still misses.</summary>
        static bool IsFirstShot(Finding f)
        {
            switch (f.Id)
            {
                case "overshoot": case "undershoot": case "off_axis": case "crosshair_height": case "low_accuracy": case "peek_missed": case "flash_head": return true;
                default: return false;
            }
        }

        /// <summary>Moves them to the front; the order stays as it was otherwise.</summary>
        static void FirstShotsFirst(List<Finding> l)
        {
            List<Finding> rest = l.FindAll(delegate(Finding f) { return !IsFirstShot(f); });
            l.RemoveAll(delegate(Finding f) { return !IsFirstShot(f); });
            l.AddRange(rest);
        }

        static void Rate(List<Finding> to, string id, double pct, string title, string text, string played)
        {
            if (pct >= 20) Put(to, id, pct * 0.013, title, text, pct, played);
        }

        static void Put(List<Finding> to, string id, double severity, string title, string text, double value, string played)
        {
            to.Add(FindingWriter.Make(id, severity, title, FindingWriter.F(text, value), Remedies.First(id, played), false));
        }

        // ---- after a round ----

        /// <summary>
        /// One to three drills for what went wrong in this round. The run itself may or may not be in the history yet.
        /// </summary>
        public static List<Suggestion> AfterRound(Profile p, RunAnalysis a)
        {
            List<Suggestion> res = new List<Suggestion>();
            List<Finding> found = new List<Finding>(a.Findings);
            if (p != null && p.ProgramId == Training.FirstBullet) FirstShotsFirst(found);
            foreach (Finding f in found)
            {
                if (res.Count == 3) return res;
                if (f.IsStrength || f.Severity <= 0) continue;
                string[] drills = Remedies.For(f.Id, a.ScenarioId);
                string skipped = null;
                foreach (string id in drills)
                {
                    int runs;
                    string numbers;
                    if (NotHelping(p, f.Id, id, out runs, out numbers))
                    {
                        if (skipped == null)
                            skipped = FindingWriter.F("{0} has not helped over your last {1} runs ({2}), so try this instead. ",
                                Scenarios.Get(id).Name, runs, numbers);
                        continue;
                    }
                    if (Has(res, id)) continue;
                    // A new drill after a failed one starts easier and finds the right level by itself.
                    res.Add(Make(p, id, (skipped ?? "") + f.Detail + " " + Reason(id), f.Id, skipped != null));
                    break;
                }
            }
            if (res.Count > 0) return res;

            // Nothing went wrong: build on it.
            ScenarioInfo played = Scenarios.Get(a.ScenarioId);
            string harder = played == null ? null : played.Id == "range_easy" ? "range_medium" : played.Id == "range_medium" ? "range_hard" : null;
            if (a.SkillScore >= 50 && harder != null)
                res.Add(Make(p, harder, "No clear mistake in that round, so take the next step.", null, false));
            else if (a.SkillScore >= 50 && played != null && played.CanAdapt && !played.IsWarmup)
            {
                Suggestion s = Make(p, played.Id, "No clear mistake in that round. Let the drill get harder with you.", null, true);
                s.Title += ", adaptive";
                s.Options.StartDifficulty = 1.2;
                res.Add(s);
            }
            CoachReport r = Report(p);
            if (!Has(res, r.NextScenarioId))
                res.Add(Make(p, r.NextScenarioId, r.HasEnoughData ? r.Why
                    : "You have not played this one yet, and it completes the picture of your aim.", null, false));
            return res;
        }

        static bool Has(List<Suggestion> l, string id)
        {
            foreach (Suggestion s in l) if (s.ScenarioId == id) return true;
            return false;
        }

        static string Reason(string id) { return "This drill trains it: " + Scenarios.Get(id).Blurb; }

        static Suggestion Make(Profile p, string id, string why, string finding, bool adaptive)
        {
            Suggestion s = new Suggestion();
            s.ScenarioId = id;
            s.Title = Scenarios.Get(id).Name;
            s.Why = why;
            s.FindingId = finding;
            s.Options = Training.Options(p, id, 1, 1);
            s.Options.Adaptive = adaptive && Scenarios.Get(id).CanAdapt;
            if (s.Options.Adaptive) s.Options.StartDifficulty = 0.7;
            return s;
        }

        /// <summary>
        /// True when the drill was played at least 5 times after a first run and the number behind the finding is not at least
        /// a tenth better in the last three of the recent runs than in the first three. Only runs at the drill's own settings are compared.
        /// </summary>
        static bool NotHelping(Profile p, string finding, string drill, out int count, out string numbers)
        {
            count = 0;
            numbers = null;
            List<RunSummary> l = new List<RunSummary>();
            foreach (RunSummary s in Recent(p)) if (s.ScenarioId == drill && s.Ranked && l.Count < 9) l.Add(s);
            if (l.Count < 6) return false;
            double now = 0, before = 0;
            bool less = true;
            string unit = "";
            for (int i = 0; i < 3; i++)
            {
                now += Measure(l[i], finding, out less, out unit) / 3;
                before += Measure(l[l.Count - 1 - i], finding, out less, out unit) / 3;
            }
            count = l.Count;
            numbers = FindingWriter.F(unit == " degrees" ? "{0:0.0}{2} before, {1:0.0}{2} now" : "{0:0}{2} before, {1:0}{2} now", before, now, unit);
            if (before <= 0) return false;
            return less ? now > 0.9 * before : now < 1.1 * before && now < 90;
        }

        static double Measure(RunSummary s, string finding, out bool lessIsBetter, out string unit)
        {
            lessIsBetter = true;
            unit = " %";
            switch (finding)
            {
                case "overshoot": return s.OvershootPct;
                case "undershoot": return s.UndershootPct;
                case "off_axis": return s.OffAxisPct;
                case "slow_reaction": unit = " ms"; return s.MedianReactionMs;
                case "uneven_reaction": unit = " ms"; return s.SpreadMs;
                case "false_start": unit = " false starts"; return s.FalseStarts;
                case "flash_late": unit = " ms blind"; return s.BlindMs;
                case "flash_back": case "flash_far": unit = " ms"; return s.BackMs;
                case "peek_missed": case "peek_late": case "flash_head": unit = " lost peeks"; return Math.Max(0, s.Rounds - s.Won);
                case "step_early": case "step_again": unit = " shots while moving"; return Math.Max(0, s.StepShots - s.StillShots);
                case "room_open": unit = " corners left open"; return s.LeftOpen;
                case "room_wide": unit = " times two corners"; return s.WideCorners;
                case "room_moving": case "room_beside": case "room_late": unit = " lost rooms"; return Math.Max(0, s.Rounds - s.Won);
                case "step_late": case "step_slide": case "step_beside": case "step_stay": case "step_out": unit = " lost rounds"; return Math.Max(0, s.Rounds - s.Won);
                case "spray_start": case "spray_high": case "spray_low": case "spray_side": case "spray_uneven": case "spray_short": unit = " lost bullets"; return Math.Max(0, s.Rounds - s.Won);
                case "order_lost": unit = " lost targets"; return Math.Max(0, s.Rounds - s.Won);
                case "order_slow": unit = " ms"; return s.MedianReactionMs;
                case "slow_turn": unit = " ms"; return s.MedianMs;
                case "wrong_target": unit = " wrong shots"; return s.WrongShots;
                case "crosshair_height": unit = " degrees"; return s.PlacementHeightDeg;
                case "tracking_lag": unit = " ms"; return s.LagMs;
                case "shaky_tracking": unit = " deg/s"; return s.ShakeDegS;
                case "low_tracking": lessIsBetter = false; return s.OnTargetPct;
                case "low_accuracy": lessIsBetter = false; return s.AccuracyPct;
                default: lessIsBetter = false; unit = " points"; return s.SkillScore;
            }
        }
    }
}
