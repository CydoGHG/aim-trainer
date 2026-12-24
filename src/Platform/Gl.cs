// OpenGL 3.3 core: loading, context creation, shaders and the streaming buffer.
using System;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;

namespace AimTrainer.Platform
{
    [SuppressUnmanagedCodeSecurity]
    public static unsafe class Gl
    {
        internal const uint TRIANGLES = 4, ONE = 1, ONE_MINUS_SRC_ALPHA = 0x303, BLEND = 0xBE2,
            DEPTH_TEST = 0xB71, CULL_FACE = 0xB44, SCISSOR_TEST = 0xC11, MULTISAMPLE = 0x809D, TEXTURE_2D = 0xDE1,
            FLOAT = 0x1406, UNSIGNED_BYTE = 0x1401, UNSIGNED_SHORT = 0x1403, RED = 0x1903, R8 = 0x8229, RGBA8 = 0x8058,
            BGRA = 0x80E1, COLOR_BUFFER_BIT = 0x4000, ARRAY_BUFFER = 0x8892, ELEMENT_ARRAY_BUFFER = 0x8893,
            STREAM_DRAW = 0x88E0, STATIC_DRAW = 0x88E4, VERTEX_SHADER = 0x8B31, FRAGMENT_SHADER = 0x8B30,
            COMPILE_STATUS = 0x8B81, LINK_STATUS = 0x8B82, FRAMEBUFFER = 0x8D40, READ_FRAMEBUFFER = 0x8CA8,
            DRAW_FRAMEBUFFER = 0x8CA9, RENDERBUFFER = 0x8D41, COLOR_ATTACHMENT0 = 0x8CE0, FRAMEBUFFER_COMPLETE = 0x8CD5,
            NEAREST = 0x2600, TEXTURE_MIN_FILTER = 0x2801, TEXTURE_MAG_FILTER = 0x2800, TEXTURE_WRAP_S = 0x2802,
            TEXTURE_WRAP_T = 0x2803, CLAMP_TO_EDGE = 0x812F, UNPACK_ALIGNMENT = 0xCF5, TEXTURE0 = 0x84C0,
            RENDERER = 0x1F01, VERSION = 0x1F02;

        const string Lib = "opengl32.dll";
        [DllImport(Lib)] internal static extern void glClear(uint mask);
        [DllImport(Lib)] internal static extern void glClearColor(float r, float g, float b, float a);
        [DllImport(Lib)] internal static extern void glViewport(int x, int y, int w, int h);
        [DllImport(Lib)] internal static extern void glEnable(uint cap);
        [DllImport(Lib)] internal static extern void glDisable(uint cap);
        [DllImport(Lib)] internal static extern void glBlendFunc(uint src, uint dst);
        [DllImport(Lib)] internal static extern void glScissor(int x, int y, int w, int h);
        [DllImport(Lib)] internal static extern void glGenTextures(int n, uint* ids);
        [DllImport(Lib)] internal static extern void glDeleteTextures(int n, uint* ids);
        [DllImport(Lib)] internal static extern void glBindTexture(uint target, uint id);
        [DllImport(Lib)] internal static extern void glTexParameteri(uint target, uint name, int value);
        [DllImport(Lib)] internal static extern void glPixelStorei(uint name, int value);
        [DllImport(Lib)] internal static extern void glTexImage2D(uint target, int level, int internalFormat, int w, int h, int border, uint format, uint type, void* data);
        [DllImport(Lib)] internal static extern void glTexSubImage2D(uint target, int level, int x, int y, int w, int h, uint format, uint type, void* data);
        [DllImport(Lib)] internal static extern void glReadPixels(int x, int y, int w, int h, uint format, uint type, void* data);
        [DllImport(Lib)] internal static extern void glDrawArrays(uint mode, int first, int count);
        [DllImport(Lib)] internal static extern uint glGetError();
        [DllImport(Lib)] internal static extern void glFinish();
        [DllImport(Lib)] internal static extern byte* glGetString(uint name);
        [DllImport(Lib)] internal static extern IntPtr wglCreateContext(IntPtr dc);
        [DllImport(Lib)] internal static extern int wglDeleteContext(IntPtr rc);
        [DllImport(Lib)] internal static extern int wglMakeCurrent(IntPtr dc, IntPtr rc);
        [DllImport(Lib, CharSet = CharSet.Ansi)] internal static extern IntPtr wglGetProcAddress(string name);

        [SuppressUnmanagedCodeSecurity] internal delegate uint UintFromUint(uint a);
        [SuppressUnmanagedCodeSecurity] internal delegate uint UintFromVoid();
        [SuppressUnmanagedCodeSecurity] internal delegate void VoidUint(uint a);
        [SuppressUnmanagedCodeSecurity] internal delegate void VoidUintUint(uint a, uint b);
        [SuppressUnmanagedCodeSecurity] internal delegate void SourceFn(uint shader, int count, byte** text, int* length);
        [SuppressUnmanagedCodeSecurity] internal delegate void GetIvFn(uint id, uint name, int* value);
        [SuppressUnmanagedCodeSecurity] internal delegate void InfoLogFn(uint id, int max, int* length, byte* text);
        [SuppressUnmanagedCodeSecurity] internal delegate int UniformLocationFn(uint program, byte* name);
        [SuppressUnmanagedCodeSecurity] internal delegate void Uniform1iFn(int loc, int x);
        [SuppressUnmanagedCodeSecurity] internal delegate void Uniform2fFn(int loc, float x, float y);
        [SuppressUnmanagedCodeSecurity] internal delegate void Uniform3fFn(int loc, float x, float y, float z);
        [SuppressUnmanagedCodeSecurity] internal delegate void Uniform4fFn(int loc, float x, float y, float z, float w);
        [SuppressUnmanagedCodeSecurity] internal delegate void IdsFn(int n, uint* ids);
        [SuppressUnmanagedCodeSecurity] internal delegate void BufferDataFn(uint target, IntPtr size, void* data, uint usage);
        [SuppressUnmanagedCodeSecurity] internal delegate void* MapRangeFn(uint target, IntPtr offset, IntPtr length, uint access);
        [SuppressUnmanagedCodeSecurity] internal delegate byte UnmapFn(uint target);
        [SuppressUnmanagedCodeSecurity] internal delegate void AttribPointerFn(uint index, int size, uint type, byte normalized, int stride, IntPtr offset);
        [SuppressUnmanagedCodeSecurity] internal delegate void DrawBaseVertexFn(uint mode, int count, uint type, IntPtr indices, int baseVertex);
        [SuppressUnmanagedCodeSecurity] internal delegate void StorageFn(uint target, int samples, uint format, int w, int h);
        [SuppressUnmanagedCodeSecurity] internal delegate void AttachFn(uint target, uint attachment, uint kind, uint id);
        [SuppressUnmanagedCodeSecurity] internal delegate void BlitFn(int sx0, int sy0, int sx1, int sy1, int dx0, int dy0, int dx1, int dy1, uint mask, uint filter);
        [SuppressUnmanagedCodeSecurity] internal delegate int ChooseFormatFn(IntPtr dc, int* ints, float* floats, uint max, int* formats, uint* count);
        [SuppressUnmanagedCodeSecurity] internal delegate IntPtr CreateContextFn(IntPtr dc, IntPtr share, int* attribs);
        [SuppressUnmanagedCodeSecurity] internal delegate int SwapIntervalFn(int interval);

        internal static UintFromUint CreateShader, CheckFramebufferStatus;
        internal static SourceFn ShaderSource;
        internal static VoidUint CompileShader, DeleteShader, LinkProgram, UseProgram, DeleteProgram, BindVertexArray, EnableVertexAttribArray, ActiveTexture;
        internal static GetIvFn GetShaderiv, GetProgramiv;
        internal static InfoLogFn GetShaderInfoLog, GetProgramInfoLog;
        internal static UintFromVoid CreateProgram;
        internal static VoidUintUint AttachShader, BindBuffer, BindFramebuffer, BindRenderbuffer;
        internal static UniformLocationFn GetUniformLocation;
        internal static Uniform1iFn Uniform1i;
        internal static Uniform2fFn Uniform2f;
        internal static Uniform3fFn Uniform3f;
        internal static Uniform4fFn Uniform4f;
        internal static IdsFn GenVertexArrays, DeleteVertexArrays, GenBuffers, DeleteBuffers, GenFramebuffers, DeleteFramebuffers, GenRenderbuffers, DeleteRenderbuffers;
        internal static BufferDataFn BufferData;
        internal static MapRangeFn MapBufferRange;
        internal static UnmapFn UnmapBuffer;
        internal static AttribPointerFn VertexAttribPointer;
        internal static DrawBaseVertexFn DrawElementsBaseVertex;
        internal static StorageFn RenderbufferStorageMultisample;
        internal static AttachFn FramebufferRenderbuffer;
        internal static BlitFn BlitFramebuffer;
        static SwapIntervalFn swapInterval;

        /// <summary>Graphics card and driver, for example for an about line.</summary>
        public static string Renderer { get; private set; }
        public static string Version { get; private set; }

        /// <summary>Fills the current target (window or OffscreenTarget) with one colour, 0xAARRGGBB.</summary>
        public static void Clear(uint argb)
        {
            glDisable(SCISSOR_TEST);
            glClearColor(((argb >> 16) & 255) / 255f, ((argb >> 8) & 255) / 255f, (argb & 255) / 255f, (argb >> 24) / 255f);
            glClear(COLOR_BUFFER_BIT);
        }

        /// <summary>Waits until the graphics card has finished everything sent so far.</summary>
        public static void Finish() { glFinish(); }

        /// <summary>Throws if OpenGL reported an error. For tests; costs a round trip.</summary>
        public static void Check(string where)
        {
            uint e = glGetError();
            if (e != 0) throw new PlatformException("OpenGL error 0x" + e.ToString("X") + " in " + where);
        }

        internal static void SetSwapInterval(int interval) { if (swapInterval != null) swapInterval(interval); }

        // ---- context ----

        internal static IntPtr CreateContext(IntPtr dc)
        {
            // On laptops with two GPUs the driver looks for an exported variable in the exe, which csc cannot emit.
            // Loading NVIDIA's own API library before the first context is the common stand-in. Harmless elsewhere.
            const uint System32Only = 0x800;
            Native.LoadLibraryExW("nvapi64.dll", IntPtr.Zero, System32Only);

            PIXELFORMATDESCRIPTOR pfd = new PIXELFORMATDESCRIPTOR();
            pfd.Size = (ushort)sizeof(PIXELFORMATDESCRIPTOR);
            pfd.Version = 1;
            pfd.Flags = 0x4 | 0x20 | 0x1; // draw to window, OpenGL, double buffer
            pfd.ColorBits = 32;

            // The functions that choose a multisampled format only exist while some context is current, and a window's
            // format can be set once. So a throwaway window comes first.
            ChooseFormatFn chooseFormat;
            CreateContextFn createContext;
            IntPtr dummy = Native.CreateWindowExW(0, "Static", null, 0, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            IntPtr dummyDc = Native.GetDC(dummy);
            IntPtr old = IntPtr.Zero;
            try
            {
                int basic = Native.ChoosePixelFormat(dummyDc, &pfd);
                Native.SetPixelFormat(dummyDc, basic, &pfd);
                old = wglCreateContext(dummyDc);
                if (old == IntPtr.Zero || wglMakeCurrent(dummyDc, old) == 0) throw TooOld("no OpenGL at all");
                chooseFormat = (ChooseFormatFn)Load("wglChoosePixelFormatARB", typeof(ChooseFormatFn), false);
                createContext = (CreateContextFn)Load("wglCreateContextAttribsARB", typeof(CreateContextFn), false);
                if (createContext == null) throw TooOld("OpenGL " + Str(VERSION) + " on " + Str(RENDERER));
            }
            finally
            {
                wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                if (old != IntPtr.Zero) wglDeleteContext(old);
                Native.ReleaseDC(dummy, dummyDc);
                Native.DestroyWindow(dummy);
            }

            int format = 0;
            int* want = stackalloc int[20];
            for (int samples = 4; samples >= 0 && format == 0 && chooseFormat != null; samples -= 2)
            {
                int n = 0;
                want[n++] = 0x2001; want[n++] = 1;      // draw to window
                want[n++] = 0x2010; want[n++] = 1;      // OpenGL
                want[n++] = 0x2011; want[n++] = 1;      // double buffer
                want[n++] = 0x2003; want[n++] = 0x2027; // full acceleration
                want[n++] = 0x2013; want[n++] = 0x202B; // RGBA
                want[n++] = 0x2014; want[n++] = 24;     // colour bits
                if (samples > 0) { want[n++] = 0x2041; want[n++] = 1; want[n++] = 0x2042; want[n++] = samples; }
                want[n] = 0;
                uint count;
                int found;
                if (chooseFormat(dc, want, null, 1, &found, &count) != 0 && count > 0) format = found;
            }
            if (format == 0) format = Native.ChoosePixelFormat(dc, &pfd);
            Native.DescribePixelFormat(dc, format, (uint)sizeof(PIXELFORMATDESCRIPTOR), &pfd);
            if (Native.SetPixelFormat(dc, format, &pfd) == 0) throw TooOld("no usable pixel format");

            int* attribs = stackalloc int[7];
            attribs[0] = 0x2091; attribs[1] = 3; // 3.3
            attribs[2] = 0x2092; attribs[3] = 3;
            attribs[4] = 0x9126; attribs[5] = 1; // core
            attribs[6] = 0;
            IntPtr rc = createContext(dc, IntPtr.Zero, attribs);
            if (rc == IntPtr.Zero) throw TooOld("only an older version");
            try
            {
                if (wglMakeCurrent(dc, rc) == 0) throw TooOld("a context that cannot be used");
                LoadAll();
            }
            catch { wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); wglDeleteContext(rc); throw; }
            Renderer = Str(RENDERER);
            Version = Str(VERSION);
            return rc;
        }

        static PlatformException TooOld(string found)
        {
            return new PlatformException("This program needs OpenGL 3.3, but this PC offers " + found +
                ". Installing the current driver of the graphics card usually fixes this.");
        }

        static string Str(uint name) { return Marshal.PtrToStringAnsi(new IntPtr(glGetString(name))); }

        static Delegate Load(string name, Type type, bool required)
        {
            IntPtr p = wglGetProcAddress(name);
            long v = p.ToInt64();
            if (v >= -1 && v <= 3) // failure values of different drivers
            {
                if (required) throw TooOld("a driver without " + name);
                return null;
            }
            return Marshal.GetDelegateForFunctionPointer(p, type);
        }

        static T Get<T>(string name) where T : class { return (T)(object)Load(name, typeof(T), true); }

        static void LoadAll()
        {
            CreateShader = Get<UintFromUint>("glCreateShader");
            ShaderSource = Get<SourceFn>("glShaderSource");
            CompileShader = Get<VoidUint>("glCompileShader");
            DeleteShader = Get<VoidUint>("glDeleteShader");
            LinkProgram = Get<VoidUint>("glLinkProgram");
            UseProgram = Get<VoidUint>("glUseProgram");
            DeleteProgram = Get<VoidUint>("glDeleteProgram");
            BindVertexArray = Get<VoidUint>("glBindVertexArray");
            EnableVertexAttribArray = Get<VoidUint>("glEnableVertexAttribArray");
            ActiveTexture = Get<VoidUint>("glActiveTexture");
            GetShaderiv = Get<GetIvFn>("glGetShaderiv");
            GetProgramiv = Get<GetIvFn>("glGetProgramiv");
            GetShaderInfoLog = Get<InfoLogFn>("glGetShaderInfoLog");
            GetProgramInfoLog = Get<InfoLogFn>("glGetProgramInfoLog");
            CreateProgram = Get<UintFromVoid>("glCreateProgram");
            AttachShader = Get<VoidUintUint>("glAttachShader");
            BindBuffer = Get<VoidUintUint>("glBindBuffer");
            BindFramebuffer = Get<VoidUintUint>("glBindFramebuffer");
            BindRenderbuffer = Get<VoidUintUint>("glBindRenderbuffer");
            GetUniformLocation = Get<UniformLocationFn>("glGetUniformLocation");
            Uniform1i = Get<Uniform1iFn>("glUniform1i");
            Uniform2f = Get<Uniform2fFn>("glUniform2f");
            Uniform3f = Get<Uniform3fFn>("glUniform3f");
            Uniform4f = Get<Uniform4fFn>("glUniform4f");
            GenVertexArrays = Get<IdsFn>("glGenVertexArrays");
            DeleteVertexArrays = Get<IdsFn>("glDeleteVertexArrays");
            GenBuffers = Get<IdsFn>("glGenBuffers");
            DeleteBuffers = Get<IdsFn>("glDeleteBuffers");
            GenFramebuffers = Get<IdsFn>("glGenFramebuffers");
            DeleteFramebuffers = Get<IdsFn>("glDeleteFramebuffers");
            GenRenderbuffers = Get<IdsFn>("glGenRenderbuffers");
            DeleteRenderbuffers = Get<IdsFn>("glDeleteRenderbuffers");
            BufferData = Get<BufferDataFn>("glBufferData");
            MapBufferRange = Get<MapRangeFn>("glMapBufferRange");
            UnmapBuffer = Get<UnmapFn>("glUnmapBuffer");
            VertexAttribPointer = Get<AttribPointerFn>("glVertexAttribPointer");
            DrawElementsBaseVertex = Get<DrawBaseVertexFn>("glDrawElementsBaseVertex");
            RenderbufferStorageMultisample = Get<StorageFn>("glRenderbufferStorageMultisample");
            FramebufferRenderbuffer = Get<AttachFn>("glFramebufferRenderbuffer");
            CheckFramebufferStatus = Get<UintFromUint>("glCheckFramebufferStatus");
            BlitFramebuffer = Get<BlitFn>("glBlitFramebuffer");
            swapInterval = (SwapIntervalFn)Load("wglSwapIntervalEXT", typeof(SwapIntervalFn), false);
        }

        // ---- helpers ----

        internal static uint Program(string name, string vertex, string fragment)
        {
            uint p = CreateProgram();
            uint vs = Compile(name + " vertex", VERTEX_SHADER, vertex);
            uint fs = Compile(name + " fragment", FRAGMENT_SHADER, fragment);
            AttachShader(p, vs);
            AttachShader(p, fs);
            LinkProgram(p);
            DeleteShader(vs);
            DeleteShader(fs);
            int ok;
            GetProgramiv(p, LINK_STATUS, &ok);
            if (ok == 0) throw new PlatformException("Shader " + name + " does not link: " + Log(p, GetProgramInfoLog));
            return p;
        }

        static uint Compile(string name, uint kind, string source)
        {
            uint s = CreateShader(kind);
            byte[] bytes = Encoding.ASCII.GetBytes(source);
            int length = bytes.Length;
            fixed (byte* b = bytes)
            {
                byte* text = b;
                ShaderSource(s, 1, &text, &length);
            }
            CompileShader(s);
            int ok;
            GetShaderiv(s, COMPILE_STATUS, &ok);
            if (ok == 0) throw new PlatformException("Shader " + name + " does not compile: " + Log(s, GetShaderInfoLog));
            return s;
        }

        static string Log(uint id, InfoLogFn read)
        {
            byte* text = stackalloc byte[2048];
            int length;
            read(id, 2048, &length, text);
            return Marshal.PtrToStringAnsi(new IntPtr(text), length);
        }

        internal static int Uniform(uint program, string name)
        {
            fixed (byte* b = Encoding.ASCII.GetBytes(name + "\0")) return GetUniformLocation(program, b);
        }

        internal static uint GenBuffer() { uint id; GenBuffers(1, &id); return id; }
        internal static uint GenVertexArray() { uint id; GenVertexArrays(1, &id); return id; }

        internal static void Attrib(uint index, int size, uint type, bool normalized, int stride, int offset)
        {
            EnableVertexAttribArray(index);
            VertexAttribPointer(index, size, type, (byte)(normalized ? 1 : 0), stride, new IntPtr(offset));
        }
    }

    /// <summary>
    /// Quads (four vertices each) streamed to the card without waiting for it: every upload goes to a part of the
    /// buffer that is not in use, and a full buffer is replaced by a fresh one.
    /// </summary>
    internal sealed unsafe class QuadStream : IDisposable
    {
        /// <summary>65536 vertices, the reach of 16 bit indices.</summary>
        public const int MaxQuads = 16384;
        readonly uint vao, vbo, ibo;
        readonly int stride, capacity;
        int used;

        /// <summary>Leaves the vertex array and buffer bound, ready for Gl.Attrib calls. Stride: a multiple of 8.</summary>
        public QuadStream(int stride, int capacityQuads)
        {
            this.stride = stride;
            capacity = capacityQuads * 4 * stride;
            vao = Gl.GenVertexArray();
            Gl.BindVertexArray(vao);
            ibo = Gl.GenBuffer();
            Gl.BindBuffer(Gl.ELEMENT_ARRAY_BUFFER, ibo);
            ushort[] idx = new ushort[MaxQuads * 6];
            for (int q = 0; q < MaxQuads; q++)
            {
                int v = q * 4, i = q * 6;
                idx[i] = (ushort)v; idx[i + 1] = (ushort)(v + 1); idx[i + 2] = (ushort)(v + 2);
                idx[i + 3] = (ushort)v; idx[i + 4] = (ushort)(v + 2); idx[i + 5] = (ushort)(v + 3);
            }
            fixed (ushort* p = idx) Gl.BufferData(Gl.ELEMENT_ARRAY_BUFFER, new IntPtr(idx.Length * 2), p, Gl.STATIC_DRAW);
            vbo = Gl.GenBuffer();
            Gl.BindBuffer(Gl.ARRAY_BUFFER, vbo);
            Gl.BufferData(Gl.ARRAY_BUFFER, new IntPtr(capacity), null, Gl.STREAM_DRAW);
        }

        public void Draw(void* vertices, int quads)
        {
            const uint Write = 2, InvalidateRange = 4, Unsynchronized = 0x20;
            if (quads == 0) return;
            int bytes = quads * 4 * stride;
            Gl.BindVertexArray(vao);
            Gl.BindBuffer(Gl.ARRAY_BUFFER, vbo);
            if (used + bytes > capacity)
            {
                Gl.BufferData(Gl.ARRAY_BUFFER, new IntPtr(capacity), null, Gl.STREAM_DRAW);
                used = 0;
            }
            void* to = Gl.MapBufferRange(Gl.ARRAY_BUFFER, new IntPtr(used), new IntPtr(bytes), Write | InvalidateRange | Unsynchronized);
            if (to == null) return; // the driver is resetting; the next frame draws again
            ulong* s = (ulong*)vertices, d = (ulong*)to;
            for (int i = bytes / 8; i > 0; i--) *d++ = *s++;
            Gl.UnmapBuffer(Gl.ARRAY_BUFFER);
            Gl.DrawElementsBaseVertex(Gl.TRIANGLES, quads * 6, Gl.UNSIGNED_SHORT, IntPtr.Zero, used / stride);
            used += bytes;
        }

        public void Dispose()
        {
            uint a = vao, b = vbo, c = ibo;
            Gl.DeleteVertexArrays(1, &a);
            Gl.DeleteBuffers(1, &b);
            Gl.DeleteBuffers(1, &c);
        }
    }
}
