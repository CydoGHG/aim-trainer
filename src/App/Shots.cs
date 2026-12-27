// --shots <folder>: every screen from made-up data as PNG, behind a hidden window. The real data folder is not touched.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;
using AimTrainer.Online;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    public static partial class Shots
    {
        static App a;
        static string outDir;
        static SimPlayer sim;
        static readonly DateTime now = new DateTime(2026, 12, 24, 17, 0, 0, DateTimeKind.Utc);
        static readonly int[][] sizes = { new int[] { 2560, 1440 }, new int[] { 1280, 720 } };
        static OffscreenTarget[] targets;
        static int count;

        public static int Run(string dir)
        {
            outDir = dir;
            Directory.CreateDirectory(dir);
            string data = Path.Combine(Path.GetTempPath(), "AimTrainerShots-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(data);
            try
            {
                using (AppWindow w = new AppWindow("Aim Trainer pictures", true))
                {
                    a = new App(w, true);
                    a.FixedNow = now;
                    sim = new SimPlayer(3);
                    a.Input = sim;
                    a.OpenData(data);
                    targets = new OffscreenTarget[sizes.Length];
                    for (int i = 0; i < sizes.Length; i++) targets[i] = new OffscreenTarget(sizes[i][0], sizes[i][1]);
                    All();
                    a.Work.WaitIdle();
                    foreach (OffscreenTarget t in targets) t.Dispose();
                    a.Dispose();
                }
            }
            finally
            {
                try { Directory.Delete(data, true); } catch (IOException) { }
            }
            Console.WriteLine(count + " pictures in " + dir);
            return 0;
        }

        static void Shot(string name) { Shot(name, null, 0, 0); }

        /// <summary>mx, my: where the mouse is, in virtual units. 0, 0 = away.</summary>
        static void Shot(string name, Action before, float mx, float my)
        {
            a.Work.WaitIdle();
            for (int i = 0; i < sizes.Length; i++)
            {
                a.PixelW = sizes[i][0]; a.PixelH = sizes[i][1];
                a.U.In.ClearEdges();
                a.U.In.MouseX = mx == 0 ? -1000 : mx; a.U.In.MouseY = my == 0 ? -1000 : my;
                targets[i].Bind();
                a.Frame();
                a.Work.WaitIdle();
                if (before != null) before();
                targets[i].Bind();
                a.Frame();
                targets[i].SavePng(Path.Combine(outDir, name + "_" + sizes[i][1] + ".png"));
                count++;
            }
        }

        static void Show(string name, Screen s) { a.Notice = null; a.Go(s); Shot(name); }

        // ---- made-up data ----

        static RunRecord Record(string id, double seconds, string mode, DateTime when, SimPlayer p, int seed, RunOptions o)
        {
            PlaySpec s = Flows.Spec(id, seconds, mode, o);
            s.Seed = seed;
            RunRecord r = p.Whole(s, a.P, when);
            r.Id = "demo" + id.Replace("_", "") + seed + mode;
            return r;
        }

        static RunSummary Add(RunRecord r)
        {
            RunAnalysis an = Analyzer.Analyze(r);
            RunSummary s = Analyzer.Summarize(r, an);
            a.Data.SaveRun(r);
            a.P.History.Add(s);
            return s;
        }

        static void Fill()
        {
            // Two drills with a real history that gets better, one run of the others
            for (int i = 0; i < 12; i++)
            {
                SimPlayer p = new SimPlayer(100 + i);
                p.Over = 0.55 - i * 0.022 + (i % 3) * 0.04; p.Under = 0.08 + (i % 4) * 0.03; p.Reaction = 0.27 - i * 0.004; p.Pace = 0.7 + i * 0.04;
                Add(Record("wide_flick", 60, "train", now.AddDays(-34 + i * 3).AddMinutes(i * 13), p, 1000 + i, null));
                if (i % 2 == 0)
                {
                    p = new SimPlayer(200 + i);
                    p.TrackLag = 0.13 - i * 0.004; p.Tremble = 0.05 - i * 0.002;
                    Add(Record("track_smooth", 60, "train", now.AddDays(-33 + i * 3), p, 2000 + i, null));
                }
            }
            string[] rest = { "react_simple", "range_medium", "angle_hold", "micro", "switch", "track_react", "speed_grid", "timing_strafe", "scope_flick", "peek", "react_peek", "flash" };
            for (int i = 0; i < rest.Length; i++)
            {
                SimPlayer p = new SimPlayer(300 + i);
                p.Over = 0.3;
                Add(Record(rest[i], 60, "train", now.AddDays(-2).AddMinutes(i * 3), p, 3000 + i, null));
            }
            a.P.BalancedTestDone = true;
            a.P.History.Sort(delegate(RunSummary x, RunSummary y) { return x.StartedUtc.CompareTo(y.StartedUtc); });
        }

        // ---- every state ----

        static void Moves()
        {
            // A wrist that bends its way upwards, more so to one side, over ten runs that get straighter
            Profile before = a.P, p = a.Data.CreateProfile("Alex");
            p.Dpi = 800; p.Sens = 0.35; p.SettingsConfirmed = true;
            a.Profiles.Add(p);
            a.Use(p);
            Show("75_movement_none", new MovementScreen("micro", a.Home));
            for (int i = 0; i < 10; i++)
            {
                SimPlayer s = new SimPlayer(500 + i);
                Random r = new Random(i);
                double less = i * 0.004;
                s.Over = 0.25; s.Under = 0.12;
                s.Bend = delegate(double x, double y) { return (x < 0 && y > 0.4 * -x ? 0.16 : 0.09) - less + 0.05 * (r.NextDouble() - 0.5); };
                s.Bend = Once(s.Bend);
                Add(Record("wide_flick", 60, "train", now.AddDays(-20 + 2 * i), s, 5000 + i, null));
            }
            SimPlayer straight = new SimPlayer(600);
            Add(Record("micro", 60, "train", now.AddDays(-1), straight, 5100, null));
            RunRecord walk = Record("timing_strafe", 60, "train", now.AddDays(-1), straight, 5101, null);
            Add(walk);
            RunSummary last = p.History.Find(delegate(RunSummary s) { return s.RunId == "demowideflick5009train"; });
            RunRecord run = a.Data.LoadRun(last.RunId);
            RunAnalysis an = Analyzer.Analyze(run);
            MovementScreen m = new MovementScreen(run, an, a.Home);
            Show("75_movement_run", m);
            m.Pick(1, -1); Shot("75_movement_last_runs");
            m.Pick(1, 3); Shot("75_movement_up_left");
            m.Pick(1, -1); Shot("75_movement_hover", null, a.U.X0 + 1000, 260);
            for (int i = 0; i < 3; i++)
            {
                SimPlayer s = new SimPlayer(700 + i);
                Random r = new Random(i);
                s.Over = 0.1; s.Under = 0.05; s.BendSlow = 1;
                s.Bend = Once(delegate(double x, double y) { return (x > 0 && y < -0.4 * x ? -0.24 : -0.08) + 0.08 * (r.NextDouble() - 0.5); });
                Add(Record("flick_long", 60, "train", now.AddHours(-3 + i), s, 5200 + i, null));
            }
            Show("75_movement_costs", new MovementScreen("flick_long", a.Home));
            m = new MovementScreen("flick_long", a.Home);
            m.Pick(0, 7); Show("75_movement_large_bend", m);
            m = new MovementScreen("flick_long", a.Home);
            m.Pick(1, -1); Show("75_movement_all_drills", m);
            Show("75_movement_straight", new MovementScreen("micro", a.Home));
            Show("75_movement_moving", new MovementScreen("timing_strafe", a.Home));
            Show("75_movement_tracking", new MovementScreen("track_smooth", a.Home));
            Show("75_movement_progress", new ProgressScreen("wide_flick"));
            a.Use(before);
            a.Profiles.Remove(p);
        }

        /// <summary>Rolls its dice once for each flick, not at every report.</summary>
        static Func<double, double, double> Once(Func<double, double, double> f)
        {
            double x0 = 0, y0 = 0, v = 0;
            return delegate(double x, double y) { if (x != x0 || y != y0) { x0 = x; y0 = y; v = f(x, y); } return v; };
        }

        static void All()
        {
            Show("01_setup_empty", new SetupScreen(null));
            Show("02_setup_problem", new SetupScreen(null).With("J\u00FCrgen M\u00FCller-L\u00FCdenscheid", "800", "35"));

            Profile p = a.Data.CreateProfile("Alex");
            p.Dpi = 800; p.Sens = 0.35; p.SettingsConfirmed = true;
            a.Profiles.Add(p);
            a.Use(p);
            Show("03_home_new", new HomeScreen());
            Show("04_progress_empty", new ProgressScreen(null));
            Show("05_leaderboard_empty", new LeaderboardScreen(null));
            Show("06_sens_intro", new SensScreen());
            Show("07_training_new", new TrainingScreen());

            Fill();
            a.Data.SaveProfile(p);
            Show("10_home", new HomeScreen());
            a.OpenFind();
            Shot("10_find");
            a.U.In.Typed.Append("smoke");
            a.Frame();
            Shot("10_find_smoke");
            Show("11_library", new LibraryScreen());
            Shot("12_library_hover", null, a.U.X0 + 366, 205);
            a.Settings.LibraryLayout = 1;
            Show("11_library_five", new LibraryScreen());
            a.Settings.LibraryLayout = 2;
            Show("11_library_details", new LibraryScreen());
            a.Settings.LibraryLayout = 0;
            Show("13_library_group", new LibraryScreen("Situations"));
            Show("13_library_movement", new LibraryScreen("Spray and movement"));
            Show("14_progress_rounds", new ProgressScreen("range_medium"));
            Show("14_progress_one_flick", new ProgressScreen("micro"));
            Show("14_progress_one_tracking", new ProgressScreen("track_react"));
            Show("14_progress_one_reaction", new ProgressScreen("react_simple"));
            Flows.Drill(a, "react_simple", null);
            Shot("15_play_ready_rounds");

            Flows.Drill(a, "wide_flick", null);
            Shot("20_play_ready");
            sim.Absolute = true;
            Shot("20_play_ready_inexact");
            Flows.Sens(a, SensKind.Quick);
            Shot("31_sens_start_inexact");
            sim.Absolute = false;
            a.LastOptic = "operator_1";
            Flows.Drill(a, "scope_flick", null);
            Shot("21_play_ready_scope");
            Playing("22_play_running", "switch", null, 6, false);
            RunOptions cubes = new RunOptions();
            cubes.Style.Shape = TargetShape.Cube; cubes.Style.Color = "#FF8A3D"; cubes.Style.Outline = true;
            Playing("23_play_cubes", "speed_grid", cubes, 5, false);
            RunOptions squares = new RunOptions();
            squares.Style.Shape = TargetShape.Square;
            Playing("24_play_tracking", "track_smooth", squares, 8, false, On);
            Playing("24_play_on_ball", "track_smooth", null, 8, false, On);
            RunOptions cube = new RunOptions();
            cube.Style.Shape = TargetShape.Cube;
            Playing("24_play_on_cube", "track_smooth", cube, 8, false, On);
            Playing("24_play_over_ball", "wide_flick", null, 2, false, Over);
            Playing("24_play_over_cube", "wide_flick", cube, 2, false, Over);
            Playing("24_play_over_square", "wide_flick", squares, 2, false, Over);
            RunOptions scope = new RunOptions();
            scope.OpticId = "marshal";
            Playing("25_play_scope", "scope_track", scope, 7, false, On);
            Playing("25_play_scope_over", "scope_flick", scope, 2, false, delegate(RunSession r) { return r.Scoped && Over(r); });
            Playing("26_play_paused", "wide_flick", null, 6, true);
            Count("27_play_countdown", "micro");
            Playing("28_play_peek", "peek", null, 5, false);

            Playing("29_play_signal_wait", "react_choice", null, 0.5, false, TargetState.Waiting);
            Playing("29_play_signal_go", "react_choice", null, 0.5, false, TargetState.Go);
            Playing("29_play_go", "react_gonogo", null, 1, false, TargetState.Go);
            Playing("29_play_leave", "react_gonogo", null, 1, false, TargetState.Leave);
            Playing("29_play_react", "react_simple", null, 0.5, false, TargetState.Go);
            Playing("29_play_react_ms", "react_simple", null, 5, false, delegate(RunSession r) { return r.Run.LastMs > 0 && Has(r, TargetState.Waiting); });
            Playing("34_peek_wait", "react_peek", null, 0.6, false, TargetState.Waiting);
            Playing("34_peek_half", "react_peek", null, 1, false, delegate(RunSession r) { double o = Out(r); return o > -0.4 && o < 0.4; });
            Playing("34_peek_out", "react_peek", null, 1, false, delegate(RunSession r) { return Out(r) > 2.2; });
            Playing("34_peek_ms", "react_peek", null, 6, false, delegate(RunSession r) { return r.Run.LastMs > 0 && Has(r, TargetState.Waiting); });
            Playing("34_peek_cube", "react_peek", cubes, 1, false, delegate(RunSession r) { return Out(r) > 2.2; });
            Count("34_peek_hint", "react_peek");
            Flows.Drill(a, "react_peek", null);
            Shot("34_peek_ready");
            Playing("35_peek_shot", "react_peek", null, 1, false, delegate(RunSession r) { return Shot(r, 0.15); }, Asleep);
            Playing("35_peek_late", "react_peek", null, 1, false, delegate(RunSession r) { return r.Run.LastLateMs > 60 && Has(r, TargetState.Waiting); }, Made(1.15, 105, 0));
            Playing("36_flash_orb", "flash", null, 1, false, delegate(RunSession r) { return r.Flash.Flying && Math.Abs(r.Flash.Yaw) < 8 && Math.Abs(r.Yaw) < 5; }, Stares);
            Playing("36_flash_away", "flash", null, 1, false, delegate(RunSession r) { return r.Flash.Flying && Math.Abs(r.Yaw) > 60; });
            Playing("36_flash_blind", "flash", null, 1, false, delegate(RunSession r) { return r.Flash.Cover > 0.9; }, Stares);
            Playing("36_flash_fading", "flash", null, 1, false, delegate(RunSession r) { return r.Flash.Cover > 0.3 && r.Flash.Cover < 0.5 && r.Run.RoundsDone > 0 && Out(r) > 1; }, Stares);
            Playing("36_flash_enemy", "flash", null, 5, false, delegate(RunSession r) { return Out(r) > 1.5 && r.Run.LastMs > 0; });
            a.Settings.DarkFlash = true;
            Playing("36_flash_dark", "flash", null, 1, false, delegate(RunSession r) { return r.Flash.Cover > 0.9; }, Stares);
            a.Settings.DarkFlash = false;
            Count("36_flash_hint", "flash");
            Flows.Drill(a, "flash", null);
            Shot("36_flash_ready");
            a.Settings.HoldFire = true;
            Flows.Drill(a, "flash", null);
            Shot("36_flash_ready_calm");
            a.Settings.HoldFire = false;
            SituationShots();
            Playing("29_play_range", "range_easy", null, 3, false);
            Playing("29_play_hold", "angle_hold", null, 2, false);
            Playing("29_play_corners", "site_clear", null, 3, false);
            Count("29_play_hint", "react_gonogo");

            List<PlaySpec> steps = new List<PlaySpec>();
            foreach (string id in Scenarios.BalancedOrder) steps.Add(Flows.Spec(id, 30, "balanced", null));
            SequenceScreen q = new SequenceScreen("Find your weak spot", steps, false, null);
            q.JumpTo(2);
            Show("30_sequence", q);
            Flows.Sens(a, SensKind.Quick);
            ((SequenceScreen)a.Current).JumpTo(4);
            Shot("31_sens_break");
            Show("32_warm_done", new WarmScreen());
            Show("33_balanced_result", new BalancedResultScreen());

            SimPlayer bad = new SimPlayer(41);
            bad.Over = 0.5; bad.Reaction = 0.32; bad.Pace = 0.6;
            RunRecord flicks = Record("wide_flick", 60, "train", now, bad, 41, null);
            Result("40_result_flicks", flicks);
            SimPlayer shaky = new SimPlayer(42);
            shaky.TrackLag = 0.16; shaky.Tremble = 0.3;
            RunRecord track = Record("track_react", 60, "train", now, shaky, 42, null);
            Result("41_result_tracking", track);
            SimPlayer good = new SimPlayer(43);
            good.Over = 0.02; good.Under = 0.02; good.Reaction = 0.19; good.Pace = 1.8;
            Result("42_result_good", Record("speed_single", 60, "train", now, good, 43, null));
            Result("43_result_short", Record("micro", 6, "train", now, new SimPlayer(44), 44, null));
            SimPlayer soon = new SimPlayer(52);
            soon.Hasty = 0.2;
            Result("45_result_reaction", Record("react_simple", 60, "train", now, soon, 52, null));
            Result("46_result_range", Record("range_hard", 60, "train", now, new SimPlayer(47), 47, null));
            Result("47_result_hold", Record("angle_hold", 60, "train", now, new SimPlayer(48), 48, null));
            SimPlayer low = new SimPlayer(53);
            low.Low = 3;
            Result("47_result_hold_low", Record("angle_hold", 60, "train", now, low, 53, null));
            SimPlayer quick = new SimPlayer(54);
            quick.Reaction = 0.18;
            Result("45_result_reaction_best", Record("react_simple", 60, "train", now, quick, 54, null));
            SimPlayer jumpy = new SimPlayer(56);
            jumpy.Hasty = 0.2; jumpy.Reaction = 0.25;
            RunRecord peeking = Record("react_peek", 60, "train", now, jumpy, 56, null);
            Result("45_result_peek", peeking);
            SimPlayer below = new SimPlayer(57);
            below.Low = 3;
            Result("45_result_peek_low", Record("react_peek", 60, "train", now, below, 57, null));
            FlashShots();
            SituationResults(now);
            ReplayScreen each = new ReplayScreen(peeking, Analyzer.Analyze(peeking), a.Home);
            Show("55_replay_peek_enemy", each);
            each.Seek(0.6);
            Shot("55_replay_peek_enemy_half");
            each.View = 1;
            Shot("55_replay_peek_map");
            Show("61_progress_peek", new ProgressScreen("react_peek"));
            a.Go(new ResultScreen(Flows.Spec("react_simple", 60, "train", null), Record("react_simple", 60, "other", now, soon, 55, null)));
            Shot("45_result_reaction_hover", null, a.U.X0 + 200, 250);
            a.P.History.RemoveAt(a.P.History.Count - 1);
            Result("48_result_gonogo", Record("react_gonogo", 60, "train", now, new SimPlayer(49), 49, null));
            Result("49_result_duel", Record("duel", 60, "train", now, new SimPlayer(50), 50, null));
            Show("44_lesson", new LessonScreen(Lessons.Get("overshoot"), "wide_flick", a.Home));

            ReplayScreen rep = new ReplayScreen(flicks, Analyzer.Analyze(flicks), a.Home);
            Show("50_replay_flick", rep);
            rep.View = 1;
            Shot("50_replay_stops");
            rep.View = 0;
            rep.Seek(0.55);
            rep.SetFilter(1);
            Shot("51_replay_half_filter");
            RunRecord cubeRun = Record("timing_strafe", 30, "train", now, new SimPlayer(45), 45, cubes);
            Show("52_replay_moving_cube", new ReplayScreen(cubeRun, Analyzer.Analyze(cubeRun), a.Home));
            RunRecord peekRun = Record("peek", 30, "train", now, new SimPlayer(46), 46, null);
            Show("54_replay_peek", new ReplayScreen(peekRun, Analyzer.Analyze(peekRun), a.Home));
            ReplayScreen tr = new ReplayScreen(track, Analyzer.Analyze(track), a.Home);
            tr.Seek(0.4);
            Show("53_replay_tracking", tr);
            tr.View = 1;
            Shot("53_replay_vertical");

            Show("60_progress", new ProgressScreen("wide_flick"));
            Shot("61_progress_hover", null, a.U.X0 + 560, 280);
            ProgressScreen list = new ProgressScreen("track_smooth");
            Show("62_progress_tracking", list);
            list.Picker.Open = true;
            Shot("63_progress_list");
            Friends();
            Show("64_leaderboard", new LeaderboardScreen("wide_flick"));

            OnlineShots();
            FriendShots();

            SensShots(p);
            Moves();

            foreach (TrainingProgram t in Training.Programs) if (t.Id == "valorant") { p.ProgramId = t.Id; p.ProgramStartedUtc = now.AddDays(-1); }
            Add(Record("peek", 60, "train", now.AddMinutes(-20), new SimPlayer(60), 60, null));
            Add(Record("micro", 60, "train", now.AddMinutes(-18), new SimPlayer(61), 61, null));
            Show("73_training_day", new TrainingScreen());

            Show("80_targets", new TargetScreen(a.Home));
            p.Style.Shape = TargetShape.Cube; p.Style.Color = "#FFD54A"; p.Style.Outline = true; p.Style.OutlineColor = "#FF4D4D"; p.Style.SizeScale = 1.6;
            p.StylePresets.Add(App.CopyStyle(p.Style, "Yellow cubes"));
            p.StylePresets.Add(App.CopyStyle(p.Style, "Tiny"));
            p.Style.Name = "Yellow cubes";
            Show("81_targets_custom", new TargetScreen(a.Home));
            Show("82_settings", new SettingsScreen());
            bool full = a.Settings.Fullscreen;
            a.Settings.Fullscreen = false;
            Show("82_settings_windowed", new SettingsScreen());
            a.Settings.Fullscreen = full;
            Show("82_settings_audio", new SettingsScreen { Tab = 1 });
            Show("82_settings_motion", new SettingsScreen { Tab = 2 });
            Show("82_settings_replay", new SettingsScreen { Tab = 3 });
            Show("82_settings_crosshair", new SettingsScreen { Tab = 4 });
            Show("82_settings_interface", new SettingsScreen { Tab = 5 });
            Show("82_settings_practice", new SettingsScreen { Tab = 6 });
            Show("82_settings_recoil", new SettingsScreen { Tab = 7 });
            AppSettings keep = a.Settings;
            a.Settings = new AppSettings { Palette = 1, AccentIndex = 2, Sidebar = 1, Arena = 1, HitMarker = true, ShowFps = true };
            a.Settings.CrosshairSlots[0] = a.Settings.SightCode();
            a.Settings.ReadSight("AT1-FFD54A-2-7-2-3-1-100-2-0-1-1-7");
            a.Settings.CrosshairSlots[1] = a.Settings.SightCode();
            Show("82_settings_ring", new SettingsScreen { Tab = 4 });
            Show("82_midnight", new LibraryScreen());
            a.Settings = keep;
            Show("82_settings_return", new SettingsScreen { Tab = 4, ReturnTo = a.Home });
            a.Tell("Copied. Paste it into a chat with your friend.");
            Shot("83_settings_notice");

            p.Name = "Maximiliane Freifrau von Gr\u00FCn";
            p.Game = GameId.R6; p.Sens = 12;
            Profile two = a.Data.CreateProfile("\u00C4nne");
            two.SettingsConfirmed = true;
            a.Profiles.Add(two);
            Show("90_home_long_name", new HomeScreen());
            Show("91_profiles", new ProfilesScreen());
        }

        static readonly SimPlayer Asleep = Made(0.95, 105, 0), Stares = Made(0.24, 0, 0);

        static SimPlayer Made(double reaction, double turn, double late)
        {
            SimPlayer p = new SimPlayer(77);
            p.Reaction = reaction; p.Turn = turn; p.TurnLate = late;
            return p;
        }

        /// <summary>An enemy fired so many seconds ago.</summary>
        static bool Shot(RunSession r, double since) { return r.Run.ShotAt >= 0 && r.Now - r.Run.ShotAt >= since; }

        static void FlashShots()
        {
            SimPlayer late = Made(0.24, 105, 0.3), wide = Made(0.2, 170, 0), good = Made(0.19, 100, 0);
            good.Chest = wide.Chest = 0; good.Over = 0.05;
            RunRecord r = Record("flash", 60, "train", now, late, 80, null);
            Result("45_result_flash_late", r);
            Result("45_result_flash_far", Record("flash", 60, "train", now, wide, 81, null));
            Result("45_result_flash_good", Record("flash", 60, "train", now, good, 82, null));
            ReplayScreen p = new ReplayScreen(r, Analyzer.Analyze(r), a.Home);
            Show("55_replay_flash", p);
            p.View = 1;
            Shot("55_replay_flash_compare");
            p.JumpToPop();
            Shot("55_replay_flash_pop");
            p.SetFilter(3);
            p.Seek(0.7);
            Shot("55_replay_flash_part");
            Show("61_progress_flash_one", new ProgressScreen("flash"));
            int runs = a.P.History.Count;
            for (int i = 0; i < 7; i++)
            {
                SimPlayer s = Made(0.27 - 0.01 * i, 130 - 4 * i, 0.3 - 0.05 * i);
                RunRecord k = Record("flash", 60, "train", now.AddDays(-14 + 2 * i), s, 90 + i, null);
                a.P.History.Add(Analyzer.Summarize(k, Analyzer.Analyze(k)));
            }
            Show("61_progress_flash", new ProgressScreen("flash"));
            a.P.History.RemoveRange(runs, a.P.History.Count - runs);
        }

        static void OnlineShots()
        {
            BoardState b = a.DemoBoard = new BoardState();
            Show("65_online_ask", new LeaderboardScreen("wide_flick"));
            a.AnswerOnline(true);
            b.Loading = true;
            Show("66_online_loading", new LeaderboardScreen("wide_flick"));
            b.Loading = false;
            b.Error = "The online board cannot be reached.";
            Show("67_online_offline", new LeaderboardScreen("wide_flick"));
            b.Error = null;
            b.FetchedUtc = now.AddMinutes(-2);
            Show("68_online_empty", new LeaderboardScreen("wide_flick"));
            string[] names = { "Kestrel", "\u00D6zg\u00FCr", "nova", "Wolfgang Amadeus Theophilus M", "Alex", "quietstorm", "Lena", "Pixel", "J\u00FCrgen", "tomato", "Birch", "Mika", "echo", "Sol" };
            for (int i = 0; i < names.Length; i++)
            {
                LeaderboardRow r = new LeaderboardRow();
                r.ProfileId = i == 4 ? a.P.Id : "p" + i; r.Name = names[i]; r.Score = i == 4 ? a.Best("wide_flick").Score : i < 4 ? 14300 - i * 850 : 11200 - i * 420;
                r.AccuracyPct = 99 - i * 1.7f; r.WhenUtc = now.AddHours(-3 - i * i * 5);
                b.Rows.Add(r);
            }
            b.MyRank = 5;
            Show("69_online", new LeaderboardScreen("wide_flick"));
            for (int i = 0; i < b.Rows.Count; i++) b.Rows[i].Score = 3050 - 61 * i;
            Show("69_online_range", new LeaderboardScreen("range_medium"));
            for (int i = 0; i < b.Rows.Count; i++) b.Rows[i].Score = 830 - 13 * i;
            Show("69_online_reaction", new LeaderboardScreen("react_simple"));
            SettingsScreen s = new SettingsScreen();
            Show("84_settings_online", s);
            s.AskDelete();
            Shot("85_settings_online_delete");
            a.DemoProblem = "Some online scores could not be deleted from here: their key belongs to another PC or Windows account. "
                + "Ask the owner of the board to delete player 0a1b2c3d4e5f60718293a4b5c6d7e8f9.";
            s = new SettingsScreen();
            Show("86_settings_online_problem", s);
            s.ReadProblem();
            Shot("87_online_problem");
            a.DemoProblem = null;
            a.AnswerOnline(false);
            a.DemoBoard = null;
        }

        static void Friends()
        {
            string[] names = { "\u00D6zg\u00FCr", "Wolfgang Amadeus Theophilus M", "Lena" };
            double[] scores = { 7825, 5150, 4300 };
            for (int i = 0; i < names.Length; i++)
            {
                ScoreCard c = new ScoreCard();
                c.ProfileId = "friend" + i; c.Name = names[i];
                ImportedScore s = new ImportedScore();
                s.ScenarioId = "wide_flick"; s.Score = scores[i]; s.AccuracyPct = 91 - i * 6; s.WhenUtc = now.AddDays(-i * 4 - 1);
                c.Rows.Add(s);
                a.Data.SaveImport(c);
            }
        }

        static void Result(string name, RunRecord r)
        {
            ResultScreen s = new ResultScreen(Flows.Spec(r.ScenarioId, r.Duration, "train", null), r);
            int runs = a.P.History.Count;
            Show(name, s);
            if (name == "45_result_smoke" || name == "45_result_smoke_tap")
            {
                s.Tab = 1; Shot(name + "_timing");
                s.Tab = 2; Shot(name + "_map");
                s.Tab = 3; Shot(name + "_splits");
                s.Tab = 4; Shot(name + "_history");
            }
            if (name == "45_result_counter_strafe") { s.Tab = 3; Shot("45_result_stops"); }
            if (name == "45_result_flash_late" || name == "45_result_flash_rush") { s.Tab = 3; Shot(name + "_flashes"); }
            if (name == "41_result_tracking") { s.Tab = 1; Shot("41_accuracy"); s.Tab = 2; Shot("41_error"); s.Tab = 3; Shot("41_splits"); }
            if (name == "40_result_flicks") { s.Tab = 1; Shot("40_timing"); s.Tab = 2; Shot("40_map"); }
            if (name == "45_result_rooms") { s.Tab = 1; Shot("45_rooms_timing"); }
            if (name == "45_result_spray_heavy") { s.Tab = 1; Shot("45_spray_map"); }
            // Keep the made-up history as it was.
            while (a.P.History.Count > runs) a.P.History.RemoveAt(a.P.History.Count - 1);
        }

        static PlayScreen Start(string id, RunOptions o)
        {
            PlaySpec s = Flows.Spec(id, 60, "train", o);
            s.Seed = 77;
            s.AutoStart = true;
            PlayScreen p = new PlayScreen(s, delegate(RunRecord r) { }, a.Home);
            a.PixelW = sizes[0][0]; a.PixelH = sizes[0][1];
            a.Go(p);
            sim.NewRun();
            return p;
        }

        static void Playing(string name, string id, RunOptions o, double seconds, bool pause) { Playing(name, id, o, seconds, pause, TargetState.Normal); }

        static void Playing(string name, string id, RunOptions o, double seconds, bool pause, TargetState state)
        {
            Playing(name, id, o, seconds, pause, delegate(RunSession r) { return Has(r, state); });
        }

        /// <summary>The crosshair is on a target that shows it / is over a target that does not.</summary>
        static bool On(RunSession s) { return s.TargetCount > 0 && s.Targets[0].Hot; }
        static bool Over(RunSession s)
        {
            return s.TargetCount > 0 && !s.Targets[0].Hot && Math.Abs(s.Targets[0].Yaw - s.Yaw) + Math.Abs(s.Targets[0].Pitch - s.Pitch) < s.Targets[0].RadiusDeg * 0.6;
        }

        /// <summary>How far the middle of a peeking enemy is out of its wall, in head radii.</summary>
        static double Out(RunSession s)
        {
            if (!Has(s, TargetState.Normal) || s.Targets[0].State != TargetState.Normal) return -99;
            LiveTarget t = s.Targets[0];
            return (t.Yaw < 0 ? t.Yaw - s.Covers[0].YawRight : s.Covers[1].YawLeft - t.Yaw) / t.RadiusDeg;
        }

        static void Playing(string name, string id, RunOptions o, double seconds, bool pause, Predicate<RunSession> when) { Playing(name, id, o, seconds, pause, when, null); }

        static void Playing(string name, string id, RunOptions o, double seconds, bool pause, Predicate<RunSession> when, SimPlayer who)
        {
            SimPlayer usual = sim;
            if (who != null) { sim = who; a.Input = who; who.Wait(usual.Now > who.Now ? Clock.Seconds(usual.Now - who.Now) : 0); }
            PlayScreen p = Start(id, o);
            int frames = 0;     // a run takes about 7500
            while (!p.IsRunning || p.Session.Now < seconds || (p.Session.AllHidden && p.Session.Run.Info.Walk == 0 && !Has(p.Session, TargetState.Waiting)) || !when(p.Session))
            {
                if (++frames > 20000) throw new InvalidOperationException("Picture " + name + ": the moment it waits for never came in " + id + ".");
                if (p.IsRunning) sim.Play(p.Session, 0.008); else sim.Wait(0.05);
                targets[0].Bind();
                a.Frame();
            }
            if (pause) { a.U.In.Escape = true; a.Frame(); }
            Shot(name);
            if (who == null) return;
            usual.Wait(Math.Max(0, Clock.Seconds(who.Now - usual.Now)));
            sim = usual; a.Input = usual;
        }

        /// <summary>Enemies and friends that are out in the open.</summary>
        static int InOpen(RunSession s)
        {
            int n = 0;
            for (int i = 0; i < s.TargetCount; i++)
            {
                LiveTarget t = s.Targets[i];
                bool covered = t.State == TargetState.Waiting;
                for (int k = 0; k < s.CoverCount; k++) covered |= t.Yaw + t.RadiusDeg > s.Covers[k].YawLeft && t.Yaw - t.RadiusDeg < s.Covers[k].YawRight;
                if (!covered) n++;
            }
            return n;
        }

        static SimPlayer Rusher() { SimPlayer p = new SimPlayer(64); p.RunsIn = true; p.Reaction = 0.5; return p; }

        static void SituationShots()
        {
            Playing("37_clutch_two", "clutch", null, 1, false, delegate(RunSession r) { return InOpen(r) == 2; }, Asleep);
            Playing("37_clutch_shot", "clutch", null, 1, false, delegate(RunSession r) { return Shot(r, 0.15); }, Asleep);
            Playing("37_clutch_late", "clutch", null, 1, false, delegate(RunSession r) { return r.Run.LastLateMs > 60 && InOpen(r) == 0; }, Made(0.95, 105, 0));
            Count("37_clutch_hint", "clutch");
            Playing("38_friend", "friend_foe", null, 1, false, delegate(RunSession r) { return InOpen(r) == 1 && r.Targets[0].State == TargetState.Leave; });
            Playing("38_enemy", "friend_foe", null, 1, false, delegate(RunSession r) { return InOpen(r) == 1 && r.Targets[0].State == TargetState.Go; });
            Playing("38_friend_left", "friend_foe", null, 1, false, delegate(RunSession r) { return r.Run.RoundsDone > 0 && r.Run.LastEnd == TryEnd.LeftAlone; });
            Playing("39_smoke_wait", "smoke", null, 0.6, false, TargetState.Waiting);
            Playing("39_smoke_out", "smoke", null, 1, false, delegate(RunSession r) { return InOpen(r) == 1; });
            Playing("39_turn_mark", "turn_around", null, 1, false, delegate(RunSession r) { return r.TargetCount > 0; }, Asleep);
            Playing("39_turn_enemy", "turn_around", null, 1, false, delegate(RunSession r) { return r.TargetCount > 0 && Math.Abs(r.Targets[0].Yaw - r.Yaw) < 20; });
            Playing("39_survival", "survival", null, 25, false, delegate(RunSession r) { return InOpen(r) == 1 && r.Run.RoundsDone > RoundView.Hits(r.Run.LiveScore); }, Made(0.4, 105, 0));
            Count("39_survival_hint", "survival");
            Playing("39_memory_light", "memory", null, 1.4, false, delegate(RunSession r) { return Array.Exists(r.Targets, delegate(LiveTarget t) { return t.Hot; }); });
            Playing("39_memory_shoot", "memory", null, 14, false, delegate(RunSession r) { return r.TargetCount == 3 && r.Targets[0].State == TargetState.Normal; });
            Playing("39_memory_wrong", "memory", null, 1, false, delegate(RunSession r) { return r.TargetCount == 0 && r.Run.LastEnd == TryEnd.WrongShot; });
            Count("39_memory_hint", "memory");
            Playing("39_spray_half", "spray_heavy", null, 1, false, delegate(RunSession r) { return r.Run.BulletsFired % 30 == 14; });
            Playing("39_spray_light", "spray_light", null, 1, false, delegate(RunSession r) { return r.MarkCount == 10; });
            Playing("39_spray_quick", "spray_quick", null, 1, false, delegate(RunSession r) { return r.MarkCount == 19; });
            Playing("39_spray_done", "spray_heavy", null, 1, false, delegate(RunSession r) { return r.MarkCount == 30; });
            Count("39_spray_hint", "spray_light");
            Playing("39_strafe_run", "counter_strafe", null, 1, false, delegate(RunSession r) { return r.TargetCount > 0 && r.Targets[0].State == TargetState.Waiting && Math.Abs(r.Walk.X) > 1; });
            Playing("39_strafe_go", "counter_strafe", null, 1, false, delegate(RunSession r) { return r.TargetCount > 0 && r.Targets[0].State == TargetState.Go; });
            Playing("39_strafe_moving", "counter_strafe", null, 1, false, delegate(RunSession r) { return r.Walk.MovedShot && r.TargetCount == 0; });
            Playing("39_step_hidden", "peek_out", null, 0.3, false, delegate(RunSession r) { return r.TargetCount > 0 && r.Hidden(0); });
            Playing("39_step_open", "peek_out", null, 1, false, delegate(RunSession r) { return r.TargetCount > 0 && !r.Hidden(0) && r.Targets[0].State == TargetState.Normal; });
            Playing("39_step_back", "peek_out", null, 1, false, delegate(RunSession r) { return r.TargetCount > 0 && r.Targets[0].State == TargetState.Waiting; });
            Count("39_strafe_hint", "counter_strafe");
            Playing("39_rooms_door", "rooms", null, 0.2, false, delegate(RunSession r) { return r.Walk.Open == 1 && r.Walk.Z > -0.9; });
            Playing("39_rooms_inside", "rooms", null, 3, false, delegate(RunSession r) { return r.TargetCount == 0 && r.Run.RoundsDone < r.Walk.Open && r.Walk.Z - RoomPlan.Start(r.Walk.Open) > 2.5; });
            Playing("39_rooms_enemy", "rooms", null, 1, false, delegate(RunSession r) { return r.TargetCount > 0 && Math.Abs(r.Targets[0].Yaw - r.Yaw) < 8; });
            Playing("39_rooms_turn", "rooms", null, 1, false, delegate(RunSession r) { return r.Walk.Arrow != 0; });
            Playing("39_rooms_lost", "rooms", null, 1, false, delegate(RunSession r) { return r.Run.RoundsDone > 0 && r.Run.LastEnd == TryEnd.Shot; }, Rusher());
            Count("39_rooms_hint", "rooms");
            foreach (string id in new string[] { "clutch", "friend_foe", "smoke", "turn_around", "survival", "memory", "spray_heavy", "counter_strafe", "peek_out", "rooms" }) { Flows.Drill(a, id, null); Shot("37_ready_" + id); }
        }

        static void SituationResults(DateTime now)
        {
            SimPlayer slow = new SimPlayer(61);
            slow.Reaction = 0.42; slow.MixUp = 0.7; slow.Blind = CornerPlace.Box;
            foreach (string id in new string[] { "clutch", "friend_foe", "smoke", "turn_around", "survival", "memory", "spray_heavy", "spray_light", "counter_strafe", "peek_out", "rooms", "smoke_tap", "flash_rush" })
            {
                for (int i = 4; i > 0; i--)
                {
                    RunRecord past = Record(id, 60, "train", now.AddDays(-i), new SimPlayer(70 + i), 70 + i, null);
                    a.P.History.Add(Analyzer.Summarize(past, Analyzer.Analyze(past)));
                }
                SimPlayer player = id == "smoke" || id == "smoke_tap"
                    ? new SimPlayer(61) { Reaction = 0.26, LandingNoise = 0.8, Chest = 0.2 } : slow;
                RunRecord r = Record(id, 60, "train", now, player, 61, null);
                Result("45_result_" + id, r);
                ReplayScreen p = new ReplayScreen(r, Analyzer.Analyze(r), a.Home);
                Show("55_replay_" + id, p);
                if (id == "smoke") { p.DistanceGraph = true; p.Seek(0.7); Shot("55_replay_smoke_error"); }
                if (id == "spray_heavy") { p.View = 0; p.Select(2); p.Seek(0.7); Shot("55_replay_spray_one"); }
                if (id == "rooms")
                {
                    r = Record(id, 60, "train", now, Rusher(), 62, null);
                    p = new ReplayScreen(r, Analyzer.Analyze(r), a.Home);
                    p.Seek(0.8);
                    Show("55_replay_rooms_wide", p);
                }
                Show("61_progress_" + id, new ProgressScreen(id));
            }
        }

        static bool Has(RunSession s, TargetState state)
        {
            for (int i = 0; i < s.TargetCount; i++) if (s.Targets[i].State == state) return true;
            return state == TargetState.Normal && s.TargetCount > 0;
        }

        static void Count(string name, string id)
        {
            Start(id, null);
            sim.Wait(1.2);
            Shot(name);
        }
    }
}
