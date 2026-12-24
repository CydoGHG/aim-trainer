// A picture in graphics memory to draw into instead of the window, with the same 4x smoothing.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace AimTrainer.Platform
{
    public sealed unsafe class OffscreenTarget : IDisposable
    {
        public readonly int Width, Height;
        uint drawFbo, drawBuffer, readFbo, readBuffer;

        public OffscreenTarget(int w, int h)
        {
            Width = w;
            Height = h;
            Create(4, out drawFbo, out drawBuffer);
            Create(0, out readFbo, out readBuffer);
            Unbind();
        }

        void Create(int samples, out uint fbo, out uint buffer)
        {
            uint f, b;
            Gl.GenFramebuffers(1, &f);
            Gl.GenRenderbuffers(1, &b);
            fbo = f;
            buffer = b;
            Gl.BindRenderbuffer(Gl.RENDERBUFFER, b);
            Gl.RenderbufferStorageMultisample(Gl.RENDERBUFFER, samples, Gl.RGBA8, Width, Height);
            Gl.BindFramebuffer(Gl.FRAMEBUFFER, f);
            Gl.FramebufferRenderbuffer(Gl.FRAMEBUFFER, Gl.COLOR_ATTACHMENT0, Gl.RENDERBUFFER, b);
            if (Gl.CheckFramebufferStatus(Gl.FRAMEBUFFER) != Gl.FRAMEBUFFER_COMPLETE)
                throw new PlatformException("The graphics card refused a " + Width + " x " + Height + " off-screen picture.");
        }

        /// <summary>Everything drawn from here on goes into this picture.</summary>
        public void Bind()
        {
            Gl.BindFramebuffer(Gl.FRAMEBUFFER, drawFbo);
            Gl.glViewport(0, 0, Width, Height);
        }

        /// <summary>Back to the window.</summary>
        public void Unbind() { Gl.BindFramebuffer(Gl.FRAMEBUFFER, 0); }

        /// <summary>0xAARRGGBB, row by row from the top. Leaves the window as the target.</summary>
        public uint[] ReadPixels()
        {
            uint[] raw = new uint[Width * Height], result = new uint[Width * Height];
            Gl.glDisable(Gl.SCISSOR_TEST);
            Gl.BindFramebuffer(Gl.READ_FRAMEBUFFER, drawFbo);
            Gl.BindFramebuffer(Gl.DRAW_FRAMEBUFFER, readFbo);
            Gl.BlitFramebuffer(0, 0, Width, Height, 0, 0, Width, Height, Gl.COLOR_BUFFER_BIT, Gl.NEAREST);
            Gl.BindFramebuffer(Gl.READ_FRAMEBUFFER, readFbo);
            fixed (uint* p = raw) Gl.glReadPixels(0, 0, Width, Height, Gl.BGRA, Gl.UNSIGNED_BYTE, p);
            Unbind();
            for (int y = 0; y < Height; y++) Array.Copy(raw, (Height - 1 - y) * Width, result, y * Width, Width);
            return result;
        }

        /// <summary>Saves an opaque PNG, creating the folder if needed.</summary>
        public void SavePng(string path)
        {
            uint[] pixels = ReadPixels();
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(dir);
            using (Bitmap b = new Bitmap(Width, Height, PixelFormat.Format32bppRgb))
            {
                BitmapData d = b.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                for (int y = 0; y < Height; y++)
                {
                    uint* row = (uint*)((byte*)d.Scan0 + y * d.Stride);
                    for (int x = 0; x < Width; x++) row[x] = pixels[y * Width + x];
                }
                b.UnlockBits(d);
                b.Save(path, ImageFormat.Png);
            }
        }

        public void Dispose()
        {
            uint a = drawFbo, b = drawBuffer, c = readFbo, d = readBuffer;
            Gl.DeleteFramebuffers(1, &a);
            Gl.DeleteFramebuffers(1, &c);
            Gl.DeleteRenderbuffers(1, &b);
            Gl.DeleteRenderbuffers(1, &d);
        }
    }
}
