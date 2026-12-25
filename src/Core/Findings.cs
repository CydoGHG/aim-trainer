// Turns the numbers of a run into sentences. Nothing is claimed without enough tries behind it.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace AimTrainer.Core
{
    internal static class FindingWriter
    {
        const int MinFlicks = 12;       // for any statement about flicks
        const int MinPlaced = 8;        // appearances, for the height of the crosshair
        internal const double BadHeight = 1.2;
        // 150 to 250 ms for the person plus 30 to 60 ms for screen and mouse: up to 310 is normal.
        internal const double SlowMs = 330, NormalMs = 270;
        const string Delay = " The time includes your monitor and mouse, so compare it with your own earlier runs.";
        const int MinGroup = 8;         // for "mostly to the left" and the like

        internal static string F(string format, params object[] args)
        {
            return string.Format(CultureInfo.InvariantCulture, format, args);
        }

        internal static Finding Make(string id, double severity, string title, string detail, string train, bool strength)
        {
            Finding f = new Finding();
            f.Id = id; f.Title = title; f.Detail = detail; f.TrainScenarioId = train; f.IsStrength = strength;
            f.Severity = strength ? 0 : (float)Math.Max(0.01, Math.Min(1, severity));
            return f;
        }

        static void Add(RunAnalysis a, string id, double severity, string title, string detail)
        {
            a.Findings.Add(Make(id, severity, title, detail, Remedies.First(id, a.ScenarioId), false));
        }

        static void Good(RunAnalysis a, string id, string title, string detail)
        {
            a.Findings.Add(Make(id, 0, title, detail, a.ScenarioId, true));
        }

        public static void Write(RunAnalysis a, RunExtras x)
        {
            if (a.Flash != null) { Flash(a); Sort(a); return; }
            bool tracking = a.Tracking != null && a.Tracking.MeanErrorDeg > 0;
            bool flicks = a.Flicks.Count >= MinFlicks;
            if (flicks) Flicks(a, x);
            if (a.Rounds != null) Rounds(a, x);
            if (a.PlacementCount >= MinPlaced && a.PlacementHeightDeg > BadHeight) Height(a, x);
            else if (a.PlacementCount >= MinPlaced && a.PlacementHeightDeg <= 0.4)
                Good(a, "level_crosshair", "Crosshair at head height",
                    F("When a target appeared, your crosshair was only {0:0.0} degrees off in height.", a.PlacementHeightDeg));
            if (x.Expired >= 5 && x.Expired > 0.25 * x.Shown)
            {
                bool duel = x.Drill != null && x.Drill.Duel > 0;
                Add(a, "vanished", (double)x.Expired / x.Shown, duel ? "Losing the duel" : "Too slow for the target",
                    F(duel ? "In {0} of {1} duels the target shot first." : "{0} of {1} targets were gone before you hit them.", x.Expired, x.Shown));
            }
            bool walks = x.Drill != null && x.Drill.Info.Walk > 0;
            if (!walks) Timing(a, x);      // there the player moves, not the target
            if (a.Shots >= 15 && a.Spray == null && !walks) Accuracy(a);
            if (tracking) Tracking(a);
            if (a.Findings.Count == 0 && !flicks && !tracking && (a.Rounds == null || a.Rounds.Hit < 5))
            {
                Finding f = Make("too_short", 0, "Not enough to judge yet",
                    F("Only {0} measured {1} in this run. Play a full run and you get a real breakdown.",
                        a.Flicks.Count, a.Flicks.Count == 1 ? "flick" : "flicks"), a.ScenarioId, false);
                f.Severity = 0;
                a.Findings.Add(f);
            }
            Sort(a);
        }

        static void Sort(RunAnalysis a)
        {
            // Biggest problem first, strengths last, otherwise in the order written.
            List<Finding> sorted = new List<Finding>();
            foreach (Finding f in a.Findings)
            {
                int at = sorted.Count;
                while (at > 0 && Rank(f) > Rank(sorted[at - 1])) at--;
                sorted.Insert(at, f);
            }
            a.Findings.Clear();
            a.Findings.AddRange(sorted);
        }

        static float Rank(Finding f) { return f.IsStrength ? -1 : f.Severity; }

        static void Rounds(RunAnalysis a, RunExtras x)
        {
            RoundsResult r = a.Rounds;
            if (r.Played < 8) return;
            if (x.Drill.Figure) { Peeks(a, r); return; }
            if (x.Drill.Order != null) { Order(a); return; }
            if (x.Drill.Spray != null) { Spray(a); return; }
            if (x.Drill.Info.Walk == 2) { if (a.Rooms != null) Rooms(a, r); return; }
            if (x.Drill.Info.Walk > 0) { Steps(a, x.Drill.Fire > 0); return; }
            if (r.FalseStarts >= 2 && r.FalseStarts >= 0.15 * r.Played)
                Add(a, "false_start", 0.2 + 1.5 * r.FalseStarts / r.Played, "Clicking before the signal",
                    F("In {0} of {1} tries you clicked before the target changed. Wait until you really see it.", r.FalseStarts, r.Played));
            if (r.WrongShots >= 2 && r.LeaveShown >= 5 && r.WrongShots >= 0.2 * r.LeaveShown)
                Add(a, "wrong_target", 0.2 + (double)r.WrongShots / r.LeaveShown, "Shooting the wrong ones",
                    F("You shot {0} of {1} targets that you should have left alone.", r.WrongShots, r.LeaveShown));
            if (!x.Drill.AnyClick || r.Hit < 5) return;
            if (r.MedianMs > SlowMs)
                Add(a, "slow_reaction", (r.MedianMs - NormalMs) / 250, "Slow reaction",
                    F("Your median is {0:0} ms, your best try {1:0} ms. About 200 to 300 ms is common.", r.MedianMs, r.BestMs) + Delay);
            else if (r.MedianMs <= 215)
                Good(a, "fast_reaction", "Quick reaction", F("Your median is {0:0} ms, your best try {1:0} ms.", r.MedianMs, r.BestMs) + Delay);
            if (r.Hit >= 8 && r.SpreadMs > 60)
                Add(a, "uneven_reaction", (r.SpreadMs - 30) / 150, "Uneven reaction",
                    F("Your tries differ by about {0:0} ms from their average. Around 30 ms is steady.", r.SpreadMs));
            else if (r.Hit >= 8 && r.SpreadMs <= 30)
                Good(a, "even_reaction", "Steady reaction", F("Your tries differ by only about {0:0} ms from their average.", r.SpreadMs));
        }

        /// <summary>Walking: standing at the shot, not too long before it, and back behind the wall in time.</summary>
        static void Steps(RunAnalysis a, bool peek)
        {
            const double Quick = 90, Slow = 200;        // ms of standing before the shot
            const double WayBack = 0.5;                 // seconds that are enough to get behind the wall
            StepSummary s = a.Steps;
            int n = s.Rounds.Count;
            if (n < 8 || s.Shots < 6) return;
            double all = s.Shots;
            if (s.Early >= 3 && s.Early >= 0.2 * all)
                Add(a, "step_early", 0.3 + s.Early / all, "Shooting while still moving",
                    F("{0} of your {1} first shots came before you stood, typically {2:0} ms too early. Tap the opposite key first, then shoot.", s.Early, s.Shots, s.EarlyMs));
            if (s.Again >= 3 && s.Again >= 0.15 * all)
                Add(a, "step_again", 0.35 + s.Again / all, "Holding the opposite key too long",
                    F("{0} of your {1} first shots came when you had stood for a moment and were already moving again. Only tap the opposite key.", s.Again, s.Shots));
            if (s.Standing >= 6 && s.LateMs > Slow)
                Add(a, "step_late", 0.2 + (s.LateMs - Slow) / 500, "Standing too long before the shot",
                    F("You typically stand for {0:0} ms before you shoot. Bring the crosshair to the target while you still move, then stop and shoot at once.", s.LateMs));
            if (s.Stops >= 8 && s.Counter < 0.5 * s.Stops)
                Add(a, "step_slide", 0.15 + 0.25 * (1 - (double)s.Counter / s.Stops), "Stopping without the opposite key",
                    F("You used the opposite key in {0} of {1} stops. Letting go alone takes about twice as long until a shot is exact.", s.Counter, s.Stops));
            if (s.Standing >= 6 && s.Beside >= 0.35 * s.Standing)
                Add(a, "step_beside", 0.1 + 0.8 * s.Beside / s.Standing, "Standing, but beside the target",
                    F("{0} of {1} first shots missed although you stood. Your feet are fine: look at the target a little longer before you shoot.", s.Beside, s.Standing));
            if (peek)
            {
                int stayed = 0, late = 0;
                // After a hit in the last moments nobody gets back in time: then the hit was too late, not the way back
                foreach (StepResult r in s.Rounds) if (r.End == TryEnd.Shot) { if (r.HitT > 0 && r.EndT - r.HitT >= WayBack) stayed++; else late++; }
                if (stayed >= 3 && stayed >= 0.15 * n)
                    Add(a, "step_stay", 0.4 + (double)stayed / n, "Staying out after the hit",
                        F("In {0} of {1} rounds you hit the enemy, but stayed in the open until the others shot you. Press the key back right after the shot.", stayed, n));
                if (late >= 3 && late >= 0.15 * n)
                    Add(a, "step_out", 0.1 + (double)late / n, "Too long in the open",
                        F("In {0} of {1} rounds you were shot because your hit came too late or not at all. If the first shot misses, step back and look again.", late, n));
            }
            if (s.Standing >= 0.9 * all) Good(a, "step_stood", "Standing at the shot", F("You stood at {0} of {1} first shots.", s.Standing, s.Shots));
            if (s.Standing >= 6 && s.LateMs <= Quick) Good(a, "step_timed", "Good timing", F("You typically shoot {0:0} ms after you stand.", s.LateMs));
        }

        internal static readonly string[] CornerNames = { "left of the door", "right of the door", "behind the box", "behind the wall" };

        /// <summary>The kind of corner this happened at most often, for the size of the group.</summary>
        static int Worst(int[] bad, int[] all)
        {
            int k = 0;
            double most = -1;
            for (int i = 0; i < bad.Length; i++)
            {
                double share = all[i] < 2 ? 0 : (double)bad[i] / all[i];
                if (share > most) { most = share; k = i; }
            }
            return k;
        }

        /// <summary>Clear the rooms: which corner was left open or opened too early, and the shot itself.</summary>
        static void Rooms(RunAnalysis a, RoundsResult r)
        {
            RoomSummary s = a.Rooms;
            if (s.Corners < 10) return;
            double all = s.Corners;
            if (s.LeftOpen >= 2 && s.LeftOpen >= 0.06 * all)
            {
                int k = Worst(s.OpenAt, s.At);
                Add(a, "room_open", 0.35 + 1.5 * s.LeftOpen / all, "Leaving a corner open",
                    F("The corner {0} was in view {1} times, and {2} times you did not look at it within a second. Look into every corner before you go on.", CornerNames[k], s.At[k], s.OpenAt[k]));
            }
            if (s.Wide >= 3 && s.Wide >= 0.12 * all)
            {
                int k = Worst(s.WideAt, s.At);
                Add(a, "room_wide", 0.25 + 1.3 * s.Wide / all, "Opening two corners at once",
                    F("{0} times a second corner came into view before you had checked the first, most often the one {1} ({2} of {3} times). Take a smaller step and check one at a time.", s.Wide, CornerNames[k], s.WideAt[k], s.At[k]));
            }
            if (s.Moving >= 3 && s.Moving >= 0.25 * s.Shots)
                Add(a, "room_moving", 0.3 + 0.8 * s.Moving / s.Shots, "Shooting while still moving",
                    F("At {0} of {1} enemies you were still walking when you fired first. Tap the opposite key, then shoot.", s.Moving, s.Shots));
            int late = 0, beside = 0;
            foreach (RoomResult q in s.Rooms)
            {
                if (q.End == TryEnd.Shot) late++;
                if (q.ShotT > 0 && !q.Moving && !q.FirstHit) beside++;
            }
            int still = s.Shots - s.Moving;
            if (still >= 5 && beside >= 4 && beside >= 0.4 * still)
                Add(a, "room_beside", 0.2 + 0.7 * beside / still, "Standing, but beside the enemy",
                    F("{0} of {1} first shots missed although you stood. Keep the crosshair at head height when you open a corner, then the way to the enemy is short.", beside, still));
            if (late >= 3 && late >= 0.2 * r.Played)
                Add(a, "room_late", 0.1 + 0.9 * late / r.Played, "They shoot first",
                    F("In {0} of {1} rooms the enemy had you in view for too long. Bring the crosshair to the corner before it opens.", late, r.Played));
            if (s.LeftOpen <= 0.04 * all && s.Wide <= 0.08 * all) Good(a, "room_clean", "One corner after the other", F("You checked {0} of {1} corners in time.", s.Corners - s.LeftOpen, s.Corners));
        }

        /// <summary>Spray: how it started, where it drifted away, and whether it was held to the end.</summary>
        static void Spray(RunAnalysis a)
        {
            SpraySummary s = a.Spray;
            if (s.Sprays.Count < 3 || s.Fired < 40) return;
            int all = s.Sprays.Count * s.Magazine;
            double first = s.FirstShots == 0 ? 0 : (double)s.FirstHits / s.FirstShots, rest = s.RestShots == 0 ? 0 : (double)s.RestHits / s.RestShots;
            if (first < 0.65)
                Add(a, "spray_start", 0.6 + 0.8 * (0.8 - first), "The spray starts beside the target",
                    F("Only {0} of your first {1} bullets hit, although there is hardly any recoil yet. Stop on the target, then press.", s.FirstHits, s.FirstShots));
            else if (first >= 0.9) Good(a, "spray_first", "Good first bullets", F("{0} of the first {1} bullets of your sprays hit.", s.FirstHits, s.FirstShots));
            if (s.LetGo >= 2 && all - s.Fired >= 0.2 * all)
                Add(a, "spray_short", 0.2 + (double)(all - s.Fired) / all, "Letting go too early",
                    F("You let go in {0} of {1} sprays, and {2:0} % of the bullets were never fired. Here you learn most from the late ones.", s.LetGo, s.Sprays.Count, 100.0 * (all - s.Fired) / all));
            int lost = 0;
            for (int i = Math.Max(0, s.DriftFrom - 1); i < s.DriftTo; i++) lost += s.Shots[i] - s.Hits[i];
            if (s.DriftFrom > 0 && s.DriftTo > SpraySummary.First && lost >= 0.05 * all)
            {
                bool side = Math.Abs(s.DriftX) > Math.Abs(s.DriftY);
                double far = Math.Abs(side ? s.DriftX : s.DriftY);
                string where = side ? (s.DriftX > 0 ? "to the right" : "to the left") : s.DriftY > 0 ? "too high" : "too low";
                string pull = side ? "Pull " + (s.DriftX > 0 ? "left" : "right") + " there." : s.DriftY > 0 ? "Pull down further there." : "Pull down less there.";
                Add(a, side ? "spray_side" : s.DriftY > 0 ? "spray_high" : "spray_low", 0.15 + 1.5 * lost / all, side ? "The spray drifts to the side" : s.DriftY > 0 ? "Not pulling down enough" : "Pulling down too far",
                    F("From bullet {0} to {1} your shots land {2:0.0} degrees {3} on average. {4}", s.DriftFrom, s.DriftTo, far, where, pull));
            }
            else if (s.RestShots >= 30 && rest < 0.6 && first >= 0.65)
                Add(a, "spray_uneven", 0.15 + 0.6 * (0.8 - rest), "Every spray is different",
                    F("After the first {0} bullets {1:0} % hit, but there is no side they all drift to. Pull the same way every time, calm and slow.", SpraySummary.First, 100 * rest));
            if (rest >= 0.8) Good(a, "spray_held", "Spray under control", F("{0} of {1} later bullets hit.", s.RestHits, s.RestShots));
        }

        /// <summary>The memory drill: was it the order, or the time it took to think of it?</summary>
        static void Order(RunAnalysis a)
        {
            int all = a.Sequences.Count, right = 0, wrong = 0, longest = 0;
            foreach (SequenceResult q in a.Sequences)
            {
                if (q.End == TryEnd.Hit) { right++; longest = Math.Max(longest, q.Length); }
                if (q.End == TryEnd.WrongShot) wrong++;
            }
            if (all < 4) return;
            string most = longest > 0 ? F(", the longest with {0} targets", longest) : "";
            if (wrong >= 2)
                Add(a, "order_lost", 0.3 + 0.9 * wrong / all, "Losing the order",
                    F("You got {0} of {1} sequences right{2}. {3} times you shot one that was not next.", right, all, most, wrong));
            else if (right >= all - 1)
                Good(a, "order_kept", "Good memory", F("You got {0} of {1} sequences right{2}.", right, all, most));
            if (a.Flicks.Count >= MinFlicks && a.MedianReactionMs > 420)
                Add(a, "order_slow", 0.1 + (a.MedianReactionMs - 300) / 700, "Thinking before every target",
                    F("After a hit it takes you {0:0} ms until you move on. When the order is clear, about 250 ms are enough.", a.MedianReactionMs));
        }

        /// <summary>Median from the reaction to the shot that hit or would have hit, late ones included; 0 with fewer than five.</summary>
        static double TurnMs(RunAnalysis a)
        {
            List<double> l = new List<double>();
            double fire = 1000 * Drills.Get(a.ScenarioId).Fire;
            foreach (PeekResult p in a.Peeks)
                if (p.ReactionMs > 0 && (p.HitMs > 0 || p.LateMs > 0)) l.Add((p.HitMs > 0 ? p.HitMs : fire + p.LateMs) - p.ReactionMs);
            return l.Count < 5 ? 0 : Analyzer.Median(l);
        }

        /// <summary>Enemies with head and body behind walls.</summary>
        static void Peeks(RunAnalysis a, RoundsResult r)
        {
            int late = r.TooLate - r.Missed, met = r.Played - r.OverBefore;
            if (r.Fights > 0 && r.ShotFirst >= 2 && late >= r.Missed)
                Add(a, "peek_late", 0.2 + 0.8 * r.ShotFirst / r.Fights, "They shoot first",
                    F("You lost {0} of {1} fights to someone you had not shot at yet.", late, r.Fights)
                        + (r.LateMs > 0 ? F(" Your shot came about {0:0.00} s after theirs.", r.LateMs / 1000) : "") + " Take the one who came out first, then move straight on.");
            if (r.WrongShots >= 2 && r.WrongShots >= 0.2 * r.LeaveShown)
                Add(a, "wrong_target", 0.3 + (double)r.WrongShots / r.LeaveShown, "Shooting friends",
                    F("You shot {0} of {1} friends. Look at the colour or the head before you shoot.", r.WrongShots, r.LeaveShown));
            double way = Drills.Get(a.ScenarioId).Behind && r.ReactionMs > 0 ? TurnMs(a) : 0;
            if (way > 850)
                Add(a, "slow_turn", 0.2 + (way - 600) / 600, "Slow turn",
                    F("Your hand answers after {0:0} ms, but then it takes {1:0} ms more until your shot. Turn in one go, then correct once.", r.ReactionMs, way));
            if (r.FalseStarts >= 2 && r.FalseStarts >= 0.13 * r.Played)
                Add(a, "false_start", 0.2 + 1.5 * r.FalseStarts / r.Played, "Shooting too soon",
                    F("In {0} of {1} peeks you shot before you could have seen anyone. Every wait is random, so let them come.", r.FalseStarts, r.Played));
            if (r.Missed >= 3 && r.Missed >= 0.2 * met || (r.Fights > 0 && r.ShotFirst >= 2 || Scenarios.Get(a.ScenarioId).Lives > 0) && r.Missed >= 2 && r.Missed > late)
                Add(a, "peek_missed", 0.1 + 1.2 * r.Missed / met, "First shot beside them",
                    F("You shot at {0} of {1} enemies without hitting them. One sure shot beats three quick ones.", r.Missed, met - r.LeaveShown));
            bool ends = Scenarios.Get(a.ScenarioId).Lives > 0;      // three lost rounds are always there, only their reason counts
            if (ends && late >= 2 && late > r.Missed)
                Add(a, "peek_late", 0.3, "They got too fast", F("You hit {0} enemies. {1} of the 3 you lost shot before you did.", r.Hit, late) + (r.LateMs > 0 ? F(" Your shot came about {0:0.00} s too late.", r.LateMs / 1000) : ""));
            else if (r.Fights == 0 && way <= 850 && late >= 3 && late >= 0.2 * met)
                Add(a, "peek_late", 0.1 + 1.2 * late / r.Played, r.ShotFirst >= 0.5 * late ? "They shoot first" : "Gone before your shot",
                    r.ShotFirst == 0 ? F("{0} of {1} enemies were back behind the wall before you shot.", late, r.Played)
                        : F("In {0} of {1} peeks you had not fired when they shot or left.", late, r.Played)
                            + (r.LateMs > 0 ? F(" Your shot came about {0:0.00} s after theirs.", r.LateMs / 1000) : ""));
            if (r.ReactionCount >= 8 && r.ReactionMs > SlowMs)
                Add(a, "slow_reaction", (r.ReactionMs - NormalMs) / 250, "Slow reaction",
                    F("It takes you {0:0} ms from the first glimpse until your hand answers. About 200 to 300 ms is common.", r.ReactionMs) + Delay);
            else if (r.ReactionCount >= 8 && r.ReactionMs <= 215)
                Good(a, "fast_reaction", "Quick reaction", F("Your hand answers {0:0} ms after the first glimpse.", r.ReactionMs) + Delay);
            if (r.LeftMs > 0)
            {
                bool left = r.LeftMs > r.RightMs;
                Add(a, "one_side", Math.Abs(r.LeftMs - r.RightMs) / 400, left ? "Slower on the left" : "Slower on the right",
                    F("Enemies from the {0} take you {1:0} ms to hit, from the {2} only {3:0} ms.", left ? "left" : "right", Math.Max(r.LeftMs, r.RightMs),
                        left ? "right" : "left", Math.Min(r.LeftMs, r.RightMs)));
            }
            if (Scenarios.Get(a.ScenarioId).Lives > 0 && r.Hit >= 28) Good(a, "none_away", "You got far", F("{0} enemies. The last ones were about {1:0.0} times as fast as the first.", r.Hit, Math.Pow(Drills.Get(a.ScenarioId).Ramp, r.Played - 1)));
            if (r.Hit >= 8 && r.Heads >= 0.5 * r.Hit)
                Good(a, "heads", "Good head shots", F("{0} of your {1} hits were on the head.", r.Heads, r.Hit));
            if (r.Fights > 0 && r.FightsWon >= 0.85 * r.Fights) Good(a, "none_away", "Clutch", F("You won {0} of {1} fights alone against three.", r.FightsWon, r.Fights));
            else if (r.Hit >= 0.93 * (r.Played - r.LeaveShown)) Good(a, "none_away", "Hardly anyone got away", F("You hit {0} of {1} enemies.", r.Hit, r.Played - r.LeaveShown));
            if (r.LeaveShown >= 5 && r.WrongShots == 0) Good(a, "friends_safe", "No friend hurt", F("You left all {0} friends alone.", r.LeaveShown));
        }

        /// <summary>Flash dodge names one thing only: the one that costs the most.</summary>
        static void Flash(RunAnalysis a)
        {
            FlashSummary f = a.Flash;
            RoundsResult r = a.Rounds;
            if (r.Played < 8 || f.Flashes < 5)
            {
                Finding few = Make("too_short", 0, "Not enough to judge yet", "Play all rounds and you get a real breakdown.", a.ScenarioId, false);
                few.Severity = 0;
                a.Findings.Add(few);
                return;
            }
            // A quick one is hardly in view for half a second. Being caught by it says little about the habit, so the others decide.
            ThrowSummary quick = f.ByKind[(int)FlashKind.Quick];
            int others = f.Flashes - quick.Count, slipped = others - (f.Dodged - quick.Dodged), fast = quick.Count - quick.Dodged;
            double blind = others > 0 ? (f.BlindMs * (double)f.Flashes - quick.TotalBlindMs) / others : 0;
            string note = fast >= 2 && 2 * fast >= quick.Count
                ? F(" {0} of {1} quick ones caught you too. They are in view for less than 0.5 s, as in real matches: expect them, you can hardly react to them.", fast, quick.Count) : "";
            int caught = f.Flashes - f.Dodged, enemies = r.Played - r.LeaveShown, off = r.Bodies + r.Missed, hasty = r.FalseStarts + r.WrongShots;
            string[] id = { "flash_late", "flash_far", "flash_back", "flash_head", "false_start" };
            double[] cost = {
                blind >= 250 && slipped >= 2 ? 0.15 + blind / 1500 : 0,
                f.Turns >= 5 && f.TurnDeg > 130 ? 0.25 + (f.TurnDeg - 130) / 160 : 0,
                f.Turns >= 5 && f.TurnDeg <= 130 && f.BackMs > 650 ? 0.2 + (f.BackMs - 650) / 800 : 0,
                off >= 3 && off >= 0.25 * enemies ? 0.1 + (double)off / enemies : 0,
                hasty >= 3 ? 0.1 + 1.5 * hasty / r.Played : 0 };
            int most = 0;
            for (int i = 1; i < id.Length; i++) if (cost[i] > cost[most]) most = i;
            if (cost[most] > 0)
            {
                f.Focus = id[most];
                string title = "Shooting too soon", text = F("In {0} of {1} rounds you shot before anyone was there. Sometimes nobody comes, so shoot only at what you see.", hasty, r.Played);
                if (most == 0)
                {
                    title = "Turned away too late";
                    text = F("{0} of {1} flashes caught you, on average {2:0.0} s blind. ", caught, f.Flashes, f.BlindMs / 1000)
                        + (f.Turns < 5 ? "You mostly did not turn away at all. Turn as soon as you see the flash coming." : "Turn as soon as the flash appears, before you can tell where it will go.") + note;
                }
                else if (most == 1) { title = "Turned too far"; text = F("You turn about {0:0} degrees away. {1:0} are enough, and the way back is much shorter then.", f.TurnDeg, AimTrainer.Core.Flash.SafeDeg + 10); }
                else if (most == 2) { title = "Slow way back"; text = F("After the flash it takes you {0:0.00} s until you look at the gap again. Start back the moment it goes off.", f.BackMs / 1000); }
                else if (most == 3)
                {
                    title = "Missed the head";
                    text = F("{0} of {1} enemies were hit in the body or not at all by your shots. Turn back at head height, stop, then shoot once.", off, enemies);
                }
                Add(a, id[most], cost[most], title, text);
            }
            if (f.Dodged >= 0.8 * f.Flashes) Good(a, "flash_dodged", "Flashes dodged", F("{0} of {1} flashes hardly touched you.", f.Dodged, f.Flashes));
            else if (others >= 4 && others - slipped >= 0.8 * others) Good(a, "flash_dodged", "Flashes dodged", F("{0} of the {1} slower flashes hardly touched you.", others - slipped, others) + note);
            if (r.Hit >= 0.7 * enemies) Good(a, "heads", "Good head shots", F("{0} of {1} enemies went down with a hit on the head.", r.Hit, enemies));
        }

        static void Height(RunAnalysis a, RunExtras x)
        {
            double h = a.PlacementHeightDeg, up = a.PlacementUpDeg;
            string side = up > 0.7 * h ? "too high" : up < -0.7 * h ? "too low" : "sometimes too high, sometimes too low";
            string text = x.Drill != null && x.Drill.Walls == 1
                ? F("Your crosshair was {0:0.0} degrees away from the head when it appeared. Up and down alone it was {1:0.0} degrees, {2}.", a.PlacementDeg, h, side)
                : F("When a target appeared, your crosshair was {0:0.0} degrees off in height, {1}.", h, side);
            Add(a, "crosshair_height", (h - 0.4) / 4, "Crosshair not at head height", text + " Heads are always on the horizon here.");
        }

        static void Timing(RunAnalysis a, RunExtras x)
        {
            int n = x.Early + x.Late, most = Math.Max(x.Early, x.Late);
            // 8 of 8, 10 of 11, 12 of 14: a coin would do this less than once in a hundred runs.
            if (n < 8 || most - n / 2.0 < 1.3 * Math.Sqrt(n)) return;
            if (x.Early > x.Late)
                Add(a, "early_click", 0.8 * n / Math.Max(1, a.Shots) + 0.2, "Clicking too early",
                    F("{0} of {1} near misses landed in front of the moving target. Let it come to your crosshair.", x.Early, n));
            else
                Add(a, "late_click", 0.8 * n / Math.Max(1, a.Shots) + 0.2, "Clicking too late",
                    F("{0} of {1} near misses landed behind the moving target. Aim a little ahead of it.", x.Late, n));
        }

        static void Accuracy(RunAnalysis a)
        {
            int misses = a.Shots - a.Hits;
            // With figures, shots beside them have already been named by enemy.
            if (a.AccuracyPct < 78 && !a.Findings.Exists(delegate(Finding f) { return f.Id == "peek_missed"; }))
                Add(a, "low_accuracy", (90 - a.AccuracyPct) / 50, "Too many missed shots",
                    F("{0} of {1} shots missed ({2:0} % hit). Wait until you are on the target, then click.",
                        misses, a.Shots, a.AccuracyPct));
            else if (a.AccuracyPct >= 92)
                Good(a, "accurate", "Accurate shots", F("{0:0} % of your {1} shots hit.", a.AccuracyPct, a.Shots));
        }

        static void Flicks(RunAnalysis a, RunExtras x)
        {
            List<FlickResult> fl = a.Flicks;
            int n = fl.Count;
            bool timing = x.Drill != null && (x.Drill.Info.Skill == Skill.Timing || x.Drill.Waits);
            bool single = x.Drill != null && x.Drill.Count == 1 && x.Drill.Order == null;

            // Waiting in front of a runner is not a flick, so landings say nothing there.
            if (!timing)
            {
                Landing(a, FlickClass.Overshoot, "overshoot");
                Landing(a, FlickClass.Undershoot, "undershoot");
                Landing(a, FlickClass.OffAxis, "off_axis");
                if (a.CleanPct >= 60)
                    Good(a, "clean_flicks", "Clean flicks",
                        F("{0:0} % of your first movements landed right on the target.", a.CleanPct));
            }

            // With several targets up you can plan ahead, so reaction only means something with one.
            if (single && !timing)
            {
                if (a.MedianReactionMs > SlowMs)
                    Add(a, "slow_reaction", (a.MedianReactionMs - NormalMs) / 250, "Slow start",
                        F("You need {0:0} ms before your hand starts to move. About 200 to 300 ms is common, screen and mouse delay included.", a.MedianReactionMs)
                            + (x.Drill.Info.Skill == Skill.Reaction ? Delay : ""));
                else if (a.MedianReactionMs > 0 && a.MedianReactionMs <= 215)
                    Good(a, "fast_reaction", "Quick start",
                        F("Your hand starts to move after only {0:0} ms.", a.MedianReactionMs)
                            + (x.Drill.Info.Skill == Skill.Reaction ? Delay : ""));
            }

            List<double> wait = new List<double>();
            double eff = 0;
            foreach (FlickResult f in fl) { if (f.Killed) wait.Add(f.HesitationMs); eff += f.PathEfficiency; }
            double hes = Analyzer.Median(wait);
            if (wait.Count >= MinFlicks && hes > 190)
                Add(a, "hesitation", (hes - 110) / 300, "You wait before you click",
                    F("You sit on the target for {0:0} ms before you shoot. Trust it and click sooner.", hes));
            if (a.MeanCorrections > 1.7)
                Add(a, "many_corrections", (a.MeanCorrections - 1) / 3, "Many small corrections",
                    F("You need {0:0.0} extra movements per target after the first one. One or none is the goal.", a.MeanCorrections));
            eff /= n;
            if (eff < 0.72 && !timing)
                Add(a, "curved_path", (0.85 - eff) / 0.6, "Long way round",
                    F("Your aim travels {0:0} % further than the straight line to the target.", 100 / Math.Max(0.05, eff) - 100));
        }

        /// <summary>One kind of missed landing: how often, how far, and where it happens most.</summary>
        static void Landing(RunAnalysis a, FlickClass cls, string id)
        {
            List<FlickResult> fl = a.Flicks;
            int n = fl.Count, k = 0;
            double sum = 0;
            foreach (FlickResult f in fl)
                if (f.Class == cls)
                {
                    k++;
                    sum += Math.Abs(cls == FlickClass.OffAxis ? f.AcrossErrorDeg : f.AlongErrorDeg);
                }
            if (k < 4) return;
            double rate = (double)k / n, mean = sum / k;
            Group g = WorstGroup(fl, cls);
            // Either it is common overall, or it is clearly tied to one kind of flick.
            bool common = rate >= 0.2 && LowerBound(k, n) >= 0.12;
            if (!common && g == null) return;

            string title, text, tip;
            if (cls == FlickClass.Overshoot)
            {
                title = "Overshooting"; tip = "Slow down a little earlier.";
                text = F("You flew past {0:0} % of targets, by {1:0.0} degrees on average.", 100 * rate, mean);
            }
            else if (cls == FlickClass.Undershoot)
            {
                title = "Stopping short"; tip = "Commit to the full movement.";
                text = F("You stopped short of {0:0} % of targets, by {1:0.0} degrees on average.", 100 * rate, mean);
            }
            else
            {
                title = "Missing sideways"; tip = "Look at the target first, then move in one straight line.";
                text = F("On {0:0} % of targets the distance was right but you were {1:0.0} degrees off to the side.", 100 * rate, mean);
            }
            double severity = rate * 1.3;
            if (g != null)
            {
                title += " " + g.Name;
                text += F(" It happens mostly {0}: {1:0} % there, {2:0} % on the rest.", g.Name, 100 * g.Rate, 100 * g.Other);
                severity = Math.Max(severity, g.Rate * 0.9);
            }
            Add(a, id, severity, title, text + " " + tip);
        }

        /// <summary>A careful lower guess of the true rate (Wilson, 90 % two-sided).</summary>
        static double LowerBound(int k, int n)
        {
            const double z = 1.645;
            double p = (double)k / n, z2 = z * z;
            return (p + z2 / (2 * n) - z * Math.Sqrt(p * (1 - p) / n + z2 / (4.0 * n * n))) / (1 + z2 / n);
        }

        sealed class Group { public string Name; public double Rate, Other, Z; }

        /// <summary>Null unless one kind of flick is clearly worse than all others.</summary>
        static Group WorstGroup(List<FlickResult> fl, FlickClass cls)
        {
            List<double> dist = new List<double>();
            foreach (FlickResult f in fl) dist.Add(f.DistanceDeg);
            double mid = Analyzer.Median(dist);
            bool spread = dist[dist.Count * 9 / 10] > 1.8 * dist[dist.Count / 10];
            string[] dirs = { "", "to the right", "upwards", "to the left", "downwards" };
            string[] lens = { "", "on short flicks", "on long flicks" };
            Group best = null;
            for (int d = 0; d < 5; d++)
                for (int l = 0; l < (spread ? 3 : 1); l++)
                {
                    if (d == 0 && l == 0) continue;
                    int inN = 0, inK = 0, outN = 0, outK = 0;
                    foreach (FlickResult f in fl)
                    {
                        bool inside = (d == 0 || Quarter(f.DirectionDeg) == d)
                            && (l == 0 || (l == 1 ? f.DistanceDeg <= mid : f.DistanceDeg > mid));
                        bool bad = f.Class == cls;
                        if (inside) { inN++; if (bad) inK++; } else { outN++; if (bad) outK++; }
                    }
                    if (inN < MinGroup || outN < MinGroup) continue;
                    double r1 = (double)inK / inN, r2 = (double)outK / outN, r = (double)(inK + outK) / (inN + outN);
                    if (r1 - r2 < 0.25) continue;
                    double z = (r1 - r2) / Math.Sqrt(r * (1 - r) * (1.0 / inN + 1.0 / outN));
                    // Fourteen groups are tried for each kind of mistake, so the bar is well above the usual 2.
                    if (z < 3.2 || (best != null && z <= best.Z)) continue;
                    best = new Group();
                    best.Name = d == 0 ? lens[l] : l == 0 ? dirs[d] : lens[l] + " " + dirs[d];
                    best.Rate = r1; best.Other = r2; best.Z = z;
                }
            return best;
        }

        /// <summary>1 right, 2 up, 3 left, 4 down.</summary>
        static int Quarter(float deg) { return ((int)Math.Floor((deg + 45) / 90)) % 4 + 1; }

        static void Tracking(RunAnalysis a)
        {
            TrackingResult t = a.Tracking;
            if (t.OnTargetPct < 45)
                Add(a, "low_tracking", (65 - t.OnTargetPct) / 60, "Losing the target",
                    F("You were on the target {0:0} % of the time and {1:0.0} degrees away on average.", t.OnTargetPct, t.MeanErrorDeg));
            else if (t.OnTargetPct >= 70)
                Good(a, "on_target", "Sticky aim", F("You stayed on the target {0:0} % of the time.", t.OnTargetPct));

            if (t.LagMs > 90)
                Add(a, "tracking_lag", t.LagMs / 350, "You follow late",
                    F("Your aim follows the target {0:0} ms late and sits {1:0.0} degrees {2} it on average. "
                        + "Try to match its speed instead of chasing it.",
                        t.LagMs, Math.Abs(t.LeadBiasDeg), t.LeadBiasDeg < 0 ? "behind" : "ahead of"));
            else if (t.LeadBiasDeg > 0.5)
                Add(a, "tracking_ahead", t.LeadBiasDeg / 3, "You run ahead of the target",
                    F("Your aim sits {0:0.0} degrees in front of the moving target on average. Let it come to you.", t.LeadBiasDeg));

            if (t.ShakeDegS > 9)
                Add(a, "shaky_tracking", (t.ShakeDegS - 4) / 20, "Shaky tracking",
                    F("Your aim trembles at {0:0.0} degrees per second on top of the target's movement. "
                        + "Loosen your grip and use more of your arm.", t.ShakeDegS));
            else if (t.ShakeDegS > 0 && t.ShakeDegS < 4)
                Good(a, "steady_tracking", "Steady hand",
                    F("Very little tremble while tracking: {0:0.0} degrees per second.", t.ShakeDegS));

            if (t.TurnReactionMs > SlowMs)
                Add(a, "slow_turns", (t.TurnReactionMs - 240) / 300, "Late on direction changes",
                    F("When the target turns, you need {0:0} ms to turn with it. About 250 ms is a good goal, screen and mouse delay included.", t.TurnReactionMs));
        }
    }

    /// <summary>Which drills train which problem, best first.</summary>
    internal static class Remedies
    {
        public static string[] For(string findingId, string playedId)
        {
            Drill d = Drills.Get(playedId);
            bool scoped = d != null && d.Info.IsScoped, small = d != null && d.Info.Skill == Skill.Micro;
            switch (findingId)
            {
                case "overshoot":
                    return scoped ? List("scope_flick", "micro", "wide_flick")
                        : small ? List("micro", "micro_tiny", "peek") : List("wide_flick", "micro", "speed_single");
                case "undershoot":
                    return scoped ? List("scope_flick", "scope_quick", "flick_long")
                        : small ? List("micro", "peek", "wide_flick") : List("flick_long", "wide_flick", "speed_grid");
                case "off_axis": return List("flick_vertical", "wide_flick", "switch_wide");
                case "slow_reaction": if (d != null && d.Figure) return List("react_simple", "reflex", "react_peek");
                    return List("reflex", "react_simple", "peek");
                case "hesitation": return List("speed_single", "speed_grid", "reflex");
                case "many_corrections": return List("micro", "micro_tiny", "wide_flick");
                case "curved_path": return List("wide_flick", "flick_vertical", "flick_long");
                case "low_accuracy": return scoped ? List("scope_flick", "micro", "micro_tiny") : List("micro", "micro_tiny", "timing_strafe");
                case "false_start": return List("react_simple", "react_choice", "react_gonogo");
                case "wrong_target": return List("react_gonogo", "react_choice", "react_simple");
                case "step_early": case "step_again": case "step_late": case "step_slide": return List(playedId, "counter_strafe", "peek_out");
                case "room_open": case "room_wide": case "room_late": return List("rooms", "site_clear", "angle_hold");
                case "room_moving": return List("counter_strafe", "peek_out", "rooms");
                case "room_beside": return List("one_tap", "angle_hold", "rooms");
                case "step_beside": return List("one_tap", "micro", "counter_strafe");
                case "step_stay": case "step_out": return List("peek_out", "counter_strafe");
                case "spray_start": return List("one_tap", "range_easy", "spray_light");
                case "spray_high": case "spray_low": case "spray_side": case "spray_uneven": case "spray_short":
                    return d != null && d.Spray != null ? List(playedId, "spray_light", "track_smooth") : List("spray_light", "track_smooth", "spray_heavy");
                case "order_lost": return List("memory", "react_choice", "switch");
                case "order_slow": return List("switch", "memory", "speed_grid");
                case "peek_missed": return List("one_tap", "micro", "range_easy");
                case "flash_late": return List("react_simple", "react_peek", "flash");
                case "flash_far": case "flash_back": return List("flick_long", "wide_flick", "flash");
                case "flash_head": return List("one_tap", "range_easy", "micro");
                case "slow_turn": return List("flick_long", "wide_flick", "turn_around");
                case "peek_late": return List("react_simple", "speed_single", "reflex");
                case "one_side": return List("peek", "wide_flick", "react_peek");
                case "uneven_reaction": return List("react_simple", "reflex", "react_choice");
                case "crosshair_height": return List("angle_hold", "peek", "range_easy");
                case "vanished": return d != null && d.Info.Group == "Tactical" && d.Info.Id != "range_easy" ? List("range_easy", "reflex", "speed_single")
                    : List("speed_single", "reflex", "wide_flick");
                case "early_click": return List("timing_strafe", "timing_cross", "timing_arc");
                case "late_click": return List("timing_cross", "timing_strafe", "track_react");
                case "low_tracking": return scoped ? List("scope_track", "track_smooth", "track_strafe")
                    : List("track_smooth", "track_strafe", "track_close");
                case "tracking_lag": return List("track_smooth", "track_air", "track_strafe");
                case "tracking_ahead": return List("track_smooth", "track_react", "track_strafe");
                case "shaky_tracking": return List("track_smooth", "scope_track", "track_close");
                case "slow_turns": return List("track_react", "track_strafe", "track_close");
                default: return List(playedId ?? "wide_flick");
            }
        }

        static string[] List(params string[] ids) { return ids; }

        public static string First(string findingId, string playedId) { return For(findingId, playedId)[0]; }
    }
}
