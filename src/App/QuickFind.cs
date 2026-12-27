using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    // One search for menu pages, settings by topic and playable drills.
    internal sealed class QuickFind
    {
        sealed class Entry
        {
            public int Page, Rank, Order;
            public string Title, Extra, Group;
            public ScenarioInfo Drill;
            public OwnDrill Custom;
        }

        static readonly string[] terms = { "", "start overview coach warmup", "library modes cards filter", "plan routine programme lesson",
            "today challenge streak", "statistics analytics history replay review results records", "rank skill tier",
            "scores friends share online server", "sensitivity finder calibration", "reticle sight dot length gap width color colour outline thickness opacity code preset scope",
            "general settings profile dpi sensitivity game volume scope frame cap limit vsync display mode borderless fullscreen windowed monitor f11 alt+enter name data online", "sound audio effects volume master headshot hits miss throw pop ringing footsteps darker flash smoke animation",
            "movement keyboard bind keys strafe walking shift hud speed meter", "replay speed loop markers graph aim error",
            "interface ui theme appearance layout palette sidebar accent contrast motion menu fps startup default page",
            "practice settings hud timer time score clock countdown hit marker hints marks fps grid room arena race",
            "target colour color size outline shape cube", "favorites favourites saved starred", "custom create own drills editor",
            "tracers spray rifle bullets impact marks visibility shot map trail glow brightness pulse" };

        readonly List<Entry> all = new List<Entry>(), shown = new List<Entry>();
        string query = "";
        int focus, first;
        bool dragging;
        float grip;
        const int Visible = 7;

        internal QuickFind(App a)
        {
            HashSet<string> ids = new HashSet<string>();
            int recent = 0;
            for (int i = a.P.History.Count - 1; i >= 0 && recent < 3; i--)
            {
                string id = a.P.History[i].ScenarioId;
                if (id == null || OwnDrills.Is(id) || !ids.Add(id)) continue;
                ScenarioInfo d = Scenarios.Get(id);
                if (d == null) continue;
                Add(d, "Recent"); recent++;
            }
            foreach (string id in a.Settings.Bookmarks)
            {
                if (!ids.Add(id)) continue;
                ScenarioInfo d = Scenarios.Get(id);
                if (d != null) Add(d, "Saved");
            }
            int[] order = { 2, 9, 5, 7, 10, 4, 3, 6, 8, 11, 12, 13, 14, 15, 19, 16, 17, 18, 1 };
            foreach (int i in order) all.Add(new Entry { Order = all.Count, Page = i, Title = App.destinations[i], Extra = terms[i], Group = (i >= 9 && i <= 16) || i == 19 ? "Settings" : "Page" });
            foreach (ScenarioInfo d in Scenarios.All) if (ids.Add(d.Id)) Add(d, d.Group);
            foreach (OwnDrill custom in a.P.OwnDrills)
            {
                ScenarioInfo d = Scenarios.Get(custom.Id);
                if (d != null && ids.Add(d.Id)) all.Add(new Entry { Order = all.Count, Drill = d, Custom = custom,
                    Title = custom.Name, Extra = "custom own drill " + d.Blurb, Group = "Own drill" });
            }
            Match();
        }

        void Add(ScenarioInfo d, string group)
        {
            all.Add(new Entry { Order = all.Count, Drill = d, Title = d.Name, Group = group, Extra = d.Group + " " + d.Id.Replace('_', ' ') + " " + d.Blurb });
        }

        void Match()
        {
            first = focus = 0; dragging = false;
            shown.Clear();
            string term = query.Trim();
            string[] words = term.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (Entry e in all)
            {
                if (words.Length == 0) { shown.Add(e); continue; }
                int rank = 0;
                foreach (string word in words)
                {
                    if (e.Title.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (e.Extra.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0) { rank = -1; break; }
                    rank += e.Drill == null ? 3 : 4;
                }
                if (rank < 0) continue;
                e.Rank = e.Title.Equals(term, StringComparison.OrdinalIgnoreCase) ? -3 :
                    e.Title.StartsWith(term, StringComparison.OrdinalIgnoreCase) ? -1 : rank;
                shown.Add(e);
            }
            if (words.Length > 0) shown.Sort(delegate(Entry a, Entry b) { return a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Order.CompareTo(b.Order); });
        }

        internal bool Draw(App a, Ui u)
        {
            float x = u.W / 2 - 321, y = u.H / 2 - 261;
            if (u.In.Escape || (u.In.Pressed && !u.Over(x, y, 642, 522))) return false;
            if (u.In.Destination > 0) { a.Visit(u.In.Destination); return false; }
            u.Rect(0, 0, u.W, u.H, 0xBC05080A);
            u.Border(x, y, 642, 522, 16, Theme.Line, Theme.Bg);
            u.Focus("jump");
            NavIcon.Draw(u, 0, x + 36, y + 42, Theme.Accent);
            if (u.Field("jump", ref query, x + 62, y + 20, 485, 44, 60, "Find a drill, page or setting", false)) Match();
            if (u.Button("Esc", x + 558, y + 23, 62, 38, Kind.Normal)) return false;
            bool empty = query.Trim().Length == 0;
            u.TextMid(empty ? "Quick access" : "Matches", x + 24, y + 88, Theme.Small, Theme.Muted, true);
            u.TextMid(shown.Count.ToString(Num.Inv), x + 618, y + 88, Theme.Small, Theme.Muted, false, 1);
            if (shown.Count == 0)
            {
                u.TextMid("No matches", x + 321, y + 252, Theme.Title, Theme.Text, true, 0.5f);
                u.TextMid("Try a drill name or a setting like crosshair or volume.", x + 321, y + 290, Theme.Body, Theme.Muted, false, 0.5f);
            }
            if (u.In.DownArrow) focus++;
            if (u.In.Up) focus--;
            focus = Math.Max(0, Math.Min(shown.Count - 1, focus));
            if (focus < first) first = focus;
            if (focus >= first + Visible) first = focus - Visible + 1;
            if (u.In.Wheel != 0)
            {
                first = Math.Max(0, Math.Min(shown.Count - Visible, first - (int)Math.Round(u.In.Wheel * 3)));
                focus = Math.Max(first, Math.Min(focus, first + Visible - 1));
            }
            if (shown.Count > Visible)
            {
                float height = Math.Max(30, 354f * Visible / shown.Count), track = 354 - height;
                int last = shown.Count - Visible;
                bool over = u.Over(x + 621, y + 107, 17, 354);
                float local = u.In.MouseY - y - 107;
                if (over && u.In.Pressed)
                {
                    float onThumb = local - track * first / last;
                    grip = onThumb >= 0 && onThumb <= height ? onThumb : height / 2;
                    dragging = true;
                }
                if (dragging && (u.In.Down || u.In.Pressed))
                {
                    first = Math.Max(0, Math.Min(last, (int)Math.Round((local - grip) * last / track)));
                    focus = Math.Max(first, Math.Min(focus, first + Visible - 1));
                }
                else dragging = false;
                u.Round(x + 626, y + 107 + track * first / last, 5, height, 2, dragging || over ? Theme.Accent : Theme.Muted);
            }
            bool open = u.In.Enter;
            for (int i = first; i < Math.Min(shown.Count, first + Visible); i++)
            {
                Entry e = shown[i]; float top = y + 107 + 51 * (i - first);
                bool over = u.Over(x + 16, top, 605, 48);
                if (over && u.In.Pressed) { focus = i; open = true; }
                bool on = focus == i;
                uint fill = on ? Theme.Mix(Theme.Panel, Theme.Accent, 0.14f) : over ? Theme.Hover : Theme.Panel;
                uint col = e.Drill != null ? DrillArt.Colour(e.Drill.Group) : on ? Theme.Accent : Theme.Muted;
                u.Round(x + 16, top, 605, 48, 7, fill);
                if (on) u.Round(x + 16, top + 8, 3, 32, 1.5f, Theme.Accent);
                if (e.Drill == null) NavIcon.Draw(u, e.Page, x + 49, top + 24, col);
                else DrillArt.Draw(u, e.Drill, x + 49, top + 24, 0.42f, col, fill);
                u.TextMid(u.Fit(e.Title, 278, Theme.Body, true), x + 83, top + 24, Theme.Body, Theme.Text, true);
                u.TextMid(e.Group, x + 374, top + 24, Theme.Small, col);
                string key = on ? "Enter" : e.Drill == null ? App.Shortcut(e.Page) : "";
                u.TextMid(key, x + 603, top + 24, Theme.Small, on ? Theme.Accent : Theme.Faint, false, 1);
            }
            u.Divider(x + 22, y + 475, 598);
            u.TextMid("↑  ↓   Select         Enter   Open         Esc   Close", x + 24, y + 497, Theme.Small, Theme.Muted);
            if (!open || shown.Count == 0) return true;
            Entry item = shown[focus];
            if (item.Drill == null) a.Visit(item.Page);
            else
            {
                Screen before = a.Current;
                if (item.Custom != null) Flows.Own(a, item.Custom, delegate { a.Go(before); });
                else Flows.Drill(a, item.Drill.Id, null, delegate { a.Go(before); });
            }
            return false;
        }
    }
}
