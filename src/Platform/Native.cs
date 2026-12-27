// Win32 declarations shared by the platform layer. All signatures are blittable, so calls allocate nothing.
using System;
using System.Runtime.InteropServices;
using System.Security;

namespace AimTrainer.Platform
{
    /// <summary>A failure the player should read, such as a missing OpenGL version.</summary>
    public class PlatformException : Exception
    {
        public PlatformException(string message) : base(message) { }
    }

#pragma warning disable 649 // fields filled in by Windows
    internal struct POINT { public int X, Y; }
    internal struct RECT { public int Left, Top, Right, Bottom; }

    internal struct MSG
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public POINT Pt;
        public uint Private;
    }

    internal unsafe struct MONITORINFOEX
    {
        public int Size;
        public RECT Monitor;
        public RECT Work;
        public uint Flags;
        public fixed char Device[32];
    }

    internal struct WINDOWPLACEMENT
    {
        public int Length, Flags, ShowCmd;
        public POINT Min, Max;
        public RECT Normal;
    }

    internal struct MINMAXINFO { public POINT Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack; }

    internal struct RAWINPUTDEVICE
    {
        public ushort UsagePage, Usage;
        public uint Flags;
        public IntPtr Target;
    }

    /// <summary>RAWINPUT for a mouse, x64 layout (24 byte header, then RAWMOUSE).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 48)]
    internal struct RAWMOUSEINPUT
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public IntPtr Device;
        [FieldOffset(24)] public ushort Flags;
        // The same report when Type is 1, a keyboard
        [FieldOffset(24)] public ushort MakeCode;
        [FieldOffset(26)] public ushort KeyFlags;
        [FieldOffset(28)] public ushort ButtonFlags;
        [FieldOffset(30)] public short ButtonData;
        [FieldOffset(36)] public int LastX;
        [FieldOffset(40)] public int LastY;
    }

    internal struct PIXELFORMATDESCRIPTOR
    {
        public ushort Size, Version;
        public uint Flags;
        public byte PixelType, ColorBits, R, Rs, G, Gs, B, Bs, A, As, Accum, Ar, Ag, Ab, Aa, Depth, Stencil, Aux, Layer, Reserved;
        public uint LayerMask, VisibleMask, DamageMask;
    }
#pragma warning restore 649

    internal delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct WNDCLASSEX
    {
        public int Size;
        public uint Style;
        public WndProcDelegate WndProc;
        public int ClsExtra, WndExtra;
        public IntPtr Instance, Icon, Cursor, Background;
        public string MenuName, ClassName;
        public IntPtr IconSm;
    }

    [SuppressUnmanagedCodeSecurity]
    internal static unsafe class Native
    {
        public const uint WM_MOVE = 0x3, WM_SIZE = 0x5, WM_KILLFOCUS = 0x8, WM_CLOSE = 0x10, WM_QUIT = 0x12, WM_ERASEBKGND = 0x14,
            WM_ACTIVATEAPP = 0x1C, WM_SETCURSOR = 0x20, WM_GETMINMAXINFO = 0x24, WM_DISPLAYCHANGE = 0x7E,
            WM_INPUT = 0xFF, WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_CHAR = 0x102, WM_DEADCHAR = 0x103,
            WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105, WM_SYSCHAR = 0x106, WM_SYSCOMMAND = 0x112,
            WM_MENUCHAR = 0x120, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202,
            WM_MOUSEWHEEL = 0x20A, WM_XBUTTONDOWN = 0x20B, WM_CAPTURECHANGED = 0x215, WM_EXITSIZEMOVE = 0x232, WM_DPICHANGED = 0x2E0;

        [DllImport("kernel32.dll")] public static extern int QueryPerformanceCounter(long* value);
        [DllImport("kernel32.dll")] public static extern int QueryPerformanceFrequency(long* value);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateWaitableTimerExW(IntPtr attributes, string name, uint flags, uint access);
        [DllImport("kernel32.dll")]
        public static extern int SetWaitableTimer(IntPtr timer, long* due, int period, IntPtr routine, IntPtr arg, int resume);
        [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr handle, uint ms);
        [DllImport("kernel32.dll")] public static extern IntPtr CreateEventW(IntPtr attributes, int manual, int initial, IntPtr name);
        [DllImport("kernel32.dll")] public static extern int SetEvent(IntPtr handle);
        [DllImport("kernel32.dll")] public static extern int CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] public static extern int SetThreadPriority(IntPtr thread, int priority);
        [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandleW(IntPtr name);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr LoadLibraryExW(string name, IntPtr file, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern ushort RegisterClassExW(ref WNDCLASSEX cls);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int UnregisterClassW(string name, IntPtr instance);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateWindowExW(uint exStyle, string cls, string title, uint style, int x, int y,
            int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] public static extern int DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] public static extern int IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern int GetMessageW(MSG* msg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] public static extern int PeekMessageW(MSG* msg, IntPtr hwnd, uint min, uint max, uint remove);
        [DllImport("user32.dll")] public static extern int TranslateMessage(MSG* msg);
        [DllImport("user32.dll")] public static extern IntPtr DispatchMessageW(MSG* msg);
        [DllImport("user32.dll")] public static extern int PostMessageW(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern int PostThreadMessageW(uint thread, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern int RegisterRawInputDevices(RAWINPUTDEVICE* devices, uint count, uint size);
        [DllImport("user32.dll")]
        public static extern uint GetRawInputData(IntPtr raw, uint command, void* data, uint* size, uint headerSize);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern int SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int GetClientRect(IntPtr hwnd, RECT* rect);
        [DllImport("user32.dll")] public static extern int GetWindowRect(IntPtr hwnd, RECT* rect);
        [DllImport("user32.dll")] public static extern int ClientToScreen(IntPtr hwnd, POINT* pt);
        [DllImport("user32.dll")] public static extern int ScreenToClient(IntPtr hwnd, POINT* pt);
        [DllImport("user32.dll")] public static extern int GetCursorPos(POINT* pt);
        [DllImport("user32.dll")] public static extern int SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern int ClipCursor(RECT* rect);
        [DllImport("user32.dll")] public static extern int GetClipCursor(RECT* rect);
        [DllImport("user32.dll")] public static extern IntPtr SetCursor(IntPtr cursor);
        [DllImport("user32.dll")] public static extern IntPtr LoadCursorW(IntPtr instance, IntPtr id);
        [DllImport("user32.dll")] public static extern IntPtr LoadIconW(IntPtr instance, IntPtr id);
        [DllImport("user32.dll")] public static extern IntPtr SetCapture(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseCapture();
        [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
        [DllImport("user32.dll")] public static extern int GetKeyNameTextW(int lparam, char* text, int size);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] public static extern int GetMonitorInfoW(IntPtr monitor, MONITORINFOEX* info);
        [DllImport("user32.dll")] public static extern int EnumDisplaySettingsW(char* device, uint mode, byte* devMode);
        [DllImport("user32.dll")] public static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32.dll")] public static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int index);
        [DllImport("user32.dll")]
        public static extern int SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] public static extern int GetWindowPlacement(IntPtr hwnd, WINDOWPLACEMENT* p);
        [DllImport("user32.dll")] public static extern int SetWindowPlacement(IntPtr hwnd, WINDOWPLACEMENT* p);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        // Windows 10 1703 and later; callers catch EntryPointNotFoundException.
        [DllImport("user32.dll")] public static extern int SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")] public static extern int OpenClipboard(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int CloseClipboard();
        [DllImport("user32.dll")] public static extern int EmptyClipboard();
        [DllImport("user32.dll")] public static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll")] public static extern IntPtr SetClipboardData(uint format, IntPtr memory);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalAlloc(uint flags, IntPtr bytes);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalFree(IntPtr memory);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")] public static extern int GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalSize(IntPtr memory);

        [DllImport("gdi32.dll")] public static extern int ChoosePixelFormat(IntPtr dc, PIXELFORMATDESCRIPTOR* pfd);
        [DllImport("gdi32.dll")] public static extern int DescribePixelFormat(IntPtr dc, int format, uint size, PIXELFORMATDESCRIPTOR* pfd);
        [DllImport("gdi32.dll")] public static extern int SetPixelFormat(IntPtr dc, int format, PIXELFORMATDESCRIPTOR* pfd);
        [DllImport("gdi32.dll")] public static extern int SwapBuffers(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern int DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern int DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] public static extern IntPtr GetStockObject(int id);
        [DllImport("gdi32.dll")] public static extern uint GetGlyphIndicesW(IntPtr dc, char* text, int count, ushort* indices, uint flags);
    }
}
