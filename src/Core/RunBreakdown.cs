// Detailed review is calculated only when opened. Nothing here changes the run, its ranking or the file format.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    internal sealed class TrackingWindows
    {
        internal sealed class Window
        {
            public int Samples, Hot, Measured;
            public double ErrorSum;
            public double Accuracy { get { return Samples > 0 ? 100.0 * Hot / Samples : -1; } }
            public double Error { get { return Measured > 0 ? ErrorSum / Measured : -1; } }
        }
        public readonly Window[] Parts;
        public readonly double Width;

        public TrackingWindows(RunRecord run, bool scoped)
        {
            Parts = new Window[Math.Max(1, Math.Min(20, (int)Math.Ceiling(run.Duration)))];
            Width = Math.Max(0.001, run.Duration / Parts.Length);
            for (int i = 0; i < Parts.Length; i++) Parts[i] = new Window();
            int hot = 0, steps = 0;
            foreach (TargetTrack t in run.Targets)
                if (t.Kind != TargetState.Leave && t.Kind != TargetState.Waiting)
                    Analyzer.Judge(run, t, scoped, ref hot, ref steps, this);
        }

        public void Add(double time, bool on, double error)
        {
            Window w = Parts[Math.Max(0, Math.Min(Parts.Length - 1, (int)(time / Width)))];
            w.Samples++;
            if (on) w.Hot++;
            if (error >= 0) { w.Measured++; w.ErrorSum += error; }
        }
    }

    internal sealed class RunBreakdown
    {
        internal sealed class Attempt
        {
            public int Ordinal, TargetId, Replay = -1;
            public TryEnd End;
            public double Start, Stop;
            // Measured times only. Absence of a shot, movement or hit is different from zero latency.
            public double? FirstMs, HitMs, ReactionMs;
            public bool Left, HasSide, Moving;
            public int Shots, Hits;
            public bool FirstHit;
            public FlashResult Flash;
            public StepResult Step;
            public bool Won { get { return End == TryEnd.Hit || End == TryEnd.LeftAlone; } }
            public double SpanMs { get { return 1000 * Math.Max(0, Stop - Start); } }
        }

        internal sealed class Impact
        {
            public ClickEvent Click;
            public Attempt Attempt;
            public int Number;
            public double X, Y, Error, DelayMs;
            public bool Body;
            public TargetShape Shape;
            public bool Miss { get { return !Click.Hit && !Click.Late; } }
        }

        public readonly List<Attempt> Attempts = new List<Attempt>();
        public readonly List<Impact> Impacts = new List<Impact>();
        public readonly TrackingWindows Tracking;
        public readonly bool HasBodies;
        public readonly int Unmapped;
        readonly Dictionary<int, Attempt> byId = new Dictionary<int, Attempt>();

        Attempt Add(int id, int replay, TryEnd end, double start, double stop)
        {
            Attempt at = new Attempt { Ordinal = Attempts.Count + 1, TargetId = id, Replay = replay, End = end, Start = start, Stop = stop };
            Attempts.Add(at);
            byId[id] = at;
            return at;
        }

        public RunBreakdown(RunRecord r, RunAnalysis a)
        {
            ScenarioInfo info = Scenarios.Get(r.ScenarioId);
            if (info != null && info.IsTracking)
            {
                Tracking = new TrackingWindows(r, info.IsScoped);
                return;
            }
            Dictionary<int, TargetTrack> targets = new Dictionary<int, TargetTrack>();
            foreach (TargetTrack t in r.Targets) targets[t.Id] = t;
            if (a.Peeks.Count > 0)
            {
                for (int i = 0; i < a.Peeks.Count; i++)
                {
                    PeekResult p = a.Peeks[i];
                    TargetTrack t;
                    if (!targets.TryGetValue(p.TargetId, out t)) continue;
                    Attempt at = Add(p.TargetId, i, p.End, Scoring.Start(t), t.EndT);
                    at.Left = p.FromLeft; at.HasSide = true;
                    if (p.ReactionMs > 0) at.ReactionMs = p.ReactionMs;
                    if (p.HitMs > 0 && p.End == TryEnd.Hit) at.HitMs = p.HitMs;
                    if (i < a.Flashes.Count) at.Flash = a.Flashes[i];
                }
            }
            else if (a.Steps != null)
            {
                foreach (StepResult q in a.Steps.Rounds)
                {
                    Attempt at = Add(q.TargetId, Attempts.Count, q.End, q.GoT, q.EndT);
                    at.Step = q; at.Left = !q.ToRight; at.HasSide = true; at.Moving = q.Moving;
                    if (q.HitT > 0) at.HitMs = 1000 * (q.HitT - q.GoT);
                }
            }
            else if (a.Rooms != null)
            {
                foreach (RoomResult q in a.Rooms.Rooms)
                {
                    Attempt at = Add(q.TargetId, Attempts.Count, q.End, q.ViewT > 0 ? q.ViewT : q.StartT, q.EndT);
                    at.Moving = q.Moving;
                }
            }
            else if (a.Spray != null)
            {
                foreach (SprayResult q in a.Spray.Sprays)
                    Add(q.TargetId, Attempts.Count, q.Hits > 0 ? TryEnd.Hit : TryEnd.Missed, q.StartT, q.EndT);
            }
            else if (a.Sequences.Count > 0)
            {
                foreach (SequenceResult q in a.Sequences)
                {
                    Attempt at = Add(r.Targets[q.First].Id, Attempts.Count, q.End, q.GoT, q.EndT);
                    for (int i = 0; i < q.Length && q.First + i < r.Targets.Count; i++) byId[r.Targets[q.First + i].Id] = at;
                    if (at.Won) at.HitMs = at.SpanMs;
                }
            }
            else if (a.Flicks.Count > 0)
            {
                foreach (FlickResult f in a.Flicks)
                {
                    Attempt at = Add(f.TargetId, Attempts.Count, f.Killed ? TryEnd.Hit : f.Misses > 0 ? TryEnd.Missed : TryEnd.TooLate, f.StartT, f.EndT);
                    if (f.ReactionMs > 0) at.ReactionMs = f.ReactionMs;
                    if (f.Killed) at.HitMs = f.TotalMs;
                }
            }
            else
            {
                foreach (TargetTrack t in r.Targets)
                {
                    if (t.Kind == TargetState.Waiting || (a.Rounds != null && Attempts.Count >= a.Rounds.Played)) continue;
                    Attempt at = Add(t.Id, -1, t.Killed ? TryEnd.Hit : t.EndT < Scoring.Start(t) ? TryEnd.TooSoon :
                        t.Kind == TargetState.Leave ? TryEnd.LeftAlone : TryEnd.TooLate, Scoring.Start(t), t.EndT);
                    if (t.Killed) at.HitMs = at.SpanMs;
                }
            }

            int n = 0;
            foreach (ClickEvent shot in r.Clicks)
            {
                n++;
                TargetTrack t;
                Attempt at;
                byId.TryGetValue(shot.TargetId, out at);
                if (at != null && !shot.Late)
                {
                    if (at.Shots++ == 0) { at.FirstMs = 1000 * (shot.T - at.Start); at.FirstHit = shot.Hit; }
                    if (shot.Hit)
                    {
                        at.Hits++;
                        if (!at.HitMs.HasValue && at.End == TryEnd.Hit && a.Sequences.Count == 0) at.HitMs = 1000 * (shot.T - at.Start);
                    }
                    else if (at.Replay < 0 && at.End == TryEnd.LeftAlone) at.End = TryEnd.WrongShot;
                }
                if (!targets.TryGetValue(shot.TargetId, out t) || t.Points.Count == 0 || t.RadiusDeg <= 0)
                {
                    Unmapped++;
                    continue;
                }
                float yaw, pitch;
                t.PositionAt(shot.T, out yaw, out pitch);
                double dx = shot.Yaw - yaw;
                dx -= 360 * Math.Round(dx / 360);
                HasBodies |= t.Body;
                Impacts.Add(new Impact {
                    Click = shot, Number = n, Attempt = at, Shape = t.Shape, Body = t.Body,
                    X = dx * Geo.Cos(pitch) / t.RadiusDeg, Y = (shot.Pitch - pitch) / t.RadiusDeg,
                    Error = Geo.Dist(yaw, pitch, shot.Yaw, shot.Pitch),
                    DelayMs = 1000 * (shot.T - (at != null ? at.Start : Scoring.Start(t)))
                });
            }
        }

        // Linear interpolation between ordered observations. Keep the entries in replay order.
        public static double? Quantile(IEnumerable<Attempt> attempts, Func<Attempt, double?> get, double p)
        {
            List<double> samples = new List<double>();
            foreach (Attempt a in attempts)
            {
                double? sample = get(a);
                if (sample.HasValue) samples.Add(sample.Value);
            }
            if (samples.Count == 0) return null;
            samples.Sort();
            double at = Math.Max(0, Math.Min(1, p)) * (samples.Count - 1);
            int i = (int)at;
            return samples[i] + (samples[Math.Min(i + 1, samples.Count - 1)] - samples[i]) * (at - i);
        }
    }
}
