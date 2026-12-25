// Tests for the situations with figures: clutch, friend or enemy, smoke, turn around.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;

public static partial class CoreTests
{
    static void CollectSituations(List<KeyValuePair<string, Action>> l)
    {
        Add(l, "situations: clutch, three from different walls", ClutchMix);
        Add(l, "situations: clutch, one shot ends the fight", ClutchEnds);
        Add(l, "situations: friends look different and are left alone", Friends);
        Add(l, "situations: out of the smoke", SmokeMix);
        Add(l, "situations: the smoke has a round edge at every height", SmokeEdge);
        Add(l, "situations: beside and behind", Behind);
        Add(l, "situations: survival, faster until the third miss", Survival);
        Add(l, "situations: fair for slow, average and good players", SituationsFair);
        Add(l, "situations: one clear thing to work on", SituationsFocus);
        Add(l, "situations: adaptive, saved, left early, hold fire", SituationsFiles);
    }

    static readonly string[] Situations = { "clutch", "friend_foe", "smoke", "turn_around" };

    /// <summary>Acts on what can be seen, or on the mark when somebody is out of view. Knows its own mistakes.</summary>
    sealed class Fighter
    {
        public double React = 0.27, Spread = 0.03, Slow = 1.1, Beside = 0.12, Fooled = 0.12, TurnSlow = 1, Pause = 0.06;
        /// <summary>How long it takes to look at the next enemy when one is down.</summary>
        public double Again = 0.16;
        public int FriendsShot;
        readonly Random dice;
        public Fighter(int seed) { dice = new Random(seed); }

        public static Fighter Of(int kind, int seed)
        {
            Fighter f = new Fighter(seed);
            if (kind == 0) { f.React = 0.36; f.Slow = 1.45; f.Beside = 0.3; f.Fooled = 0.3; f.Pause = 0.1; f.Again = 0.25; }
            if (kind == 2) { f.React = 0.2; f.Slow = 0.85; f.Beside = 0.05; f.Fooled = 0.03; f.Pause = 0.04; f.Again = 0.11; }
            return f;
        }

        double Wait(double mean) { return Math.Max(0.1, mean + Spread * (dice.NextDouble() + dice.NextDouble() + dice.NextDouble() - 1.5) * 2); }

        public RunRecord Play(IScenarioRun run)
        {
            LiveTarget[] live = new LiveTarget[4];
            Occluder[] walls = new Occluder[run.GetOccluders(new Occluder[4])];
            run.GetOccluders(walls);
            double x = 0, y = 0, fx = 0, fy = 0, from = 0, secs = 1, look = -1, shot = -1, lastKill = -9;
            bool miss = false;
            int target = -1;
            HashSet<int> ignored = new HashSet<int>();
            for (int k = 1; !run.Finished; k++)
            {
                double t = k * 0.001;
                run.Advance(t);
                int n = run.GetTargets(live), at = -1, first = -1;
                for (int i = 0; i < n; i++)
                {
                    if (live[i].State == TargetState.Waiting || ignored.Contains(live[i].Id) || (walls.Length > 0 && !SimPlayer.Shows(live[i], walls))) continue;
                    if (live[i].Id == target) at = i;
                    if (first < 0 || Math.Abs(live[i].Yaw - x) < Math.Abs(live[first].Yaw - x)) first = i;
                }
                if (at < 0)
                {
                    target = -1; shot = -1;
                    if (first < 0)
                    {
                        // Nobody there: back to the middle, where there is one
                        if (walls.Length > 0) x -= x * 0.012;
                        y -= y * 0.012;
                        run.OnMouse(t, (float)x, (float)y);
                        continue;
                    }
                    target = live[first].Id;
                    look = t + (t - lastKill < 0.5 ? Again : Wait(React));
                    if (live[first].State == TargetState.Leave && dice.NextDouble() >= Fooled) { ignored.Add(target); target = -1; continue; }
                    if (live[first].State == TargetState.Leave) FriendsShot++;
                    continue;
                }
                if (t < look) continue;
                LiveTarget g = live[at];
                double wide = Math.Abs(g.Yaw - x);
                if (shot < 0)
                {
                    fx = x; fy = y; from = t;
                    secs = (0.1 + 0.045 * Math.Log(1 + wide / g.RadiusDeg, 2) + 0.002 * Math.Max(0, wide - 20)) * Slow * (wide > 45 ? TurnSlow : 1);
                    shot = t + secs + Pause;
                    miss = dice.NextDouble() < Beside;
                }
                double u = Math.Min(1, (t - from) / secs), j = u * u * u * (10 - 15 * u + 6 * u * u);
                double tx = g.Yaw + (miss ? 4 * g.RadiusDeg : 0), ty = g.Pitch - (miss ? 0 : 2 * g.RadiusDeg);
                x = fx + (tx - fx) * j; y = fy + (ty - fy) * j;
                run.OnMouse(t, (float)x, (float)y);
                if (t < shot) continue;
                if (!miss && Hit.Covered(new List<Occluder>(walls), x, y)) continue;      // sees the wall under the crosshair
                if (run.OnClick(t, (float)x, (float)y)) { lastKill = t; target = -1; }
                look = t + 0.12; shot = -1;
            }
            return run.Finish();
        }
    }

    static RunRecord Nobody(string id, int seed, RunOptions o)
    {
        IScenarioRun run = Scenarios.Create(id, 60, seed, GameId.Valorant, o);
        run.Advance(run.Duration);
        True(run.Finished && run.RoundsDone == run.Info.Rounds, "{0} {1}: {2} rounds without a player", id, seed, run.RoundsDone);
        return run.Finish();
    }

    static bool InView(RunRecord r, TargetTrack t, double at)
    {
        LiveTarget v = new LiveTarget();
        t.PositionAt(at, out v.Yaw, out v.Pitch);
        v.RadiusDeg = t.RadiusDeg; v.Shape = t.Shape; v.Body = t.Body;
        return SimPlayer.Shows(v, r.Occluders.ToArray());
    }

    static RunOptions Calm() { RunOptions o = new RunOptions(); o.HoldFire = true; return o; }

    static void ClutchMix()
    {
        int together = 0, fights = 0;
        double closest = 99;
        foreach (double size in new double[] { 0.4, 1, 2.5 })
            for (int seed = 0; seed < 30; seed++)
            {
                RunOptions o = Calm(); o.Style.SizeScale = size;
                RunRecord r = Nobody("clutch", seed, o);
                True(r.Occluders.Count == 4 && r.Targets.Count == 24 && r.Rounds == 24, "{0} walls, {1} enemies", r.Occluders.Count, r.Targets.Count);
                int pairs = 0;
                for (int f = 0; f < 8; f++)
                {
                    HashSet<int> from = new HashSet<int>();
                    for (int i = 0; i < 3; i++)
                    {
                        TargetTrack t = r.Targets[3 * f + i];
                        float x = t.Points[0].Yaw;
                        int wall = r.Occluders.FindIndex(delegate(Occluder w) { return x > w.YawLeft && x < w.YawRight; });
                        True(wall >= 0 && from.Add(wall), "each behind another wall");
                        True(!InView(r, t, t.VisibleT - 0.002) && InView(r, t, t.VisibleT + 0.03), "x{0}: seen too soon or too late", size);
                        True(InView(r, t, t.VisibleT + 1.5), "stays out");
                        if (i == 0) { if (f > 0) True(t.VisibleT > r.Targets[3 * f - 1].EndT + 0.9, "a break between fights"); continue; }
                        double gap = t.VisibleT - r.Targets[3 * f + i - 1].VisibleT;
                        if (gap < 0.3) pairs++; else closest = Math.Min(closest, gap);
                    }
                    fights++;
                }
                True(pairs == 4, "two at once in {0} of 8 fights", pairs);
                together += pairs;
            }
        Note("{0} of {1} fights have two at once, otherwise at least {2:0.00} s between two enemies", together, fights, closest);
        True(closest > 0.5, "too close: {0}", closest);
    }

    static void ClutchEnds()
    {
        LiveTarget[] live = new LiveTarget[4];
        Occluder[] w = new Occluder[4];
        int lost = 0, after = 0;
        for (int seed = 0; seed < 10; seed++)
        {
            // Kills one, waits to be shot, then tries the others and at last the one who shot
            IScenarioRun run = New("clutch", 60, seed);
            run.GetOccluders(w);
            int fight = -1, killed = 0;
            double told = -1, said = 0;
            for (int k = 1; !run.Finished; k++)
            {
                double t = k * 0.001;
                int before = run.RoundsDone;
                run.Advance(t);
                if (run.RoundsDone > before) { True(run.RoundsDone % 3 == 0, "the rest of the fight goes at once"); continue; }
                if (run.RoundsDone / 3 != fight) { fight = run.RoundsDone / 3; killed = 0; }
                int n = run.GetTargets(live);
                bool dead = run.ShotAt > told;
                for (int i = 0; i < n; i++)
                {
                    if (live[i].State == TargetState.Waiting || Hit.Covered(new List<Occluder>(w), live[i].Yaw, live[i].Pitch)) continue;
                    if (!dead && killed == 0 && fight % 2 == 0) { True(run.OnClick(t, live[i].Yaw, live[i].Pitch), "first one"); killed++; break; }
                    if (!dead || t < run.ShotAt + 0.2) continue;
                    after++;
                    before = run.RoundsDone;
                    True(!run.OnClick(t, live[i].Yaw, live[i].Pitch), "no hit after being shot");
                    if (run.RoundsDone == before) continue;
                    True(run.LastEnd == TryEnd.Shot && run.RoundsDone % 3 == 0, "over: {0}", run.LastEnd);
                    said = run.LastLateMs; Near(said, 1000 * (t - run.ShotAt), 0.01, "how late"); told = run.ShotAt; lost++;
                    break;
                }
            }
            double score = run.LiveScore;
            RunRecord r = run.Finish();
            RunAnalysis a = Analyzer.Analyze(r);
            Near(a.Score, score, 0, "live score");
            True(a.Rounds.Fights == 8 && a.Rounds.FightsWon == 0 && a.Rounds.ShotFirst == 8 && a.Rounds.Hit == 4 && a.Rounds.OverBefore == 12 && a.Rounds.Played == 24, "{0} shot, {1} hit, {2} over", a.Rounds.ShotFirst, a.Rounds.Hit, a.Rounds.OverBefore);
            True(a.Peeks.Count == 24 && a.Shots == a.Hits, "late shots are no misses");
        }
        Note("{0} fights lost, {1} shots after being hit", lost, after);
        True(lost > 40 && after > lost, "enough of them");
        // All three down wins the fight
        RunAnalysis good = Analyzer.Analyze(Fighter.Of(2, 1).Play(New("clutch", 60, 1)));
        True(good.Rounds.FightsWon > 3 && good.Rounds.FightsWon + good.Rounds.ShotFirst == 8, "won {0}", good.Rounds.FightsWon);
    }

    static void Friends()
    {
        HashSet<string> orders = new HashSet<string>();
        foreach (TargetShape shape in Shapes)
            for (int seed = 0; seed < 20; seed++)
            {
                RunRecord r = Nobody("friend_foe", seed, Look(shape));
                string order = "";
                int friends = 0;
                foreach (TargetTrack t in r.Targets)
                {
                    bool friend = t.Kind == TargetState.Leave;
                    if (friend) friends++;
                    order += friend ? "f" : "e";
                    True(friend ? t.Shape != shape && t.ShotT == 0 : t.Kind == TargetState.Go && t.Shape == shape, "looks");
                    True(t.Body && !InView(r, t, t.VisibleT - 0.002) && InView(r, t, t.VisibleT + 0.03), "first seen");
                }
                orders.Add(order);
                RunAnalysis a = Analyzer.Analyze(r);
                True(friends == 6 && a.Rounds.LeaveShown == 6 && a.Rounds.Won == 6 && a.Rounds.WrongShots == 0 && a.Score == 300, "{0} friends, {1} points for doing nothing", friends, a.Score);
            }
        True(orders.Count >= 19, "{0} orders", orders.Count);
        // Shooting everybody costs more than leaving friends alone
        double all = 0, right = 0;
        for (int seed = 0; seed < 20; seed++)
        {
            Fighter f = Fighter.Of(1, seed); f.Fooled = 1;
            RunAnalysis a = Analyzer.Analyze(f.Play(New("friend_foe", 60, seed)));
            True(a.Rounds.WrongShots >= 4 && a.Rounds.WrongShots <= f.FriendsShot && Found(a, "wrong_target"), "{0} friends shot", a.Rounds.WrongShots);
            all += a.Score / 20;
            f = Fighter.Of(1, seed); f.Fooled = 0;
            a = Analyzer.Analyze(f.Play(New("friend_foe", 60, seed)));
            True(a.Rounds.WrongShots == 0, "none");
            right += a.Score / 20;
        }
        Note("shooting everybody {0:0} points, leaving friends alone {1:0}", all, right);
        True(right > all + 300, "guessing must not pay");
        Near(Scenarios.Get("friend_foe").MaxScore, 1500, 0, "limit");
    }

    static void SmokeEdge()
    {
        Occluder cloud = SmokeCover.Create(11.25);
        List<Occluder> walls = new List<Occluder> { cloud };
        True(Hit.Covered(walls, 360, 0) && !Hit.Covered(walls, 10.8, 3.8), "clear outside the top corner");
        True(Hit.Covered(walls, 10.8, -6.3) && !Hit.Covered(walls, 10.8, -16), "widest at the centre");
        foreach (TargetShape shape in Enum.GetValues(typeof(TargetShape)))
            foreach (double radius in new double[] { 0.32, 0.8, 1.75 })
                foreach (double pitch in new double[] { -1.3, 0, 1.3 })
                    foreach (int side in new int[] { -1, 1 })
                    {
                        double edge = SmokeCover.Opening(cloud, side, pitch, radius, shape);
                        True(SmokeCover.Hides(cloud, edge - side * 0.02, pitch, radius, shape, true), "hidden before exposure");
                        True(!SmokeCover.Hides(cloud, edge + side * 0.02, pitch, radius, shape, true), "visible after exposure");
                        True(!Hit.Covered(walls, edge + side * (Hit.BodyReach(pitch, radius) * 2 + 0.3), pitch), "head is exposed on a short swing");
                    }
    }

    static void SmokeMix()
    {
        double least = 9, most = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            RunRecord r = Nobody("smoke", seed, Calm());
            True(r.Occluders.Count == 1 && r.Occluders[0].YawLeft < -6.9f && r.Occluders[0].YawRight > 6.9f, "one cloud in the middle");
            int left = 0;
            foreach (TargetTrack t in r.Targets)
            {
                float x, y;
                t.PositionAt(t.VisibleT + 0.3, out x, out y);
                if (x < 0) left++;
                True(!InView(r, t, t.VisibleT - 0.002), "smoke revealed too soon, seed {0}, peek {1}", seed, t.Id);
                True(InView(r, t, t.VisibleT + 0.03) && InView(r, t, t.EndT - 0.03), "exposed during the peek");
                True(!InView(r, t, t.EndT), "still exposed after retreat, seed {0}, peek {1}", seed, t.Id);
                least = Math.Min(least, t.EndT - t.VisibleT); most = Math.Max(most, t.EndT - t.VisibleT);
            }
            True(left == 8, "{0} on the left", left);
        }
        Note("out for {0:0.00} to {1:0.00} s", least, most);
        True(least > 0.9 && most < 1.6, "a short moment");
        True(Nobody("smoke", 1, new RunOptions()).Targets.FindAll(delegate(TargetTrack t) { return t.ShotT > 0; }).Count == 16, "they shoot");
    }

    static void Behind()
    {
        LiveTarget[] live = new LiveTarget[4];
        for (int seed = 0; seed < 30; seed++)
        {
            IScenarioRun run = New("turn_around", 60, seed);
            Random dice = new Random(seed);
            double yaw = 400 * dice.NextDouble();       // several times around is fine
            int last = -1, left = 0;
            List<double> angles = new List<double>();
            List<bool> sides = new List<bool>();
            for (int k = 1; !run.Finished; k++)
            {
                double t = k * 0.001;
                run.OnMouse(t, (float)yaw, 0);
                run.Advance(t);
                if (run.GetTargets(live) == 0 || live[0].Id == last) continue;
                last = live[0].Id;
                double off = live[0].Yaw - yaw;
                True(live[0].Body && live[0].State == TargetState.Normal && Math.Abs(off) > 49 && Math.Abs(off) < 181, "at {0}", off);
                angles.Add(Math.Abs(off)); sides.Add(off < 0);
                if (off < 0) left++;
                yaw = live[0].Yaw;
                if (dice.Next(3) > 0) True(run.OnClick(t + 0.0001, live[0].Yaw, live[0].Pitch), "hit");
            }
            RunAnalysis a = Analyzer.Analyze(run.Finish());
            angles.Sort();
            True(left == 7 && angles.Count == 14, "{0} left of {1}", left, angles.Count);
            Near(angles[0], 50, 0.1, "beside"); Near(angles[13], 180, 0.1, "behind");
            for (int i = 0; i < 14; i++) True(a.Peeks[i].FromLeft == sides[i], "side {0}", i);
        }
        True(Scenarios.Get("turn_around").IsBehind && New("turn_around", 60, 1).GetOccluders(new Occluder[4]) == 0, "no walls");
    }

    static void Survival()
    {
        ScenarioInfo info = Scenarios.Get("survival");
        // Nobody plays: three enemies, then it is over
        IScenarioRun idle = New("survival", 60, 1);
        idle.Advance(idle.Duration);
        True(idle.Finished && idle.RoundsDone == 3 && idle.LiveScore == 0, "ends after three");
        True(Scenarios.IsRanked(idle.Finish()) && !info.CanAdapt, "a finished run");
        // Left early: not ranked, and the coach does not count it
        IScenarioRun cut = New("survival", 60, 1);
        LiveTarget[] live = new LiveTarget[4];
        int hits = 0, saw = -1;
        double since = 0;
        for (int k = 1; hits < 5 && !cut.Finished; k++)
        {
            cut.Advance(k * 0.001);
            if (cut.GetTargets(live) == 0 || live[0].State == TargetState.Waiting) continue;
            if (live[0].Id != saw) { saw = live[0].Id; since = k * 0.001; }
            if (k * 0.001 > since + 0.35 && cut.OnClick(k * 0.001, live[0].Yaw, live[0].Pitch)) hits++;
        }
        RunRecord left = cut.Finish();
        True(left.Rounds >= 5 && !Scenarios.IsRanked(left), "left early");
        // Faster every round, never the same side for long, and even in every ten
        string[] names = { "slow", "average", "good" };
        double[] far = new double[3], secs = new double[3], skill = new double[3], least = { 99, 99, 99 }, most = new double[3];
        for (int w = 0; w < 3; w++)
        {
            for (int seed = 0; seed < 80; seed++)
            {
                IScenarioRun run = New("survival", 60, seed);
                RunRecord r = Fighter.Of(w, seed).Play(run);
                RunAnalysis a = Analyzer.Analyze(r);
                RunSummary s = Analyzer.Summarize(r, a);
                True(r.Rounds < 60 && r.Rounds - a.Rounds.Hit == 3 && s.Ranked && s.Won == a.Rounds.Hit, "{0} rounds, {1} hit", r.Rounds, a.Rounds.Hit);
                True((int)Math.Floor(a.Score / 100) == a.Rounds.Hit && a.Score <= info.MaxScore, "the score is how far it went");
                Near(a.Score, run.LiveScore, 0, "live score");
                far[w] += a.Rounds.Hit / 80.0; secs[w] += r.Duration / 80; skill[w] += a.SkillScore / 80;
                least[w] = Math.Min(least[w], a.Rounds.Hit); most[w] = Math.Max(most[w], a.Rounds.Hit);
                for (int i = 0; i + 10 <= r.Rounds; i += 10)
                {
                    int one = 0;
                    for (int k = i; k < i + 10; k++) if (r.Targets[k].Points[0].Yaw < 0) one++;
                    True(one == 5, "{0} of ten from the left", one);
                }
                foreach (TargetTrack t in r.Targets)
                    if (t.ShotT > 0) Near(t.ShotT - t.VisibleT, 1.6 / Math.Pow(1.035, t.Id), (1 / 0.88 - 1 + 1e-4) * 1.6 / Math.Pow(1.035, t.Id), "time until they shoot");
                if (seed != 3) continue;
                string dir = Folder("survival");
                try { Store store = new Store(dir); Named(r, "rsurvival"); store.SaveRun(r); RunRecord back = store.LoadRun("rsurvival"); Same(r, back, "survival"); True(Scenarios.IsRanked(back), "ranked"); }
                finally { Directory.Delete(dir, true); }
            }
            Note("{0}: gets {1:0.0} far ({2} to {3}), {4:0} s, skill {5:0}", names[w], far[w], least[w], most[w], secs[w], skill[w]);
        }
        True(far[0] > 4 && far[1] > far[0] + 4 && far[2] > far[1] + 4 && most[2] < 55, "nobody loses at once or plays for ever");
        True(skill[1] > 38 && skill[1] < 62, "an average player is around 50: {0}", skill[1]);
    }

    static void SituationsFair()
    {
        string[] names = { "slow", "average", "good" };
        const int runs = 60;
        string wrong = null;
        foreach (string id in Situations)
        {
            double[] won = new double[3], secs = new double[3], skill = new double[3], least = { 99, 99, 99 }, most = new double[3], fights = new double[3], shot = new double[3];
            int rounds = Scenarios.Get(id).Rounds;
            for (int w = 0; w < 3; w++)
            {
                for (int seed = 0; seed < runs; seed++)
                {
                    RunRecord r = Fighter.Of(w, seed).Play(New(id, 60, seed));
                    RunAnalysis a = Analyzer.Analyze(r);
                    won[w] += (double)a.Rounds.Won / runs; secs[w] += r.Duration / runs; skill[w] += a.SkillScore / runs; fights[w] += (double)a.Rounds.FightsWon / runs; shot[w] += (double)a.Rounds.ShotFirst / runs;
                    least[w] = Math.Min(least[w], a.Rounds.Won); most[w] = Math.Max(most[w], a.Rounds.Won);
                    True(a.Score <= Scenarios.Get(id).MaxScore && Scenarios.IsRanked(r), "ranked, within the limit");
                }
                Note("{0}, {1}: wins {2:0.0} of {3} ({4} to {5}), shot {6:0.0} times, skill {7:0}, {9:0} s{8}", id, names[w], won[w], rounds, least[w], most[w], shot[w], skill[w],
                    id == "clutch" ? string.Format(System.Globalization.CultureInfo.InvariantCulture, ", {0:0.0} of 8 fights", fights[w]) : "", secs[w]);
            }
            // Around the end nearly every round is won, so speed has to keep good players apart.
            if (!(won[0] > 0.2 * rounds && won[1] > won[0] + 0.05 * rounds && won[2] > won[1] + 0.03 * rounds && won[2] < rounds && least[2] < rounds && skill[2] < 85)) wrong = id + ": somebody always wins or always loses";
            if (!(skill[1] > 38 && skill[1] < 62 && skill[0] < skill[1] - 8 && skill[2] > skill[1] + 8)) wrong = id + ": an average player should be around 50";
            if (id == "clutch" && !(fights[0] > 0.4 && fights[1] > fights[0] + 0.8 && fights[2] > fights[1] + 0.8 && fights[2] < 7.8)) wrong = "clutch: fights";
        }
        True(wrong == null, "{0}", wrong);
    }

    static void SituationsFocus()
    {
        Action<string, string, Action<Fighter>> check = delegate(string id, string want, Action<Fighter> habit)
        {
            int named = 0;
            string say = "", else_ = "";
            for (int seed = 0; seed < 20; seed++)
            {
                Fighter f = Fighter.Of(2, seed);
                habit(f);
                RunAnalysis a = Analyzer.Analyze(f.Play(New(id, 60, seed)));
                Finding top = a.Findings.Find(delegate(Finding x) { return !x.IsStrength; });
                if (top == null ? want == null : want != null && Array.IndexOf(want.Split('|'), top.Id) >= 0) named++; else else_ += " " + (top == null ? "nothing" : top.Id);
                if (top == null) continue;
                say = top.Detail;
                True(Lessons.Get(top.Id) != null || top.Severity == 0, "lesson for {0}", top.Id);
                if (top.Severity > 0) True(Coach.AfterRound(new Profile(), a)[0].FindingId == top.Id, "suggestion");
            }
            Note("{0}, {1}: first in {2} of 20.{4} {3}", id, want ?? "nothing wrong", named, say, else_ == "" ? "" : " Otherwise" + else_ + ".");
            True(named >= 16, "{0}: {1} only {2} times", id, want, named);
        };
        foreach (string id in Situations) check(id, null, delegate(Fighter f) { f.Beside = 0; f.Fooled = 0; });
        check("clutch", "peek_late", delegate(Fighter f) { f.Beside = 0; f.Slow = 1.6; f.Again = 0.45; });
        check("clutch", "peek_missed", delegate(Fighter f) { f.Beside = 0.75; });
        check("friend_foe", "wrong_target", delegate(Fighter f) { f.Fooled = 0.8; f.Beside = 0; });
        check("smoke", "peek_missed", delegate(Fighter f) { f.Beside = 0.75; });
        check("smoke", "peek_late", delegate(Fighter f) { f.Beside = 0; f.Slow = 2; f.React = 0.32; f.Pause = 0.35; });
        check("survival", "peek_late", delegate(Fighter f) { f.Beside = 0; f.Slow = 1.8; f.React = 0.24; f.Pause = 0.3; });
        // With three lost rounds in all, the shots beside the enemies can weigh more than the enemies that got away.
        check("survival", "peek_missed|low_accuracy", delegate(Fighter f) { f.Beside = 0.7; });
        check("turn_around", "slow_turn", delegate(Fighter f) { f.Beside = 0; f.TurnSlow = 2.4; });
    }

    static void SituationsFiles()
    {
        string dir = Folder("situations");
        try
        {
            Store s = new Store(dir);
            foreach (string id in Situations)
            {
                double[] end = new double[2];
                for (int w = 0; w < 2; w++)
                    for (int seed = 0; seed < 5; seed++)
                    {
                        RunOptions o = new RunOptions(); o.Adaptive = true;
                        RunRecord r = Fighter.Of(2 * w, seed).Play(Scenarios.Create(id, 60, seed, GameId.Valorant, o));
                        True(!Scenarios.IsRanked(r) && r.Rounds == Scenarios.Get(id).Rounds, "adaptive");
                        end[w] += r.EndDifficulty / 5;
                    }
                Note("{0}: a slow player ends at difficulty {1:0.00}, a good one at {2:0.00}", id, end[0], end[1]);
                True(end[0] < 0.95 && end[1] > 1.05, "{0}: difficulty {1:0.00} and {2:0.00}", id, end[0], end[1]);

                RunRecord q = Named(Fighter.Of(1, 3).Play(New(id, 60, 3)), "r" + id.Replace("_", ""));
                s.SaveRun(q);
                RunRecord back = s.LoadRun(q.Id);
                Same(q, back, id);
                if (id == "smoke") True(back.Occluders[0].Spherical, "smoke retains the same cover on replay");
                RunAnalysis a = Analyzer.Analyze(q), b = Analyzer.Analyze(back);
                True(a.Score == b.Score && a.Rounds.Won == b.Rounds.Won && a.Rounds.FightsWon == b.Rounds.FightsWon && a.Findings.Count == b.Findings.Count, "same analysis");
                True(!Scenarios.IsRanked(Nobody(id, 2, Calm())), "holding fire is not ranked");
                foreach (double d in new double[] { 0.2, 10 }) { RunOptions o = new RunOptions(); o.Adaptive = true; o.StartDifficulty = d; o.Style.SpeedScale = d < 1 ? 0.4 : 2.5; Nobody(id, 2, o); }

                // Left early, at any moment: the score on the screen is the score of the result.
                for (int seed = 0; seed < 12; seed++)
                {
                    IScenarioRun run = New(id, 60, seed);
                    LiveTarget[] live = new LiveTarget[4];
                    double stop = 3 + 2.3 * seed, look = 0;
                    for (int k = 1; k * 0.001 < stop && !run.Finished; k++)
                    {
                        double t = k * 0.001;
                        run.Advance(t);
                        int n = run.GetTargets(live);
                        if (t < look) continue;
                        for (int i = n - 1; i >= 0; i--) if (live[i].State != TargetState.Waiting && run.OnClick(t, live[i].Yaw, live[i].Pitch)) { look = t + 0.3; break; }
                    }
                    RunRecord r = run.Finish();
                    a = Analyzer.Analyze(r);
                    True(a.Rounds.Played == run.RoundsDone, "{0} left after {1} s: {2} rounds, {3} counted", id, stop, run.RoundsDone, a.Rounds.Played);
                    Near(a.Score, run.LiveScore, 0, id + " left early");
                }
            }
        }
        finally { Directory.Delete(dir, true); }
    }
}
