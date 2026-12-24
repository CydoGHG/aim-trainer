// Glyphs drawn once with System.Drawing at their exact pixel size, kept in one texture.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace AimTrainer.Platform
{
    public enum TextAlign { Left, Center, Right }
    public enum FontWeight { Regular, Semibold }

    internal struct Glyph
    {
        public bool Ready;
        /// <summary>Place in the atlas and size in pixels; W is 0 for blanks.</summary>
        public short X, Y, W, H;
        /// <summary>From the pen position and the top of the line.</summary>
        public short OffX, OffY;
        public short Advance;
    }

    /// <summary>One typeface at one pixel size. Glyph tables are filled the first time a character is used.</summary>
    internal sealed class SizedFont : IDisposable
    {
        public readonly int Px;
        public readonly int LineHeight;
        public readonly Glyph[][] Pages = new Glyph[256][];
        public readonly Font Main, Symbol;
        public readonly Bitmap Scratch;
        public readonly Graphics Canvas;
        /// <summary>Space left of the pen, for glyphs that reach back.</summary>
        public readonly int Pad;

        public SizedFont(FontFamily main, FontStyle style, FontFamily symbol, int px)
        {
            Px = px;
            Main = new Font(main, px, style, GraphicsUnit.Pixel);
            Symbol = symbol == null ? null : new Font(symbol, px, FontStyle.Regular, GraphicsUnit.Pixel);
            LineHeight = (int)Math.Ceiling(px * (double)main.GetLineSpacing(style) / main.GetEmHeight(style));
            Pad = px / 2 + 2;
            Scratch = new Bitmap(px * 3 + 8, px * 2 + 8, PixelFormat.Format32bppArgb);
            Canvas = Graphics.FromImage(Scratch);
            Canvas.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            Canvas.CompositingMode = CompositingMode.SourceOver;
        }

        public void Dispose()
        {
            Canvas.Dispose();
            Scratch.Dispose();
            Main.Dispose();
            if (Symbol != null) Symbol.Dispose();
        }
    }

    internal sealed unsafe class GlyphAtlas : IDisposable
    {
        public const int Size = 2048;
        const int MinPx = 6, MaxPx = 400;
        const char Missing = '\u25A1'; // hollow square

        public readonly uint Texture;
        /// <summary>Called before glyphs already handed out are overwritten.</summary>
        readonly Action beforeReset;
        readonly SizedFont[][] fonts = { new SizedFont[MaxPx + 1], new SizedFont[MaxPx + 1] };
        readonly FontFamily[] families = new FontFamily[2];
        readonly FontStyle[] styles = new FontStyle[2];
        readonly FontFamily symbolFamily;
        // GDI can say whether a font has a character, which System.Drawing cannot.
        readonly IntPtr probeDc, mainProbe, symbolProbe;
        readonly StringFormat format;
        readonly byte[] upload = new byte[1024 * 1024];
        int shelfX, shelfY, shelfH;

        public GlyphAtlas(Action beforeReset)
        {
            this.beforeReset = beforeReset;
            FontFamily regular = Family("Segoe UI") ?? new FontFamily(GenericFontFamilies.SansSerif);
            FontFamily semibold = Family("Segoe UI Semibold");
            families[0] = regular;
            families[1] = semibold ?? regular;
            styles[1] = semibold == null ? FontStyle.Bold : FontStyle.Regular;
            symbolFamily = Family("Segoe UI Symbol");

            probeDc = Native.CreateCompatibleDC(IntPtr.Zero);
            using (Font f = new Font(regular, 16, GraphicsUnit.Pixel)) mainProbe = f.ToHfont();
            if (symbolFamily != null)
                using (Font f = new Font(symbolFamily, 16, GraphicsUnit.Pixel)) symbolProbe = f.ToHfont();

            format = new StringFormat(StringFormat.GenericTypographic);
            format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoFontFallback;

            uint t;
            Gl.glGenTextures(1, &t);
            Texture = t;
            Gl.glBindTexture(Gl.TEXTURE_2D, t);
            Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_MIN_FILTER, (int)Gl.NEAREST);
            Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_MAG_FILTER, (int)Gl.NEAREST);
            Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_WRAP_S, (int)Gl.CLAMP_TO_EDGE);
            Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_WRAP_T, (int)Gl.CLAMP_TO_EDGE);
            Gl.glTexImage2D(Gl.TEXTURE_2D, 0, (int)Gl.R8, Size, Size, 0, Gl.RED, Gl.UNSIGNED_BYTE, null);
        }

        static FontFamily Family(string name)
        {
            try { return new FontFamily(name); }
            catch (ArgumentException) { return null; }
        }

        public SizedFont Font(float px, FontWeight weight)
        {
            int size = Math.Max(MinPx, Math.Min(MaxPx, (int)(px + 0.5f)));
            int w = (int)weight;
            SizedFont f = fonts[w][size];
            if (f == null)
            {
                f = new SizedFont(families[w], styles[w], symbolFamily, size);
                fonts[w][size] = f;
            }
            return f;
        }

        public Glyph Get(SizedFont font, char c)
        {
            Glyph[] page = font.Pages[c >> 8];
            if (page != null && page[c & 255].Ready) return page[c & 255];
            return Create(font, c);
        }

        static bool Has(IntPtr dc, IntPtr probe, char c)
        {
            if (probe == IntPtr.Zero || (c >= '\uE000' && c <= '\uF8FF')) return false; // private icons mean nothing here
            IntPtr old = Native.SelectObject(dc, probe);
            ushort index;
            Native.GetGlyphIndicesW(dc, &c, 1, &index, 1);
            Native.SelectObject(dc, old);
            return index != 0xFFFF;
        }

        Glyph Create(SizedFont font, char c)
        {
            char draw = c;
            if (c < ' ' || c == 127) draw = ' ';
            Font face = font.Main;
            if (!Has(probeDc, mainProbe, draw))
            {
                if (!Has(probeDc, symbolProbe, draw)) draw = Missing;
                face = font.Symbol;
                if (face == null || !Has(probeDc, symbolProbe, draw)) { face = font.Main; draw = '?'; }
            }

            string s = draw.ToString();
            Glyph g = new Glyph();
            g.Ready = true;
            g.Advance = Advance(font, face, s);
            // Rounding can make digits differ by a pixel, and a running clock would wobble.
            int shift = 0;
            if (c >= '0' && c <= '9')
            {
                short zero = Advance(font, face, "0");
                shift = (zero - g.Advance) / 2;
                g.Advance = zero;
            }
            font.Canvas.Clear(Color.Transparent);
            font.Canvas.DrawString(s, face, Brushes.White, font.Pad, 0, format);

            Bitmap b = font.Scratch;
            BitmapData bits = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int x0 = b.Width, y0 = b.Height, x1 = -1, y1 = -1;
                byte* scan = (byte*)bits.Scan0;
                for (int y = 0; y < b.Height; y++)
                    for (int x = 0; x < b.Width; x++)
                        if (scan[y * bits.Stride + x * 4 + 3] != 0)
                        {
                            if (x < x0) x0 = x;
                            if (x > x1) x1 = x;
                            if (y < y0) y0 = y;
                            if (y > y1) y1 = y;
                        }
                if (x1 >= 0)
                {
                    g.W = (short)(x1 - x0 + 1);
                    g.H = (short)(y1 - y0 + 1);
                    g.OffX = (short)(x0 - font.Pad + shift);
                    g.OffY = (short)y0;
                    Place(ref g);
                    for (int y = 0; y < g.H; y++)
                        for (int x = 0; x < g.W; x++)
                            upload[y * g.W + x] = scan[(y0 + y) * bits.Stride + (x0 + x) * 4 + 3];
                    Gl.glBindTexture(Gl.TEXTURE_2D, Texture);
                    Gl.glPixelStorei(Gl.UNPACK_ALIGNMENT, 1);
                    fixed (byte* p = upload)
                        Gl.glTexSubImage2D(Gl.TEXTURE_2D, 0, g.X, g.Y, g.W, g.H, Gl.RED, Gl.UNSIGNED_BYTE, p);
                }
            }
            finally { b.UnlockBits(bits); }

            if (font.Pages[c >> 8] == null) font.Pages[c >> 8] = new Glyph[256];
            font.Pages[c >> 8][c & 255] = g;
            return g;
        }

        short Advance(SizedFont font, Font face, string s)
        {
            return (short)Math.Round(font.Canvas.MeasureString(s, face, PointF.Empty, format).Width);
        }

        void Place(ref Glyph g)
        {
            if (shelfX + g.W + 1 > Size) { shelfY += shelfH + 1; shelfX = 0; shelfH = 0; }
            if (shelfY + g.H + 1 > Size)
            {
                // Full, after very many sizes: forget all glyphs, they come back as they are used.
                beforeReset();
                for (int w = 0; w < fonts.Length; w++)
                    for (int i = 0; i < fonts[w].Length; i++)
                        if (fonts[w][i] != null) Array.Clear(fonts[w][i].Pages, 0, 256);
                shelfX = shelfY = shelfH = 0;
            }
            g.X = (short)shelfX;
            g.Y = (short)shelfY;
            shelfX += g.W + 1;
            if (g.H > shelfH) shelfH = g.H;
        }

        public void Dispose()
        {
            uint t = Texture;
            Gl.glDeleteTextures(1, &t);
            for (int w = 0; w < fonts.Length; w++)
                for (int i = 0; i < fonts[w].Length; i++)
                    if (fonts[w][i] != null) fonts[w][i].Dispose();
            Native.DeleteDC(probeDc);
            Native.DeleteObject(mainProbe);
            if (symbolProbe != IntPtr.Zero) Native.DeleteObject(symbolProbe);
            format.Dispose();
        }
    }
}
