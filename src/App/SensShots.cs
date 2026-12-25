// Pictures of the sensitivity finder, with made-up tests.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public static partial class Shots
    {
        /// <summary>Points as they were before the parts were measured: only a score.</summary>
        static List<SensPoint> OldPoints(double top, double depth, double noise)
        {
            Random r = new Random(5);
            List<SensPoint> l = new List<SensPoint>();
            foreach (SensRound q in SensTestPlan.Quick(a.Cm360, 11).Rounds)
            {
                SensPoint p = new SensPoint();
                p.Cm360 = q.Cm360;
                p.WhenUtc = now.AddMinutes(-30 + l.Count * 0.5);
                double x = Math.Log(p.Cm360 / top);
                p.Score = 63 - depth * x * x + noise * (r.NextDouble() - 0.5);
                l.Add(p);
            }
            return l;
        }

        /// <summary>
        /// A test with all scenarios, best at top. side: 1 = flies past when fast and stops short when slow, 0 = no difference,
        /// -1 = the other way round. own: how far each scenario's best value lies from top (log), null = nowhere.
        /// </summary>
        static List<SensPoint> Made(SensTestPlan plan, double top, double side, double depth, double noise, double[] own)
        {
            Random r = new Random(4);
            List<SensPoint> l = new List<SensPoint>();
            foreach (SensRound q in plan.Rounds)
            {
                SensPoint p = new SensPoint();
                p.Cm360 = q.Cm360; p.Seed = q.Seed; p.Mode = "sens"; p.Game = a.P.Game;
                p.WhenUtc = now.AddMinutes(-40 + l.Count * 0.8);
                double x = Math.Log(p.Cm360 / top), day = 1.5 * (r.NextDouble() - 0.5);
                Func<double, float> at = delegate(double v) { return (float)Math.Max(3, Math.Min(97, v + day + noise * (r.NextDouble() - 0.5))); };
                p.OvershootPct = at(20 - 40 * side * x); p.UndershootPct = at(18 + 32 * side * x);
                p.ShakeDegS = at(9 - 5 * side * x); p.WideMs = 270 + (float)(90 * side * x + 4 * day);
                p.Parts = Parts(false, at, depth * x * x);
                SensParts follow = Parts(true, at, depth * x * x);
                p.Parts.OnTarget = follow.OnTarget; p.Parts.TrackError = follow.TrackError; p.Parts.Lag = follow.Lag; p.Parts.Shake = follow.Shake;
                p.Sections = new List<SensSection>();
                string[] ids = { "wide", "short", "micro", "switch", "slow", "fast", "turns", "strafe", "head" };
                for (int i = 0; i < ids.Length; i++)
                {
                    double y = x - (own == null ? 0 : own[i]);
                    SensSection s = new SensSection();
                    s.Id = ids[i];
                    s.Parts = Parts(i > 3, at, depth * y * y + 4 * ((i * 5) % 7 - 3));
                    if (i == 6 || i == 7) s.Parts.Turns = at(48);
                    if (i == 8) s.Parts.Line = at(70 - depth * y * y);
                    p.Sections.Add(s);
                }
                p.Score = SensScore.Total(p, p.Game);
                l.Add(p);
            }
            return l;
        }

        static SensParts Parts(bool follow, Func<double, float> at, double drop)
        {
            SensParts s = new SensParts();
            if (follow) { s.OnTarget = at(66 - drop); s.TrackError = at(57 - drop); s.Lag = at(62 - drop); s.Shake = at(52 - drop); return s; }
            s.Speed = at(58 - drop); s.FirstShot = at(81 - drop); s.Landing = at(63 - drop); s.Corrections = at(55 - drop);
            s.Balance = at(84 - drop); s.Straight = at(77 - drop); s.Steady = at(61);
            return s;
        }

        static void SensShots(Profile p)
        {
            GameId game = p.Game;
            double sens = p.Sens, cm = a.Cm360;
            SensTestPlan quick = SensTestPlan.Quick(cm, 11), full = SensTestPlan.Full(cm, 11);

            foreach (string id in new string[] { "wide", "micro", "switch", "strafe", "head" }) Section("31_sens_play_" + id, id);

            p.SensPoints = Made(quick, cm * 1.12, 1, 60, 16, null);
            Show("70_sens_result", new SensScreen());
            SensScreen s = (SensScreen)a.Current;
            s.ShowDetails(-1);
            Shot("70_sens_details");
            s.ShowAspect(8);
            Shot("70_sens_details_head");
            s.ShowGames();
            Shot("70_sens_games");
            p.SensPoints = Made(full, cm * 1.08, 1, 75, 9, null);
            Show("71_sens_full", new SensScreen());
            p.SensPoints = Made(full, cm * 1.02, 1, 75, 9, new double[] { -0.3, 0, 0.05, 0, 0, -0.05, 0, -0.03, 0.24 });
            Show("71_sens_disagree", new SensScreen());
            ((SensScreen)a.Current).ShowAspect(0);
            Shot("71_sens_disagree_details");
            p.SensPoints = Made(quick, cm * 1.05, -1, 60, 9, null);
            Show("71_sens_against", new SensScreen());
            p.SensPoints = Made(quick, cm * 2, 1, 60, 9, null);
            Show("71_sens_edge", new SensScreen());
            p.SensPoints = OldPoints(cm * 1.12, 70, 1.5);
            Show("71_sens_old_points", new SensScreen());
            ((SensScreen)a.Current).ShowDetails(-1);
            Shot("71_sens_old_details");
            p.SensPoints = Made(quick, cm, 0, 0, 9, null);
            Show("71_sens_flat", new SensScreen());
            p.SensPoints = Made(quick, cm, 1, 60, 9, null).GetRange(0, 3);
            Show("72_sens_unfinished", new SensScreen());
            p.SensPoints = Made(full, cm * 1.08, 1, 60, 9, null).GetRange(0, 10);
            Show("72_sens_full_break", new SensScreen());
            p.SensPoints = Made(full, cm * 1.08, 1, 60, 9, null).GetRange(0, 14);
            Show("72_sens_full_unfinished", new SensScreen());
            ((SensScreen)a.Current).ShowResult();
            Shot("72_sens_full_so_far");

            a.Go(new SettingsScreen());
            a.Frame();
            a.U.In.MouseX = a.U.X0 + 380; a.U.In.MouseY = 244; a.U.In.Pressed = true;     // Rainbow Six
            a.Frame();
            Shot("73_settings_other_game");

            p.Game = GameId.R6; p.Sens = 6;
            p.SensPoints = Made(SensTestPlan.Quick(a.Cm360, 11), a.Cm360 * 1.1, 1, 60, 9, null);
            Show("74_sens_rainbow", new SensScreen());
            ((SensScreen)a.Current).ShowExact();
            Shot("74_sens_rainbow_exact");
            p.Game = game; p.Sens = sens;
            p.SensPoints = Made(quick, cm, 1, 60, 9, null);
        }

        /// <summary>The target can be seen: not under the crosshair, and not far off the screen.</summary>
        static bool Beside(RunSession s)
        {
            if (s.TargetCount == 0) return false;
            double off = Math.Abs(s.Targets[0].Yaw - s.Yaw) + Math.Abs(s.Targets[0].Pitch - s.Pitch);
            return off > 2 * s.Targets[0].RadiusDeg && off < 25 || s.Run.Current.IsTracking;
        }

        /// <summary>A round of the test, a second after this scenario began.</summary>
        static void Section(string name, string id)
        {
            PlaySpec s = Flows.Spec("sens_1ff", SensTestPlan.RoundSeconds, "sens", null);
            s.Seed = SensTestPlan.Quick(a.Cm360, 11).Rounds[0].Seed; s.Blind = true;
            a.Go(new PlayScreen(s, delegate(RunRecord r) { }, a.Home));
            PlayScreen p = (PlayScreen)a.Current;
            double since = -1;
            a.Frame();
            a.U.In.Enter = true;
            while (since < 0 || p.Session.Now < since + 0.7 || !Beside(p.Session))
            {
                if (p.IsRunning) sim.Play(p.Session, 0.008); else sim.Wait(0.05);
                if (p.IsRunning && since < 0 && p.Session.Run.Current.Id == "sens_" + id) since = p.Session.Now;
                targets[0].Bind();
                a.Frame();
                a.U.In.ClearEdges();
                if (a.Current != p) throw new InvalidOperationException("The round ended before " + id + " came.");
            }
            Shot(name);
        }
    }
}
