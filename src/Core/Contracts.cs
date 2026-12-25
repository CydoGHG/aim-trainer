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
    /// Body: hit, but not on the head, in drills where only the head is a clean win.
    /// </summary>
    public enum TryEnd { Hit, LeftAlone, TooSoon, WrongShot, Missed, TooLate, Shot, Body }
    /// <summary>How a flash flies: low and close, a slow curve, or a high throw. Made by hand, not taken from a game.</summary>
    public enum FlashKind { Quick, Curve, High }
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
    /// A wall in front of all targets: every direction with yaw and pitch inside these limits, in degrees. The same shape
    /// that Draw3D.Occluder draws.
    /// </summary>
    public struct Occluder
    {
        public float YawLeft, YawRight, PitchBottom, PitchTop;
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
        /// <summary>An orb is in the air; walls can hide it.</summary>
        public bool Flying;
        public float Yaw, Pitch;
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
        public List<ScopeEvent> Scope = new List<ScopeEvent>();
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
        /// <summary>Median time to hit by the side they came from. Both 0 unless the difference is clear.</summary>
        public float LeftMs, RightMs;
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
        /// <summary>From the flash until the view was back at the gap, 0 = not measured.</summary>
        public float BackMs;
        /// <summary>From the first visible part of the enemy to the hit on the head, 0 without one.</summary>
        public float HeadMs;
        public float LateMs;
        /// <summary>Crosshair above (+) or below (-) the head when the player looked at the gap again and the enemy was there.</summary>
        public float HeightDeg;
    }

    /// <summary>All flashes of a run together. The crosshair height is in PlacementHeightDeg.</summary>
    public class FlashSummary
    {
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
        /// <summary>Tracking only: the aim is on it now.</summary>
        public bool Hot;
        public TargetShape Shape;
        public TargetState State;
        /// <summary>The shape is a head and a body hangs below it.</summary>
        public bool Body;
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
        void OnScope(double t, bool on);
        /// <summary>Current difficulty; stays 1 unless the run is adaptive.</summary>
        double Difficulty { get; }
        void Advance(double t);
        /// <summary>The record so far; the caller fills in profile, game and hardware fields.</summary>
        RunRecord Finish();
    }
}
