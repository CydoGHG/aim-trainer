// Small vector studies of the task in each drill. Coordinates are relative to the centre of its card.
using System;
using AimTrainer.Core;

namespace AimTrainer.App
{
    internal struct DrillArt
    {
        Ui u;
        float x, y, z;
        uint c, dim, soft, bg;
        const uint light = Theme.Text;

        public static uint Colour(string group)
        {
            switch (group)
            {
                case "Flicking": return 0xFF5FDAB7;
                case "Micro adjusting": return 0xFF91BFFC;
                case "Target switching": return 0xFFC1A5FC;
                case "Tracking": return 0xFF6ACEDB;
                case "Speed": return 0xFFF8BF71;
                case "Click timing": return 0xFFF3919D;
                case "Scoped aim": return 0xFF9ED490;
                case "Reaction": return 0xFFF19B6D;
                case "Tactical": return 0xFFA0B6EF;
                case "Situations": return 0xFFDE9BCF;
                case "Spray and movement": return 0xFF7BD9CD;
                case "Warm-up": return 0xFFF1CB85;
                case "Bookmarks": return Theme.Warn;
                default: return Theme.Accent;
            }
        }

        public static void Draw(Ui u, ScenarioInfo s, float x, float y, float scale, uint tint, uint panel)
        {
            DrillArt art = new DrillArt { u = u, x = x, y = y, z = scale, c = tint, bg = panel,
                dim = Theme.Mix(panel, tint, 0.53f), soft = Theme.Mix(panel, tint, 0.2f) };
            art.Symbol(s.Id);
        }

        void L(float a, float b, float d, float e, uint colour, float width = 2)
        {
            u.Line(x + a * z, y + b * z, x + d * z, y + e * z, width * z, colour);
        }
        void Disc(float a, float b, float r, uint colour) { u.Circle(x + a * z, y + b * z, r * z, colour); }
        void Ring(float a, float b, float r, uint colour, float width = 2) { u.Ring(x + a * z, y + b * z, r * z, width * z, colour); }
        void Bar(float a, float b, float w, float h, uint colour)
        {
            u.Round(x + a * z, y + b * z, w * z, h * z, Math.Min(3, Math.Min(w, h) / 2) * z, colour);
        }
        void Arrow(float a, float b, float d, float e, uint colour)
        {
            double angle = Math.Atan2(e - b, d - a);
            float dx = (float)Math.Cos(angle), dy = (float)Math.Sin(angle);
            L(a, b, d, e, colour);
            L(d - 5 * dx + 5 * dy, e - 5 * dy - 5 * dx, d, e, colour);
            L(d, e, d - 5 * dx - 5 * dy, e - 5 * dy + 5 * dx, colour);
        }
        void Aim(float a, float b, float r)
        {
            Disc(a, b, r + 3, bg);
            Disc(a, b, r, soft);
            Ring(a, b, r, c, 2.2f);
            Disc(a, b, r * 0.42f, light);
        }
        void Cross(float a, float b, float r)
        {
            for (int i = -1; i <= 1; i += 2)
            {
                L(a + i * r, b, a + 0.52f * i * r, b, light);
                L(a, b + i * r, a, b + 0.52f * i * r, light);
            }
            Disc(a, b, 1.5f, c);
        }
        void Head(float a, float b, uint colour, float r = 6)
        {
            Disc(a, b - r, r, colour);
            Bar(a - 1.6f * r, b + 0.45f * r, 3.2f * r, r * 1.55f, colour);
        }
        void Wave(float a, float b, float cycles, float height, float end)
        {
            float ox = a, oy = b;
            for (int i = 1; i <= 28; i++)
            {
                float j = i / 28f, nx = a + (end - a) * j, ny = b - height * (float)Math.Sin(cycles * j * Math.PI);
                L(ox, oy, nx, ny, i < 10 ? soft : dim, 2.8f);
                ox = nx; oy = ny;
            }
            Aim(ox, oy, 7.5f);
        }
        void Burst(float a, float b, float size)
        {
            Disc(a, b, 11 * size, soft);
            Disc(a, b, 7 * size, c);
            Disc(a, b, 4 * size, light);
            for (int i = 0; i < 12; i++)
            {
                float f = (float)Math.Cos(i * Math.PI / 6) * size, g = (float)Math.Sin(i * Math.PI / 6) * size;
                float r = i % 2 == 0 ? 21 : 15;
                L(a + f * 11, b + g * 11, a + f * r, b + g * r, i % 2 == 0 ? c : dim, 2.6f);
            }
        }

        void Symbol(string id)
        {
            switch (id)
            {
                case "wide_flick":
                    Ring(-30, 8, 6, dim); L(-17, 7, 2, 0, dim); Arrow(-8, 0, 15, -8, c); Aim(31, -11, 9); break;
                case "flick_vertical":
                    Ring(-8, 13, 6, dim); Arrow(-8, 1, -8, -16, c); Aim(10, -12, 8); Arrow(10, 4, 10, 18, dim); break;
                case "flick_long":
                    Cross(-30, 12, 9); L(-19, 9, 20, -7, c); L(-7, 10, 12, 2, dim); L(-15, 2, 0, -4, dim); Aim(31, -11, 6); break;
                case "micro":
                    Ring(0, 0, 20, soft, 4); Ring(0, 0, 13, dim); Disc(0, 0, 5, c); Cross(-8, 3, 10); break;
                case "micro_tiny":
                    Ring(0, 0, 19, dim); Ring(0, 0, 9, c); Cross(0, 0, 24); break;
                case "peek":
                    Bar(-25, -18, 19, 38, soft); L(-6, -18, -6, 20, c);
                    Head(6, 1, dim, 7); L(-34, -6, 32, -6, light, 1.3f); Ring(6, -6, 8, c); break;
                case "switch":
                    L(-26, 10, 0, -12, dim); L(0, -12, 26, 10, dim); Aim(-26, 10, 6); Aim(0, -12, 7); Aim(26, 10, 6); break;
                case "switch_wide":
                    Aim(-32, -9, 7); Aim(32, 9, 7); Arrow(-18, -8, 12, 0, dim); Arrow(17, 10, -12, 2, c); break;
                case "switch_move":
                    Arrow(-37, -11, -18, -11, dim); Aim(-4, -11, 7); Arrow(37, 11, 17, 11, dim); Aim(3, 11, 7); break;
                case "track_smooth": Wave(-37, 1, 2.5f, 11, 29); break;
                case "track_react":
                    L(-37, 10, -26, 10, dim); L(-26, 10, -15, -13, dim); L(-15, -13, 2, 14, c); L(2, 14, 14, -5, c);
                    L(14, -5, 31, -5, c); Aim(31, -5, 7); break;
                case "track_strafe":
                    Arrow(-30, -10, 30, -10, dim); Arrow(30, 10, -30, 10, c); Aim(0, 0, 9); break;
                case "track_air":
                    Wave(-36, 11, 0.96f, 26, 31); break;
                case "track_close":
                    L(-34, -8, -7, -8, soft, 3); L(-40, 0, -4, 0, dim, 3); L(-29, 8, -13, 8, c, 3); Aim(15, 0, 16); break;
                case "speed_grid":
                    for (int i = 0; i < 12; i++) Disc(i % 4 * 13 - 19.5f, i / 4 * 13 - 13, 4, i == 6 ? light : i % 3 == 0 ? dim : c);
                    break;
                case "speed_cluster":
                    Disc(-13, -7, 7, dim); Disc(4, -11, 6, c); Disc(16, 0, 5, dim); Disc(-18, 10, 5, c);
                    Aim(-1, 7, 7); break;
                case "speed_single":
                    Burst(0, 0, 1); L(-36, -4, -24, -4, dim); L(-32, 4, -20, 4, dim); break;
                case "timing_cross":
                    Arrow(-34, 15, 32, -14, c); Arrow(-34, -15, 32, 14, dim); Aim(0, 0, 8); break;
                case "timing_strafe":
                    Arrow(-18, 0, -35, 0, c); Arrow(18, 0, 35, 0, c); Ring(0, 0, 12, dim); Cross(0, 0, 16); break;
                case "timing_arc":
                    Wave(-36, 16, 0.78f, 29, 24); L(-14, 16, -2, 5, c); L(-5, 18, 11, 4, dim); break;
                case "scope_flick": case "scope_track": case "scope_quick":
                    Ring(0, 0, 20, c, 2.6f); Ring(0, 0, 16, soft); Cross(0, 0, 19);
                    if (id == "scope_track") { L(-31, 8, 8, -5, dim); Disc(8, -5, 4, c); }
                    else if (id == "scope_quick") { L(-40, -5, -25, -5, c); L(-33, 2, -25, 2, dim); L(-36, 9, -24, 9, dim); }
                    else Disc(8, -8, 3, c);
                    break;
                default: Situation(id); break;
            }
        }
        void Situation(string id)
        {
            switch (id)
            {
                case "react_simple": case "reflex":
                    Ring(0, 3, 16, c, 2.4f); L(-4, -18, 4, -18, light, 3); L(0, -18, 0, -13, light);
                    L(0, 3, 9, -5, light); Disc(0, 3, 2.5f, c);
                    if (id == "reflex") { L(-35, -4, -20, -4, dim); L(-32, 3, -23, 3, c); L(-37, 10, -20, 10, dim); }
                    break;
                case "react_gonogo":
                    Ring(-17, 0, 12, c); L(-23, 0, -18, 5, light); L(-18, 5, -10, -5, light);
                    Ring(17, 0, 12, dim); L(12, -5, 22, 5, dim); L(12, 5, 22, -5, dim); break;
                case "react_choice":
                    for (int i = 0; i < 4; i++) Ring(i % 2 * 24 - 12, i / 2 * 21 - 10.5f, 7, dim);
                    Aim(12, -10.5f, 8); break;
                case "react_peek":
                    Head(6, 3, c, 8); Bar(-25, -19, 27, 38, soft); L(2, -19, 2, 19, dim);
                    L(21, -6, 31, -6, c); L(18, -13, 24, -19, light); break;
                case "range_easy": case "range_medium": case "range_hard":
                    float r = id == "range_easy" ? 9 : id == "range_medium" ? 7 : 5;
                    for (int i = -1; i <= 1; i += 2) Head(i * 27, 4, dim, r * 0.6f);
                    Head(0, 2, c, r); Ring(0, 2 - r, r + 3, light, 1.5f);
                    if (r <= 7) L(-9, -18, 9, -18, dim);
                    if (r < 7) L(-6, -13, 6, -13, c);
                    break;
                case "duel":
                    Head(-21, 0, c, 7); Head(21, 0, light, 7); L(6, -17, -6, 17, dim, 3); break;
                case "angle_hold":
                    Bar(4, -20, 24, 40, soft); L(4, -20, 4, 20, c);
                    Cross(-9, -2, 11); L(-33, 17, -10, 17, dim); break;
                case "site_clear": case "rooms":
                    L(-28, 16, -28, -16, c, 3); L(-28, -16, 0, -16, c, 3); L(0, -16, 0, -3, c, 3);
                    L(28, -16, 28, 16, c, 3); L(28, 16, 0, 16, c, 3); L(0, 16, 0, 9, c, 3);
                    if (id == "rooms") { Arrow(-14, 3, 14, 3, light); Head(18, -9, dim, 3.5f); }
                    else { Aim(-16, -5, 5); Aim(16, 5, 5); }
                    break;
                case "one_tap":
                    Head(0, 3, dim, 8); Ring(0, -5, 11, c); Cross(0, -5, 16); break;
                case "flash": Burst(0, 0, 1); break;
                case "flash_rush":
                    Burst(10, 0, 0.95f); L(-28, -9, -11, -9, dim); L(-36, 0, -15, 0, c); L(-29, 9, -8, 9, dim); break;
                case "clutch":
                    Head(-25, 4, dim); Head(25, 4, dim); Head(0, -4, c, 8); break;
                case "friend_foe":
                    Head(-16, 0, c, 7); Head(16, 0, dim, 7); L(9, -15, 15, -20, light); L(15, -20, 22, -15, light); break;
                case "smoke": case "smoke_tap":
                    Head(17, 2, light, 6);
                    Disc(-4, 2, 20, soft); Ring(-4, 2, 20, dim, 1.8f);
                    Disc(-11, 6, 11, dim); Disc(-1, 0, 13, dim); Disc(5, 9, 8, dim);
                    L(-31, 12, -13, 12, c); L(-17, 5, 4, 5, c); L(-4, 12, 10, 12, c);
                    if (id == "smoke_tap") { Ring(17, -4, 9, c); Cross(17, -4, 13); }
                    break;
                case "turn_around":
                    Ring(0, 0, 17, dim, 2.5f); Disc(0, 0, 5, light);
                    Arrow(0, -17, 26, -17, c); Arrow(0, 17, -26, 17, c); break;
                case "survival":
                    for (int i = -1; i <= 1; i++)
                    {
                        float a = i * 25;
                        uint ink = i == 1 ? dim : c;
                        L(a - 6, -6, a + 1, 4, ink, 10); L(a - 1, 4, a + 6, -6, ink, 10);
                        Disc(a - 6, -6, 5, ink); Disc(a + 6, -6, 5, ink);
                    }
                    break;
                case "memory":
                    L(-29, 10, -8, -11, dim); L(-8, -11, 9, 10, dim); L(9, 10, 30, -11, dim);
                    Disc(-29, 10, 5, dim); Disc(-8, -11, 5, c); Disc(9, 10, 5, light); Aim(30, -11, 6); break;
                case "spray_light": case "spray_heavy": case "spray_quick":
                    int count = id == "spray_quick" ? 8 : 13;
                    float swing = id == "spray_light" ? 12 : id == "spray_heavy" ? 26 : 9;
                    for (int i = 0; i < count; i++)
                    {
                        float f = i / (count - 1f), a = (float)Math.Sin(f * 9) * f * swing;
                        Disc(a, 18 - 34 * f, 2.7f, i < 3 ? light : i < 7 ? c : dim);
                    }
                    break;
                case "counter_strafe":
                    Arrow(-35, 0, -9, 0, c); Arrow(35, 0, 9, 0, c); L(0, -17, 0, 17, light, 3); break;
                case "peek_out":
                    Bar(-26, -18, 14, 36, soft); L(-12, -18, -12, 18, dim);
                    Arrow(-5, -7, 26, -7, c); Arrow(26, 8, -5, 8, light); break;
                case "warm_flick": Ring(-18, 6, 10, dim); Aim(15, -5, 13); break;
                case "warm_track": Wave(-30, 0, 1.5f, 7, 25); break;
                case "warm_micro": Ring(0, 0, 16, soft, 5); Aim(0, 0, 9); break;
                default: Aim(0, 0, 13); break;
            }
        }
    }
}
