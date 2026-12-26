// The rank in every skill, and what is missing for the next one.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed class RanksScreen : Screen
    {
        List<SkillRank> ranks;

        public override void Enter(App a) { ranks = Ranks.Of(a.P); }

        public static string Way(SkillRank r)
        {
            if (!r.Known) { int n = Ranks.Need - r.Runs; return n + (n == 1 ? " more ranked run" : r.Runs == 0 ? " ranked runs" : " more ranked runs") + " for a rank"; }
            if (r.Tier == Tier.Diamond) return "The highest rank";
            if (r.NextDrill == null) return "";
            ScenarioInfo i = Scenarios.Get(r.NextDrill);
            string score = i.ScoreRule == ScoreRule.Count ? RoundView.Score(i, r.NextScore, 0) : Num.Score(r.NextScore);
            return (r.Tier + 1) + ": " + (r.Once ? "one run" : "three runs") + " of " + score + " in " + i.Name;
        }

        /// <summary>What the row's Play button opens.</summary>
        static string Drill(App a, SkillRank r)
        {
            if (r.NextDrill != null) return r.NextDrill;
            foreach (ScenarioInfo i in Scenarios.All) if (i.Skill == r.Skill && Ranks.Counts(i.Id)) return i.Id;
            return null;
        }

        public override void Draw(App a, Ui u)
        {
            if (u.Header("Ranks", null)) { a.MenuBack(); return; }
            float x = u.X0, right = x + Ui.ContentW, y = 92;
            u.Text("The best " + Ranks.Need + " of your last " + Ranks.Look + " ranked runs in a skill count, so trying something hard never costs a rank.", x, y, Theme.Body, Theme.Muted);
            y += 40;
            const float row = 60, bar = x0Bar, barW = 300;
            string play = null;
            foreach (SkillRank r in ranks)
            {
                float cy = y + row / 2;
                u.TextMid(App.SkillName(r.Skill), x, cy, Theme.Body, Theme.Text);
                u.TextMid(r.Known ? r.Tier.ToString() : "\u2013", x + 150, cy, Theme.Lead, r.Known ? Theme.Text : Theme.Faint, true);
                // Five fields, one for each rank; the filled part is how far it is
                const float gap = 4, field = (barW - 4 * gap) / 5;
                for (int i = 0; i < 5; i++)
                {
                    float fx = x + bar + i * (field + gap), part = (float)Math.Max(0, Math.Min(1, (r.Points - i * Ranks.Width) / Ranks.Width));
                    u.Rect(fx, cy - 4, field, 8, Theme.Raised);
                    if (r.Known && part > 0) u.Rect(fx, cy - 4, field * part, 8, Theme.Accent);
                }
                bool top = r.Known && r.Tier == Tier.Diamond;
                u.TextMid(u.Fit(Way(r), 420, Theme.Body), x + bar + barW + 36, cy, Theme.Body, Theme.Muted);
                if (!top && u.Link("Play", right, cy - 9, Theme.Body, Theme.Accent, 1)) play = Drill(a, r);
                y += row;
                u.Divider(x, y, Ui.ContentW);
            }
            u.Para("The scale comes from four simulated players, from beginner to very good, not from real ones. It is ours and says nothing about your rank in a game. "
                + "The scores named here are without misses. The Memory drill does not count, too much of it is luck.", x, y + 18, Ui.ContentW, Theme.Small, Theme.Faint);
            if (play != null) Flows.Drill(a, play, null, delegate { a.Go(this); });
        }

        const float x0Bar = 270;
    }
}
