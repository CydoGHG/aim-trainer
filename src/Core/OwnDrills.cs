// Drills that players make themselves. The id says everything about such a drill, so runs, replays and best scores work
// without a list, and there is only one place where values from strangers are checked: Read.
using System;
using System.Collections.Generic;
using System.IO;

namespace AimTrainer.Core
{
    /// <summary>The numbers of an own drill, all whole, so that the same drill always has the same id.</summary>
    public struct OwnSpec
    {
        /// <summary>1..4 to click, 0 = one target to follow.</summary>
        public int Count;
        /// <summary>Tenths of a degree.</summary>
        public int Radius;
        /// <summary>Up to so many degrees from one target to the next.</summary>
        public int Distance;
        /// <summary>0 still, 1 left and right, 2 in all directions, 3 jumping.</summary>
        public int Move;
        /// <summary>Degrees per second, 0 when still.</summary>
        public int Speed;
        /// <summary>Tenths of a second until it goes, 0 = stays until hit.</summary>
        public int Life;
        /// <summary>Length of a run in steps of 15 seconds.</summary>
        public int Length;
        /// <summary>0 = the player's own, otherwise TargetShape + 1.</summary>
        public int Shape;
        public int Seconds { get { return 15 * Length; } }
    }

    public static class OwnDrills
    {
        public const int Most = 50, MaxName = 32;
        const string Prefix = "own_", CodePrefix = "DRILL1-";
        const byte Version = 1;
        const int Size = 9;
        static readonly Dictionary<string, Drill> known = new Dictionary<string, Drill>();

        public static bool Is(string id) { return id != null && id.StartsWith(Prefix, StringComparison.Ordinal); }

        public static OwnSpec Start()
        {
            OwnSpec s = new OwnSpec();
            s.Count = 1; s.Radius = 12; s.Distance = 25; s.Speed = 12; s.Length = 4;
            return s;
        }

        /// <summary>Takes out what does not matter for this drill and brings the rest into its limits.</summary>
        public static OwnSpec Clean(OwnSpec s)
        {
            s.Count = In(s.Count, 0, 4); s.Radius = In(s.Radius, 2, 30); s.Distance = In(s.Distance, 4, 60);
            s.Move = In(s.Move, s.Count == 0 ? 1 : 0, 3);
            s.Speed = s.Move == 0 ? 0 : In(s.Speed, 2, 40);
            s.Life = s.Count == 0 || s.Life <= 0 ? 0 : In(s.Life, 3, 50);
            s.Length = In(s.Length, 1, 12); s.Shape = In(s.Shape, 0, 3);
            return s;
        }

        static int In(int v, int min, int max) { return Math.Max(min, Math.Min(max, v)); }

        public static string Id(OwnSpec spec)
        {
            return Prefix + ScoreCode.Text(Bytes(Clean(spec)));
        }

        static byte[] Bytes(OwnSpec s)
        {
            return new byte[] { Version, (byte)s.Count, (byte)s.Radius, (byte)s.Distance, (byte)s.Move, (byte)s.Speed, (byte)s.Life, (byte)s.Length, (byte)s.Shape };
        }

        /// <summary>False for anything that Id would not have written. Never throws.</summary>
        public static bool Read(string id, out OwnSpec s)
        {
            s = new OwnSpec();
            if (!Is(id) || id.Length != Prefix.Length + Size * 4 / 3) return false;
            byte[] d = ScoreCode.Bytes(id.Substring(Prefix.Length));
            if (d == null || d.Length != Size || d[0] != Version) return false;
            s.Count = d[1]; s.Radius = d[2]; s.Distance = d[3]; s.Move = d[4]; s.Speed = d[5]; s.Life = d[6]; s.Length = d[7]; s.Shape = d[8];
            return Id(s) == id;
        }

        /// <summary>"3 targets, 25 degrees apart, left and right".</summary>
        public static string Describe(OwnSpec s)
        {
            string[] moves = { "", ", left and right", ", in all directions", ", jumping" };
            return (s.Count == 0 ? "Follow one target" : s.Count == 1 ? "One target, up to " + s.Distance + "\u00B0 away" : s.Count + " targets, up to " + s.Distance + "\u00B0 apart")
                + moves[s.Move] + (s.Life > 0 ? ", gone after " + FindingWriter.F("{0:0.0}", s.Life / 10.0) + " s" : "") + ", " + s.Seconds + " s";
        }

        /// <summary>Null for an id that is not one. The name is only for showing; see Name.</summary>
        internal static Drill Get(string id)
        {
            OwnSpec s;
            lock (known)
            {
                Drill d;
                if (known.TryGetValue(id, out d)) return d;
                if (!Read(id, out s)) return null;
                if (known.Count >= 500) known.Clear();      // cheap to make again
                return known[id] = Make(id, s);
            }
        }

        /// <summary>What the player calls it.</summary>
        public static void Name(string id, string name)
        {
            Drill d = Is(id) ? Get(id) : null;
            if (d != null) d.Info.Name = Store.CleanName(name);
        }

        /// <summary>For the player who is here now.</summary>
        public static void Names(Profile p)
        {
            if (p != null) foreach (OwnDrill o in p.OwnDrills) Name(o.Id, o.Name);
        }

        static Drill Make(string id, OwnSpec s)
        {
            Drill d = new Drill();
            ScenarioInfo i = d.Info = new ScenarioInfo();
            bool follow = s.Count == 0;
            i.Id = id; i.Name = "Own drill"; i.Blurb = Describe(s) + "."; i.Group = "Own drills"; i.DefaultSeconds = s.Seconds;
            i.Skill = follow ? Skill.Tracking : Skill.Flicking;
            i.IsTracking = follow;
            if (follow) i.ScoreRule = ScoreRule.Tracking;
            d.Count = Math.Max(1, s.Count);
            d.Radius = s.Radius / 10.0;
            d.MaxDist = Math.Max(s.Distance, 3 * d.Radius); d.MinDist = 0.4 * d.MaxDist;
            // Always room for all of them side by side
            d.Yaw = Math.Max(Math.Min(48, d.MaxDist), 2.5 * d.Radius * d.Count);
            d.Pitch = Math.Max(Math.Max(3, Math.Min(16, d.MaxDist / 2)), 2.5 * d.Radius);
            d.Life = s.Life / 10.0;
            if (d.Life > 0) { d.GapMin = 0.1; d.GapMax = 0.4; }
            d.Motion = s.Move == 0 ? Motion.None : s.Move == 3 ? Motion.Air : Motion.Strafe;
            d.SpeedMin = 0.7 * s.Speed; d.SpeedMax = 1.3 * s.Speed;
            if (s.Move == 3)
            {
                // The longest jump (see Mover) must fit into the area: first more room, then less speed.
                double jump = 2 * Math.Sqrt(2 * 30 * 1.9 * d.Pitch) / 30;
                d.Yaw = Math.Max(Math.Min(d.Yaw, 40), Math.Min(40, d.SpeedMax * jump));
                d.SpeedMax = Math.Min(d.SpeedMax, d.Yaw / jump); d.SpeedMin = Math.Min(d.SpeedMin, 0.6 * d.SpeedMax);
            }
            if (d.Moves)
            {
                d.TurnMax = Math.Min(1.4, d.Yaw / d.SpeedMax); d.TurnMin = 0.4 * d.TurnMax;
                if (s.Move == 2) d.RiseMax = Math.Min(s.Speed, d.Pitch / d.TurnMax);
            }
            d.Mid = follow ? 0.5 : 55;
            i.MaxScore = Scoring.MaxScore(d, 0);
            return d;
        }

        /// <summary>A run of full length. The size and speed of the player's own targets are never used for these drills.</summary>
        public static RunSummary Best(Profile p, string id)
        {
            ScenarioInfo i = Is(id) ? Scenarios.Get(id) : null;
            RunSummary b = null;
            if (i == null || p == null || p.History == null) return null;
            foreach (RunSummary s in p.History)
                if (s != null && s.ScenarioId == id && Scenarios.FullLength(i, s.Duration, s.Rounds) && (b == null || s.Score > b.Score)) b = s;
            return b;
        }

        // ---- the code for friends ----

        /// <summary>Name and drill as one line. Null when the drill is not one.</summary>
        public static string Code(OwnDrill o)
        {
            OwnSpec s;
            if (o == null || !Read(o.Id, out s)) return null;
            MemoryStream m = new MemoryStream();
            byte[] b = Bytes(s);
            m.Write(b, 0, b.Length);
            ScoreCode.PutText(m, Store.CleanName(o.Name));
            ScoreCode.PutInt(m, ScoreCode.Crc(m.ToArray(), (int)m.Length));
            return CodePrefix + ScoreCode.Text(m.ToArray());
        }

        /// <summary>Codes come from strangers: false for anything that Code would not have written. Never throws.</summary>
        public static bool TryImport(string text, out OwnDrill o)
        {
            o = null;
            byte[] d = ScoreCode.Open(text, CodePrefix, 400);
            if (d == null || d.Length < Size + 2 + 4) return false;
            int at = Size, end = d.Length - 4;
            string name;
            if (!ScoreCode.GetText(d, ref at, end, MaxName * 4, out name) || at != end || name != Store.CleanName(name)) return false;
            byte[] b = new byte[Size];
            Array.Copy(d, b, Size);
            OwnDrill r = new OwnDrill();
            r.Id = Prefix + ScoreCode.Text(b); r.Name = name;
            OwnSpec s;
            if (!Read(r.Id, out s)) return false;
            o = r;
            return true;
        }
    }
}
