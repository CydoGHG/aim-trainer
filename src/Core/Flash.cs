// The flash of "Flash dodge": how the orb flies, how blind it makes, and what the player did about it.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    /// <summary>
    /// The time until the pop and the longest blindness are those of flashes in Valorant, as listed in wikis and patch notes on
    /// 2026-12-25: 0.5 s and 2.25 s, 0.6 s and 1.5 s, 1.0 or 1.6 s and 2.25 s. They are fixed at normal speed. Paths, safe
    /// angles and the soft light are made by hand.
    /// </summary>
    public static class Flash
    {
        /// <summary>Looking this far away from the orb, or further, is safe.</summary>
        public const double SafeDeg = 80;
        /// <summary>Closer than this to the orb nothing gets worse any more.</summary>
        public const double FullDeg = 20;
        /// <summary>Longest blindness of all kinds, in seconds.</summary>
        public const double MaxBlind = 2.25;
        /// <summary>
        /// RunRecord.Rules of runs with today's times. Before (0) a flash took 0.65, 0.85 or 1.25 s, up to 15 % more or less,
        /// and blinded for 1.7 s at most. Such runs are read as they were, but not ranked any more.
        /// </summary>
        public const int Rules = 1;

        /// <summary>Longest blindness of one kind, in seconds.</summary>
        public static double Longest(FlashKind kind, int rules)
        {
            return rules < 1 ? 1.7 : kind == FlashKind.Curve ? 1.5 : MaxBlind;
        }
        /// <summary>Two flashes are never closer together than this many seconds, for sensitive eyes.</summary>
        public const double Apart = 4;
        /// <summary>Less blindness than this many seconds is dodged.</summary>
        public const double Dodged = 0.15;
        const double Rise = 0.12;       // gradual onset of the flash

        /// <summary>Seconds of blindness for the angle between view and orb. covered: a wall is in between.</summary>
        public static double BlindSeconds(double angleDeg, bool covered, FlashKind kind, int rules = Rules)
        {
            if (covered || double.IsNaN(angleDeg)) return 0;
            return Longest(kind, rules) * Math.Max(0, Math.Min(1, (SafeDeg - angleDeg) / (SafeDeg - FullDeg)));
        }

        /// <summary>
        /// 0..1: how much of the view is covered so many seconds after the pop. It rises once and falls once, both softly.
        /// </summary>
        public static double Cover(double blindSeconds, double since)
        {
            if (!(blindSeconds > 0) || !(since > 0) || since >= blindSeconds) return 0;
            double peak = 0.97 * Math.Min(1, blindSeconds / 0.6), fall = Math.Max(0, (since / blindSeconds - 0.55) / 0.45);
            return peak * Soft(since / Rise) * (1 - Soft(fall));
        }

        static double Soft(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }

        internal const double PointStep = 0.016;
        /// <summary>Longest wind-up there is, for the size of the lists.</summary>
        internal const double MaxWindUp = 1.6 / SlowEnd;
        const double SlowEnd = 0.5, FastEnd = 2;

        /// <summary>Seconds from the throw to the pop. slow: the longer of the two high throws.</summary>
        internal static double WindUp(FlashKind kind, bool slow, double speed)
        {
            double s = kind == FlashKind.Quick ? 0.5 : kind == FlashKind.Curve ? 0.6 : slow ? 1.6 : 1.0;
            return s / Math.Max(SlowEnd, Math.Min(FastEnd, speed));
        }

        /// <summary>
        /// Lays the path from behind one of the two inner edges to the place where it pops. side: 1 = from the right wall.
        /// behind: it comes down behind the wall again, so it blinds nobody.
        /// </summary>
        internal static void Fly(FlashTrack f, Rng rng, List<Occluder> walls, int side, bool behind)
        {
            double edge = side > 0 ? walls[1].YawLeft : walls[0].YawRight, top = walls[0].PitchTop;
            double x0, y0, x1, y1, high;
            if (behind) { x0 = 5; y0 = top - 3; x1 = rng.Range(7, 10); y1 = rng.Range(3, 5); high = 7; }
            else if (f.Kind == FlashKind.High) { x0 = 5; y0 = top - 2; x1 = -rng.Range(2, 5); y1 = rng.Range(9, 12); high = 6; }
            else if (f.Kind == FlashKind.Curve) { x0 = 0.5; y0 = rng.Range(0, 2); x1 = -rng.Range(5, 8); y1 = rng.Range(1, 5); high = 4; }
            else { x0 = 0.3; y0 = rng.Range(1, 3); x1 = -rng.Range(3, 5); y1 = rng.Range(2, 5); high = 0.5; }
            int n = Math.Max(1, (int)Math.Ceiling((f.PopT - f.SpawnT) / PointStep));
            for (int i = 0; i <= n; i++)
            {
                double u = i / (double)n;
                f.Points.Add(new TargetPoint(i == n ? f.PopT : Math.Round((f.SpawnT + (f.PopT - f.SpawnT) * u) * 1e7) / 1e7,
                    (float)(edge + side * (x0 + (x1 - x0) * u)), (float)(y0 + (y1 - y0) * u + 4 * high * u * (1 - u))));
            }
        }

        // ---- afterwards ----

        const double Near = 8;          // this close to the middle of the gap counts as looking at it again
        const double Turned = 30;       // less is no turning away

        static AimSample AimAt(List<AimSample> s, double t, ref int at)
        {
            while (at + 1 < s.Count && s[at + 1].T <= t) at++;
            return s[at];
        }

        static double Wrap(double deg) { return deg - 360 * Math.Round(deg / 360); }

        /// <summary>What the player did in every round. The numbers come from the mouse path alone, not from what the live run noted.</summary>
        internal static void Judge(RunRecord run, RunAnalysis a)
        {
            FlashSummary sum = a.Flash = new FlashSummary();
            if (run.Occluders.Count < 2 || run.Samples.Count == 0) return;
            double mid = (run.Occluders[0].YawRight + (double)run.Occluders[1].YawLeft) / 2;
            Dictionary<int, FlashTrack> flashes = new Dictionary<int, FlashTrack>();
            Dictionary<int, TargetTrack> targets = new Dictionary<int, TargetTrack>();
            foreach (FlashTrack f in run.Flashes) flashes[f.TargetId] = f;
            foreach (TargetTrack t in run.Targets) targets[t.Id] = t;
            List<double> away = new List<double>(), back = new List<double>(), turn = new List<double>();
            List<double> dist = new List<double>(), height = new List<double>(), up = new List<double>();
            double blind = 0;
            foreach (PeekResult p in a.Peeks)
            {
                TargetTrack t = targets[p.TargetId];
                FlashResult r = new FlashResult();
                r.TargetId = p.TargetId; r.End = p.End; r.LateMs = p.LateMs; r.HeadMs = p.End == TryEnd.Hit ? p.HitMs : 0;
                r.HasEnemy = t.Kind != TargetState.Leave;
                a.Flashes.Add(r);
                FlashTrack f;
                double look = r.HasEnemy ? Scoring.Start(t) : double.MaxValue;
                if (flashes.TryGetValue(p.TargetId, out f) && f.PopT > 0 && f.PopT <= run.Duration)
                {
                    r.HasFlash = true; r.Kind = f.Kind;
                    One(run, f, t, mid, r);
                    if (r.Behind) sum.Behind++;
                    else
                    {
                        sum.Flashes++;
                        blind += r.BlindMs;
                        ThrowSummary path = sum.ByKind[(int)r.Kind];
                        path.Count++;
                        path.TotalBlindMs += r.BlindMs;
                        if (path.WorstRound < 0 || r.BlindMs > a.Flashes[path.WorstRound].BlindMs)
                            path.WorstRound = a.Flashes.Count - 1;
                        if (r.BlindMs < 1000 * Dodged) { sum.Dodged++; path.Dodged++; }
                        if (r.Turned) { away.Add(r.AwayMs); turn.Add(r.TurnDeg); }
                    }
                    if (r.BackMs > 0) { back.Add(r.BackMs); look = Math.Max(look, f.PopT + r.BackMs / 1000); }
                }
                if (look > t.EndT) continue;
                int j = 0;
                AimSample s = AimAt(run.Samples, look, ref j);
                float x, y;
                t.PositionAt(look, out x, out y);
                r.HeightDeg = s.Pitch - y;
                dist.Add(Geo.Dist(s.Yaw, s.Pitch, x, y)); height.Add(Math.Abs(r.HeightDeg)); up.Add(r.HeightDeg);
            }
            sum.BlindMs = sum.Flashes > 0 ? (float)(blind / sum.Flashes) : 0;
            sum.AwayMs = (float)Analyzer.Median(away); sum.BackMs = (float)Analyzer.Median(back); sum.TurnDeg = (float)Analyzer.Median(turn);
            sum.Turns = turn.Count;
            a.PlacementCount = dist.Count;
            a.PlacementDeg = (float)Analyzer.Median(dist); a.PlacementHeightDeg = (float)Analyzer.Median(height); a.PlacementUpDeg = (float)Analyzer.Median(up);
            a.MedianTotalMs = a.Rounds.MedianMs;
        }

        static void One(RunRecord run, FlashTrack f, TargetTrack t, double mid, FlashResult r)
        {
            List<AimSample> s = run.Samples;
            float ox, oy;
            f.PositionAt(f.PopT, out ox, out oy);
            int at = 0;
            AimSample pop = AimAt(s, f.PopT, ref at);
            r.Behind = Hit.Covered(run.Occluders, ox, oy);
            r.AngleDeg = (float)Geo.Dist(pop.Yaw, pop.Pitch, ox, oy);
            r.BlindMs = (float)(1000 * BlindSeconds(r.AngleDeg, r.Behind, f.Kind, run.Rules));
            if (r.HasEnemy)
                r.EnemyBlindMs = (float)(1000 * Math.Max(0, Math.Min(t.EndT, f.PopT + r.BlindMs / 1000.0)
                    - Math.Max(f.PopT, t.VisibleT)));

            // How far, and when was the view furthest away
            double until = Math.Min(run.Duration, Math.Max(t.EndT, f.PopT + 0.5)), most = 0, mostT = f.PopT;
            int i = 0;
            AimAt(s, f.SpawnT, ref i);
            for (int k = i; k < s.Count && s[k].T <= until; k++)
            {
                double off = Math.Abs(Wrap(s[k].Yaw - mid));
                if (off > most) { most = off; mostT = Math.Max(f.SpawnT, s[k].T); }
            }
            r.TurnDeg = (float)most;
            r.Turned = most >= Turned;
            if (!r.Turned) return;

            // Safe before the pop, or how long after it
            bool safe = r.AngleDeg >= SafeDeg;
            if (safe)
            {
                int k = at;
                while (k > 0 && s[k - 1].T >= f.SpawnT && Geo.Dist(s[k - 1].Yaw, s[k - 1].Pitch, ox, oy) >= SafeDeg) k--;
                r.AwayMs = (float)(1000 * (f.PopT - Math.Max(f.SpawnT, s[k].T)));
            }
            else
            {
                // Never far enough: how late the furthest point was
                double when = mostT;
                for (int k = at + 1; k < s.Count && s[k].T <= until; k++) if (Geo.Dist(s[k].Yaw, s[k].Pitch, ox, oy) >= SafeDeg) { when = s[k].T; break; }
                r.AwayMs = (float)Math.Min(0, 1000 * (f.PopT - when));
            }
            // Back too early is no way back.
            if (mostT < f.PopT && Math.Abs(Wrap(pop.Yaw - mid)) <= Near) return;
            for (int k = i; k < s.Count && s[k].T <= until; k++)
            {
                if (s[k].T < Math.Max(mostT, f.PopT) || Math.Abs(Wrap(s[k].Yaw - mid)) > Near || Math.Abs(s[k].Pitch) > Near) continue;
                r.BackMs = (float)Math.Max(1, 1000 * (s[k].T - f.PopT));
                break;
            }
        }
    }
}
