// Ranks from Bronze to Diamond for every skill, from the player's own ranked runs on scales that never move.
// The scales come from four simulated players, not from real ones, and the app says so.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    public enum Tier { Bronze, Silver, Gold, Platinum, Diamond }

    public class SkillRank
    {
        public Skill Skill;
        /// <summary>Ranked runs that were looked at, at most Ranks.Look.</summary>
        public int Runs;
        /// <summary>False until there are Ranks.Need ranked runs; everything below is empty then.</summary>
        public bool Known;
        /// <summary>0..100, the average of the best runs. A tier is 20 wide.</summary>
        public double Points;
        public Tier Tier;
        /// <summary>Those runs, best first.</summary>
        public List<RunSummary> Best = new List<RunSummary>();
        /// <summary>One way to the next tier: this score in this drill, once or Ranks.Need times. Null at the top.</summary>
        public string NextDrill;
        public double NextScore;
        public bool Once;
    }

    public static class Ranks
    {
        /// <summary>The best Need of the last Look ranked runs of a skill count, so trying something hard never costs a rank.</summary>
        public const int Look = 20, Need = 3;
        public const double Width = 20;
        static readonly double[] At = { 0, 10, 30, 55, 85, 100 };

        /// <summary>
        /// SkillScore of a beginner, a regular, a good and a very good simulated player in each drill, which are worth 10, 30,
        /// 55 and 85 points. Without the fourth the drill is too easy to tell the last two apart and counts for 55 at most.
        /// "ranks: the scales" in the tests plays them and prints this list.
        /// </summary>
        static readonly Dictionary<string, double[]> Scales = new Dictionary<string, double[]>
        {
            { "wide_flick", new double[] { 46, 61, 74, 84 } },
            { "flick_vertical", new double[] { 47, 60, 75, 85 } },
            { "flick_long", new double[] { 49, 64, 78, 87 } },
            { "micro", new double[] { 40, 55, 68, 78 } },
            { "micro_tiny", new double[] { 50, 66, 79, 88 } },
            { "peek", new double[] { 57, 68, 76, 80 } },
            { "switch", new double[] { 41, 56, 69, 80 } },
            { "switch_wide", new double[] { 46, 62, 75, 85 } },
            { "switch_move", new double[] { 54, 69, 83, 91 } },
            { "track_smooth", new double[] { 18, 26, 41, 54 } },
            { "track_react", new double[] { 35, 52, 74, 97 } },
            { "track_strafe", new double[] { 28, 38, 53, 78 } },
            { "track_air", new double[] { 21, 34, 55, 75 } },
            { "track_close", new double[] { 21, 33, 57, 92 } },
            { "speed_grid", new double[] { 25, 36, 47, 58 } },
            { "speed_cluster", new double[] { 29, 41, 54, 65 } },
            { "speed_single", new double[] { 36, 49, 63, 75 } },
            { "timing_cross", new double[] { 66, 76, 84, 88 } },
            { "timing_strafe", new double[] { 53, 69, 82, 91 } },
            { "timing_arc", new double[] { 69, 79, 87, 90 } },
            { "scope_flick", new double[] { 50, 65, 79, 88 } },
            { "scope_track", new double[] { 25, 37, 55, 77 } },
            { "scope_quick", new double[] { 66, 82, 91, 96 } },
            { "react_simple", new double[] { 28, 48, 61, 73 } },
            { "react_gonogo", new double[] { 36, 63, 75, 82 } },
            { "react_choice", new double[] { 50, 65, 77, 85 } },
            { "react_peek", new double[] { 5, 33, 57, 73 } },
            { "reflex", new double[] { 7, 70, 76, 80 } },
            { "range_easy", new double[] { 27, 80, 97 } },
            { "range_medium", new double[] { 20, 50, 86, 96 } },
            { "range_hard", new double[] { 23, 57, 78, 95 } },
            { "duel", new double[] { 50, 67, 81, 87 } },
            { "angle_hold", new double[] { 53, 69, 78, 85 } },
            { "site_clear", new double[] { 47, 62, 73, 82 } },
            { "one_tap", new double[] { 45, 61, 72, 78 } },
            { "flash", new double[] { 34, 54, 66, 75 } },
            { "flash_rush", new double[] { 26, 54, 69, 75 } },
            { "clutch", new double[] { 17, 47, 68, 79 } },
            { "friend_foe", new double[] { 22, 39, 70, 79 } },
            { "smoke", new double[] { 6, 45, 68, 78 } },
            { "smoke_tap", new double[] { 5, 54, 72, 81 } },
            { "turn_around", new double[] { 49, 65, 76, 81 } },
            { "survival", new double[] { 21, 36, 60, 76 } },

            { "spray_light", new double[] { 13, 46, 70, 84 } },
            { "spray_heavy", new double[] { 20, 43, 66, 81 } },
            { "spray_quick", new double[] { 11, 42, 71, 85 } },
            { "counter_strafe", new double[] { 28, 47, 70, 83 } },
            { "peek_out", new double[] { 7, 45, 55, 61 } },
            { "rooms", new double[] { 17, 50, 58, 73 } },
        };
        static readonly double[] Other = { 32, 52, 70, 82 };

        /// <summary>False for a drill that is newer than the list; it gets an average scale.</summary>
        public static bool HasScale(string id) { return Scales.ContainsKey(id); }

        /// <summary>Not the memory drill: one mix-up costs a whole sequence, so the best runs of a beginner look like those of an expert.</summary>
        public static bool Counts(string id)
        {
            ScenarioInfo i = Scenarios.Get(id);
            return i != null && !i.IsWarmup && !Drills.IsTest(id) && Drills.Get(id).Order == null;
        }

        static double[] Scale(string id)
        {
            double[] s;
            return id != null && Scales.TryGetValue(id, out s) ? s : Other;
        }

        /// <summary>0..100 for a skill value reached in this drill.</summary>
        public static double Points(string id, double skill)
        {
            double[] s = Scale(id);
            if (!(skill > 0)) return 0;
            double low = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (skill <= s[i]) return At[i] + (At[i + 1] - At[i]) * (skill - low) / (s[i] - low);
                low = s[i];
            }
            if (s.Length < 4) return At[s.Length];
            return At[4] + (At[5] - At[4]) * (Math.Min(100, skill) - low) / (100 - low);
        }

        /// <summary>The skill value that is worth so many points, or NaN when the drill cannot give them.</summary>
        static double SkillFor(string id, double points)
        {
            double[] s = Scale(id);
            double low = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (points <= At[i + 1]) return low + (s[i] - low) * (points - At[i]) / (At[i + 1] - At[i]);
                low = s[i];
            }
            return s.Length < 4 || points > 100 ? double.NaN : low + (100 - low) * (points - At[4]) / (At[5] - At[4]);
        }

        /// <summary>The lowest score of a ranked run without misses that is worth so many points. NaN: not possible in this drill.</summary>
        public static double ScoreFor(string id, double points)
        {
            Drill d = Drills.Get(id);
            double skill = SkillFor(id, points);
            if (d == null || !(skill < 99.9)) return double.NaN;
            double score, step = 1;
            if (d.Info.Rounds > 0 || d.Info.IsTracking)
            {
                double most = d.Info.Rounds > 0 ? Scoring.MaxScore(d, d.Info.Rounds) : 100 * d.Info.DefaultSeconds;
                score = most * Math.Pow(skill / 100, Math.Log(d.Mid) / Math.Log(0.5));      // Scoring.TrackSkill backwards
                if (d.Info.ScoreRule == ScoreRule.Count) step = 100;
                if (Math.Ceiling(score / step - 1e-6) * step > most) return double.NaN;
            }
            else
            {
                score = -d.Mid * Math.Log(1 - skill / 100, 2) * 100 * d.Info.DefaultSeconds / 60;      // Scoring.FlickSkill backwards
                step = 100;
            }
            return Math.Ceiling(score / step - 1e-6) * step;
        }

        public static Tier TierOf(double points) { return (Tier)Math.Max(0, Math.Min(4, (int)(points / Width + 1e-9))); }

        /// <summary>All skills, in the order of the enum.</summary>
        public static List<SkillRank> Of(Profile p)
        {
            List<SkillRank> all = new List<SkillRank>();
            foreach (Skill k in Enum.GetValues(typeof(Skill))) { SkillRank r = new SkillRank(); r.Skill = k; all.Add(r); }
            List<RunSummary> runs = new List<RunSummary>();
            if (p != null && p.History != null)
                foreach (RunSummary s in p.History)
                    if (s != null && s.Ranked && Counts(s.ScenarioId)) runs.Add(s);
            runs.Sort(delegate(RunSummary a, RunSummary b) { return b.StartedUtc.CompareTo(a.StartedUtc); });
            foreach (RunSummary s in runs)
            {
                SkillRank r = all[(int)Scenarios.Get(s.ScenarioId).Skill];
                if (r.Runs == Look) continue;
                r.Runs++;
                r.Best.Add(s);
            }
            foreach (SkillRank r in all) Finish(r);
            return all;
        }

        static double Points(RunSummary s) { return Points(s.ScenarioId, s.SkillScore); }

        static void Finish(SkillRank r)
        {
            r.Known = r.Best.Count >= Need;
            if (!r.Known) { r.Best.Clear(); return; }
            r.Best.Sort(delegate(RunSummary a, RunSummary b) { int c = Points(b).CompareTo(Points(a)); return c != 0 ? c : b.StartedUtc.CompareTo(a.StartedUtc); });
            r.Best.RemoveRange(Need, r.Best.Count - Need);
            double sum = 0;
            foreach (RunSummary s in r.Best) sum += Points(s);
            r.Points = sum / Need;
            r.Tier = TierOf(r.Points);
            if (r.Tier == Tier.Diamond) return;

            // One better run takes the place of the last one, if that is within reach. Otherwise all of them have to get better.
            double goal = ((int)r.Tier + 1) * Width, one = Need * goal - (sum - Points(r.Best[Need - 1]));
            r.Once = one <= Points(r.Best[0]) + 8;
            if (Suggest(r, r.Once ? one : goal)) return;
            r.Once = false;
            Suggest(r, goal);
        }

        /// <summary>In one of the drills that count now, or else in the first of the skill that can give the points.</summary>
        static bool Suggest(SkillRank r, double points)
        {
            List<string> ids = new List<string>();
            foreach (RunSummary s in r.Best) ids.Add(s.ScenarioId);
            foreach (ScenarioInfo i in Scenarios.All) if (i.Skill == r.Skill && Counts(i.Id)) ids.Add(i.Id);
            foreach (string id in ids)
            {
                double score = ScoreFor(id, points);
                if (double.IsNaN(score)) continue;
                r.NextDrill = id; r.NextScore = score;
                return true;
            }
            return false;
        }
    }
}
