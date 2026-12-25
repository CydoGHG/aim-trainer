// A made-up player with known habits. It sends mouse reports like a real mouse, for the self test and the demo pictures.
using System;
using System.Collections.Generic;
using AimTrainer.Core;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    public sealed class SimPlayer : IAimInput
    {
        /// <summary>Share of flicks whose first movement goes too far / ends too early.</summary>
        public double Over = 0.45, Under = 0.1;
        public double Reaction = 0.21, TrackLag = 0.09, Tremble = 0.02;
        /// <summary>1 = normal pace; smaller = slower corrections.</summary>
        public double Pace = 1;
        /// <summary>Share of signals that are answered before they come.</summary>
        public double Hasty = 0;
        /// <summary>Degrees below head height at which the crosshair is brought back to a hidden target. 0 = it stays where it was.</summary>
        public double Low = 0;
        /// <summary>Share of enemies with a body that are shot in the chest instead of the head.</summary>
        public double Chest = 0.35;
        // Optional aim scatter in the example captures, in target radii. Correct it on the follow-up shot.
        public double LandingNoise;
        double scatterX, scatterY;
        /// <summary>Distance across and up to the target -> how far the way bends upwards, as a share of the distance.</summary>
        public Func<double, double, double> Bend;
        /// <summary>Extra seconds for a bend as high as the way is long.</summary>
        public double BendSlow;

        /// <summary>Flash dodge: how far it turns away, and how much later than normal.</summary>
        public double Turn = 105, TurnLate = 0;

        /// <summary>Memory drill: chance to mix up two places of a sequence.</summary>
        public double MixUp = 0.3;
        readonly List<int> way = new List<int>(8);
        bool sure;

        /// <summary>Walking: the shot, in seconds from the moment of standing, and how uneven that is; how long the opposite key is held.</summary>
        public double ShotAfter = 0.05, ShotSpread = 0.04, Tap = 0.062;
        double brakeAt, shootAt, backHome, besideX, besideY;
        int walkKeys, runKey, stepId = -1;
        bool stepSeen, homeward;
        static readonly int[] scans = new AppSettings().MoveKeys;

        /// <summary>Sprays: share of the climb and of the swing that it pulls back.</summary>
        public double Down = 0.88, Sideways = 0.6;
        double pressed, sprayX, sprayY, strayX, strayY;
        bool held;

        double turnAt, backAt, turnFrom, turnTo, turnStart, turnPitch;
        bool turning, orbSeen;
        int pops;
        readonly Random rng;
        readonly Queue<InputEvent> queue = new Queue<InputEvent>(4096);
        readonly long step;
        long now;
        double restX, restY;
        int targetId = -1, phase, firedAt, waitId = -1;
        bool chest;
        double jumpAt, until, fromYaw, fromPitch, toYaw, toPitch, moveSecs, phaseStart, holdFor;
        bool rightDown;
        public long CountsX, CountsY;

        public SimPlayer(int seed)
        {
            rng = new Random(seed);
            step = Clock.Frequency / 1000;
            now = Clock.Frequency * 1000;
        }

        public bool TryRead(out InputEvent e)
        {
            if (queue.Count == 0) { e = default(InputEvent); return false; }
            e = queue.Dequeue();
            return true;
        }
        public void Clear() { queue.Clear(); }
        public void Listen(int[] keys) { }
        public long Now { get { return now; } }
        public double PollingHz { get { return 1000; } }
        /// <summary>For the pictures.</summary>
        public bool Absolute;
        public bool Inexact { get { return Absolute; } }

        /// <summary>Lets time pass without playing.</summary>
        public void Wait(double seconds) { now += (long)(seconds * Clock.Frequency); }

        double Gauss()
        {
            return Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
        }

        /// <summary>Plays for the given time, one report per millisecond.</summary>
        public void Play(RunSession s, double seconds)
        {
            long end = now + (long)(seconds * Clock.Frequency);
            double yaw = s.Yaw, pitch = s.Pitch, k = s.DegPerCountNow;
            bool track = s.TargetCount > 0 && IsTrack(s);
            while (now + step <= end)
            {
                now += step;
                double t = Clock.Seconds(now), wantX = yaw, wantY = pitch;
                int buttons = 0;
                bool scoped = s.Run.Info.IsScoped;
                if (scoped && !rightDown && (track || phase == 2)) { buttons |= InputEvent.RightDown; rightDown = true; }
                if (s.Run.Info.Walk > 1) buttons |= Clear(s, t, yaw, pitch, out wantX, out wantY);
                else if (s.Run.Info.Walk > 0) buttons |= Walk(s, t, yaw, pitch, out wantX, out wantY);
                else if (s.TargetCount > 0 && track)
                {
                    // A chasing hand: always some way behind, and not perfectly still.
                    LiveTarget g = s.Targets[0];
                    double f = 1 - Math.Exp(-0.001 / TrackLag);
                    wantX = yaw + (g.Yaw - yaw) * f + Gauss() * Tremble * 0.3;
                    wantY = pitch + (g.Pitch - pitch) * f + Gauss() * Tremble * 0.3;
                }
                else if (s.TargetCount > 0) buttons |= Flick(s, t, yaw, pitch, out wantX, out wantY);

                restX += (wantX - yaw) / k; restY += (pitch - wantY) / k;
                int dx = (int)Math.Round(restX), dy = (int)Math.Round(restY);
                restX -= dx; restY -= dy;
                if (dx == 0 && dy == 0 && buttons == 0) continue;
                yaw += dx * k; pitch -= dy * k;
                InputEvent e = new InputEvent();
                e.Qpc = now; e.Dx = dx; e.Dy = dy; e.Buttons = buttons;
                CountsX += dx; CountsY += dy;
                queue.Enqueue(e);
                if (buttons != 0) break;    // the answer to a click is only known after the frame
            }
            now = end;
        }

        void Press(int keys)
        {
            for (int i = 0; i < 4; i++)
            {
                if (((keys ^ walkKeys) >> i & 1) == 0) continue;
                InputEvent e = new InputEvent();
                e.Qpc = now; e.Key = scans[i]; e.KeyUp = (keys >> i & 1) == 0;
                queue.Enqueue(e);
            }
            walkKeys = keys;
        }

        /// <summary>Runs where the arrow points, stops with the opposite key, shoots, and goes back behind the wall if there is one.</summary>
        int Walk(RunSession s, double t, double yaw, double pitch, out double x, out double y)
        {
            x = yaw; y = pitch;
            bool wall = s.CoverCount > 0;
            if (s.TargetCount == 0)
            {
                stepSeen = homeward = false;
                Press(wall && Math.Abs(s.Walk.X) > 0.3 ? (s.Walk.X > 0 ? MoveKeys.Left : MoveKeys.Right) : 0);
                return 0;
            }
            LiveTarget g = s.Targets[0];
            if (g.Id != stepId)
            {
                stepId = g.Id; stepSeen = homeward = false;
                besideX = 0.55 * g.RadiusDeg * Gauss(); besideY = 0.4 * g.RadiusDeg * Gauss();
                runKey = s.Walk.Arrow > 0 ? MoveKeys.Right : MoveKeys.Left;
            }
            double f = 1 - Math.Exp(-0.001 / 0.03);
            x = yaw + (g.Yaw + besideX - yaw) * f; y = pitch + (g.Pitch + besideY - pitch) * f;
            int against = MoveKeys.Left + MoveKeys.Right - runKey;
            if (!stepSeen && (wall ? !s.Hidden(0) : g.State == TargetState.Go))
            {
                stepSeen = true;
                brakeAt = t + Math.Max(0.1, Reaction + 0.02 * Gauss());
                shootAt = brakeAt + 0.082 + ShotAfter + ShotSpread * Gauss();
            }
            if (wall && g.State == TargetState.Waiting)
            {
                if (!homeward) { homeward = true; backHome = t + 0.12; }
                Press(t < backHome ? 0 : against);
                return 0;
            }
            Press(!stepSeen || t < brakeAt ? runKey : t < brakeAt + Tap ? against : 0);
            if (!stepSeen || t < shootAt) return 0;
            shootAt = t + 0.28;
            besideX *= 0.4; besideY *= 0.4;
            return InputEvent.LeftDown;
        }

        /// <summary>Rooms: never looks at this kind of corner, or runs straight in and looks at the corners beside the door too late.</summary>
        public CornerPlace? Blind;
        public bool RunsIn;
        int inRoom = -1, corner;
        double lookSince, goAt;

        /// <summary>Walks through every room by its good way, looks into one corner after the other, stops and shoots.</summary>
        int Clear(RunSession s, double t, double yaw, double pitch, out double x, out double y)
        {
            LiveWalk w = s.Walk;
            int room = w.Open - 1, keys = 0, buttons = 0;
            bool busy = s.Run.RoundsDone < w.Open;
            if (busy && room != inRoom) { inRoom = room; corner = 0; lookSince = 0; stepSeen = false; }
            double toX = 0, toZ = RoomPlan.Start(w.Open + 1) - 0.8, wantYaw = Math.Atan2(-w.X, toZ + 3 - w.Z) / Geo.Rad, wantPitch = 0;
            bool enemy = busy && s.TargetCount > 0;
            if (enemy && Blind != null) foreach (RoomCorner c in w.Plan.CornersOf(room)) enemy &= c.Place != Blind.Value || c.X != s.Targets[0].X || c.Z != s.Targets[0].Z;
            if (enemy && !stepSeen && Math.Abs(Wrap(s.Targets[0].Yaw - yaw)) > 48) enemy = false;
            if (enemy)
            {
                LiveTarget g = s.Targets[0];
                if (!stepSeen)
                {
                    stepSeen = true;
                    goAt = t + Math.Max(0.1, Reaction + 0.03 * Gauss());
                    shootAt = goAt + 0.17 + 0.05 * Gauss();
                    besideX = 0.9 * Gauss(); besideY = 0.5 * Gauss();
                }
                keys = t < goAt ? walkKeys : t < goAt + Tap ? Against(walkKeys, t) : 0;
                if (t >= goAt) { wantYaw = g.Yaw + besideX * g.RadiusDeg; wantPitch = g.Pitch + besideY * g.RadiusDeg; } else { wantYaw = yaw; wantPitch = pitch; }
                if (t >= shootAt && Math.Abs(Wrap(wantYaw - yaw)) < 0.5 * g.RadiusDeg + 0.1) { buttons = InputEvent.LeftDown; shootAt = t + 0.3; besideX *= 0.4; besideY *= 0.4; }
            }
            else
            {
                stepSeen = false; braking = 0;
                int here = w.Plan.CellAt(w.Z) - 1;
                if (busy && here == room || busy && w.Z > RoomPlan.Start(room + 1) - 1.5)
                {
                    double[] way = w.Plan.WayOf(room);
                    int to = RunsIn && corner == 0 ? 1 : corner;
                    toX = way[2 * to]; toZ = way[2 * to + 1];
                    if (corner < RoomPlan.Corners)
                    {
                        RoomCorner c = w.Plan.CornersOf(room)[corner];
                        bool runs = RunsIn && corner == 0 && w.Z < toZ - 0.3, skip = Blind != null && c.Place == Blind.Value;
                        wantYaw = runs ? 0 : skip ? yaw : Math.Atan2(c.X - w.X, c.Z - w.Z) / Geo.Rad;
                        bool there = Math.Abs(toX - w.X) + Math.Abs(toZ - w.Z) < 0.4;
                        bool looks = skip ? there : !runs && Math.Abs(Wrap(wantYaw - yaw)) < 5 && w.Plan.Free(w.X, w.Z, c.X - w.X, c.Z - w.Z, 1, w.Shut, w.Open) >= 1;
                        if (!looks) lookSince = t; else if (t - lookSince > 0.15) { corner++; lookSince = t; }
                    }
                }
                else if (here >= 0 && here < w.Open)
                {
                    // On to the next door, by the rest of the good way
                    double[] way = w.Plan.WayOf(here);
                    for (int i = way.Length - 2; i >= 2; i -= 2) if (way[i + 1] > w.Z + 0.2) { toX = way[i]; toZ = way[i + 1]; }
                }
                double dx = toX - w.X, dz = toZ - w.Z;
                if (dx * dx + dz * dz > 0.03) keys = way8[((int)Math.Round((Math.Atan2(dx, dz) / Geo.Rad - yaw) / 45) % 8 + 8) % 8];
            }
            Press(keys);
            double f = 1 - Math.Exp(-0.001 / 0.06);
            x = yaw + Wrap(wantYaw - yaw) * f; y = pitch + (wantPitch - pitch) * f;
            return buttons;
        }
        static readonly int[] way8 = { 4, 6, 2, 10, 8, 9, 1, 5 };
        int braking;
        static double Wrap(double d) { return d - 360 * Math.Round(d / 360); }

        /// <summary>The keys against the ones that were held when braking began.</summary>
        int Against(int held, double t)
        {
            if (braking == 0) braking = held == 0 ? 16 : (held & 5) << 1 & 10 | (held & 10) >> 1 & 5;
            return braking & 15;
        }

        static bool IsTrack(RunSession s)
        {
            return s.Run.Current.IsTracking;        // the sensitivity test changes between clicking and following
        }

        int Flick(RunSession s, double t, double yaw, double pitch, out double x, out double y)
        {
            x = yaw; y = pitch;
            if (s.Run.Info.Id == "react_simple")
            {
                // Only the click counts, wherever it goes.
                LiveTarget r = s.Targets[0];
                if (r.Id != targetId) { targetId = r.Id; phase = 0; if (rng.NextDouble() < Hasty) { phase = 1; until = t + 0.6; } }
                if (phase == 0 && r.State == TargetState.Go) { phase = 1; until = t + Math.Max(0.12, Reaction + 0.03 * Gauss()); }
                if (phase != 1 || t < until) return 0;
                phase = 2;
                return InputEvent.LeftDown;
            }
            if (s.Run.Info.IsFlash && Dodge(s, t, yaw, pitch, ref x, ref y)) return 0;
            bool nobody = true;
            for (int i = 0; i < s.TargetCount; i++) nobody &= s.Targets[i].State == TargetState.Waiting;
            if ((s.Run.Info.IsPeek || s.Run.Info.IsFlash) && nobody)
            {
                // Nobody there yet: back to the middle between the walls, at head height
                if (s.Targets[0].Id != waitId) { waitId = s.Targets[0].Id; jumpAt = rng.NextDouble() < Hasty ? t + 0.5 : double.MaxValue; }
                x = yaw - yaw * 0.02; y = pitch + (-Low - pitch) * 0.02;
                if (t < jumpAt) return 0;
                jumpAt = double.MaxValue;
                return InputEvent.LeftDown;
            }
            if (s.Run.Info.IsSpray && (held || s.Targets[0].State == TargetState.Waiting)) return Spray(s, t, ref x, ref y);
            if (s.Run.Info.Sequences > 0 && Watch(s)) return 0;
            int at = -1;
            for (int i = 0; i < s.TargetCount; i++) if (s.Targets[i].Id == targetId) at = i;
            if (at < 0)
            {
                // Next target: the nearest one
                double best = double.MaxValue;
                for (int i = 0; i < s.TargetCount; i++)
                {
                    if (s.Targets[i].State == TargetState.Waiting || s.Targets[i].State == TargetState.Leave) continue;
                    if (s.Hidden(i)) continue;      // nobody can react to what is behind a wall
                    double d = Math.Abs(s.Targets[i].Yaw - yaw) + Math.Abs(s.Targets[i].Pitch - pitch);
                    if (s.Run.Info.Sequences > 0) d = way.IndexOf(s.Targets[i].Id);
                    if (d < best) { best = d; at = i; }
                }
                if (at < 0)
                {
                    if (Low != 0 && s.TargetCount > 0) y = pitch + (s.Targets[0].Pitch - Low - pitch) * 0.02;
                    return 0;
                }
                targetId = s.Targets[at].Id;
                phase = 0;
                chest = s.Targets[at].Body && rng.NextDouble() < Chest;
                if (LandingNoise > 0) { scatterX = Gauss() * LandingNoise; scatterY = Gauss() * LandingNoise; }
                until = t + Math.Max(0.12, Reaction + 0.025 * Gauss());
                return 0;
            }
            if (s.Hidden(at)) return 0;             // it went back behind the wall: wait
            LiveTarget g = s.Targets[at];
            if (chest) g.Pitch -= 3 * g.RadiusDeg;
            if (LandingNoise > 0 && firedAt != targetId) { g.Yaw += (float)(g.RadiusDeg * scatterX); g.Pitch += (float)(g.RadiusDeg * scatterY); }
            if (phase == 0)
            {
                if (t < until) return 0;
                double dx = g.Yaw - yaw, dy = g.Pitch - pitch, dist = Math.Sqrt(dx * dx + dy * dy), roll = rng.NextDouble();
                double miss = roll < Over ? g.RadiusDeg * (1.35 + 0.5 * rng.NextDouble()) : roll < Over + Under ? -g.RadiusDeg * (1.35 + 0.5 * rng.NextDouble())
                    : g.RadiusDeg * 0.25 * Gauss();
                double gain = dist > 0.01 ? 1 + miss / dist : 1;
                fromYaw = yaw; fromPitch = pitch;
                toYaw = yaw + dx * gain; toPitch = pitch + dy * gain;
                moveSecs = 0.09 + 0.0035 * dist;
                if (Bend != null) moveSecs += BendSlow * Math.Abs(Bend(toYaw - fromYaw, toPitch - fromPitch));
                phaseStart = t;
                phase = 1;
            }
            if (phase == 1)
            {
                double u = Math.Min(1, (t - phaseStart) / moveSecs), m = u * u * u * (10 - 15 * u + 6 * u * u);
                x = fromYaw + (toYaw - fromYaw) * m; y = fromPitch + (toPitch - fromPitch) * m;
                if (Bend != null)
                {
                    double ax = toYaw - fromYaw, ay = toPitch - fromPitch, h = Bend(ax, ay) * Math.Sin(Math.PI * m) * (ax < 0 ? -1 : 1);
                    x -= ay * h; y += ax * h;
                }
                if (u >= 1) { phase = 2; phaseStart = t; holdFor = 0.07 + 0.03 * rng.NextDouble(); }
                return 0;
            }
            // Look, correct, settle, shoot
            if (t - phaseStart < holdFor) return 0;
            double ex = g.Yaw - yaw, ey = g.Pitch - pitch, f = 1 - Math.Exp(-0.001 * 28 * Pace);
            x = yaw + ex * f; y = pitch + ey * f;
            if (Math.Sqrt(ex * ex + ey * ey) > g.RadiusDeg * 0.45 || t - phaseStart < holdFor + 0.09) return 0;
            if (firedAt == targetId && t - until < 0.15) return 0;
            firedAt = targetId;
            until = t;
            if (s.Run.Info.IsSpray) { held = true; pressed = t; sprayX = yaw; sprayY = pitch; strayX = strayY = 0; }
            phaseStart = t; holdFor = 0.02;
            return InputEvent.LeftDown;
        }

        /// <summary>Holds the button and pulls against a pattern it knows by heart, with a hand that strays a little.</summary>
        int Spray(RunSession s, double t, ref double x, ref double y)
        {
            if (s.Targets[0].State == TargetState.Waiting)
            {
                if (!held) return 0;
                held = false;
                return InputEvent.LeftUp;
            }
            Pattern p = Drills.Get(s.Run.Info.Id).Spray;
            double i = Math.Max(0, Math.Min(p.Length - 1.001, (t - pressed - 0.05) / p.Gap));
            int k = (int)i;
            strayX += -strayX * 0.004 + 0.035 * Gauss(); strayY += -strayY * 0.004 + 0.035 * Gauss();
            x = sprayX - Sideways * (p.X[k] + (p.X[k + 1] - p.X[k]) * (i - k)) + strayX;
            y = sprayY - Down * (p.Y[k] + (p.Y[k + 1] - p.Y[k]) * (i - k)) + strayY;
            return 0;
        }

        /// <summary>Learns the order while the targets light up. True until they may be shot.</summary>
        bool Watch(RunSession s)
        {
            if (s.Targets[0].State != TargetState.Waiting)
            {
                if (sure) return false;
                sure = true;
                if (way.Count > 2 && rng.NextDouble() < MixUp) { int k = 1 + rng.Next(way.Count - 2), x = way[k]; way[k] = way[k + 1]; way[k + 1] = x; }
                return false;
            }
            if (sure) { sure = false; way.Clear(); }
            for (int i = 0; i < s.TargetCount; i++) if (s.Targets[i].Hot && !way.Contains(s.Targets[i].Id)) way.Add(s.Targets[i].Id);
            return true;
        }

        /// <summary>Away from an orb it can see, back after it went off. True while that is all it does.</summary>
        bool Dodge(RunSession s, double t, double yaw, double pitch, ref double x, ref double y)
        {
            LiveFlash f = s.Flash;
            if (!f.Flying) orbSeen = false;
            else if (!orbSeen)
            {
                bool hidden = false;
                for (int i = 0; i < s.CoverCount; i++) hidden |= f.Yaw > s.Covers[i].YawLeft && f.Yaw < s.Covers[i].YawRight && f.Pitch < s.Covers[i].PitchTop;
                if (!hidden) { orbSeen = true; turnAt = t + Reaction + TurnLate + 0.02 * Gauss(); turnTo = (f.Yaw > 0 ? -1 : 1) * (Turn + 4 * Gauss()); }
            }
            if (f.Pops != pops) { pops = f.Pops; backAt = t + 0.16; }
            if (turnAt > 0 && t >= turnAt) { turnAt = 0; Begin(t, yaw, pitch); }
            else if (!turning && turnAt == 0 && Math.Abs(yaw) > 15)
            {
                if (backAt == 0 && !f.Flying) backAt = t + 0.3;
                if (backAt > 0 && t >= backAt) { backAt = 0; turnTo = Gauss(); Begin(t, yaw, pitch); }
            }
            if (turning)
            {
                double u = Math.Min(1, (t - turnStart) / (0.12 + 0.0017 * Math.Abs(turnTo - turnFrom))), m = u * u * u * (10 - 15 * u + 6 * u * u);
                x = turnFrom + (turnTo - turnFrom) * m; y = turnPitch + (-Low - turnPitch) * m;
                if (u >= 1) { turning = false; targetId = -1; }
                return true;
            }
            return Math.Abs(yaw) > 15 || f.Cover > 0.5;
        }

        void Begin(double t, double yaw, double pitch) { turning = true; turnStart = t; turnFrom = yaw; turnPitch = pitch; }

        void Forget()
        {
            targetId = waitId = -1; phase = 0; rightDown = false;
            way.Clear(); sure = false; held = false;
            stepId = -1; walkKeys = 0; stepSeen = homeward = false;
            turnAt = backAt = 0; turning = orbSeen = false; pops = 0;
        }

        /// <summary>A whole run without a screen.</summary>
        public RunRecord Whole(PlaySpec spec, Profile p, DateTime when)
        {
            RunSession s = new RunSession(spec, p, false, 240);
            Forget();
            queue.Clear();
            s.Start(now);
            while (!s.Finished)
            {
                Play(s, 0.004);
                InputEvent e;
                while (TryRead(out e)) s.Process(ref e);
                s.Advance(now);
            }
            RunRecord r = s.Finish(1000);
            r.StartedUtc = when;
            return r;
        }

        /// <summary>Forgets the last run.</summary>
        public void NewRun() { Forget(); firedAt = -1; restX = restY = 0; CountsX = CountsY = 0; }
    }
}
