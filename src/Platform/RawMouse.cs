// Raw mouse reports, and the movement keys in drills that need them, stamped on arrival by their own thread.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace AimTrainer.Platform
{
    public struct InputEvent
    {
        public const int LeftDown = 1, LeftUp = 2, RightDown = 4, RightUp = 8;

        public long Qpc;
        /// <summary>Counts, right positive.</summary>
        public int Dx;
        /// <summary>Counts, DOWN positive as Windows reports it. Pitch is up positive, so subtract it.</summary>
        public int Dy;
        public int Buttons;
        /// <summary>120 per notch, away from the player positive.</summary>
        public int Wheel;
        /// <summary>0, or a movement key that changed: scan code, plus 0x100 for the extra keys such as the arrows.</summary>
        public int Key;
        public bool KeyUp;
    }

    /// <summary>
    /// Lock-free ring for exactly one producer thread and one consumer thread. When full, new events are dropped and
    /// counted, so what is read is always in order.
    /// </summary>
    public sealed class MouseRing
    {
        [StructLayout(LayoutKind.Explicit, Size = 256)]
        struct Counters
        {
            // Own cache lines, so the two threads do not slow each other down.
            [FieldOffset(64)] public int Head;
            [FieldOffset(128)] public int Tail;
            [FieldOffset(192)] public int Dropped;
        }

        readonly InputEvent[] items;
        readonly int mask;
        Counters c;

        public MouseRing(int capacity)
        {
            if (capacity < 2 || (capacity & (capacity - 1)) != 0) throw new ArgumentException("capacity must be a power of two");
            items = new InputEvent[capacity];
            mask = capacity - 1;
        }

        public int Dropped { get { return Volatile.Read(ref c.Dropped); } }

        /// <summary>Producer only.</summary>
        public bool Write(ref InputEvent e)
        {
            int head = c.Head;
            if (unchecked(head - Volatile.Read(ref c.Tail)) >= items.Length)
            {
                Volatile.Write(ref c.Dropped, c.Dropped + 1);
                return false;
            }
            items[head & mask] = e;
            Volatile.Write(ref c.Head, unchecked(head + 1));
            return true;
        }

        /// <summary>Consumer only.</summary>
        public bool TryRead(out InputEvent e)
        {
            int tail = c.Tail;
            if (tail == Volatile.Read(ref c.Head)) { e = default(InputEvent); return false; }
            e = items[tail & mask];
            Volatile.Write(ref c.Tail, unchecked(tail + 1));
            return true;
        }

        /// <summary>Consumer only.</summary>
        public void Clear() { Volatile.Write(ref c.Tail, Volatile.Read(ref c.Head)); }
    }

    /// <summary>
    /// Report rate from arrival times. Each batch is a plain mean, which stays right when Windows delivers reports in
    /// bunches. Slow movement skips reports and reads too low, so the upper quartile of recent batches is used.
    /// </summary>
    public sealed class RateMeter
    {
        const int BatchSize = 128, Batches = 16;
        readonly double[] rates = new double[Batches];
        readonly double[] sorted = new double[Batches];
        long last;
        double sum;
        int inBatch, filled, slot;
        double hz;

        /// <summary>0 until enough movement was seen.</summary>
        public double Hz { get { return Volatile.Read(ref hz); } }

        public void AddMoving(long qpc)
        {
            double dt = Clock.Seconds(qpc - last);
            last = qpc;
            if (dt < 0 || dt > 0.012) return; // the mouse was still
            sum += dt;
            if (++inBatch < BatchSize) return;
            rates[slot] = sum > 0 ? inBatch / sum : 0;
            slot = (slot + 1) % Batches;
            if (filled < Batches) filled++;
            sum = 0;
            inBatch = 0;
            Array.Copy(rates, sorted, filled);
            Array.Sort(sorted, 0, filled);
            Volatile.Write(ref hz, sorted[(filled - 1) * 3 / 4]);
        }
    }

    /// <summary>
    /// Turns one Windows report into an event. Absolute positions become differences in screen pixels, kept apart per
    /// device. Used by the input thread only; allocates nothing.
    /// </summary>
    internal sealed class MouseDecoder
    {
        struct Position
        {
            public IntPtr Device;
            public bool Known, Virtual;
            public int X, Y, Width, Height;
        }

        readonly Position[] last = new Position[8];
        int activation, replace;

        /// <summary>The latest report that moved, or the latest from an absolute device, was absolute.</summary>
        public bool Absolute { get; private set; }

        /// <summary>A new activation number forgets all positions. False if the report holds nothing of use.</summary>
        public bool Decode(ref RAWMOUSEINPUT raw, long now, int activation, out InputEvent e)
        {
            const int AbsoluteFlag = 1, VirtualDesktop = 2;
            if ((raw.Flags & AbsoluteFlag) == 0) return Decode(ref raw, now, activation, 0, 0, out e);
            bool all = (raw.Flags & VirtualDesktop) != 0;
            return Decode(ref raw, now, activation, Native.GetSystemMetrics(all ? 78 : 0), Native.GetSystemMetrics(all ? 79 : 1), out e);
        }

        /// <summary>Width and height: pixels the 0..65535 range covers, for absolute reports.</summary>
        internal bool Decode(ref RAWMOUSEINPUT raw, long now, int activation, int width, int height, out InputEvent e)
        {
            const int AbsoluteFlag = 1, VirtualDesktop = 2, Wheel = 0x400;
            if (activation != this.activation)
            {
                this.activation = activation;
                for (int i = 0; i < last.Length; i++) last[i].Known = false;
            }
            e.Key = 0;
            e.KeyUp = false;
            e.Qpc = now;
            e.Dx = raw.LastX;
            e.Dy = raw.LastY;
            e.Buttons = raw.ButtonFlags & 15; // RI_MOUSE_LEFT_BUTTON_DOWN.. have the same bit values
            e.Wheel = (raw.ButtonFlags & Wheel) != 0 ? raw.ButtonData : 0;
            if ((raw.Flags & AbsoluteFlag) != 0)
            {
                Absolute = true;
                Difference(raw.Device, (raw.Flags & VirtualDesktop) != 0, width, height, raw.ButtonFlags != 0, ref e);
            }
            else if (e.Dx != 0 || e.Dy != 0) Absolute = false;
            return e.Dx != 0 || e.Dy != 0 || e.Buttons != 0 || e.Wheel != 0;
        }

        void Difference(IntPtr device, bool all, int width, int height, bool button, ref InputEvent e)
        {
            int rawX = e.Dx, rawY = e.Dy;
            e.Dx = 0;
            e.Dy = 0;
            if (button && rawX == 0 && rawY == 0) return; // some devices send clicks without a position
            // Rounding positions, not differences, so slow movement does not add up to an error.
            int x = (int)((rawX * (long)width + 32767) / 65535), y = (int)((rawY * (long)height + 32767) / 65535);
            int i = 0;
            while (i < last.Length && last[i].Device != device) i++;
            if (i == last.Length)
            {
                i = replace;
                replace = (replace + 1) % last.Length;
                last[i].Known = false;
            }
            Position p = last[i];
            if (p.Known && p.Virtual == all && p.Width == width && p.Height == height)
            {
                e.Dx = x - p.X;
                e.Dy = y - p.Y;
            }
            p.Device = device;
            p.Known = true;
            p.Virtual = all;
            p.Width = width;
            p.Height = height;
            p.X = x;
            p.Y = y;
            last[i] = p;
        }
    }

    public sealed class RawMouse : IDisposable
    {
        /// <summary>
        /// Reports are only recorded while this is true. It starts false: set it each frame, for example
        /// mouse.Active = window.Focused.
        /// </summary>
        public bool Active
        {
            get { return active; }
            set
            {
                if (value && !active) activation++; // absolute devices start from a new position
                active = value;
            }
        }

        /// <summary>
        /// True while the device in use reports positions instead of movement (remote desktop, virtual machine, tablet).
        /// Its movement is then in screen pixels and stops at the screen edge, so aim is not measured exactly.
        /// </summary>
        public volatile bool AbsoluteDevice;

        volatile bool active;
        volatile int[] keys;
        volatile int activation;
        readonly MouseDecoder decoder = new MouseDecoder();

        readonly MouseRing ring = new MouseRing(65536);
        readonly RateMeter meter = new RateMeter();
        Thread thread;
        uint threadId;
        string startError;

        public double MeasuredHz { get { return meter.Hz; } }
        public int Dropped { get { return ring.Dropped; } }

        /// <summary>Starts the input thread. Throws PlatformException if Windows refuses raw input.</summary>
        public void Start()
        {
            if (thread != null) return;
            startError = null;
            using (ManualResetEvent ready = new ManualResetEvent(false))
            {
                Thread t = new Thread(delegate() { Run(ready); });
                t.IsBackground = true;
                t.Name = "Raw mouse";
                t.Priority = ThreadPriority.Highest;
                t.Start();
                ready.WaitOne();
                if (startError != null) { t.Join(); throw new PlatformException(startError); }
                thread = t;
            }
        }

        /// <summary>
        /// The keys to record from now on, null for none. Without any, the program does not listen to the keyboard here at
        /// all; other keys are never recorded.
        /// </summary>
        public void Listen(int[] scanCodes)
        {
            keys = scanCodes;
            if (thread != null) Native.PostThreadMessageW(threadId, KeysChanged, IntPtr.Zero, IntPtr.Zero);
        }

        const uint KeysChanged = 0x8001;

        static unsafe void Keyboard(IntPtr hwnd, bool on)
        {
            RAWINPUTDEVICE d;
            d.UsagePage = 1;
            d.Usage = 6;
            d.Flags = on ? 0x100u : 1u;
            d.Target = on ? hwnd : IntPtr.Zero;
            Native.RegisterRawInputDevices(&d, 1, (uint)sizeof(RAWINPUTDEVICE));
        }

        /// <summary>Next report in arrival order. Call from one thread only.</summary>
        public bool TryRead(out InputEvent e) { return ring.TryRead(out e); }

        /// <summary>Forgets everything not yet read. Call from the reading thread.</summary>
        public void Clear() { ring.Clear(); }

        unsafe void Run(ManualResetEvent ready)
        {
            const uint InputSink = 0x100, Remove = 1;
            threadId = Native.GetCurrentThreadId();
            Native.SetThreadPriority(Native.GetCurrentThread(), 15); // time critical; it sleeps between reports
            MSG msg;
            Native.PeekMessageW(&msg, IntPtr.Zero, 0, 0, 0); // creates the queue, so WM_QUIT cannot get lost

            // A message-only window of a system class: messages are read straight from the queue, no callback needed.
            IntPtr hwnd = Native.CreateWindowExW(0, "Static", null, 0, 0, 0, 0, 0, new IntPtr(-3), IntPtr.Zero,
                IntPtr.Zero, IntPtr.Zero);
            RAWINPUTDEVICE device;
            device.UsagePage = 1;
            device.Usage = 2;
            device.Flags = InputSink;
            device.Target = hwnd;
            if (hwnd == IntPtr.Zero || Native.RegisterRawInputDevices(&device, 1, (uint)sizeof(RAWINPUTDEVICE)) == 0)
            {
                startError = "Windows did not allow raw mouse input (error " + Marshal.GetLastWin32Error() + ").";
                if (hwnd != IntPtr.Zero) Native.DestroyWindow(hwnd);
                ready.Set();
                return;
            }
            ready.Set();
            bool listening = keys != null;
            if (listening) Keyboard(hwnd, true);

            while (Native.GetMessageW(&msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.Message == KeysChanged && msg.Hwnd == IntPtr.Zero)
                {
                    if (listening != (keys != null)) { listening = !listening; Keyboard(hwnd, listening); }
                    continue;
                }
                if (msg.Message != Native.WM_INPUT) { Native.DispatchMessageW(&msg); continue; }
                long now = Clock.Now;
                if (Active) Record(msg.LParam, now);
                Native.DefWindowProcW(msg.Hwnd, msg.Message, msg.WParam, msg.LParam); // frees the report
            }

            if (listening) Keyboard(hwnd, false);
            device.Flags = Remove;
            device.Target = IntPtr.Zero;
            Native.RegisterRawInputDevices(&device, 1, (uint)sizeof(RAWINPUTDEVICE));
            Native.DestroyWindow(hwnd);
        }

        unsafe void Record(IntPtr handle, long now)
        {
            const uint Input = 0x10000003;
            RAWMOUSEINPUT raw;
            uint size = (uint)sizeof(RAWMOUSEINPUT);
            uint got = Native.GetRawInputData(handle, Input, &raw, &size, 24);
            if (got == uint.MaxValue || got == 0) return;
            InputEvent e;
            if (raw.Type == 1)
            {
                if (KeyOf(ref raw, now, keys, out e)) ring.Write(ref e);
                return;
            }
            if (raw.Type != 0) return;
            if (!decoder.Decode(ref raw, now, activation, out e)) return;
            AbsoluteDevice = decoder.Absolute;
            if (e.Dx != 0 || e.Dy != 0) meter.AddMoving(now);
            ring.Write(ref e);
        }

        /// <summary>False for every key that is not one of these.</summary>
        internal static bool KeyOf(ref RAWMOUSEINPUT raw, long now, int[] keys, out InputEvent e)
        {
            e = default(InputEvent);
            // 4: the odd first half of the Pause key
            if (keys == null || (raw.KeyFlags & 4) != 0) return false;
            int code = raw.MakeCode & 0xFF | ((raw.KeyFlags & 2) != 0 ? 0x100 : 0);
            if (Array.IndexOf(keys, code) < 0) return false;
            e.Qpc = now;
            e.Key = code;
            e.KeyUp = (raw.KeyFlags & 1) != 0;
            return true;
        }

        public void Dispose()
        {
            if (thread == null) return;
            Native.PostThreadMessageW(threadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            thread.Join(2000);
            thread = null;
        }
    }
}
