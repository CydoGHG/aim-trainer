using AimTrainer.Core;

namespace AimTrainer.App
{
    public static partial class Theme
    {
        internal static readonly uint[] Accents = { 0xFF47CBA8, 0xFF79BDFB, 0xFFBFA2FF, 0xFFF9C265, 0xFFFF918D, 0xFFB6DA70 };
        internal static readonly string[] AccentNames = { "Mint", "Sky", "Iris", "Amber", "Coral", "Lime" };
        internal static readonly string[] PaletteNames = { "Graphite", "Midnight", "Plum", "Black" };
        internal static readonly string[] Rooms = { "Graphite", "Steel", "Clay", "Pine" };
        internal static readonly uint[] Walls = { Wall, 0xFF15233A, 0xFF332827, 0xFF142923 };
        internal static readonly uint[] Floors = { Floor, 0xFF20304B, 0xFF443834, 0xFF203C33 };
        internal static readonly uint[] Grids = { Grid, 0x705D789B, 0x7080756B, 0x70648175 };
        static readonly uint[,] backgrounds = {
            { 0xFF0C1114, 0xFF13191C, 0xFF1D2327, 0xFF272E33, 0xFF252B2F },
            { 0xFF0A1020, 0xFF121C31, 0xFF1B2943, 0xFF26395B, 0xFF27354C },
            { 0xFF16111D, 0xFF21192C, 0xFF30263F, 0xFF403252, 0xFF372C47 },
            { 0xFF000000, 0xFF0E0E10, 0xFF1D1D20, 0xFF2C2C31, 0xFF2A2A30 }
        };
        internal static bool Reduced;
        internal static uint RoomWall = Wall, RoomFloor = Floor, RoomGrid = Grid;
        static int lastPalette = -1, lastAccent = -1, lastArena = -1, lastGrid = -1;
        static bool lastContrast;

        internal static void Apply(AppSettings s)
        {
            Reduced = s.ReduceMotion;
            if (s.Arena != lastArena || s.GridOpacity != lastGrid)
            {
                lastArena = s.Arena; lastGrid = s.GridOpacity;
                RoomWall = Walls[s.Arena]; RoomFloor = Floors[s.Arena];
                RoomGrid = Alpha(Grids[s.Arena], s.GridOpacity / 100f);
            }
            if (lastPalette == s.Palette && lastAccent == s.AccentIndex && lastContrast == s.StrongContrast) return;
            lastPalette = s.Palette; lastAccent = s.AccentIndex; lastContrast = s.StrongContrast;
            Bg = backgrounds[lastPalette, 0]; Panel = backgrounds[lastPalette, 1]; Raised = backgrounds[lastPalette, 2];
            Hover = backgrounds[lastPalette, 3]; Line = backgrounds[lastPalette, 4];
            if (lastContrast) Line = Mix(Line, Text, 0.235f);
            Faint = lastContrast ? 0xFFB5BCC7 : 0xFF8C96A0;
            Muted = lastContrast ? 0xFFD8DFE9 : 0xFFAAB3BF;
            Accent = Accents[lastAccent]; AccentHover = Mix(Accent, 0xFFFFFFFF, 0.22f);
            OnAccent = Mix(0xFF040910, Accent, 0.07f);
        }
    }
}
