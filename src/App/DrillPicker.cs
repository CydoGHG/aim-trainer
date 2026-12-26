using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    // Progress and Leaderboard share a drill switcher. Selection changes the page, never launches a run.
    public sealed class DrillPicker
    {
        public string Id;
        public bool Open;
        readonly List<ScenarioInfo> choices = new List<ScenarioInfo>();
        readonly HashSet<string> played = new HashSet<string>();
        static readonly string[] filters = { "All drills", "Played", "Bookmarks" };
        string query = "";
        int filter, selected;
        bool active, behindFind;
        float offset;

        public DrillPicker(string id) { Id = id; }

        public void Begin(Ui u)
        {
            behindFind = u.Blocked;
            if (behindFind) return;
            if (u.In.Search)
            {
                Open = true;
                u.Focus("switchDrill"); u.In.SelectAll = true;
            }
            u.Blocked = Open;
        }

        public float Button(Ui u, float x, float y)
        {
            ScenarioInfo info = Scenarios.Get(Id);
            float w = u.TextW(info.Name, Theme.Body, true) + 77;
            bool over = u.Over(x, y, w, Theme.Low);
            u.Round(x, y, w, Theme.Low, Theme.RoundControl, over ? Theme.Hover : Theme.Raised);
            DrillArt.Draw(u, info, x + 24, y + 16, 0.39f, DrillArt.Colour(info.Group), over ? Theme.Hover : Theme.Raised);
            u.TextMid(info.Name, x + 49, y + 16, Theme.Body, Theme.Text, true);
            float ax = x + w - 16;
            u.Line(ax - 4, y + 14, ax, y + 18, 1.8f, Theme.Muted);
            u.Line(ax, y + 18, ax + 4, y + 14, 1.8f, Theme.Muted);
            if (over && u.In.Pressed) { Open = true; u.In.Pressed = false; }
            return w;
        }

        void Close(Ui u)
        {
            active = Open = u.In.Pressed = false;
            u.Focus(null);
        }

        public bool List(App a, Ui u)
        {
            if (!Open || behindFind) return false;
            u.Blocked = false;
            const int columns = 4;
            const float stride = 40, row = 36, width = 266, area = 516;
            float x = u.X0, y = u.H / 2 - 329, left = x + 23, top = y + 86;
            const float height = 658;
            bool first = !active;
            if (first)
            {
                active = true;
                played.Clear();
                foreach (RunSummary h in a.P.History) played.Add(h.ScenarioId);
                query = ""; selected = filter = 0; offset = 0;
            }
            u.Rect(0, 0, u.W, u.H, Theme.Shade);
            u.Border(x, y, Ui.ContentW, height, 15, Theme.Line, Theme.Bg);
            u.Focus("switchDrill");
            NavIcon.Draw(u, 0, left + 14, y + 44, Theme.Accent);
            if (u.Field("switchDrill", ref query, left + 39, y + 23, 488, 42, 48, "Search by drill or category", false))
            { selected = 0; offset = 0; }
            int next = u.Tabs(filters, filter, left + 563, y + 23, 396, 42);
            if (next != filter) { filter = next; selected = 0; offset = 0; }
            if (u.Button("Esc", left + 984, y + 23, 90, 42, Kind.Normal) || u.In.Escape || (u.In.Pressed && !u.Over(x, y, Ui.ContentW, height)))
            { Close(u); return false; }
            choices.Clear();
            string term = query.Trim();
            foreach (ScenarioInfo d in Scenarios.All)
            {
                if (d.IsWarmup || (filter == 1 && !played.Contains(d.Id))) continue;
                if (!LibraryScreen.Matches(d, filter == 2 ? "Bookmarks" : null, term, a.Settings.Bookmarks)) continue;
                if (first && d.Id == Id && term.Length == 0) selected = choices.Count;
                choices.Add(d);
            }
            bool arrows = u.In.Left || u.In.Right || u.In.Up || u.In.DownArrow;
            selected += u.In.Left ? -1 : u.In.Right ? 1 : u.In.Up ? -columns : u.In.DownArrow ? columns : 0;
            selected = Math.Max(0, Math.Min(choices.Count - 1, selected));
            if (first || arrows)
            {
                float start = selected / columns * stride;
                offset = Math.Max(start + row - area, Math.Min(offset, start));
            }
            string pick = u.In.Enter && choices.Count > 0 ? choices[selected].Id : null;
            int rows = (choices.Count + columns - 1) / columns;
            u.BeginScroll(ref offset, left, top, 1074, area, rows * stride - 4);
            for (int i = 0; i < choices.Count; i++)
            {
                ScenarioInfo d = choices[i];
                float xx = left + (i % columns) * width, yy = top + (i / columns) * stride - offset;
                if (yy + row < top || yy >= top + area) continue;
                bool over = u.Over(xx, yy, width - 6, row), current = d.Id == Id;
                uint fill = i == selected ? Theme.Mix(Theme.Panel, Theme.Accent, 0.14f) : over ? Theme.Hover : Theme.Panel;
                u.Round(xx, yy, width - 6, row, 6, fill);
                if (i == selected) u.Outline(xx, yy, width - 6, row, 6, 1, Theme.Accent);
                DrillArt.Draw(u, d, xx + 24, yy + row / 2, 0.43f, DrillArt.Colour(d.Group), fill);
                u.TextMid(u.Fit(d.Name, 181, Theme.Body, current), xx + 50, yy + row / 2, Theme.Body, current ? Theme.Accent : Theme.Text, current);
                if (current) TrainingScreen.Check(u, xx + width - 27, yy + row / 2, Theme.Accent);
                if (over && u.In.Pressed) pick = d.Id;
            }
            u.EndScroll();
            if (choices.Count == 0)
            {
                u.TextMid(filter == 2 && term.Length == 0 ? "No bookmarked drills here yet" : "No matching drills", u.W / 2, y + 306, Theme.Title, Theme.Text, true, 0.5f);
                if (u.Button("Show all drills", u.W / 2 - 84, y + 345, 168, Theme.Mid, Kind.Normal)) { filter = 0; query = ""; offset = 0; }
            }
            u.Divider(left, y + 619, 1074);
            u.TextMid(choices.Count + (choices.Count == 1 ? " drill" : " drills"), left, y + 637, Theme.Small, Theme.Muted);
            u.TextMid(a.Settings.HideShortcuts ? "Choose a drill to see its scores." : "Type to filter        Arrow keys   Select        Enter   Choose        Esc   Cancel",
                left + 1074, y + 637, Theme.Small, Theme.Muted, false, 1);
            if (pick == null) return false;
            Close(u);
            Id = pick;
            return true;
        }
    }
}
