using System;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed partial class SettingsScreen
    {
        static readonly string[] sightShapes = { "Cross", "Dot", "Ring", "T" };
        static readonly string[] sightEdges = { "Auto", "Dark", "Light" };
        static readonly string[] sightScopes = { "Same", "Dot", "Fine cross" };
        static readonly string[] sightTests = { "Still", "Moving", "Scoped" };
        static readonly string[] sightScenes = { "Room", "Light", "Target" };
        static readonly string[] presetNames = { "Classic", "Fine", "Dot", "Ring", "T" };
        static readonly string[] presets = {
            "AT1-47CBA8-0-6-2-3-2-100-0-0-0-0-7",
            "AT1-E8EAED-0-4-1-2-1-100-0-1-1-0-7",
            "AT1-4FC3F7-1-4-1-2-1-100-0-0-0-0-7",
            "AT1-FFD54A-2-7-2-3-1-100-2-0-1-0-7",
            "AT1-47CBA8-3-6-2-4-1-100-2-0-2-1-7" };
        int sightTest, sightScene, overwrite = -1;
        double overwriteUntil;
        readonly AppSettings sampleSight = new AppSettings();

        void CrosshairPage(App a, Ui u)
        {
            AppSettings s = a.Settings;
            float x = u.X0 + 14, rx = x + 590;
            u.TextMid("Preview", x, 114, Theme.Lead, Theme.Text, true);
            sightTest = u.Segments(sightTests, sightTest, x + 184, 95, 316, 38);
            uint ink = a.CrosshairArgb;
            for (int i = 0; i < 2; i++)
            {
                float left = x + 254 * i, cx = left + 123, cy = 238;
                bool light = sightScene == 1;
                uint bg = light ? 0xFFDCE2E9 : Theme.RoomWall;
                uint grid = light ? 0x185B6C7D : Theme.RoomGrid;
                u.Round(left, 148, 246, 182, 11, bg);
                u.Clip(left, 148, 246, 182);
                for (int k = -4; k <= 4; k++)
                {
                    float d = (k + 0.5f) * 32;
                    if (Math.Abs(d) < 120) u.Rect(cx + d, 152, 1, 174, grid);
                    if (Math.Abs(d) < 88) u.Rect(left + 4, cy + d, 238, 1, grid);
                }
                if (sightScene == 2)
                {
                    SceneColors c = new SceneColors(a.P.Style);
                    float radius = i == 0 ? 17 : 51;
                    if (c.Outline) u.Circle(cx, cy, radius + 1.8f, c.OutlineColor);
                    u.Circle(cx, cy, radius, c.Color);
                }
                double spread = sightTest == 1 && s.MovementCrosshair ? 2 + s.MovementGap : 0;
                // Keep the entire shape in view at the largest supported sizes.
                double extent = (s.CrosshairType == 0 || s.CrosshairType == 3 ? s.CrosshairGap : 0) + s.CrosshairSize + spread + s.CrosshairOutline;
                float scale = i == 0 ? 1 : Math.Min(3, (float)(79 / Math.Max(1, extent)));
                a.Crosshair(cx, cy, s.CrosshairSize, ink, spread, sightTest == 2, scale);
                string caption = i == 0 ? "Game size" : Num.Short(scale, 1) + "× zoom";
                u.TextMid(caption, left + 14, 167, Theme.Tiny, light ? 0xFF384A5A : Theme.Muted, true);
                u.Unclip();
                u.Outline(left, 148, 246, 182, 11, 1, Theme.Line);
            }
            u.TextMid("Background", x, 362, Theme.Body, Theme.Muted);
            sightScene = u.Segments(sightScenes, sightScene, x + 184, 344, 316, 36);
            u.TextMid("Colour", x, 412, Theme.Body, Theme.Text);
            setDirty |= cross.Draw(u, ref s.CrosshairColor, x + 123, 412);

            u.TextMid("Presets", x, 468, Theme.Body, Theme.Text);
            for (int i = 0; i < presets.Length; i++)
            {
                if (u.Button(presetNames[i], x + 96 + 82 * i, 450, 76, 36, Kind.Normal))
                {
                    s.ReadSight(presets[i]); setDirty = true; overwrite = -1;
                    sightTest = 0; u.Focus(null);
                }
            }

            u.Divider(x, 506, 500);
            u.TextMid("My crosshairs", x, 540, Theme.Lead, Theme.Text, true);
            if (u.Button("Copy code", x + 261, 523, 115, 34, Kind.Normal))
                a.Tell(!a.Headless && a.Win.SetClipboardText(s.SightCode()) ? "Crosshair code copied." : "Could not copy the crosshair code.");
            if (u.Button("Paste code", x + 385, 523, 115, 34, Kind.Normal))
            {
                if (a.Headless || !s.ReadSight(a.Win.GetClipboardText())) a.Tell("Copy a complete Aim Trainer crosshair code beginning with AT1-.");
                else { setDirty = true; overwrite = -1; sightTest = 0; a.Tell("Crosshair applied."); }
            }
            if (u.Time > overwriteUntil) overwrite = -1;
            for (int i = 0; i < 3; i++)
            {
                float at = x + i * 170;
                string code = s.CrosshairSlots[i];
                bool full = sampleSight.ReadSight(code);
                u.Round(at, 573, 160, 101, 10, Theme.Panel);
                if (full) u.Circle(at + 18, 599, 6, Theme.FromHex(sampleSight.CrosshairColor, Theme.Accent));
                else u.Ring(at + 18, 599, 6, 1, Theme.Faint);
                u.TextMid((i + 1) + "    " + (full ? sightShapes[sampleSight.CrosshairType] : "Empty"), at + 35, 599, Theme.Small, full ? Theme.Text : Theme.Muted, true);
                if (u.Button(overwrite == i ? "Replace" : "Save", at + 8, 623, 73, 38, overwrite == i ? Kind.Primary : Kind.Normal))
                {
                    if (full && code != s.SightCode() && overwrite != i) { overwrite = i; overwriteUntil = u.Time + 4; }
                    else { s.CrosshairSlots[i] = s.SightCode(); setDirty = true; overwrite = -1; a.Tell("Saved crosshair " + (i + 1) + "."); }
                }
                if (u.Button("Load", at + 86, 623, 66, 38, Kind.Normal, full))
                { s.ReadSight(code); setDirty = true; overwrite = -1; sightTest = 0; }
            }

            Pick(u, "Shape", sightShapes, ref s.CrosshairType, rx, 114, 344);
            u.Divider(rx, 148, 500);
            bool dot = s.CrosshairType == 1, ring = s.CrosshairType == 2;
            Value(u, dot ? "Diameter" : ring ? "Radius" : "Line length", ref s.CrosshairSize, 1, 24, rx, 180);
            if (!dot) Value(u, "Thickness", ref s.CrosshairWidth, 1, 8, rx, 229);
            if (!dot && !ring) Value(u, "Centre gap", ref s.CrosshairGap, 0, 20, rx, 278);
            if (!dot) Value(u, "Centre dot", ref s.CrosshairDot, 0, 10, rx, ring ? 278 : 327);
            Value(u, "Opacity", ref s.CrosshairOpacity, 10, 100, rx, dot ? 229 : ring ? 327 : 376, "%");
            Value(u, "Outline", ref s.CrosshairOutline, 0, 4, rx, dot ? 278 : ring ? 376 : 425);
            if (s.CrosshairOutline > 0) Pick(u, "Outline colour", sightEdges, ref s.CrosshairRim, rx, dot ? 327 : ring ? 425 : 474);
            float line = dot ? 369 : ring ? 463 : 510;
            u.Divider(rx, line, 500);
            Pick(u, "While scoped", sightScopes, ref s.ScopeSight, rx, line + 40);
            Option(u, "Movement feedback", dot ? "Add an outer ring while moving too fast to shoot." :
                ring ? "Expand the ring when moving too fast to shoot." : "Open the gap when moving too fast to shoot.",
                ref s.MovementCrosshair, rx, line + 78);
            if (s.MovementCrosshair) Value(u, "Extra spread", ref s.MovementGap, 1, 16, rx, line + 150);
            else if (sightTest == 1) u.Text("Turn on movement feedback to preview spread.", rx, line + 141, Theme.Small, Theme.Accent);
        }
    }
}
