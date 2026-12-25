// The practice room, targets and cover, seen from the player's eye.
using System;
using System.Runtime.InteropServices;
using AimTrainer.Core;

namespace AimTrainer.Platform
{
    /// <summary>
    /// Angles are degrees, yaw right positive, pitch up positive, as in Contracts.cs. World axes: x is yaw 90,
    /// y is up, z is yaw 180; yaw 0 looks along -z. Targets sit at distance 1 from the eye.
    /// Order: Begin, Room, then Target and Occluder in any order (cover always ends up in front), then End.
    /// </summary>
    public sealed unsafe partial class Draw3D : IDisposable
    {
        struct Vertex
        {
            public float X, Y, Z;       // view space: right, up, forward
            public float Cx, Cy, Cz;    // ball direction or local coordinates for the flash shader
            public float Radius;        // ball: radians; 0 = vertex colour
            public float OutlinePx;
            public uint Color, Outline;
        }

        struct V3
        {
            public double X, Y, Z;
            public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
            public static V3 operator +(V3 a, V3 b) { return new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
            public static V3 operator -(V3 a, V3 b) { return new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
            public static V3 operator *(V3 a, double k) { return new V3(a.X * k, a.Y * k, a.Z * k); }
            public double Dot(V3 b) { return X * b.X + Y * b.Y + Z * b.Z; }
            public V3 Cross(V3 b) { return new V3(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X); }
            public V3 Unit() { return this * (1 / Math.Sqrt(Dot(this))); }
        }

        const string TargetVertex = @"#version 330 core
layout(location=0) in vec3 aPos;
layout(location=1) in vec3 aCentre;
layout(location=2) in vec2 aSize;
layout(location=3) in vec4 aColor;
layout(location=4) in vec4 aOutline;
uniform vec2 uLens;
out vec3 vRay;
flat out vec3 vCentre;
flat out vec2 vSize;
out vec4 vColor;
flat out vec4 vOutline;
void main() {
    gl_Position = vec4(aPos.xy * uLens, 0.0, aPos.z);
    vRay = aPos;
    vCentre = aCentre;
    vSize = aSize;
    vColor = aColor.bgra;
    vOutline = aOutline.bgra;
}";

        // A ball is not a mesh: each pixel compares the angle between its own ray and the ball's centre with the radius.
        const string TargetFragment = @"#version 330 core
in vec3 vRay;
flat in vec3 vCentre;
flat in vec2 vSize;
in vec4 vColor;
flat in vec4 vOutline;
uniform vec3 uWorldUp;
out vec4 oColor;
void main() {
    if (vSize.x == 0.0) { oColor = vec4(vColor.rgb * vColor.a, vColor.a); return; }
    vec3 ray = normalize(vRay);
    float s = length(cross(ray, vCentre));
    float c = dot(ray, vCentre);
    float angle = atan(s, c);
    float pixel = max(length(vec2(dFdx(angle), dFdy(angle))), 1e-7);
    float edge = (vSize.x - angle) / pixel;
    float inside = clamp(0.5 + edge, 0.0, 1.0);
    float cover = clamp(0.5 + edge + vSize.y, 0.0, 1.0);
    if (cover <= 0.0) discard;
    float k = min(s / sin(vSize.x), 1.0);
    vec3 outward = (ray - vCentre * c) / max(s, 1e-7);
    vec3 normal = outward * k - vCentre * sqrt(1.0 - k * k);
    float light = 0.5 + 0.5 * dot(normal, normalize(uWorldUp * 0.55 - vCentre)); // reaches around, no hard shadow line
    vec4 body = vec4(vColor.rgb * (0.44 + 0.58 * light * light), vColor.a);
    vec4 col = vSize.y > 0.0 ? mix(vOutline, body, inside) : body;
    oColor = vec4(min(col.rgb, 1.0) * col.a, col.a) * cover;
}";

        const string RoomVertex = @"#version 330 core
layout(location=0) in vec3 aPos;
layout(location=1) in vec3 aGrid; // place on the grid, then 0 floor, 1 wall, 2 ceiling, 3 to 5 see Draw3DRooms
uniform vec2 uLens;
uniform vec3 uRight;
uniform vec3 uUp;
uniform vec3 uForward;
uniform vec3 uEye;
out vec3 vPos;
out vec2 vGrid;
flat out float vKind;
void main() {
    vec3 p = aPos - uEye;
    gl_Position = vec4(dot(p, uRight) * uLens.x, dot(p, uUp) * uLens.y, 0.0, dot(p, uForward));
    vPos = aPos;
    vGrid = aGrid.xy;
    vKind = aGrid.z;
}";

        const string RoomFragment = @"#version 330 core
in vec3 vPos;
in vec2 vGrid;
flat in float vKind;
uniform vec4 uFloor;
uniform vec4 uWall;
uniform vec4 uGrid;
uniform vec2 uLine; // half line width in pixels, screen height / 1080
uniform vec3 uCentre;
uniform vec3 uHalf;
out vec4 oColor;
// Lighter and darker by adding grey. Red, green and blue then stay the same number of steps apart and are rounded
// together, so no pixel changes its hue. Multiplying lets them step one by one: coloured patches in colours this dark.
vec3 shade(vec3 c, float light) { return c + dot(c, vec3(0.2126, 0.7152, 0.0722)) * (light - 1.0); }
float lines(vec2 at, vec2 pixel) {
    vec2 d = abs(fract(at - 0.5) - 0.5) / pixel;
    vec2 l = clamp(uLine.x + 0.5 - d, 0.0, 1.0) * (1.0 - smoothstep(0.12, 0.4, pixel));
    return max(l.x, l.y);
}
// Finer grids appear as their cells get large on screen, so a zoomed view still shows motion.
float finer(vec2 at, vec2 pixel, float n) {
    float cell = 1.0 / (max(pixel.x, pixel.y) * n * uLine.y);
    return lines(at * n, pixel * n) * smoothstep(35.0, 120.0, cell);
}
void main() {
    vec2 pixel = max(sqrt(dFdx(vGrid) * dFdx(vGrid) + dFdy(vGrid) * dFdy(vGrid)), 1e-7);
    vec3 base = vKind < 0.5 ? uFloor.rgb : vKind < 1.5 ? uWall.rgb : shade(uWall.rgb, vKind < 2.5 ? 0.8 : vKind < 3.5 ? 0.8 : vKind < 4.5 ? 1.35 : 2.0);
    vec3 q = max(uHalf - abs(vPos - uCentre), 0.0);
    float corner = max(min(q.x, q.y), min(max(q.x, q.y), q.z)); // distance to the nearest edge of this face
    // Soft light in the middle of every face. Of the three axes one is the face's own normal and always 0.
    vec3 e = q / uHalf;
    float far = max(e.x, max(e.y, e.z));
    float near = max(min(e.x, e.y), min(max(e.x, e.y), e.z));
    float light = mix(0.72, 1.22, smoothstep(0.0, 1.0, sqrt(far * near)));
    base = shade(base, light * (1.0 - 0.2 * exp(-corner * 0.8)));
    float g = max(lines(vGrid, pixel), max(0.65 * finer(vGrid, pixel, 5.0), 0.45 * finer(vGrid, pixel, 25.0)));
    vec3 col = mix(base, shade(uGrid.rgb, light), g * uGrid.a);
    float noise = fract(sin(dot(gl_FragCoord.xy, vec2(12.9898, 78.233))) * 43758.5453) - 0.5;
    // The noise hides the steps of dark gradients. Rounded here and once for all three, because the card rounds each by itself.
    oColor = vec4(col + (floor(col.r * 255.0 + noise + 0.5) / 255.0 - col.r), 1.0);
}";

        const float HalfRoom = 9, FloorY = -1.7f, CeilingY = 4.3f;
        const double Deg = Math.PI / 180, MaxRadius = 60 * Deg;
        const int Capacity = 2048; // quads
        readonly Vertex* targets, covers;
        readonly QuadStream stream;
        readonly uint program, roomProgram, roomVao, roomVbo;
        readonly int uLens, uWorldUp, rLens, rRight, rUp, rForward, rEye, rFloor, rWall, rGrid, rLine, rCentre, rHalf;
        int targetQuads, coverQuads, width, height;
        double tanX, tanY, outlinePx;
        V3 right, up, forward;

        public Draw3D()
        {
            targets = (Vertex*)Marshal.AllocHGlobal(Capacity * 4 * sizeof(Vertex));
            covers = (Vertex*)Marshal.AllocHGlobal(Capacity * 4 * sizeof(Vertex));
            program = Gl.Program("target", TargetVertex, TargetFragment);
            uLens = Gl.Uniform(program, "uLens");
            uWorldUp = Gl.Uniform(program, "uWorldUp");
            flashProgram = Gl.Program("flash", FlashVertex, FlashFragment);
            flashLens = Gl.Uniform(flashProgram, "uLens");
            flashModel = Gl.Uniform(flashProgram, "uModel");
            flashTrail = Gl.Uniform(flashProgram, "uTrail");
            int stride = sizeof(Vertex);
            stream = new QuadStream(stride, 8192);
            Gl.Attrib(0, 3, Gl.FLOAT, false, stride, 0);
            Gl.Attrib(1, 3, Gl.FLOAT, false, stride, 12);
            Gl.Attrib(2, 2, Gl.FLOAT, false, stride, 24);
            Gl.Attrib(3, 4, Gl.UNSIGNED_BYTE, true, stride, 32);
            Gl.Attrib(4, 4, Gl.UNSIGNED_BYTE, true, stride, 36);

            roomProgram = Gl.Program("room", RoomVertex, RoomFragment);
            rLens = Gl.Uniform(roomProgram, "uLens");
            rRight = Gl.Uniform(roomProgram, "uRight");
            rUp = Gl.Uniform(roomProgram, "uUp");
            rForward = Gl.Uniform(roomProgram, "uForward");
            rEye = Gl.Uniform(roomProgram, "uEye");
            rFloor = Gl.Uniform(roomProgram, "uFloor");
            rWall = Gl.Uniform(roomProgram, "uWall");
            rGrid = Gl.Uniform(roomProgram, "uGrid");
            rLine = Gl.Uniform(roomProgram, "uLine");
            rCentre = Gl.Uniform(roomProgram, "uCentre");
            rHalf = Gl.Uniform(roomProgram, "uHalf");
            roomVao = Gl.GenVertexArray();
            Gl.BindVertexArray(roomVao);
            roomVbo = Gl.GenBuffer();
            Gl.BindBuffer(Gl.ARRAY_BUFFER, roomVbo);
            float[] room = BuildRoom();
            fixed (float* p = room) Gl.BufferData(Gl.ARRAY_BUFFER, new IntPtr(room.Length * 4), p, Gl.STATIC_DRAW);
            Gl.Attrib(0, 3, Gl.FLOAT, false, 24, 0);
            Gl.Attrib(1, 3, Gl.FLOAT, false, 24, 12);
        }

        static float[] BuildRoom()
        {
            float[] v = new float[6 * 6 * 6];
            int n = 0;
            float[] corners = { 0, 0, 1, 0, 1, 1, 0, 0, 1, 1, 0, 1 };
            for (int face = 0; face < 6; face++)
                for (int i = 0; i < 6; i++)
                {
                    float a = corners[2 * i], b = corners[2 * i + 1];
                    float s = (2 * a - 1) * HalfRoom, t = (2 * b - 1) * HalfRoom, y = FloorY + b * (CeilingY - FloorY);
                    float side = face % 2 == 0 ? -HalfRoom : HalfRoom;
                    if (face < 2) { v[n] = s; v[n + 1] = face == 0 ? FloorY : CeilingY; v[n + 2] = t; }
                    else if (face < 4) { v[n] = side; v[n + 1] = y; v[n + 2] = s; }
                    else { v[n] = s; v[n + 1] = y; v[n + 2] = side; }
                    v[n + 3] = s;
                    v[n + 4] = face < 2 ? t : y - FloorY;
                    v[n + 5] = face == 0 ? 0 : face == 1 ? 2 : 1;
                    n += 6;
                }
            return v;
        }

        static V3 Direction(double yawDeg, double pitchDeg)
        {
            double y = yawDeg * Deg, p = pitchDeg * Deg;
            return new V3(Math.Sin(y) * Math.Cos(p), Math.Sin(p), -Math.Cos(y) * Math.Cos(p));
        }

        static V3 RightOf(double yawDeg) { return new V3(Math.Cos(yawDeg * Deg), 0, Math.Sin(yawDeg * Deg)); }

        /// <summary>w and h are the target's size in pixels. Any vertical field of view from below 1 to 170 degrees.</summary>
        public void Begin(int w, int h, float verticalFovDeg, float yawDeg, float pitchDeg)
        {
            width = Math.Max(1, w);
            height = Math.Max(1, h);
            tanY = Math.Tan(Math.Max(0.1, Math.Min(170.0, verticalFovDeg)) * Deg / 2);
            tanX = tanY * width / height;
            outlinePx = Math.Max(1.5, height / 720.0);
            forward = Direction(yawDeg, pitchDeg);
            right = RightOf(yawDeg);
            up = right.Cross(forward);
            targetQuads = 0;
            coverQuads = 0;
            Gl.glViewport(0, 0, width, height);
            Gl.glDisable(Gl.DEPTH_TEST);
            Gl.glDisable(Gl.CULL_FACE);
            Gl.glDisable(Gl.SCISSOR_TEST);
            Gl.glEnable(Gl.MULTISAMPLE);
            Gl.glEnable(Gl.BLEND);
            Gl.glBlendFunc(Gl.ONE, Gl.ONE_MINUS_SRC_ALPHA);
        }

        /// <summary>
        /// Fills the whole view, so no Clear is needed. The alpha of grid sets how strong the lines are. eyeX: metres the
        /// player walked to the right; must stay inside the room.
        /// </summary>
        public void Room(uint floor, uint wall, uint grid, float eyeX = 0)
        {
            Gl.UseProgram(roomProgram);
            Gl.Uniform2f(rLens, (float)(1 / tanX), (float)(1 / tanY));
            Uniform(rRight, right);
            Uniform(rUp, up);
            Uniform(rForward, forward);
            Gl.Uniform3f(rEye, eyeX, 0, 0);
            Color(rFloor, floor);
            Color(rWall, wall);
            Color(rGrid, grid);
            float k = height / 1080f;
            Gl.Uniform2f(rLine, Math.Max(0.5f, 0.6f * k), 1 / k);
            Gl.Uniform3f(rCentre, 0, (FloorY + CeilingY) / 2, 0);
            Gl.Uniform3f(rHalf, HalfRoom, (CeilingY - FloorY) / 2, HalfRoom);
            Gl.BindVertexArray(roomVao);
            Gl.glDrawArrays(Gl.TRIANGLES, 0, 36);
        }

        static void Uniform(int loc, V3 v) { Gl.Uniform3f(loc, (float)v.X, (float)v.Y, (float)v.Z); }

        static void Color(int loc, uint c)
        {
            Gl.Uniform4f(loc, ((c >> 16) & 255) / 255f, ((c >> 8) & 255) / 255f, (c & 255) / 255f, (c >> 24) / 255f);
        }

        // ---- targets ----

        public void Sphere(float yawDeg, float pitchDeg, float radiusDeg, uint color)
        {
            Target(TargetShape.Ball, yawDeg, pitchDeg, radiusDeg, color, false, 0);
        }

        /// <summary>
        /// Exact shapes, for a hit test with a ray from the eye. With d the unit direction of the target:
        /// Ball: angle between ray and d at most radiusDeg. Cube: box around d with faces along the world axes and half
        /// edge tan(radiusDeg). Square: centred at d, facing the eye, sides level, half edge tan(radiusDeg).
        /// The outline lies outside the shape and is not part of the hit area.
        /// </summary>
        public void Target(TargetShape shape, float yawDeg, float pitchDeg, float radiusDeg, uint color, bool outline, uint outlineColor)
        {
            double r = Math.Min(radiusDeg * Deg, MaxRadius);
            if (!(r > 0)) return;
            V3 d = Direction(yawDeg, pitchDeg);
            if (shape == TargetShape.Ball) Ball(d, r, color, outline, outlineColor);
            else if (shape == TargetShape.Cube) Cube(d, Math.Tan(r), color, outline, outlineColor);
            else Square(d, RightOf(yawDeg), Math.Tan(r), color, outline, outlineColor);
        }

        void Ball(V3 d, double r, uint color, bool outline, uint outlineColor)
        {
            V3 c = View(d);
            // A flat square in front of the ball, large enough for the edge, its smoothing and the outline.
            double grow = ((outline ? outlinePx : 0) + 2) * 2 * tanY / height;
            double half = Math.Tan(Math.Min(r + grow, 80 * Deg));
            V3 side = Math.Abs(c.Y) < 0.9 ? new V3(0, 1, 0) : new V3(1, 0, 0);
            V3 a = side.Cross(c).Unit(), b = c.Cross(a);
            Vertex* v = TargetQuad();
            for (int i = 0; i < 4; i++)
            {
                V3 p = c + a * (i == 0 || i == 3 ? -half : half) + b * (i < 2 ? -half : half);
                Put(v + i, p, color);
                v[i].Cx = (float)c.X;
                v[i].Cy = (float)c.Y;
                v[i].Cz = (float)c.Z;
                v[i].Radius = (float)r;
                v[i].OutlinePx = outline ? (float)outlinePx : 0;
                v[i].Outline = outlineColor;
            }
        }

        void Cube(V3 d, double h, uint color, bool outline, uint outlineColor)
        {
            V3* p = stackalloc V3[8];
            for (int i = 0; i < 8; i++)
                p[i] = View(d + new V3((i & 1) != 0 ? h : -h, (i & 2) != 0 ? h : -h, (i & 4) != 0 ? h : -h));
            if (outline) Outline(p, 8, outlineColor);
            V3 light = (new V3(0, 0.55, 0) + d * -1).Unit();
            for (int axis = 0; axis < 3; axis++)
            {
                double at = axis == 0 ? d.X : axis == 1 ? d.Y : d.Z;
                if (Math.Abs(at) <= h) continue; // the eye is between the planes of this pair: both seen edge-on or from behind
                bool high = at < 0;              // the face that looks towards the eye
                double facing = (axis == 0 ? light.X : axis == 1 ? light.Y : light.Z) * (high ? 1 : -1);
                uint shade = Shade(color, 0.5 + 0.52 * Math.Max(0, facing));
                int bit = 1 << axis, u = 1 << ((axis + 1) % 3), w = 1 << ((axis + 2) % 3), first = high ? bit : 0;
                Vertex* v = TargetQuad();
                Put(v, p[first], shade);
                Put(v + 1, p[first | u], shade);
                Put(v + 2, p[first | u | w], shade);
                Put(v + 3, p[first | w], shade);
            }
        }

        void Square(V3 d, V3 level, double h, uint color, bool outline, uint outlineColor)
        {
            V3 upright = level.Cross(d);
            V3* p = stackalloc V3[4];
            for (int i = 0; i < 4; i++)
                p[i] = View(d + level * (i == 0 || i == 3 ? -h : h) + upright * (i < 2 ? -h : h));
            if (outline) Outline(p, 4, outlineColor);
            Vertex* v = TargetQuad();
            for (int i = 0; i < 4; i++) Put(v + i, p[i], color);
        }

        /// <summary>The body under a head with this centre and radius, exactly the shape of Hit.OnBody. Draw it before the head. tall: LiveTarget.Tall.</summary>
        public void Body(float yawDeg, float pitchDeg, float radiusDeg, uint color, bool outline, uint outlineColor, float tall = 0)
        {
            double r = Math.Min(radiusDeg * Deg, MaxRadius);
            if (!(r > 0)) return;
            V3 d = Direction(yawDeg, pitchDeg), level = RightOf(yawDeg);
            double h = Math.Tan(r);
            double* half = stackalloc double[3];
            double* at = stackalloc double[3];
            half[0] = Hit.BodyNeck * h; half[1] = Hit.BodyHalf * h; half[2] = Hit.BodyFootHalf * h;
            at[0] = Hit.BodyTop * h; at[1] = Hit.BodyShoulder * h; at[2] = Hit.BodyFoot(pitchDeg, radiusDeg, tall) * h;
            if (outline)
            {
                V3* p = stackalloc V3[6];
                for (int i = 0; i < 6; i++) p[i] = View(d + level * (i % 2 == 0 ? -half[i / 2] : half[i / 2]) + new V3(0, at[i / 2], 0));
                Outline(p, 6, outlineColor);
            }
            // Lit like a pillar: upright strips that get darker towards the sides. A little darker than the head as a whole.
            const int strips = 24;
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < strips; i++)
                {
                    double a = Math.Sin(((double)i / strips - 0.5) * Math.PI), b = i == strips - 1 ? 1 : Math.Sin(((i + 1.0) / strips - 0.5) * Math.PI);
                    double light = 0.5 + 0.44 * Math.Cos(((i + 0.5) / strips - 0.5) * Math.PI);
                    uint c = Shade(color, 0.85 * (0.44 + 0.58 * light * light));
                    V3 top = d + new V3(0, at[row], 0), low = d + new V3(0, at[row + 1], 0);
                    Vertex* v = TargetQuad();
                    Put(v, View(top + level * (a * half[row])), c);
                    Put(v + 1, View(top + level * (b * half[row])), c);
                    Put(v + 2, View(low + level * (b * half[row + 1])), c);
                    Put(v + 3, View(low + level * (a * half[row + 1])), c);
                }
        }

        /// <summary>
        /// Band of constant pixel width around the convex outline of the points. Its inner edge uses the shape's own
        /// corners, so no gap can show between them.
        /// </summary>
        void Outline(V3* p, int n, uint color)
        {
            const double Behind = 0.02;
            double* sx = stackalloc double[8];
            double* sy = stackalloc double[8];
            int* order = stackalloc int[8];
            int* hull = stackalloc int[18];
            double kx = width / (2 * tanX), ky = height / (2 * tanY);
            for (int i = 0; i < n; i++)
            {
                if (p[i].Z < Behind) return; // reaches beside or behind the eye: far off screen in any normal view
                sx[i] = p[i].X / p[i].Z * kx;
                sy[i] = p[i].Y / p[i].Z * ky;
                int j = i;
                while (j > 0 && (sx[order[j - 1]] > sx[i] || (sx[order[j - 1]] == sx[i] && sy[order[j - 1]] > sy[i])))
                {
                    order[j] = order[j - 1];
                    j--;
                }
                order[j] = i;
            }
            // Monotone chain, counter-clockwise. Nearly straight corners are dropped, they would give unstable normals.
            int m = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                int start = m;
                for (int i = 0; i < n; i++)
                {
                    int q = order[pass == 0 ? i : n - 1 - i];
                    while (m >= start + 2 && Turn(sx, sy, hull[m - 2], hull[m - 1], q) < 1e-4) m--;
                    hull[m++] = q;
                }
                m--; // the last point starts the other half
            }
            if (m < 3) return;
            for (int i = 0; i < m; i++)
            {
                int a = hull[(i + m - 1) % m], b = hull[i], c = hull[(i + 1) % m], e = hull[(i + 2) % m];
                Vertex* v = TargetQuad();
                Put(v, p[b], color);
                Put(v + 1, p[c], color);
                Put(v + 2, Outer(p, sx, sy, b, c, e, kx, ky), color);
                Put(v + 3, Outer(p, sx, sy, a, b, c, kx, ky), color);
            }
        }

        static double Turn(double* x, double* y, int a, int b, int c)
        {
            return (x[b] - x[a]) * (y[c] - y[a]) - (y[b] - y[a]) * (x[c] - x[a]);
        }

        /// <summary>Corner b of a counter-clockwise shape, moved outwards so both of its edges move by the line width.</summary>
        V3 Outer(V3* p, double* x, double* y, int a, int b, int c, double kx, double ky)
        {
            double ux = x[b] - x[a], uy = y[b] - y[a], vx = x[c] - x[b], vy = y[c] - y[b];
            double ul = Math.Sqrt(ux * ux + uy * uy), vl = Math.Sqrt(vx * vx + vy * vy);
            double nx = uy / ul, ny = -ux / ul, mx = vy / vl, my = -vx / vl;
            double k = outlinePx / Math.Max(0.3, 1 + nx * mx + ny * my);
            double z = p[b].Z;
            return new V3((x[b] + (nx + mx) * k) / kx * z, (y[b] + (ny + my) * k) / ky * z, z);
        }

        /// <summary>
        /// Cover in front of all targets: every direction with yaw and pitch inside the given limits, exactly. It
        /// stands on a cylinder around the player, so its sides are upright and its top bends very slightly.
        /// </summary>
        public void Occluder(float yawLeftDeg, float yawRightDeg, float pitchBottomDeg, float pitchTopDeg, uint color)
        {
            double span = Math.Min(360.0, yawRightDeg - (double)yawLeftDeg);
            double bottom = Math.Max(-89.9, pitchBottomDeg), top = Math.Min(89.9, pitchTopDeg);
            if (!(span > 0) || !(top > bottom)) return;
            int n = Math.Max(1, (int)Math.Ceiling(span / 0.5));
            V3 b0 = View(Direction(yawLeftDeg, bottom)), t0 = View(Direction(yawLeftDeg, top));
            for (int i = 1; i <= n; i++)
            {
                double yaw = yawLeftDeg + span * i / n;
                V3 b1 = View(Direction(yaw, bottom)), t1 = View(Direction(yaw, top));
                if (coverQuads == Capacity) throw new InvalidOperationException("Too many occluders in one frame");
                Vertex* v = covers + 4 * coverQuads++;
                Put(v, b0, color);
                Put(v + 1, b1, color);
                Put(v + 2, t1, color);
                Put(v + 3, t0, color);
                b0 = b1;
                t0 = t1;
            }
        }

        /// <summary>
        /// A cloud with the reach of the wall it stands for: its soft bumps end 0.25 degrees beside the sides, so nobody looks
        /// hidden who is not, or the other way round.
        /// </summary>
        public void Smoke(float yawLeftDeg, float yawRightDeg, float pitchBottomDeg, float pitchTopDeg, uint color)
        {
            const double over = 0.25;
            // A thin haze around it. Whoever stands in it can be seen and hit.
            uint haze = (color & 0xFFFFFF) | 0x30000000;
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; pitchTopDeg - 1.5 - 3.1 * i > pitchBottomDeg; i++)
                    Puff((side < 0 ? yawLeftDeg : yawRightDeg) - side * 1.6, pitchTopDeg - 1.5 - 3.1 * i, 2.5 + 0.5 * Math.Sin(2.1 * i + side), haze);
            Occluder(yawLeftDeg, yawRightDeg, pitchBottomDeg, pitchTopDeg, color);
            double wide = yawRightDeg - (double)yawLeftDeg;
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; pitchTopDeg - 0.4 - 1.5 * i > pitchBottomDeg; i++)
                {
                    double r = 1.5 + 0.45 * Math.Sin(2.4 * i + side);
                    Puff((side < 0 ? yawLeftDeg : yawRightDeg) - side * (r - over), pitchTopDeg - 0.4 - 1.5 * i, r, color);
                }
            int top = (int)Math.Ceiling(wide / 1.7);
            for (int i = 1; i < top; i++) Puff(yawLeftDeg + wide * i / top, pitchTopDeg - 0.5, 1.5 + 0.5 * Math.Sin(1.9 * i), color);
            // Lighter from above, uneven inside. Always the same, so nothing in it moves.
            uint light = (Shade(color, 1.5) & 0xFFFFFF) | 0x24000000, dark = (Shade(color, 0.6) & 0xFFFFFF) | 0x22000000;
            for (int i = 0; i < 40; i++)
            {
                double a = i * 0.618034 % 1, r = 1.4 + 1.3 * (i * 0.381966 % 1), y = pitchTopDeg - r - (pitchTopDeg - pitchBottomDeg - 2 * r) * i / 40;
                Puff(yawLeftDeg + r + (wide - 2 * r) * a, y, r, i % 3 == 2 ? dark : light);
                Puff(yawLeftDeg + r + (wide - 2 * r) * a, y + 0.25 * r, 0.62 * r, i % 3 == 2 ? dark : light);
            }
        }

        /// <summary>A flat round spot among the covers.</summary>
        void Puff(double yaw, double pitch, double r, uint color)
        {
            const int n = 12;
            V3 middle = View(Direction(yaw, pitch));
            for (int i = 0; i < n; i++)
            {
                if (coverQuads == Capacity) throw new InvalidOperationException("Too many occluders in one frame");
                Vertex* v = covers + 4 * coverQuads++;
                Put(v, middle, color);
                for (int k = 0; k < 3; k++)
                {
                    double a = -Math.PI * (2 * i + k) / n;
                    Put(v + 1 + k, View(Direction(yaw + r * Math.Cos(a), pitch + r * Math.Sin(a))), color);
                }
            }
        }

        /// <summary>A small diamond above a head, for friends.</summary>
        public void Mark(float yawDeg, float pitchDeg, float radiusDeg, uint color)
        {
            double r = Math.Min(radiusDeg * Deg, MaxRadius), size = 0.5 * Math.Tan(r);
            V3 d = Direction(yawDeg, pitchDeg) + new V3(0, 2.1 * Math.Tan(r), 0), level = RightOf(yawDeg);
            Vertex* v = TargetQuad();
            Put(v, View(d + new V3(0, size, 0)), color);
            Put(v + 1, View(d + level * size), color);
            Put(v + 2, View(d + new V3(0, -size, 0)), color);
            Put(v + 3, View(d + level * -size), color);
        }

        V3 View(V3 world) { return new V3(world.Dot(right), world.Dot(up), world.Dot(forward)); }

        static uint Shade(uint c, double f)
        {
            uint r = (uint)Math.Min(255, ((c >> 16) & 255) * f + 0.5), g = (uint)Math.Min(255, ((c >> 8) & 255) * f + 0.5);
            uint b = (uint)Math.Min(255, (c & 255) * f + 0.5);
            return (c & 0xFF000000) | (r << 16) | (g << 8) | b;
        }

        static void Put(Vertex* v, V3 p, uint color)
        {
            v->X = (float)p.X; v->Y = (float)p.Y; v->Z = (float)p.Z;
            v->Cx = v->Cy = v->Cz = v->Radius = v->OutlinePx = 0;
            v->Color = color;
            v->Outline = 0;
        }

        Vertex* TargetQuad()
        {
            if (targetQuads == Capacity) { Flush(targets, targetQuads); targetQuads = 0; }
            return targets + 4 * targetQuads++;
        }

        void Flush(Vertex* v, int quads)
        {
            if (quads == 0) return;
            Gl.UseProgram(program);
            Gl.Uniform2f(uLens, (float)(1 / tanX), (float)(1 / tanY));
            Uniform(uWorldUp, View(new V3(0, 1, 0)));
            stream.Draw(v, quads);
        }

        public void End()
        {
            Flush(targets, targetQuads);
            Flush(covers, coverQuads);
            targetQuads = 0;
            coverQuads = 0;
        }

        public void Dispose()
        {
            stream.Dispose();
            if (wallStream != null) wallStream.Dispose();
            uint a = roomVao, b = roomVbo;
            Gl.DeleteVertexArrays(1, &a);
            Gl.DeleteBuffers(1, &b);
            Gl.DeleteProgram(program);
            Gl.DeleteProgram(flashProgram);
            Gl.DeleteProgram(roomProgram);
            Marshal.FreeHGlobal(new IntPtr(targets));
            Marshal.FreeHGlobal(new IntPtr(covers));
        }
    }
}
