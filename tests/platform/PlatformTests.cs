// Checks the platform layer without showing a window, taking focus, or touching the cursor or the clipboard.
// Run: python toolbox/build.py --platform-tests. Pictures go to build/platform.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using AimTrainer.Core;
using AimTrainer.Platform;

static class PlatformTests
{
    const uint White = 0xFFFFFFFF, Black = 0xFF000000;
    const double Deg = Math.PI / 180;
    static int failed;
    static string outDir;

    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? "  (" + detail + ")" : ""));
        if (!ok) failed++;
    }

    static string F(string format, params object[] args) { return string.Format(CultureInfo.InvariantCulture, format, args); }

    static int Main(string[] args)
    {
        outDir = args.Length > 0 ? args[0] : Path.Combine("build", "platform");
        AppDomain.MonitoringIsEnabled = true;
        Run("ring order", RingOrder);
        Run("ring overflow", RingOverflow);
        Run("report rate", ReportRate);
        Run("absolute devices", AbsoluteDevices);
        Run("raw mouse thread", RawMouseThread);
        Run("frame limiter", Limiter);
        Run("sound", Sounds);
        AppWindow window = null;
        try
        {
            window = new AppWindow("AimTrainer platform tests", true);
            Console.WriteLine("     " + Gl.Renderer + ", OpenGL " + Gl.Version);
            AppWindow w = window;
            Run("window", delegate { Window(w); });
            using (Draw2D d2 = new Draw2D())
            using (Draw3D d3 = new Draw3D())
            {
                Run("direction", delegate { DirectionSigns(d3); });
                Run("shapes", delegate { Shapes(d3); });
                Run("bodies", delegate { Bodies(d3); });
                Run("outline", delegate { Outlines(d3); });
                Run("occluder", delegate { Occluders(d3); });
                Run("rooms", delegate { RoomPictures(d3); });
                Run("2D shapes", delegate { Flat(d2); });
                Run("text", delegate { TextMeasure(d2); });
                Run("pictures", delegate { Pictures(d2, d3); });
                Run("load", delegate { Load(d2, d3); });
            }
            Run("window stays hidden", delegate
            {
                Check("window stays hidden", Native.IsWindowVisible(w.Handle) == 0 && Native.GetForegroundWindow() != w.Handle && !w.MouseCaptured, "");
            });
        }
        catch (PlatformException e) { Check("OpenGL", false, e.Message); }
        finally { if (window != null) window.Dispose(); }
        Console.WriteLine(failed == 0 ? "All platform tests passed" : failed + " FAILED");
        return failed == 0 ? 0 : 1;
    }

    static void Run(string name, Action test)
    {
        try { test(); }
        catch (Exception e) { Check(name, false, e.ToString()); }
    }

    // ---- input ----

    static void RingOrder()
    {
        // The writer waits when the ring is full, so every event must arrive once and in order.
        const int Total = 5000000;
        MouseRing ring = new MouseRing(65536);
        Thread writer = new Thread(delegate()
        {
            InputEvent e = new InputEvent();
            for (int i = 0; i < Total; )
            {
                e.Qpc = i; e.Dx = i; e.Dy = ~i; e.Wheel = i * 7;
                if (ring.Write(ref e)) i++; else Thread.SpinWait(50);
            }
        });
        writer.Start();
        int next = 0, bad = 0;
        InputEvent r;
        while (next < Total)
        {
            bool done = !writer.IsAlive;
            if (!ring.TryRead(out r)) { if (done) break; continue; }
            if (r.Qpc != next || r.Dx != next || r.Dy != ~next || r.Wheel != unchecked(next * 7)) bad++;
            next++;
        }
        writer.Join();
        Check("ring keeps order across threads", bad == 0 && next == Total && !ring.TryRead(out r), F("{0} events, {1} wrong", next, bad));
    }

    static void RingOverflow()
    {
        MouseRing ring = new MouseRing(65536);
        InputEvent e = new InputEvent();
        for (int i = 0; i < 70000; i++) { e.Dx = i; ring.Write(ref e); }
        int n = 0, bad = 0;
        while (ring.TryRead(out e)) { if (e.Dx != n) bad++; n++; }
        Check("full ring drops the newest and counts them", n == 65536 && bad == 0 && ring.Dropped == 70000 - 65536, F("read {0}, dropped {1}", n, ring.Dropped));
        ring.Write(ref e);
        ring.Clear();
        Check("Clear empties the ring", !ring.TryRead(out e), "");

        // A writer that never waits, against a slow reader: gaps are fine, wrong order or torn events are not.
        ring = new MouseRing(1024);
        const int Total = 3000000;
        int written = 0;
        Thread writer = new Thread(delegate()
        {
            InputEvent w = new InputEvent();
            for (int i = 1; i <= Total; i++) { w.Qpc = i; w.Dx = i; w.Wheel = i; if (ring.Write(ref w)) written++; }
        });
        writer.Start();
        long last = 0;
        int read = 0;
        bad = 0;
        while (true)
        {
            bool done = !writer.IsAlive;
            if (!ring.TryRead(out e)) { if (done) break; continue; }
            if (e.Qpc <= last || e.Dx != e.Qpc || e.Wheel != e.Qpc) bad++;
            last = e.Qpc;
            read++;
            if (read % 512 == 0) Thread.SpinWait(3000);
        }
        writer.Join();
        Check("overflow under load loses events cleanly", bad == 0 && read == written && read + ring.Dropped == Total && ring.Dropped > 0,
            F("read {0}, dropped {1}, wrong {2}", read, ring.Dropped, bad));
    }

    static void ReportRate()
    {
        double[] rates = { 125, 1000, 8000 };
        Random rng = new Random(5);
        foreach (double hz in rates)
        {
            RateMeter m = new RateMeter();
            double t = 1;
            for (int stroke = 0; stroke < 40; stroke++)
            {
                for (int i = 0; i < 400; i++)
                {
                    t += 1 / hz;
                    // Windows hands reports over late by up to 0.1 ms, and slow strokes skip half of them.
                    if (stroke % 4 == 0 && rng.Next(2) == 0) continue;
                    m.AddMoving((long)((t + rng.NextDouble() * 0.0001) * Clock.Frequency));
                }
                t += 0.3;
            }
            Check(F("report rate at {0} Hz", hz), Math.Abs(m.Hz / hz - 1) < 0.03, F("measured {0:0}", m.Hz));
        }
    }

    static InputEvent Report(MouseDecoder d, int device, int flags, int x, int y, int buttons, int activation, int width)
    {
        RAWMOUSEINPUT r = new RAWMOUSEINPUT();
        r.Device = new IntPtr(device);
        r.Flags = (ushort)flags;
        r.LastX = x;
        r.LastY = y;
        r.ButtonFlags = (ushort)buttons;
        InputEvent e;
        d.Decode(ref r, 1, activation, width, 1000, out e);
        return e;
    }

    static bool Is(InputEvent e, int dx, int dy, int buttons) { return e.Dx == dx && e.Dy == dy && e.Buttons == buttons; }

    static void AbsoluteDevices()
    {
        const int Abs = 1, AllScreens = 3, Px = 65535 / 1000 + 1; // Px: just over one pixel of a 1000 pixel screen
        MouseDecoder d = new MouseDecoder();
        bool ok = Is(Report(d, 1, 0, 5, -3, 1, 0, 0), 5, -3, 1) && !d.Absolute;
        Check("relative reports pass unchanged", ok, "");
        ok = Is(Report(d, 1, Abs, 30000, 30000, InputEvent.LeftDown, 0, 1000), 0, 0, InputEvent.LeftDown) && d.Absolute;
        Check("first absolute report clicks but does not jump", ok, "");
        ok = Is(Report(d, 1, Abs, 30000 + 100 * Px, 30000 - 50 * Px, 0, 0, 1000), 100, -51, 0); // 558 - 458, 407 - 458
        Check("absolute movement in pixels", ok, "");

        d = new MouseDecoder();
        Report(d, 1, Abs, 0, 32768, 0, 0, 1000);
        int sum = 0;
        for (int x = 7; x <= 65535; x += 7) sum += Report(d, 1, Abs, x, 32768, 0, 0, 1000).Dx;
        Check("slow absolute movement loses nothing", Math.Abs(sum - 1000) <= 1, sum + " of 1000 pixels");

        Report(d, 2, Abs, 1000, 1000, 0, 0, 1000);
        ok = Is(Report(d, 1, Abs, 65535, 32768, 0, 0, 1000), 0, 0, 0);
        Check("each device has its own position", ok, "");
        ok = Is(Report(d, 1, AllScreens, 20000, 20000, 0, 0, 3000), 0, 0, 0) &&
            Is(Report(d, 1, AllScreens, 20000 + 21845, 20000, 0, 0, 3000), 1000, 0, 0);
        Check("virtual desktop uses its own size, no jump on the change", ok, "");
        ok = Is(Report(d, 1, AllScreens, 60000, 60000, InputEvent.RightDown, 1, 3000), 0, 0, InputEvent.RightDown);
        Check("no jump after a focus change", ok, "");
        ok = Is(Report(d, 1, AllScreens, 0, 0, InputEvent.RightUp, 1, 3000), 0, 0, InputEvent.RightUp) &&
            Is(Report(d, 1, AllScreens, 60000, 60000, 0, 1, 3000), 0, 0, 0);
        Check("click without a position does not move", ok, "");
        Report(d, 3, 0, 1, 0, 0, 1, 0);
        Check("a normal mouse clears the absolute flag", !d.Absolute, "");
    }

    static void RawMouseThread()
    {
        // Active stays false, so nothing the person does with the mouse is recorded.
        using (RawMouse mouse = new RawMouse())
        {
            mouse.Start();
            Thread.Sleep(50);
            InputEvent e;
            Check("raw mouse starts and records nothing while inactive", !mouse.TryRead(out e) && mouse.Dropped == 0 && mouse.MeasuredHz == 0, "");
            mouse.Dispose();
            mouse.Start();
        }
        Check("raw mouse stops and restarts", true, "");
        // Keys: only the chosen ones, the extra ones apart, and nothing at all without a list
        int[] keys = { 0x1E, 0x14B };
        InputEvent k;
        RAWMOUSEINPUT r = new RAWMOUSEINPUT();
        r.Type = 1; r.MakeCode = 0x1E;
        bool ok = RawMouse.KeyOf(ref r, 7, keys, out k) && k.Key == 0x1E && !k.KeyUp && k.Qpc == 7 && k.Dx == 0 && k.Buttons == 0;
        ok &= !RawMouse.KeyOf(ref r, 7, null, out k);
        r.KeyFlags = 1; ok &= RawMouse.KeyOf(ref r, 7, keys, out k) && k.KeyUp;
        r.MakeCode = 0x4B; r.KeyFlags = 0; ok &= !RawMouse.KeyOf(ref r, 7, keys, out k);
        r.KeyFlags = 2; ok &= RawMouse.KeyOf(ref r, 7, keys, out k) && k.Key == 0x14B;
        r.MakeCode = 0x20; r.KeyFlags = 0; ok &= !RawMouse.KeyOf(ref r, 7, keys, out k) && k.Key == 0;
        Check("movement keys: only the chosen ones", ok, "");
        using (RawMouse mouse = new RawMouse())
        {
            mouse.Start();
            mouse.Listen(keys); mouse.Listen(null); mouse.Listen(keys);
            Thread.Sleep(50);
            InputEvent e;
            Check("listening for keys while inactive records nothing", !mouse.TryRead(out e), "");
        }
        Check("mouse report layout", Marshal.SizeOf(typeof(RAWMOUSEINPUT)) == 48 && Marshal.SizeOf(typeof(RAWINPUTDEVICE)) == 16, "");
    }

    // ---- time and sound ----

    static void Limiter()
    {
        double[] caps = { 144, 240, 480 };
        foreach (double cap in caps)
            using (FrameLimiter limiter = new FrameLimiter())
            {
                limiter.Cap = cap;
                for (int i = 0; i < 30; i++) limiter.Wait();
                int n = (int)cap;
                double[] error = new double[n];
                long start = Clock.Now, last = start;
                for (int i = 0; i < n; i++)
                {
                    limiter.Wait();
                    long now = Clock.Now;
                    error[i] = Math.Abs(Clock.Seconds(now - last) - 1 / cap) * 1000;
                    last = now;
                }
                double fps = n / Clock.Seconds(last - start);
                Array.Sort(error);
                // The worst frames depend on what else the PC is doing, so they are shown but not judged.
                Check(F("frame limiter at {0}", cap), error[n * 95 / 100] < 0.1 && Math.Abs(fps / cap - 1) < 0.005,
                    F("{0:0.00} fps, error ms: median {1:0.0000}, 95 % {2:0.0000}, worst {3:0.000}", fps, error[n / 2], error[n * 95 / 100], error[n - 1]));
            }
        using (FrameLimiter off = new FrameLimiter())
        {
            long t = Clock.Now;
            for (int i = 0; i < 1000; i++) off.Wait();
            Check("no cap means no waiting", Clock.Seconds(Clock.Now - t) < 0.01, "");
        }
    }

    static void Sounds()
    {
        foreach (SoundId id in Enum.GetValues(typeof(SoundId)))
        {
            float[] s = Sound.Synthesize(id, 48000);
            float peak = 0, jump = 0;
            for (int i = 0; i < s.Length; i++)
            {
                peak = Math.Max(peak, Math.Abs(s[i]));
                if (i > 0) jump = Math.Max(jump, Math.Abs(s[i] - s[i - 1]));
            }
            Check("sound " + id, peak > 0.1 && peak <= 0.9 && s[0] == 0 && Math.Abs(s[s.Length - 1]) < 0.001 && jump < 0.25 && s.Length < 48000,
                F("{0:0} ms, peak {1:0.00}", s.Length / 48.0, peak));
        }
        foreach (int rate in new int[] { 44100, 48000 })
        {
            foreach (FlashModel model in Enum.GetValues(typeof(FlashModel)))
            {
                CheckCue(model + "In", rate);
                CheckCue(model + "Pop", rate);
            }
            CheckCue("Ring", rate);
            for (int i = 0; i < 4; i++) CheckCue("Step" + i, rate);
        }
        using (Sound sound = new Sound())
        {
            for (int i = 0; i < 100 && !sound.Running; i++) Thread.Sleep(10);
            long t = Clock.Now;
            for (int i = 0; i < 1000; i++) sound.Play(SoundId.Hit, 1e-9); // far below anything audible
            double us = Clock.Seconds(Clock.Now - t) * 1000;
            Thread.Sleep(100);
            Check("sound never blocks", us < 20, F("device open: {0}, {1:0.0} ms queued, {2:0.000} us per call", sound.Running, sound.QueuedMs, us));
        }
    }

    static void CheckCue(string name, int rate)
    {
        float[] s = Sound.FlashClip(name, rate);
        float peak = 0;
        if (s != null) foreach (float sample in s) peak = Math.Max(peak, Math.Abs(sample));
        Check("flash audio " + name, s != null && s.Length > rate / 4 && s.Length < 2 * rate
            && peak > 0.01 && peak <= 0.6 && s[0] == 0 && Math.Abs(s[s.Length - 1]) < 0.001,
            F("{0} Hz, peak {1:0.00}", rate, peak));
    }

    // ---- window ----

    static unsafe bool FillsMonitor(AppWindow w)
    {
        MONITORINFOEX mi;
        mi.Size = sizeof(MONITORINFOEX);
        POINT origin = new POINT();
        if (Native.GetMonitorInfoW(Native.MonitorFromWindow(w.Handle, 2), &mi) == 0 ||
            Native.ClientToScreen(w.Handle, &origin) == 0) return false;
        RECT m = mi.Monitor;
        long style = Native.GetWindowLongPtrW(w.Handle, -16).ToInt64();
        return w.Fullscreen && (style & 0x80000000L) != 0 && (style & 0x00CF0000) == 0 &&
            origin.X == m.Left && origin.Y == m.Top && w.Width == m.Right - m.Left && w.Height == m.Bottom - m.Top;
    }

    static unsafe void DisplayModes(AppWindow w)
    {
        // Use the real HWND and WM_MOVE/WM_SIZE messages. No visible window, input injection or resolution change.
        RECT before, after;
        Native.GetWindowRect(w.Handle, &before);
        int width = w.Width, height = w.Height;
        double hz = w.RefreshHz;
        w.Fullscreen = true;
        w.Show();
        w.Pump();
        Check("borderless popup fills the whole monitor before it is shown", FillsMonitor(w) &&
            Native.IsWindowVisible(w.Handle) == 0 && !w.MouseCaptured && !w.Focused, F("{0} x {1}", w.Width, w.Height));
        int fullW = w.Width, fullH = w.Height;

        RECT m;
        Native.GetWindowRect(w.Handle, &m);
        Native.SetWindowPos(w.Handle, IntPtr.Zero, m.Left + 10, m.Top + 16, fullW - 25, fullH - 48, 0x14);
        w.Pump();
        Check("a displaced borderless window is refitted", FillsMonitor(w), "");
        Native.PostMessageW(w.Handle, Native.WM_DISPLAYCHANGE, IntPtr.Zero, IntPtr.Zero);
        Native.PostMessageW(w.Handle, Native.WM_KILLFOCUS, IntPtr.Zero, IntPtr.Zero);
        w.Pump();
        Check("focus loss keeps the display mode and releases capture", w.LostFocus && FillsMonitor(w) &&
            !w.MouseCaptured && !w.Focused && w.RefreshHz == hz, "");
        w.Pump();
        Check("focus loss is reported for one pump", !w.LostFocus, "");
        Native.PostMessageW(w.Handle, Native.WM_SIZE, new IntPtr(1), IntPtr.Zero);
        Native.PostMessageW(w.Handle, Native.WM_DISPLAYCHANGE, IntPtr.Zero, IntPtr.Zero);
        w.Pump();
        bool minimized = w.Minimized && w.Fullscreen && w.Width == fullW && w.Height == fullH;
        Native.PostMessageW(w.Handle, Native.WM_SIZE, IntPtr.Zero, new IntPtr((fullH << 16) | fullW));
        w.Pump();
        Check("minimize keeps the last size and defers refitting until restore", minimized && !w.Minimized && FillsMonitor(w), "");

        bool exact = true;
        for (int i = 0; i < 5; i++)
        {
            w.Fullscreen = true;
            w.Pump();
            exact &= FillsMonitor(w);
            w.Fullscreen = false;
            w.Pump();
            Native.GetWindowRect(w.Handle, &after);
            long style = Native.GetWindowLongPtrW(w.Handle, -16).ToInt64();
            exact &= !w.Fullscreen && (style & 0x00CF0000) == 0x00CF0000 && (style & 0x80000000L) == 0 &&
                w.Width == width && w.Height == height && before.Left == after.Left && before.Right == after.Right &&
                before.Top == after.Top && before.Bottom == after.Bottom && w.RefreshHz == hz &&
                Native.IsWindowVisible(w.Handle) == 0 && !w.Focused && !w.MouseCaptured;
        }
        Check("five toggles restore the window bounds, frame, client size and refresh rate", exact,
            F("{0} x {1} restored as {2} x {3}", width, height, w.Width, w.Height));

        // Moving via a keyboard shortcut can omit WM_EXITSIZEMOVE. The refresh rate
        // must already match the new display before the next change of window style.
        foreach (System.Windows.Forms.Screen screen in System.Windows.Forms.Screen.AllScreens)
        {
            System.Drawing.Rectangle b = screen.Bounds;
            Native.SetWindowPos(w.Handle, IntPtr.Zero, b.X, b.Y, b.Width, b.Height, 0x14);
            w.Pump();
            double movedHz = w.RefreshHz;
            w.Fullscreen = true;
            w.Pump();
            Check("borderless follows the current display and its refresh rate", FillsMonitor(w) && movedHz == w.RefreshHz &&
                w.Width == b.Width && w.Height == b.Height, F("{0} x {1}, {2} Hz", b.Width, b.Height, w.RefreshHz));
            w.Fullscreen = false;
        }
        Native.SetWindowPos(w.Handle, IntPtr.Zero, before.Left, before.Top, before.Right - before.Left, before.Bottom - before.Top, 0x14);
        w.Pump();

        Native.PostMessageW(w.Handle, Native.WM_SYSKEYDOWN, new IntPtr(13), new IntPtr(0x201C0001));
        Native.PostMessageW(w.Handle, Native.WM_SYSKEYDOWN, new IntPtr(13), new IntPtr(0x601C0001));
        Native.PostMessageW(w.Handle, Native.WM_SYSKEYUP, new IntPtr(13), new IntPtr(0xE01C0001L));
        w.Pump();
        KeyEvent first, held, up, extra;
        Check("Alt+Enter preserves modifier and repeat without typing", w.TryReadKey(out first) && first.Alt &&
            first.Down && first.VirtualKey == 13 && !first.Repeat && first.Char == 0 &&
            w.TryReadKey(out held) && held.Repeat && held.Alt && held.Char == 0 &&
            w.TryReadKey(out up) && !up.Down && !w.TryReadKey(out extra), "");
    }

    static void Window(AppWindow w)
    {
        Check("window has a size, a refresh rate and a DPI", w.Width > 0 && w.Height > 0 && w.RefreshHz >= 24 && w.DpiScale >= 1,
            F("{0} x {1}, {2} Hz, scale {3}", w.Width, w.Height, w.RefreshHz, w.DpiScale));
        // These go to our own hidden window's queue only; the real keyboard and mouse are not involved.
        const int A = 0x41, ScanA = 0x1E;
        Native.PostMessageW(w.Handle, Native.WM_KEYDOWN, new IntPtr(A), new IntPtr(1 | (ScanA << 16)));
        Native.PostMessageW(w.Handle, Native.WM_KEYUP, new IntPtr(A), new IntPtr(1 | (ScanA << 16) | (3L << 30)));
        w.Pump();
        KeyEvent down, up, none;
        bool got = w.TryReadKey(out down) & w.TryReadKey(out up);
        Check("key and character arrive as one event", got && !w.TryReadKey(out none) && down.Down && down.VirtualKey == A &&
            char.ToLowerInvariant(down.Char) == 'a' && !up.Down && up.VirtualKey == A && up.Char == 0, "");

        Native.PostMessageW(w.Handle, Native.WM_MOUSEMOVE, IntPtr.Zero, new IntPtr((55 << 16) | 0xFFF6)); // x = -10
        Native.PostMessageW(w.Handle, Native.WM_LBUTTONDOWN, IntPtr.Zero, new IntPtr((60 << 16) | 70));
        Native.PostMessageW(w.Handle, Native.WM_MOUSEWHEEL, new IntPtr(-120 << 16), IntPtr.Zero);
        w.Pump();
        bool first = w.MouseX == 70 && w.MouseY == 60 && w.MousePressed && w.MouseDown && !w.MouseReleased && w.WheelDelta == -120;
        w.Pump();
        bool second = !w.MousePressed && w.MouseDown && w.WheelDelta == 0;
        Native.PostMessageW(w.Handle, Native.WM_LBUTTONUP, IntPtr.Zero, IntPtr.Zero);
        w.Pump();
        Check("menu mouse per pump", first && second && w.MouseReleased && !w.MouseDown, "");
        Native.PostMessageW(w.Handle, Native.WM_XBUTTONDOWN, new IntPtr(1 << 16), IntPtr.Zero);
        w.Pump();
        bool back = w.MouseBack && !w.MousePressed;
        w.Pump();
        bool cleared = !w.MouseBack;
        Native.PostMessageW(w.Handle, Native.WM_XBUTTONDOWN, new IntPtr(2 << 16), IntPtr.Zero);
        w.Pump();
        Check("Back is one menu action and the other side button is ignored", back && cleared && !w.MouseBack, "");

        DisplayModes(w);
        Check("not closed yet", !w.CloseRequested, "");
        Native.PostMessageW(w.Handle, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        w.Pump();
        Check("close is only a request", w.CloseRequested && w.Handle != IntPtr.Zero, "");
    }

    // ---- 3D: the reference below is written separately from Draw3D ----

    class View
    {
        public int W, H;
        public double Fov, Yaw, Pitch;
        public View(int w, int h, double fov, double yaw, double pitch) { W = w; H = h; Fov = fov; Yaw = yaw; Pitch = pitch; }

        /// <summary>World ray through a point of the picture, y down: rotate the camera ray by pitch, then by yaw.</summary>
        public double[] Ray(double px, double py)
        {
            double t = Math.Tan(Fov * Deg / 2) / (H / 2.0);
            double x = (px - W / 2.0) * t, y = (H / 2.0 - py) * t, z = -1;
            double cp = Math.Cos(Pitch * Deg), sp = Math.Sin(Pitch * Deg);
            double y2 = y * cp - z * sp, z2 = y * sp + z * cp;
            double cy = Math.Cos(Yaw * Deg), sy = Math.Sin(Yaw * Deg);
            return new double[] { x * cy - z2 * sy, y2, x * sy + z2 * cy };
        }
    }

    static bool Hits(TargetShape shape, double yaw, double pitch, double radius, double[] ray)
    {
        double[] c = { Math.Sin(yaw * Deg) * Math.Cos(pitch * Deg), Math.Sin(pitch * Deg), -Math.Cos(yaw * Deg) * Math.Cos(pitch * Deg) };
        double along = ray[0] * c[0] + ray[1] * c[1] + ray[2] * c[2];
        double length = Math.Sqrt(ray[0] * ray[0] + ray[1] * ray[1] + ray[2] * ray[2]), half = Math.Tan(radius * Deg);
        if (along <= 0) return false;
        if (shape == TargetShape.Ball) return Math.Acos(Math.Min(1, along / length)) <= radius * Deg;
        if (shape == TargetShape.Square)
        {
            double k = 1 / along; // where the ray meets the plane through c, facing the eye
            double[] p = { ray[0] * k - c[0], ray[1] * k - c[1], ray[2] * k - c[2] };
            double right = p[0] * Math.Cos(yaw * Deg) + p[2] * Math.Sin(yaw * Deg);
            double up = Math.Sqrt(Math.Max(0, p[0] * p[0] + p[1] * p[1] + p[2] * p[2] - right * right));
            return Math.Abs(right) <= half && up <= half;
        }
        double near = 0, far = double.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            double a = (c[i] - half) / ray[i], b = (c[i] + half) / ray[i];
            near = Math.Max(near, Math.Min(a, b));
            far = Math.Min(far, Math.Max(a, b));
        }
        return near <= far;
    }

    static void DirectionSigns(Draw3D d)
    {
        // Worked out by hand: camera straight ahead, so x = centre + (h/2) tan(yaw) / tan(fov/2), and the same for pitch.
        const int W = 1280, H = 720;
        using (OffscreenTarget t = new OffscreenTarget(W, H))
        {
            double[] at = { 20, 0, 0, 15, -30, 0, 0, -20 };
            for (int i = 0; i < at.Length; i += 2)
            {
                t.Bind();
                Gl.Clear(White);
                d.Begin(W, H, 70, 0, 0);
                d.Sphere((float)at[i], (float)at[i + 1], 0.8f, Black);
                d.End();
                double area, x, y;
                Measure(t.ReadPixels(), W, out area, out x, out y);
                double k = H / 2.0 / Math.Tan(35 * Deg);
                double ex = W / 2.0 + k * Math.Tan(at[i] * Deg), ey = H / 2.0 - k * Math.Tan(at[i + 1] * Deg);
                // An off-centre ball looks slightly stretched outwards; its middle moves by well under a pixel here.
                Check(F("ball at yaw {0}, pitch {1}", at[i], at[i + 1]), Math.Abs(x - ex) < 0.2 && Math.Abs(y - ey) < 0.2,
                    F("at {0:0.00}, {1:0.00}, expected {2:0.00}, {3:0.00}", x, y, ex, ey));
                float sx, sy;
                Check("shot marker on rendered ball", d.TryProject((float)at[i], (float)at[i + 1], out sx, out sy)
                    && Math.Abs(x - sx) < 0.25 && Math.Abs(y - sy) < 0.25, F("projected {0}, {1}", sx, sy));
            }
            d.Begin(W, H, 36, 441, -31);
            d.End();
            float px, py;
            Check("centre after turning and zooming", d.TryProject(81, -31, out px, out py) &&
                Math.Abs(px - W * 0.5) < 0.001 && Math.Abs(py - H * 0.5) < 0.001, F("at {0}, {1}", px, py));
            Check("no tracers behind or outside the view", !d.TryProject(261, 31, out px, out py) &&
                !d.TryProject(81, 5, out px, out py), "behind camera and above viewport");
        }
    }

    /// <summary>Area and centre of a black shape on white, in pixels.</summary>
    static void Measure(uint[] p, int w, out double area, out double x, out double y)
    {
        area = 0; x = 0; y = 0;
        for (int i = 0; i < p.Length; i++)
        {
            double c = 1 - ((p[i] >> 8) & 255) / 255.0;
            area += c;
            x += c * (i % w + 0.5);
            y += c * (i / w + 0.5);
        }
        x /= area;
        y /= area;
    }

    static void Shapes(Draw3D d)
    {
        const int W = 1280, H = 720;
        // fov, camera yaw, camera pitch, target yaw, target pitch, radius
        double[][] cases =
        {
            new double[] { 70, 0, 0, 0, 0, 3 },
            new double[] { 70, 0, 0, 38, 18, 2.5 },
            new double[] { 70, 725, -25, 690, -48, 4 },
            new double[] { 55, 133, 40, 118, 52, 0.6 },
            new double[] { 5, 90, 10, 92.5, 11.2, 0.5 },
            new double[] { 5, -47, -30, -47, -30, 1.5 },
            new double[] { 100, 10, 0, 62, 5, 14 },
        };
        using (OffscreenTarget t = new OffscreenTarget(W, H))
            foreach (TargetShape shape in Enum.GetValues(typeof(TargetShape)))
                foreach (double[] c in cases)
                {
                    t.Bind();
                    Gl.Clear(White);
                    d.Begin(W, H, (float)c[0], (float)c[1], (float)c[2]);
                    d.Target(shape, (float)c[3], (float)c[4], (float)c[5], Black, false, 0);
                    d.End();
                    uint[] pixels = t.ReadPixels();
                    View v = new View(W, H, c[0], c[1], c[2]);
                    CompareWithHitTest(F("{0}, fov {1}, camera {2}/{3}, at {4}/{5}, radius {6}", shape, c[0], c[1], c[2], c[3], c[4], c[5]),
                        pixels, v, delegate(double[] ray) { return Hits(shape, c[3], c[4], c[5], ray); });
                    AgreesWithCore(shape, c);
                }
        Check("Core's hit test agrees with the reference", coreRays > 100000 && coreHits > 10000 && coreWrong == 0,
            F("{0} rays, {1} hits, {2} different", coreRays, coreHits, coreWrong));
    }

    /// <summary>
    /// Reference for the body: where the ray meets the upright board through the head's centre, in half edges of a square head,
    /// and whether that point is on the inner side of every edge of the outline.
    /// </summary>
    static bool HitsBody(double yaw, double pitch, double radius, double[] ray)
    {
        double cp = Math.Cos(pitch * Deg), nx = Math.Sin(yaw * Deg), nz = -Math.Cos(yaw * Deg);
        double facing = ray[0] * nx + ray[2] * nz;
        if (facing <= 0) return false;
        double k = cp / facing, h = Math.Tan(radius * Deg);
        double x = ((ray[0] * k - cp * nx) * -nz + (ray[2] * k - cp * nz) * nx) / h, y = (ray[1] * k - Math.Sin(pitch * Deg)) / h;
        double foot = -(1.7 / 8 * cp + Math.Sin(pitch * Deg)) / h;       // on the floor, 8 m away
        double[] c = { 1.1, -0.85, -1.1, -0.85, -1.9, -1.65, -1.15, foot, 1.15, foot, 1.9, -1.65 };
        for (int i = 0; i < 6; i++)
        {
            int j = (i + 1) % 6;
            if ((c[2 * j] - c[2 * i]) * (y - c[2 * i + 1]) - (c[2 * j + 1] - c[2 * i + 1]) * (x - c[2 * i]) < 0) return false;
        }
        return true;
    }

    static void Bodies(Draw3D d)
    {
        const int W = 1280, H = 720;
        // fov, camera yaw, camera pitch, head yaw, head pitch, head radius
        double[][] cases =
        {
            new double[] { 70, 0, 0, 0, 0, 1.5 },
            new double[] { 70, 0, 0, 30, 0.4, 0.7 },
            new double[] { 70, 360, -20, 340, 3, 1.8 },
            new double[] { 60, 95, 10, 80, 25, 1.4 },
            new double[] { 8, -6, -1, -7, 0.3, 0.3 },
        };
        int rays = 0, hits = 0, wrong = 0;
        using (OffscreenTarget t = new OffscreenTarget(W, H))
            foreach (double[] c in cases)
            {
                t.Bind();
                Gl.Clear(White);
                d.Begin(W, H, (float)c[0], (float)c[1], (float)c[2]);
                d.Body((float)c[3], (float)c[4], (float)c[5], Black, false, 0);
                d.End();
                CompareWithHitTest(F("body, fov {0}, camera {1}/{2}, head at {3}/{4}, radius {5}", c[0], c[1], c[2], c[3], c[4], c[5]), t.ReadPixels(), new View(W, H, c[0], c[1], c[2]),
                    delegate(double[] ray) { return HitsBody(c[3], c[4], c[5], ray); });
                Random rng = new Random(1);
                for (int i = 0; i < 20000; i++)
                {
                    double yaw = c[3] + (rng.NextDouble() - 0.5) * 5 * c[5], pitch = c[4] + c[5] - (c[4] + 14) * rng.NextDouble(), cp = Math.Cos(pitch * Deg);
                    bool a = HitsBody(c[3], c[4], c[5], new double[] { cp * Math.Sin(yaw * Deg), Math.Sin(pitch * Deg), -cp * Math.Cos(yaw * Deg) });
                    rays++;
                    if (a) hits++;
                    if (a != Hit.OnBody(c[3], c[4], c[5], yaw, pitch)) wrong++;
                }
            }
        Check("Core's body hit test agrees with the reference", hits > 10000 && wrong == 0, F("{0} rays, {1} hits, {2} different", rays, hits, wrong));
    }

    static int coreRays, coreHits, coreWrong;

    /// <summary>The pictures are compared with the reference here; this ties the game's own hit test to the same reference.</summary>
    static void AgreesWithCore(TargetShape shape, double[] c)
    {
        Random rng = new Random(1);
        for (int i = 0; i < 20000; i++)
        {
            double yaw = c[3] + (rng.NextDouble() - 0.5) * 5 * c[5], pitch = c[4] + (rng.NextDouble() - 0.5) * 4 * c[5], cp = Math.Cos(pitch * Deg);
            bool a = Hits(shape, c[3], c[4], c[5], new double[] { cp * Math.Sin(yaw * Deg), Math.Sin(pitch * Deg), -cp * Math.Cos(yaw * Deg) });
            bool b = Hit.Contains(shape, c[3], c[4], c[5], yaw, pitch);
            coreRays++;
            if (a) coreHits++;
            if (a != b) coreWrong++;
        }
    }

    static void CompareWithHitTest(string name, uint[] pixels, View v, Func<double[], bool> hits)
    {
        int wrong = 0;
        double area = 0, sx = 0, sy = 0;
        const double Near = 0.75; // pixels an edge may be blurred over
        for (int y = 0; y < v.H; y++)
            for (int x = 0; x < v.W; x++)
            {
                double cx = x + 0.5, cy = y + 0.5;
                int inside = 0;
                for (int k = 0; k < 9; k++)
                    if (hits(v.Ray(cx + (k % 3 - 1) * Near, cy + (k / 3 - 1) * Near))) inside++;
                int shade = (int)((pixels[y * v.W + x] >> 8) & 255);
                if (inside == 0 ? shade != 255 : inside == 9 && shade != 0) wrong++;
                double cover = inside == 9 ? 1 : 0;
                if (inside > 0 && inside < 9)
                {
                    int n = 0;
                    for (int k = 0; k < 256; k++)
                        if (hits(v.Ray(x + (k % 16 + 0.5) / 16, y + (k / 16 + 0.5) / 16))) n++;
                    cover = n / 256.0;
                }
                area += cover;
                sx += cover * cx;
                sy += cover * cy;
            }
        double drawn, dx, dy;
        Measure(pixels, v.W, out drawn, out dx, out dy);
        double shift = Math.Max(Math.Abs(dx - sx / area), Math.Abs(dy - sy / area));
        // Area error as the distance every edge would have to move, for a shape as wide as it is high.
        double edge = Math.Abs(Math.Sqrt(drawn) - Math.Sqrt(area)) / 2;
        Check(name, area > 0 && wrong == 0 && shift < 0.1 && edge < 0.1, F("{0} wrong pixels, centre off {1:0.000} px, edge off {2:0.000} px", wrong, shift, edge));
    }

    static void Outlines(Draw3D d)
    {
        const int W = 1280, H = 720;
        const uint Magenta = 0xFFFF00FF; // green channel 0, like black; red tells them apart
        const double Width = 1.5;        // at this height
        double[] radii = { 0.4, 2, 9 };
        using (OffscreenTarget t = new OffscreenTarget(W, H))
            foreach (TargetShape shape in Enum.GetValues(typeof(TargetShape)))
                foreach (double r in radii)
                {
                    uint[][] shots = new uint[2][];
                    for (int i = 0; i < 2; i++)
                    {
                        t.Bind();
                        Gl.Clear(White);
                        d.Begin(W, H, 60, 5, 3);
                        d.Target(shape, 22, 14, (float)r, Black, i == 1, Magenta);
                        d.End();
                        shots[i] = t.ReadPixels();
                    }
                    double plain, all, x, y;
                    Measure(shots[0], W, out plain, out x, out y);
                    Measure(shots[1], W, out all, out x, out y);
                    int eaten = 0;
                    for (int i = 0; i < shots[0].Length; i++)
                        if ((shots[0][i] & 0xFFFFFF) == 0 && ((shots[1][i] >> 16) & 255) > 2) eaten++; // 2: rounding
                    // Growing a round or roughly square shape by w on every side adds 2 w to its width.
                    double k = shape == TargetShape.Ball ? Math.PI : 4;
                    double width = (Math.Sqrt(all / k) - Math.Sqrt(plain / k));
                    Check(F("outline of {0}, radius {1}", shape, r), eaten == 0 && Math.Abs(width - Width) < 0.25, F("{0:0.00} px wide, covers {1} pixels of the shape", width, eaten));
                }
    }

    static void Occluders(Draw3D d)
    {
        const int W = 1280, H = 720;
        using (OffscreenTarget t = new OffscreenTarget(W, H))
        {
            t.Bind();
            Gl.Clear(White);
            d.Begin(W, H, 60, 100, 5);
            d.Occluder(90, 104, -10, 12, Black);
            d.End();
            CompareWithHitTest("occluder covers exactly its yaw and pitch range", t.ReadPixels(), new View(W, H, 60, 100, 5), delegate(double[] r)
            {
                double yaw = Math.Atan2(r[0], -r[2]) / Deg, pitch = Math.Atan2(r[1], Math.Sqrt(r[0] * r[0] + r[2] * r[2])) / Deg;
                return yaw >= 90 && yaw <= 104 && pitch >= -10 && pitch <= 12;
            });

            // Half of each target lies behind cover, whichever is drawn first.
            bool ok = true;
            foreach (TargetShape shape in Enum.GetValues(typeof(TargetShape)))
                for (int order = 0; order < 2; order++)
                {
                    t.Bind();
                    Gl.Clear(White);
                    d.Begin(W, H, 60, 0, 0);
                    if (order == 0) d.Occluder(0, 20, -20, 20, 0xFF0000FF);
                    d.Target(shape, 0, 0, 4, Black, true, Black);
                    if (order == 1) d.Occluder(0, 20, -20, 20, 0xFF0000FF);
                    d.End();
                    uint[] p = t.ReadPixels();
                    ok &= p[H / 2 * W + W / 2 - 10] == Black && p[H / 2 * W + W / 2 + 10] == 0xFF0000FF;
                }
            Check("cover is in front of targets in any call order", ok, "");
        }
    }

    static LiveTarget Standing(RoomCorner c, double x, double z)
    {
        double dx = c.X - x, dz = c.Z - z, far = Math.Sqrt(dx * dx + dz * dz);
        LiveTarget t = new LiveTarget();
        t.X = c.X; t.Z = c.Z; t.Yaw = (float)(Math.Atan2(dx, dz) / Deg); t.RadiusDeg = (float)(Math.Atan(0.126 / far) / Deg); t.Tall = (float)(1.7 / 0.126);
        return t;
    }

    /// <summary>What this ray meets first, found in steps of 3 mm: 0 floor, 1 ceiling or a wall along the way, 2 a wall across, 3 a closed door, 4 the enemy.</summary>
    static int Meets(List<RoomBox> walls, List<RoomBox> doors, double x, double z, double[] r, ref LiveTarget who, bool enemy)
    {
        double flat = Math.Sqrt(r[0] * r[0] + r[2] * r[2]), yaw = Math.Atan2(r[0], -r[2]) / Deg, pitch = Math.Atan2(r[1], flat) / Deg;
        double dx = r[0] / flat, dz = -r[2] / flat, dy = r[1] / flat, body = 1e9;
        if (enemy && (Hit.Contains(TargetShape.Ball, who.Yaw, who.Pitch, who.RadiusDeg, (float)yaw, (float)pitch) || Hit.OnBody(who.Yaw, who.Pitch, who.RadiusDeg, (float)yaw, (float)pitch, who.Tall)))
            body = Math.Sqrt((who.X - x) * (who.X - x) + (who.Z - z) * (who.Z - z));
        for (double s = 0.003; ; s += 0.003)
        {
            if (s >= body) return 4;
            if (dy * s < -1.7) return 0;
            if (dy * s > 1.7) return 1;
            double px = x + dx * s, pz = z + dz * s;
            foreach (RoomBox b in doors) if (px > b.X0 && px < b.X1 && pz > b.Z0 && pz < b.Z1) return 3;
            foreach (RoomBox b in walls)
                if (px > b.X0 && px < b.X1 && pz > b.Z0 && pz < b.Z1)
                {
                    double back = s - 0.003, ox = x + dx * back;
                    return ox > b.X0 && ox < b.X1 ? 2 : 1;
                }
        }
    }

    static void RoomPictures(Draw3D d)
    {
        const int W = 640, H = 360;
        Random dice = new Random(5);
        int bad = 0, seen = 0, edge = 0;
        int[] met = new int[5];
        string first = "";
        using (OffscreenTarget t = new OffscreenTarget(W, H))
            for (int n = 0; n < 160; n++)
            {
                LiveWalk w;
                Scenarios.Create("rooms", 60, n, GameId.Valorant, new RunOptions()).GetWalk(out w);
                int room = dice.Next(w.Plan.Count);
                w.Shut = room; w.Open = room + 1;
                List<RoomBox> walls = new List<RoomBox>(), doors = new List<RoomBox>();
                for (int i = 0; i < w.Plan.Cells; i++) if (Math.Abs(i - room - 1) < 3) walls.AddRange(w.Plan.Boxes(i));
                for (int i = 0; i < w.Plan.Count; i++) if (i != room) doors.Add(RoomPlan.Door(i));
                bool inside = true;
                while (inside)
                {
                    w.X = 9 * dice.NextDouble() - 4.5; w.Z = 8 * room - 2 + 10 * dice.NextDouble();
                    if (room > 0 && dice.Next(4) == 0) w.Z -= 4;
                    inside = w.Z < 8 * room - (room > 0 ? 7 : 3.5) || w.Z > 8 * room + 7.5;
                    foreach (RoomBox b in walls) inside |= w.X + 0.3 > b.X0 && w.X - 0.3 < b.X1 && w.Z + 0.3 > b.Z0 && w.Z - 0.3 < b.Z1;
                }
                LiveTarget who = Standing(w.Plan.CornersOf(room)[dice.Next(3)], w.X, w.Z);
                bool enemy = n % 5 != 0 && Math.Abs(who.X - w.X) + Math.Abs(who.Z - w.Z) > 1;
                float yaw = enemy && n % 2 == 0 ? who.Yaw + 30 * (float)(dice.NextDouble() - 0.5) : 360 * (float)dice.NextDouble(), pitch = 50 * (float)(dice.NextDouble() - 0.5);
                t.Bind();
                Gl.Clear(White);
                d.Begin(W, H, 75, yaw, pitch);
                d.Rooms(ref w, 0xFF600000, 0xFF404040, 0x00000000, enemy, ref who, 0xFF0000FF, false, 0);
                d.End();
                uint[] p = t.ReadPixels();
                View v = new View(W, H, 75, yaw, pitch);
                for (int y = 4; y < H; y += 13)
                    for (int x = 4; x < W; x += 13)
                    {
                        int want = Meets(walls, doors, w.X, w.Z, v.Ray(x + 0.5, y + 0.5), ref who, enemy);
                        bool sure = true;
                        for (int k = 0; k < 4 && sure; k++) sure = Meets(walls, doors, w.X, w.Z, v.Ray(x + 0.5 + (k < 2 ? 6 * k - 3 : 0), y + 0.5 + (k < 2 ? 0 : 6 * k - 15)), ref who, enemy) == want;
                        if (!sure) { edge++; continue; }
                        uint c = p[y * W + x];
                        int r = (int)(c >> 16 & 255), g = (int)(c >> 8 & 255), b = (int)(c & 255);
                        int got = b > r + 20 ? 4 : r > b + 20 ? 0 : g < 84 ? 1 : g < 130 ? 2 : g < 200 ? 3 : -1;
                        seen++; met[want]++;
                        if (got != want) { if (bad++ == 0) first = F("picture {0}, pixel {1}, {2}: {3} instead of {4}, colour {5:X8}", n, x, y, got, want, c); }
                    }
            }
        Check("rooms show exactly what is in front", bad == 0 && edge < 0.15 * seen && met[4] > 300 && met[3] > 1000, F("{0} pixels, {1} wrong, {2} at edges; enemy {3}, doors {4}. {5}", seen, bad, edge, met[4], met[3], first));
    }

    // ---- 2D ----

    static void Flat(Draw2D d)
    {
        const int W = 400, H = 300;
        using (OffscreenTarget t = new OffscreenTarget(W, H))
        {
            uint[] p = Paint(t, d, 2, delegate { d.Rect(10, 20, 30, 5, Black); });
            double area, x, y;
            Measure(p, W, out area, out x, out y);
            Check("Rect with scale 2", area == 60 * 10 && x == 50 && y == 45 && p[40 * W + 20] == Black && p[40 * W + 19] == White, "");

            p = Paint(t, d, 2, delegate { d.Streak(25, 75, 175, 75, 5, Black); });
            bool smooth = true;
            for (int i = 51; i < 350; i++)
                if ((p[150 * W + i] & 255) < (p[150 * W + i - 1] & 255)) smooth = false;
            Check("continuous tracer fades and narrows from the impact", smooth && (p[150 * W + 54] & 255) < 14 &&
                (p[150 * W + 346] & 255) > 240 && p[153 * W + 70] != White && p[153 * W + 330] == White, "");

            p = Paint(t, d, 1, delegate { d.Circle(200.3f, 150.7f, 40, Black); });
            Measure(p, W, out area, out x, out y);
            Check("Circle", Math.Abs(area / (Math.PI * 1600) - 1) < 0.002 && Math.Abs(x - 200.3) < 0.02 && Math.Abs(y - 150.7) < 0.02, F("area {0:0.0}", area));

            p = Paint(t, d, 1, delegate { d.Ring(200, 150, 40, 3, Black); });
            Measure(p, W, out area, out x, out y);
            Check("Ring", Math.Abs(area / (Math.PI * (1600 - 37 * 37)) - 1) < 0.01, "");

            p = Paint(t, d, 1, delegate { d.OutsideCircle(200, 150, 100, Black); });
            Measure(p, W, out area, out x, out y);
            Check("OutsideCircle", Math.Abs((W * H - area) / (Math.PI * 10000) - 1) < 0.002 && p[0] == Black && p[W * H - 1] == Black && p[150 * W + 200] == White, "");

            // A half-transparent dense zigzag must stay one even tone: no darker dots at the joints.
            float[] xy = new float[400];
            for (int i = 0; i < 200; i++) { xy[2 * i] = 50 + i * 1.5f; xy[2 * i + 1] = 150 + 30 * (float)Math.Sin(i * 0.05); }
            p = Paint(t, d, 1, delegate { d.Polyline(xy, 200, 6, 0x80000000); });
            uint darkest = 255;
            int full = 0;
            for (int i = 0; i < p.Length; i++) { uint g = (p[i] >> 8) & 255; darkest = Math.Min(darkest, g); if (g < 130) full++; }
            Check("Polyline has no overlaps or gaps", darkest >= 126 && full > 1300, F("darkest {0}, {1} full pixels", darkest, full));

            p = Paint(t, d, 1, delegate
            {
                d.PushClip(50, 50, 100, 100);
                d.PushClip(100, 100, 200, 200);
                d.Rect(0, 0, W, H, Black);
                d.PopClip();
                d.Rect(50, 50, 10, 10, Black);
                d.PopClip();
                d.Rect(390, 290, 10, 10, Black);
            });
            Measure(p, W, out area, out x, out y);
            Check("nested clips", area == 2500 + 100 + 100, F("area {0}", area));

            p = Paint(t, d, 1, delegate { d.Rect(0, 0, W, H, 0x80FF0000); });
            Check("blending", Math.Abs((int)((p[0] >> 16) & 255) - 255) <= 1 && Math.Abs((int)((p[0] >> 8) & 255) - 127) <= 1, p[0].ToString("X"));
            Gl.Check("2D shapes");
        }
    }

    static uint[] Paint(OffscreenTarget t, Draw2D d, float scale, Action draw)
    {
        t.Bind();
        Gl.Clear(White);
        d.Begin(t.Width, t.Height, scale);
        draw();
        d.End();
        return t.ReadPixels();
    }

    static void TextMeasure(Draw2D d)
    {
        const int W = 600, H = 200;
        using (OffscreenTarget t = new OffscreenTarget(W, H))
        {
            const string Sample = "Überschießen 12,5°";
            uint[] p = Paint(t, d, 1, delegate { d.Text(Sample, 100, 50, 24, Black, TextAlign.Left, FontWeight.Regular); });
            int x0 = W, x1 = 0;
            for (int i = 0; i < p.Length; i++) if (p[i] != White) { x0 = Math.Min(x0, i % W); x1 = Math.Max(x1, i % W); }
            float w = d.MeasureText(Sample, 24, FontWeight.Regular);
            Check("measured width matches the drawing", Math.Abs(x0 - 100) <= 4 && Math.Abs(x1 - (100 + w)) <= 4, F("measured {0}, drawn {1} to {2}", w, x0, x1));

            float sum = d.MeasureText("Aim", 24, FontWeight.Regular) + d.MeasureText(" lab", 24, FontWeight.Regular);
            Check("widths add up, spaces count", Math.Abs(sum - d.MeasureText("Aim lab", 24, FontWeight.Regular)) < 0.01 && d.MeasureText(" ", 24, FontWeight.Regular) > 3, "");
            bool even = true;
            foreach (char c in "0123456789") even &= d.MeasureText(c.ToString(), 17, FontWeight.Semibold) == d.MeasureText("0", 17, FontWeight.Semibold);
            Check("digits are equally wide", even, "");
            char[] digits = "1234".ToCharArray();
            Check("char buffer measures like a string", d.MeasureText(digits, 3, 24, FontWeight.Regular) == d.MeasureText("123", 24, FontWeight.Regular), "");

            p = Paint(t, d, 1, delegate { d.Text(Sample, 580, 50, 24, Black, TextAlign.Right, FontWeight.Regular); });
            x1 = 0;
            for (int i = 0; i < p.Length; i++) if (p[i] != White) x1 = Math.Max(x1, i % W);
            Check("right aligned", Math.Abs(x1 - 580) <= 3, "");
            p = Paint(t, d, 1, delegate { d.TextMiddle("H", 300, 100, 40, Black, TextAlign.Center, FontWeight.Regular); });
            double area, x, y;
            Measure(p, W, out area, out x, out y);
            Check("TextMiddle centres", Math.Abs(x - 300) < 1 && Math.Abs(y - 100) < 1.5, F("{0:0.0}, {1:0.0}", x, y));

            p = Paint(t, d, 1, delegate { d.Text("\uE123\uD83D\uDE00\u4E2D", 10, 50, 24, Black, TextAlign.Left, FontWeight.Regular); });
            Measure(p, W, out area, out x, out y);
            Check("unknown characters show a box", area > 20 && d.MeasureText("\uE123", 24, FontWeight.Regular) > 4, "");

            // More sizes than the atlas can hold at once: it must start over, not fail.
            t.Bind();
            d.Begin(W, H, 1);
            for (int size = 60; size < 160; size++) d.Text("ABCDEFGHIJKLMNOPQRSTUVWXYZ", 0, 0, size, Black, TextAlign.Left, FontWeight.Regular);
            d.End();
            uint[] again = Paint(t, d, 1, delegate { d.Text(Sample, 100, 50, 24, Black, TextAlign.Left, FontWeight.Regular); });
            uint[] before = Paint(t, d, 1, delegate { d.Text(Sample, 100, 50, 24, Black, TextAlign.Left, FontWeight.Regular); });
            Check("a full glyph atlas starts over", Same(again, before) && Dark(again) > 300, "");
            Gl.Check("text");
        }
    }

    static bool Same(uint[] a, uint[] b)
    {
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static int Dark(uint[] p)
    {
        int n = 0;
        foreach (uint c in p) if (((c >> 8) & 255) < 128) n++;
        return n;
    }

    // ---- pictures to look at ----

    const uint Ink = 0xFFE8EAED, Soft = 0xFF9AA0A6, Accent = 0xFF4FC3F7, Panel = 0xFF1A1E24, Back = 0xFF101216;

    static void Pictures(Draw2D d, Draw3D d3)
    {
        using (OffscreenTarget t = new OffscreenTarget(1600, 1000))
        {
            t.Bind();
            Gl.Clear(Back);
            d.Begin(1600, 1000, 1);
            float y = 20;
            foreach (int size in new int[] { 11, 12, 13, 14, 16, 18, 20, 24, 32, 48 })
            {
                d.Text(size + "  The quick brown fox: Überschießen, Größe, Maß 43,2 cm/360", 24, y, size, Ink, TextAlign.Left, FontWeight.Regular);
                d.Text("Semibold 0123456789 AVATAR", 1576, y, size, Ink, TextAlign.Right, FontWeight.Semibold);
                y += d.LineHeight(size, FontWeight.Regular) + 6;
            }
            d.Text("Signs: 12° ← ↑ → ↓ ↔ · • – — … „Zitat“ ‚x‘ × ÷ ± ≈ ≤ ≥ − € ™ ✓ ▲ ▼ | unknown: \uE123 | Привет Ελλ", 24, y, 20, Soft, TextAlign.Left, FontWeight.Regular);
            y += 44;
            d.RoundRect(24, y, 460, 330, 12, Panel);
            d.RoundRectOutline(24, y, 460, 330, 12, 1, 0xFF2C333D);
            float[] line = new float[80];
            for (int i = 0; i < 40; i++) { line[2 * i] = 44 + i * 10.8f; line[2 * i + 1] = y + 200 - 60 * (float)Math.Sin(i * 0.3) - i * 2; }
            d.AreaUnder(line, 40, y + 300, 0x604FC3F7, 0x004FC3F7);
            d.Polyline(line, 40, 2.5f, Accent);
            for (int i = 0; i < 40; i += 8) d.Circle(line[2 * i], line[2 * i + 1], 4, Ink);
            d.RoundRect(510, y, 200, 48, 8, Accent);
            d.TextMiddle("Start training", 610, y + 24, 18, Back, TextAlign.Center, FontWeight.Semibold);
            d.RoundRectOutline(510, y + 64, 200, 48, 8, 2, Accent);
            d.TextMiddle("Settings", 610, y + 88, 18, Accent, TextAlign.Center, FontWeight.Semibold);
            for (int i = 0; i < 6; i++) d.Line(520, y + 140 + i * 14, 700, y + 150 + i * 20, 0.5f + i, Ink);
            d.Ring(600, y + 290, 36, 1, Ink);
            d.Ring(600, y + 290, 28, 6, Accent);
            d.Fan(new float[] { 660, y + 320, 700, y + 320, 710, y + 280, 680, y + 255, 650, y + 280 }, 5, 0xFFFFB74D);
            // Mouse path with sharp turns, half transparent, wide
            float[] path = { 760, y + 40, 900, y + 160, 880, y + 60, 1000, y + 80, 1000, y + 200, 1100, y + 30, 1090, y + 220, 780, y + 200 };
            d.Polyline(path, 8, 10, 0x80FFB74D);
            float[] mouse = new float[1000];
            for (int i = 0; i < 500; i++) { mouse[2 * i] = 760 + 340 * (float)(1 - Math.Exp(-i * 0.012)); mouse[2 * i + 1] = y + 290 - 40 * (float)(Math.Sin(i * 0.02) * Math.Exp(-i * 0.004)); }
            d.Polyline(mouse, 500, 1.5f, 0xC04FC3F7);
            d.End();
            t.SavePng(Path.Combine(outDir, "text.png"));
        }

        using (OffscreenTarget t = new OffscreenTarget(1920, 1080))
        {
            RoomHue(d3);
            Scene(t, d, d3, "scene.png", 71, 0, 0, false);
            Scene(t, d, d3, "scene_corner.png", 71, 38, -22, false);
            Scene(t, d, d3, "scope_20.png", 20, 8, 3, true);
            Scene(t, d, d3, "scope_5.png", 5, 9, 4.5f, true);
        }
        Gl.Check("pictures");
        Check("pictures saved, look at them", File.Exists(Path.Combine(outDir, "text.png")), outDir);
    }

    /// <summary>Colours whose channels are equally far apart must stay so in every pixel, however the light falls.</summary>
    static void RoomHue(Draw3D d3)
    {
        int all = 0, wrong = 0, edge = 0, darkest = 255, lightest = 0;
        using (OffscreenTarget t = new OffscreenTarget(1280, 720))
            for (int view = 0; view < 4; view++)
            {
                t.Bind();
                d3.Begin(t.Width, t.Height, view == 3 ? 20 : 71, view * 50, view == 1 ? -25 : view == 2 ? 20 : 0);
                d3.Room(0xFF1A2125, 0xFF131A1E, 0x70474E52);
                d3.End();
                foreach (uint p in t.ReadPixels())
                {
                    int r = (int)(p >> 16 & 255), g = (int)(p >> 8 & 255), b = (int)(p & 255);
                    // Where two faces meet, edge smoothing averages samples and may round a channel by one step.
                    all++;
                    if (Math.Abs(g - r - 7) > 1 || Math.Abs(b - r - 11) > 1) wrong++;
                    else if (g - r != 7 || b - r != 11) edge++;
                    darkest = Math.Min(darkest, g); lightest = Math.Max(lightest, g);
                }
            }
        Check("the room has one hue in every pixel", wrong == 0 && edge < all / 2000 && lightest - darkest > 15, wrong + " pixels differ, " + edge + " of " + all + " by one step at edges, green " + darkest + " to " + lightest);
    }

    static void Scene(OffscreenTarget t, Draw2D d, Draw3D d3, string file, float fov, float yaw, float pitch, bool scope)
    {
        t.Bind();
        d3.Begin(t.Width, t.Height, fov, yaw, pitch);
        d3.Room(0xFF15181D, 0xFF1B2027, 0xFF39424E);
        d3.Target(TargetShape.Ball, 8, 4, 1.6f, Ink, false, 0);
        d3.Target(TargetShape.Cube, 24, -7, 3, Accent, false, 0);
        d3.Target(TargetShape.Square, 14, -6, 1.5f, 0xFFFFB74D, false, 0);
        d3.Target(TargetShape.Ball, -10, 6, 1.6f, Ink, true, 0xFFE53935);
        d3.Target(TargetShape.Cube, -22, 11, 2.5f, Ink, true, 0xFFE53935);
        d3.Target(TargetShape.Square, -34, -5, 2, Ink, true, 0xFFE53935);
        d3.Target(TargetShape.Cube, 0, 0, 1.2f, Accent, true, Black);
        d3.Target(TargetShape.Ball, -13, -4, 1.4f, Accent, false, 0);
        d3.Occluder(-20, -13, -14, 2, 0xFF2A313B);
        d3.End();
        float cx = t.Width / 2f, cy = t.Height / 2f;
        d.Begin(t.Width, t.Height, 1);
        if (scope)
        {
            float r = t.Height * 0.46f;
            d.OutsideCircle(cx, cy, r, 0xF4000000);
            d.Rect(cx - r, cy - 0.5f, 2 * r, 1, 0xC0000000);
            d.Rect(cx - 0.5f, cy - r, 1, 2 * r, 0xC0000000);
        }
        else
        {
            d.Rect(cx - 10, cy - 1, 6, 2, 0xFF00FF9C);
            d.Rect(cx + 4, cy - 1, 6, 2, 0xFF00FF9C);
            d.Rect(cx - 1, cy - 10, 2, 6, 0xFF00FF9C);
            d.Rect(cx - 1, cy + 4, 2, 6, 0xFF00FF9C);
        }
        d.Text("00:42", cx, 24, 28, Ink, TextAlign.Center, FontWeight.Semibold);
        d.End();
        t.SavePng(Path.Combine(outDir, file));
    }

    // ---- load ----

    static void Load(Draw2D d, Draw3D d3)
    {
        const int W = 2560, H = 1440, Warm = 300, Frames = 14400; // one minute at 240 fps
        char[] number = new char[8];
        double[] ms = new double[Frames], cpu = new double[Frames];
        LiveWalk rooms;
        Scenarios.Create("rooms", 60, 1, GameId.Valorant, new RunOptions()).GetWalk(out rooms);
        rooms.Open = 1;
        LiveTarget who = Standing(rooms.Plan.CornersOf(0)[0], rooms.X, rooms.Z);
        using (OffscreenTarget t = new OffscreenTarget(W, H))
        {
            long before = 0;
            int collections = 0;
            for (int f = -Warm; f < Frames; f++)
            {
                if (f == 0) { before = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize; collections = GC.CollectionCount(0); }
                long start = Clock.Now;
                t.Bind();
                float yaw = f * 0.05f;
                d3.Begin(W, H, 71, yaw, 5 * (float)Math.Sin(f * 0.01));
                d3.Room(0xFF15181D, 0xFF1B2027, 0xFF39424E);
                rooms.Z = -2.5 + 0.0005 * (f + Warm);
                if (f % 2 == 0) d3.Rooms(ref rooms, 0xFF15181D, 0xFF1B2027, 0xFF39424E, true, ref who, Ink, true, Black);
                d3.Target(TargetShape.Ball, yaw + 10, 3, 1.5f, Ink, true, Black);
                d3.Target(TargetShape.Cube, yaw - 20, -4, 2, Accent, true, Black);
                d3.Target(TargetShape.Square, yaw + 25, 8, 1.5f, Ink, false, 0);
                d3.Occluder(yaw - 12, yaw - 6, -10, 5, 0xFF2A313B);
                d3.End();
                d.Begin(W, H, 1.5f);
                float cx = W / 3f, cy = H / 3f;
                d.Rect(cx - 7, cy - 1, 14, 2, 0xFF00FF9C);
                d.Rect(cx - 1, cy - 7, 2, 14, 0xFF00FF9C);
                d.Text("Wide flicks", 24, 20, 18, Soft, TextAlign.Left, FontWeight.Regular);
                int n = 0, value = f + Warm + 1;
                for (int v = value; v > 0; v /= 10) n++;
                for (int i = n - 1; i >= 0; i--) { number[i] = (char)('0' + value % 10); value /= 10; }
                d.Text(number, n, cx, 16, 28, Ink, TextAlign.Center, FontWeight.Semibold);
                d.RoundRect(cx - 100, 56, 200, 4, 2, 0x40FFFFFF);
                d.RoundRect(cx - 100, 56, 200 * (f + Warm) / (float)(Warm + Frames), 4, 2, Accent);
                d.End();
                long sent = Clock.Now;
                Gl.Finish();
                if (f >= 0)
                {
                    cpu[f] = Clock.Seconds(sent - start) * 1000;
                    ms[f] = Clock.Seconds(Clock.Now - start) * 1000;
                }
            }
            double bytes = (AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before) / (double)Frames;
            Gl.Check("load");
            Array.Sort(ms);
            Array.Sort(cpu);
            Check("no managed allocation per frame", bytes < 1 && GC.CollectionCount(0) == collections, F("{0:0.000} bytes per frame over {1} frames", bytes, Frames));
            Check("frame time at 2560 x 1440", ms[Frames / 2] < 2, F("ms: median {0:0.000}, 99 % {1:0.000}, worst {2:0.00}; CPU part median {3:0.000}, 99 % {4:0.000}",
                ms[Frames / 2], ms[Frames * 99 / 100], ms[Frames - 1], cpu[Frames / 2], cpu[Frames * 99 / 100]));
        }
    }
}
