// Pictures of the pages for playing with friends.
using System;
using System.Collections.Generic;
using AimTrainer.Core;
using AimTrainer.Online;

namespace AimTrainer.App
{
    public static partial class Shots
    {
        static RunRecord DailyTry(DateTime when, int player, double over)
        {
            SimPlayer s = new SimPlayer(player);
            s.Over = over;
            RunRecord r = Record(Daily.DrillId(when), Scenarios.Get(Daily.DrillId(when)).DefaultSeconds, "train", when, s, Daily.Seed(when), null);
            r.Id = "daily" + player;
            return r;
        }

        static RunSummary AddTry(DateTime when, int player, double over)
        {
            RunSummary s = Add(DailyTry(when, player, over));
            s.Day = Daily.DayNumber(when);
            return s;
        }

        static void FriendShots()
        {
            List<RunSummary> history = new List<RunSummary>(a.P.History);
            Show("78_ranks", new RanksScreen());
            a.P.History = new List<RunSummary>();
            Show("78_ranks_new", new RanksScreen());
            // Every kind of row, the longest names included
            ScenarioInfo[] all = new List<ScenarioInfo>(Scenarios.All).ToArray();
            for (int i = 0; i < all.Length; i++)
                for (int k = 0; k < ((int)all[i].Skill == 3 ? 0 : (int)all[i].Skill == 5 ? 1 : 3); k++)
                {
                    if (!Ranks.Counts(all[i].Id)) continue;
                    RunSummary s = new RunSummary();
                    s.ScenarioId = all[i].Id; s.Ranked = true; s.StartedUtc = now.AddMinutes(-i); s.SkillScore = 12 + 13 * (int)all[i].Skill;
                    a.P.History.Add(s);
                }
            Show("78_ranks_mixed", new RanksScreen());
            a.P.History = new List<RunSummary>(history);
            OwnShots();
            a.P.History = new List<RunSummary>(history);
            Show("76_daily_new", new DailyScreen());
            foreach (int ago in new int[] { 5, 3, 2, 1 }) AddTry(now.AddDays(-ago), 800 + ago, 0.4);
            Show("76_home_daily_open", new HomeScreen());
            for (int i = 0; i < 3; i++) AddTry(now.AddHours(-3 + i).AddMinutes(-7 * i), 810 + i, 0.5 - 0.1 * i);
            Show("76_home_daily_done", new HomeScreen());
            Show("76_daily_tries", new DailyScreen());
            a.FixedNow = now.Date.AddHours(23).AddMinutes(48);
            Shot("76_daily_last_minutes");
            a.FixedNow = now;

            BoardState b = a.DemoBoard = new BoardState();
            Show("76_daily_offer_online", new DailyScreen());
            a.AnswerOnline(true);
            b.Error = "The online board cannot be reached.";
            Show("76_daily_offline", new DailyScreen());
            b.Error = null;
            b.FetchedUtc = now;
            Show("76_daily_nobody", new DailyScreen());
            double top = new DailyLog(a.P, now).Best.Score;
            string[] names = { "Kestrel", "\u00D6zg\u00FCr", "Alex", "Wolfgang Amadeus Theophilus M", "Lena", "Pixel", "J\u00FCrgen", "tomato", "Birch", "Mika", "echo", "Sol" };
            for (int i = 0; i < names.Length; i++)
            {
                LeaderboardRow r = new LeaderboardRow();
                r.ProfileId = i == 2 ? a.P.Id : "p" + i; r.Name = names[i]; r.Score = top * (1.12 - 0.06 * i); r.AccuracyPct = 95 - 2 * i; r.WhenUtc = now.AddHours(-1 - i);
                b.Rows.Add(r);
                if (i != 3) b.Courses.Add(r.ProfileId);
            }
            b.MyRank = 3;
            Show("76_daily_ranking", new DailyScreen());
            Show("76_leaderboard_race", new LeaderboardScreen("wide_flick"));

            // Races: before, loading, not there, running, after
            RunRecord fast = DailyTry(now, 830, 0.05);
            double best = Analyzer.Analyze(fast).Score;
            CourseState c = a.DemoCourse = new CourseState();
            c.Loading = true;
            b.Rows[0].Score = best;
            string day = Daily.BoardId(now), drill = Daily.DrillId(now);
            Show("77_race_loading", new RaceScreen(Race.Against(a, drill, b.Rows[0], day), a.Home));
            c.Loading = false;
            c.Error = "The online board cannot be reached.";
            Show("77_race_offline", new RaceScreen(Race.Against(a, drill, b.Rows[0], day), a.Home));
            c.Error = null;
            c.Points = Course.Of(fast, best); c.Score = best;
            Race race = Race.Against(a, drill, b.Rows[0], day);
            Show("77_race_online", new RaceScreen(race, a.Home));
            a.DemoCourse = null; a.DemoBoard = null;
            a.AnswerOnline(false);

            race = Race.Own("wide_flick", a.Best("wide_flick"));
            Show("77_race_own", new RaceScreen(race, a.Home));
            LeaderboardRow code = new LeaderboardRow();
            code.ProfileId = "friend2"; code.Name = "Lena"; code.Score = 4300; code.Imported = true;
            Race steady = Race.Against(a, "wide_flick", code, null);
            Show("77_race_code", new RaceScreen(steady, a.Home));
            SimPlayer slow = new SimPlayer(840);
            slow.Reaction = 0.35; slow.Pace = 0.5;
            Racing("77_race_playing_behind", race, 9, slow,delegate(PlayScreen p) { return p.Ahead < 0; });
            SimPlayer good = new SimPlayer(841);
            good.Over = 0.02; good.Pace = 1.8; good.Reaction = 0.19;
            Racing("77_race_playing_ahead", steady, 21, good, delegate(PlayScreen p) { return p.Ahead > 0; });
            RunRecord won = Record("wide_flick", 60, "train", now, good, 842, null), lost = Record("wide_flick", 60, "train", now, new SimPlayer(843), 843, null);
            Raced("77_race_won", won, steady);
            Raced("77_race_lost", lost, race);
            PlaySpec spec = Flows.Spec(drill, 60, "train", null);
            spec.Daily = true;
            Show("76_daily_result", new ResultScreen(spec, DailyTry(now, 844, 0.1)));
            a.P.History = history;
        }

        static void OwnShots()
        {
            Show("79_library", new LibraryScreen());
            Show("79_own_none", new OwnDrillsScreen());
            string[] names = { "Pistol round", "Wolfgang Amadeus Theophilus Mozar", "Doorway", "Bunny" };
            int[][] v = { new int[] { 1, 6, 12, 0, 0, 0, 4, 0 }, new int[] { 4, 14, 60, 2, 25, 35, 12, 2 }, new int[] { 3, 9, 20, 1, 14, 0, 2, 3 }, new int[] { 0, 20, 30, 3, 18, 0, 4, 1 } };
            for (int i = 0; i < v.Length; i++)
            {
                OwnSpec s = new OwnSpec();
                s.Count = v[i][0]; s.Radius = v[i][1]; s.Distance = v[i][2]; s.Move = v[i][3]; s.Speed = v[i][4]; s.Life = v[i][5]; s.Length = v[i][6]; s.Shape = v[i][7];
                OwnDrill o = new OwnDrill();
                o.Id = OwnDrills.Id(s); o.Name = names[i];
                a.P.OwnDrills.Add(o);
            }
            OwnDrill one = a.P.OwnDrills[0];
            OwnDrills.Name(one.Id, one.Name);
            RunRecord r = Record(one.Id, 60, "train", now, new SimPlayer(901), 901, null);
            Add(r);
            Show("79_own_list", new OwnDrillsScreen());
            PlaySpec spec = Flows.Spec(one.Id, 60, "train", null);
            Show("79_own_result", new ResultScreen(spec, Record(one.Id, 60, "train", now, new SimPlayer(902), 902, null)));
            Show("79_own_new", new OwnDrillEditor(null, null));
            a.Go(new OwnDrillEditor(a.P.OwnDrills[1], null));
            for (int i = 0; i < 12; i++)
            {
                a.Time += 0.1;
                targets[0].Bind();
                a.Frame();
            }
            Shot("79_own_edit_wide");
            Show("79_own_edit_best", new OwnDrillEditor(one, null));
            Show("79_own_follow_code", new OwnDrillEditor(null, a.P.OwnDrills[3]));
            a.P.OwnDrills.Clear();
        }

        static void Raced(string name, RunRecord r, Race race)
        {
            PlaySpec spec = Flows.Spec(r.ScenarioId, 60, "train", null);
            spec.Race = race;
            ResultScreen s = new ResultScreen(spec, r);
            int runs = a.P.History.Count;
            Show(name + "_result", s);
            while (a.P.History.Count > runs) a.P.History.RemoveAt(a.P.History.Count - 1);
            Show(name, new RaceScreen(race, a.Home, s.Run.Course, s.Run.Summary.Score));
        }

        static void Racing(string name, Race race, double seconds, SimPlayer who, Predicate<PlayScreen> when)
        {
            SimPlayer usual = sim;
            sim = who; a.Input = who;
            who.Wait(Platform.Clock.Seconds(usual.Now - who.Now));
            PlaySpec s = Flows.Spec(race.ScenarioId, 60, "train", null);
            s.Seed = 77; s.AutoStart = true; s.Race = race;
            PlayScreen p = new PlayScreen(s, delegate(RunRecord r) { }, a.Home);
            a.PixelW = sizes[0][0]; a.PixelH = sizes[0][1];
            a.Go(p);
            sim.NewRun();
            for (int i = 0; i < 20000 && (!p.IsRunning || p.Session.Now < seconds || !when(p)); i++)
            {
                if (p.IsRunning) sim.Play(p.Session, 0.008); else sim.Wait(0.05);
                targets[0].Bind();
                a.Frame();
            }
            Shot(name);
            usual.Wait(Math.Max(0, Platform.Clock.Seconds(who.Now - usual.Now)));
            sim = usual; a.Input = usual;
        }
    }
}
