// Shared types. Core, Platform, App and tests all build on these. C# 5 syntax only.
// Angles: degrees, yaw right positive and unwrapped, pitch up positive. Times: seconds from run start.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    public enum GameId { Valorant, CS2, Apex, Overwatch2, Fortnite, R6 }
    public enum Skill { Flicking, Micro, Switching, Tracking, Speed, Timing, Scoped, Reaction }
    public enum TargetShape { Ball, Cube, Square }
    public enum FlickClass { Clean, Overshoot, Undershoot, OffAxis }
    /// <summary>
    /// Normal: shoot it. Waiting: visible, but not yet, or not this one. Go: shoot now. Leave: do not shoot; it also has
    /// another shape than Go, for colour-blind players.
    /// </summary>
    public enum TargetState { Normal, Waiting, Go, Leave }
    /// <summary>
    /// How a round ended. TooSoon: a click before the target could be seen or shot, or so soon after that it was a guess.
    /// Missed: it was shot at, but never hit. TooLate: gone before any shot at it. Shot: the enemy fired first.
    /// Body: hit, but not on the head, in drills where only the head is a clean win. FightOver: another enemy of the same
    /// fight had already shot the player.
    /// </summary>
    public enum TryEnd { Hit, LeftAlone, TooSoon, WrongShot, Missed, TooLate, Shot, Body, FightOver }
    /// <summary>How a flash flies: low and close, a slow curve, or a high throw. Made by hand, not taken from a game.</summary>
    public enum FlashKind { Quick, Curve, High }
    public enum FlashModel { Kite, Shadow, Iris, Jelly, Shard, Ember, Capsule, Flare }
    /// <summary>
    /// How a drill is scored. Hits: 100 per hit, 25 off per miss. Tracking: 100 per second on the target. Count: 100 per
    /// target hit plus up to 99.9 for a short average time, so equal hits are told apart; see Scenarios.HitsFromScore. Points: up to 100 per round, half for the hit and half for speed, 25 off per miss. Reaction: 1000 minus
    /// the median in ms, 25 off per failed try.
    /// </summary>
    public enum ScoreRule { Hits, Tracking, Count, Points, Reaction }

    /// <summary>Aim direction after one mouse report.</summary>
    public struct AimSample
    {
        public double T;
        public float Yaw;
        public float Pitch;
        public AimSample(double t, float yaw, float pitch) { T = t; Yaw = yaw; Pitch = pitch; }
    }

    public struct ClickEvent
    {
        public double T;
        /// <summary>Where the shot went. That is the aim, but in spray drills (ScenarioInfo.IsSpray) the bullet, away from the aim by its place in the pattern.</summary>
        public float Yaw;
        public float Pitch;
        public bool Hit;
        /// <summary>Target that was hit, or the nearest one on a miss, or -1.</summary>
        public int TargetId;
        /// <summary>A hit on the head of a target with a body; false for all others.</summary>
        public bool Head;
        /// <summary>Fired after the enemy had already shot the player. It is no hit and no miss, it only shows how late the player was.</summary>
        public bool Late;
    }

    public struct TargetPoint
    {
        public double T;
        public float Yaw;
        public float Pitch;
        public TargetPoint(double t, float yaw, float pitch) { T = t; Yaw = yaw; Pitch = pitch; }
    }

    /// <summary>How targets look and behave. The player can change all of it and save it as a preset.</summary>
    public class TargetStyle
    {
        public string Name = "Default";
        public TargetShape Shape = TargetShape.Ball;
        /// <summary>1 = the drill's own size, 0.4..2.5.</summary>
        public double SizeScale = 1;
        /// <summary>1 = the drill's own speed, 0.4..2.5.</summary>
        public double SpeedScale = 1;
        /// <summary>#RRGGBB.</summary>
        public string Color = "#E8EAED";
        public string HotColor = "#1E7D64";
        public bool Outline;
        public string OutlineColor = "#000000";
        /// <summary>Only runs with the drill's own size and speed count for the leaderboard; look does not matter.</summary>
        public bool ChangesDifficulty { get { return Math.Abs(SizeScale - 1) > 1e-6 || Math.Abs(SpeedScale - 1) > 1e-6; } }
    }

    /// <summary>Everything the player can choose for one run.</summary>
    public class RunOptions
    {
        public TargetStyle Style = new TargetStyle();
        /// <summary>Null = hipfire only, otherwise an optic id of the current game.</summary>
        public string OpticId;
        /// <summary>The drill gets harder or easier while playing, to hold about 80 % success.</summary>
        public bool Adaptive;
        /// <summary>Starting difficulty of an adaptive run; 1 = the drill's own.</summary>
        public double StartDifficulty = 1;
        /// <summary>Enemies don't shoot back. Runs of drills in which they would are then not ranked.</summary>
        public bool HoldFire;
    }

    /// <summary>
    /// Cover in front of all targets. Walls use angular bounds. Smoke uses a circular silhouette on the view sphere.
    /// </summary>
    public struct Occluder
    {
        public float YawLeft, YawRight, PitchBottom, PitchTop;
        public bool Spherical;
        public double CentreYaw { get { return (YawLeft + (double)YawRight) * 0.5; } }
        public double CentrePitch { get { return (PitchBottom + (double)PitchTop) * 0.5; } }
        public double Radius { get { return (PitchTop - (double)PitchBottom) * 0.5; } }
    }

    /// <summary>Movement keys, as bits. Which key on the keyboard is which is up to the player, see AppSettings.MoveKeys.</summary>
    public static class MoveKeys
    {
        public const int Left = 1, Right = 2, Forward = 4, Back = 8, Walk = 16, All = 31;
    }

    /// <summary>From this moment on exactly these movement keys were held.</summary>
    public struct KeyPress
    {
        public double T;
        public int Keys;
    }

    public struct ScopeEvent
    {
        public double T;
        public bool On;
    }

    /// <summary>One target's whole life. A static target has exactly one point.</summary>
    public class TargetTrack
    {
        public int Id;
        public double SpawnT;
        /// <summary>
        /// First moment any part can be seen, body included. Later than SpawnT only for targets that start behind a wall.
        /// </summary>
        public double VisibleT;
        /// <summary>When a waiting target asked to be shot; it may have been gone by then. Otherwise equal to SpawnT.</summary>
        public double GoT;
        /// <summary>What it is once GoT has passed. Waiting = one of the others in a choice, never lit.</summary>
        public TargetState Kind;
        public TargetState StateAt(double t) { return t < GoT ? TargetState.Waiting : Kind; }
        /// <summary>Kill or despawn time; the run's end if it was still alive.</summary>
        public double EndT;
        public bool Killed;
        /// <summary>When it shot the player, 0 = never. The round is lost then; it stays a moment to measure how late the player was.</summary>
        public double ShotT;
        /// <summary>Ball: angular radius. Cube and Square: angle from the centre to the middle of an edge, seen head-on.</summary>
        public float RadiusDeg;
        public TargetShape Shape;
        /// <summary>The shape is a head and a body hangs below it, see Hit.OnBody.</summary>
        public bool Body;
        public List<TargetPoint> Points = new List<TargetPoint>();

        /// <summary>Position at time t, linear between points, clamped at both ends.</summary>
        public void PositionAt(double t, out float yaw, out float pitch) { At(Points, t, out yaw, out pitch); }

        internal static void At(List<TargetPoint> Points, double t, out float yaw, out float pitch)
        {
            int n = Points.Count;
            if (n == 0) { yaw = 0; pitch = 0; return; }
            if (n == 1 || t <= Points[0].T) { yaw = Points[0].Yaw; pitch = Points[0].Pitch; return; }
            if (t >= Points[n - 1].T) { yaw = Points[n - 1].Yaw; pitch = Points[n - 1].Pitch; return; }
            int lo = 0, hi = n - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (Points[mid].T <= t) lo = mid; else hi = mid;
            }
            double span = Points[hi].T - Points[lo].T;
            float f = span <= 0 ? 0f : (float)((t - Points[lo].T) / span);
            yaw = Points[lo].Yaw + (Points[hi].Yaw - Points[lo].Yaw) * f;
            pitch = Points[lo].Pitch + (Points[hi].Pitch - Points[lo].Pitch) * f;
        }
    }

    /// <summary>One flying flash. It belongs to the round of the target with this id.</summary>
    public class FlashTrack
    {
        public int TargetId;
        public FlashKind Kind;
        /// <summary>When it began to fly, and when it went off; PopT 0 = the round was over before that.</summary>
        public double SpawnT, PopT;
        /// <summary>Angle between view and orb at that moment, and how long the player was blind.</summary>
        public float AngleDeg, BlindS;
        public List<TargetPoint> Points = new List<TargetPoint>();
        public void PositionAt(double t, out float yaw, out float pitch) { TargetTrack.At(Points, t, out yaw, out pitch); }
    }

    /// <summary>The flash as the renderer needs it.</summary>
    public struct LiveFlash
    {
        /// <summary>A projectile is in the air. Walls can hide it.</summary>
        public bool Flying, Hidden;
        public double UntilPop;
        /// <summary>Last detonation, retained even after a new projectile has spawned.</summary>
        public bool PoppedBehind;
        public float PopYaw, BlindSeconds;
        public FlashModel Model, PoppedModel;
        public float Yaw, Pitch;
        /// <summary>Two earlier positions for the curved light trail.</summary>
        public float TrailYaw, TrailPitch, MidYaw, MidPitch;
        /// <summary>0..1: progress from spawning to the pop.</summary>
        public float Fuse;
        /// <summary>0..1: how much of the view the last flash still covers. Changes softly, once up and once down.</summary>
        public double Cover;
        /// <summary>Flashes that went off so far, for the sound.</summary>
        public int Pops;
    }

    /// <summary>Everything recorded in one run. Enough to replay and re-analyse it later.</summary>
    public class RunRecord
    {
        public string Id;
        public string ProfileId;
        public string ScenarioId;
        /// <summary>"train", "balanced", "sens" or "refine".</summary>
        public string Mode;
        public DateTime StartedUtc;
        public double Duration;
        public int Seed;
        public GameId Game;
        public double Dpi;
        public double Sens;
        public double Cm360;
        public double MonitorHz;
        public double PollingHz;
        /// <summary>Null when the run was hipfire only.</summary>
        public string OpticId;
        /// <summary>Degrees per count while scoped, divided by the hipfire value.</summary>
        public double ScopeSensRatio = 1;
        public double SizeScale = 1;
        public double SpeedScale = 1;
        public bool Adaptive;
        /// <summary>Difficulty reached at the end of an adaptive run.</summary>
        public double EndDifficulty = 1;
        /// <summary>RunOptions.HoldFire.</summary>
        public bool HoldFire;
        /// <summary>Finished rounds in drills that end by count (ScenarioInfo.Rounds), otherwise 0.</summary>
        public int Rounds;
        /// <summary>Which rules the drill had, where they have changed. Flash dodge: Flash.Rules, 0 = the times before that. Sprays: Pattern.Rules. Walking: WalkRun.Rules and RoomsRun.Rules.</summary>
        public int Rules;
        public List<ScopeEvent> Scope = new List<ScopeEvent>();
        /// <summary>Walking drills: every change of the movement keys. The way follows from them, see WalkPath.</summary>
        public List<KeyPress> Keys = new List<KeyPress>();
        /// <summary>Walls. They stand still for the whole run.</summary>
        public List<Occluder> Occluders = new List<Occluder>();
        public List<FlashTrack> Flashes = new List<FlashTrack>();
        public List<AimSample> Samples = new List<AimSample>();
        public List<ClickEvent> Clicks = new List<ClickEvent>();
        public List<TargetTrack> Targets = new List<TargetTrack>();
    }

    public class FlickResult
    {
        public int TargetId;
        public double StartT;
        public double MoveStartT;
        public double PrimaryEndT;
        public double EndT;
        public float StartYaw, StartPitch;
        public float TargetYaw, TargetPitch;
        public float TargetRadius;
        public float DistanceDeg;
        /// <summary>Direction of the target from the start: 0 right, 90 up, 180 left, 270 down.</summary>
        public float DirectionDeg;
        public FlickClass Class;
        /// <summary>Signed error at the end of the primary movement along the axis; positive = too far.</summary>
        public float AlongErrorDeg;
        /// <summary>Signed error across the axis; positive = left of the direction of travel.</summary>
        public float AcrossErrorDeg;
        public float ReactionMs;
        public float PrimaryMs;
        public float CorrectionMs;
        /// <summary>Time on the target before the shot that hit it.</summary>
        public float HesitationMs;
        public float TotalMs;
        public float PeakSpeedDegS;
        public int Corrections;
        /// <summary>Straight distance divided by travelled distance, 0..1.</summary>
        public float PathEfficiency;
        public float ClickErrorDeg;
        public int Misses;
        public bool Killed;
    }

    public class TrackingResult
    {
        public float OnTargetPct;
        public float MeanErrorDeg;
        /// <summary>Positive = the aim follows this many ms late.</summary>
        public float LagMs;
        /// <summary>Positive = aim sits ahead of the moving target, in degrees.</summary>
        public float LeadBiasDeg;
        public float ShakeDegS;
        public float TurnReactionMs;
    }

    /// <summary>
    /// Result of a drill that ends by count. All times are from the moment the target could be shot until the hit, and
    /// include the delay of monitor and mouse. 0 without a hit.
    /// </summary>
    public class RoundsResult
    {
        /// <summary>Finished rounds, and how many of them were won: hit, or rightly left alone.</summary>
        public int Played, Won;
        /// <summary>Targets that were hit.</summary>
        public int Hit;
        public float MedianMs, BestMs, AverageMs;
        /// <summary>Standard deviation; 0 with fewer than two hits.</summary>
        public float SpreadMs;
        /// <summary>Rounds lost by clicking before the signal, or so soon after it that it was a guess.</summary>
        public int FalseStarts;
        /// <summary>Targets to leave alone: how many there were, and how many were shot.</summary>
        public int LeaveShown, WrongShots;
        /// <summary>Targets that were gone, or in a duel shot first, before the hit.</summary>
        public int TooLate;
        public int BestStreak;
        /// <summary>Those of TooLate that were shot at in time, but not hit.</summary>
        public int Missed;
        /// <summary>Those of TooLate in which the enemy shot the player.</summary>
        public int ShotFirst;
        /// <summary>Median of how much later the player's own shot came in those rounds; 0 = it never came.</summary>
        public float LateMs;
        /// <summary>Targets with a body: hits on the head.</summary>
        public int Heads;
        /// <summary>
        /// Targets with a body: median from the first visible part to the first movement or click that answers it, and how many
        /// that is taken from. A hand that was already moving gives no value. 0 with fewer than five.
        /// </summary>
        public float ReactionMs;
        public int ReactionCount;
        /// <summary>Hits on the body in drills where only the head is a clean win. They are not in Hit or Won.</summary>
        public int Bodies;
        /// <summary>Drills with fights (ScenarioInfo.Fight): fights played, and those in which nobody shot the player.</summary>
        public int Fights, FightsWon;
        /// <summary>Enemies the player never got to, because the fight was already lost. They are in no other number but Played.</summary>
        public int OverBefore;
        /// <summary>Median time to hit by the side they came from. Both 0 unless the difference is clear.</summary>
        public float LeftMs, RightMs;
    }

    /// <summary>One held trigger in a spray drill. X, Y: where each bullet went, in degrees right of and above the middle of the target.</summary>
    public class SprayResult
    {
        public int TargetId, Fired, Hits;
        public double StartT, EndT;
        public List<float> X = new List<float>(30), Y = new List<float>(30);
    }

    /// <summary>
    /// All sprays of a run on top of each other. Arrays have one place for each bullet of the magazine. Off = where it went on
    /// average, Hand = where the crosshair was, both from the middle of the target; Pattern = where it goes without any pull.
    /// </summary>
    public class SpraySummary
    {
        /// <summary>The first bullets are counted on their own: they say how the spray started, the others how it was held.</summary>
        public const int First = 5;
        public int Magazine, Fired;
        public double PerMinute;
        public float RadiusDeg;
        public int[] Shots, Hits;
        public float[] OffX, OffY, HandX, HandY, PatternX, PatternY;
        public int FirstShots, FirstHits, RestShots, RestHits;
        /// <summary>Sprays that ended before the magazine was empty.</summary>
        public int LetGo;
        /// <summary>How much of the recoil was pulled back, up/down and to the sides. 100 = exactly.</summary>
        public float PullPct, SidePct;
        /// <summary>The worst stretch: from this bullet to that one (counted from 1, 0 = none) they were this far off on average.</summary>
        public int DriftFrom, DriftTo;
        public float DriftX, DriftY;
        public List<SprayResult> Sprays = new List<SprayResult>();
    }

    /// <summary>One round of a walking drill, seen from the first shot in it. Times are seconds of the run, 0 = never.</summary>
    public class StepResult
    {
        public int TargetId;
        public TryEnd End;
        /// <summary>Which way the player ran, or to which side they stepped out.</summary>
        public bool ToRight;
        /// <summary>The target lit up, or the enemy could be seen, in the last peek of the round.</summary>
        public double GoT;
        /// <summary>The key was let go, the player stood, the first shot, the first hit, and the end.</summary>
        public double BrakeT, StillT, ShotT, HitT, EndT;
        /// <summary>The opposite key was used to stop.</summary>
        public bool Counter;
        /// <summary>At the first shot, in metres per second. Moving: too fast for an exact shot.</summary>
        public float Speed;
        public bool Moving, FirstHit;
        /// <summary>The player had already stood and was moving again.</summary>
        public bool Again;
        /// <summary>First shot: how long the player had been standing; below 0: how much too early it came. 0 when Again.</summary>
        public float SlackMs;
        /// <summary>peek_out: from the hit until the player was behind the wall. 0 without both.</summary>
        public float BackMs;
    }

    public class StepSummary
    {
        public List<StepResult> Rounds = new List<StepResult>();
        /// <summary>Rounds with a shot. Of those first shots: too early, moving again, and standing but beside the target.</summary>
        public int Shots, Early, Again, Beside;
        /// <summary>Times the player stopped, and how often with the opposite key.</summary>
        public int Stops, Counter;
        /// <summary>Medians: standing before the shot, too early by, from letting go until standing, from the hit to cover.</summary>
        public float LateMs, EarlyMs, StopMs, BackMs;
        public int Standing { get { return Shots - Early - Again; } }
    }

    /// <summary>Clear the rooms: where a corner is, seen when coming in.</summary>
    public enum CornerPlace { Left, Right, Box, Wall }

    /// <summary>One place in a room where somebody could have stood. Times are seconds of the run, 0 = never.</summary>
    public class CornerResult
    {
        public CornerPlace Place;
        /// <summary>Metres, as LiveWalk.</summary>
        public double X, Z;
        /// <summary>The enemy stood here.</summary>
        public bool Enemy;
        /// <summary>It came into view, and the player looked at it.</summary>
        public double OpenT, SeenT;
        /// <summary>Never looked at, or only after more than a second. A late look after Wide does not count here.</summary>
        public bool LeftOpen;
        /// <summary>It came into view while another corner in view was not checked yet: the step was too wide.</summary>
        public bool Wide;
    }

    public class RoomResult
    {
        public int TargetId;
        public TryEnd End;
        /// <summary>The door opened, the enemy came into view for the last time, the first shot at them, and the end.</summary>
        public double StartT, ViewT, ShotT, EndT;
        /// <summary>At the first shot: too fast for an exact one.</summary>
        public bool Moving;
        public bool FirstHit;
        public List<CornerResult> Corners = new List<CornerResult>();
    }

    public class RoomSummary
    {
        public List<RoomResult> Rooms = new List<RoomResult>();
        /// <summary>Corners that came into view and could be judged; of those, left open and opened together with another one.</summary>
        public int Corners, LeftOpen, Wide;
        /// <summary>The same for every CornerPlace.</summary>
        public int[] At = new int[4], OpenAt = new int[4], WideAt = new int[4];
        /// <summary>Rooms with a shot at the enemy, and those with the first one while moving.</summary>
        public int Shots, Moving;
        /// <summary>Median from a corner coming into view until the player looked at it.</summary>
        public float LookMs;
    }

    /// <summary>One sequence of the memory drill. Its targets are RunRecord.Targets[First] and the ones after it, in the right order.</summary>
    public class SequenceResult
    {
        public int First, Length;
        /// <summary>Hit in the right order before the end.</summary>
        public int Done;
        /// <summary>Hit: all of them. WrongShot: another one was next. Missed or TooLate: no hit in time.</summary>
        public TryEnd End;
        /// <summary>WrongShot: the place in the order of the one that was shot, from 0; otherwise -1.</summary>
        public int Instead = -1;
        /// <summary>First light, the moment they may be shot, and the end.</summary>
        public double StartT, GoT, EndT;
    }

    /// <summary>One round against a target with a body that peeks out from behind a wall.</summary>
    public class PeekResult
    {
        public int TargetId;
        public TryEnd End;
        public bool FromLeft;
        /// <summary>Only for hits.</summary>
        public bool Head;
        /// <summary>From the first visible part to the hit, 0 without one.</summary>
        public float HitMs;
        /// <summary>End == Shot: how long after the enemy's shot the player would have hit, 0 = not at all.</summary>
        public float LateMs;
        /// <summary>From the first visible part to the first movement or click that answers it, 0 = not measured.</summary>
        public float ReactionMs;
    }

    /// <summary>One round of the flash drill. Times in milliseconds.</summary>
    public class FlashResult
    {
        public int TargetId;
        public TryEnd End;
        /// <summary>Some rounds have no flash and some no enemy, so that nobody learns a rhythm.</summary>
        public bool HasFlash, HasEnemy;
        /// <summary>It went off behind a wall and could not blind.</summary>
        public bool Behind;
        public FlashKind Kind;
        /// <summary>The view turned away by at least 30 degrees, and how far at most.</summary>
        public bool Turned;
        public float TurnDeg;
        /// <summary>Between view and orb when it went off.</summary>
        public float AngleDeg;
        /// <summary>Only when Turned: how long before the flash the view was safe; below 0 = that much too late.</summary>
        public float AwayMs;
        public float BlindMs;
        /// <summary>Part of the blind interval that overlapped the visible enemy.</summary>
        public float EnemyBlindMs;
        /// <summary>From the flash until the view was back at the gap, 0 = not measured.</summary>
        public float BackMs;
        /// <summary>From the first visible part of the enemy to the hit on the head, 0 without one.</summary>
        public float HeadMs;
        public float LateMs;
        /// <summary>Crosshair above (+) or below (-) the head when the player looked at the gap again and the enemy was there.</summary>
        public float HeightDeg;
    }

    /// <summary>Only throws with an uncovered detonation count towards the dodge rate.</summary>
    public sealed class ThrowSummary
    {
        public int Count, Dodged;
        public double TotalBlindMs;
        public int WorstRound = -1;
    }

    /// <summary>All flashes of a run together. The crosshair height is in PlacementHeightDeg.</summary>
    public class FlashSummary
    {
        public readonly ThrowSummary[] ByKind = { new ThrowSummary(), new ThrowSummary(), new ThrowSummary() };
        /// <summary>Flashes that could blind, how many of them hardly did, and those behind a wall.</summary>
        public int Flashes, Dodged, Behind;
        /// <summary>Average over Flashes.</summary>
        public float BlindMs;
        /// <summary>Medians over the rounds in which the player turned away; Turns = how many those were.</summary>
        public float AwayMs, TurnDeg;
        public int Turns;
        public float BackMs;
        /// <summary>Finding id of the one thing to work on, null when nothing stands out.</summary>
        public string Focus;
    }

    /// <summary>One mistake or strength, in words the player reads.</summary>
    public class Finding
    {
        /// <summary>Stable key such as "overshoot", "undershoot", "slow_reaction", "shaky_tracking".</summary>
        public string Id;
        /// <summary>0 = fine, 1 = the biggest possible problem. Findings are sorted by this, highest first.</summary>
        public float Severity;
        public string Title;
        public string Detail;
        public string TrainScenarioId;
        public bool IsStrength;
    }

    public class RunAnalysis
    {
        public string RunId;
        public string ScenarioId;
        /// <summary>Leaderboard score of the scenario, higher is better.</summary>
        public double Score;
        /// <summary>0..100, comparable between scenarios.</summary>
        public double SkillScore;
        public int Kills;
        public int Shots;
        public int Hits;
        public float AccuracyPct;
        public float OvershootPct, UndershootPct, CleanPct, OffAxisPct;
        public float MeanAlongErrorDeg;
        public float MedianReactionMs, MedianTotalMs, MedianPeakSpeed, MeanCorrections;
        /// <summary>Null in drills that end by time.</summary>
        public RoundsResult Rounds;
        /// <summary>One for each round of a drill with enemies (ScenarioInfo.IsPeek or IsFlash), otherwise empty. Such drills have no Flicks.</summary>
        public List<PeekResult> Peeks = new List<PeekResult>();
        /// <summary>One for each round of the flash drill (ScenarioInfo.IsFlash), otherwise empty and Flash is null.</summary>
        public List<FlashResult> Flashes = new List<FlashResult>();
        public FlashSummary Flash;
        /// <summary>Only for walking drills with left and right (ScenarioInfo.Walk == 1), otherwise null.</summary>
        public StepSummary Steps;
        /// <summary>Only for the drill with rooms (ScenarioInfo.Walk == 2) and only for runs with the rules of today, otherwise null.</summary>
        public RoomSummary Rooms;
        /// <summary>Only for spray drills (ScenarioInfo.IsSpray), otherwise null.</summary>
        public SpraySummary Spray;
        /// <summary>One for each finished sequence of the memory drill, otherwise empty.</summary>
        public List<SequenceResult> Sequences = new List<SequenceResult>();
        /// <summary>
        /// Crosshair placement, in drills where all targets are at head height: medians of the distance from the aim to the
        /// middle of the target when it appeared, of its up/down part, and of the same with a sign (positive = too high).
        /// </summary>
        public float PlacementDeg, PlacementHeightDeg, PlacementUpDeg;
        /// <summary>Targets behind the three numbers above; 0 = not measured.</summary>
        public int PlacementCount;
        /// <summary>Null in scenarios without tracking.</summary>
        public TrackingResult Tracking;
        public List<FlickResult> Flicks = new List<FlickResult>();
        public List<Finding> Findings = new List<Finding>();
    }

    /// <summary>The small summary kept for every run, used for graphs and the leaderboard.</summary>
    public class RunSummary
    {
        public string RunId;
        public string ScenarioId;
        public string Mode;
        public DateTime StartedUtc;
        public double Duration;
        public double Cm360;
        public bool Ranked;
        /// <summary>RunRecord.Rules.</summary>
        public int Rules;
        /// <summary>A try of that day's challenge: days since 1970-01-01, UTC. 0 = none. See DailyLog.</summary>
        public int Day;
        public string OpticId;
        public double EndDifficulty = 1;
        public double Score;
        public double SkillScore;
        public float AccuracyPct;
        public float OvershootPct, UndershootPct, CleanPct, OffAxisPct;
        public float MedianReactionMs, MedianTotalMs, MedianPeakSpeed;
        public float OnTargetPct, LagMs, ShakeDegS;
        /// <summary>From RoundsResult; all 0 in drills that end by time.</summary>
        public int Rounds, Won, FalseStarts, WrongShots, Heads, ShotFirst;
        public float MedianMs, BestMs, AverageMs, SpreadMs;
        /// <summary>From FlashSummary; all 0 in other drills.</summary>
        public int Flashes, Dodged;
        /// <summary>Spray drills: the first bullets of every spray, and those of them that hit.</summary>
        public int FirstShots, FirstHits;
        /// <summary>Walking drills: rounds with a shot, and those in which the player stood at the first one.</summary>
        public int StepShots, StillShots;
        /// <summary>From RoomSummary; all 0 in other drills.</summary>
        public int Corners, LeftOpen, WideCorners;
        public float BlindMs, AwayMs, BackMs;
        /// <summary>From RunAnalysis; 0 when PlacementCount is 0.</summary>
        public float PlacementDeg, PlacementHeightDeg, PlacementUpDeg;
        public int PlacementCount;
    }

    /// <summary>
    /// What a round of the sensitivity finder is made of, each 0..100 on a fixed scale (SensScore.cs says which), higher
    /// is better, -1 = not measured. Which parts count how much depends on the game.
    /// </summary>
    public class SensParts
    {
        /// <summary>Flicks: time for the difficulty, targets hit with the first shot, how close the first movement ends.</summary>
        public float Speed = -1, FirstShot = -1, Landing = -1;
        /// <summary>Flicks: flying past and stopping short in balance, few and quick corrections, straight, even.</summary>
        public float Balance = -1, Corrections = -1, Straight = -1, Steady = -1;
        /// <summary>Tracking: time on target, distance, delay, shaking, reaction to turns.</summary>
        public float OnTarget = -1, TrackError = -1, Lag = -1, Shake = -1, Turns = -1;
        /// <summary>Head line only: how well the aim stays at its height.</summary>
        public float Line = -1;
    }

    /// <summary>One scenario, over all tested sensitivities.</summary>
    public class SensAspect
    {
        /// <summary>As in SensScenarios.cs; Name is "Wide flicks".</summary>
        public string Id, Name;
        public bool Follows;
        /// <summary>Share of the whole score in this game, percent.</summary>
        public double Weight;
        /// <summary>Average score per tested value, fastest first, every test moved to the common level. NaN = not played there.</summary>
        public double[] Cm = new double[0], Score = new double[0];
        /// <summary>What it is made of at each of those values.</summary>
        public SensParts[] Parts = new SensParts[0];
        public double[] Counts;
        /// <summary>This part (in the order of SensScore.List) counts in the score of this scenario.</summary>
        public bool Uses(int part) { return Counts[part] > 0; }
        /// <summary>Rounds it was played in.</summary>
        public int Rounds;
        /// <summary>Its scores alone show a best value or range. Otherwise the three numbers are 0 and nothing may be said.</summary>
        public bool Clear;
        public double BestCm360, LowCm360, HighCm360;
        /// <summary>Clear, but still getting better at the edge: the best value may lie further out.</summary>
        public bool Edge;
        /// <summary>-1 = clearly gets better towards faster than all the others together want it, 1 = towards slower, 0 = no clear difference.</summary>
        public int Pull;
        /// <summary>How uncertain the best value still is, 0..1, and how surely it disagrees, as Student's t. For choosing what to play next.</summary>
        public double Open, Against;
    }

    /// <summary>The parts of one scenario in a round of the sensitivity finder. Id as in SensScenarios.cs.</summary>
    public class SensSection
    {
        public string Id;
        public SensParts Parts;
    }

    /// <summary>One scored round of the sensitivity finder.</summary>
    public class SensPoint
    {
        public DateTime WhenUtc;
        public double Cm360;
        /// <summary>0..100.</summary>
        public double Score;
        public float OvershootPct;
        public float UndershootPct;
        /// <summary>Null in points from before the parts existed. Those are never mixed with newer ones.</summary>
        public SensParts Parts;
        /// <summary>"sens" or "refine", and the game whose weights made the score.</summary>
        public string Mode;
        public GameId Game;
        /// <summary>Same scale as Score, only from flicks below 8 and above 18 degrees; 0 = too few.</summary>
        public float SmallScore, WideScore;
        /// <summary>Average time of the first movement of flicks above 18 degrees, and unsteady aim speed while tracking; 0 = not measured.</summary>
        public float WideMs, ShakeDegS;
        /// <summary>One for each scenario played. Null in points from before the scenarios existed; those are never mixed with newer ones.</summary>
        public List<SensSection> Sections;
        /// <summary>The run's seed, which says to which round of which test it belongs (SensTestPlan.Where). 0 in older points.</summary>
        public int Seed;
    }

    /// <summary>Everything measured at one tested sensitivity, averaged over its rounds.</summary>
    public class SensStep
    {
        public double Cm360;
        public int Rounds;
        public double Score;
        /// <summary>Null when only old points without parts are left.</summary>
        public SensParts Parts;
        public float OvershootPct, UndershootPct, WideMs, ShakeDegS;
    }

    public class SensResult
    {
        /// <summary>One entry per tested sensitivity, fastest first, for a chart. Never null.</summary>
        public List<SensStep> Steps = new List<SensStep>();
        /// <summary>Up to three reasons for the choice and up to two against it, strongest first. Never null.</summary>
        public List<string> Reasons = new List<string>(), Against = new List<string>();
        /// <summary>What each scenario says on its own, in a fixed order. Empty with points from before the scenarios existed.</summary>
        public List<SensAspect> Aspects = new List<SensAspect>();
        /// <summary>
        /// Small corrections (wrist) and wide flicks (arm) clearly want different values. BestCm360 is the compromise.
        /// </summary>
        public bool Split;
        /// <summary>Only when Split, otherwise 0.</summary>
        public double SmallBestCm360, WideBestCm360;
        /// <summary>The sentence about it, which is also the end of Explanation. Empty when not Split.</summary>
        public string SplitNote = "";
        public bool HasResult;
        public double BestCm360;
        public double LowCm360;
        public double HighCm360;
        /// <summary>0..1.</summary>
        public double Confidence;
        /// <summary>True when the differences were too small to matter, so the current value is kept.</summary>
        public bool Flat;
        /// <summary>The current value is already in the best range and practically as good as BestCm360.</summary>
        public bool Fine;
        public string Explanation;
    }

    public class Profile
    {
        public string Id;
        public string Name;
        public DateTime CreatedUtc;
        public GameId Game = GameId.Valorant;
        public double Dpi = 800;
        public double Sens = 0.4;
        /// <summary>Set only once the player has entered their own values.</summary>
        public bool SettingsConfirmed;
        public bool BalancedTestDone;
        public List<RunSummary> History = new List<RunSummary>();
        public List<SensPoint> SensPoints = new List<SensPoint>();
        public TargetStyle Style = new TargetStyle();
        public List<TargetStyle> StylePresets = new List<TargetStyle>();
        /// <summary>The game's own scoped / ADS sensitivity setting, by optic id.</summary>
        public Dictionary<string, double> ScopeSens = new Dictionary<string, double>();
        /// <summary>Training programme the player picked, or null.</summary>
        public string ProgramId;
        /// <summary>Only runs after this moment count for the programme.</summary>
        public DateTime ProgramStartedUtc;
        public List<OwnDrill> OwnDrills = new List<OwnDrill>();
    }

    /// <summary>A drill the player made or got from a friend. The id holds all its numbers, see OwnDrills.cs.</summary>
    public class OwnDrill
    {
        public string Id;
        public string Name;
    }

    public class LeaderboardRow
    {
        public string ProfileId;
        public string Name;
        public double Score;
        public float AccuracyPct;
        public DateTime WhenUtc;
        /// <summary>Came in through a score code, not from a profile on this PC.</summary>
        public bool Imported;
    }

    /// <summary>A live target as the renderer needs it.</summary>
    public struct LiveTarget
    {
        public int Id;
        public float Yaw;
        public float Pitch;
        public float RadiusDeg;
        /// <summary>Tracking: the aim is on it now. Memory drill (ScenarioInfo.Sequences): it is lit up to be remembered.</summary>
        public bool Hot;
        public TargetShape Shape;
        public TargetState State;
        /// <summary>The shape is a head and a body hangs below it.</summary>
        public bool Body;
        /// <summary>Body: from the head down to the floor in half heads, for figures that are not 8 m away. 0 = 8 m.</summary>
        public float Tall;
        /// <summary>Clear the rooms: the place in metres, as LiveWalk.</summary>
        public double X, Z;
    }

    /// <summary>Walking drills: where the player stands, for the camera, and what to do next.</summary>
    public struct LiveWalk
    {
        /// <summary>Actual movement speed in metres per second and the current walk modifier.</summary>
        public double Speed;
        public bool Walking;
        /// <summary>Running footfalls so far, measured from distance travelled after wall collisions.</summary>
        public int Footfalls;
        /// <summary>Metres from the start; X to the right, Z forward.</summary>
        public double X, Z;
        /// <summary>A shot right now would be exact.</summary>
        public bool Exact;
        /// <summary>-1 left, 1 right: the way to run, to step out, or back behind the wall after the hit. 0 = none.</summary>
        public int Arrow;
        /// <summary>The last round that ended was lost with a shot while moving.</summary>
        public bool MovedShot;
        /// <summary>Clear the rooms, otherwise null: the walls. Doors from Shut on and below Open are open, all others closed.</summary>
        public RoomPlan Plan;
        public int Shut, Open;
    }

    /// <summary>A bullet hole of a spray drill.</summary>
    public struct BulletMark
    {
        public double T; // Shot time on the same clock as the recorded click.
        public float Yaw, Pitch;
        public bool Hit;
    }

    public class ScenarioInfo
    {
        public string Id;
        public string Name;
        public string Blurb;
        public Skill Skill;
        /// <summary>Ranked length. With Rounds above 0 only the usual length, for plans; the run ends by count.</summary>
        public double DefaultSeconds;
        /// <summary>
        /// 0 = the drill ends by time. Otherwise it ends after this many rounds, whatever length was asked for, and is ranked
        /// when all of them were played. RunRecord.Duration is then the time it took and is not compared.
        /// </summary>
        public int Rounds;
        /// <summary>Heading for lists: the skill's name, "Tactical", "Situations", or "Warm-up".</summary>
        public string Group;
        public ScoreRule ScoreRule;
        /// <summary>RunOptions.Adaptive works here: all drills that end by time, and those that end by count and allow it.</summary>
        public bool CanAdapt;
        /// <summary>Enemies with head and body peek out from behind walls; see RunAnalysis.Peeks.</summary>
        public bool IsPeek;
        /// <summary>Above 0: Rounds are enemies, and this many of them come in each fight. One shot from any of them ends the fight.</summary>
        public int Fight;
        /// <summary>Above 0: the run ends with this many lost rounds, long before Rounds, which is only a cap. The score is how far it went.</summary>
        public int Lives;
        /// <summary>Some of the figures are friends (TargetState.Leave): other colour, other head, a mark above it.</summary>
        public bool HasFriends;
        /// <summary>The only wall is a cloud of smoke. Shots into it hit nothing, like into a wall.</summary>
        public bool IsSmoke;
        /// <summary>
        /// Hold the button and pull against the recoil. Rounds are bullets, Magazine of them in every spray. One spray ends when
        /// the magazine is empty or the button is let go; bullets that were not fired count as not hit. See RunAnalysis.Spray.
        /// </summary>
        public bool IsSpray { get { return Magazine > 0; } }
        public int Magazine;
        /// <summary>Movement keys: 0 = none, 1 = left and right, 2 = all four, in rooms (LiveWalk.Plan). The player walks, and only shots while standing are exact.</summary>
        public int Walk;
        /// <summary>
        /// Above 0: the memory drill. Targets light up one after the other and are then hit in that order. Rounds are the
        /// targets of all sequences together; see RunAnalysis.Sequences. GetTargets lists them in the right order: never show it.
        /// </summary>
        public int Sequences;
        /// <summary>No walls: enemies appear beside and behind the player. Show a mark on their side while they are out of view.</summary>
        public bool IsBehind;
        /// <summary>Enemies here shoot back unless RunOptions.HoldFire is set.</summary>
        public bool ShootsBack;
        /// <summary>Flashes fly in: show the note for sensitive eyes before it. See RunAnalysis.Flashes.</summary>
        public bool IsFlash;
        /// <summary>No honest ranked score is higher. Imports and the online leaderboard use it.</summary>
        public double MaxScore;
        public bool IsTracking;
        /// <summary>Right mouse button scopes in; needs an optic.</summary>
        public bool IsScoped;
        /// <summary>Gentle drill for warming up; never ranked.</summary>
        public bool IsWarmup;
    }

    /// <summary>
    /// A running scenario. Same seed and same input give the same record.
    /// Order per frame: OnMouse / OnClick for each report in time order, then Advance(now).
    /// </summary>
    public interface IScenarioRun
    {
        ScenarioInfo Info { get; }
        /// <summary>What is being played right now: a round of the sensitivity test changes between scenarios. Otherwise the same as Info.</summary>
        ScenarioInfo Current { get; }
        /// <summary>Drills that end by count: the longest it can take. Show RoundsDone of Info.Rounds instead.</summary>
        double Duration { get; }
        /// <summary>Always 0 in drills that end by time.</summary>
        int RoundsDone { get; }
        /// <summary>How long the last finished round took until the hit, in milliseconds. 0 before the first one and when it was lost.</summary>
        double LastMs { get; }
        /// <summary>How the last finished round ended; only meaningful when RoundsDone is above 0.</summary>
        TryEnd LastEnd { get; }
        /// <summary>LastEnd == Shot: how much later than the enemy the player's shot came, in milliseconds; 0 = it never came.</summary>
        double LastLateMs { get; }
        /// <summary>When an enemy last shot the player, -1 = not yet.</summary>
        double ShotAt { get; }
        bool Finished { get; }
        /// <summary>
        /// Live score for the corner of the screen. Reaction drills show it from the first hit on, although a finished run needs five of them.
        /// </summary>
        double LiveScore { get; }
        /// <summary>Fills the buffer and returns how many targets are alive. Allocates nothing.</summary>
        int GetTargets(LiveTarget[] buffer);
        /// <summary>
        /// Fills the buffer with the walls and returns how many there are, 0 in most drills. Allocates nothing. Draw them after
        /// the targets: GetTargets also returns targets that are still hidden.
        /// </summary>
        int GetOccluders(Occluder[] buffer);
        /// <summary>The flash in the air and how much of the view the last one covers. All 0 in other drills. Allocates nothing.</summary>
        void GetFlash(out LiveFlash flash);
        void OnMouse(double t, float yaw, float pitch);
        /// <summary>Returns true on a hit.</summary>
        bool OnClick(double t, float yaw, float pitch);
        /// <summary>For immediate feedback on a successful click.</summary>
        bool LastHitHead { get; }
        /// <summary>Walking drills: the movement keys that are held now (MoveKeys), in time order with the mouse. 0 on a pause.</summary>
        void OnKeys(double t, int keys);
        /// <summary>All 0 in drills without walking. Allocates nothing.</summary>
        void GetWalk(out LiveWalk walk);
        /// <summary>The left button was let go. Only spray drills need it; call it on a pause too.</summary>
        void OnRelease(double t);
        /// <summary>Spray drills: the holes of the current or last spray, oldest first. Allocates nothing. 0 in other drills.</summary>
        int GetMarks(BulletMark[] buffer);
        /// <summary>Spray drills: bullets fired and bullets that hit so far, also those between two calls of OnClick. Otherwise 0.</summary>
        int BulletsFired { get; }
        int BulletsHit { get; }
        void OnScope(double t, bool on);
        /// <summary>Current difficulty; stays 1 unless the run is adaptive.</summary>
        double Difficulty { get; }
        void Advance(double t);
        /// <summary>The record so far; the caller fills in profile, game and hardware fields.</summary>
        RunRecord Finish();
    }
}
