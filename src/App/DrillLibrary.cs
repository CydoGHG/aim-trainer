// The same library, filters and bookmarks in three densities. Icons are drawn at display resolution.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed partial class LibraryScreen
    {
        const string Saved = "Bookmarks";
        static readonly string[] lengths = { "30 s", "60 s", "2 min" };
        static readonly string[] formats = { "4 across", "5 across", "Details" };
        readonly List<ScenarioInfo> matches = new List<ScenarioInfo>();
        readonly Dictionary<string, RunSummary> best = new Dictionary<string, RunSummary>();
        string query = "";
        float offset;
        int selected = -1;

        public override void Enter(App a)
        {
            best.Clear();
            if (a.P == null) return;
            foreach (RunSummary row in a.P.History)
            {
                RunSummary former;
                if (row.Ranked && !string.IsNullOrEmpty(row.ScenarioId) && (!best.TryGetValue(row.ScenarioId, out former) || row.Score > former.Score))
                    best[row.ScenarioId] = row;
            }
        }

        public override void Draw(App a, Ui u)
        {
            if (u.In.Escape && (u.HasFocus || query.Length > 0)) { query = ""; offset = 0; selected = -1; u.Focus(null); u.In.Escape = false; }
            if (u.Header("All drills", null)) { a.MenuBack(); return; }
            if (u.In.Search) { u.Focus("searchDrills"); u.In.SelectAll = true; }
            if (u.In.Pressed || u.In.Wheel != 0) selected = -1;
            float x = u.X0, right = x + Ui.ContentW;
            if (u.Button("Own drills", x + 157, 29, 116, 38, Kind.Normal)) { a.Navigate(new OwnDrillsScreen()); return; }
            int li = a.RunSeconds <= 30 ? 0 : a.RunSeconds <= 60 ? 1 : 2;
            li = u.Segments(lengths, li, right - 212, 29, 212, 38);
            a.RunSeconds = li == 0 ? 30 : li == 1 ? 60 : 120;
            a.Adaptive = u.Toggle("adaptive", a.Adaptive, right - 288, 36);
            u.TextMid("Adaptive", right - 303, 48, Theme.Body, Theme.Muted, false, 1);
            u.Divider(x, 84, Ui.ContentW);

            const float side = 213, top = 159;
            float left = x + side + 27, area = right - left;
            if (u.Field("searchDrills", ref query, x, 101, side - (query.Length > 0 ? 38 : 0), 40, 40, "Search drills", false)) { offset = 0; selected = query.Length > 0 ? 0 : -1; }
            if (query.Length > 0 && u.Button("×", x + side - 34, 101, 34, 40, Kind.Normal)) { query = ""; u.Focus("searchDrills"); offset = 0; }
            string term = query.Trim();
            matches.Clear();
            List<string> saved = a.Settings.Bookmarks;
            float row = Math.Min(36, (u.H - top - 48) / (groups.Count + 2));
            for (int i = -2; i < groups.Count; i++)
            {
                string filter = i == -2 ? null : i == -1 ? Saved : groups[i];
                int n = 0;
                foreach (ScenarioInfo s in Scenarios.All) if (Matches(s, filter, term, saved)) n++;
                if (Filter(u, x, top + (i + 2) * row, side, row, filter, n)) { group = filter; offset = 0; }
            }
            foreach (ScenarioInfo s in Scenarios.All) if (Matches(s, group, term, saved)) matches.Add(s);
            u.Rect(left - 14, 102, 1, u.H - 158, Theme.Line);
            string heading = group ?? "All drills";
            u.TextMid(heading, left, 121, Theme.Lead, Theme.Text, true);
            u.TextMid(matches.Count.ToString(Num.Inv), left + u.TextW(heading, Theme.Lead, true) + 12, 121, Theme.Body, Theme.Muted);

            int layout = LayoutPicker(u, right - 354, 101, a.Settings.LibraryLayout);
            if (a.Settings.LibraryLayout != layout) { a.Settings.LibraryLayout = layout; a.SaveSettings(); offset = 0; }
            int cols = layout == 0 ? 4 : layout == 1 ? 5 : 2;
            float gap = layout == 1 ? 10 : 13, height = layout == 0 ? 159 : layout == 1 ? 119 : 117;
            float width = (area - 14 - (cols - 1) * gap) / cols, viewport = u.H - top - 54;
            int rows = (matches.Count + cols - 1) / cols;
            string hint = a.Settings.HideShortcuts ? "Use the bookmark in the corner of a card to save it." :
                "Ctrl+F   Search drills        Arrow keys   Select        Enter   Open        Ctrl+D   Bookmark        Ctrl+K   Find anything";
            if (selected >= matches.Count) selected = matches.Count - 1;
            if (matches.Count > 0 && (u.In.Up || u.In.DownArrow || u.In.Left || u.In.Right || u.In.Bookmark))
            {
                int step = u.In.Up ? -cols : u.In.DownArrow ? cols : u.In.Left ? -1 : u.In.Right ? 1 : 0;
                int firstVisible = (int)Math.Ceiling(offset / (height + gap)) * cols;
                selected = Math.Max(0, Math.Min(matches.Count - 1, selected < 0 ? firstVisible : selected + step));
                float start = selected / cols * (height + gap);
                offset = Math.Max(start + height - viewport, Math.Min(offset, start));
                if (u.In.Bookmark)
                {
                    ScenarioInfo item = matches[selected];
                    bool removed = saved.Remove(item.Id);
                    if (!removed) saved.Add(item.Id);
                    a.SaveSettings();
                    a.Tell((removed ? "Removed from bookmarks    " : "Bookmarked    ") + item.Name);
                }
            }
            if (matches.Count == 0)
            {
                bool empty = group == Saved && query.Length == 0;
                u.Text(empty ? "No bookmarks yet" : "No matching drills", left + area / 2, 308, Theme.Title, Theme.Text, true, 0.5f);
                u.Text(empty ? "Use the bookmark in the corner of any drill to save it here." : "Try another name or choose a different category.",
                    left + area / 2, 354, Theme.Body, Theme.Muted, false, 0.5f);
                if (u.Button("Show all drills", left + area / 2 - 85, 405, 170, Theme.Mid, Kind.Normal))
                    { query = ""; group = null; offset = 0; }
            }
            string launch = null;
            float scroll = u.BeginScroll(ref offset, left, top, area, viewport, rows * (height + gap) - gap);
            for (int i = 0; i < matches.Count; i++)
            {
                float y = top + (i / cols) * (height + gap) - scroll;
                if (y + height < top || y >= top + viewport) continue;
                float px = left + (i % cols) * (width + gap);
                if (Card(a, u, matches[i], px, y, width, height, layout, ref hint)) launch = matches[i].Id;
                if (selected == i) u.Outline(px + 1, y + 1, width - 2, height - 2, 11, 2, Theme.Accent);
            }
            u.EndScroll();
            u.Divider(x, u.H - 44, Ui.ContentW);
            u.TextMid(u.Fit(hint, Ui.ContentW, Theme.Small), x, u.H - 23, Theme.Small, Theme.Muted);
            if (u.In.Enter && matches.Count > 0 && (selected >= 0 || u.HasFocus)) launch = matches[Math.Max(0, selected)].Id;
            if (launch != null) { u.Focus(null); Flows.Drill(a, launch, null, delegate { a.Go(this); }); }
        }

        internal static bool Matches(ScenarioInfo s, string filter, string term, List<string> saved)
        {
            if (filter == Saved ? !saved.Contains(s.Id) : filter != null && s.Group != filter) return false;
            return term.Length == 0 || s.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0
                || s.Group.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 || s.Id.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        bool Filter(Ui u, float x, float y, float w, float h, string filter, int n)
        {
            bool over = u.Over(x, y, w, h), on = filter == group;
            uint tint = DrillArt.Colour(filter), fg = on ? Theme.Text : over ? Theme.Text : Theme.Muted;
            if (on || over) u.Round(x, y + 1, w, h - 2, 7, on ? Theme.Mix(Theme.Panel, tint, 0.12f) : Theme.Panel);
            float mid = y + h / 2;
            if (filter == Saved) Bookmark(u, x + 16, mid, false, tint);
            else if (filter == null)
            {
                for (int i = 0; i < 4; i++) u.Round(x + 10 + i % 2 * 7, mid - 6 + i / 2 * 7, 5, 5, 1.3f, tint);
            }
            else
            {
                u.Circle(x + 16, mid, 3.5f, tint);
                if (on) u.Ring(x + 16, mid, 6, 1.2f, tint);
            }
            u.TextMid(filter ?? "All drills", x + 32, mid, Theme.Small, fg, on);
            u.TextMid(n.ToString(Num.Inv), x + w - 12, mid, Theme.Small, on ? tint : Theme.Faint, false, 1);
            return over && u.In.Pressed;
        }

        static int LayoutPicker(Ui u, float x, float y, int layout)
        {
            u.Round(x, y, 354, 40, 8, Theme.Panel);
            for (int i = 0; i < 3; i++)
            {
                float left = x + i * 118;
                bool over = u.Over(left, y, 118, 40), active = i == layout;
                if (active || over) u.Round(left + 3, y + 3, 112, 34, 6, active ? Theme.Hover : Theme.Raised);
                uint c = active ? Theme.Accent : Theme.Muted;
                int cols = i == 2 ? 2 : 4 + i;
                float unit = 22f / cols;
                for (int k = 0; k < cols * 2; k++) u.Rect(left + 15 + k % cols * unit, y + 14 + (k / cols) * 7, unit - 1.5f, 5, c);
                u.TextMid(formats[i], left + 47, y + 20, Theme.Small, active || over ? Theme.Text : Theme.Muted, active);
                if (over && u.In.Pressed) layout = i;
            }
            return layout;
        }

        static void Bookmark(Ui u, float x, float y, bool filled, uint c)
        {
            if (filled) u.Rect(x - 5, y - 6, 10, 10, c);
            u.Line(x - 5, y - 6, x + 5, y - 6, 1.5f, c);
            for (int i = -1; i <= 1; i += 2)
            {
                u.Line(x + i * 5, y - 6, x + i * 5, y + 7, 1.5f, c);
                u.Line(x + i * 5, y + 7, x, y + 3.5f, filled ? 2.5f : 1.5f, c);
            }
        }

        bool Card(App a, Ui u, ScenarioInfo s, float x, float y, float w, float h, int layout, ref string hint)
        {
            bool over = u.Over(x, y, w, h), pin = u.Over(x + w - 35, y + 1, 34, 34);
            bool details = layout == 2, compact = layout == 1, saved = a.Settings.Bookmarks.Contains(s.Id);
            uint tint = DrillArt.Colour(s.Group);
            uint panel = Theme.Mix(Theme.Panel, tint, over ? 0.09f : 0.017f);
            u.Border(x + 1, y + 1, w - 2, h - 2, 11, over ? tint : Theme.Mix(Theme.Line, tint, 0.045f), panel);
            float px = details ? x + 53 : x + w / 2, py = y + (details ? h / 2 : compact ? 44 : 64);
            if (details) u.Round(x + 12, y + 12, 82, h - 24, 8, Theme.Mix(panel, tint, 0.065f));
            else
            {
                string groupName = s.Group == "Spray and movement" ? "Spray & movement" : s.Group;
                u.TextMid(groupName, x + 13, y + 18, Theme.Tiny, tint);
            }
            DrillArt.Draw(u, s, px, py, compact ? 0.70f : details ? 0.84f : 1, tint, panel);
            Bookmark(u, x + w - 19, y + 18, saved, saved || pin ? Theme.Warn : Theme.Faint);
            if (pin)
            {
                hint = saved ? "Remove " + s.Name + " from bookmarks" : "Bookmark " + s.Name;
                if (u.In.Pressed)
                {
                    if (saved) a.Settings.Bookmarks.Remove(s.Id); else a.Settings.Bookmarks.Add(s.Id);
                    a.SaveSettings();
                }
            }
            else if (over) hint = s.Blurb;
            float tx = x + (details ? 109 : 13), tw = x + w - tx - (details ? 37 : 12);
            float fs = compact ? 14 : 16;
            if (u.TextW(s.Name, fs, true) > tw) fs = Theme.Small;
            u.TextMid(u.Fit(s.Name, tw, fs, true), tx, details ? y + 24 : y + h - 48, fs, Theme.Text, true);
            if (details) u.Para(s.Blurb, tx, y + 43, tw + 18, Theme.Small, Theme.Muted, false, 2);
            string length = s.Lives > 0 ? "3 lives" : RoundView.Length(s, a.RunSeconds);
            RunSummary b;
            string score = best.TryGetValue(s.Id, out b) && !a.Settings.HideBestScores ? "Best  " + RoundView.Score(s, b) : null;
            if (score == null && (s.Id == "smoke_tap" || s.Id == "flash_rush")) score = "New";
            u.TextMid(length, tx, y + h - 21, Theme.Tiny, Theme.Muted);
            if (score != null)
            {
                float room = x + w - 13 - tx - u.TextW(length, Theme.Tiny, false) - 5;
                if (u.TextW(score, Theme.Tiny, false) > room && b != null) score = RoundView.Score(s, b);
                u.TextMid(score, x + w - 13, y + h - 21, Theme.Tiny, score == "New" ? Theme.Warn : Theme.Accent, false, 1);
            }
            return over && !pin && u.In.Pressed;
        }
    }
}
