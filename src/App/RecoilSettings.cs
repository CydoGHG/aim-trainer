using System;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed partial class SettingsScreen
    {
        static readonly string[] beams = { "Full", "Short", "Off" };
        static readonly string[] origins = { "Right", "Centre", "Left" };
        static readonly string[] mapSides = { "Right", "Left", "Off" };
        static readonly string[] samplePatterns = { "Light rifle", "Heavy rifle", "Pistol" };
        readonly RecoilFeedback sprayPreview = new RecoilFeedback();
        readonly BulletMark[] demoShots = new BulletMark[40];
        int samplePattern = 1;
        double sampleStart = double.NaN, sampleHold = -1;

        void RecoilPage(App a, Ui u)
        {
            AppSettings s = a.Settings;
            float x = u.X0 + 14, rx = x + 590;
            Section(u, "Tracers", rx, 101);
            Pick(u, "Length", beams, ref s.TracerMode, rx, 170);
            Pick(u, "Fire from", origins, ref s.TracerOrigin, rx, 218);
            Value(u, "Brightness", ref s.TracerStrength, 10, 100, rx, 266, "%");
            Value(u, "Lifetime", ref s.TracerLife, 60, 240, rx, 310, " ms");
            Section(u, "Shot feedback", rx, 350);
            Pick(u, "Impact map", mapSides, ref s.SprayPanel, rx, 421);
            Value(u, "Mark size", ref s.ImpactScale, 60, 200, rx, 468, "%");
            Option(u, "Impact ring", "Highlight the newest shot as it lands.", ref s.HideImpactPulse, rx, 504, true);
            Option(u, "Bullet marks", "Keep older hits and misses on the wall until the next spray.", ref s.HideMarks, rx, 563, true);
            Option(u, "Shot trail", "Connect recent impacts in the room and on the map.", ref s.HideSprayTrail, rx, 622, true);

            u.TextMid("Spray preview", x, 114, Theme.Lead, Theme.Text, true);
            int next = u.Segments(samplePatterns, samplePattern, x + 152, 95, 348, 38);
            if (next != samplePattern) { samplePattern = next; sampleStart = double.NaN; sampleHold = -1; }
            Pattern p = samplePattern == 0 ? Pattern.Light : samplePattern == 1 ? Pattern.Heavy : Pattern.Quick;
            double gap = p.Gap * 1.65, duration = gap * p.Length + 0.6;
            // Start on a mid-spray example so even a still preview shows the trajectory.
            if (double.IsNaN(sampleStart)) sampleStart = u.Time - 13 * gap - 0.015;
            double elapsed = s.ReduceMotion ? 13 * gap + 0.015 : sampleHold >= 0 ? sampleHold : (u.Time - sampleStart) % duration;
            if (u.Button(sampleHold >= 0 ? "Resume" : "Pause", x, 492, 115, Theme.Mid, Kind.Normal, !s.ReduceMotion))
            {
                if (sampleHold >= 0) { sampleStart = u.Time - sampleHold; sampleHold = -1; }
                else sampleHold = elapsed;
            }
            if (u.Button("Restart", x + 125, 492, 115, Theme.Mid, Kind.Normal, !s.ReduceMotion))
            { sampleStart = u.Time; elapsed = 0; sampleHold = -1; }
            if (u.Button("Reset recoil", x + 350, 492, 150, Theme.Mid, Kind.Normal))
            { s.ResetRecoil(); setDirty = true; a.Tell("Recoil display reset."); }

            int count = Math.Min(p.Length, 1 + (int)(elapsed / gap));
            LiveTarget target = new LiveTarget { RadiusDeg = 1.3f, Shape = TargetShape.Ball };
            for (int i = 0; i < count; i++)
            {
                // Approximate a learner pulling down with a slight delay and a sideways wobble.
                float aimX = -p.X[i] * 0.4f + 0.32f * (float)Math.Sin(i * 0.7);
                float aimY = -p.Y[i] * 0.83f + 0.45f * (float)Math.Sin(i * 0.55);
                demoShots[i].T = i * gap;
                p.Land(i, aimX, aimY, out demoShots[i].Yaw, out demoShots[i].Pitch);
                demoShots[i].Hit = Hit.Contains(target.Shape, 0, 0, target.RadiusDeg, demoShots[i].Yaw, demoShots[i].Pitch);
            }

            const float scale = 17;
            float cx = x + 250 + (s.SprayPanel == 0 ? -115 : s.SprayPanel == 1 ? 115 : 0), cy = 270;
            u.Round(x, 148, 500, 324, 12, Theme.RoomWall);
            u.Clip(x, 148, 500, 324);
            for (int i = 1; i < 10; i++) u.Rect(x + i * 50, 148, 1, 324, Theme.RoomGrid);
            for (int j = 1; j < 7; j++) u.Rect(x, 148 + j * 50, 500, 1, Theme.RoomGrid);
            SceneColors c = new SceneColors(a.P.Style);
            if (c.Outline) u.Circle(cx, cy, target.RadiusDeg * scale + 1.8f, c.OutlineColor);
            u.Circle(cx, cy, target.RadiusDeg * scale, c.Color);
            sprayPreview.DrawShots(u, s, demoShots, count, elapsed, cx + (1 - s.TracerOrigin) * 92, 472, null, cx, cy, scale);
            BulletMark last = demoShots[count - 1];
            a.Crosshair(cx + (last.Yaw - p.X[count - 1]) * scale, cy - (last.Pitch - p.Y[count - 1]) * scale,
                s.CrosshairSize, a.CrosshairArgb);
            if (s.SprayPanel != 2)
                sprayPreview.Map(u, s, demoShots, count, p.Length, target, x + (s.SprayPanel == 0 ? 266 : 16), 189);
            u.Unclip();
            u.Outline(x, 148, 500, 324, 12, 1, Theme.Line);
            RecoilFeedback.Point(u, x + 6, 572, 4, true, 1);
            u.TextMid("Hit", x + 21, 572, Theme.Body, Theme.Text);
            RecoilFeedback.Point(u, x + 97, 572, 4, false, 1);
            u.TextMid("Miss", x + 112, 572, Theme.Body, Theme.Text);
            u.Ring(x + 196, 572, 7, 1.7f, Theme.Text);
            u.TextMid("Latest impact", x + 212, 572, Theme.Body, Theme.Text);
            u.Para("The map stays centred on the target. Read the strip from left to right to see when your spray drifted. These settings apply to all three spray drills.",
                x, 602, 500, Theme.Body, Theme.Muted);
        }
    }
}
