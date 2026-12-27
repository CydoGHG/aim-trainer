// Spray feedback is read-only. Every beam ends on a fired bullet in world space.
// The live renderer and settings preview share the same drawing code.
using System;
using AimTrainer.Core;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    internal sealed class RecoilFeedback
    {
        public const uint On = 0xFF52F5CF, Off = 0xFFFFB34F;
        const uint Dark = 0xFF061014, White = 0xFFF4FAFF;
        public const float PanelW = 218, PanelH = 242;
        readonly char[] digits = new char[12];

        public void Draw(App a, Ui u, RunSession run)
        {
            AppSettings s = a.Settings;
            float x = u.W * 0.5f + (1 - s.TracerOrigin) * u.H * 0.22f;
            DrawShots(u, s, run.Marks, run.MarkCount, run.Now, x, u.H, a.D3, 0, 0, 0);
            if (s.SprayPanel != 2)
                Map(u, s, run.Marks, run.MarkCount, run.Run.Info.Magazine, run.Targets[0],
                    s.SprayPanel == 0 ? u.W - PanelW - 24 : 24, u.H - PanelH - 24);
        }

        // Without a camera the editor supplies a fixed target centre and a scale in pixels per degree.
        public void DrawShots(Ui u, AppSettings s, BulletMark[] marks, int count, double now,
            float muzzleX, float muzzleY, Draw3D camera, float cx, float cy, float scale)
        {
            if (s.HideMarks && s.HideImpactPulse && s.HideSprayTrail && s.TracerMode == 2) return;
            float lastX = 0, lastY = 0;
            bool previous = false;
            for (int i = 0; i < count; i++)
            {
                BulletMark m = marks[i];
                float age = (float)Math.Max(0, now - m.T);
                float x, y;
                if (camera == null)
                {
                    x = cx + m.Yaw * scale;
                    y = cy - m.Pitch * scale;
                }
                else
                {
                    if (!camera.TryProject(m.Yaw, m.Pitch, out x, out y)) { previous = false; continue; }
                    x /= u.S; y /= u.S;
                }
                bool newest = i == count - 1;
                uint color = m.Hit ? On : Off;
                float life = age * 1000 / s.TracerLife;
                if (s.TracerMode != 2 && life < 1)
                    Beam(u, s, muzzleX, muzzleY, x, y, life, color, newest);
                if (previous && !s.HideSprayTrail && age < 0.48f && count - i <= 5)
                    Link(u, lastX, lastY, x, y, color, (1 - age / 0.48f) * 0.82f);
                lastX = x; lastY = y; previous = true;
                float size = s.ImpactScale * 0.01f;
                if (!s.HideMarks)
                {
                    float fade = Math.Max(0, 1 - age / 0.75f);
                    Point(u, x, y, size * (newest ? 3.4f : 1.65f + fade * 0.8f), m.Hit,
                        newest ? 1 : 0.44f + 0.48f * fade);
                }
                if (newest && !s.HideImpactPulse && age < 0.22f)
                {
                    float t = age / 0.22f;
                    float r = (8 + (s.ReduceMotion ? 0 : 6 * t)) * size;
                    float alpha = Math.Min(1, (1 - t) * 1.65f);
                    u.Ring(x, y, r + 1.1f, 3.5f, Theme.Alpha(Dark, alpha * 0.9f));
                    u.Ring(x, y, r, 1.6f, Theme.Alpha(color, alpha));
                    u.Circle(x, y, 1.45f * size, Theme.Alpha(White, alpha));
                }
            }
        }

        // Taper both the width and the light towards the muzzle. Let the tail catch
        // up with the impact over time. Old beams yield to the next shot at high RPM.
        static void Beam(Ui u, AppSettings s, float mx, float my, float x, float y, float t, uint color, bool newest)
        {
            float dx = mx - x, dy = my - y;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            if (length < 12) return;
            float reach = (s.TracerMode == 1 ? 0.36f : 0.98f) * (s.ReduceMotion ? 1 : 1 - t * t);
            float light = s.TracerStrength * 0.01f * (1 - t * t) * (newest ? 1 : 0.25f);
            float stop = Math.Min(0.5f, 5 / length);
            if (reach <= stop) return;
            float x0 = x + dx * stop, y0 = y + dy * stop;
            float x1 = x + dx * reach, y1 = y + dy * reach;
            u.D.Streak(x0, y0, x1, y1, 10, Theme.Alpha(color, light * 0.16f));
            u.D.Streak(x0, y0, x1, y1, 4.8f, Theme.Alpha(color, light * 0.58f));
            u.D.Streak(x0, y0, x1, y1, 2.1f, Theme.Alpha(White, light));
        }

        public static void Link(Ui u, float ax, float ay, float bx, float by, uint color, float alpha)
        {
            u.Line(ax, ay, bx, by, 3.4f, Theme.Alpha(Dark, alpha));
            u.Line(ax, ay, bx, by, 1.5f, Theme.Alpha(color, alpha));
        }

        static void Diamond(Ui u, float x, float y, float r, float w, uint c)
        {
            u.Line(x, y - r, x + r, y, w, c);
            u.Line(x + r, y, x, y + r, w, c);
            u.Line(x, y + r, x - r, y, w, c);
            u.Line(x - r, y, x, y - r, w, c);
        }

        // A filled disc versus an open diamond also distinguishes outcomes in greyscale.
        public static void Point(Ui u, float x, float y, float r, bool hit, float alpha)
        {
            uint dark = Theme.Alpha(Dark, alpha);
            if (hit)
            {
                u.Circle(x, y, r + 1.2f, dark);
                u.Circle(x, y, r, Theme.Alpha(On, alpha));
            }
            else
            {
                u.Circle(x, y, r + 1.6f, dark);
                Diamond(u, x, y, r, Math.Min(2, r * 0.7f), Theme.Alpha(Off, alpha));
            }
        }

        int Append(int n, int at)
        {
            if (n >= 10) digits[at++] = (char)('0' + n / 10);
            digits[at++] = (char)('0' + n % 10);
            return at;
        }

        // Target-relative, so pulling the mouse cannot move this guide. Grow the
        // range in steps only when a shot would leave the panel, once per magazine.
        public void Map(Ui u, AppSettings s, BulletMark[] marks, int count, int magazine, LiveTarget target, float x, float y)
        {
            if (count < 1 || magazine < 1) return;
            float cos = (float)Geo.Cos(target.Pitch);
            float extent = Math.Max(3.2f, target.RadiusDeg * 2.2f);
            int hits = 0;
            for (int i = 0; i < count; i++)
            {
                if (marks[i].Hit) hits++;
                float reach = Math.Max(Math.Abs((marks[i].Yaw - target.Yaw) * cos), Math.Abs(marks[i].Pitch - target.Pitch));
                while (reach > extent) extent *= 2;
            }

            u.Border(x, y, PanelW, PanelH, 13, 0x66556D7C, 0xE70A1117);
            u.TextMid("Impacts", x + 15, y + 20, Theme.Body, White, true);
            int at = Append(count, 0);
            digits[at++] = ' '; digits[at++] = '/'; digits[at++] = ' ';
            u.D.Text(digits, Append(magazine, at), x + PanelW - 15, y + 9, Theme.Body, 0xFFCAD7E1, TextAlign.Right, FontWeight.Semibold);

            float cx = x + PanelW / 2, cy = y + 112, scale = 66 / extent;
            float r = target.RadiusDeg * scale;
            u.Round(x + 10, y + 36, PanelW - 20, 152, 8, 0xA219252E);
            for (int i = -2; i <= 2; i++)
            {
                uint c = i == 0 ? 0x40B9CFDDu : 0x18B9CFDDu;
                u.Line(cx + i * 32, cy - 69, cx + i * 32, cy + 69, 1, c);
                u.Line(cx - 92, cy + i * 32, cx + 92, cy + i * 32, 1, c);
            }
            if (target.Shape == TargetShape.Ball)
            {
                u.Circle(cx, cy, r, 0x1838DBBD);
                u.Ring(cx, cy, r, 1.4f, 0xAA8CDED3);
            }
            else u.Border(cx - r, cy - r, 2 * r, 2 * r, 1, 0xAA8CDED3, 0x1838DBBD);

            float lastX = 0, lastY = 0;
            for (int i = 0; i < count; i++)
            {
                BulletMark m = marks[i];
                float px = cx + (m.Yaw - target.Yaw) * cos * scale, py = cy - (m.Pitch - target.Pitch) * scale;
                if (i > 0 && !s.HideSprayTrail && count - i <= 6)
                    Link(u, lastX, lastY, px, py, White, 0.9f - 0.12f * (count - i));
                bool current = i == count - 1;
                Point(u, px, py, current ? 4.2f : 3.1f, m.Hit, current ? 1 : 0.76f);
                if (current) u.Ring(px, py, 8, 1.7f, White);
                lastX = px; lastY = py;
            }
            float step = (PanelW - 26) / magazine;
            for (int i = 0; i < magazine; i++)
                u.Round(x + 13 + i * step, y + 198, step - 1.6f, 5, 1, i < count ? marks[i].Hit ? On : Off : 0xFF32434D);
            Legend(u, x + 18, y + 222, true, hits, s.HideScore);
            Legend(u, x + 118, y + 222, false, count - hits, s.HideScore);
        }

        void Legend(Ui u, float x, float y, bool hit, int count, bool hide)
        {
            Point(u, x, y, 4, hit, 1);
            u.TextMid(hit ? "Hit" : "Miss", x + 11, y, Theme.Small, White);
            if (!hide)
                u.D.Text(digits, Append(count, 0), x + 80, y - 10, Theme.Body, hit ? On : Off, TextAlign.Right, FontWeight.Semibold);
        }
    }
}
