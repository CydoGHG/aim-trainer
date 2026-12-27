// --selftest: a made-up player goes through the real screens and the real play loop, in a temporary folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AimTrainer.Core;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    public static partial class SelfTest
    {
        static int failed;
        static App a;
        static SimPlayer sim;
        static OffscreenTarget target;
        static Func<long> allocated;
        static long playBytes, playFrames;

        static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failed++;
        }

        /// <summary>server: address of a test server on this PC, or null.</summary>
        public static int Run(string server)
        {
            string dir = Path.Combine(Path.GetTempPath(), "AimTrainerSelfTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            FindCounter();
            try
            {
                using (AppWindow w = new AppWindow("Aim Trainer self test", true))
                {
                    a = new App(w, true);
                    a.PixelW = 1280; a.PixelH = 720;
                    target = new OffscreenTarget(1280, 720);
                    sim = new SimPlayer(7);
                    a.Input = sim;
                    a.OpenData(dir);
                    a.Home();
                    Setup();
                    Balanced();
                    PauseAndPrecision();
                    Scoped();
                    Warmup();
                    Leaderboard();
                    OnlineTest();
                    FriendsTest(server);
                    BrowserTest();
                    NavigationTest();
                    DisplayTest();
                    RecoilTest();
                    WalkKeys();
                    RoundsTest();
                    SensTest(dir);
                    Reload(dir);
                    Speed();
                    DataFolders(dir);
                    Lazy(dir);
                    target.Dispose();
                    a.Work.WaitIdle();
                    a.Dispose();
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
            Console.WriteLine(failed == 0 ? "All checks passed" : failed + " checks failed");
            return failed == 0 ? 0 : 1;
        }

        static void FindCounter()
        {
            MethodInfo m = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                ?? typeof(GC).GetMethod("_GetAllocatedBytesForCurrentThread", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (m != null && m.ReturnType == typeof(long) && m.GetParameters().Length == 0) allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), m);
            else
            {
                AppDomain.MonitoringIsEnabled = true;
                allocated = delegate { return AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize; };
            }
        }

        /// <summary>One frame, with whatever keys were put into the input before.</summary>
        static void Frame(double dt)
        {
            PlayScreen p = a.Current as PlayScreen;
            bool playing = p != null && p.IsRunning;
            if (playing) sim.Play(p.Session, dt); else sim.Wait(dt);
            a.Time += dt;
            target.Bind();
            long before = allocated();
            a.Frame();
            if (playing && p.IsRunning) { playBytes += allocated() - before; playFrames++; }
            a.U.In.ClearEdges();
        }

        static void Press(Action<UiInput> key) { key(a.U.In); Frame(0.01); }
        static void Enter() { Press(delegate(UiInput i) { i.Enter = true; }); }
        static void Escape() { Press(delegate(UiInput i) { i.Escape = true; }); }

        /// <summary>Plays and presses Enter on every break until the condition holds.</summary>
        static bool PlayUntil(Func<bool> done, double maxSeconds)
        {
            Screen last = null;
            for (double t = 0; t < maxSeconds; t += 1 / 125.0)
            {
                if (done()) return true;
                if (a.Current != last) { last = a.Current; if (last is PlayScreen) sim.NewRun(); }
                if (a.Current is SequenceScreen) { a.Work.WaitIdle(); Enter(); }
                else Frame(1 / 125.0);
            }
            return done();
        }

        static void Settle() { a.Work.WaitIdle(); Frame(0.01); Frame(0.01); }

        static void Setup()
        {
            Check(a.Current is SetupScreen, "first start asks for name and mouse settings");
            a.U.Focus("name");
            Press(delegate(UiInput i) { i.Typed.Append("J\u00F6rg \u00DCbel"); });
            Enter();
            Check(a.Current is SetupScreen, "nothing is assumed: empty settings do not go on");
            a.U.Focus("dpi");
            Press(delegate(UiInput i) { i.Typed.Append("800"); });
            a.U.Focus("sens");
            Press(delegate(UiInput i) { i.Typed.Append("0,38"); });
            Enter();
            Check(a.Current is HomeScreen && a.P.Name == "J\u00F6rg \u00DCbel" && a.P.Dpi == 800 && a.P.Sens == 0.38, "decimal comma and umlauts are accepted");
            Check(Math.Abs(a.Cm360 - 42.97) < 0.05, "0.38 at 800 DPI in Valorant is 43 cm/360");
        }

        static void Balanced()
        {
            Enter();
            Check(a.Current is SequenceScreen, "home starts the balanced test");
            Check(PlayUntil(delegate { return a.Current is BalancedResultScreen; }, 400), "the balanced test runs to its result");
            Settle();
            Check(a.P.BalancedTestDone && a.P.History.Count == 6, "six runs are in the profile");
            bool good = true;
            foreach (RunSummary s in a.P.History)
            {
                RunRecord r = a.Data.LoadRun(s.RunId);
                good &= r != null && s.Mode == "balanced" && r.ProfileId == a.P.Id && Math.Abs(r.Duration - 30) < 0.01 && r.Samples.Count > 1000;
            }
            Check(good, "every run is saved completely");
            RunSummary wide = a.P.History[0];
            Check(wide.OvershootPct > 25 && wide.OvershootPct > 2 * wide.UndershootPct, "the player's overshooting is found (" + Num.F(wide.OvershootPct, 0) + " %, built in: 45 %)");
            CoachReport c = Coach.Report(a.P);
            Check(c.HasEnoughData && Scenarios.Get(c.NextScenarioId) != null, "the coach names a next drill");
        }

        static void PauseAndPrecision()
        {
            RunRecord got = null;
            PlaySpec spec = Flows.Spec("wide_flick", 30, "train", null);
            spec.AutoStart = true;
            PlayScreen p = new PlayScreen(spec, delegate(RunRecord r) { got = r; a.Go(new HomeScreen()); }, a.Home);
            a.Go(p);
            PlayUntil(delegate { return p.IsRunning && p.Session.Now > 4; }, 20);
            double yaw = p.Session.Yaw;
            Escape();
            Check(p.IsPaused, "Escape pauses");
            double at = p.Session.Now;
            for (int i = 0; i < 100; i++) { sim.Play(p.Session, 0.02); Frame(0.02); }
            Check(p.Session.Now == at && Math.Abs(p.Session.Yaw - yaw) < 30, "time and aim stand still while paused");
            double k = Games.DegPerCount(a.P.Game, a.P.Sens);
            Check(Math.Abs(p.Session.Yaw - Math.Round(p.Session.Yaw / k) * k) < 1e-6, "the aim is a whole number of counts, nothing is smoothed");
            Enter();
            PlayUntil(delegate { return got != null; }, 60);
            Check(got != null && Math.Abs(got.Duration - 30) < 0.01, "the paused run still lasts 30 seconds");
            bool ordered = got != null;
            for (int i = 1; ordered && i < got.Samples.Count; i++) ordered = got.Samples[i].T >= got.Samples[i - 1].T;
            Check(ordered, "samples are in time order across the pause");
        }

        static void Scoped()
        {
            RunRecord got = null;
            PlaySpec spec = Flows.Spec("scope_quick", 30, "train", null);
            spec.Options.OpticId = "operator_1";
            spec.AutoStart = true;
            a.P.ScopeSens[RunSession.ScopeKey(a.P.Game, "operator_1")] = 0.8;
            PlayScreen p = new PlayScreen(spec, delegate(RunRecord r) { got = r; a.Go(new HomeScreen()); }, a.Home);
            a.Go(p);
            PlayUntil(delegate { return got != null; }, 60);
            Check(got != null && got.Scope.Count > 0 && got.OpticId == "operator_1", "scoping in is recorded");
            Check(got != null && Math.Abs(got.ScopeSensRatio - Optics.SensRatio(a.P.Game, "operator_1", 0.8)) < 1e-9, "the player's own scope sensitivity is used");
            int hits = 0;
            if (got != null) foreach (ClickEvent c in got.Clicks) if (c.Hit) hits++;
            Check(hits > 0, "scoped shots hit");
        }

        static void Warmup()
        {
            Warmup(Training.WarmupFor(a.P));
            Warmup(Training.TacticalWarmup);
            Warmup(Training.FirstBulletWarmup);
        }

        static void Warmup(Routine r)
        {
            int before = a.P.History.Count;
            Flows.Warmup(a, r);
            Check(PlayUntil(delegate { return a.Current is WarmScreen; }, r.TotalSeconds + 80), "the warm-up " + r.Name + " runs from start to end");
            Settle();
            bool unranked = a.P.History.Count == before + r.Steps.Count;
            for (int i = before; i < a.P.History.Count; i++) unranked &= !a.P.History[i].Ranked;
            Check(unranked, "warm-up runs are kept but not ranked");
        }

        static void Leaderboard()
        {
            a.RunSeconds = 60;
            Flows.Drill(a, "speed_grid", null);
            Enter();
            Check(PlayUntil(delegate { return a.Current is ResultScreen; }, 80), "a normal run ends on the result screen");
            Settle();
            ResultScreen res = (ResultScreen)a.Current;
            Check(res.Run != null && res.Run.Analysis != null && res.Run.Next.Count >= 1 && res.Run.Next.Count <= 3, "the result suggests one to three drills");
            Check(a.Best("speed_grid") != null, "a 60 second run is ranked");
            IList<LeaderboardRow> rows = a.Data.Leaderboard("speed_grid");
            Check(rows.Count == 1 && rows[0].Name == a.P.Name, "it is on the leaderboard");
            ScoreCard card;
            Check(ScoreCode.TryImport(ScoreCode.Export(a.P), out card) && card.Name == a.P.Name, "the score code can be read again");
            if (card != null)
            {
                card.ProfileId = "friend"; card.Name = "Friend";
                a.Data.SaveImport(card);
                Check(a.Data.Leaderboard("speed_grid").Count == 2, "a friend's code shows up on the leaderboard");
            }
        }

        /// <summary>The address is this PC with nothing behind it, so nothing leaves it; the waiting list shows what would be sent.</summary>
        static void OnlineTest()
        {
            Check(!a.OnlineThere, "without an address there is nothing about online scores");
            string file = Path.Combine(a.Data.DataDir, "online", a.P.Id, "online", "queue.json");
            a.Settings.OnlineProfiles.Add(a.P.Id);  // pre-0.3.1 consent did not identify a destination
            a.SetOnline("http://127.0.0.1:9");
            Check(a.OnlineThere && !a.OnlineOn && !a.OnlineAsked, "an older opt-in cannot send scores before the board is confirmed");
            a.Settings.OnlineProfiles.Remove(a.P.Id);
            a.RunSeconds = 60;
            Flows.Drill(a, "speed_grid", null);
            Enter();
            PlayUntil(delegate { return a.Current is ResultScreen; }, 80);
            Settle();
            a.SetOnline(null);
            Check(!File.Exists(file) || !File.ReadAllText(file).Contains("speed_grid"), "nothing is kept for sending while they are off");
            a.SetOnline("http://127.0.0.1:9");
            a.AnswerOnline(true);
            Flows.Drill(a, "speed_grid", null);
            Enter();
            PlayUntil(delegate { return a.Current is ResultScreen; }, 80);
            Settle();
            a.SetOnline(null);
            string text = File.Exists(file) ? File.ReadAllText(file) : "";
            Check(text.Contains("speed_grid"), "a ranked run waits for the connection");
            Check(text.IndexOf("Dpi", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("Sens", StringComparison.OrdinalIgnoreCase) < 0, "no mouse settings are in it");
            Profile other = a.Data.CreateProfile("Second"), first = a.P;
            a.Data.SaveProfile(other);
            a.Profiles.Add(other);
            a.SetOnline("http://127.0.0.1:9");
            a.Use(other);
            Check(!a.OnlineOn, "another player on this PC is asked separately");
            a.Use(first);
            Check(a.OnlineOn, "the first player's choice is kept");
            a.SetOnline("http://127.0.0.1:9/second");
            Check(!a.OnlineOn && !a.OnlineAsked, "another leaderboard asks for separate consent");
            a.AnswerOnline(true);
            a.SetOnline(null);
            string userDir = Path.Combine(a.Data.DataDir, "online", first.Id);
            string[] waiting = Directory.GetFiles(userDir, "queue.json", SearchOption.AllDirectories);
            bool separate = waiting.Length == 2;
            foreach (string path in waiting)
                if (path != file && File.ReadAllText(path).Contains("speed_grid")) separate = false;
            Check(separate, "a second server has its own queue without the first server's scores");
            a.SetOnline("http://127.0.0.1:9/second/");
            Check(a.OnlineOn, "trailing slash keeps the same board");
            a.AnswerOnline(false);
            a.SetOnline("http://127.0.0.1:9/");
            Check(a.OnlineOn && File.ReadAllText(file).Contains("speed_grid"), "the first board keeps its own choice and pending run");
            a.SetOnline(null);
            a.Settings = a.Data.LoadSettings();
            a.SetOnline("http://127.0.0.1:9/");
            Check(a.OnlineOn && a.Settings.FirstBoards.ContainsKey(first.Id), "confirmed server and opt-in survive reloading settings");
            a.AnswerOnline(false);
            a.SetOnline(null);
        }

        static void Key(RunSession s, long at, int scan, bool up)
        {
            InputEvent e = new InputEvent();
            e.Qpc = at; e.Key = scan; e.KeyUp = up;
            if (s.Running) s.Process(ref e); else s.Hold(ref e);
        }

        static void BrowserTest()
        {
            float x = a.U.X0;
            LibraryScreen library = new LibraryScreen();
            a.Go(library); Frame(0.01);
            Click(x + 922, 121);
            Check(a.Settings.LibraryLayout == 1, "five-column cards");
            Click(x + 1060, 121);
            Check(a.Settings.LibraryLayout == 2, "two-column details");
            Click(x + 820, 121);
            Click(x + 427, 178);
            Check(a.Settings.Bookmarks.Contains("wide_flick"), "saved a drill");
            Click(x + 95, 209);
            Click(x + 335, 222);
            Check(a.Current is PlayScreen && ((PlayScreen)a.Current).Session.Run.Info.Id == "wide_flick", "open a bookmark");
            Escape();
            Check(a.Current == library, "back to the filtered library");
            Click(x + 427, 178);
            Check(a.Settings.Bookmarks.Count == 0, "remove bookmark");
            Click(x + 90, 177);
            Click(x + 80, 119);
            Press(delegate(UiInput i) { i.Typed.Append("Smoke one tap"); });
            Enter();
            Check(a.Current is PlayScreen && ((PlayScreen)a.Current).Session.Run.Info.Id == "smoke_tap", "search and start the only matching drill");
            Escape();
            a.Go(new SettingsScreen { Tab = 2 });
            Click(x + 354, 411);
            Press(delegate(UiInput i) { i.Scan = 0x36; });
            Check(a.Settings.MoveKeys[4] == 0x36, "remap the walk binding");
            Click(x + 65, 521);
            Check(a.Settings.MoveKeys[4] == 0x2A, "restore the default walk binding");
            a.Home();
        }

        static void WalkKeys()
        {
            RunSession s = new RunSession(Flows.Spec("counter_strafe", 60, "train", null), a.P, false, 240);
            s.MoveKeys = new int[] { 0x14B, 0x14D, 0x148, 0x150 };
            long sec = Clock.Frequency, at = 100 * sec;
            RunSession walk = new RunSession(Flows.Spec("peek_out", 60, "train", null), a.P, false, 240);
            walk.WalkByDefault = true;
            walk.Start(at); Key(walk, at, 0x20, false);
            walk.Advance(at + sec / 4);
            Check(walk.Walk.Walking && Math.Abs(walk.Walk.Speed - Walker.Slow) < 1e-6, "walk by default");
            Key(walk, at + sec / 4, 0x2A, false);
            walk.Advance(at + sec / 2);
            Check(!walk.Walk.Walking && Math.Abs(walk.Walk.Speed - Walker.Full) < 1e-6, "Shift to run with inverted controls");
            Key(s, at, 0x14D, false);
            s.Start(at);
            s.Advance(at + sec / 2);
            Check(s.Walk.X > 1.5 && !s.Walk.Exact, "a key held down before the start counts from the start");
            Key(s, at + sec / 2, 0x20, true); Key(s, at + sec / 2, 0x1E, false);
            s.Advance(at + sec);
            Check(s.Walk.X > 4, "other keys do nothing");
            s.Pause(at + sec);
            double x = s.Walk.X;
            s.Start(at + 5 * sec);
            s.Advance(at + 6 * sec);
            Check(s.Walk.Exact && s.Walk.X - x < 0.5, "a pause lets go of the keys");

            // Rooms: all four keys, relative to where the player looks
            s = new RunSession(Flows.Spec("rooms", 60, "train", null), a.P, false, 240);
            s.MoveKeys = new int[] { 0x1E, 0x20, 0x11, 0x1F };
            Check(s.Walk.Plan != null && s.Walk.Z == -2.5, "the rooms are there before the start");
            s.Start(at);
            Key(s, at, 0x11, false);
            s.Advance(at + sec / 4);
            Check(s.Walk.Z > -2 && Math.Abs(s.Walk.X) < 1e-9, "the key for ahead walks ahead");
            Key(s, at + sec / 4, 0x11, true); Key(s, at + sec / 4, 0x1F, false);
            s.Advance(at + sec);
            Check(s.Walk.Z < -2.5, "and the one for back walks back");
            Key(s, at + sec, 0x1F, true);
            s.Yaw = 90;
            InputEvent turn = new InputEvent();
            turn.Qpc = at + sec; turn.Dx = 1;
            s.Process(ref turn);
            Key(s, at + sec + 1, 0x11, false);
            double wasX = s.Walk.X;
            s.Advance(at + sec + sec / 2);
            Check(s.Walk.X - wasX > 1.5, "ahead is where the player looks");

            int[] before = a.Settings.MoveKeys;
            Flows.Drill(a, "counter_strafe", null);
            Settle();
            Click(738, 354);
            Press(delegate(UiInput i) { i.Scan = 0x10; });
            Check(a.Settings.MoveKeys[0] == 0x10 && a.Data.LoadSettings().MoveKeys[0] == 0x10, "a new key is chosen and saved");
            Click(738, 354);
            Press(delegate(UiInput i) { i.Scan = before[1]; });
            Check(a.Settings.MoveKeys[0] == before[1] && a.Settings.MoveKeys[1] == 0x10, "a key in use changes places");
            Click(738, 354);
            Escape();
            Check(a.Current is PlayScreen && a.Settings.MoveKeys[0] == before[1], "Escape only stops waiting for a key");
            a.Settings.MoveKeys = before;
            a.SaveSettings();
        }

        static void RoundsTest()
        {
            foreach (ScenarioInfo info in Scenarios.All)
            {
                if (info.Rounds == 0) continue;
                a.Adaptive = !info.CanAdapt;        // must not matter here
                Flows.Drill(a, info.Id, null);
                Enter();
                bool ended = PlayUntil(delegate { return a.Current is ResultScreen; }, 300);
                Settle();
                ResultScreen res = a.Current as ResultScreen;
                bool ok = ended && res != null && res.Run != null && res.Run.Analysis != null && res.Run.Analysis.Rounds != null
                    && (info.Lives > 0 ? res.Run.Analysis.Rounds.Played - res.Run.Analysis.Rounds.Won == info.Lives : res.Run.Analysis.Rounds.Played == info.Rounds) && res.Run.Summary.Ranked;
                int won = 0, hits = 0;
                if (ok)
                {
                    foreach (Try t in RoundView.Tries(res.Run.Record, res.Run.Analysis)) { if (t.Won) won++; if (t.End == TryEnd.Hit) hits++; }
                    ok = won == res.Run.Analysis.Rounds.Won && hits == res.Run.Analysis.Rounds.Hit;
                }
                if (ok && info.ScoreRule == ScoreRule.Count) ok = RoundView.Hits(res.Run.Summary.Score) == hits;
                Check(ok, info.Name + " ends after " + (info.Lives > 0 ? "the third miss" : info.Rounds + " rounds") + ", is ranked, and the single tries add up (" + won + " won)");
                if (ok && info.IsFlash) ReplayTest(res);
                if (ok && info.IsSpray) SprayReplayTest(res);
                if (ok && info.IsSmoke) ReviewTest(res);
                if (ok && info.Id == "counter_strafe") StopReviewTest(res);
            }
            a.Adaptive = true;
            Flows.Drill(a, "react_peek", null);
            Enter();
            PlayUntil(delegate { return a.Current is ResultScreen; }, 300);
            Settle();
            ResultScreen peek = a.Current as ResultScreen;
            Check(peek != null && peek.Run != null && peek.Run.Analysis.Peeks.Count == 15 && !peek.Run.Summary.Ranked && peek.Run.Record.Adaptive, "adaptive peeks end after 15 and are not ranked");
            a.Adaptive = false;
        }

        static void StopReviewTest(ResultScreen res)
        {
            var sample = new RunBreakdown.Attempt { FirstMs = -75, Step = new StepResult { GoT = 1 } };
            Check(!ResultScreen.FirstAfterCue(sample).HasValue, "an early click alone does not count as a stop");
            sample.Step.ShotT = 1.125;
            Check(ResultScreen.FirstAfterCue(sample) == 125 && sample.FirstMs == -75, "Stops uses the first shot after the cue, Timing keeps the early click");
            float x = a.U.X0;
            Click(x + 565, 48);
            Check(res.Tab == 3, "open stop margins");
            Click(x + 515, 236);
            Click(x + 948, 519);
            ReplayScreen p = a.Current as ReplayScreen;
            Check(p != null && p.Selected == 18, "next page of stop margins opens the nineteenth attempt");
            if (p != null) Escape();
        }

        static void ReviewTest(ResultScreen res)
        {
            float x = a.U.X0;
            Click(x + 420, 48);
            Check(res.Tab == 1, "open timing");
            Click(x + 122, 378);  // second bar for both 16 and 18 visible attempts
            Click(x + 948, 519);
            ReplayScreen p = a.Current as ReplayScreen;
            Check(p != null && p.Selected == 1, "timing opens the selected peek");
            if (p == null) return;
            Press(delegate(UiInput i) { i.NextTab = true; });
            Check(p.View == 1 && p.Selected == 1, "tabbing into head height keeps the selected peek");
            Press(delegate(UiInput i) { i.PreviousTab = true; });
            Check(p.View == 0 && p.Selected == 1, "tabbing back to the path keeps the selection");
            Escape();
            Check(a.Current == res && res.Tab == 1, "return to timing");
            Click(x + 535, 48);
            Check(res.Tab == 2, "open shot map");
            Click(x + 948, 519);
            p = a.Current as ReplayScreen;
            Check(p != null && Math.Abs(p.Playhead - res.Run.Record.Clicks[0].T) < 1e-6, "map opens exactly at the first shot");
            if (p == null) return;
            double before = p.Playhead;
            Click(x + 832, 49);
            Check(Math.Abs(p.Playhead - before - 0.001) < 1e-7, "advance by one millisecond");
            Click(x + 1060, 48);
            Check(p.DistanceGraph, "switch to aim error");
            Escape();
            Click(x + 648, 48);
            Check(res.Tab == 3, "compare halves and sides");
            Click(x + 760, 48);
            Check(res.Tab == 4, "recent run history");
            Press(delegate(UiInput i) { i.NextTab = true; });
            Check(res.Tab == 0, "Ctrl+Tab wraps from history to overview");
            Press(delegate(UiInput i) { i.PreviousTab = true; });
            Check(res.Tab == 4, "Ctrl+Shift+Tab wraps back to history");
        }

        static void ReplayTest(ResultScreen result)
        {
            float left = a.U.X0;
            Click(left + 120, 236);
            ReplayScreen replay = a.Current as ReplayScreen;
            Check(replay != null && replay.Selected == 1, "clicking the second result opens its replay");
            if (replay == null) return;
            Click(left + 1040, 100);
            Click(left + 190, 265);
            Check(replay.View == 1 && replay.Selected == 3, "compare rounds and select the fourth column");
            Click(left + 80, 480);
            int index = result.Run.Analysis.Flash.ByKind[(int)FlashKind.Quick].WorstRound;
            Check(replay.View == 0 && replay.Selected == index, "the quick throw card selects the longest blind time");
            if (index >= 0)
            {
                FlashResult f = result.Run.Analysis.Flashes[index];
                FlashTrack orb = result.Run.Record.Flashes.Find(delegate(FlashTrack track) { return track.TargetId == f.TargetId; });
                Check(Math.Abs(replay.Playhead - orb.PopT) < 1e-6, "jump to the exact detonation");
                Click(left + 188, 680);
                Click(left + 391, 680);
                replay.Seek(0.999);
                Click(left + 42, 680);
                Frame(0.08);
                double start = replay.Playhead;
                Frame(0.08);
                Check(start < orb.PopT && Math.Abs(replay.Playhead - start - 0.04) < 1e-6, "loop wraps and runs at half speed");
            }
            Escape();
            Check(a.Current == result, "leaving replay returns to the same results");
        }

        static void SensTest(string folder)
        {
            double sens = a.P.Sens;
            Flows.Sens(a, SensKind.Quick);
            PlayUntil(delegate { SequenceScreen q = a.Current as SequenceScreen; return q != null && q.Index == 3; }, 200);
            Escape();
            PlayUntil(delegate { return a.Current is SensScreen; }, 5);
            Settle();
            Check(a.P.SensPoints.Count == 3, "stopping early keeps the finished rounds");
            SensTestPlan rest = SensTestPlan.Open(new Store(folder).LoadProfiles().Find(delegate(Profile q) { return q.Id == a.P.Id; }).SensPoints, a.UtcNow);
            Check(rest != null && rest.Done == 3 && rest.Rounds.Count == 7, "the rest of a stopped test is still known after a restart");
            Enter();
            Check(a.Current is SequenceScreen, "Enter goes on with it");
            Check(PlayUntil(delegate { return a.Current is SensScreen; }, 400), "the sensitivity test runs to its result");
            Settle();
            Check(a.P.SensPoints.Count == 10, "ten rounds are scored");
            HashSet<string> tested = new HashSet<string>();
            foreach (SensPoint q in a.P.SensPoints) tested.Add(Num.F(q.Cm360, 2));
            Check(tested.Count == 5, "five different values were really played");
            Check(a.P.SensPoints.TrueForAll(delegate(SensPoint q) { return q.Sections != null && q.Sections.Count == 9; }), "every round holds all nine scenarios");
            rest = SensTestPlan.Extend(a.P.SensPoints, a.UtcNow);
            Check(SensTestPlan.Open(a.P.SensPoints, a.UtcNow) == null && rest != null && rest.Rounds.Count == 20, "two more parts make a full test of it");
            Check(SensFinder.Fit(a.P.SensPoints, a.Cm360, DateTime.UtcNow).HasResult, "the finder has an answer");
            Check(a.P.Sens == sens, "the sensitivity is never changed by itself");
            Check(a.P.SensPoints.TrueForAll(delegate(SensPoint q) { return q.Game == GameId.Valorant && q.Mode == "sens" && q.Parts != null; }), "every round keeps its game and all its parts");
            SwitchGame();
        }

        static void Click(float x, float y)
        {
            Press(delegate(UiInput i) { i.MouseX = x; i.MouseY = y; i.Pressed = true; });
            a.U.In.MouseX = a.U.In.MouseY = -1000;
        }

        /// <summary>Clicks a game in the settings.</summary>
        static void PickGame(GameId g)
        {
            a.Go(new SettingsScreen());
            Frame(0.01);
            float cell = (530 - 16) / 3f;
            Click(a.U.X0 + (int)g % 3 * (cell + 8) + 20, 170 + 24 + (int)g / 3 * 40 + 10);
        }

        static void SwitchGame()
        {
            Dictionary<GameId, double> score = new Dictionary<GameId, double>();
            foreach (GameId g in new GameId[] { GameId.Valorant, GameId.Apex })
            {
                a.P.Game = g;
                a.Go(new SensScreen());
                Frame(0.01);
                double all = 0, want = 0;
                foreach (SensStep s in ((SensScreen)a.Current).Result.Steps) all += s.Score * s.Rounds;
                foreach (SensPoint q in a.P.SensPoints) want += SensScore.Total(q, g);
                score[g] = all;
                Check(Math.Abs(all / want - 1) < 0.03, "the finder weighs the rounds for " + Games.Get(g).Name);
            }
            Check(Math.Abs(score[GameId.Valorant] - score[GameId.Apex]) > 0.1 && a.P.SensPoints.TrueForAll(delegate(SensPoint q) { return q.Game == GameId.Valorant; }),
                "another game counts the same rounds differently and leaves them as they were");
            a.P.Game = GameId.Valorant;

            double sens = a.P.Sens, cm = a.Cm360;
            PickGame(GameId.R6);
            Check(a.P.Game == GameId.R6 && Math.Abs(a.Cm360 / cm - 1) < 0.15, "switching the game keeps the feel as closely as the game allows");
            Click(a.U.X0 + 20, 204);
            Check(a.P.Game == GameId.Valorant && a.P.Sens == sens, "switching there and back changes nothing");

            // Slider plus file, as one number in the profile: the round then really has the wanted cm/360.
            SensSetting six = Games.Setting(GameId.R6, cm, a.P.Dpi);
            double both = Math.Round(six.Sens * six.Multiplier / Games.R6Multiplier, 5);
            Check(!six.Close && Math.Abs(Games.Cm360(GameId.R6, both, a.P.Dpi) / cm - 1) < 0.001, "Rainbow Six with its file reaches the exact value");
        }

        static void Reload(string dir)
        {
            a.Work.WaitIdle();
            Store again = new Store(dir);
            List<Profile> l = again.LoadProfiles();
            Profile p = l.Find(delegate(Profile q) { return q.Id == a.P.Id; });
            Check(l.Count == a.Profiles.Count && p != null && p.Name == a.P.Name && p.History.Count == a.P.History.Count && p.SensPoints.Count == 10
                && again.LoadWarnings.Count == 0, "everything is on disk and loads again");
        }

        static void Speed()
        {
            Check(playFrames > 1000 && playBytes / (double)playFrames < 1, "no memory is allocated while playing (" + playBytes + " bytes in " + playFrames + " frames)");
            float[] ms = new float[a.Stats.Frames];
            Array.Copy(a.Stats.Ms, ms, ms.Length);
            Array.Sort(ms);
            Console.WriteLine("INFO processor time per frame at 1280x720: median " + Num.F(ms[ms.Length / 2], 3) + " ms, 99 % below " + Num.F(ms[ms.Length * 99 / 100], 3)
                + " ms, worst " + Num.F(ms[ms.Length - 1], 2) + " ms, " + ms.Length + " frames");
            // With the graphics card's work included, at a common monitor size
            OffscreenTarget small = target;
            using (OffscreenTarget big = new OffscreenTarget(2560, 1440))
            {
                target = big;
                a.PixelW = 2560; a.PixelH = 1440;
                PlaySpec spec = Flows.Spec("switch", 30, "train", null);
                spec.AutoStart = true;
                PlayScreen p = new PlayScreen(spec, delegate(RunRecord r) { a.Go(new HomeScreen()); }, a.Home);
                a.Go(p);
                List<double> full = new List<double>();
                PlayUntil(delegate { return p.IsRunning; }, 10);
                sim.NewRun();
                for (int i = 0; i < 1500; i++)
                {
                    long t = Clock.Now;
                    Frame(1 / 500.0);
                    Gl.Finish();
                    full.Add(Clock.Seconds(Clock.Now - t) * 1000);
                }
                full.Sort();
                Console.WriteLine("INFO whole frame with graphics card at 2560x1440: median " + Num.F(full[full.Count / 2], 2) + " ms, 99 % below " + Num.F(full[full.Count * 99 / 100], 2)
                    + " ms (" + Gl.Renderer + ")");
                Check(full[full.Count / 2] < 6, "a frame takes less than 6 ms");
                a.Go(new HomeScreen());
            }
            target = small;
            a.PixelW = 1280; a.PixelH = 720;
        }

        static void DataFolders(string dir)
        {
            string exe = Path.Combine(dir, "copy");
            Directory.CreateDirectory(exe);
            Check(Program.DataDir(exe, @"C:\L") == @"C:\L\AimTrainerData", "an installed copy keeps data in the user's folder");
            File.WriteAllText(Path.Combine(exe, "portable.txt"), "");
            Check(Program.DataDir(exe, @"C:\L") == Path.Combine(exe, "data"), "a portable copy keeps data beside itself");
        }

        /// <summary>Every page opens and draws with this profile's data.</summary>
        static void Lazy(string dir)
        {
            Screen[] all = { new HomeScreen(), new LibraryScreen(), new TrainingScreen(), new SensScreen(), new ProgressScreen(null), new LeaderboardScreen(null),
                new SettingsScreen(), new TargetScreen(a.Home), new ProfilesScreen(), new MovementScreen("wide_flick", a.Home), new MovementScreen("track_smooth", a.Home) };
            foreach (Screen s in all)
            {
                a.Go(s);
                Frame(0.01);
                Settle();
                Escape();
                a.Work.WaitIdle();
            }
            Check(!File.Exists(Path.Combine(dir, "error.log")), "every page opens and closes without an error");
        }
    }
}
