// Flat drawing for menus, graphs and overlays. Shapes are quads whose exact edge is worked out per pixel.
using System;
using System.Runtime.InteropServices;

namespace AimTrainer.Platform
{
    /// <summary>
    /// Units: x right, y down from the top left corner, multiplied by the scale given to Begin. The visible area is
    /// w / scale by h / scale units. Colours are 0xAARRGGBB with ordinary (not premultiplied) alpha; blending is done
    /// premultiplied. Later calls draw over earlier ones.
    /// </summary>
    public sealed unsafe class Draw2D : IDisposable
    {
        struct Vertex
        {
            public float X, Y, U, V;
            public float P0, P1, P2, P3;
            public uint Color;
            public float Kind;
        }

        const float Solid = 0, Box = 1, GlyphQuad = 2, Segment = 3, Hole = 4, Wash = 5;

        const string VertexShader = @"#version 330 core
layout(location=0) in vec2 aPos;
layout(location=1) in vec2 aUv;
layout(location=2) in vec4 aP;
layout(location=3) in vec4 aColor;
layout(location=4) in float aKind;
uniform vec2 uToClip;
out vec2 vUv;
out vec4 vP;
out vec4 vColor;
flat out float vKind;
void main() {
    gl_Position = vec4(aPos.x * uToClip.x - 1.0, 1.0 - aPos.y * uToClip.y, 0.0, 1.0);
    vUv = aUv;
    vP = aP;
    vColor = vec4(aColor.bgr * aColor.a, aColor.a);
    vKind = aKind;
}";

        // Distances are in pixels, so an edge fades over exactly one pixel.
        const string FragmentShader = @"#version 330 core
in vec2 vUv;
in vec4 vP;
in vec4 vColor;
flat in float vKind;
uniform sampler2D uAtlas;
out vec4 oColor;
void main() {
    float cover = 1.0;
    if (vKind == 1.0) {        // rounded box: half size, corner radius, border width (0 = filled)
        vec2 q = abs(vUv) - vP.xy + vP.z;
        float d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - vP.z;
        if (vP.w > 0.0) d = abs(d + vP.w * 0.5) - vP.w * 0.5;
        cover = clamp(0.5 - d, 0.0, 1.0);
    } else if (vKind == 2.0) { // glyph
        cover = texture(uAtlas, vUv).r;
    } else if (vKind == 3.0) { // round-ended segment: length, half width, sides of the cuts at both joints
        if (vP.z < 0.0 || vP.w <= 0.0) discard;
        float d = length(vec2(vUv.x - clamp(vUv.x, 0.0, vP.x), vUv.y)) - vP.y;
        cover = clamp(0.5 - d, 0.0, 1.0);
    } else if (vKind == 4.0) { // everything outside a circle
        cover = clamp(0.5 + length(vUv) - vP.x, 0.0, 1.0);
    } else if (vKind == 5.0) { // single flash layer, same opacity across the screen
        float edge = smoothstep(0.12, 1.42, length(vUv));
        oColor = vec4(mix(vColor.rgb, vP.rgb * vColor.a, edge), vColor.a);
        return;
    }
    oColor = vColor * cover;
}";

        const int Capacity = 4096; // quads per batch
        const int MaxClips = 32;
        readonly Vertex* verts;
        readonly QuadStream stream;
        readonly GlyphAtlas atlas;
        readonly uint program;
        readonly int uToClip, uAtlas;
        readonly RECT[] clips = new RECT[MaxClips];
        int quads, clipDepth, width, height;
        float scale = 1;

        public Draw2D()
        {
            verts = (Vertex*)Marshal.AllocHGlobal(Capacity * 4 * sizeof(Vertex));
            program = Gl.Program("2D", VertexShader, FragmentShader);
            uToClip = Gl.Uniform(program, "uToClip");
            uAtlas = Gl.Uniform(program, "uAtlas");
            int stride = sizeof(Vertex);
            stream = new QuadStream(stride, 32768);
            Gl.Attrib(0, 2, Gl.FLOAT, false, stride, 0);
            Gl.Attrib(1, 2, Gl.FLOAT, false, stride, 8);
            Gl.Attrib(2, 4, Gl.FLOAT, false, stride, 16);
            Gl.Attrib(3, 4, Gl.UNSIGNED_BYTE, true, stride, 32);
            Gl.Attrib(4, 1, Gl.FLOAT, false, stride, 36);
            atlas = new GlyphAtlas(Flush);
        }

        /// <summary>w and h are the target's size in pixels.</summary>
        public void Begin(int w, int h, float scale)
        {
            width = Math.Max(1, w);
            height = Math.Max(1, h);
            this.scale = scale > 0 ? scale : 1;
            quads = 0;
            clipDepth = 0;
            Gl.glViewport(0, 0, width, height);
            Gl.glDisable(Gl.DEPTH_TEST);
            Gl.glDisable(Gl.CULL_FACE);
            Gl.glDisable(Gl.SCISSOR_TEST);
            Gl.glEnable(Gl.MULTISAMPLE);
            Gl.glEnable(Gl.BLEND);
            Gl.glBlendFunc(Gl.ONE, Gl.ONE_MINUS_SRC_ALPHA);
        }

        public void End()
        {
            Flush();
            Gl.glDisable(Gl.SCISSOR_TEST);
            clipDepth = 0;
        }

        void Flush()
        {
            if (quads == 0) return;
            Gl.UseProgram(program);
            Gl.Uniform2f(uToClip, 2f / width, 2f / height);
            Gl.Uniform1i(uAtlas, 0);
            Gl.ActiveTexture(Gl.TEXTURE0);
            Gl.glBindTexture(Gl.TEXTURE_2D, atlas.Texture);
            stream.Draw(verts, quads);
            quads = 0;
        }

        Vertex* Quad()
        {
            if (quads == Capacity) Flush();
            return verts + 4 * quads++;
        }

        static void Set(Vertex* v, float x, float y, float u, float w, float p0, float p1, float p2, float p3, uint color, float kind)
        {
            v->X = x; v->Y = y; v->U = u; v->V = w;
            v->P0 = p0; v->P1 = p1; v->P2 = p2; v->P3 = p3;
            v->Color = color; v->Kind = kind;
        }

        static float Snap(float v) { return (float)Math.Floor(v + 0.5f); }

        static uint Fade(uint color, float f)
        {
            return (color & 0xFFFFFF) | ((uint)((color >> 24) * Math.Max(0f, Math.Min(1f, f)) + 0.5f) << 24);
        }

        // ---- boxes and circles ----

        /// <summary>Edges snap to whole pixels, and nothing gets thinner than one pixel.</summary>
        public void Rect(float x, float y, float w, float h, uint color) { SnappedBox(x, y, w, h, 0, 0, color); }

        public void RoundRect(float x, float y, float w, float h, float radius, uint color)
        {
            SnappedBox(x, y, w, h, radius, 0, color);
        }

        /// <summary>The border lies inside the rectangle.</summary>
        public void RoundRectOutline(float x, float y, float w, float h, float radius, float lineWidth, uint color)
        {
            SnappedBox(x, y, w, h, radius, Math.Max(1f, lineWidth * scale), color);
        }

        void SnappedBox(float x, float y, float w, float h, float radius, float border, uint color)
        {
            if (!(w > 0) || !(h > 0)) return;
            float x0 = Snap(x * scale), y0 = Snap(y * scale);
            float x1 = Math.Max(x0 + 1, Snap((x + w) * scale)), y1 = Math.Max(y0 + 1, Snap((y + h) * scale));
            BoxPx((x0 + x1) / 2, (y0 + y1) / 2, (x1 - x0) / 2, (y1 - y0) / 2, radius * scale, border, color);
        }

        void BoxPx(float cx, float cy, float hw, float hh, float r, float border, uint color)
        {
            r = Math.Max(0, Math.Min(r, Math.Min(hw, hh)));
            float ex = hw + 1, ey = hh + 1;
            Vertex* v = Quad();
            Set(v, cx - ex, cy - ey, -ex, -ey, hw, hh, r, border, color, Box);
            Set(v + 1, cx + ex, cy - ey, ex, -ey, hw, hh, r, border, color, Box);
            Set(v + 2, cx + ex, cy + ey, ex, ey, hw, hh, r, border, color, Box);
            Set(v + 3, cx - ex, cy + ey, -ex, ey, hw, hh, r, border, color, Box);
        }

        /// <summary>Filled circle.</summary>
        public void Circle(float cx, float cy, float radius, uint color)
        {
            float r = radius * scale;
            if (!(r > 0)) return;
            if (r < 0.5f) { color = Fade(color, 4 * r * r); r = 0.5f; }
            BoxPx(cx * scale, cy * scale, r, r, r, 0, color);
        }

        /// <summary>Circle line; its outer edge is at radius.</summary>
        public void Ring(float cx, float cy, float radius, float lineWidth, uint color)
        {
            float r = radius * scale, w = lineWidth * scale;
            if (!(r > 0) || !(w > 0)) return;
            if (w < 1) { color = Fade(color, w); w = 1; }
            if (w >= r) { Circle(cx, cy, radius, color); return; }
            BoxPx(cx * scale, cy * scale, r, r, r, w, color);
        }

        /// <summary>Fills everything outside a circle, for a scope view. Respects the clip rectangle.</summary>
        public void OutsideCircle(float cx, float cy, float radius, uint color)
        {
            float x = cx * scale, y = cy * scale, r = Math.Max(0, radius * scale);
            Vertex* v = Quad();
            Set(v, 0, 0, -x, -y, r, 0, 0, 0, color, Hole);
            Set(v + 1, width, 0, width - x, -y, r, 0, 0, 0, color, Hole);
            Set(v + 2, width, height, width - x, height - y, r, 0, 0, 0, color, Hole);
            Set(v + 3, 0, height, -x, height - y, r, 0, 0, 0, color, Hole);
        }

        public void FlashWash(uint centre, uint edge)
        {
            Vertex* v = Quad();
            for (int i = 0; i < 4; i++)
            {
                int x = i == 1 || i == 2 ? 1 : 0, y = i >= 2 ? 1 : 0;
                Set(v + i, width * x, height * y, x * 2 - 1, y * 2 - 1,
                    (edge >> 16 & 255) / 255f, (edge >> 8 & 255) / 255f, (edge & 255) / 255f, 0, centre, Wash);
            }
        }

        // ---- lines ----

        /// <summary>Any angle, round ends. For straight hairlines Rect is crisper.</summary>
        public void Line(float x0, float y0, float x1, float y1, float lineWidth, uint color)
        {
            float w = lineWidth * scale;
            if (!(w > 0)) return;
            if (w < 1) { color = Fade(color, w); w = 1; }
            SegmentPx(x0 * scale, y0 * scale, x1 * scale, y1 * scale, w / 2, 0, 0, 0, 0, color);
        }

        /// <summary>A single smooth streak, bright at the first point and fading out at the second.</summary>
        public void Streak(float x0, float y0, float x1, float y1, float lineWidth, uint color)
        {
            float w = lineWidth * scale;
            if (!(w > 0)) return;
            if (w < 1) { color = Fade(color, w); w = 1; }
            SegmentPx(x0 * scale, y0 * scale, x1 * scale, y1 * scale, w / 2, 0, 0, 0, 0, color, true);
        }

        /// <summary>
        /// Joined line through count points given as x, y pairs. Neighbouring pieces are cut where they meet, so
        /// a see-through line keeps an even colour. Points closer than a pixel or so are merged.
        /// </summary>
        public void Polyline(float[] xy, int count, float lineWidth, uint color)
        {
            float w = lineWidth * scale;
            count = Math.Min(count, xy.Length / 2);
            if (!(w > 0) || count < 1) return;
            if (w < 1) { color = Fade(color, w); w = 1; }
            float half = w / 2, near = Math.Max(0.75f, half * 0.5f);
            near *= near;

            float ax = xy[0] * scale, ay = xy[1] * scale, bx, by;
            int i = NextPoint(xy, count, 0, ax, ay, near, out bx, out by);
            if (i < 0) { SegmentPx(ax, ay, ax, ay, half, 0, 0, 0, 0, color); return; }
            float cutAx = 0, cutAy = 0; // direction of the cut at a; zero = none
            while (i >= 0)
            {
                float cx, cy, cutBx = 0, cutBy = 0;
                int next = NextPoint(xy, count, i, bx, by, near, out cx, out cy);
                if (next >= 0)
                {
                    float ux = bx - ax, uy = by - ay, vx = cx - bx, vy = cy - by;
                    float ul = (float)Math.Sqrt(ux * ux + uy * uy), vl = (float)Math.Sqrt(vx * vx + vy * vy);
                    ux /= ul; uy /= ul; vx /= vl; vy /= vl;
                    if (ux * vx + uy * vy > -0.5f) { cutBx = ux + vx; cutBy = uy + vy; } // sharper turns just overlap
                }
                SegmentPx(ax, ay, bx, by, half, cutAx, cutAy, cutBx, cutBy, color);
                ax = bx; ay = by; bx = cx; by = cy;
                cutAx = cutBx; cutAy = cutBy;
                i = next;
            }
        }

        int NextPoint(float[] xy, int count, int from, float x, float y, float near, out float nx, out float ny)
        {
            for (int k = from + 1; k < count; k++)
            {
                nx = xy[2 * k] * scale;
                ny = xy[2 * k + 1] * scale;
                float dx = nx - x, dy = ny - y;
                if (dx * dx + dy * dy >= near) return k;
            }
            nx = x; ny = y;
            return -1;
        }

        void SegmentPx(float ax, float ay, float bx, float by, float half, float cutAx, float cutAy, float cutBx, float cutBy, uint color, bool taper = false)
        {
            float dx = bx - ax, dy = by - ay, len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len > 0) { dx /= len; dy /= len; } else { dx = 1; dy = 0; }
            float e = half + 1;
            Vertex* v = Quad();
            for (int i = 0; i < 4; i++)
            {
                float along = i == 0 || i == 3 ? -e : len + e, across = i < 2 ? -e : e;
                float x = ax + dx * along - dy * across, y = ay + dy * along + dx * across;
                float sideA = cutAx == 0 && cutAy == 0 ? 1 : (x - ax) * cutAx + (y - ay) * cutAy;
                float sideB = cutBx == 0 && cutBy == 0 ? 1 : (bx - x) * cutBx + (by - y) * cutBy;
                // Interpolate line radius and premultiplied colour along the same quad.
                bool tail = taper && along > 0;
                Set(v + i, x, y, along, across, len, tail ? half * 0.35f : half, sideA, sideB, tail ? 0u : color, Segment);
            }
        }

        // ---- filled shapes ----

        /// <summary>Convex shape from x, y pairs, as triangles around the first point. Edges are smoothed by MSAA only.</summary>
        public void Fan(float[] xy, int count, uint color)
        {
            count = Math.Min(count, xy.Length / 2);
            for (int i = 1; i + 1 < count; i += 2)
            {
                int j = Math.Min(i + 2, count - 1); // two triangles per quad, or one with a repeated corner
                Vertex* v = Quad();
                SetSolid(v, xy[0], xy[1], color);
                SetSolid(v + 1, xy[2 * i], xy[2 * i + 1], color);
                SetSolid(v + 2, xy[2 * i + 2], xy[2 * i + 3], color);
                SetSolid(v + 3, xy[2 * j], xy[2 * j + 1], color);
            }
        }

        /// <summary>Area between a line and a horizontal base, fading from colorTop at the line to colorBase.</summary>
        public void AreaUnder(float[] xy, int count, float baseY, uint colorTop, uint colorBase)
        {
            count = Math.Min(count, xy.Length / 2);
            for (int i = 0; i + 1 < count; i++)
            {
                Vertex* v = Quad();
                SetSolid(v, xy[2 * i], xy[2 * i + 1], colorTop);
                SetSolid(v + 1, xy[2 * i + 2], xy[2 * i + 3], colorTop);
                SetSolid(v + 2, xy[2 * i + 2], baseY, colorBase);
                SetSolid(v + 3, xy[2 * i], baseY, colorBase);
            }
        }

        void SetSolid(Vertex* v, float x, float y, uint color) { Set(v, x * scale, y * scale, 0, 0, 0, 0, 0, 0, color, Solid); }

        // ---- text ----

        /// <summary>One line; y is the top of the line box, size the font's em height, both in units.</summary>
        public void Text(string text, float x, float y, float size, uint color, TextAlign align, FontWeight weight)
        {
            if (string.IsNullOrEmpty(text)) return;
            fixed (char* p = text) TextPx(p, text.Length, x, Snap(y * scale), atlas.Font(size * scale, weight), color, align);
        }

        /// <summary>For numbers written into a reused buffer, so the play loop makes no strings.</summary>
        public void Text(char[] text, int count, float x, float y, float size, uint color, TextAlign align, FontWeight weight)
        {
            count = Math.Min(count, text.Length);
            if (count <= 0) return;
            fixed (char* p = text) TextPx(p, count, x, Snap(y * scale), atlas.Font(size * scale, weight), color, align);
        }

        /// <summary>Like Text, but capital letters and digits are centred vertically on centreY. For buttons.</summary>
        public void TextMiddle(string text, float x, float centreY, float size, uint color, TextAlign align, FontWeight weight)
        {
            if (string.IsNullOrEmpty(text)) return;
            SizedFont f = atlas.Font(size * scale, weight);
            Glyph cap = atlas.Get(f, 'H');
            fixed (char* p = text) TextPx(p, text.Length, x, Snap(centreY * scale - cap.OffY - cap.H / 2f), f, color, align);
        }

        public float MeasureText(string text, float size, FontWeight weight)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            fixed (char* p = text) return MeasurePx(p, text.Length, atlas.Font(size * scale, weight)) / scale;
        }

        public float MeasureText(char[] text, int count, float size, FontWeight weight)
        {
            count = Math.Min(count, text.Length);
            if (count <= 0) return 0;
            fixed (char* p = text) return MeasurePx(p, count, atlas.Font(size * scale, weight)) / scale;
        }

        /// <summary>Distance between the lines of a paragraph, in units.</summary>
        public float LineHeight(float size, FontWeight weight) { return atlas.Font(size * scale, weight).LineHeight / scale; }

        /// <summary>Draws the common characters into the atlas now, so their first use during play costs nothing.</summary>
        public void WarmText(float size, FontWeight weight)
        {
            SizedFont f = atlas.Font(size * scale, weight);
            for (char c = ' '; c <= '~'; c++) atlas.Get(f, c);
        }

        int MeasurePx(char* p, int count, SizedFont f)
        {
            int w = 0;
            for (int i = 0; i < count; i++)
                if (!char.IsLowSurrogate(p[i])) w += atlas.Get(f, p[i]).Advance;
            return w;
        }

        void TextPx(char* p, int count, float x, float top, SizedFont f, uint color, TextAlign align)
        {
            float pen = x * scale;
            if (align != TextAlign.Left) pen -= MeasurePx(p, count, f) * (align == TextAlign.Center ? 0.5f : 1f);
            pen = Snap(pen);
            const float uv = 1f / GlyphAtlas.Size;
            for (int i = 0; i < count; i++)
            {
                if (char.IsLowSurrogate(p[i])) continue; // emoji and the like: one box for the pair
                Glyph g = atlas.Get(f, p[i]);
                if (g.W > 0)
                {
                    float x0 = pen + g.OffX, y0 = top + g.OffY, x1 = x0 + g.W, y1 = y0 + g.H;
                    float u0 = g.X * uv, v0 = g.Y * uv, u1 = (g.X + g.W) * uv, v1 = (g.Y + g.H) * uv;
                    Vertex* v = Quad();
                    Set(v, x0, y0, u0, v0, 0, 0, 0, 0, color, GlyphQuad);
                    Set(v + 1, x1, y0, u1, v0, 0, 0, 0, 0, color, GlyphQuad);
                    Set(v + 2, x1, y1, u1, v1, 0, 0, 0, 0, color, GlyphQuad);
                    Set(v + 3, x0, y1, u0, v1, 0, 0, 0, 0, color, GlyphQuad);
                }
                pen += g.Advance;
            }
        }

        // ---- clipping ----

        /// <summary>Limits drawing to a rectangle, inside any clip already set. Pair with PopClip.</summary>
        public void PushClip(float x, float y, float w, float h)
        {
            if (clipDepth == MaxClips) throw new InvalidOperationException("PushClip without PopClip");
            RECT r;
            r.Left = Math.Max(0, (int)Snap(x * scale));
            r.Top = Math.Max(0, (int)Snap(y * scale));
            r.Right = Math.Min(width, (int)Snap((x + w) * scale));
            r.Bottom = Math.Min(height, (int)Snap((y + h) * scale));
            if (clipDepth > 0)
            {
                RECT o = clips[clipDepth - 1];
                r.Left = Math.Max(r.Left, o.Left);
                r.Top = Math.Max(r.Top, o.Top);
                r.Right = Math.Min(r.Right, o.Right);
                r.Bottom = Math.Min(r.Bottom, o.Bottom);
            }
            Flush();
            clips[clipDepth++] = r;
            Gl.glEnable(Gl.SCISSOR_TEST);
            SetScissor(r);
        }

        public void PopClip()
        {
            if (clipDepth == 0) throw new InvalidOperationException("PopClip without PushClip");
            Flush();
            if (--clipDepth == 0) Gl.glDisable(Gl.SCISSOR_TEST);
            else SetScissor(clips[clipDepth - 1]);
        }

        void SetScissor(RECT r)
        {
            Gl.glScissor(r.Left, height - r.Bottom, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top));
        }

        public void Dispose()
        {
            atlas.Dispose();
            stream.Dispose();
            Gl.DeleteProgram(program);
            Marshal.FreeHGlobal(new IntPtr(verts));
        }
    }
}
