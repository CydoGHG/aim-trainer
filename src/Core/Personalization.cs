// Presentation and practice preferences are local. They do not enter a recording or its score.
using System;
using System.Globalization;

namespace AimTrainer.Core
{
    public partial class AppSettings
    {
        public int Palette, AccentIndex, Sidebar, StartPage, Arena;
        public bool StrongContrast, ReduceMotion, HideBestScores, HideShortcuts;
        public int MenuLimit = 144, GridOpacity = 100;
        public int Countdown = 3, ResumeCountdown = 2;
        public bool HideClock, HideScore, HideHints, HitMarker, ShowFps, HideMarks;
        public int TracerMode, TracerOrigin, TracerLife = 140, TracerStrength = 85, ImpactScale = 100, SprayPanel;
        public bool HideImpactPulse, HideSprayTrail;
        public int CrosshairType, CrosshairGap = 3, CrosshairWidth = 2, CrosshairOutline = 2;
        public int CrosshairOpacity = 100, CrosshairDot, CrosshairRim, ScopeSight, MovementGap = 7;
        public string[] CrosshairSlots = new string[3];

        static int Choice(int n, int last) { return n < 0 || n > last ? 0 : n; }
        static int Limit(int n, int lo, int hi) { return Math.Min(hi, Math.Max(lo, n)); }

        public void ResetInterface()
        {
            Palette = AccentIndex = Sidebar = StartPage = LibraryLayout = 0;
            StrongContrast = ReduceMotion = HideBestScores = HideShortcuts = false;
            MenuLimit = 144;
        }

        public void ResetPractice()
        {
            Countdown = 3; ResumeCountdown = 2; Arena = 0; GridOpacity = 100;
            HideClock = HideScore = HideHints = HitMarker = ShowFps = HideMarks = HideRace = false;
        }

        public void ResetRecoil()
        {
            TracerMode = TracerOrigin = SprayPanel = 0;
            TracerLife = 140; TracerStrength = 85; ImpactScale = 100;
            HideImpactPulse = HideSprayTrail = HideMarks = false;
        }

        internal void RepairAppearance()
        {
            Palette = Choice(Palette, 3); AccentIndex = Choice(AccentIndex, 5);
            Sidebar = Choice(Sidebar, 2); StartPage = Choice(StartPage, 2); Arena = Choice(Arena, 3);
            GridOpacity = Limit(GridOpacity, 0, 100);
            if (MenuLimit != 60 && MenuLimit != 90 && MenuLimit != 120 && MenuLimit != 144) MenuLimit = 144;
            Countdown = Limit(Countdown, 1, 5); ResumeCountdown = Limit(ResumeCountdown, 1, 5);
            TracerMode = Choice(TracerMode, 2); TracerOrigin = Choice(TracerOrigin, 2); SprayPanel = Choice(SprayPanel, 2);
            TracerLife = Limit(TracerLife, 60, 240); TracerStrength = Limit(TracerStrength, 10, 100);
            ImpactScale = Limit(ImpactScale, 60, 200);
            CrosshairType = Choice(CrosshairType, 3); CrosshairSize = Limit(CrosshairSize, 1, 24);
            CrosshairWidth = Limit(CrosshairWidth, 1, 8); CrosshairGap = Limit(CrosshairGap, 0, 20);
            CrosshairOutline = Limit(CrosshairOutline, 0, 4); CrosshairOpacity = Limit(CrosshairOpacity, 10, 100);
            CrosshairDot = Limit(CrosshairDot, 0, 10); CrosshairRim = Choice(CrosshairRim, 2);
            ScopeSight = Choice(ScopeSight, 2); MovementGap = Limit(MovementGap, 1, 16);
            if (CrosshairSlots == null || CrosshairSlots.Length != 3) Array.Resize(ref CrosshairSlots, 3);
            for (int i = 0; i < 3; i++)
                if (CrosshairSlots[i] != null && !ReadSight(CrosshairSlots[i], false)) CrosshairSlots[i] = null;
        }

        // Codes contain only the sight controls. Reject a bad paste without partially modifying a working sight.
        public string SightCode()
        {
            return string.Format(CultureInfo.InvariantCulture, "AT1-{0}-{1}-{2}-{3}-{4}-{5}-{6}-{7}-{8}-{9}-{10}-{11}",
                CrosshairColor.Substring(1).ToUpperInvariant(), CrosshairType, CrosshairSize, CrosshairWidth, CrosshairGap,
                CrosshairOutline, CrosshairOpacity, CrosshairDot, CrosshairRim, ScopeSight, MovementCrosshair ? 1 : 0, MovementGap);
        }

        public bool ReadSight(string code, bool apply = true)
        {
            if (code == null || code.Length > 90) return false;
            string[] p = code.Trim().Split('-');
            if (p.Length != 13 || p[0] != "AT1" || p[1].Length != 6) return false;
            foreach (char ch in p[1]) if (!Uri.IsHexDigit(ch)) return false;
            int[] n = new int[11], low = { 0, 1, 1, 0, 0, 10, 0, 0, 0, 0, 1 }, high = { 3, 24, 8, 20, 4, 100, 10, 2, 2, 1, 16 };
            for (int i = 0; i < n.Length; i++)
                if (!int.TryParse(p[i + 2], NumberStyles.None, CultureInfo.InvariantCulture, out n[i]) || n[i] < low[i] || n[i] > high[i]) return false;
            if (!apply) return true;
            CrosshairColor = "#" + p[1].ToUpperInvariant();
            CrosshairType = n[0]; CrosshairSize = n[1]; CrosshairWidth = n[2]; CrosshairGap = n[3];
            CrosshairOutline = n[4]; CrosshairOpacity = n[5]; CrosshairDot = n[6]; CrosshairRim = n[7];
            ScopeSight = n[8]; MovementCrosshair = n[9] != 0; MovementGap = n[10];
            return true;
        }
    }
}
