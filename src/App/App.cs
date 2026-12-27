// The running program: window, input, data, the current screen and the frame loop.
using System;
using System.Collections.Generic;
using System.Runtime;
using System.Threading;
using AimTrainer.Core;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    /// <summary>Where aim input and time come from: the real mouse, or a made-up player in the self test.</summary>
    public interface IAimInput
    {
        bool TryRead(out InputEvent e);
        void Clear();
        /// <summary>Movement keys to report from now on, as scan codes; null = none.</summary>
        void Listen(int[] keys);
        long Now { get; }
        double PollingHz { get; }
        /// <summary>The device reports positions, not movement (remote desktop, some virtual machines, tablets).</summary>
        bool Inexact { get; }
    }

    public sealed class RealInput : IAimInput
    {
        public readonly RawMouse Mouse;
        public RealInput(RawMouse m) { Mouse = m; }
        public bool TryRead(out InputEvent e) { return Mouse.TryRead(out e); }
        public void Clear() { Mouse.Clear(); }
        public void Listen(int[] keys) { Mouse.Listen(keys); }
        public long Now { get { return Clock.Now; } }
        public double PollingHz { get { return Mouse.MeasuredHz; } }
        public bool Inexact { get { return Mouse.AbsoluteDevice; } }
    }

    public abstract class Screen
    {
        public virtual void Enter(App a) { }
        public virtual void Leave(App a) { }
        public abstract void Draw(App a, Ui u);
        /// <summary>The mouse aims instead of pointing.</summary>
        public virtual bool Aiming { get { return false; } }
        /// <summary>Draws its own background over the whole window.</summary>
        public virtual bool FullView { get { return false; } }
    }

    /// <summary>One background thread, so saving and analysing never hold up a frame. Results come back in Pump.</summary>
    public sealed class Worker : IDisposable
    {
        sealed class Job { public Func<object> Work; public Action<object, Exception> Done; public object Result; public Exception Error; }
        readonly Queue<Job> todo = new Queue<Job>(), done = new Queue<Job>();
        readonly Thread thread;
        int open;
        bool stop;

        public Worker()
        {
            thread = new Thread(Loop);
            thread.IsBackground = true;
            thread.Name = "Worker";
            thread.Priority = ThreadPriority.BelowNormal;
            thread.Start();
        }

        /// <summary>Jobs run in order. onDone runs on the main thread; its exception is null on success.</summary>
        public void Post(Func<object> work, Action<object, Exception> onDone)
        {
            Job j = new Job();
            j.Work = work; j.Done = onDone;
            open++;
            lock (todo) { todo.Enqueue(j); Monitor.Pulse(todo); }
        }

        void Loop()
        {
            while (true)
            {
                Job j;
                lock (todo)
                {
                    while (todo.Count == 0 && !stop) Monitor.Wait(todo);
                    if (todo.Count == 0) return;
                    j = todo.Dequeue();
                }
                try { j.Result = j.Work(); }
                catch (Exception e) { j.Error = e; }
                lock (done) done.Enqueue(j);
            }
        }

        public bool Idle { get { return open == 0; } }

        public void Pump()
        {
            if (open == 0) return;
            while (true)
            {
                Job j;
                lock (done) { if (done.Count == 0) return; j = done.Dequeue(); }
                open--;
                if (j.Done != null) j.Done(j.Result, j.Error);
                else if (j.Error != null) throw new InvalidOperationException("Background work failed", j.Error);
            }
        }

        public void WaitIdle()
        {
            while (open > 0) { Pump(); if (open > 0) Thread.Sleep(1); }
        }

        /// <summary>Finishes what was already asked for, so nothing played is lost on exit.</summary>
        public void Dispose()
        {
            lock (todo) { stop = true; Monitor.Pulse(todo); }
            thread.Join(15000);
        }
    }

    public sealed partial class App : IDisposable
    {
        public AppWindow Win;
        public RawMouse Mouse;
        public Sound Snd;
        public Draw2D D2;
        public Draw3D D3;
        public IAimInput Input;
        public readonly Ui U = new Ui();
        public readonly Worker Work = new Worker();
        public Store Data;
        public AppSettings Settings;
        public List<Profile> Profiles = new List<Profile>();
        public Profile P;
        public Screen Current;
        public bool Quit;
        double shownAt;
        /// <summary>Hidden run for pictures and tests: nothing outside this process is touched.</summary>
        public bool Headless;
        /// <summary>One line at the bottom, for things like a failed save.</summary>
        public string Notice;
        double noticeUntil;
        public double Time;
        public readonly FrameLimiter Limiter = new FrameLimiter();
        public int PixelW = 1280, PixelH = 720;
        public readonly PlayStats Stats = new PlayStats();

        public App(AppWindow win, bool headless)
        {
            Win = win;
            Headless = headless;
            D2 = new Draw2D();
            D3 = new Draw3D();
            U.D = D2;
        }

        public void OpenData(string dir)
        {
            Data = new Store(dir);
            Settings = Data.LoadSettings();
            Profiles = Data.LoadProfiles();
            P = null;
            foreach (Profile p in Profiles) if (p.Id == Settings.LastProfileId) P = p;
            if (P == null && Profiles.Count == 1) P = Profiles[0];
            OwnDrills.Names(P);
            if (Data.LoadWarnings != null && Data.LoadWarnings.Count > 0) Tell(Data.LoadWarnings[0]);
        }

        public double Cm360 { get { return P == null ? 0 : Games.Cm360(P.Game, P.Sens, P.Dpi); } }

        public Screen StartScreen()
        {
            if (P != null && P.SettingsConfirmed) return new HomeScreen();
            if (P == null && Profiles.Count > 1) return new ProfilesScreen();
            return new SetupScreen(P);
        }

        public void Go(Screen s)
        {
            find = null;
            if (s is HomeScreen || s is ProfilesScreen) trail.Clear();
            if (Current != null) Current.Leave(this);
            U.Focus(null);
            U.ForgetHover();
            shownAt = Time;
            Current = s;
            if (s != null) s.Enter(this);
        }

        public void Home() { Go(StartScreen()); }

        public void Start()
        {
            Screen s = StartScreen();
            if (s is HomeScreen && Settings.StartPage == 1) s = new LibraryScreen();
            else if (s is HomeScreen && Settings.StartPage == 2) s = new ProgressScreen(null);
            Go(s);
        }

        public void Use(Profile p)
        {
            trail.Clear();
            P = p;
            OwnDrills.Names(p);
            Settings.LastProfileId = p.Id;
            SaveSettings();
            ConnectOnline();
        }

        public void Tell(string text) { Notice = text; noticeUntil = Time + 7; }

        public void SaveSettings()
        {
            try { Data.SaveSettings(Settings); }
            catch (Exception e) { Tell("Settings could not be saved: " + e.Message); }
        }

        public void Play(SoundId id)
        {
            if (Snd == null) return;
            if (id == SoundId.Head && Settings.DisableHeadCue) id = SoundId.Hit;
            double level = id == SoundId.Hit || id == SoundId.Head ? Settings.HitVolume
                : id == SoundId.Miss ? Settings.MissVolume : id == SoundId.Flash ? Settings.FlashVolume : Settings.EffectsVolume;
            Snd.Play(id, Settings.Volume * level, Settings.ClassicSounds);
        }

        public void ApplyVideo()
        {
            if (Headless) return;
            Win.Fullscreen = Settings.Fullscreen;
            if (Win.Fullscreen != Settings.Fullscreen)
            {
                Settings.Fullscreen = Win.Fullscreen;
                Tell("Could not switch display mode. The previous mode is still active.");
            }
            Win.SetVsync(Settings.Vsync);
        }

        internal void SetDisplayMode(bool borderless)
        {
            if (Settings.Fullscreen == borderless) return;
            Settings.Fullscreen = borderless;
            ApplyVideo();
            if (Settings.Fullscreen == borderless) SaveSettings();
        }

        // ---- loop ----

        /// <summary>Runs until the window is closed.</summary>
        public void Loop()
        {
            ApplyVideo();
            Win.Show();
            long begin = Clock.Now;
            while (!Quit && !Win.CloseRequested)
            {
                bool aiming = Current != null && Current.Aiming;
                // Menus do not need hundreds of frames a second.
                Limiter.Cap = Win.Focused ? (aiming ? Settings.FrameCap : Settings.MenuLimit) : 30;
                Limiter.Wait();
                Win.Pump();
                Mouse.Active = Win.Focused;
                double time = Clock.Seconds(Clock.Now - begin);
                U.Step = (float)Math.Max(0.0001, Math.Min(0.1, time - Time));
                Time = time;
                ReadInput();
                if (Win.Minimized) { Thread.Sleep(10); if (aiming) Current.Draw(this, U); U.In.ClearEdges(); Work.Pump(); continue; }
                PixelW = Win.Width; PixelH = Win.Height;
                Frame();
                if (Current != null && Current.Aiming != Win.MouseCaptured && Win.Focused) Win.CaptureMouse(Current.Aiming);
                // A settings click can resize the surface in the middle of drawing the menu.
                if (PixelW == Win.Width && PixelH == Win.Height) Win.Swap();
            }
            if (Current != null) Current.Leave(this);
            Work.WaitIdle(); // a run that was just finished still has to be written
        }

        internal void ReadInput()
        {
            UiInput i = U.In;
            i.ClearEdges();
            float s = Ui.ScaleFor(Win.Width, Win.Height);
            i.MouseX = Win.MouseX / s; i.MouseY = Win.MouseY / s;
            i.Pressed = Win.MousePressed; i.Released = Win.MouseReleased; i.Down = Win.MouseDown;
            i.Wheel = Win.WheelDelta / 120f;
            i.Escape = Win.MouseBack && Current != null && !Current.Aiming && !(Current is PlayScreen);
            KeyEvent k;
            while (Win.TryReadKey(out k))
            {
                if (!k.Down) continue;
                // Consume repeats and the scan code too. Alt+Enter must never start or resume a drill.
                if ((k.VirtualKey == 0x7A && !k.Ctrl && !k.Alt) || (k.VirtualKey == 0x0D && k.Alt))
                {
                    if (!k.Repeat && (Win.Focused || Headless)) SetDisplayMode(!Settings.Fullscreen);
                    continue;
                }
                if (k.Alt && k.VirtualKey == 0x09) continue;
                if (!k.Repeat) i.Scan = k.Scan;
                if (k.Ctrl)
                {
                    if (k.VirtualKey == 0x56) i.Paste = true;
                    if (k.VirtualKey == 0x41) i.SelectAll = true;
                    if (!k.Repeat)
                    {
                        if (k.VirtualKey == 0x4B) i.Find = true;
                        if (k.VirtualKey == 0x46) i.Search = true;
                        if (k.VirtualKey == 0x44) i.Bookmark = true;
                        if (k.VirtualKey == 0x09) { if (k.Shift) i.PreviousTab = true; else i.NextTab = true; }
                        if (k.VirtualKey >= 0x31 && k.VirtualKey <= 0x39) i.Destination = k.VirtualKey - 0x30;
                        if (k.VirtualKey == 0xBC) i.Destination = 10;
                    }
                    continue;
                }
                switch (k.VirtualKey)
                {
                    case 0x08: i.Backspace = true; break;
                    case 0x0D: if (!k.Repeat) i.Enter = true; break;
                    case 0x1B: if (!k.Repeat) i.Escape = true; break;
                    case 0x09: i.Tab = true; break;
                    case 0x25: i.Left = true; break;
                    case 0x26: i.Up = true; break;
                    case 0x27: i.Right = true; break;
                    case 0x28: i.DownArrow = true; break;
                    case 0x20: if (!k.Repeat) i.Space = true; break;
                }
                if (k.Char != '\0') i.Typed.Append(k.Char);
            }
            if (i.Paste) i.Typed.Append(Win.GetClipboardText().Replace("\r", "").Replace("\n", ""));
        }

        /// <summary>Draws one frame into whatever target is bound.</summary>
        public void Frame()
        {
            Work.Pump();
            U.Time = Time;
            U.Begin(PixelW, PixelH);
            Theme.Apply(Settings);
            Screen s = Current;
            if (!s.FullView) Gl.Clear(Theme.Bg);
            D2.Begin(PixelW, PixelH, U.S);
            if (s.FullView || s.Aiming || !MenuPage(s)) s.Draw(this, U);
            else MenuFrame(s);
            U.DrawTooltip();
            // A new page appears softly. Never while aiming.
            double age = Time - shownAt;
            if (!Headless && !Theme.Reduced && !s.Aiming && s == Current && age < 0.12) U.Rect(0, 0, U.W, U.H, Theme.Alpha(Theme.Bg, (float)(1 - age / 0.12)));
            if (Notice != null && !s.Aiming)
            {
                if (Time > noticeUntil) Notice = null;
                else
                {
                    string t = U.Fit(Notice, 900, Theme.Body);
                    float w = U.TextW(t, Theme.Body, false) + 36;
                    U.Border((U.W - w) / 2, U.H - 52, w, 36, Theme.RoundControl, Theme.Line, Theme.Raised);
                    U.TextMid(t, U.W / 2, U.H - 34, Theme.Body, Theme.Text, false, 0.5f);
                }
            }
            U.End();
            D2.End();
        }

        /// <summary>The 3D part of a frame. Call from Draw; 2D drawing goes on on top.</summary>
        public void Begin3D(float vfov, double yaw, double pitch, double eyeX = 0)
        {
            D2.End();
            D3.Begin(PixelW, PixelH, vfov, (float)yaw, (float)pitch);
            D3.Room(Theme.RoomFloor, Theme.RoomWall, Theme.RoomGrid, (float)eyeX);
        }

        /// <summary>The same for the drill with rooms; the enemy is part of it, because walls can stand in front of them.</summary>
        public void BeginRooms(float vfov, double yaw, double pitch, ref LiveWalk w, bool enemy, ref LiveTarget who, SceneColors c)
        {
            D2.End();
            D3.Begin(PixelW, PixelH, vfov, (float)yaw, (float)pitch);
            D3.Rooms(ref w, Theme.RoomFloor, Theme.RoomWall, Theme.RoomGrid, enemy, ref who, c.Color, c.Outline, c.OutlineColor);
        }

        public void End3D()
        {
            D3.End();
            D2.Begin(PixelW, PixelH, U.S);
        }

        public void Dispose()
        {
            Work.Dispose();
            CloseOnline();
            Limiter.Dispose();
            if (Snd != null) Snd.Dispose();
            if (Mouse != null) Mouse.Dispose();
            D3.Dispose();
            D2.Dispose();
            Win.Dispose();
        }
    }

    /// <summary>Frame times and allocations of the play loop, for the self test.</summary>
    public sealed class PlayStats
    {
        public readonly float[] Ms = new float[200000];
        public int Frames;
        public void Add(double ms) { if (Frames < Ms.Length) Ms[Frames++] = (float)ms; }
    }
}
