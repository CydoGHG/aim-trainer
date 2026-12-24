// Scopes: how far they zoom and how much slower the aim turns while scoped.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    public class OpticInfo
    {
        public string Id;
        public string Name;
        public double Zoom;
        public string SettingLabel;
        public double SettingDefault, SettingMin, SettingMax;
        /// <summary>The rule or the field of view is our best knowledge, not confirmed by the game's maker.</summary>
        public bool Approximate;
    }

    public static class Optics
    {
        static readonly IList<OpticInfo>[] table = Build();

        static IList<OpticInfo>[] Build()
        {
            IList<OpticInfo>[] t = new IList<OpticInfo>[6];
            const string ads = "ADS sensitivity multiplier", scoped = "Scoped sensitivity multiplier";
            t[(int)GameId.Valorant] = List(
                Make("rifle", "Vandal / Phantom 1.25x", 1.25, ads, 1, 0.01, 10, true),
                Make("guardian", "Guardian 1.5x", 1.5, ads, 1, 0.01, 10, true),
                Make("operator_1", "Operator 2.5x", 2.5, scoped, 1, 0.01, 10, true),
                Make("marshal", "Marshal 3.5x", 3.5, scoped, 1, 0.01, 10, true),
                Make("operator_2", "Operator 5x", 5, scoped, 1, 0.01, 10, true));
            t[(int)GameId.CS2] = List(
                Make("awp_1", "AWP first zoom", TanRatio(90, 40), "zoom_sensitivity_ratio", 1, 0.01, 10, false),
                Make("awp_2", "AWP second zoom", TanRatio(90, 10), "zoom_sensitivity_ratio", 1, 0.01, 10, false));
            t[(int)GameId.Apex] = List(
                Make("x1", "1x sight", 1.2, "ADS sensitivity multiplier", 1, 0.1, 10, true),
                Make("x2", "2x scope", 2, "ADS sensitivity multiplier", 1, 0.1, 10, true),
                Make("x3", "3x scope", 3, "ADS sensitivity multiplier", 1, 0.1, 10, true),
                Make("x4", "4x scope", 4, "ADS sensitivity multiplier", 1, 0.1, 10, true));
            t[(int)GameId.Overwatch2] = List(
                Make("sniper", "Widowmaker / Ana scope", TanRatio(103, 51), "Relative aim sensitivity while zoomed (%)", 30, 1, 100, false));
            t[(int)GameId.Fortnite] = List(
                Make("ads", "Aiming down sights", 1.35, "Targeting sensitivity (%)", 50, 1, 100, true),
                Make("sniper", "Sniper scope", 4, "Scope sensitivity (%)", 50, 1, 100, true));
            t[(int)GameId.R6] = List(
                Make("x1", "1.0x sight", 1.1, "ADS sensitivity", 50, 1, 200, true),
                Make("x25", "2.5x scope", 2.5, "ADS sensitivity", 50, 1, 200, true),
                Make("x35", "3.5x scope", 3.5, "ADS sensitivity", 50, 1, 200, true),
                Make("x5", "5.0x scope", 5, "ADS sensitivity", 50, 1, 200, true));
            return t;
        }

        static IList<OpticInfo> List(params OpticInfo[] a) { return Array.AsReadOnly(a); }

        static OpticInfo Make(string id, string name, double zoom, string label, double def, double min, double max, bool approx)
        {
            OpticInfo o = new OpticInfo();
            o.Id = id; o.Name = name; o.Zoom = zoom; o.SettingLabel = label;
            o.SettingDefault = def; o.SettingMin = min; o.SettingMax = max; o.Approximate = approx;
            return o;
        }

        static double TanRatio(double wideDeg, double narrowDeg)
        {
            return Math.Tan(wideDeg * Geo.Rad / 2) / Math.Tan(narrowDeg * Geo.Rad / 2);
        }

        public static IList<OpticInfo> For(GameId game)
        {
            if ((int)game < 0 || (int)game >= table.Length) throw new ArgumentOutOfRangeException("game");
            return table[(int)game];
        }

        /// <summary>Null when this game has no such optic.</summary>
        public static OpticInfo Get(GameId game, string id)
        {
            foreach (OpticInfo o in For(game)) if (o.Id == id) return o;
            return null;
        }

        /// <summary>Hipfire field of view when the optic is null or unknown.</summary>
        public static double VerticalFov(GameId game, string opticId, double aspect)
        {
            double hip = Games.VerticalFov(game, aspect);
            OpticInfo o = Get(game, opticId);
            if (o == null) return hip;
            if (game == GameId.Valorant)
            {
                // The horizontal angle itself is divided: 103 / 1.25 = 82.4 degrees at 16:9.
                double h = Math.Tan(103 / o.Zoom * Geo.Rad / 2) / (16.0 / 9.0);
                return 2 * Math.Atan(h) / Geo.Rad;
            }
            return 2 * Math.Atan(Math.Tan(hip * Geo.Rad / 2) / o.Zoom) / Geo.Rad;
        }

        /// <summary>Degrees per count while scoped divided by hipfire. 1 when the optic is null or unknown.</summary>
        public static double SensRatio(GameId game, string opticId, double playerSetting)
        {
            OpticInfo o = Get(game, opticId);
            if (o == null) return 1;
            double s = double.IsNaN(playerSetting) ? o.SettingDefault
                : Math.Max(o.SettingMin, Math.Min(o.SettingMax, playerSetting));
            switch (game)
            {
                case GameId.CS2: return s * (o.Id == "awp_1" ? 40 : 10) / 90;
                case GameId.Overwatch2: return s / 100;
                case GameId.Fortnite: return s / 100 / o.Zoom;
                case GameId.R6: return s / 50 / o.Zoom;
                default: return s / o.Zoom;     // Valorant, and Apex as an approximation
            }
        }
    }
}
