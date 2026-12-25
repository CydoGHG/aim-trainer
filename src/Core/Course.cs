// The course of a run: the score at second 0, 1, 2 and so on, for racing against it. It is worked out from the saved run
// by playing it once more, so nothing extra is recorded and every old run has one.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    public static class Course
    {
        /// <summary>
        /// The last number is the final score, the others are the score at each full second before it. score = the run's own.
        /// Null when the run cannot be played again as it was: adaptive, or its drill has other rules today.
        /// </summary>
        public static int[] Of(RunRecord r, double score)
        {
            if (r == null || r.Adaptive || Drills.Get(r.ScenarioId) == null || !(r.Duration > 0) || r.Duration > 3600) return null;
            RunOptions o = new RunOptions();
            o.Style.SizeScale = r.SizeScale; o.Style.SpeedScale = r.SpeedScale;
            foreach (TargetTrack t in r.Targets) if (t.Kind != TargetState.Leave) { o.Style.Shape = t.Shape; break; }
            o.OpticId = r.OpticId; o.HoldFire = r.HoldFire;
            IScenarioRun run = Scenarios.Create(r.ScenarioId, r.Duration, r.Seed, r.Game, o);
            List<int> l = new List<int>();
            int s = 0, c = 0, z = 0, k = 0;
            // In a spray the saved shots are where the bullets went. Played again are the press and, if it came early, letting go.
            int magazine = run.Info.Magazine;
            double release = double.MaxValue;
            for (int second = 0; ; second++)
            {
                while (true)
                {
                    // One report can move, scope and click, in this order.
                    double ts = s < r.Samples.Count ? r.Samples[s].T : double.MaxValue, tz = z < r.Scope.Count ? r.Scope[z].T : double.MaxValue,
                        tc = c < r.Clicks.Count ? r.Clicks[c].T : double.MaxValue;
                    double tk = k < r.Keys.Count ? r.Keys[k].T : double.MaxValue, first = Math.Min(tk, Math.Min(ts, Math.Min(tz, tc)));
                    if (release <= second && release < first) { run.OnRelease(release); release = double.MaxValue; continue; }
                    if (first > second) break;
                    if (tk == first) { run.OnKeys(tk, r.Keys[k].Keys); k++; }
                    else if (ts <= tz && ts <= tc) { run.OnMouse(ts, r.Samples[s].Yaw, r.Samples[s].Pitch); s++; }
                    else if (tz <= tc) { run.OnScope(tz, r.Scope[z].On); z++; }
                    else
                    {
                        run.OnClick(tc, r.Clicks[c].Yaw, r.Clicks[c].Pitch);
                        c++;
                        if (magazine > 0) release = SkipSpray(r, magazine, ref c);
                    }
                }
                run.Advance(second);
                if (run.Finished || second >= r.Duration) break;
                l.Add(Whole(run.LiveScore));
            }
            run.Finish();
            if (!(Math.Abs(run.LiveScore - score) < 0.15)) return null;
            l.Add(Whole(score));
            return l.ToArray();
        }

        /// <summary>Goes past the other bullets of the spray that has just begun. Returns when the button was let go.</summary>
        static double SkipSpray(RunRecord r, int magazine, ref int c)
        {
            int id = r.Clicks[c - 1].TargetId, fired = 1;
            while (c < r.Clicks.Count && r.Clicks[c].TargetId == id) { c++; fired++; }
            if (fired < magazine) foreach (TargetTrack t in r.Targets) if (t.Id == id) return t.EndT;
            return double.MaxValue;
        }

        /// <summary>A steady way to a score of which only the end is known, such as one from a score code.</summary>
        public static int[] Steady(ScenarioInfo info, double score)
        {
            int n = Math.Max(1, (int)Math.Round(info.DefaultSeconds));
            int[] p = new int[n + 1];
            // The reaction test shows an average, which is there from the start.
            for (int i = 0; i <= n; i++) p[i] = Whole(info.ScoreRule == ScoreRule.Reaction ? score : score * i / n);
            return p;
        }

        /// <summary>The score of the other run at this second; after its end it stays.</summary>
        public static int At(int[] course, int second)
        {
            return course == null || course.Length == 0 ? 0 : course[Math.Max(0, Math.Min(course.Length - 1, second))];
        }

        static int Whole(double v) { return v > 0 ? (int)Math.Round(Math.Min(1e9, v)) : 0; }
    }
}
