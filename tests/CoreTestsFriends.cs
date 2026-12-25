// Tests for playing with friends: the course of a run, ranks, own drills.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectFriends(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "friends: the course of a run, every drill", CourseEveryDrill);
        Add(l, "friends: the course of a spray", CourseSprays);
        Add(l, "own drills: every setting can be played", OwnPlay);
        Add(l, "own drills: codes from strangers", OwnCodes);
        Add(l, "own drills: saved, merged, never ranked", OwnSaved);
        Add(l, "ranks: the scales", RankScales);
        Add(l, "ranks: rules and the way to the next one", RankRules);
        Add(l, "ranks: four players, every skill", RankPlayers);
        Add(l, "friends: the course of saved, changed and odd runs", CourseOdd);
    }

    static RunRecord Ranked(string id, int seed)
    {
        ScenarioInfo i = Scenarios.Get(id);
        RunRecord r = new SimPlayer(seed).Play(New(id, i.DefaultSeconds, seed));
        r.Id = "r" + seed;
        r.Mode = "train";
        return r;
    }

    /// <summary>0 = beginner, 1 = regular, 2 = good, 3 = very good. Made up, like the scale itself.</summary>
    static RunRecord PlayedBy(int kind, string id, int seed)
    {
        ScenarioInfo i = Scenarios.Get(id);
        IScenarioRun run = New(id, i.DefaultSeconds, seed);
        if (i.IsSpray)
        {
            Sprayer s = Sprayer.Of(kind == 3 ? 2 : Math.Min(kind, 1), seed), t = Sprayer.Of(2, seed);
            if (kind == 2) { s.Down = (s.Down + t.Down) / 2; s.Side = (s.Side + t.Side) / 2; s.Lag = (s.Lag + t.Lag) / 2; s.Stray = (s.Stray + t.Stray) / 2; s.Beside = (s.Beside + t.Beside) / 2; }
            return s.Play(run);
        }
        if (id == "memory")
        {
            Keeper k = Keeper.Of(kind == 3 ? 2 : Math.Min(kind, 1), seed), t = Keeper.Of(2, seed);
            if (kind == 2)
            {
                for (int j = 0; j < 4; j++) k.Forget[j] = (k.Forget[j] + t.Forget[j]) / 2;
                k.React = (k.React + t.React) / 2; k.Think = (k.Think + t.Think) / 2; k.Slow = (k.Slow + t.Slow) / 2; k.Beside = (k.Beside + t.Beside) / 2;
            }
            return k.Play(run);
        }
        if (id == "flash")
        {
            FlashPlayer f = new FlashPlayer(seed);
            f.React = new double[] { 0.33, 0.26, 0.23, 0.2 }[kind];
            f.Slow = new double[] { 1.35, 1.1, 0.97, 0.85 }[kind];
            f.Body = new double[] { 0.35, 0.25, 0.16, 0.08 }[kind];
            f.Beside = new double[] { 0.2, 0.12, 0.08, 0.04 }[kind];
            f.BackAfter = new double[] { 0.25, 0.17, 0.145, 0.12 }[kind];
            return f.Play(run);
        }
        if (i.Walk == 2)
        {
            Clearer c = Clearer.Of(kind == 3 ? 2 : Math.Min(kind, 1), seed), g = Clearer.Of(2, seed);
            if (kind == 2) { c.ReactMs = (c.ReactMs + g.ReactMs) / 2; c.Spread = (c.Spread + g.Spread) / 2; c.AfterMs = (c.AfterMs + g.AfterMs) / 2; c.AfterSpread = (c.AfterSpread + g.AfterSpread) / 2; c.AgainMs = (c.AgainMs + g.AgainMs) / 2; c.TurnMs = (c.TurnMs + g.TurnMs) / 2; c.CheckMs = (c.CheckMs + g.CheckMs) / 2; c.Beside = (c.Beside + g.Beside) / 2; }
            return c.Play(run);
        }
        if (i.Walk > 0)
        {
            Strafer s = Strafer.Of(kind == 3 ? 2 : Math.Min(kind, 1), seed), g = Strafer.Of(2, seed);
            if (kind == 2) { s.ReactMs = (s.ReactMs + g.ReactMs) / 2; s.Spread = (s.Spread + g.Spread) / 2; s.AfterMs = (s.AfterMs + g.AfterMs) / 2; s.AfterSpread = (s.AfterSpread + g.AfterSpread) / 2; s.TapMs = (s.TapMs + g.TapMs) / 2; s.TapSpread = (s.TapSpread + g.TapSpread) / 2; s.Beside = (s.Beside + g.Beside) / 2; s.AgainMs = (s.AgainMs + g.AgainMs) / 2; s.BackMs = (s.BackMs + g.BackMs) / 2; }
            return s.Play(run);
        }
        SimPlayer p = new SimPlayer(seed);
        p.ReactionMs = new double[] { 340, 270, 220, 180 }[kind];
        p.ReactionSpread = new double[] { 60, 40, 25, 15 }[kind];
        p.Over = p.Under = new double[] { 0.3, 0.2, 0.12, 0.05 }[kind];
        p.Slow = new double[] { 1.7, 1.3, 1, 0.85 }[kind];
        p.DwellMs = new double[] { 170, 120, 80, 50 }[kind];
        p.PauseMax = new double[] { 260, 160, 80, 30 }[kind];
        p.LagMs = new double[] { 190, 150, 120, 95 }[kind];
        p.Wander = new double[] { 0.9, 0.65, 0.45, 0.32 }[kind];
        p.EarlyClick = new double[] { 0.25, 0.12, 0.05, 0.02 }[kind];
        p.FalseStart = new double[] { 0.08, 0.04, 0.02, 0 }[kind];
        p.WrongShot = new double[] { 0.12, 0.06, 0.03, 0 }[kind];
        p.BodyShare = new double[] { 0.4, 0.2, 0.08, 0.02 }[kind];
        return p.Play(run);
    }

    /// <summary>Prints the lines for Ranks.Scales, and fails when a change of a drill has moved it away from its scale.</summary>
    static void RankScales()
    {
        string bad = "";
        foreach (ScenarioInfo i in Scenarios.All)
        {
            if (!Ranks.Counts(i.Id)) continue;
            string line = "            { \"" + i.Id + "\", new double[] { ";
            double[] v = new double[4];
            for (int kind = 0; kind < 4; kind++)
            {
                const int runs = 5;
                double points = 0;
                for (int j = 0; j < runs; j++)
                {
                    double skill = Analyzer.Analyze(PlayedBy(kind, i.Id, 700 + 10 * kind + j)).SkillScore;
                    v[kind] += skill / runs; points += Ranks.Points(i.Id, skill) / runs;
                }
                // A new drill has no scale yet; it must not stop anybody from adding it.
                if (Ranks.HasScale(i.Id) && Math.Abs(points - new double[] { 10, 30, 55, 85 }[kind]) > 15 && !(kind == 3 && Ranks.Points(i.Id, 100) == 55))
                    bad += " " + i.Id + " " + kind + ": " + points.ToString("0");
            }
            for (int kind = 0; kind < 4; kind++) line += (kind > 0 ? ", " : "") + Math.Max(5, v[kind]).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            Console.WriteLine(line + " } }," + (Ranks.HasScale(i.Id) ? "" : "      // NOT IN THE LIST YET"));
        }
        True(bad == "", "points of the simulated players should be near 10, 30, 55, 85:{0}", bad);
    }

    static RunSummary Row(string id, double points, int minute)
    {
        RunSummary s = new RunSummary();
        s.ScenarioId = id; s.Ranked = true; s.Mode = "train"; s.StartedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(minute);
        double lo = 0, hi = 100;
        for (int i = 0; i < 60; i++) { double m = (lo + hi) / 2; if (Ranks.Points(id, m) < points) lo = m; else hi = m; }
        s.SkillScore = hi;
        return s;
    }

    static void RankRules()
    {
        Profile p = new Profile();
        True(Ranks.Of(null).Count == 8 && Ranks.Of(p).TrueForAll(delegate(SkillRank x) { return !x.Known && x.NextDrill == null; }), "nothing played");
        p.History.Add(Row("wide_flick", 45, 1)); p.History.Add(Row("flick_long", 45, 2));
        RunSummary no = Row("wide_flick", 90, 3); no.Ranked = false; p.History.Add(no);
        SkillRank r = Ranks.Of(p)[0];
        True(!r.Known && r.Runs == 2, "two ranked runs are not enough, others do not count");
        p.History.Add(Row("wide_flick", 54, 4));
        r = Ranks.Of(p)[0];
        Near(r.Points, 48, 0.01, "average");
        True(r.Known && r.Tier == Tier.Gold && r.NextDrill != null, "gold");
        True(r.Best[0].StartedUtc.Minute == 4 && r.Best.Count == 3, "best first");
        p.History.Add(Row("wide_flick", 1, 5));
        Near(Ranks.Of(p)[0].Points, 48, 0.01, "a bad run costs nothing");
        for (int i = 0; i < 20; i++) p.History.Add(Row("flick_long", 25, 10 + i));
        r = Ranks.Of(p)[0];
        True(r.Tier == Tier.Silver && r.Runs == Ranks.Look, "after 20 newer ones the old ones are gone");

        // What it says about the next rank is true, for every drill and rank
        foreach (ScenarioInfo i in Scenarios.All)
        {
            if (!Ranks.Counts(i.Id)) continue;
            for (int t = 0; t < 4; t++)
                for (int near = 0; near < 2; near++)
                {
                    p = new Profile();
                    double at = Math.Min(Ranks.Points(i.Id, 100), 20 * t + (near == 0 ? 3 : 18));
                    for (int k = 0; k < 3; k++) p.History.Add(Row(i.Id, at, k));
                    r = Ranks.Of(p)[(int)i.Skill];
                    True(r.NextDrill != null, "{0}: a way up from {1:0}", i.Id, at);
                    double skill = SkillOfScore(r.NextDrill, r.NextScore);
                    for (int k = 0; k < (r.Once ? 1 : 3); k++) { RunSummary s = Row(r.NextDrill, 0, 10 + k); s.SkillScore = skill; p.History.Add(s); }
                    True(Ranks.Of(p)[(int)i.Skill].Tier > r.Tier, "{0} from {1:0}: {2} in {3} is enough", i.Id, at, r.NextScore, r.NextDrill);
                }
        }
        True(Ranks.TierOf(0) == Tier.Bronze && Ranks.TierOf(19.9) == Tier.Bronze && Ranks.TierOf(20) == Tier.Silver && Ranks.TierOf(80) == Tier.Diamond && Ranks.TierOf(100) == Tier.Diamond, "borders");
        True(Ranks.TierOf(Ranks.Points("range_easy", 100)) == Tier.Gold, "an easy drill does not make a diamond");
        True(Ranks.Points("wide_flick", 0) == 0 && Ranks.Points("wide_flick", 100) == 100 && Ranks.Points("wide_flick", double.NaN) == 0 && Ranks.Points("nope", 60) > 0, "odd values");
    }

    /// <summary>The skill value of a run with this score and no miss, by the analyzer's own rules.</summary>
    static double SkillOfScore(string id, double score)
    {
        Drill d = Drills.Get(id);
        if (d.Info.Rounds > 0) return Scoring.TrackSkill(d.Mid, 100 * score / Scoring.MaxScore(d, d.Info.Rounds));
        if (d.Info.IsTracking) return Scoring.TrackSkill(d.Mid, score / d.Info.DefaultSeconds);
        return Scoring.FlickSkill(d.Mid, score / 100, score / 100, d.Info.DefaultSeconds);
    }

    /// <summary>Whole players, one run of every drill: the four get four different ranks in every skill, in the right order.</summary>
    static void RankPlayers()
    {
        Tier[] want = { Tier.Bronze, Tier.Silver, Tier.Gold, Tier.Diamond };
        List<SkillRank>[] got = new List<SkillRank>[4];
        for (int kind = 0; kind < 4; kind++)
        {
            Profile p = new Profile();
            int n = 0;
            foreach (ScenarioInfo i in Scenarios.All)
            {
                if (!Ranks.Counts(i.Id) || !Ranks.HasScale(i.Id)) continue;
                RunRecord r = PlayedBy(kind, i.Id, 90 + 7 * ++n);
                r.Mode = "train"; r.StartedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(n);
                p.History.Add(Analyzer.Summarize(r, Analyzer.Analyze(r)));
            }
            got[kind] = Ranks.Of(p);
            string line = "";
            foreach (SkillRank r in got[kind]) line += " " + r.Skill + " " + r.Tier + " " + r.Points.ToString("0");
            Note("player {0}:{1}", kind, line);
        }
        for (int k = 0; k < 8; k++)
            for (int kind = 0; kind < 4; kind++)
            {
                True(got[kind][k].Known && Math.Abs(got[kind][k].Tier - want[kind]) <= 1, "{0}, player {1}: {2}", got[kind][k].Skill, kind, got[kind][k].Tier);
                if (kind > 0) True(got[kind][k].Tier > got[kind - 1][k].Tier, "{0}: player {1} is above {2}", got[kind][k].Skill, kind, kind - 1);
            }
    }

    static OwnSpec Own(int count, int radius, int distance, int move, int speed, int life, int length, int shape)
    {
        OwnSpec s = new OwnSpec();
        s.Count = count; s.Radius = radius; s.Distance = distance; s.Move = move; s.Speed = speed; s.Life = life; s.Length = length; s.Shape = shape;
        return s;
    }

    static void OwnPlay()
    {
        Random dice = new Random(5);
        List<OwnSpec> all = new List<OwnSpec>();
        // All combinations of smallest and largest, then some between
        for (int k = 0; k < 5 * 4 * 32; k++)
        {
            int b = k / 20;
            all.Add(Own(k % 5, (b & 1) == 0 ? 2 : 30, (b & 2) == 0 ? 4 : 60, k / 5 % 4, (b & 4) == 0 ? 2 : 40, (b & 8) == 0 ? 0 : (b & 16) == 0 ? 3 : 50, 1, 0));
        }
        for (int k = 0; k < 60; k++) all.Add(Own(dice.Next(5), dice.Next(2, 31), dice.Next(4, 61), dice.Next(4), dice.Next(2, 41), dice.Next(51), 1 + k % 12, dice.Next(4)));
        LiveTarget[] live = new LiveTarget[8];
        HashSet<string> ids = new HashSet<string>();
        for (int k = 0; k < all.Count; k++)
        {
            string id = OwnDrills.Id(all[k]);
            if (!ids.Add(id)) continue;
            ScenarioInfo info = Scenarios.Get(id);
            True(Store.ValidId(id) && info != null && info.IsTracking == (all[k].Count == 0), "{0} exists", id);
            IScenarioRun run = New(id, info.DefaultSeconds, k);
            double yaw = 0, pitch = 0, next = 0.3;
            int most = 0;
            for (double t = 0.016; !run.Finished; t += 0.016)
            {
                run.Advance(t);
                int n = run.GetTargets(live);
                most = Math.Max(most, n);
                for (int i = 0; i < n; i++)
                    True(Math.Abs(live[i].Yaw) < 80 && Math.Abs(live[i].Pitch) < 45 && live[i].RadiusDeg > 0, "{0}: a target at {1:0} {2:0}", OwnDrills.Describe(all[k]), live[i].Yaw, live[i].Pitch);
                if (n == 0) continue;
                yaw += (live[0].Yaw - yaw) * 0.3; pitch += (live[0].Pitch - pitch) * 0.3;
                run.OnMouse(t, (float)yaw, (float)pitch);
                if (all[k].Count > 0 && t > next) { run.OnClick(t, (float)yaw, (float)pitch); next = t + 0.3; }
            }
            RunRecord r = run.Finish();
            r.Mode = "train"; r.Id = "o" + k;
            RunAnalysis a = Analyzer.Analyze(r);
            RunSummary s = Analyzer.Summarize(r, a);
            True(most == Math.Max(1, all[k].Count), "{0}: {1} targets at once", OwnDrills.Describe(all[k]), most);
            True(!s.Ranked && a.Score >= 0 && a.Score <= info.MaxScore, "{0}: score {1}", id, a.Score);
            Coach.AfterRound(new Profile(), a);
            True(Course.Of(r, a.Score) != null, "{0} can be played again", id);
        }
        Note("{0} drills", ids.Count);
    }

    static void OwnCodes()
    {
        OwnDrill o = new OwnDrill();
        o.Id = OwnDrills.Id(Own(3, 12, 25, 1, 12, 15, 4, 2)); o.Name = "\u00D6zg\u00FCr's Best";
        string code = OwnDrills.Code(o);
        OwnDrill got;
        Note(code);
        True(OwnDrills.TryImport("  " + code.Insert(20, "\r\n") + " ", out got) && got.Id == o.Id && got.Name == o.Name, "there and back");
        OwnSpec s;
        True(OwnDrills.Read(got.Id, out s) && s.Count == 3 && s.Radius == 12 && s.Distance == 25 && s.Move == 1 && s.Speed == 12 && s.Life == 15 && s.Seconds == 60 && s.Shape == 2, "every number");
        foreach (string bad in new string[] { null, "", "DRILL1-", "DRILL1-AAAA", "AIM1-" + code.Substring(7), code + "A", code.Substring(1), code.Substring(0, code.Length - 1), new string('D', 100000), "DRILL1-" + new string('A', 300), "DRILL1-\u00E4\u00F6", ScoreCode.Export(new Profile()) })
            True(!OwnDrills.TryImport(bad, out got) && got == null, "refused: {0}", bad == null ? "null" : bad.Substring(0, Math.Min(30, bad.Length)));
        ScoreCard card;
        True(!ScoreCode.TryImport(code, out card), "a drill is not a score");
        for (int i = 7; i < code.Length; i++)
        {
            char[] c = code.ToCharArray();
            c[i] = c[i] == 'A' ? 'B' : 'A';
            True(!OwnDrills.TryImport(new string(c), out got), "one wrong letter at {0}", i);
        }
        // Codes made on purpose with a right checksum: whatever is accepted must be a drill within the limits
        Random dice = new Random(3);
        int ok = 0;
        for (int k = 0; k < 60000; k++)
        {
            byte[] d = new byte[9 + 1 + dice.Next(4)];
            dice.NextBytes(d);
            if (k % 2 == 0)
            {
                byte[] near = { 1, (byte)dice.Next(6), (byte)dice.Next(33), (byte)dice.Next(64), (byte)dice.Next(5), (byte)dice.Next(43), (byte)dice.Next(54), (byte)dice.Next(14), (byte)dice.Next(5) };
                near.CopyTo(d, 0);
                d[9] = (byte)(d.Length - 10);
                for (int i = 10; i < d.Length; i++) d[i] = (byte)dice.Next(32, 127);
            }
            MemoryStream m = new MemoryStream();
            m.Write(d, 0, d.Length);
            ScoreCode.PutInt(m, ScoreCode.Crc(d, d.Length));
            if (!OwnDrills.TryImport("DRILL1-" + ScoreCode.Text(m.ToArray()), out got)) continue;
            ok++;
            True(OwnDrills.Read(got.Id, out s) && s.Count <= 4 && s.Radius >= 2 && s.Radius <= 30 && s.Distance >= 4 && s.Distance <= 60 && s.Move <= 3 && s.Speed <= 40
                && s.Life <= 50 && s.Seconds >= 15 && s.Seconds <= 180 && s.Shape <= 3 && Scenarios.Get(got.Id) != null && got.Name == Store.CleanName(got.Name), "within the limits");
        }
        True(ok > 100, "some are fine: {0}", ok);
        foreach (string id in new string[] { "own_", "own_AQ", "own_AAAAAAAAAAAA", "own_" + new string('_', 12), "own_" + new string('A', 60) }) True(Scenarios.Get(id) == null, "no drill: {0}", id);
        s = OwnDrills.Clean(Own(-5, 999, -1, 99, 99, 1, 0, 77));
        True(s.Count == 0 && s.Radius == 30 && s.Distance == 4 && s.Move == 3 && s.Speed == 40 && s.Life == 0 && s.Length == 1 && s.Shape == 3, "limits");
        True(OwnDrills.Id(Own(1, 12, 25, 0, 30, 0, 4, 0)) == OwnDrills.Id(Own(1, 12, 25, 0, 5, 0, 4, 0)), "the speed of a still target does not matter");
        o.Id = "wide_flick";
        True(OwnDrills.Code(o) == null && OwnDrills.Code(null) == null, "only own drills have a code");
        // More drills than are remembered at once
        for (int k = 0; k < 1500; k++) True(Scenarios.Get(OwnDrills.Id(Own(1 + k % 4, 2 + k % 29, 4 + k % 57, k % 4, 2 + k % 39, 0, 1 + k % 12, 0))) != null, "drill {0}", k);
    }

    static OwnDrill Named(string id, string name) { OwnDrill o = new OwnDrill(); o.Id = id; o.Name = name; return o; }

    static void OwnSaved()
    {
        string dir = Folder("own");
        string a = OwnDrills.Id(Own(1, 12, 25, 0, 0, 0, 4, 0)), b = OwnDrills.Id(Own(2, 12, 25, 0, 0, 0, 4, 0)), c = OwnDrills.Id(Own(3, 12, 25, 0, 0, 0, 4, 0));
        try
        {
            Store one = new Store(dir), two = new Store(dir);
            Profile p = new Profile();
            p.Id = "p"; p.Name = "Alex"; p.CreatedUtc = DateTime.UtcNow;
            p.OwnDrills.Add(Named(a, "First")); p.OwnDrills.Add(Named(a, "Twice")); p.OwnDrills.Add(Named("own_nonsense", "Bad")); p.OwnDrills.Add(null);
            p.OwnDrills.RemoveAll(delegate(OwnDrill o) { return o == null; });
            one.SaveProfile(p);
            Profile x = one.LoadProfiles()[0], y = two.LoadProfiles()[0];
            True(x.OwnDrills.Count == 1 && x.OwnDrills[0].Name == "First", "saved, without the broken ones");
            // Two copies of the program at once
            x.OwnDrills.Add(Named(b, "Second")); one.SaveProfile(x);
            y.OwnDrills.Add(Named(c, "Third")); y.OwnDrills[0].Name = "Renamed"; two.SaveProfile(y);
            x = new Store(dir).LoadProfiles()[0];
            True(x.OwnDrills.Count == 3 && x.OwnDrills.Find(delegate(OwnDrill o) { return o.Id == a; }).Name == "Renamed", "both kept");
            Store three = new Store(dir);
            x = three.LoadProfiles()[0];
            x.OwnDrills.RemoveAll(delegate(OwnDrill o) { return o.Id == b; });
            three.SaveProfile(x);
            True(new Store(dir).LoadProfiles()[0].OwnDrills.Count == 2, "deleted stays deleted");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        RunRecord r = Ranked(a, 3);
        RunSummary s = Analyzer.Summarize(r, Analyzer.Analyze(r));
        True(!s.Ranked && s.Score > 0 && !Scenarios.IsRanked(r), "not ranked");
        Profile q = new Profile();
        q.Id = "q"; q.Name = "Q";
        q.History.Add(s);
        True(OwnDrills.Best(q, a) == s && OwnDrills.Best(q, b) == null && OwnDrills.Best(q, "wide_flick") == null, "but it has a best");
        RunSummary half = Analyzer.Summarize(r, Analyzer.Analyze(r));
        half.Duration = 20; half.Score = 99999;
        q.History.Add(half);
        True(OwnDrills.Best(q, a) == s, "only full runs");
        // Even a summary that claims to be ranked goes nowhere
        s.Ranked = true;
        ScoreCard card;
        True(ScoreCode.TryImport(ScoreCode.Export(q), out card) && card.Rows.Count == 0, "not in a score code");
        True(Ranks.Of(q).TrueForAll(delegate(SkillRank k) { return k.Runs == 0; }) && Coach.Report(q).SkillScores.Count == 0, "not for ranks or the coach");
        foreach (ScenarioInfo i in Scenarios.All) True(!OwnDrills.Is(i.Id), "not in the list of drills");
    }

    static void CourseEveryDrill()
    {
        int seed = 900;
        foreach (ScenarioInfo i in Scenarios.All)
        {
            if (i.IsWarmup) continue;
            RunRecord r = Ranked(i.Id, ++seed);
            double score = Analyzer.Analyze(r).Score;
            int[] c = Course.Of(r, score);
            True(c != null, "{0} has a course", i.Id);
            True(c.Length == (int)Math.Ceiling(r.Duration - 1e-9) + 1 && c[c.Length - 1] == (int)Math.Round(score), "{0}: {1} numbers for {2} s", i.Id, c.Length, r.Duration);
            if (i.ScoreRule != ScoreRule.Hits) continue;
            // Counted by hand from the clicks: the way there has to be right too, not only the end.
            for (int s = 0; s < c.Length - 1; s++)
            {
                double v = 0;
                foreach (ClickEvent e in r.Clicks) if (e.T <= s) v += e.Hit ? 100 : -25;
                True(c[s] == (int)Math.Round(Math.Max(0, v)), "{0} at {1} s: {2}, by hand {3}", i.Id, s, c[s], v);
            }
        }
    }

    /// <summary>The saved clicks of a spray are bullets: also with the button let go early, and with nothing fired at a target.</summary>
    static void CourseSprays()
    {
        int seed = 40, drills = 0;
        foreach (ScenarioInfo i in Scenarios.All)
        {
            if (!i.IsSpray) continue;
            drills++;
            for (int kind = 0; kind < 3; kind++)
            {
                Sprayer p = Sprayer.Of(kind, ++seed);
                if (kind > 0) p.LetGo = 1 + 6 * (kind - 1);
                RunRecord r = p.Play(New(i.Id, i.DefaultSeconds, seed));
                int[] c = Course.Of(r, Analyzer.Analyze(r).Score);
                True(c != null, "{0}, player {1}: has a course", i.Id, kind);
                int hits = 0;
                foreach (ClickEvent e in r.Clicks) if (e.Hit) hits++;
                True(hits > 0 && c[c.Length - 1] > 0, "{0}, player {1}: hits something", i.Id, kind);
                for (int s = 0; s < c.Length - 1; s++)
                {
                    int now = 0;
                    foreach (ClickEvent e in r.Clicks) if (e.T <= s && e.Hit) now++;
                    double v = c[c.Length - 1] * (double)now / hits;
                    True(Math.Abs(c[s] - v) <= 1.01, "{0}, player {1} at {2} s: {3}, by hand {4}", i.Id, kind, s, c[s], v);
                }
            }
        }
        True(drills > 0, "there are spray drills");
    }

    static void CourseOdd()
    {
        RunRecord r = Ranked("wide_flick", 5);
        double score = Analyzer.Analyze(r).Score;
        string before = string.Join(",", Course.Of(r, score));
        string dir = Path.Combine(Path.GetTempPath(), "AimCourse-" + Guid.NewGuid().ToString("N"));
        try
        {
            Store s = new Store(dir);
            s.SaveRun(r);
            True(string.Join(",", Course.Of(s.LoadRun(r.Id), score)) == before, "the same after saving");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        RunOptions o = new RunOptions();
        o.Style.Shape = TargetShape.Cube; o.Style.SizeScale = 1.4; o.Style.SpeedScale = 0.8;
        RunRecord cube = new SimPlayer(6).Play(Scenarios.Create("switch_move", 30, 6, GameId.CS2, o));
        True(Course.Of(cube, Analyzer.Analyze(cube).Score) != null, "other targets");
        True(Course.Of(r, score + 50) == null, "another score is not this run");
        r.Seed++;
        True(Course.Of(r, score) == null, "other targets than those that were hit");
        r.Seed--; r.Adaptive = true;
        True(Course.Of(r, score) == null, "adaptive");
        r.Adaptive = false; r.ScenarioId = "nope";
        True(Course.Of(r, score) == null && Course.Of(null, 0) == null && Course.Of(new RunRecord(), 0) == null, "unknown");

        int[] p = Course.Steady(Scenarios.Get("wide_flick"), 6000);
        True(p.Length == 61 && p[0] == 0 && p[30] == 3000 && p[60] == 6000, "steady");
        True(Course.Steady(Scenarios.Get("react_simple"), 700)[0] == 700, "an average is there from the start");
        True(Course.At(p, -1) == 0 && Course.At(p, 15) == 1500 && Course.At(p, 99) == 6000 && Course.At(null, 3) == 0, "after the end it stays");
    }
}
