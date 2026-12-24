// Tests for targets that peek out from behind walls.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectCover(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "cover: hidden shots miss, visible shots hit", CoverShots);
        Add(l, "cover: walls give nothing away", CoverSecrets);
        Add(l, "cover: reaction counts from the first visible part", CoverReaction);
        Add(l, "cover: run files, new and old", CoverFiles);
    }

    static readonly TargetShape[] Shapes = { TargetShape.Ball, TargetShape.Cube, TargetShape.Square };

    static void CoverShots()
    {
        LiveTarget[] live = new LiveTarget[1];
        Occluder[] walls = new Occluder[4];
        True(New("micro", 10, 1).GetOccluders(walls) == 0, "no walls in other drills");
        foreach (TargetShape shape in Shapes)
            foreach (double size in new double[] { 0.4, 1, 2.5 })
            {
                int left = 0, right = 0, hidden = 0;
                double worst = 0;
                RunOptions o = new RunOptions();
                o.Style.Shape = shape; o.Style.SizeScale = size;
                for (int seed = 0; seed < 4; seed++)
                {
                    IScenarioRun run = Scenarios.Create("peek", 60, seed, GameId.Valorant, o);
                    True(run.GetOccluders(walls) == 2 && run.GetOccluders(new Occluder[1]) == 1 && run.GetOccluders(null) == 0, "two walls");
                    Occluder[] two = { walls[0], walls[1] };
                    int id = -1, stage = 0;
                    double shown = 0;
                    List<double[]> firsts = new List<double[]>();
                    for (double t = 0.001; !run.Finished; t += 0.001)
                    {
                        run.Advance(t);
                        if (run.GetTargets(live) == 0) continue;
                        LiveTarget g = live[0];
                        if (g.Id != id)
                        {
                            id = g.Id; stage = 1;
                            True(!SimPlayer.Shows(g, two), "{0} x{1}: target {2} is visible at once", shape, size, id);
                            True(!run.OnClick(t, g.Yaw, g.Pitch), "{0}: hit through the wall", shape);
                            hidden++;
                        }
                        if (stage == 1 && SimPlayer.Shows(g, two)) { stage = 2; shown = t; firsts.Add(new double[] { id, t }); }
                        if (stage != 2) continue;
                        // Aim at the part next to the edge: behind the wall it misses, beside the wall it hits.
                        Occluder w = Math.Abs(g.Yaw - (two[0].YawLeft + two[0].YawRight) / 2) < Math.Abs(g.Yaw - (two[1].YawLeft + two[1].YawRight) / 2) ? two[0] : two[1];
                        bool atRight = g.Yaw > (w.YawLeft + w.YawRight) / 2;
                        double edge = atRight ? w.YawRight : w.YawLeft, inside = edge + (atRight ? -0.02 : 0.02), outside = edge + (atRight ? 0.02 : -0.02);
                        if (!Hit.Contains(shape, g.Yaw, g.Pitch, g.RadiusDeg, inside, g.Pitch) || !Hit.Contains(shape, g.Yaw, g.Pitch, g.RadiusDeg, outside, g.Pitch)) continue;
                        True(!run.OnClick(t, (float)inside, g.Pitch), "{0} x{1}: hit through the edge of the wall", shape, size);
                        True(run.OnClick(t, (float)outside, g.Pitch), "{0} x{1}: missed the visible part", shape, size);
                        stage = 0;
                        if (atRight) right++; else left++;
                    }
                    RunRecord r = run.Finish();
                    foreach (double[] f in firsts) worst = Math.Max(worst, Math.Abs(r.Targets[(int)f[0]].VisibleT - f[1]));
                }
                Note("{0} x{1}: {2} hidden shots missed, hits left {3}, right {4}, visible time off by at most {5:0.0} ms", shape, size, hidden, left, right, worst * 1000);
                True(left > 20 && right > 20, "both sides");
                True(worst < 0.008, "visible time off by {0}", worst);
            }
        // Left alone, a target comes out completely and goes back in.
        IScenarioRun calm = New("peek", 20, 3);
        calm.GetOccluders(walls);
        calm.Advance(20);
        foreach (TargetTrack t in calm.Finish().Targets)
        {
            if (t.EndT >= 20) continue;
            float y, p;
            t.PositionAt(t.SpawnT + 0.8, out y, out p);
            foreach (Occluder w in new Occluder[] { walls[0], walls[1] })
                True(y + t.RadiusDeg < w.YawLeft || y - t.RadiusDeg > w.YawRight, "still partly hidden at {0}", y);
            t.PositionAt(t.EndT, out y, out p);
            Near(y, t.Points[0].Yaw, 0.1, "back behind the wall");
        }
    }

    static void CoverSecrets()
    {
        int[] sides = new int[4];
        int repeats = 0, all = 0;
        Occluder[] first = new Occluder[2], now = new Occluder[2];
        LiveTarget[] live = new LiveTarget[1];
        for (int seed = 0; seed < 30; seed++)
        {
            IScenarioRun run = New("peek", 60, seed);
            run.GetOccluders(first);
            int id = -1, last = -1;
            for (double t = 0.01; !run.Finished; t += 0.01)
            {
                run.Advance(t);
                run.GetOccluders(now);
                True(now[0].Equals(first[0]) && now[1].Equals(first[1]), "a wall moved");
                if (run.GetTargets(live) == 0 || live[0].Id == id) continue;
                id = live[0].Id;
                Occluder w = live[0].Yaw < 0 ? first[0] : first[1];
                int side = (live[0].Yaw < 0 ? 0 : 2) + (live[0].Yaw > (w.YawLeft + w.YawRight) / 2 ? 1 : 0);
                sides[side]++; all++;
                if (side == last) repeats++;
                last = side;
            }
        }
        Note("{0} peeks: edges {1}, {2}, {3}, {4}", all, sides[0], sides[1], sides[2], sides[3]);
        foreach (int s in sides) Near((double)s / all, 0.25, 0.05, "share of an edge");
        True(repeats == 0, "the same edge twice in a row");
    }

    static void CoverReaction()
    {
        foreach (TargetShape shape in Shapes)
            foreach (double hz in new double[] { 125, 1000, 8000 })
            {
                int n = 0;
                double off = 0, reaction = 0, truth = 0;
                for (int seed = 0; seed < 5; seed++)
                {
                    RunOptions o = new RunOptions();
                    o.Style.Shape = shape;
                    SimPlayer p = new SimPlayer(40 + seed);
                    p.PollHz = hz;
                    RunRecord r = p.Play(Scenarios.Create("peek", 60, seed, GameId.Valorant, o));
                    Dictionary<int, SimTruth> by = new Dictionary<int, SimTruth>();
                    foreach (SimTruth t in p.Truth) by[t.TargetId] = t;
                    foreach (FlickResult f in Analyzer.Analyze(r).Flicks)
                    {
                        n++;
                        off += (f.MoveStartT - by[f.TargetId].MoveT) * 1000;
                        reaction += f.ReactionMs;
                        truth += (by[f.TargetId].MoveT - r.Targets[f.TargetId].VisibleT) * 1000;
                    }
                }
                Note("{0} at {1} Hz: {2} flicks, reaction {3:0} ms (true {4:0}), start off by {5:0.0} ms", shape, hz, n, reaction / n, truth / n, off / n);
                True(n > 80, "only {0} flicks", n);
                Near(reaction / n, 230, 15, "reaction");
                Near(off / n, 0, 12, "start of movement");
            }
    }

    static void CoverFiles()
    {
        string dir = Folder("cover");
        try
        {
            Store s = new Store(dir);
            RunRecord r = new SimPlayer(1).Play(New("peek", 30, 1));
            s.SaveRun(r);
            RunRecord q = s.LoadRun(r.Id);
            True(q != null && q.Occluders.Count == 2 && q.Targets[0].VisibleT > q.Targets[0].SpawnT, "walls and first visible moment are saved");
            Same(r, q, "peek run");
            True(Analyzer.Analyze(q).Score == Analyzer.Analyze(r).Score && Analyzer.Analyze(q).MedianReactionMs == Analyzer.Analyze(r).MedianReactionMs, "same analysis");

            File.WriteAllBytes(Path.Combine(dir, "runs", "roldpeek.run"), Convert.FromBase64String(OldRun));
            RunRecord old = s.LoadRun("roldpeek");
            True(old != null, "old run: {0}", string.Join("; ", s.LoadWarnings.ToArray()));
            True(old.Samples.Count == OldSamples && old.Targets.Count == OldTargets && old.Occluders.Count == 0, "old run lost something");
            foreach (TargetTrack t in old.Targets) True(t.VisibleT == t.SpawnT, "old targets were visible from the start");
            Near(Analyzer.Analyze(old).Score, OldScore, 0, "old score");
            s.SaveRun(old);
            Same(old, s.LoadRun("roldpeek"), "old run saved again");
        }
        finally { Directory.Delete(dir, true); }
    }
}
