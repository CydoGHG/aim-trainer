// The one window: OpenGL surface, keyboard, menu mouse, fullscreen, mouse capture, clipboard. Use from one thread.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace AimTrainer.Platform
{
    public struct KeyEvent
    {
        /// <summary>VK_ code. 0 for a further character of the same key press (rare, dead keys).</summary>
        public int VirtualKey;
        /// <summary>Which key on the keyboard, whatever is printed on it: scan code, plus 0x100 for the extra keys such as the arrows.</summary>
        public int Scan;
        /// <summary>The printable character the key press typed, or '\0'.</summary>
        public char Char;
        public bool Down;
        /// <summary>Ctrl is held; false for AltGr, so Ctrl shortcuts do not fire while typing @ or {.</summary>
        public bool Ctrl;
        public bool Alt;
        public bool Shift;
        /// <summary>Sent again because the key is held.</summary>
        public bool Repeat;
    }

    public sealed unsafe class AppWindow : IDisposable
    {
        const uint OverlappedWindow = 0x00CF0000, Popup = 0x80000000, Visible = 0x10000000, ClipChildren = 0x02000000;

        readonly bool hidden;
        readonly string className;
        readonly WndProcDelegate wndProc; // keeps the callback alive
        readonly IntPtr instance, dc, rc, arrow;
        readonly KeyEvent[] keys = new KeyEvent[256];
        IntPtr hwnd;
        int keyHead, keyTail;
        bool fullscreen, captured, vsync, monitorDirty;
        WINDOWPLACEMENT restore;
        POINT cursorBefore;

        /// <summary>Client size in pixels. Keeps the last real size while minimised.</summary>
        public int Width { get; private set; }
        public int Height { get; private set; }
        public bool Minimized { get; private set; }
        /// <summary>Set once the player closes the window. The window stays until Dispose.</summary>
        public bool CloseRequested { get; private set; }
        public bool Focused { get; private set; }
        /// <summary>Also catches a switch away and back between two frames.</summary>
        public bool LostFocus { get; private set; }
        /// <summary>Whole Hz as Windows reports it, for the monitor the window is on.</summary>
        public double RefreshHz { get; private set; }
        /// <summary>1.0 at 100 %, 1.5 at 150 %.</summary>
        public double DpiScale { get; private set; }
        public IntPtr Handle { get { return hwnd; } }

        public int MouseX { get; private set; }
        public int MouseY { get; private set; }
        /// <summary>Left button went down or up since the previous Pump.</summary>
        public bool MousePressed { get; private set; }
        public bool MouseReleased { get; private set; }
        public bool MouseBack { get; private set; }
        public bool MouseDown { get; private set; }
        /// <summary>Since the previous Pump; 120 per notch, away from the player positive.</summary>
        public int WheelDelta { get; private set; }
        /// <summary>Turns false by itself when focus is lost, and stays false until CaptureMouse(true) is called.</summary>
        public bool MouseCaptured { get { return captured; } }

        /// <summary>A hidden window is never shown, never focused, and never touches the cursor.</summary>
        public AppWindow(string title, bool hidden) : this(title, hidden, false) { }

        public AppWindow(string title, bool hidden, bool deferShow)
        {
            this.hidden = hidden;
            EnableDpiAwareness();
            instance = Native.GetModuleHandleW(IntPtr.Zero);
            arrow = Native.LoadCursorW(IntPtr.Zero, new IntPtr(32512));
            wndProc = WndProc;
            className = "AimTrainer" + Guid.NewGuid().ToString("N");
            RefreshHz = 60;
            DpiScale = 1;

            WNDCLASSEX cls = new WNDCLASSEX();
            cls.Size = Marshal.SizeOf(typeof(WNDCLASSEX));
            cls.Style = 0x20; // own DC
            cls.WndProc = wndProc;
            cls.Instance = instance;
            cls.Cursor = arrow;
            cls.Background = Native.GetStockObject(4); // black, no white flash
            cls.Icon = Native.LoadIconW(instance, new IntPtr(32512)); // the id csc gives /win32icon; zero if there is none
            cls.ClassName = className;
            if (Native.RegisterClassExW(ref cls) == 0) throw new PlatformException("Windows could not register the window class.");

            const uint ToolWindow = 0x80, NoActivate = 0x08000000;
            const int UseDefault = unchecked((int)0x80000000);
            hwnd = Native.CreateWindowExW(hidden ? ToolWindow | NoActivate : 0, className, title,
                OverlappedWindow | ClipChildren, UseDefault, UseDefault, 1280, 800, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
            if (hwnd == IntPtr.Zero)
            {
                Native.UnregisterClassW(className, instance);
                throw new PlatformException("Windows could not create the window.");
            }
            try
            {
                dc = Native.GetDC(hwnd);
                rc = Gl.CreateContext(dc);
            }
            catch { DestroyWindow(); throw; }

            UpdateMonitor();
            if (!hidden) CentreOnMonitor();
            UpdateSize();
            SetVsync(false);
            if (!deferShow) Show();
        }

        /// <summary>The app can load its preferred frame style before making its first window visible.</summary>
        public void Show()
        {
            if (hidden || Native.IsWindowVisible(hwnd) != 0) return;
            Native.ShowWindow(hwnd, 5);
            Native.SetForegroundWindow(hwnd);
            Focused = Native.GetForegroundWindow() == hwnd;
        }

        static void EnableDpiAwareness()
        {
            IntPtr perMonitorV2 = new IntPtr(-4);
            try
            {
                // Fails harmlessly when the manifest has already set it. The thread call covers a host that set less.
                Native.SetProcessDpiAwarenessContext(perMonitorV2);
                Native.SetThreadDpiAwarenessContext(perMonitorV2);
            }
            catch (EntryPointNotFoundException) { } // before Windows 10 1703: Windows scales the window
        }

        void UpdateMonitor()
        {
            try { uint dpi = Native.GetDpiForWindow(hwnd); if (dpi > 0) DpiScale = dpi / 96.0; }
            catch (EntryPointNotFoundException) { }
            MONITORINFOEX mi;
            if (!ReadMonitor(&mi)) return;
            const int DevModeSize = 220, SizeAt = 68, FrequencyAt = 184;
            const uint Current = 0xFFFFFFFF;
            byte* mode = stackalloc byte[DevModeSize];
            for (int i = 0; i < DevModeSize; i++) mode[i] = 0;
            *(ushort*)(mode + SizeAt) = DevModeSize;
            if (Native.EnumDisplaySettingsW(mi.Device, Current, mode) == 0) return;
            int hz = *(int*)(mode + FrequencyAt);
            if (hz > 1) RefreshHz = hz; // 0 and 1 mean "hardware default"
        }

        bool ReadMonitor(MONITORINFOEX* mi)
        {
            mi->Size = sizeof(MONITORINFOEX);
            return Native.GetMonitorInfoW(Native.MonitorFromWindow(hwnd, 2), mi) != 0;
        }

        void CentreOnMonitor()
        {
            MONITORINFOEX mi;
            if (!ReadMonitor(&mi)) return;
            RECT a = mi.Work;
            int w = Math.Min((int)(1280 * DpiScale), a.Right - a.Left), h = Math.Min((int)(800 * DpiScale), a.Bottom - a.Top);
            Native.SetWindowPos(hwnd, IntPtr.Zero, a.Left + (a.Right - a.Left - w) / 2, a.Top + (a.Bottom - a.Top - h) / 2, w, h, 0x14);
        }

        void UpdateSize()
        {
            RECT r;
            Native.GetClientRect(hwnd, &r);
            Minimized = r.Right <= 0 || r.Bottom <= 0;
            if (Minimized) return;
            Width = r.Right;
            Height = r.Bottom;
        }

        const int WindowStyle = -16;
        const uint FrameChanged = 0x20, NoZOrder = 0x4, NoActivate = 0x10, NoMoveNoSize = 0x3;

        /// <summary>Fill the current display at its desktop resolution, keeping Windows in charge of focus.</summary>
        public bool Fullscreen
        {
            get { return fullscreen; }
            set
            {
                if (value == fullscreen || Minimized) return;
                WINDOWPLACEMENT before;
                before.Length = sizeof(WINDOWPLACEMENT);
                MONITORINFOEX mi;
                if (Native.GetWindowPlacement(hwnd, &before) == 0 || !ReadMonitor(&mi)) return;

                // Do not show a window still being prepared for its first frame, or a hidden test window.
                uint visible = Native.IsWindowVisible(hwnd) != 0 ? Visible : 0u;
                uint style = (value ? Popup : OverlappedWindow) | visible | ClipChildren;
                IntPtr previous = Native.SetWindowLongPtrW(hwnd, WindowStyle, new IntPtr((long)style));
                if (previous == IntPtr.Zero) return;
                fullscreen = value;
                if (value) restore = before;
                bool ok = value ? FitMonitor(mi.Monitor) : RestoreWindow(restore, visible != 0);
                if (!ok)
                {
                    fullscreen = !value;
                    Native.SetWindowLongPtrW(hwnd, WindowStyle, previous);
                    if (fullscreen) FitMonitor(mi.Monitor);
                    else RestoreWindow(before, visible != 0);
                }
                UpdateMonitor();
                UpdateSize();
                if (captured && Focused) ConfineCursor();
            }
        }

        bool RestoreWindow(WINDOWPLACEMENT p, bool visible)
        {
            // Preserve a maximized window's normal rectangle as well as its maximized state.
            if (!visible) p.ShowCmd = 0;
            else if (p.ShowCmd == 0) p.ShowCmd = 1;
            return Native.SetWindowPlacement(hwnd, &p) != 0 &&
                Native.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, FrameChanged | NoZOrder | NoActivate | NoMoveNoSize) != 0;
        }

        bool FitMonitor(RECT m)
        {
            return Native.SetWindowPos(hwnd, IntPtr.Zero, m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top,
                FrameChanged | NoZOrder | NoActivate) != 0;
        }

        // Coalesce move, DPI and display changes after Windows has finished moving the window.
        // Never fit a minimized window, or take focus from an app the player switched to.
        void RefreshDisplay()
        {
            if (!monitorDirty || Minimized) return;
            monitorDirty = false;
            MONITORINFOEX mi;
            RECT r;
            if (fullscreen && ReadMonitor(&mi) && Native.GetWindowRect(hwnd, &r) != 0)
            {
                RECT m = mi.Monitor;
                if (r.Left != m.Left || r.Top != m.Top || r.Right != m.Right || r.Bottom != m.Bottom)
                    FitMonitor(m);
            }
            UpdateMonitor();
            UpdateSize();
        }

        /// <summary>Handles everything Windows sent. Call once per frame. Blocks while the player drags the window.</summary>
        public void Pump()
        {
            LostFocus = false;
            MousePressed = false;
            MouseReleased = false;
            MouseBack = false;
            WheelDelta = 0;
            MSG msg;
            while (Native.PeekMessageW(&msg, IntPtr.Zero, 0, 0, 1) != 0)
            {
                if (msg.Message == Native.WM_QUIT) { CloseRequested = true; continue; }
                bool down = msg.Message == Native.WM_KEYDOWN || msg.Message == Native.WM_SYSKEYDOWN;
                if (down || msg.Message == Native.WM_KEYUP || msg.Message == Native.WM_SYSKEYUP) OnKey(&msg, down);
                Native.DispatchMessageW(&msg);
            }
            RefreshDisplay();
            Focused = !hidden && !Minimized && Native.GetForegroundWindow() == hwnd;
            if (captured)
            {
                if (!Focused) ReleaseMouse(false);
                else ConfineCursor(); // Windows drops the confinement now and then
            }
        }

        void OnKey(MSG* msg, bool down)
        {
            KeyEvent e = new KeyEvent();
            e.VirtualKey = (int)msg->WParam.ToInt64();
            e.Down = down;
            e.Scan = (int)(msg->LParam.ToInt64() >> 16) & 0x1FF;
            // Hidden windows receive synthetic messages only. The thread's inherited
            // modifier state must not turn a scripted F11 into Ctrl+F11 or Alt+F11.
            bool ctrl = !hidden && Native.GetKeyState(0x11) < 0;
            // The context bit belongs to this event even if Alt was released before the next frame.
            bool alt = (msg->LParam.ToInt64() & 0x20000000) != 0 || (!hidden && Native.GetKeyState(0x12) < 0);
            e.Ctrl = ctrl && !alt;
            e.Alt = alt;
            e.Shift = !hidden && Native.GetKeyState(0x10) < 0;
            e.Repeat = down && (msg->LParam.ToInt64() & 0x40000000) != 0;
            if (!down || (alt && e.VirtualKey == 0x0D)) { AddKey(ref e); return; }

            // TranslateMessage queues what the key typed; fetch it now so key and character arrive as one event.
            Native.TranslateMessage(msg);
            MSG typed;
            bool first = true;
            while (Native.PeekMessageW(&typed, msg->Hwnd, Native.WM_CHAR, Native.WM_DEADCHAR, 1) != 0)
            {
                if (typed.Message != Native.WM_CHAR) continue;
                char c = (char)typed.WParam.ToInt64();
                e.Char = c >= ' ' && c != 127 ? c : '\0';
                if (!first) e.VirtualKey = 0;
                if (first || e.Char != 0) AddKey(ref e);
                first = false;
            }
            if (first) AddKey(ref e);
        }

        void AddKey(ref KeyEvent e)
        {
            if (keyHead - keyTail == keys.Length) return;
            keys[keyHead++ & (keys.Length - 1)] = e;
        }

        /// <summary>What is printed on this key in the player's keyboard layout.</summary>
        public static string KeyName(int scan)
        {
            char* text = stackalloc char[64];
            int n = Native.GetKeyNameTextW((scan & 0x1FF) << 16, text, 64);
            return n > 0 ? new string(text, 0, n) : "Key " + scan;
        }

        /// <summary>Next key event in order. Unread events are kept for later frames, up to 256.</summary>
        public bool TryReadKey(out KeyEvent e)
        {
            if (keyHead == keyTail) { e = default(KeyEvent); return false; }
            e = keys[keyTail++ & (keys.Length - 1)];
            return true;
        }

        /// <summary>Hides the cursor and holds it in the window, or gives it back. Does nothing without focus.</summary>
        public void CaptureMouse(bool on)
        {
            if (hidden || on == captured) return;
            if (!on) { ReleaseMouse(true); return; }
            if (Native.GetForegroundWindow() != hwnd) return;
            POINT p;
            Native.GetCursorPos(&p);
            cursorBefore = p;
            captured = true;
            Native.SetCursor(IntPtr.Zero);
            ConfineCursor();
        }

        void ConfineCursor()
        {
            // One spot in the middle: no hot corners, no hover, and clicks always land in the window.
            POINT o = new POINT();
            Native.ClientToScreen(hwnd, &o);
            RECT want, have;
            want.Left = o.X + Width / 2;
            want.Top = o.Y + Height / 2;
            want.Right = want.Left + 1;
            want.Bottom = want.Top + 1;
            Native.GetClipCursor(&have);
            if (have.Left != want.Left || have.Top != want.Top || have.Right != want.Right || have.Bottom != want.Bottom)
                Native.ClipCursor(&want);
        }

        void ReleaseMouse(bool putBack)
        {
            if (!captured) return;
            captured = false;
            Native.ClipCursor(null);
            if (!putBack) return;
            Native.SetCursorPos(cursorBefore.X, cursorBefore.Y);
            Native.SetCursor(arrow);
        }

        public void SetVsync(bool on)
        {
            vsync = on;
            Gl.SetSwapInterval(on ? 1 : 0);
        }

        public void Swap()
        {
            if (hidden) return;
            Native.SwapBuffers(dc);
            // With vsync the driver would queue finished frames, each one a refresh of extra delay.
            if (vsync) Gl.glFinish();
        }

        // ---- clipboard ----

        const uint UnicodeText = 13;

        /// <summary>The clipboard's text, or "" if it holds none or another program keeps it locked.</summary>
        public string GetClipboardText()
        {
            if (!OpenClipboard()) return "";
            try
            {
                IntPtr memory = Native.GetClipboardData(UnicodeText);
                if (memory == IntPtr.Zero) return "";
                char* p = (char*)Native.GlobalLock(memory);
                if (p == null) return "";
                try
                {
                    // Written by another program, so do not rely on the terminating zero.
                    long max = Native.GlobalSize(memory).ToInt64() / 2;
                    int n = 0;
                    while (n < max && n < 1 << 20 && p[n] != 0) n++;
                    return new string(p, 0, n);
                }
                finally { Native.GlobalUnlock(memory); }
            }
            finally { Native.CloseClipboard(); }
        }

        /// <summary>False if another program keeps the clipboard locked.</summary>
        public bool SetClipboardText(string text)
        {
            const uint Moveable = 2;
            if (text == null) text = "";
            IntPtr memory = Native.GlobalAlloc(Moveable, new IntPtr((text.Length + 1) * 2L));
            if (memory == IntPtr.Zero) return false;
            char* p = (char*)Native.GlobalLock(memory);
            for (int i = 0; i < text.Length; i++) p[i] = text[i];
            p[text.Length] = '\0';
            Native.GlobalUnlock(memory);
            bool ok = false;
            if (OpenClipboard())
            {
                Native.EmptyClipboard();
                ok = Native.SetClipboardData(UnicodeText, memory) != IntPtr.Zero; // Windows owns the memory from here
                Native.CloseClipboard();
            }
            if (!ok) Native.GlobalFree(memory);
            return ok;
        }

        bool OpenClipboard()
        {
            for (int i = 0; i < 10; i++) // clipboard managers hold it for a moment after every change
            {
                if (Native.OpenClipboard(hwnd) != 0) return true;
                Thread.Sleep(5);
            }
            return false;
        }

        // ---- messages ----

        IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            long wp = w.ToInt64(), lp = l.ToInt64();
            switch (msg)
            {
                case Native.WM_CLOSE:
                    CloseRequested = true;
                    return IntPtr.Zero;
                case Native.WM_ERASEBKGND:
                    return new IntPtr(1);
                case Native.WM_SIZE:
                    if (wp == 1) Minimized = true; // SIZE_MINIMIZED
                    else if (h == hwnd) UpdateSize();
                    if (fullscreen) monitorDirty = true;
                    return IntPtr.Zero;
                case Native.WM_MOVE:
                    // A keyboard move to another display need not send WM_EXITSIZEMOVE.
                case Native.WM_EXITSIZEMOVE:
                case Native.WM_DISPLAYCHANGE:
                    monitorDirty = true;
                    break;
                case Native.WM_DPICHANGED:
                    DpiScale = (wp & 0xFFFF) / 96.0;
                    monitorDirty = true;
                    if (!fullscreen && !hidden)
                    {
                        RECT* r = (RECT*)l;
                        Native.SetWindowPos(h, IntPtr.Zero, r->Left, r->Top, r->Right - r->Left, r->Bottom - r->Top, 0x14);
                    }
                    return IntPtr.Zero;
                case Native.WM_GETMINMAXINFO:
                    if (!fullscreen)
                    {
                        MINMAXINFO* m = (MINMAXINFO*)l;
                        m->MinTrack.X = (int)(960 * DpiScale);
                        m->MinTrack.Y = (int)(600 * DpiScale);
                    }
                    return IntPtr.Zero;
                case Native.WM_KILLFOCUS:
                    LoseFocus();
                    return IntPtr.Zero;
                case Native.WM_ACTIVATEAPP:
                    if (wp == 0) LoseFocus();
                    break;
                case Native.WM_SETCURSOR:
                    if ((lp & 0xFFFF) != 1) break; // borders keep their resize cursors
                    Native.SetCursor(captured ? IntPtr.Zero : arrow);
                    return new IntPtr(1);
                case Native.WM_SYSCHAR:
                    return IntPtr.Zero; // Alt+letter would beep
                case Native.WM_MENUCHAR:
                    return new IntPtr(1 << 16);
                case Native.WM_SYSCOMMAND:
                    if ((wp & 0xFFF0) == 0xF100) return IntPtr.Zero; // Alt and F10 would open the window menu and stall
                    break;
                case Native.WM_MOUSEMOVE:
                    SetMouse(lp);
                    return IntPtr.Zero;
                case Native.WM_LBUTTONDOWN:
                    SetMouse(lp);
                    MousePressed = true;
                    MouseDown = true;
                    if (!hidden) Native.SetCapture(h); // so a drag that leaves the window still ends
                    return IntPtr.Zero;
                case Native.WM_LBUTTONUP:
                    SetMouse(lp);
                    if (MouseDown) MouseReleased = true;
                    MouseDown = false;
                    if (!hidden) Native.ReleaseCapture();
                    return IntPtr.Zero;
                case Native.WM_CAPTURECHANGED:
                    MouseDown = false;
                    return IntPtr.Zero;
                case Native.WM_MOUSEWHEEL:
                    WheelDelta += (short)(wp >> 16);
                    return IntPtr.Zero;
                case Native.WM_XBUTTONDOWN:
                    if ((wp >> 16 & 0xFFFF) == 1) MouseBack = true;
                    return new IntPtr(1);
            }
            return Native.DefWindowProcW(h, msg, w, l);
        }

        void SetMouse(long lp)
        {
            MouseX = (short)(lp & 0xFFFF);
            MouseY = (short)((lp >> 16) & 0xFFFF);
        }

        void LoseFocus()
        {
            LostFocus = true;
            Focused = false;
            MouseDown = false;
            ReleaseMouse(false);
        }

        void DestroyWindow()
        {
            if (hwnd == IntPtr.Zero) return;
            Native.DestroyWindow(hwnd);
            hwnd = IntPtr.Zero;
            Native.UnregisterClassW(className, instance);
        }

        public void Dispose()
        {
            if (hwnd == IntPtr.Zero) return;
            ReleaseMouse(true);
            Gl.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            Gl.wglDeleteContext(rc);
            DestroyWindow();
        }
    }
}
