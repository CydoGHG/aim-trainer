// The daily challenge: one drill per UTC day, the same drill and targets for everybody. Everything follows from the date,
// so it works without a connection. server/src/daily.js has the same rule; tests/online/daily.json has values for both.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace AimTrainer.Online
{
    public static class Daily
    {
        // One after the other, then from the start. Without warm-ups, scopes (they differ between games) and drills that
        // need a wall. Changing this changes the drill of every day: only together with the server, and then
        // python toolbox/server_test.py --write-drills
        static readonly string[] Ids =
        {
            "wide_flick", "track_smooth", "micro", "speed_grid", "timing_cross", "track_react", "switch", "reflex",
            "flick_vertical", "track_air", "range_medium", "speed_cluster", "switch_move", "track_strafe", "one_tap",
            "react_gonogo", "flick_long", "timing_arc", "track_close", "micro_tiny", "switch_wide", "timing_strafe",
            "react_choice", "speed_single"
        };
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        const string Prefix = "day-", Format = "yyyy-MM-dd";

        public static IList<string> DrillIds { get { return Array.AsReadOnly(Ids); } }

        /// <summary>Days since 1970-01-01, UTC. A time without a zone is taken as UTC.</summary>
        public static int DayNumber(DateTime time)
        {
            if (time.Kind == DateTimeKind.Local) time = time.ToUniversalTime();
            return (int)(time.Ticks / TimeSpan.TicksPerDay - Epoch.Ticks / TimeSpan.TicksPerDay);     // TotalDays would round up at 23:59:59.9999999
        }

        public static string DrillId(DateTime time)
        {
            int n = DayNumber(time) % Ids.Length;
            return Ids[n < 0 ? n + Ids.Length : n];
        }

        /// <summary>Hand it to Scenarios.Create. Never negative.</summary>
        public static int Seed(DateTime time)
        {
            unchecked
            {
                uint h = ((uint)DayNumber(time) ^ 0x5BD1E995) * 0x9E3779B1;
                h ^= h >> 15;
                h *= 0x85EBCA6B;
                h ^= h >> 13;
                return (int)(h & 0x7FFFFFFF);
            }
        }

        /// <summary>Name of the day's board for OnlineBoard.Get and Refresh, such as day-2026-12-24.</summary>
        public static string BoardId(DateTime time)
        {
            return Prefix + Epoch.AddDays(DayNumber(time)).ToString(Format, CultureInfo.InvariantCulture);
        }

        /// <summary>False when it is not the name of a day's board.</summary>
        public static bool TryDay(string boardId, out DateTime day)
        {
            day = Epoch;
            return boardId != null && boardId.StartsWith(Prefix, StringComparison.Ordinal)
                && DateTime.TryParseExact(boardId.Substring(Prefix.Length), Format, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out day);
        }
    }
}
