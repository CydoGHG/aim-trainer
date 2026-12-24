// The six games: how far one mouse count turns the view, and the field of view.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    /// <summary>Read only by convention: shared instances.</summary>
    public class GameInfo
    {
        public GameId Id;
        public string Name;
        /// <summary>Degrees per mouse count at sensitivity 1.</summary>
        public double YawPerSens;
        public double SensMin;
        public double SensMax;
        public int Decimals;
        public double DefaultSens;
        public string SensLabel;
    }

    /// <summary>What to type into a game for a wanted cm/360, and what that really gives.</summary>
    public class SensSetting
    {
        public GameId Game;
        public double WantedCm360;
        /// <summary>The in-game value, rounded as the game takes it, and the cm/360 it really gives.</summary>
        public double Sens, Cm360;
        /// <summary>How far that is from the wanted cm/360, in percent; above 0 = slower.</summary>
        public double OffPct;
        /// <summary>Within 1 %: nobody feels that. Otherwise show Cm360 next to the value.</summary>
        public bool Close;
        /// <summary>
        /// Only for games whose slider is too coarse, otherwise 0: the same Sens together with this multiplier hits the
        /// wanted value. MultiplierName is the line in MultiplierFile, MultiplierCm360 what the pair really gives.
        /// </summary>
        public double Multiplier, MultiplierCm360;
        public string MultiplierName, MultiplierFile;
        public const int MultiplierDecimals = 6;
    }

    public static class Games
    {
        const double CmPerInch = 2.54;

        static readonly GameInfo[] list = new GameInfo[]
        {
            Make(GameId.Valorant, "Valorant", 0.07, 0.01, 10, 3, 0.4, "Sensitivity"),
            Make(GameId.CS2, "CS2", 0.022, 0.01, 20, 2, 1.25, "Sensitivity"),
            Make(GameId.Apex, "Apex Legends", 0.022, 0.1, 20, 2, 1.5, "Mouse sensitivity"),
            Make(GameId.Overwatch2, "Overwatch 2", 0.0066, 0.01, 100, 2, 5, "Sensitivity"),
            Make(GameId.Fortnite, "Fortnite", 0.005555, 0.1, 100, 1, 7, "X/Y sensitivity (%)"),
            Make(GameId.R6, "Rainbow Six Siege", 0.0057296, 1, 100, 0, 10, "Mouse sensitivity (multiplier 0.02)")
        };
        static readonly IList<GameInfo> readOnly = Array.AsReadOnly(list);

        static GameInfo Make(GameId id, string name, double yaw, double min, double max, int dec, double def, string label)
        {
            GameInfo g = new GameInfo();
            g.Id = id; g.Name = name; g.YawPerSens = yaw; g.SensMin = min; g.SensMax = max;
            g.Decimals = dec; g.DefaultSens = def; g.SensLabel = label;
            return g;
        }

        public static IList<GameInfo> All { get { return readOnly; } }

        public static GameInfo Get(GameId id)
        {
            for (int i = 0; i < list.Length; i++) if (list[i].Id == id) return list[i];
            throw new ArgumentOutOfRangeException("id");
        }

        public static double DegPerCount(GameId id, double sens) { return Get(id).YawPerSens * sens; }

        /// <summary>Centimetres of mouse travel for a full turn; 0 when sens or dpi make no sense.</summary>
        public static double Cm360(GameId id, double sens, double dpi)
        {
            if (!(sens > 0) || !(dpi > 0) || double.IsInfinity(sens) || double.IsInfinity(dpi)) return 0;
            return 360.0 / DegPerCount(id, sens) / dpi * CmPerInch;
        }

        /// <summary>The in-game value, rounded as the game shows it and kept inside its range.</summary>
        public static double SensFromCm360(GameId id, double cm, double dpi)
        {
            GameInfo g = Get(id);
            if (!(cm > 0) || !(dpi > 0) || double.IsInfinity(cm) || double.IsInfinity(dpi)) return g.DefaultSens;
            double s = 360.0 * CmPerInch / (cm * dpi * g.YawPerSens);
            s = Math.Max(g.SensMin, Math.Min(g.SensMax, s));
            return Math.Round(s, g.Decimals, MidpointRounding.AwayFromZero);
        }

        /// <summary>MouseSensitivityMultiplierUnit in R6's GameSettings.ini; YawPerSens is measured at this default.</summary>
        public const double R6Multiplier = 0.02;

        public static SensSetting Setting(GameId id, double cm, double dpi)
        {
            SensSetting s = new SensSetting();
            s.Game = id;
            s.WantedCm360 = cm;
            s.Sens = SensFromCm360(id, cm, dpi);
            s.Cm360 = Cm360(id, s.Sens, dpi);
            if (!(cm > 0) || !(s.Cm360 > 0) || double.IsInfinity(cm)) return s;
            s.OffPct = 100 * (s.Cm360 / cm - 1);
            s.Close = Math.Abs(s.OffPct) <= 1;
            if (id == GameId.R6)
            {
                s.MultiplierName = "MouseSensitivityMultiplierUnit";
                s.MultiplierFile = "GameSettings.ini";
                s.Multiplier = Math.Max(0.0001, Math.Min(1, Math.Round(R6Multiplier * s.Cm360 / cm, SensSetting.MultiplierDecimals)));
                s.MultiplierCm360 = s.Cm360 * R6Multiplier / s.Multiplier;
            }
            return s;
        }

        /// <summary>One entry per game, in the order of All.</summary>
        public static List<SensSetting> Settings(double cm, double dpi)
        {
            List<SensSetting> l = new List<SensSetting>();
            foreach (GameInfo g in list) l.Add(Setting(g.Id, cm, dpi));
            return l;
        }

        /// <summary>
        /// Vertical field of view in degrees. It is the same for every aspect: wider screens see more to the sides.
        /// </summary>
        public static double VerticalFov(GameId id, double aspect)
        {
            const double wide = 16.0 / 9.0, old = 4.0 / 3.0;
            switch (id)
            {
                case GameId.Valorant: return VertFromHoriz(103, wide);
                case GameId.CS2: return VertFromHoriz(90, old);
                case GameId.Apex: return VertFromHoriz(90, old);
                case GameId.Overwatch2: return VertFromHoriz(103, wide);
                case GameId.Fortnite: return VertFromHoriz(80, wide);
                case GameId.R6: return 74;
                default: throw new ArgumentOutOfRangeException("id");
            }
        }

        static double VertFromHoriz(double deg, double aspect)
        {
            return 2 * Math.Atan(Math.Tan(deg * Math.PI / 360) / aspect) * 180 / Math.PI;
        }
    }
}
