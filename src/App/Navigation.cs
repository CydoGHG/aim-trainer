using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    // The menu rail lives entirely in the existing left margin. Practice and setup keep their input and viewport.
    public sealed partial class App
    {
        readonly List<Screen> trail = new List<Screen>();
        readonly UiInput quietInput = new UiInput();
        QuickFind find;
        internal bool Finding { get { return find != null; } }
        static readonly string[] railNames = { "Find", "Home", "Drills", "Training", "Daily", "Progress", "Ranks", "Board", "Sens", "Crosshair", "Settings" };
        internal static readonly string[] destinations = { "Find a drill or setting", "Home", "All drills", "Training", "Daily challenge", "Progress", "Ranks",
            "Leaderboard", "Sensitivity finder", "Crosshair", "Settings", "Audio", "Movement", "Replay settings", "Interface", "Practice settings", "Targets", "Bookmarks", "Own drills", "Recoil" };

        bool MenuPage(Screen s)
        {
            if (P == null || !P.SettingsConfirmed) return false;
            SettingsScreen prefs = s as SettingsScreen;
            if (prefs != null) return prefs.ReturnTo == null && !prefs.Capturing;
            return s is HomeScreen || s is LibraryScreen || s is TrainingScreen || s is DailyScreen || s is ProgressScreen ||
                s is RanksScreen || s is LeaderboardScreen || s is SensScreen || s is ResultScreen || s is ReplayScreen || s is OwnDrillsScreen || s is MovementScreen;
        }

        public void MenuBack()
        {
            if (trail.Count == 0) { Home(); return; }
            Screen s = trail[trail.Count - 1];
            trail.RemoveAt(trail.Count - 1);
            Go(s);
        }

        internal void Navigate(Screen target)
        {
            if (Current != null && !(Current is HomeScreen))
            {
                if (trail.Count == 8) trail.RemoveAt(0);
                trail.Add(Current);
            }
            Go(target);
        }

        static int Page(Screen s)
        {
            if (s is HomeScreen) return 1;
            if (s is LibraryScreen || s is OwnDrillsScreen) return 2;
            if (s is TrainingScreen) return 3;
            if (s is DailyScreen) return 4;
            if (s is ProgressScreen) return 5;
            if (s is RanksScreen) return 6;
            if (s is LeaderboardScreen) return 7;
            if (s is SensScreen) return 8;
            SettingsScreen pref = s as SettingsScreen;
            return pref == null ? -1 : pref.Tab == 4 ? 9 : 10;
        }

        internal static string Shortcut(int n)
        {
            return n == 0 ? "Ctrl+K" : n == 10 ? "Ctrl+," : n >= 1 && n <= 9 ? "Ctrl+" + n : "";
        }

        internal void OpenFind() { find = new QuickFind(this); U.Focus("jump"); }

        internal void Visit(int n)
        {
            find = null;
            U.Focus(null);
            if (n == 0) { OpenFind(); return; }
            if (n == 1) { Home(); return; }
            if ((n >= 9 && n <= 15) || n == 19)
            {
                int tab = n == 19 ? 7 : n == 9 ? 4 : n == 10 ? 0 : n < 14 ? n - 10 : n - 9;
                SettingsScreen prefs = Current as SettingsScreen;
                if (prefs != null) prefs.Tab = tab;
                else Navigate(new SettingsScreen { Tab = tab });
                return;
            }
            if (Page(Current) == n && !(Current is OwnDrillsScreen)) return;
            switch (n)
            {
                case 2:
                    // Keep the search, category and scroll position of a library left through the rail.
                    for (int i = trail.Count - 1; i >= 0; i--)
                    {
                        LibraryScreen library = trail[i] as LibraryScreen;
                        if (library == null) continue;
                        trail.RemoveRange(i, trail.Count - i);
                        Go(library);
                        return;
                    }
                    Navigate(new LibraryScreen()); break;
                case 3: Navigate(new TrainingScreen()); break;
                case 4: Navigate(new DailyScreen()); break;
                case 5: Navigate(new ProgressScreen(null)); break;
                case 6: Navigate(new RanksScreen()); break;
                case 7: Navigate(new LeaderboardScreen(null)); break;
                case 8: Navigate(new SensScreen()); break;
                case 16: Screen before = Current; Go(new TargetScreen(delegate { Go(before); })); break;
                case 17: Navigate(new LibraryScreen("Bookmarks")); break;
                case 18: Navigate(new OwnDrillsScreen()); break;
            }
        }

        void MenuFrame(Screen s)
        {
            Ui u = U;
            bool localSearch = s is LibraryScreen || s is LeaderboardScreen || s is ProgressScreen;
            bool keyFind = u.In.Find || (u.In.Search && !localSearch);
            if (find != null && u.In.Find) { find = null; u.Focus(null); }
            else if (keyFind && find == null) OpenFind();
            if (find != null)
            {
                UiInput input = u.In;
                u.In = quietInput; u.Blocked = true;
                s.Draw(this, u);
                if (Settings.Sidebar != 2) Rail(s);
                u.In = input; u.Blocked = false;
                if (s == Current && find != null && !find.Draw(this, u)) { find = null; u.Focus(null); }
                return;
            }
            s.Draw(this, u);
            if (s != Current) return;
            int destination = Settings.Sidebar == 2 ? -1 : Rail(s);
            if (u.In.Destination > 0) destination = u.In.Destination;
            if (destination >= 0) Visit(destination);
        }

        int Rail(Screen s)
        {
            Ui u = U;
            float x = u.X0 - 74, cx = x + 31;
            bool labels = Settings.Sidebar == 0;
            int current = Page(s), want = -1;
            u.Round(x, 12, 62, u.H - 24, 14, Theme.Panel);
            u.Divider(x + 10, 81, 42);
            u.Divider(x + 10, u.H - 146, 42);
            for (int i = 0; i < railNames.Length; i++)
            {
                float cy = i == 0 ? 46 : i > 8 ? u.H - 109 + (i - 9) * 62 : 118 + (i - 1) * 58;
                bool on = i == current, over = u.Over(x + 2, cy - 27, 58, 54);
                uint c = on ? Theme.Accent : over ? Theme.Text : Theme.Muted;
                if (over || on) u.Round(x + 3, cy - 26, 56, 52, 9, on ? Theme.Mix(Theme.Panel, Theme.Accent, 0.13f) : Theme.Hover);
                if (on) u.Round(x, cy - 10, 3, 20, 1.5f, c);
                NavIcon.Draw(u, i, cx, cy - (labels ? 8 : 0), c);
                if (labels) u.TextMid(railNames[i], cx, cy + 13, 11.5f, c, on, 0.5f);
                if (!over) continue;
                if (!Settings.HideShortcuts || !labels)
                    u.Tooltip(new string[] { destinations[i] + (Settings.HideShortcuts ? "" : "    " + Shortcut(i)) }, x + 52, cy - 16);
                if (u.In.Pressed) want = i;
            }
            return want;
        }
    }

    internal struct NavIcon
    {
        Ui u;
        float x, y;
        uint c;
        internal static void Draw(Ui u, int id, float x, float y, uint ink)
        {
            NavIcon g = new NavIcon { u = u, x = x, y = y, c = ink };
            g.Paint(id);
        }
        void L(float a, float b, float d, float e) { u.Line(x + a, y + b, x + d, y + e, 1.75f, c); }
        void Box(float a, float b, float w, float h) { u.Outline(x + a, y + b, w, h, 2, 1.6f, c); }
        void Paint(int id)
        {
            switch (id)
            {
                case 0:
                    u.Ring(x - 2, y - 2, 6, 1.8f, c); L(2.4f, 2.4f, 8, 8); break;
                case 1:
                    L(-9, -1, 0, -9); L(0, -9, 9, -1); L(-7, -2, -7, 8); L(7, -2, 7, 8);
                    L(-7, 8, -2, 8); L(2, 8, 7, 8); L(-2, 8, -2, 2); L(2, 8, 2, 2); L(-2, 2, 2, 2); break;
                case 2: case 18:
                    for (int i = 0; i < 4; i++) Box(-8 + 10 * (i % 2), -8 + 10 * (i / 2), 6, 6);
                    break;
                case 19:
                    u.Ring(x - 4, y - 5, 4, 1.7f, c); L(-1, -2, 8, 8); L(-5, 0, 0, 6); break;
                case 3:
                    Box(-7, -7, 14, 16); L(-3, -9, 3, -9); L(-4, 1, -1, 4); L(-1, 4, 4, -2); break;
                case 4:
                    Box(-8, -6, 16, 14); L(-8, -2, 8, -2); L(-4, -9, -4, -4); L(4, -9, 4, -4);
                    u.Circle(x, y + 3, 2, c); break;
                case 5:
                    L(-8, -8, -8, 8); L(-8, 8, 9, 8); L(-5, 3, -1, -2); L(-1, -2, 3, 0); L(3, 0, 9, -7); break;
                case 6:
                    L(-8, -7, 0, -4); L(0, -4, 8, -7); L(8, -7, 8, 2); L(8, 2, 0, 9); L(0, 9, -8, 2); L(-8, 2, -8, -7);
                    L(-4, -1, 0, 2); L(0, 2, 4, -1); break;
                case 7:
                    Box(-4, -8, 8, 16); Box(-10, -2, 6, 10); Box(4, 1, 6, 7); break;
                case 8:
                    u.Outline(x - 6, y - 9, 12, 18, 6, 1.8f, c); L(0, -5, 0, -1); break;
                case 9: case 16:
                    u.Ring(x, y, 7, 1.5f, c); L(-10, 0, -4, 0); L(4, 0, 10, 0); L(0, -10, 0, -4); L(0, 4, 0, 10);
                    u.Circle(x, y, 1.3f, c); break;
                case 11:
                    L(-8, -3, -4, -3); L(-4, -3, 1, -8); L(1, -8, 1, 8); L(1, 8, -4, 3); L(-4, 3, -8, 3); L(-8, -3, -8, 3);
                    L(5, -5, 8, 0); L(8, 0, 5, 5); break;
                case 12:
                    L(-9, 0, 9, 0); L(-9, 0, -5, -4); L(-9, 0, -5, 4); L(9, 0, 5, -4); L(9, 0, 5, 4); break;
                case 13:
                    L(-5, -8, 8, 0); L(8, 0, -5, 8); L(-5, 8, -5, -8); break;
                case 17:
                    L(-6, -8, 6, -8); L(-6, -8, -6, 9); L(6, -8, 6, 9); L(-6, 9, 0, 4); L(0, 4, 6, 9); break;
                default:
                    for (int j = -1; j <= 1; j++)
                    {
                        float at = j * 6, k = j == 0 ? 4 : -3;
                        L(-9, at, k - 2, at); L(k + 2, at, 9, at); u.Ring(x + k, y + at, 2, 1.6f, c);
                    }
                    break;
            }
        }
    }
}
