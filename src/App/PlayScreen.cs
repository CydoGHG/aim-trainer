// The run itself: start panel, countdown, playing, pause. While running, nothing here allocates.
using System;
using System.Runtime;
using AimTrainer.Core;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    public sealed partial class App
    {
        /// <summary>Remembered between runs until the program closes.</summary>
        public bool Adaptive;
        public double RunSeconds = 60;
        int seedCounter = Environment.TickCount & 0xFFFFFF;
        public int NextSeed() { return ++seedCounter; }

        /// <summary>Draws room and targets as seen from the given aim. Allocates nothing.</summary>
        public void Scene(LiveTarget[] targets, int count, Occluder[] covers, int coverCount, float vfov, double yaw, double pitch, SceneColors c)
        {
            Scene(targets, count, covers, coverCount, new LiveFlash(), vfov, yaw, pitch, c);
        }

        public void Scene(LiveTarget[] targets, int count, Occluder[] covers, int coverCount, LiveFlash flash, float vfov, double yaw, double pitch, SceneColors c, double elapsed = 0, double eyeX = 0)
        {
            Begin3D(vfov, yaw, pitch, eyeX);
            for (int i = 0; i < count; i++)
            {
                LiveTarget t = targets[i];
                uint color = t.State == TargetState.Waiting && t.Hot ? Theme.Accent : t.State != TargetState.Normal ? RoundView.StateColor(t.State, c.Color) : t.Hot ? c.Hot : c.Color;
                if (t.Body) D3.Body(t.Yaw, t.Pitch, t.RadiusDeg, color, c.Outline, c.OutlineColor);
                D3.Target(t.Shape, t.Yaw, t.Pitch, t.RadiusDeg, color, c.Outline, c.OutlineColor);
                if (t.Body && t.State == TargetState.Leave) D3.Mark(t.Yaw, t.Pitch, t.RadiusDeg, color);
            }
            if (flash.Flying) D3.Projectile(flash);
            for (int i = 0; i < coverCount; i++)
                if (covers[i].Spherical) D3.Smoke(covers[i], Settings.StillSmoke ? 0 : elapsed);
                else D3.Occluder(covers[i].YawLeft, covers[i].YawRight, covers[i].PitchBottom, covers[i].PitchTop, Theme.Cover);
            End3D();
        }

        static bool Bright(uint c) { return 0.3 * (c >> 16 & 255) + 0.59 * (c >> 8 & 255) + 0.11 * (c & 255) > 60; }

        // The editor and the arena use the same sight, including scope and motion overrides.
        public void Crosshair(float x, float y, double size, uint color, double spread = 0, bool scoped = false, float zoom = 1)
        {
            AppSettings p = Settings;
            int aim = scoped ? p.ScopeSight : 0;
            int type = aim == 1 ? 1 : aim == 2 ? 0 : p.CrosshairType;
            float scale = U.S * zoom, px = 1 / U.S;
            float outline = (float)Math.Round(p.CrosshairOutline * scale) * px;
            float th = Math.Max(1, (float)Math.Round((aim == 2 ? 1 : p.CrosshairWidth) * scale)) * px;
            float length = Math.Max(1, (float)Math.Round((aim == 1 ? 3 : aim == 2 ? 5 : size) * scale)) * px;
            float move = (float)Math.Round(spread * scale) * px;
            float gap = (float)Math.Round((aim == 2 ? 2 : p.CrosshairGap) * scale) * px + move;
            float dot = type == 1 ? length / 2 : aim == 2 ? 0 : (float)Math.Round(p.CrosshairDot * scale) * px / 2;
            uint rim = p.CrosshairRim == 1 || (p.CrosshairRim == 0 && Bright(color)) ? 0xFF05080A : 0xFFF9FBFF;
            for (int pass = outline > 0 ? 0 : 1; pass < 2; pass++)
            {
                float e = pass == 0 ? outline : 0, w = th + 2 * e;
                uint c = Theme.Alpha(pass == 0 ? rim : color, p.CrosshairOpacity / 100f);
                if (type == 2) D2.Ring(x, y, length + move + e, w, c);
                else if (type == 1)
                {
                    if (move > 0) D2.Ring(x, y, dot + move + 3 * zoom + e, zoom + 2 * e, c);
                }
                else
                {
                    D2.Rect(x - gap - length - e, y - w / 2, length + 2 * e, w, c);
                    D2.Rect(x + gap - e, y - w / 2, length + 2 * e, w, c);
                    if (type != 3) D2.Rect(x - w / 2, y - gap - length - e, w, length + 2 * e, c);
                    D2.Rect(x - w / 2, y + gap - e, w, length + 2 * e, c);
                }
                if (dot > 0) D2.Circle(x, y, dot + e, c);
            }
        }

        public uint CrosshairArgb { get { return Theme.FromHex(Settings.CrosshairColor, Theme.Accent); } }
    }

    /// <summary>A target style with its colours already read, so drawing does no text work.</summary>
    public struct SceneColors
    {
        public uint Color, Hot, OutlineColor;
        public bool Outline;
        public SceneColors(TargetStyle s)
        {
            Color = Theme.FromHex(s.Color, Theme.Text);
            Hot = Theme.FromHex(s.HotColor, Theme.Accent);
            OutlineColor = Theme.FromHex(s.OutlineColor, 0xFF000000);
            Outline = s.Outline;
        }
    }

    public sealed class PlayScreen : Screen
    {
        enum State { Ready, Count, Running, Paused, Done }

        int countSeconds;
        double lastHit = -1;
        bool lastHead;
        long fpsStart;
        int frameCount, fps;
        const float ScopeViewFrom = 3;   // from this zoom on the round scope picture is shown

        readonly PlaySpec spec;
        readonly Action<RunRecord> onDone;
        readonly Action onQuit;
        RunSession run;
        State state;
        long countFrom;
        int lastTick;
        SceneColors colors;
        float hipFov, scopeFov, fov, zoom;
        uint cross;
        long lastFrame;
        bool resumed;
        readonly char[] digits = new char[24];
        int pops, footfalls;
        bool heardFlight;
        string scopeText;
        readonly MoveKeyRow moveKeys = new MoveKeyRow();
        readonly RecoilFeedback recoil = new RecoilFeedback();
        int raceSecond, ahead;      // the last full second and how many points ahead of the other run it was

        public PlayScreen(PlaySpec spec, Action<RunRecord> onDone, Action onQuit)
        {
            this.spec = spec;
            this.onDone = onDone;
            this.onQuit = onQuit;
        }

        public RunSession Session { get { return run; } }
        public PlaySpec Spec { get { return spec; } }
        public bool IsRunning { get { return state == State.Running; } }
        /// <summary>The lead as shown, and the second it belongs to.</summary>
        public int Ahead { get { return ahead; } }
        public int RaceSecond { get { return raceSecond; } }
        public bool IsPaused { get { return state == State.Paused; } }
        public override bool FullView { get { return true; } }
        public override bool Aiming { get { return state == State.Count || state == State.Running; } }

        public override void Enter(App a)
        {
            if (spec.Seconds <= 0) spec.Seconds = 60;
            if (run == null || state == State.Ready) Prepare(a);
            else cross = a.CrosshairArgb;
            if (spec.AutoStart && state == State.Ready) BeginCount(a);
        }

        public override void Leave(App a) { Calm(false); a.Input.Listen(null); }

        static void DrawFlash(App a, LiveFlash flash)
        {
            uint centre = Theme.FlashLight, edge = 0xFFFF9E59;
            switch (flash.PoppedModel)
            {
                case FlashModel.Kite: centre = 0xFFF3FFDC; edge = 0xFF76DA8A; break;
                case FlashModel.Shadow: centre = 0xFF574F87; edge = 0xFF150F32; break;
                case FlashModel.Iris: centre = 0xFFBA60B5; edge = 0xFF390938; break;
                case FlashModel.Jelly: centre = 0xFF84EFFF; edge = 0xFF1757C3; break;
                case FlashModel.Shard: centre = 0xFFE1FAFF; edge = 0xFF5575FF; break;
                case FlashModel.Capsule: centre = 0xFFF2FFFF; edge = 0xFF73C6EB; break;
                case FlashModel.Flare: edge = 0xFFFFCA46; break;
            }
            float cover = (float)flash.Cover;
            if (a.Settings.DarkFlash)
            {
                centre = Theme.FlashDark;
                edge = Theme.Mix(0xFF10161B, edge, 0.1f);
            }
            a.D2.FlashWash(Theme.Alpha(Theme.Mix(edge, centre, cover), cover), edge);
        }

        void Prepare(App a)
        {
            if (spec.Seed == 0) spec.Seed = a.NextSeed();
            spec.Options.HoldFire = a.Settings.HoldFire;
            pops = footfalls = 0;
            lastHit = -1;
            heardFlight = false;
            raceSecond = 0;
            run = new RunSession(spec, a.P, a.Settings.ScopeToggle, a.Win.RefreshHz);
            colors = new SceneColors(spec.Options.Style);
            cross = a.CrosshairArgb;
            double aspect = a.PixelW / (double)a.PixelH;
            hipFov = (float)Games.VerticalFov(a.P.Game, aspect);
            OpticInfo o = Optics.Get(a.P.Game, spec.Options.OpticId);
            scopeFov = o == null ? hipFov : (float)Optics.VerticalFov(a.P.Game, o.Id, aspect);
            zoom = o == null ? 1 : (float)o.Zoom;
            fov = hipFov;
            scopeText = null;
            run.MoveKeys = a.Settings.MoveKeys;
            state = State.Ready;
        }

        /// <summary>Loads everything a run uses once, and keeps the collector quiet while it lasts.</summary>
        void Calm(bool on)
        {
            if (on)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            GCSettings.LatencyMode = on ? GCLatencyMode.SustainedLowLatency : GCLatencyMode.Interactive;
        }

        void BeginCount(App a)
        {
            if (!resumed)
            {
                a.D2.WarmText(Theme.Lead, FontWeight.Semibold);
                a.D2.WarmText(90, FontWeight.Semibold);
                a.D2.WarmText(Theme.Title, FontWeight.Semibold);
                if (spec.Race != null || a.Settings.ShowFps) a.D2.WarmText(Theme.Body, FontWeight.Regular);
            }
            Calm(true);
            run.MoveKeys = a.Settings.MoveKeys;
            run.WalkByDefault = a.Settings.WalkByDefault;
            a.Input.Listen(run.Run.Info.Walk > 0 ? run.MoveKeys : null);
            countFrom = a.Input.Now;
            countSeconds = resumed ? a.Settings.ResumeCountdown : a.Settings.Countdown;
            lastTick = countSeconds + 1;
            frameCount = fps = 0;
            state = State.Count;
        }

        void Pause(App a)
        {
            if (state == State.Running) run.Pause(a.Input.Now);
            else if (state != State.Count) return;
            Calm(false);
            a.Input.Listen(null);
            state = State.Paused;
        }

        void FlashAudio(App a, LiveFlash f)
        {
            double volume = a.Settings.Volume * a.Settings.FlashVolume;
            if (f.Pops != pops)
            {
                pops = f.Pops;
                if (a.Snd != null)
                    a.Snd.PlayFlash(f.PoppedModel, a.Settings.MonoCues ? 0 : f.PopYaw - run.Yaw, volume, f.PoppedBehind, f.BlindSeconds, a.Settings.RingVolume);
            }
            if (!f.Flying) heardFlight = false;
            else if (!f.Hidden && !heardFlight)
            {
                heardFlight = true;
                if (a.Snd != null)
                    a.Snd.PlayIncoming(f.Model, a.Settings.MonoCues ? 0 : f.Yaw - run.Yaw, volume, f.UntilPop);
            }
        }

        public override void Draw(App a, Ui u)
        {
            long begin = Clock.Now;
            bool focused = (a.Headless || a.Win.Focused) && !a.Win.LostFocus;
            if (Aiming && (u.In.Escape || !focused))
            {
                // Escape during the very first countdown goes back to the start panel.
                if (state == State.Count && !resumed) { Calm(false); if (spec.AutoStart) state = State.Paused; else state = State.Ready; }
                else Pause(a);
                u.In.Escape = false;
            }
            if (state == State.Count) Count(a);

            // Last thing before drawing: everything the mouse did until now, in order.
            if (state == State.Running)
            {
                // The clock is read first: a report that comes in meanwhile must never be older than the run's time.
                long now = a.Input.Now;
                InputEvent e;
                while (a.Input.TryRead(out e)) run.Process(ref e);
                run.Advance(now);
                if (run.HitNow)
                {
                    lastHit = run.Now; lastHead = run.HeadNow;
                    a.Play(run.HeadNow ? SoundId.Head : SoundId.Hit);
                    run.HitNow = run.HeadNow = false;
                }
                if (run.MissNow) { a.Play(SoundId.Miss); run.MissNow = false; }
                FlashAudio(a, run.Flash);
                if (footfalls != run.Walk.Footfalls)
                {
                    footfalls = run.Walk.Footfalls;
                    if (a.Snd != null) a.Snd.PlayStep(footfalls - 1, a.Settings.Volume * a.Settings.StepVolume, a.Settings.MonoCues);
                }
                double dt = Clock.Seconds(now - lastFrame);
                lastFrame = now;
                float want = run.Scoped ? scopeFov : hipFov;
                fov += (want - fov) * (float)(1 - Math.Exp(-Math.Max(0, dt) / 0.03));
                if (Math.Abs(fov - want) < 0.05f) fov = want;
            }

            if (run.Walk.Plan != null) { a.BeginRooms(fov, run.Yaw, run.Pitch, ref run.Walk, run.TargetCount > 0, ref run.Targets[0], colors); a.End3D(); }
            else a.Scene(run.Targets, run.TargetCount, run.Covers, run.CoverCount, run.Flash, fov, run.Yaw, run.Pitch, colors, run.Now, run.Walk.X);
            if (run.Run.Info.IsSpray && run.TargetCount > 0 && run.MarkCount > 0)
                recoil.Draw(a, u, run);
            float cx = u.W / 2, cy = u.H / 2;
            if (run.Scoped && zoom >= ScopeViewFrom)
            {
                float r = u.H * 0.44f;
                a.D2.OutsideCircle(cx, cy, r, Theme.Dark);
                a.D2.Rect(cx - r, cy - 0.5f, r - 14, 1, 0xC0000000);
                a.D2.Rect(cx + 14, cy - 0.5f, r - 14, 1, 0xC0000000);
                a.D2.Rect(cx - 0.5f, cy - r, 1, r - 14, 0xC0000000);
                a.D2.Rect(cx - 0.5f, cy + 14, 1, r - 14, 0xC0000000);
            }
            double spread = a.Settings.MovementCrosshair && !run.Walk.Exact && run.Run.Info.Walk > 0
                ? 2 + a.Settings.MovementGap * (run.Walk.Speed - Walker.Still) / (Walker.Full - Walker.Still) : 0;
            a.Crosshair(cx, cy, a.Settings.CrosshairSize, cross, spread, run.Scoped);
            if (a.Settings.HitMarker && state == State.Running && run.Now - lastHit < 0.13)
            {
                uint ink = Theme.Alpha(lastHead ? Theme.Warn : Theme.Text, (float)(1 - (run.Now - lastHit) / 0.13));
                for (int dx = -1; dx <= 1; dx += 2)
                    for (int dy = -1; dy <= 1; dy += 2)
                        u.Line(cx + dx * 9, cy + dy * 9, cx + dx * 14, cy + dy * 14, 2, ink);
            }

            if (run.Run.Info.IsBehind) SideMark(a, u);
            if (run.Walk.Arrow != 0) Side(u, run.Walk.Arrow);
            if (run.Flash.Cover > 0) DrawFlash(a, run.Flash);
            if (run.Run.ShotAt >= 0) ShotEdge(a, u, run.Now - run.Run.ShotAt);

            if (state == State.Running || state == State.Count || state == State.Paused) Hud(a, u);
            if (state == State.Running)
            {
                a.Stats.Add(Clock.Seconds(Clock.Now - begin) * 1000);
                if (run.Finished) Done(a);
                return;
            }
            if (state == State.Count) DrawCount(a, u);
            else if (state == State.Ready) ReadyPanel(a, u);
            else if (state == State.Paused) PausePanel(a, u);
        }

        void Count(App a)
        {
            // The view stays still, so nobody starts half turned away.
            double left = countSeconds - Clock.Seconds(a.Input.Now - countFrom);
            int tick = (int)Math.Ceiling(left);
            if (tick < lastTick && tick > 0) { lastTick = tick; a.Play(SoundId.Tick); }
            // Movement is forgotten until the start, but a key that is held down counts from then on
            InputEvent e;
            while (a.Input.TryRead(out e)) run.Hold(ref e);
            if (left > 0) return;
            lastFrame = a.Input.Now;
            fpsStart = Clock.Now;
            run.Start(lastFrame);
            if (!resumed && run.Run.Info.IsSmoke) a.Play(SoundId.Bloom);
            resumed = true;
            state = State.Running;
        }

        void Done(App a)
        {
            state = State.Done;
            a.Play(SoundId.Done);
            a.Input.Listen(null);
            RunRecord r = run.Finish(a.Input.PollingHz);
            Calm(false);
            onDone(r);
        }

        // ---- on top of the view ----

        /// <summary>The player was shot: the edge of the view turns warm for a moment and fades. Nothing in the middle changes.</summary>
        static void ShotEdge(App a, Ui u, double since)
        {
            const float strip = 5;
            const int strips = 22;
            float s = (float)(Math.Min(1, since / 0.08) * Math.Max(0, 1 - since / 0.9)) * 0.34f;
            if (s <= 0) return;
            for (int i = 0; i < strips; i++)
            {
                float f = 1 - i / (float)strips, d = i * strip;
                uint c = Theme.Alpha(Theme.Over, s * f * f);
                a.D2.Rect(d, d, u.W - 2 * d, strip, c);
                a.D2.Rect(d, u.H - d - strip, u.W - 2 * d, strip, c);
                a.D2.Rect(d, d + strip, strip, u.H - 2 * (d + strip), c);
                a.D2.Rect(u.W - d - strip, d + strip, strip, u.H - 2 * (d + strip), c);
            }
        }

        const string tooLate = " s too late";

        static string Lost(TryEnd e)
        {
            switch (e)
            {
                case TryEnd.TooSoon: return "Too soon";
                case TryEnd.Missed: return "Missed";
                case TryEnd.WrongShot: return "Nobody was there";
                case TryEnd.LeftAlone: return "Nobody came";
                case TryEnd.Body: return "Not the head";
                default: return "Too late";
            }
        }

        /// <summary>A small arrow beside the crosshair, on the side of an enemy that is out of view.</summary>
        void SideMark(App a, Ui u)
        {
            if (run.TargetCount == 0) return;
            double off = run.Targets[0].Yaw - run.Yaw;
            off -= 360 * Math.Round(off / 360);
            double edge = Math.Atan(Math.Tan(fov * Math.PI / 360) * u.W / u.H) * 180 / Math.PI;
            if (Math.Abs(off) < edge - run.Targets[0].RadiusDeg) return;
            Side(u, off < 0 ? -1 : 1);
        }

        static void Side(Ui u, int side)
        {
            float x = u.W / 2 + side * 96, y = u.H / 2;
            u.Line(x, y - 14, x + side * 12, y, 4, Theme.Accent);
            u.Line(x, y + 14, x + side * 12, y, 4, Theme.Accent);
        }

        // Avoid per-frame strings, including for the fractional speed and accuracy state.
        void SpeedMeter(App a, Ui u)
        {
            LiveWalk walk = run.Walk;
            float cx = u.W / 2, y = u.H - 62, left = cx - 93;
            bool needRun = walk.Walking && run.Run.Info.Id == "counter_strafe" && walk.Arrow != 0;
            if (a.Settings.SpeedMeter)
            {
                u.Round(left - 14, y - 10, 214, 55, 10, 0xD60C1114);
                uint col = walk.Exact ? Theme.Accent : Theme.Warn;
                u.Text(walk.Exact ? "Ready" : walk.Walking ? "Walking" : "Moving", left, y, Theme.Body, col, true);
                int speed = (int)Math.Round(walk.Speed * 100), n = Append(speed / 100, 1, 0);
                digits[n++] = '.';
                n = Append(speed % 100, 2, n);
                digits[n++] = ' '; digits[n++] = 'm'; digits[n++] = '/'; digits[n++] = 's';
                a.D2.Text(digits, n, cx + 93, y, Theme.Body, Theme.Text, TextAlign.Right, FontWeight.Regular);
                float tick = left + (float)(186 * Walker.Still / Walker.Full);
                u.Rect(left, y + 28, 186, 4, Theme.Hover);
                u.Rect(left, y + 28, tick - left, 4, 0xFF255B52);
                u.Rect(left, y + 28, (float)(186 * walk.Speed / Walker.Full), 4, col);
                u.Rect(tick - 1, y + 25, 2, 10, Theme.Text);
            }
            if (needRun && !a.Settings.HideMovementHints)
                u.Text(a.Settings.WalkByDefault ? "Hold your run key to build speed" : "Release your walk key to build speed",
                    cx, y - 43, Theme.Body, Theme.Warn, true, 0.5f);
        }

        void Hud(App a, Ui u)
        {
            if (a.Settings.ShowFps && state == State.Running)
            {
                long now = Clock.Now;
                double dt = Clock.Seconds(now - fpsStart);
                frameCount++;
                if (dt >= 0.35)
                {
                    fps = (int)Math.Round(frameCount / dt);
                    fpsStart = now; frameCount = 0;
                }
                if (fps > 0)
                {
                    int at = Append(fps, 1, 0);
                    digits[at++] = ' '; digits[at++] = 'F'; digits[at++] = 'P'; digits[at++] = 'S';
                    a.D2.Text(digits, at, u.W - 22, 18, Theme.Body, Theme.Muted, TextAlign.Right, FontWeight.Regular);
                }
            }
            // Digits go into a reused buffer, so no strings are made.
            // Fights are counted, not the enemies in them.
            int n = 0, each = Math.Max(1, Math.Max(run.Run.Info.Fight, run.Run.Info.Magazine)), rounds = run.Run.Info.Rounds / each;
            if (run.Run.Info.Sequences > 0)
            {
                n = Append(Math.Min(run.Run.Info.Sequences, RoundView.Sequence(run.Run) + 1), 1, n);
                digits[n++] = ' '; digits[n++] = '/'; digits[n++] = ' ';
                n = Append(run.Run.Info.Sequences, 1, n);
            }
            else if (rounds > 0)
            {
                n = Append(Math.Min(rounds, run.Run.RoundsDone / each + 1), 1, n);
                if (run.Run.Info.Lives == 0)
                {
                    digits[n++] = ' '; digits[n++] = '/'; digits[n++] = ' ';
                    n = Append(rounds, 1, n);
                }
            }
            else
            {
                int left = (int)Math.Ceiling(run.TimeLeft - 1e-9);
                n = Append(left / 60, 1, n);
                digits[n++] = ':';
                n = Append(left % 60, 2, n);
            }
            float cx = u.W / 2;
            bool timer = !a.Settings.HideClock, showScore = !spec.Blind && !a.Settings.HideScore;
            if (timer) a.D2.Text(digits, n, showScore ? cx - 16 : cx, 18, Theme.Lead, Theme.Text, showScore ? TextAlign.Right : TextAlign.Center, FontWeight.Semibold);
            if (spec.Blind)
            {
                // What comes now may be known; which sensitivity it is may not.
                if (run.Run.Current != run.Run.Info) u.Text(run.Run.Current.Name, cx, 46, Theme.Small, Theme.Muted, false, 0.5f);
                return;
            }
            double score = run.Run.LiveScore;
            n = Append(run.Run.Info.ScoreRule == ScoreRule.Count ? RoundView.Hits(score) : (int)Math.Round(score), 1, 0);
            if (showScore) a.D2.Text(digits, n, timer ? cx + 16 : cx, 18, Theme.Lead, Theme.Accent, timer ? TextAlign.Left : TextAlign.Center, FontWeight.Semibold);
            if (spec.Race != null && !a.Settings.HideRace) RaceNumber(a, score);
            if (run.Run.Info.Walk > 0 && state == State.Running) SpeedMeter(a, u);
            // Lives: a dot for each one left, a ring for each one lost
            int lives = run.Run.Info.Lives, lost = lives > 0 ? run.Run.RoundsDone - RoundView.Hits(score) : 0;
            for (int i = 0; i < lives; i++) if (i < lives - lost) u.Circle(cx + (i - (lives - 1) / 2f) * 18, 56, 5, Theme.Text); else u.Ring(cx + (i - (lives - 1) / 2f) * 18, 56, 5, 1.5f, Theme.Muted);
            if (run.Run.Info.Sequences > 0)
            {
                // Between two sequences only
                if (run.TargetCount == 0 && run.Run.RoundsDone > 0 && run.Run.LastEnd != TryEnd.Hit)
                    u.Text(run.Run.LastEnd == TryEnd.WrongShot ? "Another one was next" : "Too late", cx, u.H * 0.68f, Theme.Title, Theme.Over, true, 0.5f);
                return;
            }
            if ((run.Run.Info.ScoreRule != ScoreRule.Reaction && !run.Run.Info.IsFlash && !run.Run.Info.IsPeek && run.Run.Info.Walk == 0) || run.Run.RoundsDone == 0) return;
            // Stays until the next round is over: anything else that changes on the screen could be taken for the signal.
            TryEnd last = run.Run.LastEnd;
            if (run.Run.Info.Walk > 0 && a.Settings.HideMovementHints) return;
            if (run.Run.Info.Fight > 0 && last != TryEnd.Shot) return;       // nothing to read in the middle of a fight
            if (last == TryEnd.Shot && run.Run.LastLateMs >= 5)
            {
                // "0.12 s too late"
                int late = (int)Math.Round(run.Run.LastLateMs / 10);
                n = Append(late / 100, 1, 0);
                digits[n++] = '.';
                n = Append(late % 100, 2, n);
                for (int i = 0; i < tooLate.Length; i++) digits[n++] = tooLate[i];
                a.D2.Text(digits, n, cx, u.H * 0.68f, Theme.Title, Theme.Over, TextAlign.Center, FontWeight.Semibold);
                return;
            }
            if (last != TryEnd.Hit) { u.Text(run.Run.Info.HasFriends && last == TryEnd.LeftAlone ? "Right, a friend" : run.Run.Info.HasFriends && last == TryEnd.WrongShot ? "That was a friend" : run.Walk.MovedShot && last == TryEnd.Missed ? "Still moving" : run.Run.Info.Walk > 0 && last == TryEnd.Shot ? "They shot first" : Lost(last), cx, u.H * 0.68f, Theme.Title, last == TryEnd.LeftAlone ? Theme.Text : Theme.Over, true, 0.5f); return; }
            n = Append((int)Math.Round(run.Run.LastMs), 1, 0);
            digits[n++] = ' '; digits[n++] = 'm'; digits[n++] = 's';
            a.D2.Text(digits, n, cx, u.H * 0.68f, Theme.Title, Theme.Text, TextAlign.Center, FontWeight.Semibold);
        }

        /// <summary>Beside the score: how far ahead or behind, once a second. Nothing before both runs have a score.</summary>
        void RaceNumber(App a, double score)
        {
            int second = (int)run.Now;
            if (second > raceSecond) { raceSecond = second; ahead = spec.Race.Ahead(run.Run.Info, score, second); }
            if (raceSecond == 0 || (run.Run.Info.ScoreRule == ScoreRule.Reaction && (score <= 0 || Course.At(spec.Race.Points, raceSecond) == 0))) return;
            digits[0] = ahead < 0 ? '-' : '+';
            a.D2.Text(digits, Append(Math.Abs(ahead), 1, 1), a.U.W / 2 + 16, 44, Theme.Body, ahead < 0 ? Theme.Muted : Theme.Text, TextAlign.Left, FontWeight.Regular);
        }

        int Append(int v, int minDigits, int at)
        {
            if (v < 0) v = 0;
            int len = 1;
            for (int t = v; t >= 10; t /= 10) len++;
            if (len < minDigits) len = minDigits;
            for (int i = len - 1; i >= 0; i--) { digits[at + i] = (char)('0' + v % 10); v /= 10; }
            return at + len;
        }

        void DrawCount(App a, Ui u)
        {
            int n = Append(Math.Min(countSeconds, Math.Max(1, lastTick)), 1, 0);
            a.D2.Text(digits, n, u.W / 2, u.H * 0.22f, 90, Theme.Text, TextAlign.Center, FontWeight.Semibold);
            if (a.Settings.HideHints) return;
            string hint = RoundView.Hint(run.Run.Info);
            if (hint != null) u.Text(hint, u.W / 2, u.H * 0.68f, Theme.Body, Theme.Text, false, 0.5f);
        }

        /// <summary>With an edge where the drill has a wall of nearly the same colour behind it.</summary>
        void Panel(Ui u, float x, float y, float w, float h)
        {
            if (run.Run.Info.Walk > 0 && (run.CoverCount > 0 || run.Walk.Plan != null)) u.Border(x, y, w, h, Theme.RoundPanel, Theme.Faint, Theme.Panel);
            else u.Round(x, y, w, h, Theme.RoundPanel, Theme.Panel);
        }

        void PausePanel(App a, Ui u)
        {
            u.Rect(0, 0, u.W, u.H, Theme.Shade);
            float w = 340, x = (u.W - w) / 2, y = u.H / 2 - 128;
            Panel(u, x, y, w, 256);
            u.Text("Paused", x + 32, y + 26, Theme.Title, Theme.Text, true);
            if (spec.Step != null) u.Text(spec.Step, x + w - 32, y + 35, Theme.Small, Theme.Muted, false, 1);
            if (u.Button("Continue", x + 32, y + 80, w - 64, Theme.Big, Kind.Primary) || u.In.Enter || u.In.Escape) { BeginCount(a); return; }
            if (u.Button("Start again", x + 32, y + 140, w - 64, Theme.Mid, Kind.Normal))
            {
                resumed = false;
                spec.Seed = spec.Blind ? SensTestPlan.Again(spec.Seed) : spec.Daily ? spec.Seed : a.NextSeed();
                Prepare(a);
                BeginCount(a);
                return;
            }
            if (u.Button("Settings", x + 32, y + 192, 134, Theme.Mid, Kind.Normal) || u.In.Destination == 9 || u.In.Destination == 10)
            { EditView(a, u.In.Destination == 9); return; }
            if (u.Button(spec.Step != null ? "Stop here" : "Quit", x + 174, y + 192, 134, Theme.Mid, Kind.Quiet)) onQuit();
        }

        void EditView(App a, bool sight)
        {
            a.Go(new SettingsScreen { Tab = !sight && run.Run.Info.IsSpray ? 7 : 4, ReturnTo = delegate { a.Go(this); } });
        }

        void ReadyPanel(App a, Ui u)
        {
            u.Rect(0, 0, u.W, u.H, Theme.Shade);
            if (!moveKeys.Waiting && (u.Button(run.Run.Info.IsSpray ? "Recoil" : "Crosshair", u.W - 164, 24, 138, Theme.Mid, Kind.Normal) || u.In.Destination == 9 || u.In.Destination == 10))
            { EditView(a, u.In.Destination == 9); return; }
            ScenarioInfo info = run.Run.Info;
            OpticInfo optic = Optics.Get(a.P.Game, spec.Options.OpticId);
            const float w = 560, pad = 36;
            bool byCount = info.Rounds > 0;
            float blurb = u.ParaH(info.Blurb, w - 2 * pad, Theme.Body);
            const string soft = "Bright flashes are at least 4 seconds apart. If your eyes are sensitive to light, use the darker flash or skip this drill.";
            float note = info.IsFlash ? u.ParaH(soft, w - 2 * pad, Theme.Small) + 60 : 0;
            float h = 398 + note + blurb + (info.Walk > 0 ? 48 : 0) + (optic != null ? 58 : 0) - (info.CanAdapt ? 0 : 48);
            float x = (u.W - w) / 2, y = (u.H - h) / 2, r = x + w - pad;
            Panel(u, x, y, w, h);
            x += pad;
            u.Text(info.Name, x, y + 28, Theme.Title, Theme.Text, true);
            RunSummary best = a.Best(info.Id);
            if (best != null && !a.Settings.HideBestScores) u.Text("Best " + RoundView.Score(info, best), r, y + 38, Theme.Small, Theme.Muted, false, 1);
            u.Para(info.Blurb, x, y + 68, w - 2 * pad, Theme.Body, Theme.Muted);

            float ry = y + 112 + blurb;
            bool changed = false;
            u.TextMid("Length", x, ry, Theme.Body, Theme.Text);
            if (byCount) u.TextMid(RoundView.Length(info, 0) + ", about " + Num.F(info.DefaultSeconds, 0) + " s", r, ry, Theme.Body, Theme.Muted, false, 1);
            else
            {
                int li = spec.Seconds <= 30 ? 0 : spec.Seconds <= 60 ? 1 : 2;
                int ln = u.Segments(new string[] { "30 s", "60 s", "2 min" }, li, r - 220, ry - 16, 220, Theme.Low);
                if (ln != li) { spec.Seconds = ln == 0 ? 30 : ln == 1 ? 60 : 120; a.RunSeconds = spec.Seconds; changed = true; }
            }
            if (info.CanAdapt)
            {
                ry += 48;
                u.TextMid("Adaptive", x, ry, Theme.Body, Theme.Text);
                u.TextMid("gets harder or easier as you play", x + 76, ry, Theme.Small, Theme.Faint);
                bool ad = u.Toggle("adaptive", spec.Options.Adaptive, r - 44, ry - 12);
                if (ad != spec.Options.Adaptive) { spec.Options.Adaptive = a.Adaptive = ad; spec.Options.StartDifficulty = ad ? a.StartDifficulty(info.Id) : 1; changed = true; }
            }

            if (info.IsFlash)
            {
                ry += 48;
                u.TextMid("Darker flash", x, ry, Theme.Body, Theme.Text);
                bool dark = u.Toggle("darkflash", a.Settings.DarkFlash, r - 44, ry - 12);
                if (dark != a.Settings.DarkFlash) { a.Settings.DarkFlash = dark; a.SaveSettings(); }
                u.Para(soft, x, ry + 20, w - 2 * pad, Theme.Small, Theme.Muted);
                ry += note - 48;
            }

            if (info.Walk > 0) { ry += 48; moveKeys.Draw(a, u, x, ry, r, info.Walk > 1); }

            ry += 48;
            u.TextMid("Targets", x, ry, Theme.Body, Theme.Text);
            if (u.Button("Change", r - 84, ry - 16, 84, Theme.Low, Kind.Normal))
            {
                PlayScreen self = this;
                a.Go(new TargetScreen(delegate { spec.Options.Style = a.P.Style; a.Go(self); }));
                return;
            }
            u.TextMid(u.Fit(a.StyleText(spec.Options.Style), 280, Theme.Body), r - 100, ry, Theme.Body, Theme.Muted, false, 1);

            ry += 48;
            u.TextMid("Scope", x, ry, Theme.Body, Theme.Text);
            string id = OpticPicker(a, u, spec.Options.OpticId, !info.IsScoped, r, ry);
            if (id != spec.Options.OpticId) { spec.Options.OpticId = id; a.LastOptic = id; changed = true; scopeText = null; }
            if (optic != null)
            {
                ry += 46;
                float lw = 300;
                string label = optic.SettingLabel + (optic.Approximate ? ", approximate" : "");
                u.TextMid(u.Fit(label, lw, Theme.Small), x, ry, Theme.Small, Theme.Muted);
                if (scopeText == null) scopeText = Num.Short(RunSession.ScopeSetting(a.P, optic.Id), 3);
                if (u.Field("scopeSens", ref scopeText, r - 100, ry - 16, 100, Theme.Low, 7, "", true))
                {
                    double v;
                    if (Num.TryParse(scopeText, out v) && v >= optic.SettingMin && v <= optic.SettingMax)
                    {
                        a.P.ScopeSens[RunSession.ScopeKey(a.P.Game, optic.Id)] = v;
                        a.SaveProfile();
                        string keep = scopeText;
                        Prepare(a);
                        scopeText = keep;
                    }
                }
            }

            string why = info.IsWarmup ? "Warm-up, not ranked." : spec.Options.Adaptive ? "Not ranked, because the difficulty changes."
                : spec.Options.Style.ChangesDifficulty ? "Not ranked, because target size or speed is changed."
                : info.ShootsBack && spec.Options.HoldFire ? "Not ranked, because enemies don't shoot back (Settings)."
                : !byCount && spec.Seconds != info.DefaultSeconds ? "Not ranked. Only " + Num.Short(info.DefaultSeconds, 0) + " s runs count for the leaderboard." : null;
            if (why != null) u.Text(why, x, y + h - 114, Theme.Small, Theme.Faint);
            else if (info.Walk > 0)
            {
                string key = AppWindow.KeyName(a.Settings.MoveKeys[4]);
                string tip = a.Settings.WalkByDefault ? " to run. Release to walk quietly." : " to walk quietly. Release to run.";
                u.Text(u.Fit("Hold " + key + tip, r - x, Theme.Small), x, y + h - 114, Theme.Small, Theme.Muted);
            }
            if (changed) { Prepare(a); }
            bool start = u.Button("Start", x, y + h - 84, 200, Theme.Big, Kind.Primary) || (u.In.Enter && !u.HasFocus);
            if (u.Button("Back", x + 212, y + h - 84, 100, Theme.Big, Kind.Quiet) || u.In.Escape) { onQuit(); return; }
            if (best == null) u.TextMid("Esc pauses", r, y + h - 60, Theme.Small, Theme.Faint, false, 1);
            else if (u.Button("Race your best", r - 140, y + h - 84, 140, Theme.Big, Kind.Quiet)) { a.Go(new RaceScreen(Race.Own(info.Id, best), onQuit)); return; }
            InexactNote(a, u, u.W / 2, y + h + 18, 0.5f);
            if (start) BeginCount(a);
        }

        /// <summary>Before a round, never during one.</summary>
        public static void InexactNote(App a, Ui u, float x, float y, float align)
        {
            if (a.Input != null && a.Input.Inexact) u.Text("This device doesn't report raw mouse movement, so results may be less exact.", x, y, Theme.Small, Theme.Warn, false, align);
        }

        static void Arrow(Ui u, float x, float cy, float d)
        {
            u.Line(x + d, cy - 6, x, cy, 2, Theme.Muted);
            u.Line(x, cy, x + d, cy + 6, 2, Theme.Muted);
        }

        /// <summary>Steps through the game's optics with two arrows. Null = no scope.</summary>
        public static string OpticPicker(App a, Ui u, string id, bool allowNone, float right, float cy)
        {
            System.Collections.Generic.IList<OpticInfo> all = Optics.For(a.P.Game);
            int i = -1;
            for (int k = 0; k < all.Count; k++) if (all[k].Id == id) i = k;
            int min = allowNone ? -1 : 0;
            if (i < min) i = min;
            float w = 270, x = right - w;
            u.Round(x, cy - 16, w, Theme.Low, Theme.RoundControl, Theme.Raised);
            if (u.Button("", x, cy - 16, 34, Theme.Low, Kind.Quiet)) i = i <= min ? all.Count - 1 : i - 1;
            if (u.Button("", right - 34, cy - 16, 34, Theme.Low, Kind.Quiet)) i = i >= all.Count - 1 ? min : i + 1;
            Arrow(u, x + 14, cy, 6);
            Arrow(u, right - 14, cy, -6);
            u.TextMid(u.Fit(i < 0 ? "Off" : all[i].Name, w - 76, Theme.Body), x + w / 2, cy, Theme.Body, i < 0 ? Theme.Muted : Theme.Text, false, 0.5f);
            return i < 0 ? null : all[i].Id;
        }
    }
}
