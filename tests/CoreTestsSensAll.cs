// The sensitivity test with all its scenarios: the plan, the rounds, and whether it finds what is true, compared with the
// finder that came before it.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectSensAll(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "sens: full test, stopping and going on", GoingOn);
        Add(l, "sens: scenarios and their order", ScenarioRounds);
        Add(l, "sens: stored, and never mixed with older rounds", StoredSections);
        Add(l, "sens: every scenario against the finder before", CompareFinders);
        Add(l, "sens: scenarios that disagree", Disagreement);
    }

    static SensPoint At(SensRound q, double score, DateTime when)
    {
        SensPoint p = new SensPoint();
        p.Cm360 = q.Cm360; p.Seed = q.Seed; p.WhenUtc = when; p.Mode = "sens"; p.Score = score; p.Parts = new SensParts(); p.Parts.Speed = (float)score;
        p.Sections = new List<SensSection>();
        foreach (SensScenario c in SensScenarios.All)
        {
            SensSection s = new SensSection();
            s.Id = c.Id; s.Parts = new SensParts();
            if (c.Follows) s.Parts.OnTarget = s.Parts.Shake = (float)score; else s.Parts.Speed = s.Parts.Landing = (float)score;
            p.Sections.Add(s);
        }
        return p;
    }

    static void GoingOn()
    {
        SensTestPlan full = SensTestPlan.Full(43, 5), quick = SensTestPlan.Quick(43, 5);
        True(full.Rounds.Count == 30 && full.Kind == SensKind.Full && full.Total == 30, "30 rounds");
        for (int i = 0; i < 10; i++) Near(full.Rounds[i].Cm360, quick.Rounds[i].Cm360, 1e-9, "the first part is a quick test");
        HashSet<int> seeds = new HashSet<int>();
        foreach (SensRound r in full.Rounds) { seeds.Add(r.Seed); True(r.Seed > 0, "seed"); }
        True(seeds.Count == 30, "same seed twice");
        True(SensTestPlan.Open(null, Noon) == null && SensTestPlan.Open(new List<SensPoint>(), Noon) == null, "nothing to continue");
        List<SensPoint> l = new List<SensPoint>();
        for (int i = 0; i < 30; i++)
        {
            SensTestPlan rest = SensTestPlan.Open(l, Noon.AddDays(i / 10.0));
            if (i > 0)
            {
                True(rest != null && rest.Done == i && rest.Rounds.Count == 30 - i && rest.Kind == SensKind.Full, "after {0} rounds", i);
                for (int k = i; k < 30; k++) { SensRound a = rest.Rounds[k - i], b = full.Rounds[k]; Near(a.Cm360, b.Cm360, 1e-6, "value"); True(a.Seed == b.Seed && a.ScenarioId == b.ScenarioId, "seed"); }
            }
            SensRound q = full.Rounds[i];
            if (i % 7 == 3)     // started again
            {
                int again = SensTestPlan.Again(q.Seed);
                True(again != q.Seed && again > 0 && SensTestPlan.Again(again) == q.Seed && SensTestPlan.Where(again) == SensTestPlan.Where(q.Seed), "again");
                q.Seed = again;
            }
            l.Add(At(q, 50, Noon.AddDays(i / 10.0)));
        }
        True(SensTestPlan.Open(l, Noon.AddDays(3)) == null && SensTestPlan.Extend(l, Noon.AddDays(3)) == null, "finished");
        True(SensTestPlan.Open(l.GetRange(0, 12), Noon.AddDays(30)) == null, "too old");
        List<SensPoint> other = l.GetRange(0, 12);
        SensRound near = SensTestPlan.Refine(43, 9, 3).Rounds[0];
        other.Add(At(near, 50, Noon.AddDays(2)));
        True(SensTestPlan.Open(other, Noon.AddDays(2)) == null && near.ScenarioId == "sens_003", "another test came after it");

        List<SensPoint> ten = new List<SensPoint>();
        foreach (SensRound q in quick.Rounds) ten.Add(At(q, 50, Noon.AddMinutes(ten.Count)));
        True(SensTestPlan.Open(ten.GetRange(0, 4), Noon.AddDays(1)).Rounds.Count == 6 && SensTestPlan.Extend(ten.GetRange(0, 4), Noon.AddDays(1)) == null, "a quick test goes on too");
        SensTestPlan more = SensTestPlan.Extend(ten, Noon.AddHours(1));
        True(more.Kind == SensKind.Full && more.Done == 10 && more.Rounds.Count == 20, "quick becomes full");
        ten.Add(At(more.Rounds[0], 50, Noon.AddHours(1)));
        True(SensTestPlan.Open(ten, Noon.AddHours(2)).Rounds.Count == 19, "and can be stopped as well");
    }

    static void ScenarioRounds()
    {
        foreach (string bad in new string[] { null, "", "sens_", "sens_000", "sens_1FF", "sens_1ff0", "sens_200", "sens_fff", "sens_xyz" }) True(SensScenarios.Get(bad) == null, "{0} is no round", bad);
        True(Drills.IsTest("sens_mix") && Drills.IsTest("sens_1ff") && Drills.IsTest("sens_head") && !Drills.IsTest("micro"), "tests");
        foreach (ScenarioInfo i in Scenarios.All) True(!Drills.IsTest(i.Id), "{0} can be picked", i.Id);
        foreach (GameId g in Enum.GetValues(typeof(GameId))) { double sum = 0; foreach (double w in SensScenarios.Weights(g)) sum += w; Near(sum, 100, 1e-9, "weights of " + g); }

        // Over both rounds at one value every scenario sits in the middle.
        SensTestPlan p = SensTestPlan.Quick(43, 8);
        HashSet<string> orders = new HashSet<string>();
        for (int i = 0; i < 5; i++)
        {
            Drill[] a, b;
            double[] at, bt;
            Drill d = SensScenarios.Get(p.Rounds[i].ScenarioId);
            SensScenarios.Order(d, p.Rounds[i].Seed, 33, out a, out at);
            SensScenarios.Order(d, p.Rounds[9 - i].Seed, 33, out b, out bt);
            string s = "";
            for (int k = 0; k < 9; k++) { True(a[k] == b[8 - k], "mirrored"); s += a[k].Info.Id; if (k > 0) True(at[k] > at[k - 1] + 3, "too short"); }
            orders.Add(s);
        }
        True(orders.Count >= 4, "always the same order");

        // The head stays on its line, moves both ways and stops.
        double still = 0, all = 0;
        for (int s = 0; s < 40; s++)
            foreach (RunRecord c in SensScenarios.Cut(new SimPlayer(s).Play(New("sens_100", 20, s))))
            {
                List<TargetPoint> l = c.Targets[0].Points;
                for (int i = 1; i < l.Count; i++) { all++; if (Math.Abs(l[i].Yaw - l[i - 1].Yaw) < 1e-4) still++; True(Math.Abs(l[i].Pitch) < 1e-4, "off the line"); }
            }
        Note("the head stands still {0:0} % of the time", 100 * still / all);
        True(still > 0.05 * all && still < 0.4 * all, "stops");
    }

    static void StoredSections()
    {
        string dir = Folder("sens");
        try
        {
            Store s = new Store(dir);
            Profile p = s.CreateProfile("Kim");
            foreach (SensRound q in SensTestPlan.Full(43, 3).Rounds.GetRange(0, 14))
                p.SensPoints.Add(At(q, 70 - 60 * Math.Pow(Math.Log(q.Cm360 / 50), 2), Noon.AddMinutes(p.SensPoints.Count)));
            SensResult now = SensFinder.Fit(p.SensPoints, 43, Noon.AddHours(1));
            // Rounds from before, on another scale and saying something else
            foreach (SensRound q in OldPlan(3, 25)) { SensPoint o = Made(q, 0, (float)(30 + 25 * Math.Log(q.Cm360 / 43)), 5, 5); o.WhenUtc = Noon.AddDays(-1).AddMinutes(p.SensPoints.Count); p.SensPoints.Add(o); }
            s.SaveProfile(p);
            Profile r = new Store(dir).LoadProfiles()[0];
            True(r.SensPoints.Count == 24, "{0} points", r.SensPoints.Count);
            SensResult f = SensFinder.Fit(r.SensPoints, 43, Noon.AddHours(1));
            Near(f.BestCm360, now.BestCm360, 1e-3, "only the new scale counts");
            True(f.HasResult && !f.Flat && f.Aspects.Count == 9 && f.Aspects.TrueForAll(delegate(SensAspect a) { return a.Rounds == 14 && a.Clear && a.Pull == 0; }), "aspects");
            True(SensTestPlan.Open(r.SensPoints, Noon.AddHours(1)).Rounds.Count == 16, "the rest is known after a restart");
            SensResult old = SensFinder.Fit(r.SensPoints.FindAll(delegate(SensPoint q) { return q.Sections == null; }), 43, Noon);
            True(old.HasResult && old.Aspects.Count == 0, "old rounds alone still work");
            List<SensPoint> few = r.SensPoints.FindAll(delegate(SensPoint q) { return q.Sections == null || q.WhenUtc < Noon.AddMinutes(2.5); });
            Near(SensFinder.Fit(few, 43, Noon).BestCm360, old.BestCm360, 1e-9, "until the new test has enough, the old result stays");
            r.SensPoints[0].Sections[0].Parts.Speed = 4000;
            if (r.SensPoints[0].Sections[0].Parts.Speed > 100) True(!SensScore.Sound(r.SensPoints[0].Sections), "nonsense is noticed");
        }
        finally { System.IO.Directory.Delete(dir, true); }
    }

    /// <summary>The names in front, "before" and the game, are read by toolbox/readme_pictures.py.</summary>
    static void CompareFinders()
    {
        problems = new List<string>();
        const int n = 150, none = 100, first = 5000;        // other players than the weights were chosen with
        Hand[] hands = Hands();
        double offNow = 0, offOld = 0;
        for (int h = 0; h < 5; h++)
        {
            string name = h < 4 ? hands[h].Name : "no difference";
            List<List<SensPoint>> old = new List<List<SensPoint>>(), now = new List<List<SensPoint>>();
            foreach (Hand q in h < 4 ? new Hand[] { hands[h] } : hands)
            {
                Hand who = h < 4 ? q : Same(q);
                old.AddRange(Bank(who, first, h < 4 ? n : none, h == 4, delegate(int s) { return OldPlan(s, SensTestPlan.RoundSeconds); }));
                now.AddRange(Bank(who, first, h < 4 ? n : none, h == 4, delegate(int s) { return SensTestPlan.Quick(43, s).Rounds; }));
            }
            // Truth depends on the number of the test only
            Marks before = Judge(old.ToArray(), first, h == 4, GameId.Valorant);
            Note("{0,-11} {1,-14} {2}", "before", name, before.Text());
            foreach (GameId game in new GameId[] { GameId.Valorant, GameId.Fortnite, GameId.Apex })
            {
                Marks m = Judge(now.ToArray(), first, h == 4, game);
                Note("{0,-11} {1,-14} {2}", game, name, m.Text());
                if (h == 4) { Expect(m.Answered <= 0.065 * m.N && m.Sure <= 0.012 * m.N, "{0}: false winners {1} of {2}", game, m.Answered, m.N); continue; }
                Expect(m.Held >= 0.85 * m.Answered && m.Answered >= 0.7 * m.N, "{0} {1}: {2} held of {3}", game, name, m.Held, m.Answered);
                Expect(m.Off / m.Answered < before.Off / before.Answered + 0.008, "{0} {1}: further off", game, name);
                if (game == GameId.Valorant) { offNow += m.Off / m.Answered / 4; offOld += before.Off / before.Answered / 4; }
            }
        }
        Note("all players: off by {0:0.0} %, before {1:0.0} % in the same time", 100 * offNow, 100 * offOld);
        Expect(offNow < offOld, "not closer overall");
        Settle();
    }

    static void Disagreement()
    {
        problems = new List<string>();
        const int n = 60, first = 7000;
        List<SensPoint>[] same = Bank(Hands()[3], first, n, true, delegate(int s) { return SensTestPlan.Full(43, s).Rounds; });
        List<SensPoint>[] apart = Bank(Divided()[0], first, n, true, delegate(int s) { return SensTestPlan.Full(43, s).Rounds; });
        int wrong = 0, wide = 0, head = 0, clear = 0;
        string text = "";
        for (int k = 0; k < n; k++)
        {
            SensResult a = SensFinder.Fit(same[k], 43, Noon.AddMinutes(30)), b = SensFinder.Fit(apart[k], 43, Noon.AddMinutes(30));
            if (a.Aspects.Exists(delegate(SensAspect q) { return q.Pull != 0; })) wrong++;
            foreach (SensAspect q in a.Aspects) if (q.Clear) clear++;
            SensAspect w = b.Aspects.Find(delegate(SensAspect q) { return q.Id == "wide"; }), l = b.Aspects.Find(delegate(SensAspect q) { return q.Id == "head"; });
            if (w.Pull < 0) wide++;
            if (l.Pull > 0) head++;
            Expect(w.Pull <= 0 && l.Pull >= 0, "the wrong way round");
            if (w.Pull < 0 && l.Pull > 0) { text = b.SplitNote; Expect(b.Explanation.EndsWith(b.SplitNote), "not said"); }
        }
        Note("full test: {0:0.0} of 9 scenarios get their own answer; wide flicks 30 % faster found in {1} of {2}, head line 35 % slower in {3}, false alarms {4}", (double)clear / n, wide, n, head, wrong);
        Note("{0}", text);
        Expect(wrong <= 0.1 * n && wide >= WideLeast * n && head >= WideLeast * n && clear > 3 * n, "disagreement");
        Settle();
    }
    const double WideLeast = 0.4;

    /// <summary>The plan of the finder before the scenarios: the same ten values, 25 s of flicks and tracking each.</summary>
    static List<SensRound> OldPlan(int seed, double seconds)
    {
        List<SensRound> l = SensTestPlan.Quick(43, seed).Rounds;
        for (int i = 0; i < l.Count; i++) { l[i].ScenarioId = "sens_mix"; l[i].Seconds = seconds; l[i].Seed = seed * 100 + i + 1; }
        return l;
    }

    /// <summary>A quick test and the refinement around its answer.</summary>
    static List<SensPoint> Refined(Hand h, double best, int seed)
    {
        List<SensPoint> l = PlayAll(h, SensTestPlan.Quick(43, seed).Rounds, best, seed, Noon);
        SensResult r = SensFinder.Fit(l, 43, Noon.AddMinutes(9), GameId.Valorant);
        SensTestPlan p = SensTestPlan.Refine(r.HasResult && !r.Flat ? r.BestCm360 : 43, seed + 700, SensFinder.Unsure(r));
        l.AddRange(PlayAll(h, p.Rounds, best, seed, Noon.AddMinutes(12)));
        return l;
    }

    static List<SensPoint> PlayAll(Hand h, IList<SensRound> plan, double best, int seed, DateTime when)
    {
        List<SensPoint> l = new List<SensPoint>();
        for (int i = 0; i < plan.Count; i++)
        {
            SensRound q = plan[i];
            RunRecord r = h.Play(q.ScenarioId, q.Cm360, best, q.Seconds, q.Seed);
            r.StartedUtc = when.AddSeconds((q.Seconds + 8) * i + 60 * (i / 10));
            l.Add(SensFinder.ScoreRound(r, Analyzer.Analyze(r)));
        }
        return l;
    }

    static List<SensRound> Twice(int s)
    {
        List<SensRound> l = SensTestPlan.Quick(43, s).Rounds;
        l.AddRange(SensTestPlan.Quick(43, s + 90000).Rounds);
        return l;
    }

    static double Truth(int k, bool flat) { return flat ? 43 : 43 * Math.Exp(0.36 * new Random(k + 31).NextDouble() - 0.18); }

    static List<SensPoint>[] Bank(Hand h, int first, int tests, bool flat, Func<int, List<SensRound>> plan)
    {
        List<SensPoint>[] all = new List<SensPoint>[tests];
        if (plan == null) Parallel.For(0, tests, delegate(int k) { all[k] = Refined(h, Truth(first + k, flat), first + k); });
        else Parallel.For(0, tests, delegate(int k) { all[k] = PlayAll(h, plan(first + k), Truth(first + k, flat), first + k, Noon); });
        return all;
    }

    static Marks Judge(List<SensPoint>[] bank, int first, bool flat, GameId game)
    {
        Marks m = new Marks();
        for (int k = 0; k < bank.Length; k++) m.Add(SensFinder.Fit(bank[k], 43, Noon.AddMinutes(30), game), Truth(first + k, flat));
        return m;
    }

    static string Aspects(List<SensPoint>[] bank, int first, bool flat, GameId game)
    {
        Dictionary<string, double[]> of = new Dictionary<string, double[]>();
        double pulls = 0, tests = 0, claims = 0;
        for (int k = 0; k < bank.Length; k++)
        {
            SensResult r = SensFinder.Fit(bank[k], 43, Noon.AddMinutes(30), game);
            bool any = false, said = false;
            foreach (SensAspect a in r.Aspects)
            {
                double[] v;
                if (!of.TryGetValue(a.Id, out v)) of[a.Id] = v = new double[4];
                if (a.Pull != 0) { v[0]++; any = true; }
                if (!a.Clear) continue;
                said = true;
                v[1]++; v[2] += Math.Abs(Math.Log(a.BestCm360 / Truth(first + k, flat)));
                if (Truth(first + k, flat) >= a.LowCm360 && Truth(first + k, flat) <= a.HighCm360) v[3]++;
            }
            tests++; if (any) pulls++; if (said) claims++;
        }
        string s = "";
        foreach (KeyValuePair<string, double[]> p in of)
            s += S(" {0} {1:0}%/{2:0}/{3:0}", p.Key, 100 * p.Value[1] / tests, 100 * p.Value[2] / Math.Max(1, p.Value[1]), 100 * p.Value[3] / Math.Max(1, p.Value[1]));
        return S("pull {0:0.0} %, any claim {1:0.0} %; said/off/held{2}", 100 * pulls / tests, 100 * claims / tests, s);
    }

    /// <summary>
    /// --sens-study: the finder before against this one, for the same time of play. Takes many minutes, so it can be split:
    /// SENS_ONLY = part of a plan's name, SENS_N = tests per player, SENS_FIRST = first player, SENS_NONE = only players without
    /// a difference, SENS_DUMP = file for a table of all parts instead.
    /// </summary>
    static void SensStudy()
    {
        string table = Environment.GetEnvironmentVariable("SENS_DUMP");
        if (table != null) { Dump(table); return; }
        int n = int.Parse(Environment.GetEnvironmentVariable("SENS_N") ?? "150"), first = int.Parse(Environment.GetEnvironmentVariable("SENS_FIRST") ?? "5000");
        string only = Environment.GetEnvironmentVariable("SENS_ONLY") ?? "";
        bool none = Environment.GetEnvironmentVariable("SENS_NONE") != null;
        Hand[] hands = Hands();
        Func<int, List<SensRound>>[] plans =
        {
            delegate(int s) { return OldPlan(s, 25); }, delegate(int s) { return OldPlan(s, SensTestPlan.RoundSeconds); },
            delegate(int s) { return SensTestPlan.Quick(43, s).Rounds; }, delegate(int s) { return SensTestPlan.Full(43, s).Rounds; }, null, delegate(int s) { return Twice(s); }
        };
        string[] names = { "old 25 s", "old, same time", "quick", "full", "refined", "twice" };
        for (int p = 0; p < plans.Length; p++)
        {
            if (!names[p].Contains(only)) continue;
            for (int h = none ? 4 : 0; h < 5; h++)
            {
                List<SensPoint>[] bank;
                if (h < 4) bank = Bank(hands[h], first, n, false, plans[p]);
                else
                {
                    List<List<SensPoint>> z = new List<List<SensPoint>>();
                    foreach (Hand q in hands) z.AddRange(Bank(Same(q), first, n, true, plans[p]));
                    bank = z.ToArray();
                }
                foreach (GameId game in new GameId[] { GameId.Valorant, GameId.Fortnite, GameId.Apex })
                {
                    Marks m = new Marks();
                    for (int k = 0; k < bank.Length; k++) m.Add(SensFinder.Fit(bank[k], 43, Noon.AddMinutes(30), game), Truth(first + k, h == 4));
                    Console.WriteLine("{0,-15} {1,-9} {2,-14} {3}", names[p], game, h < 4 ? hands[h].Name : "no difference", m.Text());
                    if (p >= 2 && game == GameId.Valorant) Console.WriteLine("      " + Aspects(bank, first, h == 4, game));
                }
            }
            if (p < 2 || p == 5) continue;
            if (none) continue;
            // Players whose scenarios really want different values
            foreach (Hand d in Divided())
            {
                List<SensPoint>[] bank = Bank(d, first, n, true, plans[p]);
                Console.WriteLine("{0,-7} {1,-34} {2}", names[p], d.Name, Judge(bank, first, true, GameId.Valorant).Text());
                Console.WriteLine("      " + Pulls(bank));
            }
        }
    }

    /// <summary>Every part of every scenario as a table, for choosing the weights with players the tests do not use.</summary>
    static void Dump(string file)
    {
        using (System.IO.StreamWriter w = new System.IO.StreamWriter(file))
            for (int h = 0; h < 8; h++)
            {
                Hand hand = Hands()[h % 4];
                List<SensPoint>[] bank = Bank(h < 4 ? hand : Same(hand), 0, 300, h >= 4, delegate(int s) { return SensTestPlan.Quick(43, s).Rounds; });
                for (int k = 0; k < bank.Length; k++)
                    foreach (SensPoint p in bank[k])
                    {
                        w.Write(S("{0} {1} {2:0.0000} {3:0.0000}", h, k, Math.Log(p.Cm360 / 43), Math.Log(Truth(k, h >= 4) / 43)));
                        foreach (SensScenario c in SensScenarios.All)
                        {
                            SensParts q = SensScore.Find(p, c.Id);
                            foreach (float v in SensScore.List(q)) w.Write(S(" {0:0.00}", v));
                        }
                        w.WriteLine();
                    }
            }
    }

    static Hand[] Divided()
    {
        Hand a = Hands()[3], b = Hands()[3], c = Hands()[3];
        a.Name = "wide -30 %, head line +35 %"; a.Own["wide"] = -0.3; a.Own["head"] = 0.3;
        b.Name = "micro +35 %"; b.Own["micro"] = 0.3;
        c.Name = "tracking -26 %"; foreach (string id in new string[] { "slow", "fast", "turns", "strafe" }) c.Own[id] = -0.3;
        return new Hand[] { a, b, c };
    }

    static string Pulls(List<SensPoint>[] bank)
    {
        Dictionary<string, int[]> of = new Dictionary<string, int[]>();
        foreach (List<SensPoint> t in bank)
            foreach (SensAspect a in SensFinder.Fit(t, 43, Noon.AddMinutes(30), GameId.Valorant).Aspects)
            {
                int[] v;
                if (!of.TryGetValue(a.Id, out v)) of[a.Id] = v = new int[2];
                if (a.Pull != 0) v[a.Pull < 0 ? 0 : 1]++;
            }
        string s = "wants it faster/slower, % of tests:";
        foreach (KeyValuePair<string, int[]> p in of) s += S(" {0} {1:0}/{2:0}", p.Key, 100.0 * p.Value[0] / bank.Length, 100.0 * p.Value[1] / bank.Length);
        return s;
    }
}
