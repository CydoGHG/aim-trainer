// Console tests for src\Core. One PASS or FAIL line per test, exit code 1 on any failure. An argument filters by name.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using AimTrainer.Core;

public static partial class CoreTests
{
    static readonly List<string> notes = new List<string>();

    static int Main(string[] args)
    {
        Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");     // the owner's PC
        if (args.Length == 4 && args[0] == "--save-runs") return SaveRuns(args[1], args[2], args[3]);
        string filter = args.Length > 0 ? args[0] : "";
        List<KeyValuePair<string, Action>> all = new List<KeyValuePair<string, Action>>();
        Collect(all);
        CollectMore(all);
        CollectCover(all);
        CollectModes(all);
        CollectPeeks(all);
        CollectFlash(all);
        CollectSituations(all);
        CollectMemory(all);
        CollectSprays(all);
        CollectSteps(all);
        CollectRooms(all);
        CollectReview(all);
        CollectBreakdown(all);
        CollectMovement(all);
        CollectSensAll(all);
        CollectFriends(all);
        CollectPersonal(all);
        if (args.Length == 1 && (args[0] == "--sens-study" || args[0] == "--sens-parts"))
        {
            all.Clear();
            Add(all, "--sens-parts", ExploreParts);
            Add(all, "--sens-study: old against new", SensStudy);
        }
        int run = 0, bad = 0;
        foreach (KeyValuePair<string, Action> t in all)
        {
            if (t.Key.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
            run++;
            notes.Clear();
            string error = null;
            Stopwatch w = Stopwatch.StartNew();
            try { t.Value(); }
            catch (Exception e) { error = e is TestFailed ? e.Message : e.ToString(); bad++; }
            Console.WriteLine((error == null ? "PASS " : "FAIL ") + t.Key + " (" + w.ElapsedMilliseconds + " ms)");
            foreach (string n in notes) Console.WriteLine("     " + n);
            if (error != null) Console.WriteLine("     " + error);
        }
        Console.WriteLine(run + " tests, " + bad + " failed");
        return bad > 0 || run == 0 ? 1 : 0;
    }

    class TestFailed : Exception { public TestFailed(string m) : base(m) { } }

    static string S(string f, params object[] a) { return string.Format(CultureInfo.InvariantCulture, f, a); }
    static void Note(string f, params object[] a) { notes.Add(S(f, a)); }
    static void True(bool ok, string f, params object[] a) { if (!ok) throw new TestFailed(S(f, a)); }
    static void Near(double got, double want, double tol, string what)
    {
        True(Math.Abs(got - want) <= tol, "{0}: got {1:0.####}, want {2:0.####} +-{3}", what, got, want, tol);
    }

    static IScenarioRun New(string id, double secs, int seed) { return Scenarios.Create(id, secs, seed, GameId.Valorant, null); }

    static void Collect(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "games: known conversions", KnownConversions);
        Add(l, "games: round trips", RoundTrips);
        Add(l, "games: field of view", FieldOfView);
        Add(l, "optics: ratios by hand", OpticRatios);
        Add(l, "hit: against a brute-force ray", BruteForceHits);
        Add(l, "hit: edges", Edges);
        Add(l, "analyzer: known truth at 125, 1000, 8000 Hz", KnownTruth);
        Add(l, "analyzer: messy hand", MessyHand);
        Add(l, "analyzer: tracking truth", TrackingTruth);
        Add(l, "analyzer: cube and square landings", ShapeLandings);
        Add(l, "analyzer: names the one bad kind of flick", OneBadKind);
        Add(l, "analyzer: no false patterns", NoFalsePatterns);
        Add(l, "analyzer: empty and tiny runs", TinyRuns);
        Add(l, "analyzer: early and late clicks", TimingFindings);
        Add(l, "scenarios: every drill, every shape", EveryDrill);
        Add(l, "scenarios: same seed, same run", Determinism);
        Add(l, "scenarios: 60, 144 and 500 fps agree", FrameRates);
        Add(l, "scenarios: targets stay in bounds", Bounds);
        Add(l, "scenarios: scope rules", ScopeRules);
        Add(l, "scenarios: size and speed scale", Scales);
        Add(l, "scenarios: adaptive settles near 80 %", Adaptive);
        Add(l, "scenarios: no garbage in the play loop", NoGarbage);
        Add(l, "scenarios: ranked rule", Ranked);
    }

    static void Add(List<KeyValuePair<string, Action>> l, string name, Action a) { l.Add(new KeyValuePair<string, Action>(name, a)); }

    // ---- games and optics ----

    static void KnownConversions()
    {
        // 360 / (0.07 * 0.4) = 12857.14 counts, / 800 = 16.0714 inch, * 2.54 = 40.82 cm
        Near(Games.Cm360(GameId.Valorant, 0.4, 800), 40.8214, 0.001, "Valorant 0.4 at 800");
        // 360 / 0.0133 = 27067.67 / 1600 * 2.54 = 42.97
        Near(Games.Cm360(GameId.Valorant, 0.19, 1600), 42.970, 0.001, "Valorant 0.19 at 1600");
        // 360 / 0.044 = 8181.82 / 400 * 2.54 = 51.95
        Near(Games.Cm360(GameId.CS2, 2, 400), 51.9545, 0.001, "CS2 2.0 at 400");
        // 360 / 0.033 = 10909.09 / 800 * 2.54 = 34.64
        Near(Games.Cm360(GameId.Apex, 1.5, 800), 34.6364, 0.001, "Apex 1.5 at 800");
        // 360 / 0.033 again
        Near(Games.Cm360(GameId.Overwatch2, 5, 800), 34.6364, 0.001, "Overwatch 5 at 800");
        // 7 * 0.005555 = 0.038885; 360 / that = 9258.07 / 800 * 2.54 = 29.39
        Near(Games.Cm360(GameId.Fortnite, 7, 800), 29.3944, 0.001, "Fortnite 7 % at 800");
        // 10 * 0.0057296 = 0.057296; 6283.16 / 800 * 2.54 = 19.95
        Near(Games.Cm360(GameId.R6, 10, 800), 19.9490, 0.001, "R6 10 at 800");
        // Valorant 0.19 is 0.0133 degrees: 0.0133 / 0.022 = 0.6045 in CS2
        Near(Games.SensFromCm360(GameId.CS2, 42.970, 1600), 0.60, 1e-9, "the same turn in CS2");
        Near(Games.Cm360(GameId.Valorant, 0, 800), 0, 0, "no sensitivity");
        Near(Games.SensFromCm360(GameId.Valorant, double.NaN, 800), 0.4, 0, "nonsense gives the default");
    }

    static void RoundTrips()
    {
        foreach (GameInfo g in Games.All)
            foreach (double dpi in new double[] { 400, 800, 1600 })
                foreach (double part in new double[] { 0.01, 0.1, 0.35, 1 })
                {
                    double s = Math.Round(Math.Max(g.SensMin, g.SensMax * part), g.Decimals);
                    Near(Games.SensFromCm360(g.Id, Games.Cm360(g.Id, s, dpi), dpi), s, 1e-9, g.Name + " " + s);
                }
        Near(Games.SensFromCm360(GameId.R6, 100000, 800), 1, 0, "clamped low");
        Near(Games.SensFromCm360(GameId.R6, 0.001, 800), 100, 0, "clamped high");
    }

    static double Horizontal(double vertical, double aspect) { return 2 * Math.Atan(Math.Tan(vertical * Math.PI / 360) * aspect) * 180 / Math.PI; }

    static void FieldOfView()
    {
        const double w = 16.0 / 9, o = 4.0 / 3;
        Near(Horizontal(Games.VerticalFov(GameId.CS2, w), w), 106.26, 0.005, "CS2 at 16:9");
        Near(Games.VerticalFov(GameId.CS2, w), 73.74, 0.005, "CS2 vertical");
        Near(Horizontal(Games.VerticalFov(GameId.CS2, o), o), 90, 0.001, "CS2 at 4:3");
        Near(Horizontal(Games.VerticalFov(GameId.Apex, w), w), 106.26, 0.005, "Apex at 16:9");
        Near(Games.VerticalFov(GameId.Valorant, w), 70.53, 0.01, "Valorant vertical");
        Near(Horizontal(Games.VerticalFov(GameId.Valorant, w), w), 103, 0.001, "Valorant at 16:9");
        Near(Horizontal(Games.VerticalFov(GameId.Overwatch2, w), w), 103, 0.001, "Overwatch at 16:9");
        Near(Horizontal(Games.VerticalFov(GameId.Fortnite, w), w), 80, 0.001, "Fortnite at 16:9");
        Near(Games.VerticalFov(GameId.R6, w), 74, 0, "R6");
        Near(Games.VerticalFov(GameId.Valorant, 21.0 / 9), Games.VerticalFov(GameId.Valorant, w), 1e-12, "wide screens keep the height");
    }

    static void OpticRatios()
    {
        Near(Optics.SensRatio(GameId.Valorant, "rifle", 1), 0.8, 1e-9, "rifle 1.25x");
        Near(Optics.SensRatio(GameId.Valorant, "operator_1", 1), 0.4, 1e-9, "Operator 2.5x");
        Near(Optics.SensRatio(GameId.Valorant, "operator_2", 0.9), 0.18, 1e-9, "Operator 5x at 0.9");
        Near(Optics.SensRatio(GameId.CS2, "awp_1", 1), 0.44444, 1e-4, "AWP first zoom");
        Near(Optics.SensRatio(GameId.CS2, "awp_2", 0.82), 0.09111, 1e-4, "AWP second zoom at 0.82");
        Near(Optics.SensRatio(GameId.Overwatch2, "sniper", 38), 0.38, 1e-9, "Widowmaker 38 %");
        Near(Optics.SensRatio(GameId.R6, "x25", 50), 0.4, 1e-9, "R6 2.5x");
        Near(Horizontal(Optics.VerticalFov(GameId.CS2, "awp_1", 1.5), 4.0 / 3), 40, 1e-6, "AWP 40 at 4:3");
        Near(Horizontal(Optics.VerticalFov(GameId.CS2, "awp_2", 1.5), 4.0 / 3), 10, 1e-6, "AWP 10 at 4:3");
        Near(Horizontal(Optics.VerticalFov(GameId.Overwatch2, "sniper", 1.5), 16.0 / 9), 51, 1e-6, "Widowmaker 51");
        Near(Horizontal(Optics.VerticalFov(GameId.Valorant, "rifle", 1.5), 16.0 / 9), 82.4, 1e-6, "Valorant 103 / 1.25");
        Near(Optics.SensRatio(GameId.CS2, "rifle", 1), 1, 0, "another game's optic is hipfire");
        Near(Optics.VerticalFov(GameId.CS2, null, 1.5), Games.VerticalFov(GameId.CS2, 1.5), 0, "no optic");
        foreach (GameInfo g in Games.All)
        {
            True(Optics.For(g.Id).Count > 0, "{0} has no optic", g.Name);
            foreach (OpticInfo o in Optics.For(g.Id))
            {
                double r = Optics.SensRatio(g.Id, o.Id, o.SettingDefault);
                True(r > 0.02 && r < 1.5 && o.Zoom >= 1, "{0} {1}: ratio {2}", g.Name, o.Name, r);
                True(Optics.VerticalFov(g.Id, o.Id, 16.0 / 9) < Games.VerticalFov(g.Id, 16.0 / 9), "{0} {1} does not zoom", g.Name, o.Name);
            }
        }
    }

    // ---- hits ----

    static double[] Dir(double yaw, double pitch)
    {
        double y = yaw * Math.PI / 180, p = pitch * Math.PI / 180;
        return new double[] { Math.Cos(p) * Math.Sin(y), Math.Sin(p), Math.Cos(p) * Math.Cos(y) };
    }

    /// <summary>Walks along the ray in tiny steps and looks whether a point is inside the solid.</summary>
    static bool March(TargetShape shape, double ty, double tp, double r, double ay, double ap)
    {
        double[] c = Dir(ty, tp), d = Dir(ay, ap);
        double h = Math.Tan(r * Math.PI / 180), ball = Math.Sin(r * Math.PI / 180);
        double yr = ty * Math.PI / 180;
        double[] right = { Math.Cos(yr), 0, -Math.Sin(yr) };
        double[] up = { c[1] * right[2] - c[2] * right[1], c[2] * right[0] - c[0] * right[2], c[0] * right[1] - c[1] * right[0] };
        double before = -1;
        for (double s = 0.5; s < 1.6; s += 0.0002)
        {
            double x = d[0] * s - c[0], y = d[1] * s - c[1], z = d[2] * s - c[2];
            if (shape == TargetShape.Ball) { if (x * x + y * y + z * z <= ball * ball) return true; }
            else if (shape == TargetShape.Cube) { if (Math.Abs(x) <= h && Math.Abs(y) <= h && Math.Abs(z) <= h) return true; }
            else
            {
                double depth = x * c[0] + y * c[1] + z * c[2];
                if (before < 0 && depth >= 0)
                    return Math.Abs(x * right[0] + y * right[1] + z * right[2]) <= h && Math.Abs(x * up[0] + y * up[1] + z * up[2]) <= h;
                before = depth;
            }
        }
        return false;
    }

    static void BruteForceHits()
    {
        Random dice = new Random(5);
        foreach (TargetShape shape in new TargetShape[] { TargetShape.Ball, TargetShape.Cube, TargetShape.Square })
        {
            int hits = 0, edge = 0, n = 3000;
            for (int i = 0; i < n; i++)
            {
                bool centre = i % 3 == 0;
                double ty = centre ? 0 : dice.NextDouble() * 90 - 45, tp = centre ? 0 : dice.NextDouble() * 40 - 20;
                double r = 0.5 + dice.NextDouble() * 5;
                double ay = ty + (dice.NextDouble() - 0.5) * 4.4 * r, ap = tp + (dice.NextDouble() - 0.5) * 4.4 * r;
                bool real = March(shape, ty, tp, r, ay, ap);
                bool got = Hit.Contains(shape, ty, tp, r, ay, ap);
                if (real) hits++;
                if (got == real) continue;
                // The march is only as exact as its steps: right at the edge it may differ, further away it may not.
                edge++;
                True(Hit.Contains(shape, ty, tp, r * 1.01, ay, ap) && !Hit.Contains(shape, ty, tp, r * 0.99, ay, ap),
                    "{0} at {1:0.0},{2:0.0} r {3:0.00} aim {4:0.00},{5:0.00}: ray says {6}", shape, ty, tp, r, ay, ap, real);
            }
            Note("{0}: {1} rays, {2} hits, {3} within 1 % of the edge", shape, n, hits, edge);
            True(hits > n / 8 && edge < n / 100, "{0}: hits {1}, edge {2}", shape, hits, edge);
        }
        // A cube to the side shows a second face, so it looks wider than one straight ahead.
        True(!Hit.Contains(TargetShape.Cube, 0, 0, 2, 2.15, 0) && Hit.Contains(TargetShape.Cube, 40, 0, 2, 42.15, 0), "cube seen at an angle");
        True(Hit.Contains(TargetShape.Square, 0, 0, 2, 1.9, 1.9) && !Hit.Contains(TargetShape.Ball, 0, 0, 2, 1.9, 1.9), "corner of the square");
        True(!Hit.Contains(TargetShape.Square, 0, 0, 2, 180, 0) && !Hit.Contains(TargetShape.Cube, 0, 0, 2, 180, 0), "behind the player");
        True(Hit.Contains(TargetShape.Ball, 10, 0, 2, 371, 0) && Hit.Contains(TargetShape.Cube, 10, 0, 2, 371, 0), "a full turn later");
    }

    static void Edges()
    {
        Near(Hit.EdgeDeg(TargetShape.Ball, 20, 5, 1.5, 33), 1.5, 0, "ball");
        Near(Hit.EdgeDeg(TargetShape.Square, 0, 0, 2, 0), 2, 1e-6, "square, side");
        Near(Hit.EdgeDeg(TargetShape.Square, 30, 10, 2, 90), 2, 1e-6, "square off centre faces the eye");
        // corner: atan(sqrt(2) * tan 2) = 2.827
        Near(Hit.EdgeDeg(TargetShape.Square, 0, 0, 2, 45), 2.8272, 0.001, "square, corner");
        // front face of the cube is closer: atan(tan 2 / (1 - tan 2)) = 2.0723
        Near(Hit.EdgeDeg(TargetShape.Cube, 0, 0, 2, 180), 2.0723, 0.001, "cube, side");
        foreach (double dir in new double[] { 0, 37, 90, 180, 222, 300 })
        {
            double e = Hit.EdgeDeg(TargetShape.Cube, 35, 12, 3, dir), a = dir * Math.PI / 180;
            double cos = Math.Cos(12 * Math.PI / 180);
            True(March(TargetShape.Cube, 35, 12, 3, 35 + 0.97 * e * Math.Cos(a) / cos, 12 + 0.97 * e * Math.Sin(a))
                && !March(TargetShape.Cube, 35, 12, 3, 35 + 1.03 * e * Math.Cos(a) / cos, 12 + 1.03 * e * Math.Sin(a)), "cube edge at {0}", dir);
        }
    }

    // ---- analyzer ----

    static void KnownTruth()
    {
        foreach (string id in new string[] { "wide_flick", "micro", "switch" })
            foreach (double hz in new double[] { 125, 1000, 8000 })
            {
                int n = 0, same = 0, over = 0, under = 0, tOver = 0, tUnder = 0, shots = 0;
                double along = 0, react = 0;
                for (int seed = 0; seed < 4; seed++)
                {
                    SimPlayer p = new SimPlayer(100 + seed);
                    p.PollHz = hz; p.Over = 0.3; p.Under = 0.2; p.Off = 0.08;
                    RunRecord r = p.Play(New(id, 60, seed));
                    RunAnalysis a = Analyzer.Analyze(r);
                    Dictionary<int, SimTruth> truth = new Dictionary<int, SimTruth>();
                    foreach (SimTruth t in p.Truth) truth[t.TargetId] = t;
                    shots += a.Shots;
                    foreach (FlickResult f in a.Flicks)
                    {
                        SimTruth t = truth[f.TargetId];
                        n++;
                        if (f.Class == t.Class) same++;
                        if (f.Class == FlickClass.Overshoot) over++;
                        if (f.Class == FlickClass.Undershoot) under++;
                        if (t.Class == FlickClass.Overshoot) tOver++;
                        if (t.Class == FlickClass.Undershoot) tUnder++;
                        along += Math.Abs(f.AlongErrorDeg - t.Along);
                        react += (f.MoveStartT - t.MoveT) * 1000;
                    }
                }
                Note("{0} at {1} Hz: {2} flicks, right kind {3:0.0} %, overshoot {4:0.0} % (true {5:0.0}), undershoot {6:0.0} % (true {7:0.0}), "
                    + "distance off by {8:0.000} deg, start of movement off by {9:0.0} ms", id, hz, n, 100.0 * same / n, 100.0 * over / n,
                    100.0 * tOver / n, 100.0 * under / n, 100.0 * tUnder / n, along / n, react / n);
                True(n > 150, "only {0} flicks", n);
                True(same >= 0.95 * n, "kind right in only {0} of {1}", same, n);
                Near(100.0 * over / n, 100.0 * tOver / n, 3, "overshoot rate");
                Near(100.0 * under / n, 100.0 * tUnder / n, 3, "undershoot rate");
                True(along / n < 0.1, "distance error {0}", along / n);
                Near(react / n, 0, 12, "start of movement");
            }
    }

    static void MessyHand()
    {
        // Corrections start up to 40 ms before the first movement has ended, the hand trembles, counts are coarse and
        // reports arrive unevenly. The planned end point is the truth, though the hand may never quite be there.
        foreach (string id in new string[] { "wide_flick", "micro" })
            foreach (double hz in new double[] { 125, 1000, 8000 })
            {
                int n = 0, same = 0, over = 0, under = 0, tOver = 0, tUnder = 0;
                double along = 0, react = 0;
                for (int seed = 0; seed < 6; seed++)
                {
                    SimPlayer p = new SimPlayer(300 + seed);
                    p.PollHz = hz; p.Over = 0.3; p.Under = 0.2; p.Off = 0.08;
                    p.PauseMin = -40; p.PauseMax = 40; p.HandTremorDeg = 0.03; p.JitterShare = 0.6; p.DegPerCount = 0.044;
                    RunAnalysis a = Analyzer.Analyze(p.Play(New(id, 60, seed)));
                    Dictionary<int, SimTruth> truth = new Dictionary<int, SimTruth>();
                    foreach (SimTruth t in p.Truth) truth[t.TargetId] = t;
                    foreach (FlickResult f in a.Flicks)
                    {
                        SimTruth t = truth[f.TargetId];
                        n++;
                        if (f.Class == t.Class) same++;
                        if (f.Class == FlickClass.Overshoot) over++;
                        if (f.Class == FlickClass.Undershoot) under++;
                        if (t.Class == FlickClass.Overshoot) tOver++;
                        if (t.Class == FlickClass.Undershoot) tUnder++;
                        along += Math.Abs(f.AlongErrorDeg - t.Along);
                        react += (f.MoveStartT - t.MoveT) * 1000;
                    }
                }
                Note("{0} at {1} Hz: {2} flicks, right kind {3:0.0} %, overshoot {4:0.0} % (true {5:0.0}), undershoot {6:0.0} % (true {7:0.0}), "
                    + "distance off by {8:0.00} deg, start off by {9:0.0} ms", id, hz, n, 100.0 * same / n, 100.0 * over / n,
                    100.0 * tOver / n, 100.0 * under / n, 100.0 * tUnder / n, along / n, react / n);
                True(same >= 0.85 * n, "kind right in only {0} of {1}", same, n);
                Near(100.0 * over / n, 100.0 * tOver / n, 8, "overshoot rate");
                Near(100.0 * under / n, 100.0 * tUnder / n, 8, "undershoot rate");
                Near(react / n, 0, 15, "start of movement");
            }
    }

    static void TrackingTruth()
    {
        foreach (string id in new string[] { "track_smooth", "track_react" })
            foreach (double hz in new double[] { 125, 1000, 8000 })
                foreach (double lag in new double[] { 60, 180 })
                {
                    SimPlayer p = new SimPlayer(3);
                    p.PollHz = hz; p.LagMs = lag; p.TremorDeg = 0.15;
                    TrackingResult t = Analyzer.Analyze(p.Play(New(id, 60, 8))).Tracking;
                    // Speed of a sine of 0.15 deg at 9 Hz: 0.15 * 2 pi * 9 / sqrt 2 = 6.0
                    double shake = 0.15 * 2 * Math.PI * 9 / Math.Sqrt(2);
                    Note("{0} at {1} Hz: lag {2:0.0} (true {3}), shake {4:0.00} (true {5:0.00}), turn {6:0} ms, lead {7:0.00}",
                        id, hz, t.LagMs, lag, t.ShakeDegS, shake, t.TurnReactionMs, t.LeadBiasDeg);
                    Near(t.LagMs, lag, 10, "lag");
                    Near(t.ShakeDegS, shake, 0.25 * shake, "shake");
                    if (id == "track_react") Near(t.TurnReactionMs, lag, 20, "turn reaction");
                    True(t.LeadBiasDeg < -0.2, "late aim must sit behind, got {0}", t.LeadBiasDeg);
                }
        SimPlayer q = new SimPlayer(4);
        q.LagMs = 0; q.LeadDeg = 0.8; q.Wander = 0;
        RunAnalysis ahead = Analyzer.Analyze(q.Play(New("track_smooth", 60, 9)));
        Near(ahead.Tracking.LeadBiasDeg, 0.8, 0.1, "ahead by 0.8");
        True(ahead.Findings.Exists(delegate(Finding f) { return f.Id == "tracking_ahead"; }), "running ahead is named");
    }

    static void ShapeLandings()
    {
        // On the diagonal a square reaches 1.41 radii. A stop there is on the target, though a ball of that radius would call it an overshoot.
        foreach (TargetShape shape in new TargetShape[] { TargetShape.Ball, TargetShape.Square, TargetShape.Cube })
        {
            RunOptions o = new RunOptions();
            o.Style.Shape = shape;
            IScenarioRun run = Scenarios.Create("wide_flick", 60, 3, GameId.Valorant, o);
            LiveTarget[] live = new LiveTarget[4];
            run.GetTargets(live);
            double dx = live[0].Yaw, dy = live[0].Pitch, r = live[0].RadiusDeg;
            // Come in along the diagonal and stop 1.2 radii past the centre.
            double sx = dx - 10 * Math.Sign(dx), sy = dy - 10, k = 1.2 * r / Math.Sqrt(2), cos = Math.Cos(dy * Math.PI / 180);
            sx = dx - 10 / cos;
            run.OnMouse(-1, (float)sx, (float)sy);
            for (int i = 0; i <= 150; i++)
            {
                double x = i / 150.0, j = x * x * x * (10 - 15 * x + 6 * x * x);
                run.OnMouse(0.3 + i * 0.001, (float)(sx + (dx + k / cos - sx) * j), (float)(sy + (dy + k - sy) * j));
            }
            for (int i = 0; i <= 100; i++) run.OnMouse(0.55 + i * 0.001, (float)(dx + k / cos * (1 - i / 100.0)), (float)(dy + k * (1 - i / 100.0)));
            True(run.OnClick(0.7, (float)dx, (float)dy), "{0}: no hit", shape);
            run.Advance(1);
            RunAnalysis a = Analyzer.Analyze(run.Finish());
            True(a.Flicks.Count == 1, "{0}: {1} flicks", shape, a.Flicks.Count);
            FlickClass want = shape == TargetShape.Ball ? FlickClass.Overshoot : FlickClass.Clean;
            True(a.Flicks[0].Class == want, "{0}: {1}, error {2}", shape, a.Flicks[0].Class, a.Flicks[0].AlongErrorDeg);
        }
    }

    static void OneBadKind()
    {
        int named = 0, n = 20;
        string sample = "";
        for (int seed = 0; seed < n; seed++)
        {
            SimPlayer p = new SimPlayer(seed);
            p.Under = 0.05; p.Off = 0.02;
            p.OverAt = delegate(double d, double dir) { return d > 22 && Math.Abs(dir) > 135 ? 0.85 : 0.05; };
            foreach (Finding f in Analyzer.Analyze(p.Play(New("wide_flick", 60, seed))).Findings)
                if (f.Id == "overshoot" && f.Title.Contains("left")) { named++; sample = f.Title + " | " + f.Detail; }
        }
        Note("found in {0} of {1} runs of 60 s, e.g. {2}", named, n, sample);
        True(named >= 0.8 * n, "found in only {0} of {1}", named, n);
    }

    static void NoFalsePatterns()
    {
        int wrong = 0, n = 150;
        for (int seed = 0; seed < n; seed++)
        {
            SimPlayer p = new SimPlayer(1000 + seed);
            p.Over = 0.35; p.Under = 0.2;
            bool any = false;
            foreach (Finding f in Analyzer.Analyze(p.Play(New("wide_flick", 60, seed))).Findings)
                if (f.Detail.Contains("mostly")) any = true;
            if (any) wrong++;
        }
        Note("a pattern was claimed in {0} of {1} runs without one", wrong, n);
        True(wrong <= 0.05 * n, "{0} false patterns", wrong);
    }

    static void TinyRuns()
    {
        Analyzer.Analyze(null);
        RunAnalysis a = Analyzer.Analyze(new RunRecord());
        True(a.Findings.Count == 1 && a.Findings[0].Id == "too_short", "empty record");
        foreach (ScenarioInfo i in Scenarios.All)
            foreach (double secs in new double[] { 0, 0.001, 0.03, 0.9 })
            {
                IScenarioRun r = New(i.Id, 60, 1);
                r.Advance(secs);
                r.OnMouse(secs, 1, 1);
                r.OnClick(secs, 1, 1);
                RunRecord rec = r.Finish();
                a = Analyzer.Analyze(rec);
                RunSummary s = Analyzer.Summarize(rec, a);
                True(!double.IsNaN(a.Score) && !double.IsNaN(a.SkillScore) && !s.Ranked, "{0} {1}", i.Id, secs);
                foreach (Finding f in a.Findings) True(f.Severity == 0, "{0}: {1} claimed after {2} s", i.Id, f.Id, secs);
            }
        SimPlayer p = new SimPlayer(1);
        p.Over = 0.9; p.Under = 0;
        a = Analyzer.Analyze(p.Play(New("wide_flick", 4, 1)));
        True(a.Flicks.Count > 1 && a.Flicks.Count < 12 && a.Findings[0].Id == "too_short", "a few flicks are not enough");
    }

    static void TimingFindings()
    {
        foreach (bool early in new bool[] { true, false })
        {
            IScenarioRun run = New("timing_cross", 60, 4);
            LiveTarget[] live = new LiveTarget[4];
            double shot = 0, last = 0;
            int id = -1;
            for (double t = 0.002; !run.Finished; t += 0.002)
            {
                run.Advance(t);
                if (run.GetTargets(live) == 0) continue;
                if (live[0].Id != id) { id = live[0].Id; shot = t + 0.5; last = live[0].Yaw; continue; }
                double v = live[0].Yaw - last;
                last = live[0].Yaw;
                if (t < shot) continue;
                shot = double.MaxValue;
                run.OnClick(t, (float)(live[0].Yaw + Math.Sign(v) * (early ? 2 : -2)), live[0].Pitch);
            }
            RunAnalysis a = Analyzer.Analyze(run.Finish());
            string want = early ? "early_click" : "late_click";
            Finding f = a.Findings.Find(delegate(Finding x) { return x.Id == want; });
            True(f != null, "{0} not found", want);
            Note(f.Detail);
        }
    }

    // ---- scenarios ----

    static void EveryDrill()
    {
        TargetShape[] shapes = { TargetShape.Ball, TargetShape.Cube, TargetShape.Square };
        List<ScenarioInfo> l = new List<ScenarioInfo>(Scenarios.All);
        l.Add(Scenarios.Get("sens_mix"));
        l.Add(Scenarios.Get("sens_1ff"));
        True(l.Count >= 25, "{0} drills", l.Count);
        HashSet<Skill> skills = new HashSet<Skill>();
        foreach (ScenarioInfo i in l)
        {
            skills.Add(i.Skill);
            string line = "";
            foreach (TargetShape shape in shapes)
            {
                double good = 0, bad = 0;
                double goodSkill = 0;
                for (int seed = 0; seed < 2; seed++)
                    for (int who = 0; who < 2; who++)
                    {
                        SimPlayer p = new SimPlayer(seed);
                        if (who == 1)
                        {
                            p.Over = 0.35; p.Under = 0.25; p.ReactionMs = 330; p.Slow = 1.6; p.DwellMs = 160; p.EarlyClick = 0.4;
                            p.FalseStart = 0.1; p.WrongShot = 0.3;
                            p.LagMs = 230; p.Wander = 0.6; p.TremorDeg = 0.2;
                        }
                        RunOptions o = new RunOptions();
                        o.Style.Shape = shape;
                        IScenarioRun run = Scenarios.Create(i.Id, 30, seed, GameId.Valorant, o);
                        RunRecord r = p.Play(run);
                        double live = run.LiveScore;
                        RunAnalysis a = Analyzer.Analyze(r);
                        Near(a.Score, live, 1e-9, i.Id + " " + shape + " live score");
                        True((i.Lives > 0 ? r.Rounds >= i.Lives : i.Rounds > 0 ? r.Rounds == i.Rounds : r.Duration == 30) && r.Targets.Count > 0, "{0} did not finish", i.Id);
                        True(a.SkillScore >= 0 && a.SkillScore <= 100, "{0} skill {1}", i.Id, a.SkillScore);
                        foreach (TargetTrack t in r.Targets) True(t.Shape == shape || t.Kind == TargetState.Leave, "shape lost");
                        if (who == 0) { good += a.Score; goodSkill += a.SkillScore / 2; } else bad += a.Score;
                    }
                line += S(" {0} {1:0}/{2:0} ({3:0})", shape, good / 2, bad / 2, goodSkill);
                True(good > 1.05 * bad && good > 0, "{0} {1}: good player {2}, bad player {3}", i.Id, shape, good, bad);
            }
            Note("{0}: good/bad score (good skill){1}", i.Id, line);
        }
        True(skills.Count == 8, "only {0} skills covered", skills.Count);
    }

    static void Same(RunRecord a, RunRecord b, string what)
    {
        True(a.Samples.Count == b.Samples.Count && a.Clicks.Count == b.Clicks.Count && a.Targets.Count == b.Targets.Count
            && a.Rounds == b.Rounds && a.Scope.Count == b.Scope.Count && a.Occluders.Count == b.Occluders.Count && a.Keys.Count == b.Keys.Count && a.Duration == b.Duration && a.EndDifficulty == b.EndDifficulty && a.HoldFire == b.HoldFire,
            "{0}: samples {1}/{2}, clicks {3}/{4}, targets {5}/{6}", what, a.Samples.Count, b.Samples.Count, a.Clicks.Count,
            b.Clicks.Count, a.Targets.Count, b.Targets.Count);
        for (int i = 0; i < a.Samples.Count; i++) True(a.Samples[i].Equals(b.Samples[i]), "{0}: sample {1}", what, i);
        for (int i = 0; i < a.Clicks.Count; i++) True(a.Clicks[i].Equals(b.Clicks[i]), "{0}: click {1}", what, i);
        for (int i = 0; i < a.Scope.Count; i++) True(a.Scope[i].Equals(b.Scope[i]), "{0}: scope {1}", what, i);
        for (int i = 0; i < a.Keys.Count; i++) True(a.Keys[i].Equals(b.Keys[i]), "{0}: key {1}", what, i);
        for (int i = 0; i < a.Occluders.Count; i++) True(a.Occluders[i].Equals(b.Occluders[i]), "{0}: wall {1}", what, i);
        for (int i = 0; i < a.Targets.Count; i++)
        {
            TargetTrack x = a.Targets[i], y = b.Targets[i];
            True(x.Id == y.Id && x.VisibleT == y.VisibleT && x.SpawnT == y.SpawnT && x.EndT == y.EndT && x.Killed == y.Killed && x.GoT == y.GoT && x.Kind == y.Kind && x.RadiusDeg == y.RadiusDeg
                && x.Shape == y.Shape && x.Body == y.Body && x.ShotT == y.ShotT && x.Points.Count == y.Points.Count, "{0}: target {1}", what, i);
            for (int k = 0; k < x.Points.Count; k++) True(x.Points[k].Equals(y.Points[k]), "{0}: target {1} point {2}", what, i, k);
        }
    }

    static void Determinism()
    {
        foreach (ScenarioInfo i in Scenarios.All)
        {
            RunRecord a = new SimPlayer(1).Play(New(i.Id, 20, 77)), b = new SimPlayer(1).Play(New(i.Id, 20, 77));
            Same(a, b, i.Id);
            RunRecord c = new SimPlayer(1).Play(New(i.Id, 20, 78));
            bool differs = false;
            for (int k = 0; k < Math.Min(a.Targets.Count, c.Targets.Count); k++)
                if (a.Targets[k].GoT - a.Targets[k].SpawnT != c.Targets[k].GoT - c.Targets[k].SpawnT || a.Targets[k].Points[a.Targets[k].Points.Count - 1].Yaw != c.Targets[k].Points[c.Targets[k].Points.Count - 1].Yaw) differs = true;
            True(differs, "{0}: another seed gives the same targets", i.Id);
        }
    }

    static void FrameRates()
    {
        List<string> ids = new List<string>();
        foreach (ScenarioInfo i in Scenarios.All) ids.Add(i.Id);
        ids.Add("sens_mix");
        ids.Add("sens_1ff");
        foreach (string id in ids)
            foreach (bool adaptive in new bool[] { false, true })
            {
                RunOptions o = new RunOptions();
                o.Adaptive = adaptive;
                SimPlayer p = new SimPlayer(2);
                p.EarlyClick = 0.3;
                p.Script = new List<double[]>();
                p.Play(Scenarios.Create(id, 20, 5, GameId.Valorant, o));
                RunRecord first = null;
                double score = 0;
                foreach (double fps in new double[] { 60, 144, 500 })
                {
                    IScenarioRun run = Scenarios.Create(id, 20, 5, GameId.Valorant, o);
                    int next = 0;
                    for (int frame = 1; !run.Finished; frame++)
                    {
                        double now = frame / fps;
                        while (next < p.Script.Count && p.Script[next][1] <= now)
                        {
                            double[] e = p.Script[next++];
                            if (e[0] == 1) run.OnMouse(e[1], (float)e[2], (float)e[3]);
                            else if (e[0] == 2) run.OnClick(e[1], (float)e[2], (float)e[3]);
                            else run.OnScope(e[1], e[0] == 4);
                        }
                        run.Advance(now);
                    }
                    double s = run.LiveScore;
                    RunRecord r = run.Finish();
                    if (first == null) { first = r; score = s; } else { Same(first, r, id + " at " + fps + " fps"); Near(s, score, 0, id); }
                }
            }
    }

    static void Bounds()
    {
        double maxYaw = 0, maxPitch = 0;
        foreach (ScenarioInfo i in Scenarios.All)
            foreach (double speed in new double[] { 1, 2.5 })
                for (int seed = 0; seed < 6; seed++)
                {
                    RunOptions o = new RunOptions();
                    o.Style.SpeedScale = speed;
                    RunRecord r = new SimPlayer(seed).Play(Scenarios.Create(i.Id, 60, seed, GameId.CS2, o));
                    foreach (TargetTrack t in r.Targets)
                        foreach (TargetPoint p in t.Points)
                        {
                            maxYaw = Math.Max(maxYaw, Math.Abs(p.Yaw)); maxPitch = Math.Max(maxPitch, Math.Abs(p.Pitch));
                            if (i.IsBehind || i.Walk > 1) { True(Math.Abs(p.Pitch) <= 20, "height"); continue; }     // all around the player
                            True(Math.Abs(p.Yaw) <= 46 && Math.Abs(p.Pitch) <= 20, "{0}: target at {1:0.0},{2:0.0}", i.Id, p.Yaw, p.Pitch);
                        }
                }
        Note("furthest target: yaw {0:0.0}, pitch {1:0.0}", maxYaw, maxPitch);
    }

    static void ScopeRules()
    {
        LiveTarget[] live = new LiveTarget[4];
        IScenarioRun r = New("scope_flick", 60, 1);
        r.GetTargets(live);
        True(!r.OnClick(0.1, live[0].Yaw, live[0].Pitch), "unscoped shot must not count");
        r.OnScope(0.2, true);
        True(r.OnClick(0.3, live[0].Yaw, live[0].Pitch), "scoped shot counts");
        r.GetTargets(live);
        True(r.OnClick(0.4, live[0].Yaw, live[0].Pitch), "staying scoped is fine here");
        RunRecord rec = r.Finish();
        True(rec.OpticId == "rifle" && rec.Scope.Count == 1, "optic {0}", rec.OpticId);
        Near(rec.ScopeSensRatio, 0.8, 1e-9, "ratio");

        r = New("scope_quick", 60, 1);
        r.OnScope(0.1, true);
        r.GetTargets(live);
        True(r.OnClick(0.2, live[0].Yaw, live[0].Pitch), "first quick scope");
        r.GetTargets(live);
        True(!r.OnClick(0.3, live[0].Yaw, live[0].Pitch), "needs a new scope-in");
        r.OnScope(0.4, false); r.OnScope(0.5, true);
        True(r.OnClick(0.6, live[0].Yaw, live[0].Pitch), "scoped in again");

        r = New("scope_track", 10, 1);
        r.OnMouse(0, 0, 0);
        r.Advance(0.08);
        Near(r.LiveScore, 0, 0, "tracking unscoped scores nothing");
        r.OnScope(0.08, true);
        r.Advance(0.12);
        True(r.LiveScore > 0, "tracking scoped scores");

        r = New("wide_flick", 10, 1);
        r.OnScope(1, true);
        True(r.Finish().Scope.Count == 0, "no optic, no scope");
    }

    static void Scales()
    {
        LiveTarget[] a = new LiveTarget[4], b = new LiveTarget[4];
        RunOptions o = new RunOptions();
        o.Style.SizeScale = 1.5; o.Style.SpeedScale = 2;
        IScenarioRun x = New("track_react", 20, 3), y = Scenarios.Create("track_react", 20, 3, GameId.Valorant, o);
        x.Advance(6); y.Advance(3);
        x.GetTargets(a); y.GetTargets(b);
        Near(b[0].Yaw, a[0].Yaw, 0.3, "twice the speed is there in half the time");
        Near(b[0].RadiusDeg, a[0].RadiusDeg * 1.5, 1e-5, "size");
        x = New("reflex", 60, 3); y = Scenarios.Create("reflex", 60, 3, GameId.Valorant, o);
        x.Advance(59); y.Advance(59);
        TargetTrack p = x.Finish().Targets[0], q = y.Finish().Targets[0];
        Near(p.EndT - p.SpawnT, 1.0, 1e-6, "life"); Near(q.EndT - q.SpawnT, 0.5, 1e-6, "life at double speed");
        o.Style.SizeScale = 99;
        True(Scenarios.Create("micro", 10, 1, GameId.R6, o).Finish().SizeScale == 2.5, "size is limited");
    }

    static void Adaptive()
    {
        foreach (string id in new string[] { "wide_flick", "micro", "reflex", "peek", "timing_strafe", "track_smooth", "track_react", "scope_flick" })
        {
            double sum = 0;
            string line = "";
            foreach (double start in new double[] { 0.4, 1, 3 })
            {
                RunOptions o = new RunOptions();
                o.Adaptive = true; o.StartDifficulty = start;
                double ok = 0, all = 0, end = 0;
                for (int seed = 0; seed < 4; seed++)
                {
                    AdaptivePlayer.Play(Scenarios.Create(id, 180, seed, GameId.Valorant, o), seed, ref ok, ref all, ref end);
                }
                line += S(" from {0}: {1:0} % at {2:0.00};", start, 100 * ok / all, end / 4);
                sum += ok / all / 3;
                Near(100 * ok / all, 80, 8, id + " success from " + start);
            }
            Note("{0}:{1}", id, line);
        }
        RunOptions off = new RunOptions();
        off.StartDifficulty = 3;
        Near(Scenarios.Create("micro", 10, 1, GameId.Valorant, off).Difficulty, 1, 0, "not adaptive stays at 1");
    }

    /// <summary>Lands with a fixed scatter and keeps up with a fixed lag, so success depends on size and speed alone.</summary>
    static class AdaptivePlayer
    {
        public static void Play(IScenarioRun run, int seed, ref double ok, ref double all, ref double end)
        {
            Random dice = new Random(seed);
            LiveTarget[] live = new LiveTarget[4];
            List<double> hx = new List<double>(), hy = new List<double>();
            int id = -1;
            double shot = 0;
            const double dt = 0.004;
            for (int k = 1; !run.Finished; k++)
            {
                double t = k * dt;
                run.Advance(t);
                int n = run.GetTargets(live);
                bool second = t > run.Duration / 2;
                if (n == 0) continue;
                if (run.Info.IsTracking)
                {
                    hx.Add(live[0].Yaw); hy.Add(live[0].Pitch);
                    int then = Math.Max(0, hx.Count - 1 - 25);
                    if (second) { all++; if (live[0].Hot) ok++; }
                    run.OnMouse(t, (float)(hx[then] + 0.35 * Math.Sin(5 * t)), (float)(hy[then] + 0.35 * Math.Cos(4 * t)));
                    continue;
                }
                if (live[0].Id != id)
                {
                    id = live[0].Id;
                    Again = false;
                    shot = t + 0.35 + 0.25 * dice.NextDouble();
                    if (run.Info.IsScoped) { run.OnScope(t, false); run.OnScope(t + 0.001, true); }
                    if (second) all++;
                }
                if (t < shot) continue;
                double a = 2 * Math.PI * dice.NextDouble(), s = 0.45 * Math.Sqrt(-2 * Math.Log(1 - dice.NextDouble()));
                bool first = shot < double.MaxValue && !Again;
                bool hit = run.OnClick(t, (float)(live[0].Yaw + s * Math.Cos(a)), (float)(live[0].Pitch + s * Math.Sin(a)));
                if (hit) { if (second && first) ok++; Again = false; id = -1; }
                else { Again = true; shot = t + 0.3; }
                if (hit) continue;
            }
            Again = false;
            end += run.Difficulty;
        }
        static bool Again;
    }

    static void NoGarbage()
    {
        AppDomain.MonitoringIsEnabled = true;
        foreach (string id in new string[] { "wide_flick", "track_react", "switch_move", "speed_grid", "scope_track", "peek", "site_clear", "react_choice", "duel", "counter_strafe", "peek_out", "rooms" })
        {
            IScenarioRun run = New(id, 60, 1);
            LiveTarget[] live = new LiveTarget[4];
            Occluder[] walls = new Occluder[4];
            for (int i = 0; i < 2000; i++) { run.OnMouse(i / 8000.0, i, 0); run.GetTargets(live); }
            long before = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            Stopwatch w = Stopwatch.StartNew();
            int n = 0;
            for (int i = 2000; i < 400000; i++)
            {
                run.OnMouse(i / 8000.0, (float)(i * 0.0001), 0);
                if (i % 1000 == 0) run.OnKeys(i / 8000.0, i / 1000 % 4);
                if (i % 16 == 0) { run.Advance(i / 8000.0); run.GetTargets(live); run.GetOccluders(walls); n++; }
                if (i % 4000 == 0) run.OnClick(i / 8000.0, live[0].Yaw, live[0].Pitch);
            }
            long used = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before;
            Note("{0}: {1} bytes over 398000 reports, {2:0.00} microseconds each", id, used, w.Elapsed.TotalMilliseconds * 1000 / 398000);
            long points = 0;
            foreach (TargetTrack t in run.Finish().Targets) if (t.Points.Count > 320) points += t.Points.Count;
            // Lists that outgrow their first size double: at most 16 bytes x 4 per point.
            True(used < 100000 + 64 * points, "{0} allocated {1} bytes for {2} points", id, used, points);
        }
    }

    static void Ranked()
    {
        RunRecord r = New("micro", 60, 1).Finish();
        r.Duration = 60;
        True(Scenarios.IsRanked(r), "normal run");
        r.Mode = "balanced"; True(Scenarios.IsRanked(r), "balanced, full length");
        r.Duration = 30; True(!Scenarios.IsRanked(r), "short run"); r.Duration = 60;
        r.Mode = "sens"; True(!Scenarios.IsRanked(r), "sensitivity test"); r.Mode = "train";
        r.Adaptive = true; True(!Scenarios.IsRanked(r), "adaptive"); r.Adaptive = false;
        r.SizeScale = 1.1; True(!Scenarios.IsRanked(r), "bigger"); r.SizeScale = 1;
        r.SpeedScale = 0.9; True(!Scenarios.IsRanked(r), "slower"); r.SpeedScale = 1;
        r.ScenarioId = "warm_flick"; True(!Scenarios.IsRanked(r), "warm-up");
        r.ScenarioId = "sens_mix"; True(!Scenarios.IsRanked(r), "mix");
        r.ScenarioId = "sens_1ff"; True(!Scenarios.IsRanked(r), "test round");
        r.ScenarioId = "nonsense"; True(!Scenarios.IsRanked(r), "unknown");
    }
}
