using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectPersonal(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "personal settings: crosshair codes are atomic and culture independent", SightCodes);
        Add(l, "personal settings: older profiles, bounds and crosshair slots", ReadAppearance);
        Add(l, "personal settings: independent defaults and round trip", SaveAppearance);
    }

    static void SightCodes()
    {
        AppSettings s = new AppSettings();
        string original = s.SightCode();
        True(original == "AT1-47CBA8-0-6-2-3-2-100-0-0-0-0-7", "default sight");
        string max = "AT1-AABBFF-3-24-8-20-4-100-10-2-2-1-16";
        True(s.ReadSight(max, false) && s.SightCode() == original, "validation leaves settings unchanged");
        True(s.ReadSight(" " + max.Replace("AABBFF", "aabbff") + "\n") && s.SightCode() == max, "largest sight");
        foreach (string value in new string[] { null, "", "AT1", "AT1--1", max + "-0", max.Substring(4), max.Replace("AT1","AT2"),
            max.Replace("FF", "GZ"), max.Replace("-24-", "-25-"), max.Replace("-100-", "-9-"),
            max.Replace("-24-", "-+6-"), max.Substring(0, max.Length - 2) + "0", new string('a', 91) })
            True(!s.ReadSight(value) && s.SightCode() == max, "invalid code changed a control {0}", value);
        string min = "AT1-000000-0-1-1-0-0-10-0-0-0-0-1";
        True(s.ReadSight(min) && s.SightCode() == min, "smallest sight");
    }

    static void ReadAppearance()
    {
        string dir = Folder("appearance-old");
        try
        {
            Store store = new Store(dir);
            string file = Path.Combine(dir, "settings.json");
            File.WriteAllText(file, "{\"Version\":1,\"Settings\":{\"Fullscreen\":false}}");
            True(!store.LoadSettings().Fullscreen, "keep a windowed install windowed");
            File.WriteAllText(file, "{\"Version\":1,\"Settings\":{\"Fullscreen\":true}}");
            True(store.LoadSettings().Fullscreen, "keep a fullscreen install borderless");
            File.WriteAllText(file, "{\"Version\":1,\"Settings\":{\"CrosshairSize\":12,\"CrosshairColor\":\"#33AA77\",\"MovementCrosshair\":true}}");
            AppSettings s = store.LoadSettings();
            True(s.Fullscreen, "default to borderless fullscreen when display mode is missing");
            True(s.SightCode() == "AT1-33AA77-0-12-2-3-2-100-0-0-0-1-7", "legacy sight {0}", s.SightCode());
            True(s.Countdown == 3 && s.ResumeCountdown == 2 && s.MenuLimit == 144 && s.LibraryLayout == 0 && s.GridOpacity == 100, "legacy defaults");
            string code = s.SightCode();
            s.CrosshairSlots = new string[] { "nonsense", code };
            s.Palette = s.Sidebar = s.CrosshairType = s.Arena = s.StartPage = s.ScopeSight = 123456;
            s.Countdown = s.GridOpacity = s.MovementGap = s.CrosshairOpacity = -91;
            s.ResumeCountdown = 10; s.MenuLimit = 45; s.AccentIndex = -1;
            store.SaveSettings(s);
            s = store.LoadSettings();
            True(s.Palette == 0 && s.Sidebar == 0 && s.AccentIndex == 0 && s.CrosshairType == 0 && s.ScopeSight == 0 && s.Arena == 0 && s.StartPage == 0, "safe indices");
            True(s.Countdown == 1 && s.ResumeCountdown == 5 && s.GridOpacity == 0 && s.MovementGap == 1 && s.CrosshairOpacity == 10 && s.MenuLimit == 144, "safe minima and maxima");
            True(s.CrosshairSlots.Length == 3 && s.CrosshairSlots[0] == null && s.CrosshairSlots[1] == code && s.CrosshairSlots[2] == null, "repair each slot independently");
            s.CrosshairSlots = null;
            store.SaveSettings(s);
            True(store.LoadSettings().CrosshairSlots.Length == 3, "missing slots");
        }
        finally { Directory.Delete(dir, true); }
    }

    static void SaveAppearance()
    {
        string dir = Folder("appearance");
        try
        {
            Store store = new Store(dir);
            AppSettings s = new AppSettings { Palette = 2, AccentIndex = 5, Sidebar = 2, LibraryLayout = 1, StrongContrast = true,
                ReduceMotion = true, HideBestScores = true, HideShortcuts = true, MenuLimit = 90, StartPage = 2, Arena = 3, GridOpacity = 37,
                Countdown = 1, ResumeCountdown = 5, HitMarker = true, ShowFps = true, HideClock = true, HideScore = true, HideHints = true, HideMarks = true, HideRace = true };
            s.Bookmarks.Add("smoke_tap");
            s.TracerMode = 1; s.TracerOrigin = 2; s.TracerLife = 187; s.TracerStrength = 64;
            s.ImpactScale = 123; s.SprayPanel = 1; s.HideImpactPulse = s.HideSprayTrail = true;
            s.CrosshairSlots[0] = s.SightCode();
            True(s.ReadSight("AT1-113355-2-14-3-4-1-72-1-0-1-1-6"), "read sight");
            s.CrosshairSlots[2] = s.SightCode();
            store.SaveSettings(s);
            AppSettings t = store.LoadSettings();
            True(t.Palette == 2 && t.AccentIndex == 5 && t.Sidebar == 2 && t.LibraryLayout == 1 && t.StrongContrast && t.ReduceMotion && t.HideBestScores && t.HideShortcuts && t.MenuLimit == 90 && t.StartPage == 2, "interface round trip");
            True(t.Arena == 3 && t.GridOpacity == 37 && t.Countdown == 1 && t.ResumeCountdown == 5 && t.HitMarker && t.ShowFps && t.HideClock && t.HideScore && t.HideHints && t.HideMarks && t.HideRace, "practice round trip");
            True(t.SightCode() == s.SightCode() && t.CrosshairSlots[0] == s.CrosshairSlots[0] && t.CrosshairSlots[2] == t.SightCode(), "crosshair round trip");
            True(t.TracerMode == 1 && t.TracerOrigin == 2 && t.TracerLife == 187 && t.TracerStrength == 64 &&
                t.ImpactScale == 123 && t.SprayPanel == 1 && t.HideSprayTrail && t.HideImpactPulse, "recoil display round trip");
            t.TracerMode = 7; t.TracerOrigin = -1; t.SprayPanel = 3; t.TracerLife = 0; t.TracerStrength = 999; t.ImpactScale = -1;
            store.SaveSettings(t); t = store.LoadSettings();
            True(t.TracerMode == 0 && t.TracerOrigin == 0 && t.SprayPanel == 0 && t.TracerLife == 60 &&
                t.TracerStrength == 100 && t.ImpactScale == 60, "repair out-of-range recoil controls");
            t.ResetRecoil();
            True(t.TracerLife == 140 && t.TracerStrength == 85 && t.ImpactScale == 100 && !t.HideImpactPulse &&
                !t.HideSprayTrail && !t.HideMarks && t.HideClock && t.SightCode() == s.SightCode(), "reset only recoil");
            t.ResetPractice();
            True(t.Arena == 0 && t.GridOpacity == 100 && t.Countdown == 3 && t.ResumeCountdown == 2 && !t.HitMarker && !t.HideRace && t.Palette == 2 && t.LibraryLayout == 1, "reset only practice");
            t.ResetInterface();
            True(t.LibraryLayout == 0 && t.Sidebar == 0 && t.Palette == 0 && t.AccentIndex == 0 && t.Bookmarks.Contains("smoke_tap") && t.SightCode() == s.SightCode(), "interface reset keeps bookmarks and sights");
        }
        finally { Directory.Delete(dir, true); }
    }
}
