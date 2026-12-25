using System;
using AimTrainer.Core;

namespace AimTrainer.Platform
{
    public sealed unsafe partial class Draw3D
    {
        readonly uint flashProgram;
        readonly int flashLens, flashModel, flashTrail;

        // The small effect pass shares the target stream and lens. Flush earlier
        // targets first, then draw the solid parts and finally the walls in End().
        public void Projectile(LiveFlash flash)
        {
            if (targetQuads > 0)
            {
                Flush(targets, targetQuads);
                targetQuads = 0;
            }
            V3 centre = Direction(flash.Yaw, flash.Pitch);
            V3 level = RightOf(flash.Yaw), upright = level.Cross(centre);
            double size = Deg * (1.13 + 0.29 * flash.Fuse * flash.Fuse);
            V3 tail = Direction(flash.TrailYaw, flash.TrailPitch);
            V3 mid = Direction(flash.MidYaw, flash.MidPitch);
            double tx = tail.Dot(level) / size, ty = tail.Dot(upright) / size;
            double mx = mid.Dot(level) / size, my = mid.Dot(upright) / size;

            // Pad the head for the glow, extending only the trailing edge for
            // fast throws. Local coordinates interpolate in perspective.
            const double pad = 3.8;
            Vertex* quad = stackalloc Vertex[4];
            for (int i = 0; i < 4; i++)
            {
                double x = i == 0 || i == 3 ? Math.Min(-pad, tx - 1) : Math.Max(pad, tx + 1);
                double y = i < 2 ? Math.Min(-pad, ty - 1) : Math.Max(pad, ty + 1);
                Put(quad + i, View(centre + level * (size * x) + upright * (size * y)), 0);
                quad[i].Cx = (float)x;
                quad[i].Cy = (float)y;
                quad[i].Cz = flash.Fuse;
            }
            Gl.UseProgram(flashProgram);
            Gl.Uniform2f(flashLens, (float)(1 / tanX), (float)(1 / tanY));
            Gl.Uniform1i(flashModel, (int)flash.Model);
            Gl.Uniform4f(flashTrail, (float)tx, (float)ty, (float)mx, (float)my);
            stream.Draw(quad, 1);

            FlashMesh mesh = new FlashMesh(this, centre, level * size, upright * size);
            if (flash.Model == FlashModel.Kite) mesh.Kite(flash.Fuse, tx, ty);
            if (flash.Model == FlashModel.Capsule) mesh.Capsule(flash.Fuse);
        }

        struct FlashMesh
        {
            readonly Draw3D scene;
            readonly V3 origin, horizontal, vertical, depth;

            public FlashMesh(Draw3D scene, V3 origin, V3 horizontal, V3 vertical)
            {
                this.scene = scene;
                this.origin = origin;
                this.horizontal = horizontal;
                this.vertical = vertical;
                depth = origin * Math.Sqrt(horizontal.Dot(horizontal));
            }

            void Panel(V3 a, V3 b, V3 c, V3 d, uint start, uint end)
            {
                Vertex* v = scene.TargetQuad();
                Put(v, scene.View(a), start);
                Put(v + 1, scene.View(b), start);
                Put(v + 2, scene.View(c), end);
                Put(v + 3, scene.View(d), end);
            }

            // Two tapered halves meet along a raised shaft. Varying the ridge
            // and translucent tips keeps neighbouring feathers distinct in flight.
            void Feather(V3 root, V3 tip, V3 width, uint baseColor, uint highlight)
            {
                V3 spine = root * 0.48 + tip * 0.52 - depth * 0.085;
                V3 left = spine + width, right = spine - width * 0.76;
                Panel(root, root, left, spine, baseColor, Shade(highlight, 0.74));
                Panel(root, root, spine, right, baseColor, highlight);
                Panel(left, spine, tip, tip, Shade(highlight, 0.74), 0xD297FFBA);
                Panel(spine, right, tip, tip, highlight, 0xE2D9FF99);
            }

            public void Kite(double fuse, double tx, double ty)
            {
                double direction = tx > 0 ? -1 : 1;
                double beat = 4.7 * Math.PI * fuse;
                double bank = direction * Math.Atan2(-ty, Math.Abs(tx) + 0.1) * 0.36;
                V3 up = vertical * Math.Cos(bank) - horizontal * Math.Sin(bank);
                V3 across = horizontal * Math.Cos(bank) + vertical * Math.Sin(bank);
                V3 back = depth * 0.91 - across * (0.36 * direction) - up * 0.37;
                V3 span = across * 0.93 + depth * (0.36 * direction);
                V3 tail = origin + back * 1.8 - up * 0.18;
                for (int i = -2; i <= 2; i++)
                    Feather(origin, tail + span * (0.24 * i) - back * (0.1 * Math.Abs(i)),
                        span * 0.15, 0xFF0C462E, 0xEF43DA6D);

                // The wrist lags behind the elbow. Draw the far wing first.
                for (int pass = 0; pass < 2; pass++)
                {
                    double side = pass == 0 ? direction : -direction;
                    V3 outwards = span * side;
                    double lift = 0.26 + 0.47 * Math.Sin(beat);
                    double bend = 0.11 + 0.79 * Math.Sin(beat - 0.8);
                    V3 shoulder = origin + outwards * 0.14;
                    V3 wrist = shoulder + outwards * (1.27 * Math.Cos(lift)) + up * (1.19 * Math.Sin(lift)) - back * 0.22;
                    V3 outer = outwards * Math.Cos(bend) + up * Math.Sin(bend);
                    V3 edge = wrist + outer * 1.53 + back * 0.23;
                    V3 fold = wrist + outer * 0.73 + back * 0.41 - up * 0.2;
                    Panel(wrist, wrist + back * 0.58 - up * 0.43, fold, edge, 0xFF10744F, 0xDF72FF91);
                    for (int i = 6; i >= 0; i--)
                    {
                        double f = i / 6.0;
                        V3 root = wrist - outwards * (0.45 * f) + back * (0.31 * f);
                        V3 tip = edge + back * (1.23 * f) - outer * (1.14 * f * f) - up * (0.94 * f);
                        Feather(root, tip, back * 0.32 - up * 0.17 + outwards * (0.25 * f),
                            0xFA106A4E, i % 2 == 0 ? 0xF04CFF9B : 0xF01BCA76);
                    }
                    for (int i = 0; i < 6; i++)
                    {
                        double f = i / 6.0;
                        V3 root = shoulder * (1 - f) + wrist * f;
                        Feather(root, root + back * (1.12 + 0.26 * f) - up * (0.39 + 0.24 * f) + outwards * 0.43,
                            outwards * 0.27 + up * (lift * 0.24), 0xFF0C5B42, 0xEF55F578);
                    }
                    for (int i = 0; i < 5; i++)
                    {
                        double f = i / 5.0;
                        V3 basePoint = shoulder * (1 - f) + wrist * f;
                        Feather(basePoint, basePoint + outwards * 0.49 + back * 0.67 - up * 0.31,
                            outwards * 0.32 + up * (lift * 0.22), 0xFF0F6747, 0xFF30D88A);
                    }
                    Panel(shoulder, shoulder + up * 0.13, wrist + up * 0.07, wrist, 0xFFC9FF98, 0xFFF9FFD3);
                    Panel(wrist, wrist + up * 0.07, edge, edge, 0xFFDDFF97, 0xAC81FFD8);
                }

                V3 neck = origin - back * 0.57 + up * 0.08;
                V3 breast = origin - up * 0.42;
                Panel(neck, breast, tail, tail, 0xFFACFF92, 0xFF0A794F);
                for (int i = 3; i >= 0; i--)
                {
                    V3 basePoint = neck + back * (0.23 * i);
                    Feather(basePoint, basePoint + back * 0.94 - up * 0.39, up * 0.23, 0xFF08624D, 0xFF8BEE59);
                }
                // A dark swept crest, a luminous brow and a hooked beak in profile.
                V3 front = across * direction;
                V3 crown = neck + up * 0.4;
                V3 brow = neck + front * 0.49 + up * 0.16;
                V3 nape = neck - front * 0.45 + up * 0.19;
                Panel(nape, neck - front * 0.18 - up * 0.26, neck + front * 0.31 - up * 0.19, crown, 0xFF157248, 0xFFE7FF72);
                Panel(nape, crown, brow, neck - up * 0.12, 0xFFBA8C44, 0xFF183629);
                Panel(crown, brow, neck + front * 0.65 - up * 0.16, neck + front * 0.35, 0xFFFCD968, 0xFF98602A);
                Panel(neck + front * 0.35, neck + front * 0.65 - up * 0.16, neck + front * 0.54 - up * 0.31,
                    neck + front * 0.54 - up * 0.31, 0xFFE5AD46, 0xFF703E29);
                Panel(neck - front * 0.3 + up * 0.23, neck + front * 0.07, brow, brow, 0xFF66FF8A, 0xFFFFFFFF);
                Panel(nape, nape - up * 0.08, neck - front * 0.04, crown, 0xFF30613A, 0xFFC39146);
            }

            public void Capsule(double fuse)
            {
                double spin = 8.5 * fuse, tilt = 0.54 * Math.Sin(6 * fuse);
                V3 along = vertical * Math.Cos(spin) + horizontal * Math.Sin(spin);
                V3 axis = along * Math.Cos(tilt) + depth * Math.Sin(tilt);
                V3 radial = depth * Math.Cos(tilt) - along * Math.Sin(tilt);
                V3 across = horizontal * Math.Cos(spin) - vertical * Math.Sin(spin);
                for (int i = -6; i < 6; i++)
                {
                    double a = i * Math.PI / 12, b = (i + 1) * Math.PI / 12;
                    V3 left = across * Math.Sin(a) - radial * Math.Cos(a);
                    V3 right = across * Math.Sin(b) - radial * Math.Cos(b);
                    double light = 0.51 + 0.5 * Math.Cos(a + 0.52);
                    V3 lower = origin - axis * 0.61, upper = origin + axis * 0.61;
                    Panel(lower + left * 0.49, lower + right * 0.49, upper + right * 0.49, upper + left * 0.49,
                        Shade(0xFF06D6FF, light), Shade(0xFFCAFF76, light + 0.27));
                    // Metal ribs on the sides leave the central luminous tube open.
                    if (Math.Abs(i + 0.5) > 3.9)
                        Panel(lower + left * 0.51, lower + right * 0.51, upper + right * 0.51, upper + left * 0.51,
                            Shade(0xFF344054, light), Shade(0xFF132433, light));
                    else
                        Panel(lower + left * 0.49, lower + right * 0.49, origin + right * 0.49, origin + right * 0.49,
                            0x88DAFFED, 0x10CBFFE8);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        V3 cap = origin + axis * (side * 0.6), rim = cap + axis * (side * 0.12);
                        V3 end = rim + axis * (side * 0.28), bevel = end + axis * (side * 0.11);
                        Panel(cap + left * 0.53, cap + right * 0.53, rim + right * 0.62, rim + left * 0.62,
                            0xFF102131, Shade(0xFF8C9FB0, light));
                        bool groove = i % 3 == 0;
                        Panel(rim + left * 0.62, rim + right * 0.62, end + right * 0.62, end + left * 0.62,
                            Shade(0xFF142133, light), Shade(groove ? 0xFF1D3144 : 0xFF637487, light));
                        if (i == -2 || i == -1)
                        {
                            V3 strip = rim + axis * (side * 0.085);
                            Panel(strip + left * 0.62, strip + right * 0.62, strip + right * 0.62 + axis * (side * 0.09),
                                strip + left * 0.62 + axis * (side * 0.09), 0xFF65FFEE, 0xFF09D9FC);
                        }
                        Panel(end + left * 0.62, end + right * 0.62, bevel + right * 0.47, bevel + left * 0.47,
                            Shade(0xFFA8B7C7, light), 0xFF142333);
                    }
                }
                double near = tilt < 0 ? 1 : -1;
                V3 lid = origin + axis * (near * 1.11);
                for (int i = 0; i < 16; i++)
                {
                    double a = i * Math.PI / 8, b = (i + 1) * Math.PI / 8;
                    V3 left = across * Math.Sin(a) - radial * Math.Cos(a);
                    V3 right = across * Math.Sin(b) - radial * Math.Cos(b);
                    Panel(lid, lid, lid + left * 0.47, lid + right * 0.47, 0xFF526378, 0xFF0C1521);
                    Panel(lid + left * 0.21, lid + right * 0.21, lid + right * 0.31, lid + left * 0.31, 0xFF69FFE8, 0xFF16C0C9);
                }
            }
        }
    }
}
