using System;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed partial class SettingsScreen
    {
        static readonly string[] railChoices = { "Labels", "Icons", "Hidden" };
        static readonly string[] startup = { "Home", "Drills", "Progress" };
        static readonly string[] cardChoices = { "4 across", "5 across", "Details" };
        static readonly string[] limits = { "60", "90", "120", "144" };
        static readonly int[] frameRates = { 60, 90, 120, 144 };

        void Pick(Ui u, string title, string[] choices, ref int value, float x, float y, float width = 324)
        {
            u.TextMid(title, x, y, Theme.Body, Theme.Text);
            int next = u.Segments(choices, value, x + 500 - width, y - 19, width, 38);
            if (next != value) { value = next; setDirty = true; }
        }

        // Precise single steps for sight geometry, plus a larger drag target for quick changes.
        void Value(Ui u, string title, ref int value, int lo, int hi, float x, float y, string suffix = "")
        {
            u.TextMid(title, x, y, Theme.Body, Theme.Text);
            int n = (int)Math.Round(u.Slider(title, value, lo, hi, x + 167, y - 12, 176));
            if (u.Button("−", x + 365, y - 15, 32, 30, Kind.Normal, n > lo)) n--;
            if (u.Button("+", x + 468, y - 15, 32, 30, Kind.Normal, n < hi)) n++;
            u.TextMid(n.ToString(Num.Inv) + suffix, x + 432, y, Theme.Body, Theme.Text, true, 0.5f);
            if (value != n) { value = n; setDirty = true; }
        }

        void InterfacePage(App a, Ui u)
        {
            float x = u.X0 + 14, rx = x + 590;
            AppSettings s = a.Settings;
            Section(u, "Appearance", x, 101);
            Pick(u, "Theme", Theme.PaletteNames, ref s.Palette, x, 180, 364);
            u.TextMid("Accent", x, 244, Theme.Body, Theme.Text);
            for (int i = 0; i < Theme.Accents.Length; i++)
            {
                float cx = x + 164 + i * 61;
                bool on = i == s.AccentIndex, over = u.Over(cx - 29, 216, 58, 65);
                if (on || over) u.Ring(cx, 239, 19, 2, on ? Theme.Text : Theme.Muted);
                u.Circle(cx, 239, 14, Theme.Accents[i]);
                u.TextMid(Theme.AccentNames[i], cx, 270, Theme.Small, on ? Theme.Text : Theme.Muted, false, 0.5f);
                if (over && u.In.Pressed) { s.AccentIndex = i; setDirty = true; }
            }
            Option(u, "Higher contrast", "Brighten secondary text and panel borders.", ref s.StrongContrast, x, 310);
            Option(u, "Reduce motion", "Skip menu transitions and keep target previews still.", ref s.ReduceMotion, x, 379);
            Section(u, "Menu performance", x, 471);
            int fps = Array.IndexOf(frameRates, s.MenuLimit);
            Pick(u, "Menu frame limit", limits, ref fps, x, 551);
            s.MenuLimit = frameRates[fps];
            u.Text("The frame limit during a drill is in General.", x, 590, Theme.Small, Theme.Muted);

            Section(u, "Navigation", rx, 101);
            Pick(u, "Sidebar", railChoices, ref s.Sidebar, rx, 180);
            Pick(u, "Open on launch", startup, ref s.StartPage, rx, 239);
            Pick(u, "Drill cards", cardChoices, ref s.LibraryLayout, rx, 298);
            Option(u, "Personal bests", "Show your best ranked scores on drill cards and before play.", ref s.HideBestScores, rx, 350, true);
            Option(u, "Shortcut hints", "Show keyboard tips on Home, in the sidebar and in Drills.", ref s.HideShortcuts, rx, 419, true);
            u.Round(rx, 499, 500, 101, 10, Theme.Panel);
            NavIcon.Draw(u, 0, rx + 30, 529, Theme.Accent);
            u.Text("Quick access", rx + 57, 518, Theme.Body, Theme.Text, true);
            u.Text("Ctrl+K opens search even with the sidebar hidden.", rx + 57, 547, Theme.Small, Theme.Muted);
            u.Text("Ctrl+, opens Settings. Ctrl+Tab changes tabs.", rx + 57, 569, Theme.Small, Theme.Muted);
            if (u.Button("Reset interface", rx + 323, 632, 177, Theme.Mid, Kind.Normal))
            {
                s.ResetInterface(); setDirty = true; a.Tell("Interface reset.");
            }
        }

        void PracticePage(App a, Ui u)
        {
            float x = u.X0 + 14, rx = x + 590;
            AppSettings s = a.Settings;
            Section(u, "Countdown", x, 101);
            Value(u, "Before a run", ref s.Countdown, 1, 5, x, 178, " s");
            Value(u, "After a pause", ref s.ResumeCountdown, 1, 5, x, 232, " s");
            Option(u, "Drill hint", "Show a brief reminder during the countdown.", ref s.HideHints, x, 278, true);
            Section(u, "Practice room", x, 364);
            Pick(u, "Room colour", Theme.Rooms, ref s.Arena, x, 442, 355);
            Value(u, "Grid visibility", ref s.GridOpacity, 0, 100, x, 498, "%");
            u.Round(x, 544, 500, 112, 11, Theme.RoomWall);
            u.Clip(x, 544, 500, 112);
            u.Rect(x, 617, 500, 39, Theme.RoomFloor);
            for (int i = -7; i <= 7; i++)
            {
                u.Rect(x + 250 + 36 * i, 544, 1, 73, Theme.RoomGrid);
                u.Line(x + 250 + 36 * i, 617, x + 250 + 60 * i, 657, 1, Theme.RoomGrid);
            }
            for (int i = 0; i < 3; i++) u.Rect(x, 545 + 36 * i, 500, 1, Theme.RoomGrid);
            u.Rect(x, 633, 500, 1, Theme.RoomGrid);
            a.Crosshair(x + 250, 589, s.CrosshairSize, a.CrosshairArgb);
            u.Unclip();
            u.Outline(x, 544, 500, 112, 11, 1, Theme.Line);
            Section(u, "In-game display", rx, 101);
            Option(u, "Timer and rounds", "Keep time or round progress above the crosshair.", ref s.HideClock, rx, 165, true);
            Option(u, "Live score", "Show points or hits as you play.", ref s.HideScore, rx, 231, true);
            Option(u, "Race difference", "Show how far ahead or behind you are when racing.", ref s.HideRace, rx, 297, true);
            Option(u, "Hit marker", "Briefly mark each hit around the crosshair.", ref s.HitMarker, rx, 363);
            Option(u, "Bullet marks", "Keep spray impacts visible. Adjust tracers in Recoil.", ref s.HideMarks, rx, 429, true);
            Option(u, "Frame rate", "Show frames per second in the top right during play.", ref s.ShowFps, rx, 495);
            u.Divider(rx, 577, 500);
            u.Text("These controls leave scoring and replay data unchanged.", rx, 594, Theme.Small, Theme.Muted);
            if (u.Button("Reset practice", rx + 323, 632, 177, Theme.Mid, Kind.Normal))
            {
                s.ResetPractice(); setDirty = true; a.Tell("Practice preferences reset.");
            }
        }
    }
}
