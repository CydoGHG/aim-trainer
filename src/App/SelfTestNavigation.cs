using System;
using AimTrainer.Core;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    public static partial class SelfTest
    {
        static void SearchFor(string term)
        {
            Press(delegate(UiInput i) { i.Find = true; });
            Press(delegate(UiInput i) { i.Typed.Append(term); });
            Enter();
        }

        static bool AtSettings(int page)
        {
            SettingsScreen p = a.Current as SettingsScreen;
            return p != null && p.Tab == page;
        }

        // Send only to the hidden test window. The player's keyboard and other apps are left alone.
        static void DisplayShortcut(bool altEnter)
        {
            long bits = altEnter ? 0x201C0001L : 0x00570001L;
            IntPtr key = new IntPtr(altEnter ? 13 : 0x7A);
            uint down = altEnter ? Native.WM_SYSKEYDOWN : Native.WM_KEYDOWN;
            Native.PostMessageW(a.Win.Handle, down, key, new IntPtr(bits));
            Native.PostMessageW(a.Win.Handle, down, key, new IntPtr(bits | 0x40000000L));
            Native.PostMessageW(a.Win.Handle, altEnter ? Native.WM_SYSKEYUP : Native.WM_KEYUP, key, new IntPtr(bits | 0xC0000000L));
            a.Win.Pump();
            a.ReadInput();
            Check(!a.U.In.Enter && a.U.In.Scan == 0 && a.U.In.Typed.Length == 0,
                (altEnter ? "Alt+Enter" : "F11") + " stays out of menu and binding input");
            Frame(0.01);
        }

        static void DisplayTest()
        {
            a.Home();
            AppSettings keep = a.Settings;
            a.Settings = new AppSettings();
            try
            {
                float x = a.U.X0;
                SearchFor("borderless fullscreen");
                Check(AtSettings(0), "find the display mode by name");
                Click(x + 834, 110);
                Check(!a.Settings.Fullscreen && !a.Data.LoadSettings().Fullscreen, "windowed mode saves immediately");
                Click(x + 1020, 110);
                Check(a.Settings.Fullscreen && a.Data.LoadSettings().Fullscreen, "borderless mode saves immediately");
                Escape();
                PlayScreen p = new PlayScreen(Flows.Spec("wide_flick", 30, "train", null), delegate { a.Home(); }, a.Home);
                a.Go(p);
                DisplayShortcut(true);
                Check(a.Current == p && !p.Aiming && !a.Settings.Fullscreen && !a.Data.LoadSettings().Fullscreen,
                    "held Alt+Enter toggles once without starting a run");
                DisplayShortcut(false);
                Check(a.Current == p && !p.Aiming && a.Settings.Fullscreen && a.Data.LoadSettings().Fullscreen,
                    "held F11 toggles once and keeps the start panel");
                Enter();
                bool running = PlayUntil(delegate { return p.IsRunning && p.Session.Now > 0.1; }, 8);
                Check(running, "plain Enter still starts the drill");
                if (!running) return;
                RunSession session = p.Session;
                DisplayShortcut(true);
                Check(a.Current == p && p.IsRunning && session == p.Session && !a.Settings.Fullscreen,
                    "switch display mode during a run without replacing the session");
                Native.PostMessageW(a.Win.Handle, Native.WM_KILLFOCUS, IntPtr.Zero, IntPtr.Zero);
                Native.PostMessageW(a.Win.Handle, Native.WM_ACTIVATEAPP, new IntPtr(1), IntPtr.Zero);
                a.Win.Pump();
                Frame(0.01);
                Check(p.IsPaused && !a.Settings.Fullscreen, "switching away and back within a frame pauses the run");
                double at = session.Now;
                DisplayShortcut(true);
                Check(p.IsPaused && a.Settings.Fullscreen && session.Now == at, "Alt+Enter leaves the pause panel paused");
                Press(delegate(UiInput i) { i.Destination = 10; });
                Click(x + 724, 48);
                Check(AtSettings(4) && !a.Settings.Fullscreen, "choose windowed from paused settings");
                Click(x + 877, 48);
                Check(AtSettings(4) && a.Settings.Fullscreen, "choose borderless from paused settings");
                Escape();
                Check(a.Current == p && p.IsPaused && p.Session == session && session.Now == at,
                    "changing display modes in settings preserves paused run time");
                Click(a.U.W / 2 + 68, a.U.H / 2 + 84);
            }
            finally
            {
                a.Win.Pump();
                a.Home(); a.Settings = keep; a.SaveSettings(); a.Notice = null; Settle();
            }
        }

        static void NavigationTest()
        {
            a.Home();
            AppSettings keep = a.Settings;
            a.Settings = new AppSettings();
            try
            {
                float x = a.U.X0, left = x + 14;
                Click(x + 420, 48);
                Check(a.Finding, "Home opens search");
                Press(delegate(UiInput i) { i.Typed.Append("nonsense"); });
                Enter();
                Check(a.Finding, "Enter with no matches leaves search open");
                Press(delegate(UiInput i) { i.SelectAll = true; });
                Press(delegate(UiInput i) { i.Typed.Append("footsteps"); });
                Enter();
                Check(AtSettings(1) && !a.Finding, "select all and search by audio control");
                Escape();
                Click(x - 43, 176);
                LibraryScreen library = a.Current as LibraryScreen;
                Check(library != null, "sidebar opens the library");
                Press(delegate(UiInput i) { i.Search = true; });
                Press(delegate(UiInput i) { i.Typed.Append("smoke"); });
                Press(delegate(UiInput i) { i.Right = true; });
                Press(delegate(UiInput i) { i.Bookmark = true; });
                Check(a.Settings.Bookmarks.Contains("smoke_tap"), "Ctrl+D bookmarks the selected search result");
                SearchFor("gap");
                Check(AtSettings(4), "find a setting by its keyword");
                Click(left + 447, 411);
                Press(delegate(UiInput i) { i.SelectAll = true; i.Typed.Append("ab4ea0"); });
                Check(a.Settings.CrosshairColor == "#AB4EA0", "read a custom colour with or without the hash");
                Press(delegate(UiInput i) { i.SelectAll = true; i.Typed.Append("FFFFZ"); });
                Check(a.Settings.CrosshairColor == "#AB4EA0", "incomplete colour leaves the previous sight intact");
                Click(left + 96 + 82 * 3 + 30, 468);
                Check(a.Settings.CrosshairType == 2, "apply the ring preset");
                string ring = a.Settings.SightCode();
                Click(left + 40, 642);
                Click(left + 130, 468);
                Check(a.Settings.CrosshairType == 0 && a.Settings.CrosshairSlots[0] == ring, "save and change a crosshair");
                Click(left + 40, 642);
                Check(a.Settings.CrosshairSlots[0] == ring, "replacing a saved crosshair needs a second click");
                Click(left + 120, 642);
                Check(a.Settings.SightCode() == ring, "restore a full saved crosshair");
                Press(delegate(UiInput i) { i.NextTab = true; });
                Check(AtSettings(5), "Ctrl+Tab changes settings page");
                Click(left + 280, 180);
                Click(left + 286, 239);
                Frame(0.01);
                Check(a.Settings.Palette == 1 && Theme.Accent == Theme.Accents[2], "live menu theme and accent");
                Press(delegate(UiInput i) { i.PreviousTab = true; });
                Check(AtSettings(4), "Ctrl+Shift+Tab goes back");
                Escape();
                Check(a.Current == library && a.Data.LoadSettings().CrosshairSlots[0] == ring, "save changes and return to the same filtered library");
                Enter();
                PlayScreen p = a.Current as PlayScreen;
                Check(p != null && p.Spec.ScenarioId == "smoke_tap", "the selected card survives navigation");
                if (p == null) return;
                Click(a.U.W - 100, 44);
                Check(AtSettings(4), "open the sight from the start panel");
                Press(delegate(UiInput i) { i.PreviousTab = true; });
                Check(AtSettings(6), "start panel only offers in-drill settings");
                Click(left + 381, 178); Click(left + 381, 178);
                Click(left + 381, 232);
                Click(left + 1068, 382); Click(left + 1068, 514);
                Check(a.Settings.Countdown == 1 && a.Settings.ResumeCountdown == 1 && a.Settings.HitMarker && a.Settings.ShowFps, "countdowns and HUD can be set before play");
                Escape();
                Check(a.Current == p && !p.IsRunning, "return to the same start panel");
                Enter();
                Frame(0.55);
                Check(!p.IsRunning, "the shorter timer still waits");
                Frame(0.51);
                Check(p.IsRunning, "one second starts a run");
                Press(delegate(UiInput i) { i.Find = true; i.Destination = 2; });
                Check(p.IsRunning && a.Current == p && !a.Finding, "navigation shortcuts stay out of gameplay");
                sim.NewRun();
                for (int i = 0; i < 145; i++) Frame(0.008);
                Escape();
                RunSession run = p.Session;
                double stamp = run.Now;
                Click(a.U.W / 2 - 68, a.U.H / 2 + 84);
                Check(AtSettings(4), "pause opens sight controls");
                Click(left + 130, 468);
                Escape();
                Check(a.Current == p && p.IsPaused && p.Session == run && run.Now == stamp && a.Settings.CrosshairType == 0,
                    "editing a crosshair while paused keeps the recording and playhead");
                Enter();
                Frame(1.05);
                Check(p.IsRunning && p.Session == run, "short resume countdown continues the recording");
                Escape();
                Click(a.U.W / 2 + 68, a.U.H / 2 + 84);
                Check(a.Current == library, "quit returns to the library");
                Escape();
                Check(a.Current == library, "Escape clears the filter first");
                Escape();
                Check(a.Current is HomeScreen, "Escape again goes back home");

                a.Settings.Sidebar = 2;
                a.Settings.StartPage = 2;
                a.Start(); Settle();
                ProgressScreen progress = a.Current as ProgressScreen;
                Check(progress != null, "custom start page opens progress");
                if (progress == null) return;
                Press(delegate(UiInput i) { i.Search = true; });
                Click(x + 906, 75);
                Enter();
                Check(!progress.Picker.Open && progress.Picker.Id == "smoke_tap" && a.Current == progress, "switch to a bookmarked drill without launching it");
                Press(delegate(UiInput i) { i.Search = true; });
                Press(delegate(UiInput i) { i.Typed.Append("Flash rush"); });
                Enter();
                Check(progress.Picker.Id == "flash_rush", "search the progress selector by drill name");
                Press(delegate(UiInput i) { i.Destination = 10; });
                Check(AtSettings(0), "settings shortcut works with the sidebar hidden");
                Click(x + 798, 450);
                Escape();
                Check(AtSettings(0) && !((SettingsScreen)a.Current).Capturing, "Escape cancels rebinding before leaving settings");
                Escape();
                Check(a.Current == progress && progress.Picker.Id == "flash_rush", "progress selection survives visiting settings");
                SearchFor("Smoke one tap");
                Check(a.Current is PlayScreen && ((PlayScreen)a.Current).Spec.ScenarioId == "smoke_tap", "find starts a drill with the sidebar hidden");
                Escape();
                Check(a.Current == progress, "leaving a search result returns to its source");
                if (a.P.OwnDrills.Count > 0)
                {
                    SearchFor(a.P.OwnDrills[0].Name);
                    Check(a.Current is PlayScreen && ((PlayScreen)a.Current).Spec.ScenarioId == a.P.OwnDrills[0].Id, "search includes the player's own drills");
                    Escape();
                    Click(a.U.W / 2 + 68, a.U.H / 2 + 84);
                    Check(a.Current == progress, "quitting a custom drill restores the previous page");
                }
                a.Settings.StartPage = 1;
                a.Start();
                Check(a.Current is LibraryScreen, "custom start page opens the library");
                Frame(0.01);
                Press(delegate(UiInput i) { i.MouseX = x + Ui.ContentW - 3; i.MouseY = 659; i.Pressed = i.Down = true; });
                Press(delegate(UiInput i) { i.Down = false; i.Released = true; });
                Click(x + 330, 596);
                Check(a.Current is PlayScreen && ((PlayScreen)a.Current).Session.Run.Info.IsWarmup, "scroll track reaches the last row of the card grid");
            }
            finally
            {
                a.Home(); a.Settings = keep; a.SaveSettings(); a.Notice = null; Settle();
            }
        }
    }
}
