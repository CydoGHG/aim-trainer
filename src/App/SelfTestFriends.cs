// The self test's part about playing with friends: daily challenge, races.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;
using AimTrainer.Online;

namespace AimTrainer.App
{
    public static partial class SelfTest
    {
        static void FriendsTest(string server)
        {
            DailyTest();
            RaceTest();
            RankTest();
            OwnTest();
            if (server != null) ServerTest(server);
        }

        static ResultScreen Result()
        {
            PlayUntil(delegate { return a.Current is ResultScreen; }, 400);
            Settle();
            return a.Current as ResultScreen;
        }

        static void DailyTest()
        {
            a.Go(new HomeScreen());
            Frame(0.01);
            Click(a.U.X0 + Ui.ContentW - 60, 386 + 156 + 16 + 32);
            Check(a.Current is DailyScreen, "the home screen opens the daily challenge");
            Enter();
            PlayScreen p = (PlayScreen)a.Current;
            int seed = Daily.Seed(DateTime.UtcNow);
            Check(p.Spec.ScenarioId == Daily.DrillId(DateTime.UtcNow) && p.Spec.Seed == seed, "it is today's drill with today's targets");
            PlayUntil(delegate { return p.IsRunning && p.Session.Now > 1; }, 20);
            Escape();
            Click(a.U.W / 2, a.U.H / 2 - 128 + 160);
            Check(p.Spec.Seed == seed && !p.IsPaused, "starting again keeps the targets");
            ResultScreen r = Result();
            Check(r.Run.Summary.Ranked && r.Run.Summary.Day == Daily.DayNumber(DateTime.UtcNow), "a try counts for the day");
            Press(delegate(UiInput i) { i.Space = true; });
            Check(a.Current is PlayScreen && ((PlayScreen)a.Current).Spec.Seed == seed, "playing again is another try");
            Result();
            DailyLog log = new DailyLog(a.P, DateTime.UtcNow);
            Check(log.Tries.Count == 2 && log.Best.Score == Math.Max(log.Tries[0].Score, log.Tries[1].Score) && log.Streak == 1, "two tries, the best one counts");
            log = new DailyLog(new Store(a.Data.DataDir).LoadProfiles().Find(delegate(Profile q) { return q.Id == a.P.Id; }), DateTime.UtcNow);
            Check(log.Tries.Count == 2, "they are known after a restart");
        }

        /// <summary>Races and compares the number shown at each second with the courses worked out afterwards.</summary>
        static ResultScreen RaceNow(Race race)
        {
            a.Go(new RaceScreen(race, a.Home));
            Settle();
            Check(race.Points != null, "the run to race against is ready");
            Enter();
            PlayScreen p = a.Current as PlayScreen;
            if (p == null) return null;
            ScenarioInfo info = Scenarios.Get(race.ScenarioId);
            List<int> shown = new List<int>();
            sim.NewRun();
            for (int i = 0; i < 40000 && a.Current == p; i++)
            {
                Frame(1 / 250.0);
                if (p.IsRunning && p.RaceSecond == shown.Count + 1) shown.Add(p.Ahead);
            }
            Settle();
            ResultScreen r = (ResultScreen)a.Current;
            int same = 0;
            for (int s = 1; s <= shown.Count; s++) if (shown[s - 1] == race.Ahead(info, Course.At(r.Run.Course, s), s)) same++;
            // A hit in the few milliseconds between the full second and the next frame may already be in it.
            Check(shown.Count >= info.DefaultSeconds - 1 && same >= shown.Count - 3, "the lead shown while playing is right (" + same + " of " + shown.Count + " seconds)");
            return r;
        }

        static void RaceTest()
        {
            RunSummary best = a.Best("speed_grid");
            Race race = Race.Own("speed_grid", best);
            ResultScreen r = RaceNow(race);
            Check(race.Points[race.Points.Length - 1] == (int)Math.Round(best.Score) && !race.Steady, "the own best has its real course, without a connection");
            Check(r.Run.Summary.Ranked, "a race is a normal ranked run");
            a.Settings.HideRace = true;
            IList<LeaderboardRow> rows = a.Data.Leaderboard("speed_grid");
            LeaderboardRow friend = null;
            foreach (LeaderboardRow x in rows) if (x.Imported) friend = x;
            race = Race.Against(a, "speed_grid", friend, null);
            a.Go(new RaceScreen(race, a.Home));
            Settle();
            Check(race.Steady && race.Name == friend.Name && race.Points[race.Points.Length - 1] == (int)Math.Round(friend.Score), "a score code gives a steady pace");
            a.Settings.HideRace = false;
            Race lost = Race.Own("speed_grid", best);
            lost.RunId = "gone";
            a.Go(new RaceScreen(lost, a.Home));
            Settle();
            Check(lost.Steady && lost.Points != null, "a run whose file is gone gives a steady pace");
            Escape();
        }

        static void OwnTest()
        {
            a.Go(new OwnDrillEditor(null, null));
            Frame(0.5); Frame(0.5);
            Click(a.U.X0 + 90, a.U.H - 50);
            PlayScreen p = a.Current as PlayScreen;
            Check(p != null && a.P.OwnDrills.Count == 1 && a.P.OwnDrills[0].Id == p.Spec.ScenarioId, "a new drill is saved and played");
            ResultScreen r = Result();
            Check(!r.Run.Summary.Ranked && a.Best(p.Spec.ScenarioId) == r.Run.Summary && r.Run.Course == null, "it is not ranked, but has a best score");
            Press(delegate(UiInput i) { i.Space = true; });
            Check(a.Current is PlayScreen && ((PlayScreen)a.Current).Spec.ScenarioId == p.Spec.ScenarioId, "playing it again");
            Escape(); Escape();
            string code = OwnDrills.Code(a.P.OwnDrills[0]);
            a.Go(new OwnDrillsScreen());
            OwnDrillsScreen.Import(a, code);
            Check(a.Current is OwnDrillsScreen, "a drill that is there already is not added twice");
            Click(a.U.X0 + Ui.ContentW - 16 - 120, 132 + 32);
            Check(a.P.OwnDrills.Count == 1, "delete asks first");
            Click(a.U.X0 + Ui.ContentW - 16 - 120, 132 + 32);
            Check(a.P.OwnDrills.Count == 0, "and then deletes");
            OwnDrillsScreen.Import(a, "hello\0 DRILL1-");
            Check(a.Current is OwnDrillsScreen, "a wrong code is refused");
            OwnDrillsScreen.Import(a, code);
            Check(a.Current is OwnDrillEditor && a.P.OwnDrills.Count == 0, "a code opens in the editor first");
            Click(a.U.X0 + 192 + 50, a.U.H - 50);
            Settle();
            OwnSpec cube = OwnDrills.Start();
            cube.Shape = 1 + (int)TargetShape.Cube;
            OwnDrill c = new OwnDrill();
            c.Id = OwnDrills.Id(cube); c.Name = "Cubes";
            Flows.Own(a, c);
            Check(((PlayScreen)a.Current).Spec.Options.Style.Shape == TargetShape.Cube && a.P.Style.Shape == TargetShape.Ball, "the drill's own shape, and the player's stays");
            a.Go(new OwnDrillsScreen());
            a.P.OwnDrills[0].Name = "Named";
            a.Use(a.P);
            Check(Scenarios.Get(a.P.OwnDrills[0].Id).Name == "Named", "the player's name for it");
            a.P.OwnDrills[0].Name = "My drill";
            Check(a.Current is OwnDrillsScreen && new Store(a.Data.DataDir).LoadProfiles().Find(delegate(Profile q) { return q.Id == a.P.Id; }).OwnDrills.Count == 1, "and is saved from there");
        }

        static void RankTest()
        {
            a.Go(new HomeScreen());
            Frame(0.01);
            Click(a.U.X0 + Ui.ContentW - 14, 116 + 12 + 8);
            Check(a.Current is RanksScreen, "the home screen opens the ranks");
            Click(a.U.X0 + Ui.ContentW - 10, 92 + 40 + 30);
            Check(a.Current is PlayScreen && Scenarios.Get(((PlayScreen)a.Current).Spec.ScenarioId).Skill == Skill.Flicking, "a row opens a drill of its skill");
            Escape();
        }

        static bool Wait(Func<bool> done)
        {
            for (int i = 0; i < 1000 && !done(); i++) { System.Threading.Thread.Sleep(20); Frame(0.02); }
            return done();
        }

        /// <summary>With the real server code on this PC: a try goes up, comes back in the ranking, and is raced against.</summary>
        static void ServerTest(string address)
        {
            string day = Daily.BoardId(DateTime.UtcNow), drill = Daily.DrillId(DateTime.UtcNow);
            a.SetOnline(address);
            a.AnswerOnline(true);
            Flows.Daily(a);
            ResultScreen r = Result();
            a.Go(new DailyScreen());
            bool there = Wait(delegate { a.RefreshOnline(day); return a.OnlineRows(day).Rows.Count > 0; });
            Check(there && a.OnlineRows(day).MyRank == 1 && Math.Abs(a.OnlineRows(day).Rows[0].Score - r.Run.Summary.Score) < 0.06, "the try is in today's ranking: " + a.OnlineProblem);
            Check(Wait(delegate { a.RefreshOnline(drill); return a.OnlineRows(drill).Rows.Count > 0; }), "and on the drill's own board");
            LeaderboardRow row = a.OnlineRows(day).Rows[0];
            Race race = Race.Against(a, drill, row, day);
            Check(race != null && race.Day == Daily.DayNumber(DateTime.UtcNow), "it can be raced against");
            a.Go(new RaceScreen(race, a.Home));
            Check(Wait(delegate { return race.Points != null; }) && string.Join(" ", race.Points) == string.Join(" ", r.Run.Course), "its course came back unchanged");
            Enter();
            PlayScreen p = a.Current as PlayScreen;
            Check(p != null && p.Spec.Daily && p.Spec.Seed == Daily.Seed(DateTime.UtcNow), "the race has the targets of the day");
            Escape();
            a.DeleteOnline();
            Check(Wait(delegate { return !a.OnlineDeletePending; }), "deleting online scores works");
            a.SetOnline(null);
            a.Go(new HomeScreen());
        }
    }
}
