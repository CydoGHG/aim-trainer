// The sensitivity finder: introduction, result, the measurements behind it, and the exact value for games with a coarse slider.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed class SensScreen : Screen
    {
        enum View { Result, Details, Exact }

        static readonly string[] FlickParts = { "Speed", "First shot hits", "Lands close", "Few corrections", "Balanced misses", "Straight path", "Steady pace" };
        static readonly string[] TrackParts = { "On target", "Stays close", "Keeps up", "Calm aim", "Follows turns" };

        SensResult res;
        List<SensSetting> games;
        SensSetting mine;
        double cm;                  // the value all games are shown for
        bool allOld;                // only points from before the parts were measured
        View view;
        int picked;

        public SensResult Result { get { return res; } }
        public void ShowDetails(int step) { view = View.Details; if (step >= 0) picked = step; }
        public void ShowExact() { view = View.Exact; }

        public override void Enter(App a)
        {
            view = View.Result;
            // The parts are stored, so the same rounds are weighed anew when the player changes the game.
            res = SensFinder.Fit(a.P.SensPoints, a.Cm360, a.UtcNow, a.P.Game);
            cm = res.HasResult ? res.BestCm360 : a.Cm360;
            games = Games.Settings(cm, a.P.Dpi);
            mine = games.Find(delegate(SensSetting s) { return s.Game == a.P.Game; });
            allOld = res.Steps.Count > 0;
            picked = 0;
            for (int i = 0; i < res.Steps.Count; i++)
            {
                if (res.Steps[i].Parts != null) allOld = false;
                if (Math.Abs(Math.Log(res.Steps[i].Cm360 / cm)) < Math.Abs(Math.Log(res.Steps[picked].Cm360 / cm))) picked = i;
            }
        }

        static string Cm(double v) { return Num.F(v, 1) + " cm"; }
        static string Value(SensSetting s) { return Num.F(s.Sens, Games.Get(s.Game).Decimals); }

        public override void Draw(App a, Ui u)
        {
            if (view == View.Details) { Details(a, u); return; }
            if (view == View.Exact) { Exact(a, u); return; }
            float x = u.X0;
            if (u.Header("Sensitivity finder", null)) { a.Home(); return; }
            if (a.P.SensPoints.Count == 0) { Intro(a, u, x); return; }

            const float lw = 650;
            bool advice = res.HasResult && !res.Flat;
            string head = !res.HasResult ? "Not finished yet" : res.Flat ? "Keep what you have" : Num.F(res.BestCm360, 1) + " cm/360";
            u.Text(head, x, 88, Theme.Hero, Theme.Text, true);
            string sure = !res.HasResult ? Num.Count(Rounds(), "round counts so far", "rounds count so far") : res.Flat ? "no clear winner"
                : (res.Confidence >= 0.65 ? "quite sure" : res.Confidence >= 0.35 ? "fairly sure" : "a first hint, not sure yet") + " (" + Num.F(res.Confidence * 100, 0) + "%)";
            float hx = x + u.TextW(head, Theme.Hero, true) + 20;
            if (advice)
            {
                u.Text("best range " + Num.F(res.LowCm360, 0) + " to " + Num.F(res.HighCm360, 0), hx, 94, Theme.Body, Theme.Text);
                u.Text(sure, hx, 114, Theme.Small, Theme.Muted);
            }
            else u.Text(sure, hx, 106, Theme.Body, Theme.Muted);

            float y = advice ? 142 : 152;
            if (advice)
            {
                u.Divider(x, y, lw);
                u.TextMid("In " + Games.Get(a.P.Game).Name, x, y + 26, Theme.Body, Theme.Muted);
                string v = (mine.Multiplier > 0 ? "slider " : "") + Value(mine);
                u.TextMid(v, x + 190, y + 26, Theme.Title, Theme.Accent, true);
                float vx = x + 190 + u.TextW(v, Theme.Title, true) + 16;
                if (!mine.Close) u.TextMid("alone gives " + Cm(mine.Cm360), vx, y + 27, Theme.Small, Theme.Warn);
                u.TextMid("now " + Num.Short(a.P.Sens, 5) + ", " + Cm(a.Cm360), x + lw, y + 26, Theme.Small, Theme.Muted, false, 1);
                y += 52;
                u.Divider(x, y, lw);
                y += 14;
            }
            string text = string.IsNullOrEmpty(res.SplitNote) ? res.Explanation : res.Explanation.Replace(res.SplitNote, "");
            y += u.Para(text, x, y, lw, Theme.Body, Theme.Muted) + 14;
            if (res.Split)
            {
                float h = u.ParaH(res.SplitNote.Trim(), lw - 32, Theme.Body) + 20;
                u.Round(x, y, lw, h, Theme.RoundControl, Theme.Panel);
                u.Para(res.SplitNote.Trim(), x + 16, y + 10, lw - 32, Theme.Body, Theme.Text);
                y += h + 16;
            }
            if (allOld && res.HasResult)
                y += u.Para("Your rounds were played before every part of your aim was measured. Play the test again to get the full reasons.", x, y, lw, Theme.Body, Theme.Muted) + 14;
            if (!res.HasResult && !allOld)
                y += u.Para("Finished rounds are kept. A full test is ten rounds, about five minutes.", x, y, lw, Theme.Body, Theme.Muted) + 14;
            y = Points(u, "Why", res.Reasons, x, y, lw, Theme.Accent);
            Points(u, "What speaks against it", res.Against, x, y, lw, Theme.Warn);

            Buttons(a, u, x, advice);
            GameList(a, u, x + 720, 400);
        }

        int Rounds() { int n = 0; foreach (SensStep s in res.Steps) n += s.Rounds; return n; }

        void Intro(App a, Ui u, float x)
        {
            u.Text("Which sensitivity do you aim best with?", x, 130, Theme.Hero, Theme.Text, true);
            u.Para("You play ten short rounds, each with a slightly different sensitivity, slower and faster than yours. You are not told which one is which, so habit and expectation stay out of it.", x, 188, 640, Theme.Lead, Theme.Muted);
            u.Para("Not only hits count: speed, flying past, corrections, shaking and following are measured too, weighed for your game. Every value comes twice, so getting warm or tired cancels out.", x, 276, 640, Theme.Lead, Theme.Muted);
            if (u.Button("Start the test", x, 378, 200, Theme.Big, Kind.Primary) || u.In.Enter) { Flows.Sens(a, false); return; }
            u.TextMid("About 5 minutes. Warm up first for the best result.", x + 220, 402, Theme.Small, Theme.Faint);
        }

        static float Points(Ui u, string title, List<string> l, float x, float y, float w, uint dot)
        {
            if (l.Count == 0) return y;
            u.Text(title, x, y, Theme.Body, Theme.Text, true);
            y += 26;
            foreach (string s in l)
            {
                u.Circle(x + 4, y + 11, 3, dot);
                y += u.Para(s, x + 18, y, w - 18, Theme.Body, Theme.Muted) + 5;
            }
            return y + 12;
        }

        void Buttons(App a, Ui u, float x, bool advice)
        {
            float by = u.H - 74, w;
            bool change = advice && (mine.Multiplier > 0 && !mine.Close ? Math.Abs(res.BestCm360 / a.Cm360 - 1) > 0.01
                : Math.Abs(mine.Sens - a.P.Sens) > Math.Pow(10, -Games.Get(a.P.Game).Decimals) * 0.5);
            Kind use = res.Fine ? Kind.Normal : Kind.Primary;       // nothing to push when it says there is no need
            if (change && mine.Multiplier > 0 && !mine.Close)
            {
                if (u.ButtonAuto("Set it up", x, by, Theme.Big, use, out w)) { view = View.Exact; return; }
                x += w + 12;
            }
            else if (change)
            {
                if (u.ButtonAuto("Use " + Value(mine), x, by, Theme.Big, use, out w)) { Use(a, mine.Sens, "Set to " + Value(mine) + " here. Now change it in " + Games.Get(a.P.Game).Name + " too."); return; }
                x += w + 12;
            }
            if (!res.HasResult)
            {
                if (u.ButtonAuto("Play the test", x, by, Theme.Big, Kind.Primary, out w)) { Flows.Sens(a, false); return; }
                x += w + 12;
            }
            if (res.Steps.Count > 0)
            {
                if (u.ButtonAuto("Details", x, by, Theme.Big, Kind.Normal, out w)) { view = View.Details; return; }
                x += w + 12;
            }
            if (!res.HasResult) return;
            if (u.ButtonAuto("Refine, 2 minutes", x, by, Theme.Big, change ? Kind.Quiet : Kind.Normal, out w)) { Flows.Sens(a, true); return; }
            x += w + 12;
            if (u.ButtonAuto("Full test again", x, by, Theme.Big, Kind.Quiet, out w)) Flows.Sens(a, false);
        }

        void Use(App a, double sens, string say)
        {
            a.P.Sens = sens;
            a.SaveProfile();
            a.Tell(say);
            Enter(a);
        }

        /// <summary>The same feel in every game. A value that does not reach it says what it really gives.</summary>
        void GameList(App a, Ui u, float x, float w)
        {
            float y = 92;
            u.Text(res.HasResult && !res.Flat ? "The same in every game" : "Your sensitivity in every game", x, y, Theme.Lead, Theme.Text, true);
            u.Text(Num.F(cm, 1) + " cm/360 at " + Num.F(a.P.Dpi, 0) + " DPI", x, y + 28, Theme.Small, Theme.Faint);
            y += 62;
            foreach (SensSetting s in games)
            {
                float h = s.Close ? 46 : 64;
                bool own = s.Game == a.P.Game;
                u.Divider(x, y, w);
                u.TextMid(Games.Get(s.Game).Name, x, y + 23, Theme.Body, own ? Theme.Text : Theme.Muted, own);
                u.TextMid((s.Multiplier > 0 ? "slider " : "") + Value(s), x + w, y + 23, Theme.Lead, Theme.Text, own, 1);
                if (!s.Close)
                {
                    u.TextMid((s.Multiplier > 0 ? "alone gives " : "closest value, gives ") + Cm(s.Cm360), x + w, y + 46, Theme.Small, Theme.Warn, false, 1);
                    if (s.Multiplier > 0 && u.Link("How to get " + Cm(cm), x, y + 37, Theme.Small, Theme.Accent)) { view = View.Exact; return; }
                }
                y += h;
            }
            u.Divider(x, y, w);
        }

        // ---- a slider that is too coarse ----

        void Exact(App a, Ui u)
        {
            SensSetting s = games.Find(delegate(SensSetting g) { return g.Multiplier > 0; });
            GameInfo info = Games.Get(s.Game);
            float x = u.X0;
            if (u.Header(info.Name, null) || u.In.Escape) { view = View.Result; return; }
            u.Text("Exactly " + Cm(cm) + " in " + info.Name, x, 100, Theme.Title, Theme.Text, true);
            u.Para("The slider in the game only takes whole numbers. " + Value(s) + " is the closest and gives " + Cm(s.Cm360)
                + ". One more number, kept in a file of the game, closes the gap.", x, 140, 700, Theme.Body, Theme.Muted);
            string line = s.MultiplierName + "=" + s.Multiplier.ToString("0.######", Num.Inv);
            string[] steps =
            {
                "Close the game.",
                "Open Documents, My Games, Rainbow Six - Siege, then the folder with the long name. If there are several, take the one changed last.",
                "Open " + s.MultiplierFile + " with Notepad and find the line that starts with " + s.MultiplierName + ". Write down the old number, in case you want it back.",
                "Replace that line with this one and save:",
                "Start the game and set both mouse sensitivity sliders, horizontal and vertical, to " + Value(s) + "."
            };
            float y = 208;
            for (int i = 0; i < steps.Length; i++)
            {
                u.Circle(x + 13, y + 11, 13, Theme.Raised);
                u.TextMid((i + 1).ToString(Num.Inv), x + 13, y + 11, Theme.Small, Theme.Text, true, 0.5f);
                y += u.Para(steps[i], x + 42, y, 660, Theme.Body, Theme.Text) + 16;
                if (i != 3) continue;
                float bw = u.TextW(line, Theme.Lead, true) + 40;
                u.Round(x + 42, y - 4, bw, Theme.Mid, Theme.RoundControl, Theme.Panel);
                u.TextMid(line, x + 62, y + 16, Theme.Lead, Theme.Accent, true);
                if (u.Button("Copy", x + 42 + bw + 12, y - 4, 80, Theme.Mid, Kind.Normal))
                    a.Tell(a.Headless || a.Win.SetClipboardText(line) ? "Copied." : "It could not be copied. Please type it in.");
                y += 56;
            }
            u.TextMid("Both together give " + Num.F(s.MultiplierCm360, 1) + " cm/360.", x + 42, y + 6, Theme.Small, Theme.Muted);
            float by = u.H - 74, w;
            if (s.Game == a.P.Game)
            {
                // Here one number stands for slider and file together.
                if (u.ButtonAuto("Done, use it here too", x, by, Theme.Big, Kind.Primary, out w))
                {
                    Use(a, Math.Round(s.Sens * s.Multiplier / Games.R6Multiplier, 5), "The trainer now uses " + Cm(cm) + " as well.");
                    return;
                }
                x += w + 12;
                if (u.ButtonAuto("Only the slider, " + Cm(s.Cm360), x, by, Theme.Big, Kind.Normal, out w)) { Use(a, s.Sens, "Set to " + Value(s) + " here. In the game's file the number has to be " + Num.Short(Games.R6Multiplier, 2) + "."); return; }
                x += w + 12;
            }
            if (u.ButtonAuto("Back", x, by, Theme.Big, Kind.Quiet, out w)) view = View.Result;
        }

        // ---- the measurements ----

        void Details(App a, Ui u)
        {
            float x = u.X0;
            if (u.Header("What was measured", null) || u.In.Escape) { view = View.Result; return; }
            Curve(a, u, x, 96, 620, 440);
            const float w = 420;
            float px = x + 700, y = 96;
            SensStep s = res.Steps[picked];
            u.Text("At " + Cm(s.Cm360), px, y, Theme.Lead, Theme.Text, true);
            u.Text("score " + Num.F(s.Score, 0) + ", " + Num.Count(s.Rounds, "round", "rounds"), px + w, y + 3, Theme.Small, Theme.Muted, false, 1);
            y += 34;
            if (s.Parts == null)
            {
                u.Para("These rounds only hold a total score. They were played before every part of your aim was measured. Play the test again to see the parts here.", px, y, w, Theme.Body, Theme.Muted);
                return;
            }
            float[] v = SensScore.List(s.Parts);
            double[] weight = SensScore.Weights(a.P.Game);
            double flick = 0, all = 0;
            for (int i = 0; i < weight.Length; i++) { all += weight[i]; if (i < FlickParts.Length) flick += weight[i]; }
            u.Text("100 is best in every row.", px, y, Theme.Small, Theme.Faint);
            y += 30;
            y = Part(u, "Flicks", 100 * flick / all, FlickParts, v, 0, px, y, w);
            Part(u, "Following", 100 - 100 * flick / all, TrackParts, v, FlickParts.Length, px, y + 14, w);
            u.Para("The shares are for " + Games.Get(a.P.Game).Name + ". Steady pace and following turns are shown but do not count: over one short round they are mostly chance.",
                x, 566, 620, Theme.Small, Theme.Faint);
        }

        static float Part(Ui u, string title, double share, string[] names, float[] v, int from, float x, float y, float w)
        {
            u.Text(title, x, y, Theme.Body, Theme.Text, true);
            u.Text(Num.F(share, 0) + "% of the score", x + w, y + 2, Theme.Small, Theme.Muted, false, 1);
            double[] values = new double[names.Length];
            string[] shown = new string[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                values[i] = v[from + i] >= 0 ? v[from + i] : double.NaN;
                shown[i] = v[from + i] >= 0 ? Num.F(v[from + i], 0) : "\u2013";
            }
            u.Bars(names, values, shown, 100, Theme.Accent, x, y + 26, w, 28, 150);
            return y + 26 + 28 * names.Length;
        }

        void Curve(App a, Ui u, float x, float y, float w, float h)
        {
            List<SensStep> steps = res.Steps;
            u.Text("Score at each sensitivity", x, y, Theme.Body, Theme.Text, true);
            float left = x + 40, right = x + w - 10, top = y + 48, bottom = y + h - 42;
            double lo = Math.Log(steps[0].Cm360) - 0.06, hi = Math.Log(steps[steps.Count - 1].Cm360) + 0.06, min = 100, max = 0;
            foreach (SensStep s in steps) { min = Math.Min(min, s.Score); max = Math.Max(max, s.Score); }
            // Never zoom in so far that noise looks like a mountain.
            double mid = (min + max) / 2, half = Math.Max(8, (max - min) * 0.65);
            min = Math.Max(0, mid - half); max = Math.Min(100, mid + half);
            for (int i = 0; i <= 2; i++)
            {
                double g = min + (max - min) * i / 2;
                float gy = bottom - (bottom - top) * i / 2;
                u.Rect(left, gy, right - left, 1, Theme.Line);
                u.TextMid(Num.F(g, 0), left - 8, gy, Theme.Tiny, Theme.Faint, false, 1);
            }
            Func<double, float> px = delegate(double v) { return left + (float)((Math.Max(lo, Math.Min(hi, Math.Log(v))) - lo) / (hi - lo)) * (right - left); };
            if (res.HasResult && !res.Flat)
            {
                float a0 = px(res.LowCm360), a1 = px(res.HighCm360);
                u.Rect(a0, top, Math.Max(2, a1 - a0), bottom - top, Theme.Alpha(Theme.Accent, 0.16f));
                u.Text("recommended", Math.Max(left + 36, Math.Min(right - 36, (a0 + a1) / 2)), top - 20, Theme.Tiny, Theme.Accent, false, 0.5f);
            }
            float[] p = new float[steps.Count * 2];
            for (int i = 0; i < steps.Count; i++)
            {
                p[i * 2] = px(steps[i].Cm360);
                p[i * 2 + 1] = bottom - (float)((steps[i].Score - min) / (max - min)) * (bottom - top);
            }
            float now = px(a.Cm360);
            u.Marker(FlickClass.Undershoot, now, top - 2, 5, Theme.Text);
            u.Rect(now - 0.5f, top, 1, bottom - top, Theme.Alpha(Theme.Text, 0.7f));
            if (steps.Count > 1) u.Lines(p, steps.Count, 2, Theme.Text);
            float lastLabel = -100;
            for (int i = 0; i < steps.Count; i++)
            {
                u.Circle(p[i * 2], p[i * 2 + 1], 7, Theme.Bg);
                u.Circle(p[i * 2], p[i * 2 + 1], i == picked ? 6 : 5, i == picked ? Theme.Accent : Theme.Text);
                if (p[i * 2] - lastLabel > 34) { u.Text(Num.F(steps[i].Cm360, 0), p[i * 2], bottom + 6, Theme.Tiny, Theme.Faint, false, 0.5f); lastLabel = p[i * 2]; }
                if (u.Clicked(p[i * 2] - 22, top, 44, bottom - top + 24)) picked = i;
                if (u.Over(p[i * 2] - 14, top, 28, bottom - top))
                    u.Tooltip(new string[] { Num.F(steps[i].Cm360, 1) + " cm/360", "Score " + Num.F(steps[i].Score, 0) }, p[i * 2], p[i * 2 + 1] - 30);
            }
            u.Text("cm of mouse travel for a full turn. Left is faster, right is slower. Click a point to see its parts.", left, bottom + 24, Theme.Tiny, Theme.Faint);
            u.Marker(FlickClass.Undershoot, right - 58, y + 9, 4.5f, Theme.Text);
            u.Text("you now", right, y + 1, Theme.Tiny, Theme.Muted, false, 1);
        }
    }
}
