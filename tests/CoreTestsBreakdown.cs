using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectBreakdown(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "breakdown: every throw and a single chance per smoke peek", PressureDrills);
        Add(l, "breakdown: signals, first shot, follow-up, head, late and unmatched shots", ImpactTimes);
        Add(l, "breakdown: charts use the scoring samples and preserve replay order", ChartTotals);
    }

    static void PressureDrills()
    {
        string dir = Folder("pressure");
        try
        {
            Store store = new Store(dir);
            for (int seed = 0; seed < 4; seed++)
            {
                IScenarioRun flash = New("flash_rush", 60, seed);
                int[] counts = new int[8];
                int pops = 0;
                for (int k = 1; !flash.Finished && k < 50000; k++)
                {
                    flash.Advance(k * 0.005);
                    LiveFlash f;
                    flash.GetFlash(out f);
                    if (f.Pops == pops) continue;
                    True(f.Pops == ++pops && !f.PoppedBehind, "rush has a real throw in front");
                    counts[(int)f.PoppedModel]++;
                }
                True(flash.Finished && flash.RoundsDone == 16 && pops == 16, "every throw goes off");
                foreach (int n in counts) True(n == 2, "each model appears twice");
                RunRecord r = Named(flash.Finish(), "rush" + seed);
                True(r.Flashes.Count == 16 && r.Targets.Count == 16, "one target per throw");
                for (int i = 0; i < 16; i++)
                {
                    TargetTrack t = r.Targets[i];
                    FlashTrack f = r.Flashes.Find(delegate(FlashTrack orb) { return orb.TargetId == t.Id; });
                    True(f != null && t.Kind != TargetState.Leave && t.VisibleT > f.PopT + 0.14 && t.VisibleT < f.PopT + 0.65, "fast follow-up");
                    if (i > 0) True(f.PopT - r.Flashes[i - 1].PopT >= Flash.Apart, "minimum time between pops");
                }
                store.SaveRun(r);
                RunRecord saved = store.LoadRun(r.Id);
                True(Analyzer.Analyze(saved).Flashes.Count == 16 && Scenarios.IsRanked(saved), "ranked rush survives saving");

                IScenarioRun smoke = New("smoke_tap", 60, seed);
                LiveTarget[] live = new LiveTarget[2];
                Occluder[] walls = new Occluder[1]; smoke.GetOccluders(walls);
                List<Occluder> cover = new List<Occluder>(walls);
                int shots = 0;
                for (int k = 1; !smoke.Finished && k < 50000; k++)
                {
                    double time = k * 0.005;
                    smoke.Advance(time);
                    if (smoke.GetTargets(live) == 0) continue;
                    if (Hit.Covered(cover, live[0].Yaw, live[0].Pitch)) continue;
                    True(!smoke.OnClick(time, 0, 0), "a shot at the centre of smoke misses");
                    True(smoke.RoundsDone == ++shots, "one miss and the peek is over");
                }
                True(shots == 20 && smoke.Finished, "twenty chances");
                RunRecord taps = Named(smoke.Finish(), "tap" + seed);
                store.SaveRun(taps); saved = store.LoadRun(taps.Id);
                True(saved.Occluders[0].Spherical && Scenarios.IsRanked(saved), "round smoke survives saving");
                RunAnalysis a = Analyzer.Analyze(saved);
                True(a.Peeks.Count == 20 && a.Shots == 20 && a.Hits == 0, "twenty counted misses");
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    static void ImpactTimes()
    {
        RunRecord r = new RunRecord { ScenarioId = "smoke", Duration = 5 };
        TargetTrack target = new TargetTrack { Id = 41, SpawnT = 0, GoT = 1, VisibleT = 1, RadiusDeg = 1, Body = true, EndT = 2 };
        target.Points.Add(new TargetPoint(1, 179, 0));
        target.Points.Add(new TargetPoint(2, 181, 0));
        r.Targets.Add(target);
        RunAnalysis a = new RunAnalysis();
        a.Peeks.Add(new PeekResult { TargetId = 41, End = TryEnd.Hit, HitMs = 1000, ReactionMs = 178, FromLeft = true });
        r.Clicks.Add(new ClickEvent { T = 1.5, TargetId = 41, Yaw = -178, Pitch = -1 });
        r.Clicks.Add(new ClickEvent { T = 2, TargetId = 41, Yaw = -179, Pitch = 0, Hit = true, Head = true });
        r.Clicks.Add(new ClickEvent { T = 2.01, TargetId = 41, Yaw = -179, Pitch = 0, Late = true });
        r.Clicks.Add(new ClickEvent { T = 3, TargetId = -1 });
        RunBreakdown v = new RunBreakdown(r, a);
        RunBreakdown.Attempt peek = v.Attempts[0];
        True(peek.Shots == 2 && !peek.FirstHit && peek.Hits == 1 && peek.FirstMs == 500 && peek.HitMs == 1000, "one follow-up");
        True(v.Impacts.Count == 3 && v.Unmapped == 1 && v.Impacts[1].Click.Head && !v.Impacts[2].Miss, "late and unmapped shots kept apart");
        Near(v.Impacts[0].X, 2, 1e-5, "continuous side across a yaw wrap");
        Near(v.Impacts[0].Y, -1, 1e-5, "vertical offset");
        Near(v.Impacts[1].Error, 0, 1e-5, "hit at the new centre");
        True(v.Impacts[0].Attempt == peek && peek.Replay == 0 && peek.ReactionMs == 178, "replay and measured movement");
        v.Attempts.Add(new RunBreakdown.Attempt());
        v.Attempts.Add(new RunBreakdown.Attempt { HitMs = 500 });
        Func<RunBreakdown.Attempt, double?> get = delegate(RunBreakdown.Attempt t) { return t.HitMs; };
        True(RunBreakdown.Quantile(v.Attempts, get, 0.5) == 750 && RunBreakdown.Quantile(v.Attempts, get, 0.9) == 950, "no invented zero for a lost target");
        True(v.Attempts[0] == peek && RunBreakdown.Quantile(new RunBreakdown.Attempt[0], get, 0.5) == null, "stable order and empty data");
    }

    static void ChartTotals()
    {
        foreach (ScenarioInfo info in Scenarios.All)
        {
            RunRecord r = PlayedBy(1, info.Id, 21);
            RunAnalysis a = Analyzer.Analyze(r);
            RunBreakdown v = new RunBreakdown(r, a);
            if (info.IsTracking)
            {
                int count = 0, hot = 0;
                foreach (TrackingWindows.Window w in v.Tracking.Parts) { count += w.Samples; hot += w.Hot; }
                True(count > 0, "tracking samples");
                Near(hot * 100.0 / count, a.AccuracyPct, 0.0001, info.Id);
                continue;
            }
            True(v.Impacts.Count + v.Unmapped == r.Clicks.Count, "every shot is accounted for in {0}", info.Id);
            int items = a.Rooms != null ? a.Rooms.Rooms.Count : a.Steps != null ? a.Steps.Rounds.Count
                : a.Peeks.Count > 0 ? a.Peeks.Count : a.Spray != null ? a.Spray.Sprays.Count : a.Sequences.Count > 0 ? a.Sequences.Count : a.Flicks.Count;
            if (items > 0) True(items == v.Attempts.Count, "{0} items in {1}, expected {2}", v.Attempts.Count, info.Id, items);
            for (int i = 0; i < items; i++)
                True(v.Attempts[i].Replay == i && v.Attempts[i].Ordinal == i + 1, "correct replay index in {0}", info.Id);
            if (info.IsPeek || info.IsFlash)
                foreach (RunBreakdown.Impact impact in v.Impacts)
                    if (impact.Attempt != null) True(impact.Click.TargetId == a.Peeks[impact.Attempt.Replay].TargetId, "correct peek id");
        }
    }
}
