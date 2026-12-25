// What a round of the sensitivity test is made of: nine short scenarios, their order, and how much each counts in which game.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    /// <summary>One of the scenarios of a round, and the drill that makes its targets.</summary>
    internal sealed class SensScenario
    {
        public string Id;
        public Drill Drill;
        /// <summary>Its share of a round: seconds in a full round of 33 s.</summary>
        public double Seconds;
        /// <summary>How much each part counts in its score, in the order of SensScore.List.</summary>
        public double[] Parts;
        /// <summary>"wide flicks", for sentences.</summary>
        public string Name { get { return Drill.Info.Name; } }
        public bool Follows { get { return Drill.Info.IsTracking; } }
    }

    internal static class SensScenarios
    {
        /// <summary>Rounds are called sens_ and one bit per scenario in hexadecimal, so a record says by itself what was in it.</summary>
        const string Prefix = "sens_";

        // Parts: speed, first shot, landing, corrections, balance, straight, steady, on target, error, lag, shake, turns, line.
        // Chosen with simulated players whose best value is known. Shaking, corrections and crooked paths favour slow
        // sensitivities, lag and speed fast ones, whoever plays: the weights keep the two sides even. Balance and steadiness of
        // five flicks are chance and count nothing.
        static readonly double[] Clicking = { 33, 6, 18, 8, 0, 7, 0, 0, 0, 0, 0, 0, 0 };
        static readonly double[] Following = { 0, 0, 0, 0, 0, 0, 0, 22, 6, 6, 12, 0, 0 };
        static readonly double[] Turning = { 0, 0, 0, 0, 0, 0, 0, 22, 6, 6, 12, 2, 0 };
        static readonly double[] Hurrying = { 0, 0, 0, 0, 0, 0, 0, 10, 6, 14, 20, 0, 0 };
        static readonly double[] Strafing = { 0, 0, 0, 0, 0, 0, 0, 10, 6, 14, 20, 2, 0 };
        static readonly double[] Lining = { 0, 0, 0, 0, 0, 0, 0, 10, 6, 14, 20, 0, 5 };

        // In the order of All, percent
        static readonly double[] Precise = { 14, 13, 12, 7, 8, 6, 10, 10, 20 };
        static readonly double[] Between = { 11, 10, 8, 9, 10, 10, 14, 14, 14 };
        static readonly double[] Tracking = { 9, 7, 5, 9, 9, 12, 18, 20, 11 };

        public static readonly SensScenario[] All = Build();
        public static readonly int Everything = (1 << All.Length) - 1;
        static readonly Dictionary<int, Drill> rounds = new Dictionary<int, Drill>();

        public static double[] Weights(GameId g)
        {
            switch (g)
            {
                case GameId.Apex: case GameId.Overwatch2: return Tracking;
                case GameId.Fortnite: return Between;
                default: return Precise;        // Valorant, CS2, R6
            }
        }

        static SensScenario[] Build()
        {
            // Every flick goes in any direction, so up and down is in all of them and needs no scenario of its own.
            SensScenario wide = Click("wide", "Wide flicks", 4.6, 1.1, 18, 40, 36, 13);
            SensScenario small = Click("short", "Short flicks", 3.6, 1.0, 6, 15, 24, 10);
            SensScenario micro = Click("micro", "Micro adjustments", 3.4, 0.45, 1.6, 5, 10, 6);
            SensScenario change = Click("switch", "Target switching", 3.4, 1.0, 5, 14, 14, 7);
            change.Drill.Count = 3;
            SensScenario slow = Follow("slow", "Slow tracking", Motion.Glide, 1.4, 33, 9, Following);
            slow.Drill.Swing = 0.35;
            SensScenario fast = Follow("fast", "Fast tracking", Motion.Glide, 2.2, 40, 12, Hurrying);
            fast.Drill.Swing = 1.1;
            SensScenario turns = Follow("turns", "Slow direction changes", Motion.Strafe, 1.4, 24, 7, Turning);
            Speeds(turns.Drill, 4, 8, 0.6, 1.2, 1.5);
            SensScenario strafe = Follow("strafe", "Fast direction changes", Motion.Strafe, 2.0, 28, 8, Strafing);
            Speeds(strafe.Drill, 11, 19, 0.25, 0.65, 3);
            SensScenario head = Follow("head", "Head line", Motion.Strafe, 0.9, 22, 0, Lining);
            Speeds(head.Drill, 5, 11, 0.4, 1.0, 0);
            head.Drill.Stops = 0.35;
            return new SensScenario[] { wide, small, micro, change, slow, fast, turns, strafe, head };
        }

        static SensScenario Make(string id, string name, double seconds, double radius, double yaw, double pitch)
        {
            SensScenario s = new SensScenario();
            s.Id = id; s.Seconds = seconds;
            Drill d = s.Drill = new Drill();
            d.Info = new ScenarioInfo();
            d.Info.Id = Prefix + id; d.Info.Name = name; d.Info.Blurb = ""; d.Info.Group = "";
            d.Info.DefaultSeconds = (int)Math.Ceiling(seconds);
            d.Radius = radius; d.Yaw = yaw; d.Pitch = pitch; d.Mid = 55;
            return s;
        }

        static SensScenario Click(string id, string name, double seconds, double radius, double min, double max, double yaw, double pitch)
        {
            SensScenario s = Make(id, name, seconds, radius, yaw, pitch);
            s.Drill.MinDist = min; s.Drill.MaxDist = max;
            s.Drill.Info.Skill = Skill.Flicking;
            s.Parts = Clicking;
            return s;
        }

        static SensScenario Follow(string id, string name, Motion m, double radius, double yaw, double pitch, double[] parts)
        {
            SensScenario s = Make(id, name, 3.6, radius, yaw, pitch);
            s.Drill.Motion = m; s.Drill.Mid = 0.5;
            s.Drill.Info.IsTracking = true; s.Drill.Info.Skill = Skill.Tracking; s.Drill.Info.ScoreRule = ScoreRule.Tracking;
            s.Parts = parts;
            return s;
        }

        static void Speeds(Drill d, double min, double max, double turnMin, double turnMax, double rise)
        {
            d.SpeedMin = min; d.SpeedMax = max; d.TurnMin = turnMin; d.TurnMax = turnMax; d.RiseMax = rise;
        }

        // ---- rounds ----

        /// <summary>The scenario id of a round with these scenarios, one bit each.</summary>
        public static string RoundId(int mask) { return Prefix + mask.ToString("x3"); }

        /// <summary>A round or a single scenario. Null for anything else.</summary>
        public static Drill Get(string id)
        {
            if (id == null || !id.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            string rest = id.Substring(Prefix.Length);
            foreach (SensScenario s in All) if (s.Id == rest) return s.Drill;
            int mask;
            if (rest.Length != 3 || !int.TryParse(rest, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out mask)
                || mask <= 0 || mask > Everything || RoundId(mask) != id) return null;
            lock (rounds)
            {
                Drill d;
                if (!rounds.TryGetValue(mask, out d)) rounds[mask] = d = Round(mask);
                return d;
            }
        }

        static Drill Round(int mask)
        {
            Drill d = new Drill();
            d.Info = new ScenarioInfo();
            d.Info.Id = RoundId(mask); d.Info.Name = "Sensitivity test"; d.Info.Blurb = "Every kind of aiming in turn."; d.Info.Group = "";
            d.Info.Skill = Skill.Flicking; d.Info.DefaultSeconds = 33;
            d.Mid = 55;
            d.Count = 3;        // among several targets only a kill shows which one was meant
            List<Drill> l = new List<Drill>();
            for (int i = 0; i < All.Length; i++) if ((mask >> i & 1) != 0) l.Add(All[i].Drill);
            d.Parts = l.ToArray();
            return d;
        }

        /// <summary>
        /// Which scenario comes when. The second round at the same sensitivity has the reverse order of the first, so on average
        /// everything sits in the middle.
        /// </summary>
        public static void Order(Drill round, int seed, double duration, out Drill[] what, out double[] start)
        {
            what = (Drill[])round.Parts.Clone();
            bool back;
            Rng rng = new Rng(SensTestPlan.OrderSeed(seed, out back));
            for (int i = what.Length - 1; i > 0; i--) { int j = rng.Int(i + 1); Drill t = what[i]; what[i] = what[j]; what[j] = t; }
            if (back) Array.Reverse(what);
            double all = 0, at = 0;
            foreach (Drill d in what) all += Of(d).Seconds;
            start = new double[what.Length];
            for (int i = 0; i < what.Length; i++)
            {
                start[i] = Math.Round(Math.Round(duration * at / all / Scoring.Step) * Scoring.Step * 1e7) / 1e7;
                at += Of(what[i]).Seconds;
            }
        }

        static SensScenario Of(Drill d) { foreach (SensScenario s in All) if (s.Drill == d) return s; return null; }

        /// <summary>One record for each scenario of a finished round, each beginning at 0, for the analyzer.</summary>
        public static List<RunRecord> Cut(RunRecord run)
        {
            List<RunRecord> l = new List<RunRecord>();
            Drill round = Get(run.ScenarioId);
            if (round == null || round.Parts == null || run.Samples.Count == 0) return l;
            Drill[] what;
            double[] start;
            Order(round, run.Seed, run.Duration, out what, out start);
            int s = 0, c = 0;
            for (int i = 0; i < what.Length; i++)
            {
                double from = start[i], to = i + 1 < what.Length ? start[i + 1] : run.Duration;
                RunRecord r = new RunRecord();
                r.ScenarioId = what[i].Info.Id; r.Duration = to - from; r.Game = run.Game; r.Cm360 = run.Cm360; r.PollingHz = run.PollingHz;
                r.StartedUtc = run.StartedUtc; r.Mode = run.Mode; r.SizeScale = run.SizeScale; r.SpeedScale = run.SpeedScale;
                while (s < run.Samples.Count && run.Samples[s].T <= from) s++;
                AimSample first = run.Samples[Math.Max(0, s - 1)];
                r.Samples.Add(new AimSample(0, first.Yaw, first.Pitch));
                for (; s < run.Samples.Count && run.Samples[s].T <= to; s++) r.Samples.Add(new AimSample(run.Samples[s].T - from, run.Samples[s].Yaw, run.Samples[s].Pitch));
                foreach (TargetTrack t in run.Targets)
                {
                    if (t.SpawnT < from - 1e-6 || t.SpawnT >= to - 1e-6) continue;
                    TargetTrack k = new TargetTrack();
                    k.Id = t.Id; k.SpawnT = t.SpawnT - from; k.VisibleT = t.VisibleT - from; k.GoT = t.GoT - from; k.EndT = t.EndT - from;
                    k.RadiusDeg = t.RadiusDeg; k.Killed = t.Killed; k.Kind = t.Kind; k.Shape = t.Shape;
                    foreach (TargetPoint p in t.Points) k.Points.Add(new TargetPoint(p.T - from, p.Yaw, p.Pitch));
                    r.Targets.Add(k);
                }
                for (; c < run.Clicks.Count && run.Clicks[c].T <= to; c++)
                {
                    ClickEvent e = run.Clicks[c];
                    e.T -= from;
                    if (e.T >= 0) r.Clicks.Add(e);
                }
                l.Add(r);
            }
            return l;
        }
    }
}
