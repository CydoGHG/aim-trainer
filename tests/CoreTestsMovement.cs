// The shape of flicks: hands whose arcs are known, because they were drawn that way.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectMovement(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "movement: known arcs come back", KnownArcs);
        Add(l, "movement: up stays up in every direction", ArcSides);
        Add(l, "movement: one bent direction, one bent distance", OneBent);
        Add(l, "movement: speed, stops, length, evenness", MoveNumbers);
        Add(l, "movement: straight and noisy says nothing", NoFalseArcs);
        Add(l, "movement: a bend is a problem only when it costs", BendCost);
        Add(l, "movement: drills, moving targets, tiny and old runs", MoveDrills);
    }

    /// <summary>Draws every report of a run by itself, independent of the drills and of the other made-up player.</summary>
    sealed class Bender
    {
        /// <summary>Distance and direction (0 right, 90 up) -> bend as a share of the distance; up positive, right for upright flicks.</summary>
        public Func<double, double, double> Arc = delegate { return 0; };
        /// <summary>1 = largest in the middle; below, earlier.</summary>
        public double Early = 1;
        public double Vary = 0.02, Miss = 0.4, Tremble = 0.03;
        /// <summary>Extra seconds for a bend of 100 %, and extra chance to miss.</summary>
        public double Slow, Wrong;
        public double StopShare, StopSecs = 0.08, UpShare = 0.5, Hz = 1000, MinDist = 6, MaxDist = 34;
        public List<double> Bends = new List<double>();

        public RunRecord Play(int flicks, int seed)
        {
            Random g = new Random(seed);
            RunRecord r = new RunRecord();
            r.Id = "bend" + seed; r.ScenarioId = "wide_flick"; r.Mode = "train"; r.StartedUtc = Noon; r.PollingHz = Hz; r.Cm360 = 43;
            double x = 0, y = 0, t = 0.2, step = 1 / Hz;
            for (int i = 0; i < flicks; i++)
            {
                double d, dir, tx, ty;
                do
                {
                    d = MinDist + (MaxDist - MinDist) * g.NextDouble(); dir = 360 * g.NextDouble();
                    tx = x + d * Math.Cos(dir * Math.PI / 180); ty = y + d * Math.Sin(dir * Math.PI / 180);
                } while (Math.Abs(tx) > 45 || Math.Abs(ty) > 25);
                // Seen from the middle height of the screen one degree is one degree; the analysis works in the same flat picture.
                double cos = Math.Cos(ty * Math.PI / 180);
                TargetTrack k = new TargetTrack();
                k.Id = i; k.SpawnT = k.VisibleT = k.GoT = t; k.RadiusDeg = 1.1f; k.Killed = true;
                k.Points.Add(new TargetPoint(t, (float)tx, (float)ty));
                double sx = x, sy = y, wx = (tx - sx) * cos, wy = ty - sy, way = Math.Sqrt(wx * wx + wy * wy), real = Math.Atan2(wy, wx) * 180 / Math.PI;
                if (real < 0) real += 360;
                bool upright = Math.Abs(real - 90) < 22.5 || Math.Abs(real - 270) < 22.5;
                double bend = Arc(way, real) + Vary * Gauss(g);
                Bends.Add(bend);
                double nx = -wy, ny = wx;                                   // left of the way, as long as the way
                if (upright ? nx < 0 : ny < 0) { nx = -nx; ny = -ny; }
                double ex = Miss * Gauss(g), ey = Miss * Gauss(g);          // where the first movement ends, beside the middle
                double t0 = t + 0.2 + 0.03 * g.NextDouble(), move = 0.13 + 0.003 * way + Slow * Math.Abs(bend) * (0.6 + 0.8 * g.NextDouble());
                bool stops = g.NextDouble() < StopShare;
                double stop = stops ? StopSecs : 0, t1 = t0 + move + stop, t2 = t1 + 0.12, end = t2 + 0.08;
                double p1 = 6 * g.NextDouble(), p2 = 6 * g.NextDouble();
                if (g.NextDouble() < 0.1 + Wrong * Math.Abs(bend)) { ClickEvent m = new ClickEvent(); m.T = t1 + 0.02; m.Yaw = (float)x; m.Pitch = (float)y; m.TargetId = i; r.Clicks.Add(m); }
                for (; t < end; t += step)
                {
                    double q = (t - t0) / move;
                    if (stops && q > 0.5) q = 0.5 + Math.Max(0, q - 0.5 - stop / move);     // stands still halfway in time
                    double s = stops ? (q < 0.5 ? 0.6 * Way(q * 2) : 0.6 + 0.4 * Way(q * 2 - 1)) : Way(q), c = Jerk01((t - t1) / 0.12);
                    double h = bend * Math.Sin(Math.PI * Math.Pow(s, Early));
                    double px = wx * s + nx * h + ex * s * (1 - c), py = wy * s + ny * h + ey * s * (1 - c);
                    x = Round(sx + (px + Tremble * Math.Sin(55 * t + p1)) / cos); y = Round(sy + py + Tremble * Math.Sin(61 * t + p2));
                    r.Samples.Add(new AimSample(t, (float)x, (float)y));
                }
                ClickEvent hit = new ClickEvent(); hit.T = t; hit.Yaw = (float)x; hit.Pitch = (float)y; hit.Hit = true; hit.TargetId = i;
                r.Clicks.Add(hit);
                k.EndT = t;
                r.Targets.Add(k);
                t += step;
            }
            r.Duration = t;
            return r;
        }

        static double Round(double v) { return Math.Round(v / 0.0133) * 0.0133; }
        static double Jerk01(double q) { q = Math.Max(0, Math.Min(1, q)); return q * q * q * (10 - 15 * q + 6 * q * q); }
        double Way(double q) { return Jerk01(UpShare == 0.5 ? q : Math.Pow(Math.Max(0, Math.Min(1, q)), Math.Log(0.5) / Math.Log(UpShare))); }

        public MovementResult Read(int flicks, int seed)
        {
            RunRecord r = Play(flicks, seed);
            return Movement.Analyze(new MoveRun[] { Movement.Read(r, Analyzer.Analyze(r)) });
        }
    }

    static string Said(MovementResult r)
    {
        List<string> l = new List<string>();
        foreach (MoveFinding f in r.Findings) l.Add((f.Costs ? "! " : "") + f.Title + ". " + f.Detail);
        return string.Join(" | ", l.ToArray());
    }

    static void KnownArcs()
    {
        foreach (double hz in new double[] { 125, 1000, 4000 })
            foreach (double bow in new double[] { -0.15, -0.06, 0.03, 0.09, 0.2 })
                foreach (double early in new double[] { 0.6, 1 })
                {
                    Bender b = new Bender(); b.Hz = hz; b.Early = early; b.Miss = 0.2;
                    b.Arc = delegate { return bow; };
                    MovementResult r = b.Read(120, 5);
                    double at = Math.Pow(0.5, 1 / early), first = Math.Atan(bow * Math.Sin(Math.PI * Math.Pow(0.1, early)) / 0.1) * 180 / Math.PI;
                    True(r.Count >= 110, "{0} of 120 used", r.Count);
                    Near(r.All.Bow, bow, 0.012, S("bow {0} at {1} Hz, early {2}", bow, hz, early));
                    if (Math.Abs(bow) >= 0.06) Near(r.All.BowAt, at, 0.06, "where it is largest");
                    if (hz >= 1000) Near(r.All.StartDeg, first, 2.5, S("first direction, bow {0}, early {1}", bow, early));
                    True(r.All.Clear == Math.Abs(bow) >= 0.04, "clear: {0} for {1}", r.All.Clear, bow);
                    if (hz == 1000 && early == 1) Note("true {0:0.00}: bow {1:0.000}, largest at {2:0.00}, first direction {3:0.0} (true {4:0.0}), length {5:0.000}", bow, r.All.Bow, r.All.BowAt, r.All.StartDeg, first, r.Length);
                }
    }

    static void ArcSides()
    {
        // Up on the screen everywhere; to the right for upright flicks.
        Bender b = new Bender(); b.Arc = delegate { return 0.1; };
        MovementResult r = b.Read(500, 8);
        for (int i = 0; i < 8; i++) { True(r.Directions[i].Count >= 25, "count"); Near(r.Directions[i].Bow, 0.1, 0.015, "direction " + i); }
        for (int i = 0; i < 3; i++) Near(r.Distances[i].Bow, 0.1, 0.015, "distance " + i);
        // Seen by hand: a flick to the left whose way runs above the line is a bend upwards.
        RunRecord run = new Bender().Play(1, 1);
        run.Samples.Clear(); run.Clicks.Clear();
        TargetTrack k = run.Targets[0]; k.Points[0] = new TargetPoint(0, -20, 0); k.SpawnT = k.VisibleT = k.GoT = 0; k.EndT = run.Duration = 0.6;
        for (int i = 0; i < 600; i++) { double q = Math.Max(0, Math.Min(1, (i - 200) / 200.0)); q = q * q * (3 - 2 * q); run.Samples.Add(new AimSample(i * 0.001, (float)(-20 * q), (float)(2 * Math.Sin(Math.PI * q)))); }
        MoveRun m = Movement.Read(run, Analyzer.Analyze(run));
        True(m.Moves.Count == 1 && m.Moves[0].Sector == 4 && Math.Abs(m.Moves[0].Bend - 0.1) < 0.01, "left and up");
    }

    static void OneBent()
    {
        int right = 0, said = 0;
        const int n = 30;
        string text = "";
        for (int i = 0; i < n; i++)
        {
            Bender b = new Bender();
            b.Arc = delegate(double d, double dir) { return Math.Abs(dir - 135) < 22.5 ? -0.09 : 0; };
            MovementResult r = b.Read(200, 50 + i);
            said += r.Findings.Count;
            if (r.Findings.Exists(delegate(MoveFinding f) { return f.Title == "Flicks to the upper left bow downwards"; })) { right++; text = Said(r); }
        }
        Note("only the upper left bends: found in {0} of {1} runs, {2} statements in all. {3}", right, n, said, text);
        True(right >= n - 2 && said <= right + 1, "one direction");
        right = said = 0;
        for (int i = 0; i < n; i++)
        {
            Bender b = new Bender();
            b.Arc = delegate(double d, double dir) { return d > 18 ? 0.09 : 0; };
            MovementResult r = b.Read(160, 90 + i);
            Near(r.Distances[0].Bow, 0, 0.03, "short"); Near(r.Distances[2].Bow, 0.09, 0.02, "wide");
            if (r.Findings.Exists(delegate(MoveFinding f) { return f.Title == "Wide flicks bow upwards"; })) { right++; text = Said(r); }
        }
        Note("only wide flicks bend: said so in {0} of {1} runs. {2}", right, n, text);
        True(right >= n - 2, "one distance");
    }

    static void MoveNumbers()
    {
        Bender b = new Bender(); b.UpShare = 0.4; b.Miss = 0.2; b.Tremble = 0;
        MovementResult r = b.Read(150, 3);
        Note("plain hand: {0:0} ms up, {1:0} ms down, {2:0.00} peaks, stops in {3:0} %, length {4:0.000}, corrections {5:0.0} %, spread {6:0.0} %", r.UpMs, r.DownMs, r.Peaks, 100 * r.PauseShare, r.Length, 100 * r.CorrectionShare, 100 * r.Spread);
        Near(r.UpMs / (r.UpMs + r.DownMs), 0.4, 0.05, "peak in time");
        Near(r.UpMs + r.DownMs, 1000 * (0.13 + 0.003 * 18), 25, "time of the first movement");
        True(r.PauseShare < 0.1 && r.Length < 1.06, "a plain hand");
        double sd = 0;
        foreach (double v in b.Bends) sd += v * v / b.Bends.Count;
        // An arc of height h is h / sqrt 2 away on average; half of all dice lie within 0.67 of their spread.
        Near(r.Spread, 0.6745 * Math.Sqrt(sd) / Math.Sqrt(2), 0.003, "evenness");
        b = new Bender(); b.StopShare = 0.5; b.MinDist = 15;
        MovementResult s = b.Read(200, 4);
        Note("stops halfway in every second flick for 80 ms: found in {0:0} %, {1:0} ms, {2:0.00} peaks", 100 * s.PauseShare, s.PauseMs, s.Peaks);
        Near(s.PauseShare, 0.5, 0.12, "stops"); True(s.PauseMs > 60 && s.PauseMs < 130 && s.Peaks > r.Peaks + 0.3, "stop length and peaks");
        // Half an ellipse-like arc: the length of a sine of height b over 1, integrated by hand
        b = new Bender(); b.Vary = 0; b.Miss = 0.05; b.Tremble = 0; b.Arc = delegate { return 0.2; };
        double len = 0;
        for (int i = 0; i < 1000; i++) { double c = 0.2 * Math.PI * Math.Cos(Math.PI * (i + 0.5) / 1000); len += Math.Sqrt(1 + c * c) / 1000; }
        Near(b.Read(100, 5).Length, len, 0.02, "length of a known arc");
        Bender wild = new Bender(); wild.Vary = 0.08;
        True(wild.Read(150, 6).Spread > 2.5 * r.Spread, "an uneven hand");
    }

    static void NoFalseArcs()
    {
        int runs = 0, said = 0, costs = 0;
        string text = "";
        foreach (double vary in new double[] { 0.02, 0.06, 0.12 })
            for (int i = 0; i < 75; i++)
            {
                Bender b = new Bender(); b.Vary = vary; b.Miss = 0.8; b.Tremble = 0.06;
                MovementResult r = b.Read(i % 3 == 0 ? 25 : i % 3 == 1 ? 60 : 200, 1000 + i);
                runs++; if (r.Findings.Count > 0) { said++; text = Said(r); }
                if (r.Findings.Exists(delegate(MoveFinding f) { return f.Costs; })) costs++;
            }
        Note("straight on average, noisy: {0} of {1} results say something, {2} call it a problem. {3}", said, runs, costs, text);
        True(said <= 3 && costs == 0, "false arcs");
        // The other made-up player: straight, with overshoots, stops and trembling, in the real drills
        said = runs = 0;
        foreach (string id in new string[] { "wide_flick", "flick_vertical", "flick_long", "micro", "switch", "speed_grid", "speed_single", "range_easy", "scope_flick" })
            for (int i = 0; i < 12; i++)
            {
                SimPlayer p = new SimPlayer(i); p.Over = 0.3; p.Under = 0.2; p.Off = 0.15; p.HandTremorDeg = 0.05; p.StopShort = 0.2;
                RunRecord r = p.Play(New(id, 60, i));
                MovementResult m = Movement.Analyze(new MoveRun[] { Movement.Read(r, Analyzer.Analyze(r)) });
                runs++; if (m.Findings.Count > 0) { said++; text = id + ": " + Said(m); }
            }
        Note("straight in nine real drills: {0} of {1} say something. {2}", said, runs, said > 0 ? text : "");
        True(said <= 1, "false arcs in drills");
    }

    static void BendCost()
    {
        int free = 0, slow = 0, miss = 0;
        const int n = 30;
        string a = "", c = "", d = "";
        for (int i = 0; i < n; i++)
        {
            Bender b = new Bender(); b.Arc = delegate { return 0.09; }; b.Vary = 0.04;
            MovementResult r = b.Read(200, 300 + i);
            True(r.All.Clear, "clear bend");
            a = Said(r);
            if (r.Findings.Exists(delegate(MoveFinding f) { return f.Costs || f.TrainScenarioId != null; })) free++;
            b = new Bender(); b.Arc = delegate { return 0.09; }; b.Vary = 0.04; b.Slow = 1;       // 10 % more bend = 100 ms more
            r = b.Read(200, 300 + i);
            if (r.Findings.Count > 0 && r.Findings[0].Costs && r.Findings[0].TrainScenarioId != null) { slow++; c = Said(r); }
            b = new Bender(); b.Arc = delegate { return 0.09; }; b.Vary = 0.05; b.Wrong = 4;
            r = b.Read(300, 300 + i);
            if (r.Findings.Count > 0 && r.Findings[0].Costs) { miss++; d = Said(r); }
        }
        Note("same bend, no cost: called a problem in {0} of {1}. {2}", free, n, a);
        Note("bent flicks slower: found in {0}. {1}", slow, c);
        Note("bent flicks miss more: found in {0}. {1}", miss, d);
        True(free <= 1 && slow >= 0.9 * n && miss >= 0.6 * n, "cost");
        // Far flicks bend more and take longer. That alone is no cost.
        free = 0;
        for (int i = 0; i < n; i++)
        {
            Bender b = new Bender(); b.Vary = 0.02; b.Arc = delegate(double way, double dir) { return 0.004 * way; };
            if (b.Read(250, 700 + i).Findings.Exists(delegate(MoveFinding f) { return f.Costs; })) free++;
        }
        Note("far flicks bend more, but bending costs nothing: called a problem in {0} of {1}", free, n);
        True(free <= 1, "distance taken for cost");
    }

    static void MoveDrills()
    {
        True(Movement.Analyze(new MoveRun[0]).Findings.Count == 0 && !Movement.Analyze(new MoveRun[0]).Enough, "nothing at all");
        True(Movement.Read(new RunRecord(), Analyzer.Analyze(new RunRecord())).Moves.Count == 0, "empty run");
        foreach (ScenarioInfo s in Scenarios.All)
        {
            RunRecord r = new SimPlayer(3).Play(New(s.Id, 30, 2));
            RunAnalysis a = Analyzer.Analyze(r);
            MoveRun m = Movement.Read(r, a);
            True(m.Moves.Count + m.Moving + m.Other == a.Flicks.Count, "every flick is counted, " + s.Id);
            if (!Movement.Fits(s.Id)) True(m.Moves.Count == 0, "{0} should have no still targets", s.Id);
            else True(m.Moves.Count >= 0.6 * a.Flicks.Count, "{0}: only {1} of {2} used", s.Id, m.Moves.Count, a.Flicks.Count);
            MovementResult q = Movement.Analyze(new MoveRun[] { m });
            True(q.Directions.Length == 8 && q.Distances.Length == 3 && !double.IsNaN(q.Length + q.Spread + q.Bend + q.PauseMs), "numbers, " + s.Id);
        }
        True(!Movement.Fits("sens_mix") && !Movement.Fits("track_smooth") && !Movement.Fits("nothing") && Movement.Fits("micro"), "which drills fit");
        // Runs recorded by earlier versions
        string dir = Folder("movement");
        try
        {
            Store store = new Store(dir);
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(dir, "runs"));
            foreach (string bytes in new string[] { OldRun, OldRun2, OldRun3 })
            {
                string id = bytes == OldRun3 ? "roldhold" : "roldpeek";
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "runs", id + ".run"), Convert.FromBase64String(bytes));
                RunRecord old = store.LoadRun(id);
                True(old != null, "old run: {0}", string.Join("; ", store.LoadWarnings.ToArray()));
                RunAnalysis was = Analyzer.Analyze(old);
                MoveRun m = Movement.Read(old, was);
                True(m.Moves.Count + m.Moving + m.Other == was.Flicks.Count, "old run");
            }
        }
        finally { System.IO.Directory.Delete(dir, true); }
        // Ten long runs from the disk, as the page opens them
        dir = Folder("movementten");
        try
        {
            Store store = new Store(dir);
            List<string> ids = new List<string>();
            for (int i = 0; i < 10; i++)
            {
                RunRecord r = new SimPlayer(i).Play(New("wide_flick", 60, i));
                r.Id = "ten" + i;
                store.SaveRun(r); ids.Add(r.Id);
            }
            // Time of the processor, not of the clock: other programs on a busy computer do not count.
            Process me = Process.GetCurrentProcess();
            double cpu = me.TotalProcessorTime.TotalMilliseconds;
            Stopwatch w = Stopwatch.StartNew();
            List<MoveRun> read = new List<MoveRun>();
            foreach (string id in ids) { RunRecord r = store.LoadRun(id); read.Add(Movement.Read(r, Analyzer.Analyze(r))); }
            double all = w.Elapsed.TotalMilliseconds;
            me.Refresh();
            cpu = me.TotalProcessorTime.TotalMilliseconds - cpu;
            w.Restart();
            MovementResult res = Movement.Analyze(read);
            Note("ten 60 s runs, {0} flicks: {1:0} ms to load and read, {2:0} ms to add up", res.Count, all, w.Elapsed.TotalMilliseconds);
            True(cpu < 3000, "too slow: {0:0} ms of processor time", cpu);
        }
        finally { System.IO.Directory.Delete(dir, true); }
    }
}
