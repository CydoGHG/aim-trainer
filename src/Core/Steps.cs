// Walking drills: was the player standing at the first shot of a round, and how much too early or too late was it?
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    internal static class StepJudge
    {
        public static void Judge(RunRecord run, Drill d, RunAnalysis a)
        {
            StepSummary s = a.Steps = new StepSummary();
            WalkPath w = new WalkPath(run, d.Lane);
            bool peek = d.Fire > 0;
            List<double> slack = new List<double>(), early = new List<double>(), stop = new List<double>(), back = new List<double>();
            int c = 0, rounds = Math.Min(run.Rounds, run.Targets.Count), stops = 0, counter = 0;
            for (int n = 0; n < rounds; n++)
            {
                TargetTrack t = run.Targets[n];
                StepResult r = new StepResult();
                r.TargetId = t.Id; r.GoT = Math.Min(Scoring.Start(t), t.EndT); r.EndT = t.EndT; r.ToRight = Way(w, t, r.GoT, peek) > 0;
                r.End = t.Killed ? TryEnd.Hit : t.ShotT > 0 ? TryEnd.Shot : TryEnd.TooLate;
                while (c < run.Clicks.Count && (run.Clicks[c].TargetId < t.Id)) c++;
                for (; c < run.Clicks.Count && (run.Clicks[c].TargetId == t.Id || run.Clicks[c].TargetId < 0) && run.Clicks[c].T <= t.EndT; c++)
                {
                    ClickEvent k = run.Clicks[c];
                    if (k.TargetId < 0 || k.T < r.GoT) continue;
                    if (r.ShotT == 0) { r.ShotT = k.T; r.FirstHit = k.Hit; }
                    if (k.Hit && r.HitT == 0) r.HitT = k.T;
                    if (r.End == TryEnd.TooLate) r.End = TryEnd.Missed;
                }
                int from = Math.Max(0, WalkPath.Index(r.GoT)), end = Math.Min(w.Length - 1, WalkPath.Index(t.EndT));
                int still = from;
                while (still <= end && !w.Exact(still)) still++;
                if (still <= end) r.StillT = Math.Max(r.GoT, still * Walker.Step);
                if (still > from && still <= end && Stop(run, r, w.Speed(r.GoT) > 0)) { stops++; if (r.Counter) counter++; stop.Add(1000 * (r.StillT - r.BrakeT)); }
                if (r.ShotT > 0) Shot(w, r, s, slack, early);
                if (peek && t.Killed && r.HitT > 0) { r.BackMs = (float)(1000 * (t.EndT - r.HitT)); back.Add(r.BackMs); }
                s.Rounds.Add(r);
            }
            s.Stops = stops; s.Counter = counter;
            s.LateMs = Median(slack); s.EarlyMs = Median(early); s.StopMs = Median(stop); s.BackMs = Median(back);
        }

        static int Way(WalkPath w, TargetTrack t, double at, bool peek)
        {
            double v = peek ? w.X(at) : w.Speed(at);
            return v < 0 ? -1 : 1;
        }

        /// <summary>When the key was let go, and whether the opposite one helped before the player stood.</summary>
        static bool Stop(RunRecord run, StepResult r, bool right)
        {
            int go = right ? MoveKeys.Right : MoveKeys.Left, against = right ? MoveKeys.Left : MoveKeys.Right, held = 0;
            for (int i = 0; i < run.Keys.Count && run.Keys[i].T <= r.StillT; i++)
            {
                held = run.Keys[i].Keys;
                bool pushes = (held & go) != 0 && (held & against) == 0;
                if (pushes) { r.BrakeT = 0; r.Counter = false; continue; }
                if (r.BrakeT == 0) r.BrakeT = run.Keys[i].T;
                if ((held & against) != 0 && (held & go) == 0 && r.StillT - run.Keys[i].T >= 0.01) r.Counter = true;
            }
            return r.BrakeT > 0;
        }

        static void Shot(WalkPath w, StepResult r, StepSummary s, List<double> slack, List<double> early)
        {
            int at = Math.Min(w.Length - 1, WalkPath.Index(r.ShotT)), from = WalkPath.Index(r.GoT);
            r.Speed = (float)Math.Abs(w.Speed(r.ShotT));
            r.Moving = !w.Exact(at);
            s.Shots++;
            if (!r.Moving)
            {
                int k = at;
                while (k > from && w.Exact(k - 1)) k--;
                r.SlackMs = (float)(1000 * (r.ShotT - Math.Max(r.GoT, k * Walker.Step)));
                slack.Add(r.SlackMs);
                if (!r.FirstHit) s.Beside++;
                return;
            }
            r.Again = r.StillT > 0 && r.StillT < r.ShotT;
            if (r.Again) { s.Again++; return; }
            // Until the player really stood; without that, how long the opposite key would have taken
            int next = at;
            while (next < w.Length && next - at < 400 && !w.Exact(next)) next++;
            bool stood = next < w.Length && next - at < 400;
            r.SlackMs = -(float)(stood ? 1000 * (next * Walker.Step - r.ShotT) : 1000 * Walker.StopTime(r.Speed, w.Legacy));
            s.Early++;
            early.Add(-r.SlackMs);
        }

        static float Median(List<double> l)
        {
            if (l.Count == 0) return 0;
            l.Sort();
            return (float)((l[(l.Count - 1) / 2] + l[l.Count / 2]) / 2);
        }
    }
}
