// Time source and frame pacing.
using System;
using System.Threading;

namespace AimTrainer.Platform
{
    public static class Clock
    {
        public static readonly long Frequency = ReadFrequency();
        static readonly double secondsPerTick = 1.0 / Frequency;

        /// <summary>QueryPerformanceCounter ticks.</summary>
        public static unsafe long Now
        {
            get { long t; Native.QueryPerformanceCounter(&t); return t; }
        }

        public static double Seconds(long ticks) { return ticks * secondsPerTick; }

        static unsafe long ReadFrequency() { long f; Native.QueryPerformanceFrequency(&f); return f; }
    }

    /// <summary>
    /// Holds the loop to Cap frames per second. Call Wait() before reading input, not after drawing, so the wait
    /// does not age the input.
    /// </summary>
    public sealed class FrameLimiter : IDisposable
    {
        /// <summary>Frames per second; 0 or less means no limit.</summary>
        public double Cap;

        // The timer is trusted up to this long before the deadline, the rest is spun. It adapts to how late the timer
        // really wakes on this PC.
        const double MinSpin = 0.0003, MaxSpin = 0.002;
        double spin = 0.0008;
        IntPtr timer;
        long next;

        public FrameLimiter()
        {
            const uint HighResolution = 2, AllAccess = 0x1F0003;
            timer = Native.CreateWaitableTimerExW(IntPtr.Zero, null, HighResolution, AllAccess);
            if (timer == IntPtr.Zero) // before Windows 10 1803: about 1 to 15 ms, so spin longer
            {
                timer = Native.CreateWaitableTimerExW(IntPtr.Zero, null, 0, AllAccess);
                spin = MaxSpin;
            }
        }

        public unsafe void Wait()
        {
            long now = Clock.Now;
            if (!(Cap > 0)) { next = now; return; }
            long period = (long)(Clock.Frequency / Cap);
            next += period;
            // First call, a new cap, or a long stall: start over instead of racing to catch up.
            if (next < now - period || next > now + period) next = now + period;

            double sleep = Clock.Seconds(next - now) - spin;
            if (sleep > 0.0002 && timer != IntPtr.Zero)
            {
                long due = -(long)(sleep * 1e7);
                if (Native.SetWaitableTimer(timer, &due, 0, IntPtr.Zero, IntPtr.Zero, 0) != 0)
                {
                    Native.WaitForSingleObject(timer, 1000);
                    double late = Clock.Seconds(Clock.Now - now) - sleep;
                    double want = Math.Min(MaxSpin, Math.Max(MinSpin, late * 1.25));
                    spin = want > spin ? want : spin + (want - spin) * 0.01;
                }
            }
            while (Clock.Now < next) Thread.SpinWait(10);
        }

        public void Dispose()
        {
            if (timer != IntPtr.Zero) Native.CloseHandle(timer);
            timer = IntPtr.Zero;
        }
    }
}
