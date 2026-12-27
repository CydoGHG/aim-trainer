// Every flick of a run as a drawing you can play slowly, or a tracking run as aim against target.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed partial class ReplayScreen : Screen
    {
        readonly RunRecord rec;
        readonly RunAnalysis an;
        readonly Action back;
        readonly bool tracking;

        double t, t0, t1;           // play head and its limits, seconds of the run
        bool playing, loop;
        internal int View;
        int speed;                  // index into speeds
        static readonly double[] speeds = { 1, 0.5, 0.25, 0.1 };
        internal static readonly string[] SpeedNames = { "1x", "0.5x", "0.25x", "0.1x" };
        static readonly string[] graphNames = { "Mouse speed", "Aim error" };
        internal bool DistanceGraph;
        bool marks;
        readonly float[] distances = new float[N];
        float distanceMax;
        static readonly string[] flashViews = { "Timeline", "Compare rounds" };
        static readonly string[] flickViews = { "Path", "First stops" };
        static readonly string[] peekViews = { "Path", "Head height" };
        static readonly string[] trackViews = { "Horizontal", "Vertical" };
        double lastTime = -1;
        int scrubGraph;

        // flicks
        int filter;                 // 0 = all, otherwise FlickClass + 1 in the order of kinds
        static readonly FlickClass[] kinds = { FlickClass.Overshoot, FlickClass.Undershoot, FlickClass.OffAxis, FlickClass.Clean };
        int selected = -1;
        const int N = 320;
        readonly float[] ax = new float[N], ay = new float[N], v = new float[N];
        float vMax, cx, cy, span = 1;
        string sentence;
        readonly float[] pts = new float[1200];

        // peeks: the same view as for flicks, told in other words
        readonly bool peeks, flash, memory, spray, steps, rooms;
        readonly List<FlickResult> items;
        const double Before = 0.35;     // seconds shown before the enemy can be seen
        readonly float[] body = new float[14];

        // tracking
        const int E = 560;
        float[] err;
        float errMax;

        public override void Enter(App a)
        {
            speed = a.Settings.ReplaySpeed;
            loop = a.Settings.LoopReplay;
            DistanceGraph = !tracking && !memory && a.Settings.ErrorGraph;
            marks = !a.Settings.HideShotMarks;
        }

        public ReplayScreen(RunRecord r, RunAnalysis a, Action back)
        {
            rec = r; an = a; this.back = back;
            tracking = Scenarios.Get(r.ScenarioId).IsTracking;
            peeks = a.Peeks.Count > 0;
            flash = a.Flash != null;
            memory = a.Sequences.Count > 0;
            spray = a.Spray != null;
            steps = a.Steps != null;
            rooms = a.Rooms != null && (again = RoomsRun.Again(r, true)) != null;
            if (steps) walk = new WalkPath(r, Drills.Get(r.ScenarioId).Lane);
            items = rooms ? RoomItems(r, a) : peeks ? PeekItems(r, a) : steps ? StepItems(r, a) : spray ? SprayItems(r, a) : memory ? SequenceItems(r, a) : a.Flicks;
            if (tracking) { PrepareTracking(); return; }
            // Start with a flick worth looking at.
            int first = -1;
            float worst = 0;
            if (spray) { View = 1; Select(items.Count > 0 ? 0 : -1); return; }
            if (memory || steps || rooms)
            {
                // The first one that went wrong
                for (int i = 0; i < items.Count && first < 0; i++) if (items[i].Class != FlickClass.Clean) first = i;
                Select(items.Count == 0 ? -1 : Math.Max(0, first));
                return;
            }
            if (peeks) { Select(0); return; }
            for (int i = 0; i < a.Flicks.Count; i++)
            {
                float e = Math.Abs(a.Flicks[i].AlongErrorDeg) + Math.Abs(a.Flicks[i].AcrossErrorDeg);
                if (a.Flicks[i].Class != FlickClass.Clean && e > worst) { worst = e; first = i; }
            }
            Select(first >= 0 ? first : a.Flicks.Count > 0 ? 0 : -1);
        }

        public static bool Has(RunRecord r, RunAnalysis a) { return Scenarios.Get(r.ScenarioId).IsTracking || a.Flicks.Count > 0 || a.Peeks.Count > 0 || a.Sequences.Count > 0 || (a.Spray != null && a.Spray.Sprays.Count > 0) || (a.Steps != null && a.Steps.Rounds.Count > 0) || (a.Rooms != null && a.Rooms.Rooms.Count > 0); }

        /// <summary>
        /// Every peek as a flick: from shortly before the enemy shows to the end. Its first part ends with the reaction, or with
        /// the end when there was none.
        /// </summary>
        static List<FlickResult> PeekItems(RunRecord r, RunAnalysis a)
        {
            Dictionary<int, TargetTrack> byId = new Dictionary<int, TargetTrack>();
            foreach (TargetTrack k in r.Targets) byId[k.Id] = k;
            List<FlickResult> l = new List<FlickResult>();
            foreach (PeekResult p in a.Peeks)
            {
                TargetTrack k = byId[p.TargetId];
                FlickResult f = new FlickResult();
                f.TargetId = p.TargetId;
                f.StartT = Math.Max(k.SpawnT, Math.Min(k.VisibleT, k.EndT) - Before);
                f.EndT = k.EndT;
                f.PrimaryEndT = p.ReactionMs > 0 ? k.VisibleT + p.ReactionMs / 1000 : k.EndT;
                k.PositionAt(k.EndT, out f.TargetYaw, out f.TargetPitch);
                f.TargetRadius = k.RadiusDeg;
                f.Class = p.End == TryEnd.Hit || p.End == TryEnd.LeftAlone ? FlickClass.Clean : p.End == TryEnd.TooSoon || p.End == TryEnd.WrongShot ? FlickClass.Overshoot
                    : p.End == TryEnd.TooLate || p.End == TryEnd.Shot || p.End == TryEnd.FightOver ? FlickClass.Undershoot : FlickClass.OffAxis;
                foreach (FlashTrack o in r.Flashes) if (o.TargetId == k.Id) f.StartT = Math.Min(f.StartT, o.SpawnT);
                l.Add(f);
            }
            return l;
        }

        string NameOf(FlickClass c)
        {
            if (spray) return c == FlickClass.Clean ? "On target" : c == FlickClass.OffAxis ? "Off target" : "Let go early";
            if (rooms) return c == FlickClass.Clean ? "Clean" : c == FlickClass.Overshoot ? "Too wide" : c == FlickClass.OffAxis ? "Corner left open" : "Lost";
            if (steps) return c == FlickClass.Clean ? "Won" : c == FlickClass.Overshoot ? "Still moving" : c == FlickClass.OffAxis ? "Missed" : "Too late";
            if (memory) return c == FlickClass.Clean ? "All right" : c == FlickClass.OffAxis ? "Wrong one" : "Too slow";
            if (!peeks) return Ui.ClassName(c);
            if (c == FlickClass.Overshoot && Scenarios.Get(rec.ScenarioId).HasFriends) return "Friend shot";
            if (c == FlickClass.Clean && Scenarios.Get(rec.ScenarioId).HasFriends) return "Right";
            return c == FlickClass.Clean ? (flash ? "Won" : "Hit") : c == FlickClass.Overshoot ? "Too soon" : c == FlickClass.Undershoot ? "Too late" : flash ? "Not the head" : "Missed";
        }

        public int Selected { get { return selected; } }
        internal double Playhead { get { return t; } }
        public void SetFilter(int f) { filter = f; }

        /// <summary>For pictures: play head as a share of the whole.</summary>
        public void Seek(double share) { t = t0 + (t1 - t0) * share; }

        /// <summary>Open a charted shot or tracking window, clamped to this replay item.</summary>
        internal void SeekTime(double seconds)
        {
            playing = false;
            if (spray) View = 0;
            t = Math.Max(t0, Math.Min(t1, seconds));
        }

        // ---- data ----

        int IndexAt(double time)
        {
            List<AimSample> s = rec.Samples;
            int lo = 0, hi = s.Count - 1;
            if (hi < 0 || s[0].T > time) return 0;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (s[mid].T <= time) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        /// <summary>The aim stays where the last report left it; between close reports it moves evenly.</summary>
        void AimAt(double time, out float yaw, out float pitch)
        {
            List<AimSample> s = rec.Samples;
            yaw = pitch = 0;
            if (s.Count == 0) return;
            int i = IndexAt(time);
            AimSample a = s[i];
            yaw = a.Yaw; pitch = a.Pitch;
            if (i + 1 >= s.Count) return;
            AimSample b = s[i + 1];
            double dt = b.T - a.T;
            if (dt <= 0 || dt > 0.02) return;
            float f = (float)Math.Max(0, Math.Min(1, (time - a.T) / dt));
            yaw += (b.Yaw - a.Yaw) * f; pitch += (b.Pitch - a.Pitch) * f;
        }

        TargetTrack Track(int id)
        {
            foreach (TargetTrack k in rec.Targets) if (k.Id == id) return k;
            return null;
        }

        internal void Select(int i)
        {
            selected = i;
            playing = false;
            if (i < 0) return;
            FlickResult f = items[i];
            if (spray) LoadBullets(an.Spray.Sprays[i]);
            t0 = f.StartT;
            t1 = Math.Max(f.EndT, f.StartT + 0.05) + 0.05;
            t = t1;
            double dt = (t1 - t0) / (N - 1);
            TargetTrack target = Track(f.TargetId);
            distanceMax = 0;
            for (int k = 0; k < N; k++)
            {
                double at = t0 + k * dt;
                AimAt(at, out ax[k], out ay[k]);
                if (memory) continue;
                float tx = f.TargetYaw, ty = f.TargetPitch;
                if (target != null) target.PositionAt(at, out tx, out ty);
                distances[k] = (float)Geo.Dist(ax[k], ay[k], tx, ty);
                distanceMax = Math.Max(distanceMax, distances[k]);
            }
            // Use the same time window for the graph and its cursor, even on long rounds.
            vMax = 0;
            for (int k = 0; k < N; k++)
            {
                v[k] = (float)SpeedAt(t0 + k * dt);
                vMax = Math.Max(vMax, v[k]);
            }
            float r = f.TargetRadius * 1.3f;
            float minX = f.TargetYaw - r, maxX = f.TargetYaw + r, minY = f.TargetPitch - r, maxY = f.TargetPitch + r;
            if (peeks)
            {
                // Head, chest and both sides of the edge
                float hidden = Track(f.TargetId).Points[0].Yaw;
                minX = Math.Min(minX, hidden - r); maxX = Math.Max(maxX, hidden + r); minY = f.TargetPitch - 5 * f.TargetRadius;
            }
            if (memory) FrameSequence(an.Sequences[i], ref minX, ref maxX, ref minY, ref maxY);
            for (int k = 0; k < N; k++)
            {
                if (memory && t0 + k * dt < f.PrimaryEndT) continue;      // while they light up the aim does not matter
                minX = Math.Min(minX, ax[k]); maxX = Math.Max(maxX, ax[k]);
                minY = Math.Min(minY, ay[k]); maxY = Math.Max(maxY, ay[k]);
            }
            cx = (minX + maxX) / 2; cy = (minY + maxY) / 2;
            span = Math.Max(Math.Max(maxX - minX, (maxY - minY) * 2.1f), f.TargetRadius * 5);
            if (flash)
            {
                orb = null;
                foreach (FlashTrack o in rec.Flashes) if (o.TargetId == f.TargetId) orb = o;
                PrepareFlash();
                sentence = Explain(an.Flashes[i]);
                return;
            }
            sentence = rooms ? Explain(an.Rooms.Rooms[i]) : steps ? Explain(an.Steps.Rounds[i]) : spray ? Explain(an.Spray.Sprays[i]) : memory ? Explain(an.Sequences[i]) : peeks ? Explain(an.Peeks[i], Aim(i)) : Explain(f);
        }

        FlashTrack orb;         // of the selected round, null without one

        static string Explain(FlashResult f)
        {
            string s;
            switch (f.End)
            {
                case TryEnd.Hit: s = "Head hit, " + Num.F(f.HeadMs, 0) + " ms after the enemy showed."; break;
                case TryEnd.Body: s = "You hit the body. Only the head is a clean win here."; break;
                case TryEnd.LeftAlone: s = "Nobody came, and you didn't fall for it."; break;
                case TryEnd.WrongShot: s = "You shot, but nobody was there."; break;
                case TryEnd.TooSoon: s = "You shot before anyone was there."; break;
                case TryEnd.Shot: s = f.LateMs > 0 ? "The enemy shot first. You were " + Num.F(f.LateMs / 1000, 2) + " s too late." : "The enemy shot first."; break;
                default: s = "The enemy got away."; break;
            }
            if (!f.HasFlash) return s + " There was no flash this time.";
            if (f.Behind) return s + " The flash went off behind a wall and could not blind you.";
            if (!f.Turned) return s + " You did not look away and were blind for " + Num.F(f.BlindMs / 1000, 1) + " s.";
            if (f.BlindMs < 1000 * Flash.Dodged) return s + " You dodged the flash" + (f.AwayMs > 0 ? " with " + Num.F(f.AwayMs, 0) + " ms to spare." : ".");
            if (f.AwayMs >= 0) return s + " At the pop you were " + Num.F(Flash.SafeDeg - f.AngleDeg, 1) + "° short of a full dodge.";
            return s + " You turned " + Num.F(-f.AwayMs / 1000, 2) + " s too late and were blind for " + Num.F(f.BlindMs / 1000, 1) + " s."
                + (f.Kind == FlashKind.Quick && f.AwayMs > -250 ? " Quick ones are hardly possible to dodge by reaction alone." : "");
        }

        void FlashNumbers(out string[] names, out string[] vals)
        {
            FlashResult f = an.Flashes[selected];
            TargetTrack k = Track(f.TargetId);
            const string none = "–";
            bool visible = f.HasFlash && !f.Behind;
            names = new string[] { "Flash", "Angle at pop", "Safe before pop", "Peak turn", "Blind time", "Blind during peek", "Back at the gap", "Time to head hit", "Crosshair height" };
            vals = new string[] {
                !f.HasFlash ? "none" : f.Behind ? "behind a wall" : RoundView.ThrowNames[(int)f.Kind],
                visible ? Num.F(f.AngleDeg, 1) + "°" : none,
                !visible || !f.Turned ? none : f.AngleDeg >= Flash.SafeDeg ? Num.F(f.AwayMs, 0) + " ms" : f.AwayMs < 0 ? Num.F(-f.AwayMs, 0) + " ms late" : "too close",
                f.HasFlash ? Num.F(f.TurnDeg, 0) + "°" : none,
                f.HasFlash ? Num.F(f.BlindMs, 0) + " ms" : none,
                visible && f.HasEnemy && k.VisibleT < k.EndT ? Num.F(f.EnemyBlindMs, 0) + " ms" : none,
                f.BackMs > 0 ? Num.F(f.BackMs, 0) + " ms after pop" : none,
                f.HeadMs > 0 ? Num.F(f.HeadMs, 0) + " ms" : none,
                !f.HasEnemy || f.End == TryEnd.TooSoon ? none : Math.Abs(f.HeightDeg) < 0.1f ? "at head height" : Num.F(Math.Abs(f.HeightDeg), 1) + "° " + (f.HeightDeg > 0 ? "above" : "below") + " the head" };
        }

        /// <summary>Crosshair above (+) or below (-) the head at the moment the enemy shows.</summary>
        float Aim(int i)
        {
            TargetTrack k = Track(an.Peeks[i].TargetId);
            float x, y, ax, ay;
            k.PositionAt(k.VisibleT, out x, out y);
            AimAt(k.VisibleT, out ax, out ay);
            return ay - y;
        }

        static string Explain(PeekResult p, float up)
        {
            string s;
            switch (p.End)
            {
                case TryEnd.Hit: s = "You hit the " + (p.Head ? "head " : "body ") + Num.F(p.HitMs, 0) + " ms after the first part came out."; break;
                case TryEnd.TooSoon: return "You shot before you could have seen anyone. The wait is random, so let them come.";
                case TryEnd.Shot: s = p.LateMs > 0 ? "The enemy shot first. You were " + Num.F(p.LateMs / 1000, 2) + " s too late." : "The enemy shot first."; break;
                case TryEnd.LeftAlone: s = "A friend, and you left them alone."; break;
                case TryEnd.WrongShot: s = "You shot a friend. Friends are orange, with a mark above the head."; break;
                case TryEnd.FightOver: s = "You never got to this one: another enemy had already shot you."; break;
                case TryEnd.TooLate: s = "The enemy was gone again before you shot."; break;
                default: s = "Your shot missed, and the enemy got away."; break;
            }
            if (p.ReactionMs > 0) s += " Your hand answered after " + Num.F(p.ReactionMs, 0) + " ms.";
            if (Math.Abs(up) > 1.5f) s += " Your crosshair waited " + Num.F(Math.Abs(up), 1) + "\u00B0 too " + (up > 0 ? "high" : "low") + ".";
            return s;
        }

        public static string Explain(FlickResult f)
        {
            string tail = f.Corrections <= 0 ? "." : ", then needed " + Num.Count(f.Corrections, "correction", "corrections")
                + " (" + Num.F(f.CorrectionMs, 0) + " ms).";
            string along = Num.F(Math.Abs(f.AlongErrorDeg), 1) + "\u00B0", s;
            switch (f.Class)
            {
                case FlickClass.Overshoot: s = "You flew " + along + " past the middle of the target" + tail; break;
                case FlickClass.Undershoot: s = "You stopped " + along + " before the middle of the target" + tail; break;
                case FlickClass.OffAxis: s = "The distance was right, but you landed " + Num.F(Math.Abs(f.AcrossErrorDeg), 1) + "\u00B0 beside the line" + tail; break;
                default: s = "Your first movement landed right on the target."; break;
            }
            if (f.HesitationMs > 180) s += " You waited " + Num.F(f.HesitationMs, 0) + " ms on the target before the shot.";
            else if (f.Misses > 0) s += " " + Num.Count(f.Misses, "shot", "shots") + " missed on the way.";
            else if (f.ReactionMs > 330) s += " It took you " + Num.F(f.ReactionMs, 0) + " ms to start moving.";
            return s;
        }

        void PrepareTracking()
        {
            t0 = 0; t1 = Math.Max(0.1, rec.Duration);
            t = Math.Min(t1, 3);
            err = new float[E];
            const int per = 6;
            errMax = 1;
            for (int i = 0; i < E; i++)
            {
                double sum = 0;
                for (int k = 0; k < per; k++) sum += ErrorAt(t1 * (i + (k + 0.5) / per) / E);
                err[i] = (float)(sum / per);
                errMax = Math.Max(errMax, err[i]);
            }
            errMax = Math.Min(errMax, 15);
        }

        TargetTrack LiveAt(double time)
        {
            TargetTrack best = null;
            foreach (TargetTrack k in rec.Targets)
                if (k.SpawnT <= time + 1e-6 && (best == null || k.SpawnT > best.SpawnT)) best = k;
            return best ?? (rec.Targets.Count > 0 ? rec.Targets[0] : null);
        }

        double ErrorAt(double time)
        {
            TargetTrack k = LiveAt(time);
            if (k == null) return 0;
            float x, y, a, b;
            k.PositionAt(time, out x, out y);
            AimAt(time, out a, out b);
            double dx = (a - x) * Math.Cos(y * Math.PI / 180), dy = b - y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        // ---- drawing ----

        public override void Draw(App a, Ui u)
        {
            if (u.Header(Scenarios.Get(rec.ScenarioId).Name + (tracking ? ", replay" : rooms ? ", every room" : flash || steps ? ", every round" : peeks ? ", every peek" : spray ? ", every spray" : memory ? ", every sequence" : ", every flick"), null)) { back(); return; }
            double dt = lastTime < 0 ? 0 : Math.Min(0.1, a.Time - lastTime);
            lastTime = a.Time;
            if (playing && !u.Blocked)
            {
                t += dt * speeds[speed];
                if (t >= t1)
                {
                    if (loop) t = t0 + (t - t0) % (t1 - t0);
                    else { t = t1; playing = false; }
                }
            }
            if (!u.In.Down) scrubGraph = 0;
            float rx = u.X0 + Ui.ContentW;
            if (!tracking && selected >= 0 && !memory)
                DistanceGraph = u.Segments(graphNames, DistanceGraph ? 1 : 0, rx - 252, 32, 252, Theme.Low) == 1;
            float bx = rx - 405;
            double step = u.In.Wheel;
            if (u.Button("−1 ms", bx, 32, 66, Theme.Low, Kind.Normal)) step = -1;
            if (u.Button("+1 ms", bx + 73, 32, 66, Theme.Low, Kind.Normal)) step = 1;
            if (step != 0)
            {
                if (!tracking) View = 0;
                SeekTime(t + 0.001 * step);
            }
            if (tracking) DrawTracking(a, u); else DrawFlicks(a, u);
        }

        void Controls(Ui u, float x, float y)
        {
            if (u.Button(playing ? "Pause" : "Play", x, y, 96, Theme.Mid, Kind.Primary) || u.In.Space)
            {
                if (!tracking) View = 0;
                if (!playing && t >= t1 - 1e-6) t = t0;
                playing = !playing;
            }
            speed = u.Segments(SpeedNames, speed, x + 108, y, 244, Theme.Mid);
            loop = u.Toggle("replayLoop", loop, x + 372, y + 8);
            u.TextMid("Loop", x + 426, y + 20, Theme.Body, loop ? Theme.Accent : Theme.Muted);
            if (flash && u.Button("Jump to pop", x + 488, y, 130, Theme.Mid, Kind.Normal, orb != null && an.Flashes[selected].HasFlash))
                JumpToPop();
            u.TextMid(Num.F(t - t0, 3) + " s  /  " + Num.F(t1 - t0, 3) + " s", x + Ui.ContentW, y + 20, Theme.Body, Theme.Muted, false, 1);
        }

        /// <summary>Lets the play head be dragged inside a graph that spans from..to.</summary>
        void Scrub(Ui u, float x, float y, float w, float h, double from, double to, int graph = 1)
        {
            if (u.In.Pressed && u.Over(x - 4, y, w + 8, h)) { scrubGraph = graph; playing = false; }
            if (scrubGraph == graph) t = Math.Max(t0, Math.Min(t1, from + (to - from) * Math.Max(0, Math.Min(1, (u.In.MouseX - x) / w))));
        }

        bool Shown(int i) { return filter == 0 || items[i].Class == kinds[filter - 1]; }

        void DrawFlicks(App a, Ui u)
        {
            float x = u.X0;
            if (selected < 0)
            {
                u.Text("No flicks in this run", x, 140, Theme.Title, Theme.Text, true);
                u.Text("Play a longer run and every movement shows up here.", x, 176, Theme.Body, Theme.Muted);
                return;
            }
            // Filter
            float fx = x;
            for (int i = 0; i <= 4; i++)
            {
                if ((memory || spray) && i > 0 && kinds[i - 1] == FlickClass.Overshoot) continue;
                int n = 0;
                foreach (FlickResult k in items) if (i == 0 || k.Class == kinds[i - 1]) n++;
                string s = (i == 0 ? "All" : NameOf(kinds[i - 1])) + "  " + n;
                float w = u.TextW(s, Theme.Body, false) + (i == 0 ? 28 : 46);
                bool over = n > 0 && u.Over(fx, 84, w, Theme.Low);
                if (filter == i || over) u.Round(fx, 84, w, Theme.Low, Theme.RoundControl, filter == i ? Theme.Hover : Theme.Raised);
                if (i > 0) u.Marker(kinds[i - 1], fx + 18, 100, 5, Ui.ClassColor(kinds[i - 1]));
                u.TextMid(s, fx + (i == 0 ? 14 : 32), 100, Theme.Body, n == 0 ? Theme.Faint : filter == i || over ? Theme.Text : Theme.Muted);
                if (over && u.In.Pressed)
                {
                    filter = i;
                    if (!Shown(selected)) for (int k = 0; k < items.Count; k++) if (Shown(k)) { Select(k); break; }
                }
                fx += w + 6;
            }
            int view = memory || steps || rooms ? 0 : u.Tabs(spray ? sprayViews : flash ? flashViews : peeks ? peekViews : flickViews, View, x + Ui.ContentW - 252, 84, 252, Theme.Low);
            if (View != view) { View = view; playing = false; }
            // Strip: in the order they were played
            float cell = 22, sy = 128;
            int per = (int)(Ui.ContentW / cell), rows = (items.Count + per - 1) / per;
            while (rows > 3) { cell -= 1; per = (int)(Ui.ContentW / cell); rows = (items.Count + per - 1) / per; if (cell <= 8) break; }
            for (int i = 0; i < items.Count; i++)
            {
                float mx = x + (i % per) * cell + cell / 2, my = sy + (i / per) * 22 + 11;
                bool on = Shown(i);
                uint c = Ui.ClassColor(items[i].Class);
                if (i == selected) u.Round(mx - cell / 2 + 1, my - 10, cell - 2, 20, 5, Theme.Hover);
                u.Marker(items[i].Class, mx, my, Math.Min(5.5f, cell * 0.36f), on ? c : Theme.Alpha(c, 0.18f));
                if (on && u.Clicked(mx - cell / 2, my - 11, cell, 22)) Select(i);
            }
            int step = u.In.Right ? 1 : u.In.Left ? -1 : 0;
            if (step != 0) for (int k = selected + step; k >= 0 && k < items.Count; k += step) if (Shown(k)) { Select(k); break; }

            float top = sy + rows * 22 + 14;
            float ph = u.H - top - 188;
            if (rooms) RoomView(u, x, top, 690, ph);
            else if (steps) StepView(u, x, top, 690, ph);
            else if (spray) SprayView(u, x, top, 690, ph);
            else if (View == 1)
            {
                if (flash) FlashRounds(u, x, top, 690, ph);
                else if (peeks) PeekHeights(u, x, top, 690, ph);
                else StopMap(u, x, top, 690, ph);
            }
            else if (flash) FlashView(u, x, top, 690, ph);
            else if (memory) SequenceView(u, x, top, 690, ph);
            else PathView(a, u, items[selected], x, top, 690, ph);
            FlickResult f = items[selected];
            SpeedView(u, f, x, top + ph + 12, 690, 100);
            Controls(u, x, u.H - 58);
            u.TextMid("Left / right to switch " + (rooms ? "rooms" : flash || steps ? "rounds" : peeks ? "peeks" : spray ? "sprays" : memory ? "sequences" : "flicks"), x + 730, u.H - 38, Theme.Small, Theme.Faint);

            // In words and numbers
            float rx = x + 730, y = top + 2, rw = 390;
            bool whole = spray && View == 1;
            if (whole) u.Text("All sprays together", rx, y, Theme.Lead, Theme.Text, true);
            else
            {
            u.Marker(f.Class, rx + 7, y + 11, 6.5f, Ui.ClassColor(f.Class));
            u.Text(NameOf(f.Class), rx + 24, y, Theme.Lead, Theme.Text, true);
            u.Text((rooms ? "Room " : flash || steps ? "Round " : peeks ? "Peek " : spray ? "Spray " : memory ? "Sequence " : "Flick ") + (selected + 1) + " of " + items.Count, rx + rw, y + 3, Theme.Small, Theme.Faint, false, 1);
            }
            y += 36;
            y += u.Para(whole ? ExplainAll() : sentence, rx, y, rw, Theme.Lead, Theme.Text) + 18;
            string[] names = { "Distance", "Reaction", "First movement", "Corrections", "On target before the shot", "Whole time", "Top speed", "Straightness" };
            string[] vals = { Num.F(f.DistanceDeg, 1) + "\u00B0 " + Direction(f.DirectionDeg), Num.F(f.ReactionMs, 0) + " ms", Num.F(f.PrimaryMs, 0) + " ms",
                f.Corrections + (f.Corrections > 0 ? ", " + Num.F(f.CorrectionMs, 0) + " ms" : ""), Num.F(f.HesitationMs, 0) + " ms", Num.F(f.TotalMs, 0) + " ms",
                Num.F(f.PeakSpeedDegS, 0) + "\u00B0/s", Num.F(f.PathEfficiency * 100, 0) + "%" };
            if (rooms) RoomNumbers(out names, out vals); else if (flash) FlashNumbers(out names, out vals); else if (steps) StepNumbers(out names, out vals); else if (peeks) PeekNumbers(f, out names, out vals); else if (spray) SprayNumbers(out names, out vals); else if (memory) SequenceNumbers(out names, out vals);
            for (int i = 0; i < names.Length && y + 32 < u.H - 64; i++)
            {
                u.Divider(rx, y, rw);
                u.TextMid(names[i], rx, y + 16, Theme.Body, Theme.Muted);
                u.TextMid(vals[i], rx + rw, y + 16, Theme.Body, Theme.Text, false, 1);
                y += 32;
            }
            if (spray && !whole) BulletControls(u, rx, u.H - 260, rw);
        }

        void PeekNumbers(FlickResult f, out string[] names, out string[] vals)
        {
            PeekResult p = an.Peeks[selected];
            TargetTrack k = Track(p.TargetId);
            float up = Aim(selected);
            bool seen = p.End != TryEnd.TooSoon;
            names = new string[] { "Came from", "Wait before it", "Reaction", "Time to hit", "Hit on", "Crosshair when it showed", "Top speed" };
            vals = new string[] { p.FromLeft ? "the left" : "the right", Num.F(Math.Min(k.VisibleT, k.EndT) - k.SpawnT, 1) + " s", p.ReactionMs > 0 ? Num.F(p.ReactionMs, 0) + " ms" : "\u2013",
                p.HitMs > 0 ? Num.F(p.HitMs, 0) + " ms" : "\u2013", p.End != TryEnd.Hit ? "\u2013" : p.Head ? "the head" : "the body",
                !seen ? "\u2013" : Math.Abs(up) < 0.1f ? "at head height" : Num.F(Math.Abs(up), 1) + "\u00B0 " + (Math.Abs(up) < f.TargetRadius ? (up > 0 ? "above" : "below") + " the middle" : "too " + (up > 0 ? "high" : "low")), Num.F(vMax, 0) + "\u00B0/s" };
        }

        static string Direction(float deg)
        {
            string[] n = { "right", "up right", "up", "up left", "left", "down left", "down", "down right" };
            return n[(((int)Math.Floor((deg + 22.5f) / 45)) % 8 + 8) % 8];
        }

        void PathView(App a, Ui u, FlickResult f, float x, float y, float w, float h)
        {
            u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
            float k = Math.Min((w - 60) / span, (h - 84) * 2.1f / span), ox = x + w / 2, oy = y + (h - 32) / 2;
            u.Clip(x, y, w, peeks ? h - 34 : h);     // body and walls end above the legend
            // Target at its true size, where it was at this moment
            float ty = f.TargetYaw, tp = f.TargetPitch;
            TargetTrack tr = Track(f.TargetId);
            if (tr != null && tr.Points.Count > 1) tr.PositionAt(t, out ty, out tp);
            float tx = ox + (ty - cx) * k, tyy = oy - (tp - cy) * k, r = f.TargetRadius * k;
            if (tr != null && tr.Body)
            {
                double[] bx = { Hit.BodyNeck, Hit.BodyHalf, Hit.BodyFootHalf }, by = { Hit.BodyTop, Hit.BodyShoulder, Hit.BodyFoot(tp, f.TargetRadius) };
                for (int i = 0; i < 7; i++)
                {
                    int q = i % 6, c = q < 3 ? q : 5 - q;       // down the right side, up the left one
                    body[2 * i] = tx + (float)bx[c] * (q < 3 ? r : -r); body[2 * i + 1] = tyy - (float)by[c] * r;
                }
                u.Fill(body, 6, Theme.Tint);
                u.Lines(body, 7, 1.5f, Theme.Muted);
            }
            if (tr != null && tr.Shape != TargetShape.Ball)
            {
                u.Rect(tx - r, tyy - r, 2 * r, 2 * r, Theme.Tint);
                u.Outline(tx - r, tyy - r, 2 * r, 2 * r, 0, 1.5f, Theme.Muted);
            }
            else { u.Circle(tx, tyy, r, Theme.Tint); u.Ring(tx, tyy, r, 1.5f, Theme.Muted); }

            foreach (Occluder o in rec.Occluders)
            {
                if (o.Spherical)
                {
                    // This graph is yaw against pitch, so project the same angular cap used for shots.
                    const int steps = 96;
                    double rad = Math.PI / 180, p = o.CentrePitch * rad, a0 = o.Radius * rad;
                    float[] edge = new float[(steps + 1) * 2];
                    for (int j = 0; j <= steps; j++)
                    {
                        double bearing = j * 2 * Math.PI / steps;
                        double alt = Math.Asin(Math.Sin(p) * Math.Cos(a0) + Math.Cos(p) * Math.Sin(a0) * Math.Cos(bearing));
                        double az = Math.Atan2(Math.Sin(a0) * Math.Sin(bearing), Math.Cos(p) * Math.Cos(a0) - Math.Sin(p) * Math.Sin(a0) * Math.Cos(bearing));
                        edge[2 * j] = ox + (float)(o.CentreYaw + az / rad - cx) * k;
                        edge[2 * j + 1] = oy - (float)(alt / rad - cy) * k;
                    }
                    u.Fill(edge, steps, Theme.Alpha(Theme.Cover, 0.94f));
                    u.Lines(edge, steps + 1, 1.5f, Theme.Smoke);
                    continue;
                }
                float wt = oy - (o.PitchTop - cy) * k, wb = Math.Min(y + h - 34, oy - (o.PitchBottom - cy) * k);     // not under the legend
                if (wb > wt) u.Rect(ox + (o.YawLeft - cx) * k, wt, (o.YawRight - o.YawLeft) * k, wb - wt, Theme.Alpha(Theme.Cover, 0.9f));
            }

            double dt = (t1 - t0) / (N - 1);
            int head = Math.Max(0, Math.Min(N - 1, (int)Math.Round((t - t0) / dt)));
            int prim = Math.Max(0, Math.Min(N - 1, (int)Math.Round((f.PrimaryEndT - t0) / dt)));
            Path(u, 0, N - 1, k, ox, oy, 1.5f, Theme.Hover);
            Path(u, 0, Math.Min(head, prim), k, ox, oy, 2.5f, Theme.Text);
            if (head > prim) Path(u, prim, head, k, ox, oy, 2.5f, Theme.Accent);

            float sx = ox + (ax[0] - cx) * k, syy = oy - (ay[0] - cy) * k;
            u.Ring(sx, syy, 5, 2, Theme.Text);
            // On the side the path does not take
            bool below = ay[N - 1] >= ay[0];
            u.Text("Start", sx, below ? syy + 8 : syy - 24, Theme.Tiny, Theme.Muted, false, 0.5f);
            if (head >= prim)
            {
                float px = ox + (ax[prim] - cx) * k, py = oy - (ay[prim] - cy) * k;
                u.Circle(px, py, 10.5f, Theme.Panel);
                u.Marker(f.Class, px, py, 7.5f, Ui.ClassColor(f.Class));
            }
            foreach (ClickEvent c in rec.Clicks)
            {
                if (c.T < t0 - 1e-6 || c.T > t1 || c.T > t) continue;
                if (c.TargetId != f.TargetId && c.Hit) continue;
                float qx = ox + (c.Yaw - cx) * k, qy = oy - (c.Pitch - cy) * k;
                if (c.Hit) { u.Ring(qx, qy, 8, 2, Theme.Accent); u.Circle(qx, qy, 2.5f, Theme.Accent); }
                else { u.Line(qx - 5, qy - 5, qx + 5, qy + 5, 2, Theme.Warn); u.Line(qx - 5, qy + 5, qx + 5, qy - 5, 2, Theme.Warn); }
            }
            float hx = ox + (ax[head] - cx) * k, hy = oy - (ay[head] - cy) * k;
            if (t < t1 - 1e-6) { u.Circle(hx, hy, 6, Theme.Bg); u.Circle(hx, hy, 4.5f, Theme.Text); }
            u.Unclip();

            // Legend
            float lx = x + 16, ly = y + h - 16;
            lx = Key(u, lx, ly, Theme.Text, peeks ? "before the reaction" : "first movement");
            lx = Key(u, lx, ly, Theme.Accent, peeks ? "after it" : "corrections");
            string mark = peeks ? "reaction" : "first movement ended";
            u.Marker(f.Class, lx + 6, ly, 5, Ui.ClassColor(f.Class));
            u.TextMid(mark, lx + 17, ly, Theme.Tiny, Theme.Muted);
            lx += 28 + u.TextW(mark, Theme.Tiny, false);
            u.Ring(lx + 6, ly, 6, 1.5f, Theme.Accent);
            u.TextMid("hit", lx + 17, ly, Theme.Tiny, Theme.Muted);
            lx += 46;
            u.Line(lx + 2, ly - 4, lx + 10, ly + 4, 1.8f, Theme.Warn); u.Line(lx + 2, ly + 4, lx + 10, ly - 4, 1.8f, Theme.Warn);
            u.TextMid("missed shot", lx + 17, ly, Theme.Tiny, Theme.Muted);
        }

        static float Key(Ui u, float x, float y, uint c, string s)
        {
            u.Line(x, y, x + 14, y, 2.5f, c);
            u.TextMid(s, x + 21, y, Theme.Tiny, Theme.Muted);
            return x + 21 + u.TextW(s, Theme.Tiny, false) + 16;
        }

        void Path(Ui u, int from, int to, float k, float ox, float oy, float th, uint c)
        {
            int n = 0;
            for (int i = from; i <= to; i++) { pts[n * 2] = ox + (ax[i] - cx) * k; pts[n * 2 + 1] = oy - (ay[i] - cy) * k; n++; }
            if (n > 1) u.Lines(pts, n, th, c);
        }

        // A 16 ms window smooths individual mouse reports. At an endpoint use the available half.
        double SpeedAt(double at)
        {
            double from = Math.Max(t0, at - 0.008), to = Math.Min(t1, at + 0.008);
            float x0, y0, x1, y1;
            AimAt(from, out x0, out y0);
            AimAt(to, out x1, out y1);
            double dx = x1 - x0, dy = y1 - y0;
            return to > from ? Math.Sqrt(dx * dx + dy * dy) / (to - from) : 0;
        }

        void SpeedView(Ui u, FlickResult f, float x, float y, float w, float h)
        {
            u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
            float left = x + 16, right = x + w - 16, top = y + 26, bottom = y + h - 12;
            float[] values = DistanceGraph ? distances : v;
            float maximum = Math.Max(1f, DistanceGraph ? distanceMax : vMax);
            // A one millisecond step can be smaller than the spacing of the drawn curve.
            double value;
            if (DistanceGraph)
            {
                float mx, my, tx = f.TargetYaw, ty = f.TargetPitch;
                AimAt(t, out mx, out my);
                TargetTrack target = Track(f.TargetId);
                if (target != null) target.PositionAt(t, out tx, out ty);
                value = Geo.Dist(mx, my, tx, ty);
            }
            else value = SpeedAt(t);
            string unit = DistanceGraph ? "°" : "°/s";
            u.Text(DistanceGraph ? "Aim error" : "Mouse speed", x + 16, y + 5, Theme.Tiny, Theme.Muted);
            u.Text(Num.F(value, DistanceGraph ? 2 : 0) + unit + "   /   plot peak " + Num.Short(DistanceGraph ? distanceMax : vMax, DistanceGraph ? 2 : 0) + unit, left + 87, y + 5, Theme.Tiny, Theme.Text);
            double origin = peeks ? Track(f.TargetId).VisibleT : t0;
            double delta = (t - origin) * 1000;
            u.Text((delta > 0 && peeks ? "+" : "") + Num.F(delta, 0) + (peeks ? " ms from reveal" : " ms"), right, y + 5, Theme.Tiny, Theme.Accent, true, 1);
            for (int i = 0; i < N; i++)
            {
                pts[i * 2] = left + (right - left) * i / (N - 1);
                pts[i * 2 + 1] = bottom - values[i] / maximum * (bottom - top);
            }
            double len = t1 - t0;
            float px = left + (right - left) * (float)((f.PrimaryEndT - t0) / len);
            u.D.AreaUnder(pts, N, bottom, Theme.Tint, Theme.Tint);
            u.Lines(pts, N, 1.8f, DistanceGraph ? Theme.Under : Theme.Text);
            u.Rect(left, bottom, right - left, 1, Theme.Line);
            u.Rect(px, top - 4, 1, bottom - top + 4, Ui.ClassColor(f.Class));
            u.Marker(f.Class, px, top - 6, 4, Ui.ClassColor(f.Class));
            if (memory || spray || steps || (rooms && an.Rooms.Rooms[selected].ShotT > 0)) u.Text(steps || rooms ? "first shot" : spray ? "first bullet" : "shoot", px + 6, top - 4, Theme.Tiny, Theme.Muted);
            if (peeks)
            {
                double seen = Track(f.TargetId).VisibleT;
                if (seen < f.EndT)
                {
                    float vx = left + (right - left) * (float)((seen - t0) / len);
                    u.Rect(vx, top - 4, 1, bottom - top + 4, Theme.Muted);
                    u.Text("in view", vx + 5, top - 4, Theme.Tiny, Theme.Muted);
                }
            }
            if (marks)
            {
                foreach (ClickEvent c in rec.Clicks)
                {
                    if (c.T < t0 || c.T > t1 || (!memory && c.TargetId != f.TargetId)) continue;
                    float sx = left + (right - left) * (float)((c.T - t0) / len);
                    uint ink = c.Late ? Theme.Warn : c.Hit ? Theme.Accent : Theme.Over;
                    u.Rect(sx - 0.6f, top + 8, 1.2f, bottom - top - 8, Theme.Alpha(ink, 0.65f));
                    u.Circle(sx, bottom, 3.8f, ink);
                }
            }
            float hx = left + (right - left) * (float)((t - t0) / len);
            u.Rect(hx - 0.5f, top - 5, 2, bottom - top + 11, Theme.Accent);
            Scrub(u, left, y, right - left, h, t0, t1);
        }

        void DrawTracking(App a, Ui u)
        {
            float x = u.X0, y = 92;
            if (rec.Targets.Count == 0) { u.Text("Nothing to show for this run.", x, 140, Theme.Lead, Theme.Text); return; }
            float h = u.H - 92 - 250;
            // Around the target, as the player saw it
            const float vw = 400;
            u.Round(x, y, vw, h, Theme.RoundPanel, Theme.Panel);
            u.Clip(x, y, vw, h);
            TargetTrack live = LiveAt(t);
            float ox = x + vw / 2, oy = y + h / 2, k = vw / 18, gx, gy;
            live.PositionAt(t, out gx, out gy);
            float r = live.RadiusDeg * k;
            for (int pass = 0; pass < 2; pass++)
            {
                int n = 0;
                for (int i = 0; i <= 60; i++)
                {
                    double at = t - 0.9 * (60 - i) / 60;
                    if (at < 0) continue;
                    float qx, qy;
                    if (pass == 0) LiveAt(at).PositionAt(at, out qx, out qy); else AimAt(at, out qx, out qy);
                    pts[n * 2] = ox + (qx - gx) * k; pts[n * 2 + 1] = oy - (qy - gy) * k; n++;
                }
                if (n > 1) u.Lines(pts, n, pass == 0 ? 2 : 2.5f, pass == 0 ? Theme.Faint : Theme.Accent);
            }
            float mx, my;
            AimAt(t, out mx, out my);
            bool on = ErrorAt(t) <= live.RadiusDeg;
            if (live.Shape != TargetShape.Ball) { u.Rect(ox - r, oy - r, 2 * r, 2 * r, Theme.Tint); u.Outline(ox - r, oy - r, 2 * r, 2 * r, 0, 1.5f, Theme.Text); }
            else { u.Circle(ox, oy, r, Theme.Tint); u.Ring(ox, oy, r, 1.5f, Theme.Text); }
            u.Circle(ox + (mx - gx) * k, oy - (my - gy) * k, 5, Theme.Accent);
            u.Unclip();
            u.Text("The last second around the target", x + 16, y + 10, Theme.Tiny, Theme.Muted);
            u.Text(on ? "On target" : Num.F(ErrorAt(t), 1) + "\u00B0 away", x + vw - 16, y + h - 26, Theme.Small, Theme.Text, false, 1);

            View = u.Tabs(trackViews, View, x + Ui.ContentW - 246, 32, 246, Theme.Low);
            // Selected axis over a few seconds
            float wx = x + vw + 16, ww = Ui.ContentW - vw - 16;
            u.Round(wx, y, ww, h, Theme.RoundPanel, Theme.Panel);
            double from = Math.Max(0, Math.Min(t1 - 5, t - 2.5)), to = Math.Min(t1, from + 5);
            float l = wx + 16, rr = wx + ww - 16, tp = y + 40, bt = y + h - 20;
            float lo = 1e9f, hi = -1e9f;
            const int M = 260;
            for (int i = 0; i < M; i++)
            {
                double at = from + (to - from) * i / (M - 1);
                float q, z;
                LiveAt(at).PositionAt(at, out q, out z);
                lo = Math.Min(lo, View == 0 ? q : z); hi = Math.Max(hi, View == 0 ? q : z);
                AimAt(at, out q, out z);
                lo = Math.Min(lo, View == 0 ? q : z); hi = Math.Max(hi, View == 0 ? q : z);
            }
            lo -= 2; hi += 2;
            u.Clip(wx, y, ww, h);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < M; i++)
                {
                    double at = from + (to - from) * i / (M - 1);
                    float q, z;
                    if (pass == 0) LiveAt(at).PositionAt(at, out q, out z); else AimAt(at, out q, out z);
                    pts[i * 2] = l + (rr - l) * i / (M - 1);
                    pts[i * 2 + 1] = bt - ((View == 0 ? q : z) - lo) / (hi - lo) * (bt - tp);
                }
                if (pass == 0) { u.Lines(pts, M, live.RadiusDeg * 2 / (hi - lo) * (bt - tp), Theme.Tint); u.Lines(pts, M, 2, Theme.Muted); }
                else u.Lines(pts, M, 2, Theme.Accent);
            }
            u.Unclip();
            float delta = View == 0 ? mx - gx : my - gy;
            string dir = View == 0 ? (delta >= 0 ? "right" : "left") : (delta >= 0 ? "high" : "low");
            u.Text((View == 0 ? "Horizontal" : "Vertical") + "    " + Num.F(Math.Abs(delta), 2) + "° " + dir, wx + 16, y + 10, Theme.Small, Theme.Muted);
            float kx = Key(u, rr - 210, y + 18, Theme.Muted, "target and its size");
            Key(u, kx, y + 18, Theme.Accent, "you");
            u.Rect(l + (rr - l) * (float)((t - from) / (to - from)), tp - 8, 1.5f, bt - tp + 12, Theme.Text);

            // The whole run
            float ey = y + h + 16, eh = 130;
            u.Round(x, ey, Ui.ContentW, eh, Theme.RoundPanel, Theme.Panel);
            float el = x + 16, er = x + Ui.ContentW - 16, et = ey + 34, eb = ey + eh - 14;
            for (int i = 0; i < E; i++)
            {
                pts[i * 2] = el + (er - el) * i / (E - 1);
                pts[i * 2 + 1] = eb - Math.Min(1, err[i] / errMax) * (eb - et);
            }
            float edge = eb - Math.Min(1, live.RadiusDeg / errMax) * (eb - et);
            u.Rect(el, edge, er - el, eb - edge, Theme.Alpha(Theme.Accent, 0.12f));
            u.Lines(pts, E, 1.6f, Theme.Text);
            u.Text("Distance to the target over the whole run", x + 16, ey + 8, Theme.Tiny, Theme.Muted);
            u.Text("green area = on the target, top = " + Num.F(errMax, 0) + "\u00B0", er, ey + 8, Theme.Tiny, Theme.Faint, false, 1);
            u.Rect(el + (er - el) * (float)(t / t1), ey + 28, 2, eh - 36, Theme.Accent);
            Scrub(u, el, ey, er - el, eh, 0, t1);

            Controls(u, x, u.H - 62);
            if (an.Tracking != null)
                u.TextMid(TrackWords(an.Tracking), x + 504, u.H - 42, Theme.Body, Theme.Muted);
        }

        static string TrackWords(TrackingResult r)
        {
            string s = "On the target " + Num.F(r.OnTargetPct, 0) + "% of the time";
            if (r.LagMs > 20) s += ", following " + Num.F(r.LagMs, 0) + " ms late";
            else if (r.LeadBiasDeg > 0.3) s += ", a little ahead of it";
            return s + ".";
        }
    }
}
