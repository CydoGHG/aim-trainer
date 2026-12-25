// What a player did in the daily challenge, from the runs in the profile. Works without a connection.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.Online
{
    public sealed class DailyLog
    {
        /// <summary>Tries of the day that was asked for, newest first.</summary>
        public readonly List<RunSummary> Tries = new List<RunSummary>();
        /// <summary>The best of them, or null.</summary>
        public RunSummary Best;
        /// <summary>Days in a row with at least one try, up to this day. When it has none yet, up to the day before.</summary>
        public int Streak;
        /// <summary>This day and the six before it, the oldest first: was there a try?</summary>
        public readonly bool[] Week = new bool[7];

        public DailyLog(Profile p, DateTime now)
        {
            int today = Daily.DayNumber(now);
            HashSet<int> days = new HashSet<int>();
            for (int i = p.History.Count - 1; i >= 0; i--)
            {
                RunSummary s = p.History[i];
                if (s.Day <= 0) continue;
                days.Add(s.Day);
                if (s.Day != today) continue;
                Tries.Add(s);
                if (Best == null || s.Score >= Best.Score) Best = s;        // of equal ones the first
            }
            for (int i = 0; i < 7; i++) Week[i] = days.Contains(today - 6 + i);
            for (int d = days.Contains(today) ? today : today - 1; days.Contains(d); d--) Streak++;
        }

        /// <summary>For RunSummary.Day: the day whose challenge this run is a try of, 0 = none.</summary>
        public static int DayOf(RunRecord r, bool ranked)
        {
            return ranked && r.ScenarioId == Daily.DrillId(r.StartedUtc) && r.Seed == Daily.Seed(r.StartedUtc) ? Daily.DayNumber(r.StartedUtc) : 0;
        }

        /// <summary>Until the next challenge.</summary>
        public static TimeSpan Left(DateTime now) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(Daily.DayNumber(now) + 1) - now; }
    }
}
