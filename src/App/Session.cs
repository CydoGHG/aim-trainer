// One run without a window: turns mouse reports into aim, feeds the scenario in time order and keeps the run clock.
// The play screen, the self test and the made-up demo data all go through this code.
using System;
using AimTrainer.Core;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    /// <summary>What to play.</summary>
    public class PlaySpec
    {
        public string ScenarioId;
        public double Seconds;
        public int Seed;
        /// <summary>"train", "balanced", "sens", "refine" or "warmup".</summary>
        public string Mode = "train";
        public RunOptions Options = new RunOptions();
        /// <summary>0 = the player's own sensitivity.</summary>
        public double Cm360;
        /// <summary>"3 of 6", or null for a single run.</summary>
        public string Step;
        /// <summary>Sensitivity test: no score, so nothing hints at how a value is doing.</summary>
        public bool Blind;
        /// <summary>Skip the start panel and go straight to the countdown.</summary>
        public bool AutoStart;
        /// <summary>Id of the training session step this run belongs to, or null.</summary>
        public string PlanStep;
    }

    public sealed class RunSession
    {
        public readonly IScenarioRun Run;
        public readonly PlaySpec Spec;
        public readonly LiveTarget[] Targets = new LiveTarget[16];
        public int TargetCount;
        /// <summary>Walls the targets hide behind, in peeking drills.</summary>
        public readonly Occluder[] Covers = new Occluder[16];
        public int CoverCount;
        public LiveFlash Flash;
        public double Yaw, Pitch;
        public bool Scoped;
        public double Now;
        public int Hits, Misses;
        /// <summary>Set by Process when a click hit or missed; the screen reads and clears them.</summary>
        public bool HitNow, MissNow;

        readonly double degPerCount, scopedDegPerCount;
        readonly bool scopeToggle, canScope;
        readonly RunRecord fields = new RunRecord();
        long start, pausedAt;
        bool running;

        public RunSession(PlaySpec spec, Profile p, bool scopeToggle, double monitorHz)
        {
            Spec = spec;
            this.scopeToggle = scopeToggle;
            GameId game = p.Game;
            ScenarioInfo info = Scenarios.Get(spec.ScenarioId);
            RunOptions o = spec.Options;
            if (info != null && info.IsScoped && Optics.Get(game, o.OpticId) == null) o.OpticId = Optics.For(game)[0].Id;
            Run = Scenarios.Create(spec.ScenarioId, spec.Seconds, spec.Seed, game, o);
            canScope = Optics.Get(game, o.OpticId) != null;
            double ratio = canScope ? Optics.SensRatio(game, o.OpticId, ScopeSetting(p, o.OpticId)) : 1;
            degPerCount = spec.Cm360 > 0 ? 360.0 / (spec.Cm360 / 2.54 * p.Dpi) : Games.DegPerCount(game, p.Sens);
            scopedDegPerCount = degPerCount * ratio;
            fields.ProfileId = p.Id;
            fields.Mode = spec.Mode;
            fields.Game = game;
            fields.Dpi = p.Dpi;
            fields.Sens = spec.Cm360 > 0 ? Games.SensFromCm360(game, spec.Cm360, p.Dpi) : p.Sens;
            fields.Cm360 = spec.Cm360 > 0 ? spec.Cm360 : Games.Cm360(game, p.Sens, p.Dpi);
            fields.MonitorHz = monitorHz;
            fields.ScopeSensRatio = ratio;
            fields.StartedUtc = DateTime.UtcNow;
            TargetCount = Run.GetTargets(Targets);
            CoverCount = Run.GetOccluders(Covers);
            Run.GetFlash(out Flash);
        }

        /// <summary>Scoped sensitivities depend on the game, so they are stored as "Valorant_marshal".</summary>
        public static string ScopeKey(GameId game, string optic) { return game + "_" + optic; }

        public static double ScopeSetting(Profile p, string optic)
        {
            double v;
            if (optic != null && p.ScopeSens.TryGetValue(ScopeKey(p.Game, optic), out v)) return v;
            OpticInfo o = Optics.Get(p.Game, optic);
            return o == null ? 1 : o.SettingDefault;
        }

        /// <summary>True when a wall is in front of the middle of this target; of one with a body, in front of all of it.</summary>
        public bool Hidden(int target)
        {
            LiveTarget t = Targets[target];
            double wide = t.Body ? Hit.BodyReach(t.Pitch, t.RadiusDeg) : 0;
            for (int i = 0; i < CoverCount; i++)
                if (t.Yaw - wide > Covers[i].YawLeft && t.Yaw + wide < Covers[i].YawRight && t.Pitch > Covers[i].PitchBottom && t.Pitch < Covers[i].PitchTop) return true;
            return false;
        }
        public bool AllHidden
        {
            get { for (int i = 0; i < TargetCount; i++) if (!Hidden(i)) return false; return CoverCount > 0; }
        }

        public double DegPerCountNow { get { return Scoped ? scopedDegPerCount : degPerCount; } }
        public bool Running { get { return running; } }
        public bool Finished { get { return Run.Finished; } }
        public double TimeLeft { get { return Math.Max(0, Run.Duration - Now); } }

        /// <summary>Starts, or goes on after a pause. Paused time does not count.</summary>
        public void Start(long qpc)
        {
            if (running) return;
            start = Now <= 0 && pausedAt == 0 ? qpc : start + (qpc - pausedAt);
            running = true;
        }

        public void Pause(long qpc)
        {
            if (!running) return;
            Advance(qpc);
            if (Scoped && !scopeToggle) { Scoped = false; Run.OnScope(Now, false); }
            pausedAt = qpc;
            running = false;
        }

        /// <summary>One mouse report, in the order it arrived. Allocates nothing.</summary>
        public void Process(ref InputEvent e)
        {
            if (!running) return;
            double t = Clock.Seconds(e.Qpc - start);
            if (t < 0) return;
            if (e.Dx != 0 || e.Dy != 0)
            {
                double k = Scoped ? scopedDegPerCount : degPerCount;
                Yaw += e.Dx * k;
                Pitch -= e.Dy * k;
                if (Pitch > 89) Pitch = 89; else if (Pitch < -89) Pitch = -89;
                Run.OnMouse(t, (float)Yaw, (float)Pitch);
            }
            if (e.Buttons == 0) return;
            if (canScope)
            {
                bool on = Scoped;
                if ((e.Buttons & InputEvent.RightDown) != 0) on = !scopeToggle || !Scoped;
                if ((e.Buttons & InputEvent.RightUp) != 0 && !scopeToggle) on = false;
                if (on != Scoped) { Scoped = on; Run.OnScope(t, on); }
            }
            if ((e.Buttons & InputEvent.LeftDown) != 0 && !Run.Finished && !Run.Info.IsTracking)
            {
                if (Run.OnClick(t, (float)Yaw, (float)Pitch)) { Hits++; HitNow = true; }
                else { Misses++; MissNow = true; }
            }
        }

        public void Advance(long qpc)
        {
            if (!running) return;
            double t = Clock.Seconds(qpc - start);
            if (t > Now) Now = t;
            Run.Advance(Now);
            TargetCount = Run.GetTargets(Targets);
            CoverCount = Run.GetOccluders(Covers);
            Run.GetFlash(out Flash);
        }

        public RunRecord Finish(double pollingHz)
        {
            RunRecord r = Run.Finish();
            r.ProfileId = fields.ProfileId;
            r.Mode = fields.Mode;
            r.StartedUtc = fields.StartedUtc;
            r.Game = fields.Game;
            r.Dpi = fields.Dpi;
            r.Sens = fields.Sens;
            r.Cm360 = fields.Cm360;
            r.MonitorHz = fields.MonitorHz;
            r.PollingHz = pollingHz;
            r.ScopeSensRatio = fields.ScopeSensRatio;
            if (string.IsNullOrEmpty(r.Id)) r.Id = Guid.NewGuid().ToString("N");
            return r;
        }
    }
}
