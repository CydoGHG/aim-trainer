// Short sounds, mixed on their own thread and sent straight to the Windows audio engine (WASAPI).
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using AimTrainer.Core;

namespace AimTrainer.Platform
{
    public enum SoundId { Hit, Miss, Tick, Done, Flash, Head, Bloom }

    /// <summary>
    /// Play only leaves a note for the mixer thread, so it never waits and never allocates. Without an audio device
    /// nothing is heard and nothing fails; the mixer looks for one again every few seconds.
    /// </summary>
    public sealed unsafe class Sound : IDisposable
    {
        struct Voice
        {
            public float[] Data;
            public int Position, End;
            public float Left, Right;
            public double Step;
            public float ChangeLeft, ChangeRight;
        }

        const int QueueSize = 64, Voices = 16, Kinds = (int)SoundId.Bloom + 1;
        readonly Voice[] queue = new Voice[QueueSize];
        int head, tail;
        readonly Voice[] voices = new Voice[Voices];
        readonly float[][] clips = new float[Kinds][];
        readonly float[][] classic = new float[Kinds][];
        readonly float[][] steps = new float[4][];
        readonly float[][] incoming = new float[Enum.GetValues(typeof(FlashModel)).Length][];
        readonly float[][] impacts = new float[Enum.GetValues(typeof(FlashModel)).Length][];
        float[] ring;
        int sampleRate, fadeFrames;
        readonly Thread thread;
        readonly IntPtr wake; // set by Windows when it wants data, and by Dispose
        volatile bool stop, running;
        double latency;

        /// <summary>True while an audio device is open.</summary>
        public bool Running { get { return running; } }
        /// <summary>Most sound kept queued ahead of the audio engine, in milliseconds.</summary>
        public double QueuedMs { get { return Volatile.Read(ref latency) * 1000; } }

        public Sound()
        {
            wake = Native.CreateEventW(IntPtr.Zero, 0, 0, IntPtr.Zero);
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Name = "Sound";
            thread.Priority = ThreadPriority.Highest;
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        /// <summary>Volume 0..1. Call from one thread only.</summary>
        public void Play(SoundId id, double volume, bool useClassic = false)
        {
            if (running) Queue((useClassic ? classic : clips)[(int)id], volume, 0, 0);
        }

        public void PlayStep(int index, double volume, bool mono)
        {
            if (running) Queue(steps[index & 3], volume, mono ? 0 : (index & 1) == 0 ? -0.085 : 0.085,
                0, (index & 4) == 0 ? 1 : 0.965);
        }

        public void PlayIncoming(FlashModel model, double bearing, double volume, double secondsLeft)
        {
            if (!running || secondsLeft < 0.035) return;
            // Throws emerge close to centre. Widen their bearings so the two sides are distinguishable.
            float[] cue = incoming[(int)model];
            if (cue == null) return;
            // Fit a quick throw without losing the end of its warning. Longer throws retain the natural pitch.
            double step = Math.Max(0.84, Math.Min(1.23, cue.Length / (secondsLeft * sampleRate)));
            Queue(cue, volume, 3.6 * Math.Sin(bearing * Math.PI / 180), secondsLeft, step, true);
        }

        public void PlayFlash(FlashModel model, double bearing, double volume, bool blocked, double blindSeconds, double ringVolume = 0.7)
        {
            if (!running) return;
            double pan = 0.65 * Math.Sin(bearing * Math.PI / 180);
            if (blocked)
            {
                Queue(clips[(int)SoundId.Flash], volume * 0.48, pan, 0);
                return;
            }
            double exposure = Math.Min(1, blindSeconds);
            Queue(impacts[(int)model], volume * (0.7 + 0.3 * exposure), pan, 0);
            if (blindSeconds > Flash.Dodged) Queue(ring, volume * exposure * ringVolume, 0, blindSeconds);
        }

        void Queue(float[] data, double volume, double pan, double seconds, double step = 1, bool approach = false)
        {
            if (!(volume > 0) || data == null || data.Length == 0) return;
            int h = head;
            if (h - Volatile.Read(ref tail) >= QueueSize) return;
            pan = Math.Max(-0.65, Math.Min(0.65, pan));
            volume = Math.Min(1, volume);
            int frames = (int)(data.Length / step);
            if (seconds > 0) frames = Math.Min(frames, (int)(seconds * sampleRate));
            if (frames < 1) return;
            double left = volume * Math.Sqrt(1 - pan), right = volume * Math.Sqrt(1 + pan);
            // Glide toward the centre during flight. Gain changes are applied in the mixer, never on a frame tick.
            queue[h & (QueueSize - 1)] = new Voice {
                Data = data, End = frames, Step = step, Left = (float)left, Right = (float)right,
                ChangeLeft = approach ? (float)((volume * Math.Sqrt(1 - 0.32 * pan) - left) / frames) : 0,
                ChangeRight = approach ? (float)((volume * Math.Sqrt(1 + 0.32 * pan) - right) / frames) : 0
            };
            Volatile.Write(ref head, h + 1);
        }

        public void Dispose()
        {
            if (stop) return;
            stop = true;
            Native.SetEvent(wake);
            if (thread.Join(2000)) Native.CloseHandle(wake);
        }

        // ---- the sounds ----

        /// <summary>Samples in -1..1, starting and ending at silence.</summary>
        public static float[] Synthesize(SoundId id, int rate)
        {
            return FlashClip(id == SoundId.Flash ? "flash" : id.ToString(), rate);
        }

        static float[] Classic(SoundId id, int rate, float[] sample)
        {
            switch (id)
            {
                case SoundId.Head: return Tone(rate, 0.10, 1420, 2100, 43, 0.5);
                case SoundId.Hit: return Tone(rate, 0.09, 1175, 1760, 45, 0.5);
                case SoundId.Miss: return Tone(rate, 0.09, 190, 150, 40, 0.45);
                case SoundId.Flash: case SoundId.Bloom: return sample;
                case SoundId.Tick: return Tone(rate, 0.04, 900, 900, 110, 0.4);
                default:
                    float[] a = Tone(rate, 0.5, 659.3, 659.3, 8, 0.32), b = Tone(rate, 0.5, 987.8, 987.8, 8, 0.32);
                    int gap = rate / 9;
                    float[] both = new float[b.Length + gap];
                    for (int i = 0; i < a.Length; i++) both[i] += a[i];
                    for (int i = 0; i < b.Length; i++) both[i + gap] += b[i];
                    return both;
            }
        }

        // Embedded mono PCM16. Convert once when the output device opens.
        internal static float[] FlashClip(string name, int rate)
        {
            const int sourceRate = 48000;
            using (Stream stream = typeof(Sound).Assembly.GetManifestResourceStream(name + ".pcm"))
            {
                if (stream == null) return null;
                using (BinaryReader reader = new BinaryReader(stream))
                {
                    int count = (int)stream.Length / 2;
                    short[] samples = new short[count + 1];
                    Buffer.BlockCopy(reader.ReadBytes(count * 2), 0, samples, 0, count * 2);
                    float[] clip = new float[(int)((long)count * rate / sourceRate)];
                    for (int i = 0; i < clip.Length; i++)
                    {
                        double at = i * (double)sourceRate / rate;
                        int j = (int)at;
                        clip[i] = (float)((samples[j] + (samples[j + 1] - samples[j]) * (at - j)) / 32768);
                    }
                    return clip;
                }
            }
        }

        static float[] Tone(int rate, double seconds, double fromHz, double toHz, double decay, double peak)
        {
            int n = (int)(seconds * rate);
            float[] s = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)rate, left = (n - 1 - i) / (double)rate;
                double hz = fromHz + (toHz - fromHz) * Math.Min(1, t / 0.03);
                // 1.5 ms in and 5 ms out: no clicks
                double envelope = Math.Min(1, t / 0.0015) * Math.Min(1, left / 0.005) * Math.Exp(-t * decay);
                s[i] = (float)(peak * envelope * (Math.Sin(phase) + 0.18 * Math.Sin(2 * phase)) / 1.1);
                phase += 2 * Math.PI * hz / rate;
            }
            return s;
        }

        // ---- mixer thread ----

        void Run()
        {
            while (!stop)
            {
                try { PlayDevice(); }
                catch (Exception) { } // no device, unplugged, or audio service restarted: sound is optional
                running = false;
                if (!stop) Native.WaitForSingleObject(wake, 3000);
            }
        }

        static void Must(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

        void PlayDevice()
        {
            const int InProc = 1, EventCallback = 0x40000;
            object enumerator = null, clientObject = null, renderObject = null;
            IMMDevice device = null;
            IAudioClient client = null;
            IntPtr format = IntPtr.Zero;
            try
            {
                enumerator = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
                Must(((IMMDeviceEnumerator)enumerator).GetDefaultAudioEndpoint(0, 0, out device));
                Guid clientId = typeof(IAudioClient).GUID, renderId = typeof(IAudioRenderClient).GUID;
                Must(device.Activate(ref clientId, InProc, IntPtr.Zero, out clientObject));
                client = (IAudioClient)clientObject;
                Must(client.GetMixFormat(out format));
                ushort tag = *(ushort*)format, channels = ((ushort*)format)[1], bits = ((ushort*)format)[7];
                int rate = ((int*)format)[1];
                const ushort Float = 3, Extensible = 0xFFFE;
                const int SubFormatAt = 24;
                bool isFloat = bits == 32 && (tag == Float || (tag == Extensible && *(int*)((byte*)format + SubFormatAt) == Float));
                if (!isFloat) return; // the engine always mixes in float

                // Windows 10 and later can run the engine in steps of a few ms instead of 10.
                int period = 0;
                IAudioClient3 client3 = clientObject as IAudioClient3;
                if (client3 != null)
                {
                    int normal, unit, min, max;
                    if (client3.GetSharedModeEnginePeriod(format, out normal, out unit, out min, out max) >= 0 &&
                        client3.InitializeSharedAudioStream(EventCallback, min, format, IntPtr.Zero) >= 0) period = min;
                }
                if (period == 0)
                {
                    long normal, min;
                    Must(client.GetDevicePeriod(out normal, out min));
                    Must(client.Initialize(0, EventCallback, 0, 0, format, IntPtr.Zero));
                    period = (int)(normal * rate / 10000000);
                }
                int buffer;
                Must(client.GetBufferSize(out buffer));
                Must(client.SetEventHandle(wake));
                Must(client.GetService(ref renderId, out renderObject));
                IAudioRenderClient render = (IAudioRenderClient)renderObject;

                sampleRate = rate;
                fadeFrames = Math.Max(1, rate / 100);
                for (int i = 0; i < Kinds; i++)
                {
                    clips[i] = Synthesize((SoundId)i, rate);
                    classic[i] = Classic((SoundId)i, rate, clips[i]);
                }
                foreach (FlashModel model in Enum.GetValues(typeof(FlashModel)))
                {
                    incoming[(int)model] = FlashClip(model + "In", rate);
                    impacts[(int)model] = FlashClip(model + "Pop", rate);
                }
                ring = FlashClip("Ring", rate);
                for (int i = 0; i < steps.Length; i++) steps[i] = FlashClip("Step" + i, rate);
                Array.Clear(voices, 0, Voices);
                Volatile.Write(ref tail, Volatile.Read(ref head)); // old requests would come too late
                int ahead = Math.Min(buffer, 2 * period);
                Volatile.Write(ref latency, ahead / (double)rate);
                Fill(client, render, ahead, channels);
                Must(client.Start());
                running = true;
                while (!stop)
                {
                    if (Native.WaitForSingleObject(wake, 2000) != 0) return; // the engine stopped asking
                    if (stop) return;
                    Fill(client, render, ahead, channels);
                    if (++sinceCheck * (long)period > 3L * rate)
                    {
                        sinceCheck = 0;
                        if (DefaultChanged((IMMDeviceEnumerator)enumerator, device)) return;
                    }
                }
            }
            finally
            {
                running = false;
                if (client != null) client.Stop();
                if (format != IntPtr.Zero) Marshal.FreeCoTaskMem(format);
                Release(renderObject);
                Release(clientObject);
                Release(device);
                Release(enumerator);
            }
        }

        int sinceCheck;

        static void Release(object o) { if (o != null) Marshal.ReleaseComObject(o); }

        /// <summary>The player switched from speakers to a headset, for example.</summary>
        static bool DefaultChanged(IMMDeviceEnumerator enumerator, IMMDevice current)
        {
            IMMDevice now;
            if (enumerator.GetDefaultAudioEndpoint(0, 0, out now) < 0) return true;
            IntPtr a = IntPtr.Zero, b = IntPtr.Zero;
            current.GetId(out a);
            now.GetId(out b);
            char* x = (char*)a, y = (char*)b;
            bool same = x != null && y != null;
            while (same && *x == *y && *x != 0) { x++; y++; }
            same = same && *x == *y;
            Marshal.FreeCoTaskMem(a);
            Marshal.FreeCoTaskMem(b);
            if (!ReferenceEquals(now, current)) Marshal.ReleaseComObject(now);
            return !same;
        }

        void Fill(IAudioClient client, IAudioRenderClient render, int ahead, int channels)
        {
            int queued;
            Must(client.GetCurrentPadding(out queued));
            int frames = ahead - queued;
            if (frames <= 0) return;
            IntPtr data;
            Must(render.GetBuffer(frames, out data));
            while (tail != Volatile.Read(ref head))
            {
                Voice r = queue[tail & (QueueSize - 1)];
                Volatile.Write(ref tail, tail + 1);
                Start(r);
            }
            Mix((float*)data, frames, channels);
            Must(render.ReleaseBuffer(frames, 0));
        }

        void Start(Voice r)
        {
            int use = 0;
            for (int i = 0; i < Voices; i++)
            {
                if (voices[i].Data == null) { use = i; break; }
                if (voices[i].Position > voices[use].Position) use = i; // all busy: replace the oldest
            }
            voices[use] = r;
        }

        void Mix(float* to, int frames, int channels)
        {
            for (int f = 0; f < frames; f++)
            {
                float left = 0, right = 0;
                for (int i = 0; i < Voices; i++)
                {
                    float[] d = voices[i].Data;
                    if (d == null) continue;
                    int remaining = voices[i].End - voices[i].Position;
                    double at = voices[i].Position++ * voices[i].Step;
                    int k = (int)at;
                    float s = d[k];
                    if (voices[i].Step != 1 && k + 1 < d.Length) s += (float)((d[k + 1] - s) * (at - k));
                    if (remaining < fadeFrames) s *= remaining / (float)fadeFrames;
                    left += s * voices[i].Left;
                    right += s * voices[i].Right;
                    voices[i].Left += voices[i].ChangeLeft;
                    voices[i].Right += voices[i].ChangeRight;
                    if (remaining <= 1) voices[i].Data = null;
                }
                if (channels == 1) left = (left + right) * 0.5f;
                *to++ = Math.Max(-1f, Math.Min(1f, left));
                if (channels > 1) *to++ = Math.Max(-1f, Math.Min(1f, right));
                for (int c = 2; c < channels; c++) *to++ = 0;
            }
        }
    }

    // Method order is the binary interface; unused methods only hold their place.

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId(out IntPtr id);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, int flags, long duration, long period, IntPtr format, IntPtr session);
        [PreserveSig] int GetBufferSize(out int frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out int frames);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long normal, out long minimum);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("7ED4EE07-8E67-4CD4-8C1A-2B7A5987AD42"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClient3
    {
        [PreserveSig] int Initialize(int shareMode, int flags, long duration, long period, IntPtr format, IntPtr session);
        [PreserveSig] int GetBufferSize(out int frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out int frames);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long normal, out long minimum);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, out IntPtr service);
        [PreserveSig] int IsOffloadCapable(int category, out int capable);
        [PreserveSig] int SetClientProperties(IntPtr properties);
        [PreserveSig] int GetBufferSizeLimits(IntPtr format, int eventDriven, out long minimum, out long maximum);
        [PreserveSig] int GetSharedModeEnginePeriod(IntPtr format, out int normal, out int unit, out int minimum, out int maximum);
        [PreserveSig] int GetCurrentSharedModeEnginePeriod(out IntPtr format, out int period);
        [PreserveSig] int InitializeSharedAudioStream(int flags, int period, IntPtr format, IntPtr session);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(int frames, out IntPtr data);
        [PreserveSig] int ReleaseBuffer(int frames, int flags);
    }
}
