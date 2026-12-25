// Turns a recorded run into numbers: every flick, tracking quality, and the scores. The sentences are in Findings.cs.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    /// <summary>Facts the findings need that have no place in RunAnalysis.</summary>
    internal sealed class RunExtras
    {
        public Drill Drill;             // null for an unknown scenario
        public int Early, Late;         // misses in front of / behind a moving target
        public int Shown, Expired;
    }

    public static class Analyzer
    {
        const double Ms = 0.001;
        const double SmoothMs = 7;          // agrees between 125 Hz and 8000 Hz mice, keeps hand movement (below ~20 Hz)
        const double RampMs = 10;           // a lone report is spread over the time it was collected in
        const int AcquireMs = 1000;         // at most this long to reach a new target to follow
        const int LagMin = -100, LagMax = 400;

        /// <summary>The aim path at every whole millisecond.</summary>
        internal sealed class Path
        {
            public int N;
            public double[] X, Y;           // yaw, pitch as recorded
            public double[] Sx, Sy;         // smoothed
        }

        public static RunAnalysis Analyze(RunRecord run)
        {
            RunAnalysis a = new RunAnalysis();
            RunExtras extra = new RunExtras();
            if (run == null) { FindingWriter.Write(a, extra); return a; }
            a.RunId = run.Id;
            a.ScenarioId = run.ScenarioId;
            Drill drill = extra.Drill = Drills.Get(run.ScenarioId);

            foreach (ClickEvent c in run.Clicks) { if (c.Late) continue; a.Shots++; if (c.Hit) a.Hits++; }
            a.Kills = a.Hits;
            a.AccuracyPct = a.Shots > 0 ? 100f * a.Hits / a.Shots : 0;

            // Which targets were for clicking and which for following
            List<TargetTrack> click = new List<TargetTrack>(), follow = new List<TargetTrack>();
            foreach (TargetTrack t in run.Targets)
            {
                if (t.Points.Count == 0 || t.Kind == TargetState.Waiting || t.Kind == TargetState.Leave) continue;
                bool f = drill != null && drill.Mixed ? t.Points.Count > 1
                    : drill != null ? drill.Info.IsTracking : t.Points.Count > 1 && a.Shots == 0;
                if (f) follow.Add(t); else click.Add(t);
            }
            bool needScope = drill != null && drill.Info.IsScoped;
            int hot = 0, steps = 0;
            double followSecs = 0;
            foreach (TargetTrack t in follow)
            {
                Judge(run, t, needScope, ref hot, ref steps);
                followSecs += Math.Max(0, t.EndT - t.SpawnT);
            }

            Path path = Resample(run);
            Misses(run, click, extra);
            if (path != null)
            {
                click.Sort(CompareEnd);
                bool single = drill != null && drill.Count == 1 && drill.Order == null;
                double lastKill = 0;
                int next = 0;
                foreach (TargetTrack t in click)
                {
                    if (t.Body) continue;       // Peeks looks at those
                    // With several targets up, only a kill shows which one the player went for.
                    if (!t.Killed && !single) continue;
                    // Before the signal there is nothing to move to, and the reaction test needs no movement.
                    if (drill != null && (drill.Spray != null || drill.Info.Walk > 0)) continue;     // see SprayJudge and StepJudge
                    if (drill != null && drill.Order != null && !t.Killed) continue;    // it went to another one on purpose
                    if (drill != null && (drill.AnyClick || Scoring.Early(t, t.EndT))) continue;
                    double start = Math.Max(Scoring.Start(t), t.Killed ? lastKill : 0);
                    FlickResult f = AnalyzeFlick(run, path, t, single ? null : click, start, ref next);
                    if (f != null) a.Flicks.Add(f);
                    if (t.Killed) lastKill = t.EndT;
                }
                if (follow.Count > 0) a.Tracking = AnalyzeTracking(path, follow);
            }
            if (follow.Count > 0)
            {
                if (a.Tracking == null) a.Tracking = new TrackingResult();
                a.Tracking.OnTargetPct = steps > 0 ? 100f * hot / steps : 0;
                if (click.Count == 0) a.AccuracyPct = a.Tracking.OnTargetPct;
            }

            Tally tally = drill != null && drill.Info.Rounds > 0 ? Count(run, drill, a.Peeks) : null;
            a.Score = tally != null ? tally.Score(a.Shots - a.Hits, false) : Scoring.Score(a.Kills, a.Shots - a.Hits, hot);
            double mid = drill != null ? drill.Mid : 55;
            bool isFollow = drill != null && drill.Info.IsTracking;
            double flickSkill = Scoring.FlickSkill(isFollow ? 55 : mid, a.Kills, a.Shots, run.Duration - followSecs);
            double followSkill = a.Tracking == null ? 0 : Scoring.TrackSkill(isFollow ? mid : 0.5, a.Tracking.OnTargetPct);
            double skill = follow.Count == 0 ? flickSkill : click.Count == 0 ? followSkill : (flickSkill + followSkill) / 2;
            if (tally != null) skill = tally.Rounds == 0 ? 0 : Scoring.TrackSkill(mid, 100 * a.Score / Scoring.MaxScore(drill, drill.Info.Lives > 0 ? drill.Info.Rounds : tally.Rounds));
            double level = run.EndDifficulty / Math.Pow(run.SizeScale, 1 / 0.6);
            if (drill != null && (drill.Moves || tally != null)) level *= run.SpeedScale;
            a.SkillScore = Scoring.AtDifficulty(skill, level);
            Totals(a);
            if (tally != null) a.Rounds = Result(tally, drill);
            if (drill != null && drill.Order != null) Sequences(run, drill, a);
            if (drill != null && drill.Spray != null) SprayJudge.Judge(run, drill, a);
            if (drill != null && drill.Info.Walk == 2) RoomJudge.Judge(run, a);
            else if (drill != null && drill.Info.Walk > 0) StepJudge.Judge(run, drill, a);
            if (drill != null && drill.AnyClick) a.MedianReactionMs = a.MedianTotalMs = a.Rounds.MedianMs;
            if (drill != null && drill.Flash) { a.Rounds.Heads = a.Rounds.Hit; Late(a); Flash.Judge(run, a); }
            else if (drill != null && drill.Figure) Peeks(run, path, a);
            if (drill != null && drill.Level) Placement(run, click, a);
            FindingWriter.Write(a, extra);
            return a;
        }

        /// <summary>Goes through the finished rounds again. A round that was cut off by leaving the run does not count.</summary>
        static Tally Count(RunRecord run, Drill drill, List<PeekResult> peeks)
        {
            Tally r = new Tally(drill);
            if (drill.Spray != null)
            {
                foreach (ClickEvent c in run.Clicks) if (c.Hit) r.Hit(0, false);
                r.Skip(Math.Min(run.Rounds, drill.Info.Rounds) - r.Rounds);
                return r;
            }
            HashSet<int> shot = new HashSet<int>();     // targets that a wrong or early click ended
            HashSet<int> fired = new HashSet<int>(), head = new HashSet<int>();
            Dictionary<int, double> end = new Dictionary<int, double>();
            foreach (TargetTrack t in run.Targets) end[t.Id] = t.EndT;
            foreach (ClickEvent c in run.Clicks)
            {
                double e;
                if (!c.Hit && end.TryGetValue(c.TargetId, out e) && e == c.T) shot.Add(c.TargetId);
                if (!c.Hit) { if (!c.Late) fired.Add(c.TargetId); } else if (c.Head) head.Add(c.TargetId);
            }
            int rounds = Math.Min(run.Rounds, drill.Info.Rounds);
            HashSet<int> lost = Tally.LostBefore(run, drill);
            foreach (TargetTrack t in run.Targets)
            {
                if (r.Rounds >= rounds) break;
                if (t.Kind == TargetState.Waiting || Tally.Open(run, drill, t)) continue;
                if (t.Killed) r.Hit(t.EndT - Scoring.Start(t), head.Contains(t.Id)); else r.Lost(t, shot.Contains(t.Id), fired.Contains(t.Id), lost.Contains(t.Id));
                if (!drill.Figure || t.Points.Count == 0) continue;
                PeekResult k = new PeekResult();
                k.TargetId = t.Id; k.End = r.End; k.FromLeft = t.Points[0].Yaw < (drill.Behind ? YawAt(run, t.VisibleT) : 0); k.Head = t.Killed && head.Contains(t.Id);
                k.HitMs = (float)(1000 * r.Last); k.LateMs = (float)(1000 * r.LastLate);
                peeks.Add(k);
            }
            return r;
        }

        static RoundsResult Result(Tally t, Drill d)
        {
            RoundsResult r = new RoundsResult();
            r.Played = t.Rounds; r.Hit = t.Hits; r.Won = t.Hits + t.Left;
            r.MedianMs = (float)(t.Median * 1000); r.BestMs = (float)(t.Best * 1000);
            r.AverageMs = (float)(t.Average * 1000); r.SpreadMs = (float)(t.Spread * 1000);
            r.FalseStarts = t.Early; r.WrongShots = t.Wrong; r.LeaveShown = d.Order != null ? 0 : t.Left + t.Wrong; r.TooLate = t.Late;
            if (d.Fight > 0) { r.Fights = t.Rounds / d.Fight; r.FightsWon = r.Fights - t.Shot; }
            r.OverBefore = t.Over;
            r.BestStreak = t.BestStreak; r.Missed = t.Missed; r.ShotFirst = t.Shot; r.Bodies = t.Bodies;
            return r;
        }

        /// <summary>The memory drill, sequence by sequence. One that was cut off by leaving the run does not count.</summary>
        static void Sequences(RunRecord run, Drill d, RunAnalysis a)
        {
            for (int i = 0, first = 0; i < d.Order.Length && first + d.Order[i] <= a.Rounds.Played; first += d.Order[i], i++)
            {
                SequenceResult q = new SequenceResult();
                q.First = first; q.Length = d.Order[i];
                while (q.Done < q.Length && run.Targets[first + q.Done].Killed) q.Done++;
                TargetTrack last = run.Targets[first + Math.Min(q.Done, q.Length - 1)];
                q.StartT = last.SpawnT; q.GoT = run.Targets[first].GoT; q.EndT = last.EndT;
                if (q.Done < q.Length)
                {
                    bool fired = false;
                    foreach (ClickEvent c in run.Clicks)
                    {
                        if (c.TargetId != last.Id) continue;
                        fired = true;
                        for (int k = q.Done + 1; k < q.Length && c.T == last.EndT; k++)
                        {
                            TargetTrack o = run.Targets[first + k];
                            if (Hit.Contains(o.Shape, o.Points[0].Yaw, o.Points[0].Pitch, o.RadiusDeg, c.Yaw, c.Pitch)) q.Instead = k;
                        }
                    }
                    q.End = Tally.EndOf(d, last, q.Instead >= 0, fired, false);
                }
                a.Sequences.Add(q);
            }
        }

        const int MinReactions = 5, MinSide = 4;

        static void Late(RunAnalysis a)
        {
            List<double> late = new List<double>();
            foreach (PeekResult k in a.Peeks) if (k.LateMs > 0) late.Add(k.LateMs);
            if (late.Count > 0) a.Rounds.LateMs = (float)Median(late);
        }

        static void Peeks(RunRecord run, Path path, RunAnalysis a)
        {
            Dictionary<int, TargetTrack> byId = new Dictionary<int, TargetTrack>();
            foreach (TargetTrack t in run.Targets) byId[t.Id] = t;
            Late(a);
            List<double> reaction = new List<double>(), left = new List<double>(), right = new List<double>();
            foreach (PeekResult k in a.Peeks)
            {
                if (k.End == TryEnd.TooSoon || k.End == TryEnd.FightOver || k.End == TryEnd.LeftAlone || k.End == TryEnd.WrongShot) continue;
                if (k.Head) a.Rounds.Heads++;
                if (k.End == TryEnd.Hit) (k.FromLeft ? left : right).Add(k.HitMs);
                k.ReactionMs = (float)Answer(run, path, byId[k.TargetId]);
                if (k.ReactionMs > 0) reaction.Add(k.ReactionMs);
            }
            if (reaction.Count >= MinReactions) { a.Rounds.ReactionCount = reaction.Count; a.Rounds.ReactionMs = (float)Median(reaction); }
            a.MedianReactionMs = a.Rounds.ReactionMs;
            a.MedianTotalMs = a.Rounds.MedianMs;
            if (left.Count < MinSide || right.Count < MinSide) return;
            // Clear = the averages are further apart than chance puts them about once in a hundred runs, and it matters.
            double va, vb, ma = Mean(left, out va), mb = Mean(right, out vb);
            double l = Median(left), r = Median(right);
            if (Math.Abs(l - r) < 60 || Math.Abs(ma - mb) < 3 * Math.Sqrt(va / left.Count + vb / right.Count) || (l > r) != (ma > mb)) return;
            a.Rounds.LeftMs = (float)l; a.Rounds.RightMs = (float)r;
        }

        static double YawAt(RunRecord run, double t)
        {
            double yaw = 0;
            foreach (AimSample s in run.Samples) { if (s.T > t) break; yaw = s.Yaw; }
            return yaw;
        }

        static double Mean(List<double> v, out double variance)
        {
            double m = 0;
            variance = 0;
            foreach (double x in v) m += x / v.Count;
            foreach (double x in v) variance += (x - m) * (x - m) / (v.Count - 1);
            return m;
        }

        /// <summary>
        /// Milliseconds from the first visible part to the first movement or click that can be an answer to it, 0 if there is
        /// none. A movement that was already under way, or that began sooner than anybody can react, is no answer: only what
        /// starts after it has died down counts. The direction does not matter: moving along with the enemy is an answer too.
        /// </summary>
        static double Answer(RunRecord run, Path p, TargetTrack t)
        {
            const double Move = 8;          // degrees per second; a resting hand drifts slower
            const int Lasts = 15;
            int soonest = (int)(Scoring.TooSoon / Ms);
            double seen = Scoring.Start(t), click = 0;
            foreach (ClickEvent c in run.Clicks)
                if (c.TargetId == t.Id && c.T >= seen + Scoring.TooSoon && c.T <= t.EndT) { click = (c.T - seen) / Ms; break; }
            if (p == null) return click;
            int i0 = (int)Math.Round(seen / Ms), i1 = Math.Min(p.N - 2, (int)Math.Floor(t.EndT / Ms));
            int stop = click > 0 ? Math.Min(i1, i0 + (int)click) : i1;
            bool busy = false;              // still in a movement that is no answer
            double high = 0, dip = 0;
            int low = i0;
            for (int i = Math.Max(1, i0); i <= stop; i++)
            {
                double v = AimSpeed(p, i);
                if (busy)
                {
                    if (v <= Move) { busy = false; continue; }
                    // Two movements can run into each other: then the second begins at the dip between them.
                    if (v > high && dip == 0) { high = v; continue; }
                    if (dip == 0 || v < dip) { dip = v; low = i; continue; }
                    if (dip >= 0.6 * high || v <= 1.6 * dip) continue;
                }
                else
                {
                    if (v <= Move) continue;
                    bool real = true;
                    for (int k = 1; k < Lasts && real; k++) real = i + k < p.N - 1 && AimSpeed(p, i + k) > Move;
                    if (!real) continue;
                    low = i;
                    for (int k = 0; k < 40 && low > i0 && AimSpeed(p, low) > 2 && AimSpeed(p, low - 1) < AimSpeed(p, low); k++) low--;
                }
                if (low - i0 >= soonest) return low - i0;
                busy = true; high = v; dip = 0;
            }
            return busy ? 0 : click;
        }

        /// <summary>Degrees per second at a whole millisecond.</summary>
        static double AimSpeed(Path p, int i)
        {
            double x = (p.Sx[i + 1] - p.Sx[i - 1]) * Geo.Cos(p.Sy[i]), y = p.Sy[i + 1] - p.Sy[i - 1];
            return Math.Sqrt(x * x + y * y) / (2 * Ms);
        }

        /// <summary>Where the aim was at the moment each target appeared.</summary>
        static void Placement(RunRecord run, List<TargetTrack> click, RunAnalysis a)
        {
            List<double> dist = new List<double>(), height = new List<double>(), up = new List<double>();
            List<TargetTrack> order = new List<TargetTrack>(click);
            order.Sort(delegate(TargetTrack x, TargetTrack y) { int c = x.VisibleT.CompareTo(y.VisibleT); return c != 0 ? c : x.Id.CompareTo(y.Id); });
            int j = -1;
            foreach (TargetTrack t in order)
            {
                double at = Scoring.Start(t);
                if (at > t.EndT) continue;      // never came out
                while (j + 1 < run.Samples.Count && run.Samples[j + 1].T <= at) j++;
                if (j < 0) continue;
                float x, y;
                t.PositionAt(at, out x, out y);
                AimSample s = run.Samples[j];
                dist.Add(Geo.Dist(s.Yaw, s.Pitch, x, y));
                up.Add(s.Pitch - y);
                height.Add(Math.Abs(s.Pitch - y));
            }
            a.PlacementCount = dist.Count;
            a.PlacementDeg = (float)Median(dist); a.PlacementHeightDeg = (float)Median(height); a.PlacementUpDeg = (float)Median(up);
        }

        /// <summary>In tracking scenarios AccuracyPct is the time on target.</summary>
        public static RunSummary Summarize(RunRecord run, RunAnalysis a)
        {
            RunSummary s = new RunSummary();
            s.RunId = run.Id; s.ScenarioId = run.ScenarioId; s.Mode = run.Mode; s.StartedUtc = run.StartedUtc;
            s.Duration = run.Duration; s.Cm360 = run.Cm360; s.OpticId = run.OpticId; s.EndDifficulty = run.EndDifficulty;
            s.Ranked = Scenarios.IsRanked(run); s.Rules = run.Rules;
            s.Score = a.Score; s.SkillScore = a.SkillScore; s.AccuracyPct = a.AccuracyPct;
            s.OvershootPct = a.OvershootPct; s.UndershootPct = a.UndershootPct;
            s.CleanPct = a.CleanPct; s.OffAxisPct = a.OffAxisPct;
            s.MedianReactionMs = a.MedianReactionMs; s.MedianTotalMs = a.MedianTotalMs; s.MedianPeakSpeed = a.MedianPeakSpeed;
            if (a.Rounds != null)
            {
                s.Heads = a.Rounds.Heads; s.ShotFirst = a.Rounds.ShotFirst;
                s.Rounds = a.Rounds.Played; s.Won = a.Rounds.Won; s.FalseStarts = a.Rounds.FalseStarts; s.WrongShots = a.Rounds.WrongShots;
                s.MedianMs = a.Rounds.MedianMs; s.BestMs = a.Rounds.BestMs; s.AverageMs = a.Rounds.AverageMs; s.SpreadMs = a.Rounds.SpreadMs;
            }
            s.PlacementDeg = a.PlacementDeg; s.PlacementHeightDeg = a.PlacementHeightDeg; s.PlacementUpDeg = a.PlacementUpDeg;
            s.PlacementCount = a.PlacementCount;
            if (a.Spray != null) { s.FirstShots = a.Spray.FirstShots; s.FirstHits = a.Spray.FirstHits; }
            if (a.Steps != null) { s.StepShots = a.Steps.Shots; s.StillShots = a.Steps.Standing; }
            if (a.Rooms != null) { s.Corners = a.Rooms.Corners; s.LeftOpen = a.Rooms.LeftOpen; s.WideCorners = a.Rooms.Wide; }
            if (a.Flash != null) { s.Flashes = a.Flash.Flashes; s.Dodged = a.Flash.Dodged; s.BlindMs = a.Flash.BlindMs; s.AwayMs = a.Flash.AwayMs; s.BackMs = a.Flash.BackMs; }
            if (a.Tracking != null)
            {
                s.OnTargetPct = a.Tracking.OnTargetPct; s.LagMs = a.Tracking.LagMs; s.ShakeDegS = a.Tracking.ShakeDegS;
            }
            return s;
        }

        static int CompareEnd(TargetTrack a, TargetTrack b)
        {
            int c = a.EndT.CompareTo(b.EndT);
            return c != 0 ? c : a.Id.CompareTo(b.Id);
        }

        /// <summary>The same 4 ms judging as in the live run.</summary>
        internal static void Judge(RunRecord run, TargetTrack t, bool needScope, ref int hot, ref int steps, TrackingWindows windows = null)
        {
            List<AimSample> s = run.Samples;
            int j = -1, k = -1;
            foreach (TargetPoint p in t.Points)
            {
                if (p.T >= t.EndT) break;
                while (j + 1 < s.Count && s[j + 1].T <= p.T) j++;
                while (k + 1 < run.Scope.Count && run.Scope[k + 1].T <= p.T) k++;
                steps++;
                if (s.Count == 0 || (needScope && (k < 0 || !run.Scope[k].On)))
                {
                    if (windows != null) windows.Add(p.T, false, -1);
                    continue;
                }
                AimSample aim = s[Math.Max(0, j)];
                bool on = Hit.Contains(t.Shape, p.Yaw, p.Pitch, t.RadiusDeg, aim.Yaw, aim.Pitch);
                if (on) hot++;
                if (windows != null) windows.Add(p.T, on, Geo.Dist(p.Yaw, p.Pitch, aim.Yaw, aim.Pitch));
            }
        }

        static void Misses(RunRecord run, List<TargetTrack> click, RunExtras extra)
        {
            Dictionary<int, TargetTrack> byId = new Dictionary<int, TargetTrack>();
            foreach (TargetTrack t in click)
            {
                byId[t.Id] = t;
                extra.Shown++;
                if (!t.Killed && t.EndT < run.Duration - 1e-6) extra.Expired++;
            }
            if (extra.Drill != null && (extra.Drill.Mixed || extra.Drill.OneShot || extra.Drill.Figure || extra.Drill.Order != null || extra.Drill.Spray != null || extra.Drill.Info.Walk > 0)) extra.Expired = 0;       // there a target only leaves because the part is over
            foreach (ClickEvent c in run.Clicks)
            {
                TargetTrack t;
                if (c.Hit || c.Late || !byId.TryGetValue(c.TargetId, out t) || t.Points.Count < 2) continue;
                if (c.T < t.VisibleT || Hit.Covered(run.Occluders, c.Yaw, c.Pitch)) continue;     // shot at the wall
                float x, y, x2, y2;
                t.PositionAt(c.T, out x, out y);
                t.PositionAt(c.T - 0.02, out x2, out y2);
                if (Geo.Dist(c.Yaw, c.Pitch, x, y) > 4 * t.RadiusDeg) continue;     // not a matter of timing
                double side = Wrap(c.Yaw - x) * Geo.Cos(y) * (x - x2) * Geo.Cos(y) + (c.Pitch - y) * (y - y2);
                if (side > 0) extra.Early++; else if (side < 0) extra.Late++;
            }
        }

        static double Wrap(double deg) { return deg - 360 * Math.Round(deg / 360); }

        // ---- path ----

        internal static Path Resample(RunRecord run)
        {
            List<AimSample> s = run.Samples;
            double dur = Math.Min(3600, run.Duration);
            if (s.Count < 2 || !(dur >= 0.05)) return null;
            Path p = new Path();
            p.N = (int)Math.Ceiling(dur / Ms) + 1;
            p.X = new double[p.N]; p.Y = new double[p.N];
            double ramp = RampMs * Ms;
            if (run.PollingHz >= 10 && run.PollingHz < 125) ramp = 1.25 / run.PollingHz;
            int j = 0;
            for (int i = 0; i < p.N; i++)
            {
                double t = i * Ms;
                while (j + 1 < s.Count && s[j + 1].T <= t) j++;
                AimSample a = s[j];
                p.X[i] = a.Yaw; p.Y[i] = a.Pitch;
                if (j + 1 >= s.Count || t <= a.T) continue;
                // A mouse at rest sends nothing, so stay still until shortly before the next report.
                AimSample b = s[j + 1];
                double from = Math.Max(a.T, b.T - ramp);
                if (t <= from || b.T <= from) continue;
                double f = (t - from) / (b.T - from);
                p.X[i] += (b.Yaw - a.Yaw) * f;
                p.Y[i] += (b.Pitch - a.Pitch) * f;
            }
            p.Sx = Gauss(p.X, SmoothMs); p.Sy = Gauss(p.Y, SmoothMs);
            return p;
        }

        /// <summary>Zero-phase Gaussian low-pass; the ends are held.</summary>
        static double[] Gauss(double[] v, double sigma)
        {
            int half = (int)Math.Ceiling(3 * sigma), n = v.Length;
            double[] k = new double[half + 1];
            double sum = 0;
            for (int i = 0; i <= half; i++) { k[i] = Math.Exp(-0.5 * i * i / (sigma * sigma)); sum += i == 0 ? k[i] : 2 * k[i]; }
            for (int i = 0; i <= half; i++) k[i] /= sum;
            double[] r = new double[n];
            for (int i = 0; i < n; i++)
            {
                double x = v[i] * k[0];
                for (int d = 1; d <= half; d++) x += k[d] * (v[Math.Max(0, i - d)] + v[Math.Min(n - 1, i + d)]);
                r[i] = x;
            }
            return r;
        }

        /// <summary>A target's position at n whole milliseconds from i0 on.</summary>
        static void TargetPath(TargetTrack t, int i0, int n, double[] x, double[] y)
        {
            List<TargetPoint> p = t.Points;
            int k = 0;
            for (int i = 0; i < n; i++)
            {
                double at = (i0 + i) * Ms;
                while (k + 2 < p.Count && p[k + 1].T <= at) k++;
                TargetPoint a = p[k], b = p[Math.Min(k + 1, p.Count - 1)];
                double f = b.T > a.T ? Math.Max(0, Math.Min(1, (at - a.T) / (b.T - a.T))) : 0;
                x[i] = a.Yaw + (b.Yaw - a.Yaw) * f;
                y[i] = a.Pitch + (b.Pitch - a.Pitch) * f;
            }
        }

        // ---- one flick ----

        /// <summary>Null when there is nothing to judge. others: all targets, if several are up at once.</summary>
        static FlickResult AnalyzeFlick(RunRecord run, Path p, TargetTrack t, List<TargetTrack> others, double start, ref int click)
        {
            int i0 = Math.Max(0, (int)Math.Round(start / Ms)), i1 = Math.Min(p.N - 1, (int)Math.Floor(t.EndT / Ms));

            // Clicks belong to the flick they fall into. The list is in time order, and so are the flicks.
            while (click < run.Clicks.Count && run.Clicks[click].T <= start) click++;
            int misses = 0;
            double clickError = 0;
            bool elsewhere = false;
            while (click < run.Clicks.Count && run.Clicks[click].T <= t.EndT)
            {
                ClickEvent c = run.Clicks[click++];
                if (!c.Hit)
                {
                    misses++;
                    if (!elsewhere) elsewhere = WentFor(others, t, c.T, c.Yaw, c.Pitch);
                    continue;
                }
                float cx, cy;
                t.PositionAt(c.T, out cx, out cy);
                clickError = Geo.Dist(c.Yaw, c.Pitch, cx, cy);
            }
            int n = i1 - i0 + 1;
            if (n < 20 || elsewhere) return null;

            double[] tx = new double[n], ty = new double[n];
            TargetPath(t, i0, n, tx, ty);
            double wrap = 360 * Math.Round((p.X[i0] - tx[0]) / 360);    // the aim is unwrapped, the target is not
            for (int i = 0; i < n; i++) tx[i] += wrap;
            double r = t.RadiusDeg, cos = Geo.Cos(ty[0]);
            if (On(run, t, tx[0], ty[0], p.X[i0], p.Y[i0])) return null;     // already on it, nothing to aim

            // Aim speed
            double[] vx = new double[n], vy = new double[n], speed = new double[n];
            for (int i = 0; i < n; i++)
            {
                int k = i0 + i, a = Math.Max(0, k - 1), b = Math.Min(p.N - 1, k + 1);
                vx[i] = (p.Sx[b] - p.Sx[a]) * cos / ((b - a) * Ms);
                vy[i] = (p.Sy[b] - p.Sy[a]) / ((b - a) * Ms);
                speed[i] = Math.Sqrt(vx[i] * vx[i] + vy[i] * vy[i]);
            }
            int from = AfterLeftover(speed), top = from;
            if (from == 0 && speed[0] > 8 && !t.Killed) return null;        // the old movement ran out and no new one came
            // The main movement is the first one that gets anywhere, not the fastest: after stopping halfway, the second
            // half can be just as fast. A twitch before it does not count.
            double wx = (tx[from] - p.X[i0 + from]) * cos, wy = ty[from] - p.Y[i0 + from], w2 = wx * wx + wy * wy;
            for (int i = from; i < n; i++)
            {
                if (speed[i] > speed[top]) { top = i; continue; }
                if (speed[top] < 8 || speed[i] >= 0.12 * speed[top]) continue;
                double gx = (p.X[i0 + i] - p.X[i0 + from]) * cos, gy = p.Y[i0 + i] - p.Y[i0 + from];
                if (gx * wx + gy * wy >= 0.15 * w2) break;
                bool more = false;
                for (int k = i; k < n && !more; k++) more = speed[k] >= 8 && speed[k] > 0.3 * speed[top];
                if (!more) break;
                top = i;
            }
            double peak = speed[top];
            if (peak < 8) return null;

            // From where the aim was to where the target is during the movement
            double sx = (tx[top] - p.X[i0 + from]) * cos, sy = ty[top] - p.Y[i0 + from];
            double way = Math.Sqrt(sx * sx + sy * sy);
            if (way < 1e-6) return null;
            double ux = sx / way, uy = sy / way;

            // Reaction
            double go = Math.Max(8, 0.05 * peak);
            int move = -1, run15 = 0;
            for (int i = from; i <= top && move < 0; i++)
            {
                run15 = speed[i] > go ? run15 + 1 : 0;
                if (run15 >= 15) move = i - 14;
            }
            if (move < 0) move = Math.Max(from, top - run15 + 1);
            // By then a small movement is already well under way, so go back to where it began.
            double still = Math.Max(2, 0.02 * peak);
            for (int i = 0; i < 40 && move > from && speed[move] > still && speed[move - 1] < speed[move]; i++) move--;

            // End of the main movement, seen from the target when that moves
            double[] rel = speed;
            double[] along = new double[n];
            if (t.Points.Count > 1) rel = new double[n];
            for (int i = 0; i < n; i++)
            {
                int a = Math.Max(0, i - 1), b = Math.Min(n - 1, i + 1);
                double gx = vx[i] - (tx[b] - tx[a]) * cos / ((b - a) * Ms), gy = vy[i] - (ty[b] - ty[a]) / ((b - a) * Ms);
                along[i] = gx * ux + gy * uy;
                if (rel != speed) rel[i] = Math.Sqrt(gx * gx + gy * gy);
            }
            int end = n - 1;
            bool ended = false;
            for (int i = top + 1; i < n; i++)
            {
                if (along[i] <= 0) { end = i; ended = true; break; }
                if (rel[i] >= 0.12 * peak) continue;
                bool low = true;
                for (int d = 1; d <= 10 && i + d < n && low; d++) low = rel[i] <= rel[i + d];
                if (low) { end = i; ended = true; break; }
            }
            if (!t.Killed && end + 150 > n) return null;        // gone before the movement was over
            if (WentFor(others, t, start + end * Ms, p.X[i0 + end], p.Y[i0 + end])) return null;

            double ex = (p.X[i0 + end] - tx[end]) * cos, ey = p.Y[i0 + end] - ty[end];
            FlickResult f = new FlickResult();
            f.TargetId = t.Id;
            f.StartT = start;
            f.MoveStartT = start + move * Ms;
            f.PrimaryEndT = start + end * Ms;
            f.EndT = t.EndT;
            f.StartYaw = (float)p.X[i0]; f.StartPitch = (float)p.Y[i0];
            f.TargetYaw = (float)tx[end]; f.TargetPitch = (float)ty[end]; f.TargetRadius = (float)r;
            f.DistanceDeg = (float)Geo.Dist(p.X[i0], p.Y[i0], tx[end], ty[end]);
            double dir = Math.Atan2(uy, ux) / Geo.Rad;
            if (dir < 0) dir += 360;
            f.DirectionDeg = (float)dir;
            double al = ex * ux + ey * uy, ac = -ex * uy + ey * ux;
            f.AlongErrorDeg = (float)al;
            f.AcrossErrorDeg = (float)ac;
            // A hit on the way is a hit, wherever the hand would have stopped.
            if ((t.Killed && !ended) || Hit.Contains(t.Shape, tx[end], ty[end], r, p.X[i0 + end], p.Y[i0 + end])) f.Class = FlickClass.Clean;
            else if (al > Hit.EdgeDeg(t.Shape, tx[end], ty[end], r, dir)) f.Class = FlickClass.Overshoot;
            else if (al < -Hit.EdgeDeg(t.Shape, tx[end], ty[end], r, dir + 180)) f.Class = FlickClass.Undershoot;
            else f.Class = FlickClass.OffAxis;
            f.ReactionMs = move;
            f.PrimaryMs = Math.Max(0, end - move);
            f.TotalMs = (float)((t.EndT - start) / Ms);
            f.PeakSpeedDegS = (float)peak;
            f.Misses = misses;
            f.Killed = t.Killed;
            f.ClickErrorDeg = (float)clickError;

            // Corrections: later bumps in speed that stand out from the dip before and after them
            double floor = Math.Max(6, 0.03 * peak), dip = rel[end], high = 0;
            for (int i = end + 1; i < n; i++)
            {
                double v = rel[i];
                if (high == 0)
                {
                    dip = Math.Min(dip, v);
                    if (v > floor && v > 1.6 * dip) high = v;
                }
                else if (v > high) high = v;
                else if (v < 0.6 * high) { f.Corrections++; high = 0; dip = v; }
            }
            if (high > 0) f.Corrections++;

            // Time on the target before the shot, and distance travelled
            int enter = n;
            while (enter > 0 && On(run, t, tx[enter - 1], ty[enter - 1], p.X[i0 + enter - 1], p.Y[i0 + enter - 1])) enter--;
            f.HesitationMs = t.Killed ? n - enter : 0;
            f.CorrectionMs = Math.Max(0, enter - end);
            double len = 0;
            for (int i = i0 + 1; i <= i1; i++)
            {
                double dx = (p.Sx[i] - p.Sx[i - 1]) * cos, dy = p.Sy[i] - p.Sy[i - 1];
                len += Math.Sqrt(dx * dx + dy * dy);
            }
            double lx = (p.X[i1] - p.X[i0]) * cos, ly = p.Y[i1] - p.Y[i0];
            f.PathEfficiency = len > 0 ? (float)Math.Min(1, Math.Sqrt(lx * lx + ly * ly) / len) : 0;
            return f;
        }

        /// <summary>Shot on the way, the hand still has to stop: that movement belongs to the last target.</summary>
        static int AfterLeftover(double[] speed)
        {
            if (speed[0] <= 8) return 0;
            double high = speed[0];
            int dip = 0;
            for (int i = 1; i < speed.Length; i++)
            {
                if (speed[i] > high && dip == 0) { high = speed[i]; continue; }
                if (dip == 0 || speed[i] < speed[dip]) { dip = i; continue; }
                if (speed[dip] < 0.6 * high && speed[i] > 8 && speed[i] > 1.6 * speed[dip]) return dip;
            }
            return 0;       // one movement right through to the next target
        }

        /// <summary>Is the aim beside another target that is up, and nearer to it than to this one?</summary>
        static bool WentFor(List<TargetTrack> others, TargetTrack t, double at, double yaw, double pitch)
        {
            if (others == null) return false;
            float x, y;
            t.PositionAt(at, out x, out y);
            double own = Geo.Dist(yaw, pitch, x, y) / t.RadiusDeg;
            foreach (TargetTrack o in others)
            {
                if (o == t || Scoring.Start(o) > at || o.EndT <= at) continue;
                o.PositionAt(at, out x, out y);
                double d = Geo.Dist(yaw, pitch, x, y) / o.RadiusDeg;
                if (d < 2.5 && d < own) return true;
            }
            return false;
        }

        static bool On(RunRecord run, TargetTrack t, double yaw, double pitch, double aimYaw, double aimPitch)
        {
            return Hit.Contains(t.Shape, yaw, pitch, t.RadiusDeg, aimYaw, aimPitch) && !Hit.Covered(run.Occluders, aimYaw, aimPitch);
        }

        static void Totals(RunAnalysis a)
        {
            List<double> reaction = new List<double>(), total = new List<double>(), peak = new List<double>();
            int over = 0, under = 0, off = 0, clean = 0;
            double along = 0, corr = 0;
            foreach (FlickResult f in a.Flicks)
            {
                if (f.Class == FlickClass.Overshoot) over++;
                else if (f.Class == FlickClass.Undershoot) under++;
                else if (f.Class == FlickClass.OffAxis) off++;
                else clean++;
                along += f.AlongErrorDeg;
                corr += f.Corrections;
                reaction.Add(f.ReactionMs);
                peak.Add(f.PeakSpeedDegS);
                if (f.Killed) total.Add(f.TotalMs);
            }
            int n = a.Flicks.Count;
            if (n == 0) return;
            a.OvershootPct = 100f * over / n; a.UndershootPct = 100f * under / n;
            a.OffAxisPct = 100f * off / n; a.CleanPct = 100f * clean / n;
            a.MeanAlongErrorDeg = (float)(along / n);
            a.MeanCorrections = (float)(corr / n);
            a.MedianReactionMs = (float)Median(reaction);
            a.MedianTotalMs = (float)Median(total);
            a.MedianPeakSpeed = (float)Median(peak);
        }

        /// <summary>0 for an empty list. Sorts the list.</summary>
        internal static double Median(List<double> v)
        {
            if (v.Count == 0) return 0;
            v.Sort();
            int m = v.Count / 2;
            return v.Count % 2 == 1 ? v[m] : (v[m - 1] + v[m]) / 2;
        }

        // ---- tracking ----

        sealed class Part
        {
            public int N, From, To;                 // useful range
            public double[] Ex, Ey;                 // aim minus target
            public double[] Ax, Ay, Gx, Gy;         // speeds of aim and target
            public List<int> Turns = new List<int>();
            public List<double> TurnX = new List<double>(), TurnY = new List<double>();
        }

        static TrackingResult AnalyzeTracking(Path p, List<TargetTrack> follow)
        {
            TrackingResult res = new TrackingResult();
            List<Part> parts = new List<Part>();
            foreach (TargetTrack t in follow)
            {
                Part q = MakePart(p, t);
                if (q != null) parts.Add(q);
            }

            // Error and ahead/behind
            double err = 0, lead = 0;
            int nErr = 0, nLead = 0;
            foreach (Part q in parts)
                for (int i = q.From; i < q.To; i++)
                {
                    err += Math.Sqrt(q.Ex[i] * q.Ex[i] + q.Ey[i] * q.Ey[i]);
                    nErr++;
                    double g = Math.Sqrt(q.Gx[i] * q.Gx[i] + q.Gy[i] * q.Gy[i]);
                    if (g < 2) continue;
                    lead += (q.Ex[i] * q.Gx[i] + q.Ey[i] * q.Gy[i]) / g;
                    nLead++;
                }
            if (nErr > 0) res.MeanErrorDeg = (float)(err / nErr);
            if (nLead > 0) res.LeadBiasDeg = (float)(lead / nLead);

            double lag;
            bool lagOk = FindLag(parts, out lag);
            res.LagMs = lagOk ? (float)lag : 0;
            res.ShakeDegS = (float)Shake(parts, (int)Math.Round(lagOk ? lag : 0));

            List<double> turn = new List<double>();
            foreach (Part q in parts)
                for (int k = 0; k < q.Turns.Count; k++)
                {
                    int at = q.Turns[k];
                    if (at < q.From || at >= q.To) continue;
                    int stop = Math.Min(q.To, at + 600);
                    if (k + 1 < q.Turns.Count) stop = Math.Min(stop, q.Turns[k + 1]);
                    // Only when the aim was going the old way: otherwise there is nothing to react to.
                    if (q.Ax[at] * q.TurnX[k] + q.Ay[at] * q.TurnY[k] >= 0) continue;
                    for (int i = at; i < stop; i++)
                        if (q.Ax[i] * q.TurnX[k] + q.Ay[i] * q.TurnY[k] > 0) { turn.Add(i - at); break; }
                }
            res.TurnReactionMs = turn.Count >= 4 ? (float)Median(turn) : 0;     // 0 = no sudden turns to measure
            return res;
        }

        static Part MakePart(Path p, TargetTrack t)
        {
            int i0 = Math.Max(0, (int)Math.Ceiling(t.SpawnT / Ms)), i1 = Math.Min(p.N - 1, (int)Math.Floor(t.EndT / Ms));
            int n = i1 - i0 + 1;
            List<TargetPoint> pts = t.Points;
            if (n < 1200 || pts.Count < 2) return null;
            Part q = new Part();
            q.N = n;
            q.Ex = new double[n]; q.Ey = new double[n];
            q.Ax = new double[n]; q.Ay = new double[n]; q.Gx = new double[n]; q.Gy = new double[n];
            double[] tx = new double[n], ty = new double[n];
            TargetPath(t, i0, n, tx, ty);
            double wrap = 360 * Math.Round((p.X[i0] - tx[0]) / 360);
            double[] sx = Gauss(tx, SmoothMs), sy = Gauss(ty, SmoothMs);
            int acquired = -1;
            for (int i = 0; i < n; i++)
            {
                double cos = Geo.Cos(ty[i]);
                q.Ex[i] = (p.X[i0 + i] - wrap - tx[i]) * cos;
                q.Ey[i] = p.Y[i0 + i] - ty[i];
                if (acquired < 0 && i < AcquireMs && Hit.Contains(t.Shape, tx[i], ty[i], t.RadiusDeg, p.X[i0 + i], p.Y[i0 + i]))
                    acquired = i;
                int a = Math.Max(0, i - 1), b = Math.Min(n - 1, i + 1);
                double dt = (b - a) * Ms;
                q.Gx[i] = (sx[b] - sx[a]) * cos / dt;
                q.Gy[i] = (sy[b] - sy[a]) / dt;
                q.Ax[i] = (p.Sx[i0 + b] - p.Sx[i0 + a]) * cos / dt;
                q.Ay[i] = (p.Sy[i0 + b] - p.Sy[i0 + a]) / dt;
            }
            q.From = Math.Max(30, acquired < 0 ? AcquireMs : acquired);
            q.To = n - 30;

            // Sudden turns: the target's direction flips from one step to the next
            for (int i = 1; i + 1 < pts.Count && pts[i].T < t.EndT; i++)
            {
                double d1 = pts[i].T - pts[i - 1].T, d2 = pts[i + 1].T - pts[i].T;
                if (d1 <= 0 || d2 <= 0) continue;
                double ax = (pts[i].Yaw - pts[i - 1].Yaw) / d1, ay = (pts[i].Pitch - pts[i - 1].Pitch) / d1;
                double bx = (pts[i + 1].Yaw - pts[i].Yaw) / d2, by = (pts[i + 1].Pitch - pts[i].Pitch) / d2;
                double la = Math.Sqrt(ax * ax + ay * ay), lb = Math.Sqrt(bx * bx + by * by);
                if (la < 2 || lb < 2 || ax * bx + ay * by >= 0) continue;
                q.Turns.Add((int)Math.Round((pts[i].T - i0 * Ms) / Ms));
                q.TurnX.Add(bx / lb); q.TurnY.Add(by / lb);
            }
            return q;
        }

        /// <summary>The shift where aim speed and target speed match best. False when they never match well.</summary>
        static bool FindLag(List<Part> parts, out double lag)
        {
            const int stride = 4;
            double[] score = new double[LagMax - LagMin + 1];
            double aa = 0;
            int best = 0, used = 0;
            for (int s = 0; s < score.Length; s++)
            {
                int shift = LagMin + s;
                double ag = 0, gg = 0;
                foreach (Part q in parts)
                {
                    int a = Math.Max(q.From, LagMax), b = q.To + LagMin;    // same stretch for every shift
                    for (int i = a; i < b; i += stride)
                    {
                        double gx = q.Gx[i - shift], gy = q.Gy[i - shift];
                        ag += q.Ax[i] * gx + q.Ay[i] * gy;
                        gg += gx * gx + gy * gy;
                        if (s == 0) { aa += q.Ax[i] * q.Ax[i] + q.Ay[i] * q.Ay[i]; used += stride; }
                    }
                }
                score[s] = gg > 0 ? ag / Math.Sqrt(gg) : 0;
                if (score[s] > score[best]) best = s;
            }
            lag = LagMin + best;
            if (used < 2000 || aa <= 0 || score[best] / Math.Sqrt(aa) < 0.35) return false;
            if (best == 0 || best == score.Length - 1) return false;        // no real peak in the range
            double l = score[best - 1], m = score[best], h = score[best + 1], den = l - 2 * m + h;
            if (den < 0) lag += 0.5 * (l - h) / den;
            return true;
        }

        /// <summary>Speed of the unsteady part of the aim (about 4 to 20 Hz), away from sudden turns.</summary>
        static double Shake(List<Part> parts, int lag)
        {
            double sum = 0;
            int count = 0;
            foreach (Part q in parts)
            {
                double[] rx = new double[q.N], ry = new double[q.N];
                for (int i = 0; i < q.N; i++)
                {
                    int j = Math.Max(0, Math.Min(q.N - 1, i - lag));
                    rx[i] = q.Ax[i] - q.Gx[j];
                    ry[i] = q.Ay[i] - q.Gy[j];
                }
                double[] bx = Gauss(rx, 50), by = Gauss(ry, 50);
                int turn = 0;
                for (int i = q.From + 200; i < q.To - 100; i++)     // leave out the jump onto the target
                {
                    while (turn < q.Turns.Count && q.Turns[turn] + lag + 200 < i) turn++;
                    if (turn < q.Turns.Count && i > q.Turns[turn] + Math.Min(0, lag) - 100) continue;
                    double x = rx[i] - bx[i], y = ry[i] - by[i];
                    sum += x * x + y * y;
                    count++;
                }
            }
            return count >= 500 ? Math.Sqrt(sum / count) : 0;
        }
    }
}
