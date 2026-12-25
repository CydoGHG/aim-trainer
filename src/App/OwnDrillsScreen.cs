// The player's own drills: the list, and the editor with a moving preview.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed class OwnDrillsScreen : Screen
    {
        float scroll;
        string asked;               // the drill whose Delete was clicked once

        public override void Enter(App a) { asked = null; OwnDrills.Names(a.P); }

        /// <summary>Text from the clipboard, so anything at all. A drill opens in the editor, where it can be looked at first.</summary>
        public static void Import(App a, string text)
        {
            OwnDrill o;
            if (!OwnDrills.TryImport(text, out o)) { a.Tell("That is not a drill code. Copy the whole line, it starts with DRILL1."); return; }
            OwnDrill have = a.P.OwnDrills.Find(delegate(OwnDrill d) { return d.Id == o.Id; });
            if (have != null) { a.Tell("You already have this drill. It is called " + have.Name + "."); return; }
            a.Go(new OwnDrillEditor(null, o));
        }

        public override void Draw(App a, Ui u)
        {
            if (u.Header("Own drills", null)) { a.Go(new LibraryScreen()); return; }
            float x = u.X0, right = x + Ui.ContentW;
            List<OwnDrill> all = a.P.OwnDrills;
            bool room = all.Count < OwnDrills.Most;
            if (u.Button("New drill", right - 130, 28, 130, Theme.Mid, all.Count == 0 ? Kind.Normal : Kind.Primary, room)) { a.Go(new OwnDrillEditor(null, null)); return; }
            if (u.Button("Paste a code", right - 278, 28, 136, Theme.Mid, Kind.Normal, room)) { Import(a, a.Headless ? "" : a.Win.GetClipboardText()); return; }
            u.Text(room ? "Never ranked and never online. Your best full run of each drill is kept on this PC." : "Fifty drills is the limit. Delete one to make room.", x, 92, Theme.Body, Theme.Muted);
            if (all.Count == 0)
            {
                u.Text("Make a drill of your own", x, 210, Theme.Title, Theme.Text, true);
                u.Para("You choose how many targets there are, how big and how far apart, and how they move. A code takes the drill to your friends, and theirs to you.", x, 250, 600, Theme.Body, Theme.Muted);
                if (u.Button("New drill", x, 318, 200, Theme.Big, Kind.Primary)) a.Go(new OwnDrillEditor(null, null));
                return;
            }
            const float row = 64;
            float y = 132, h = u.H - y - 24, off = u.BeginScroll(ref scroll, x, y, Ui.ContentW, h, all.Count * row);
            for (int i = 0; i < all.Count; i++)
            {
                OwnDrill o = all[i];
                ScenarioInfo info = Scenarios.Get(o.Id);
                float ry = y + i * row - off, cy = ry + row / 2, r = right - 16;
                if (ry > y + h || ry + row < y) continue;
                u.TextMid(u.Fit(o.Name, 420, Theme.Lead, true), x, cy - 11, Theme.Lead, Theme.Text, true);
                u.TextMid(u.Fit(info.Blurb, 560, Theme.Small), x, cy + 13, Theme.Small, Theme.Muted);
                RunSummary best = a.Best(o.Id);
                if (best != null) u.TextMid(RoundView.Score(info, best), x + 690, cy, Theme.Body, Theme.Text, false, 1);
                bool play = u.Button("Play", r - 80, cy - Theme.Mid / 2, 80, Theme.Mid, Kind.Normal);
                bool delete = u.Link(asked == o.Id ? "Delete?" : "Delete", r - 104, cy - 8, Theme.Small, asked == o.Id ? Theme.Warn : Theme.Muted, 1);
                bool copy = u.Link("Copy code", r - 170, cy - 8, Theme.Small, Theme.Muted, 1);
                bool edit = u.Link("Edit", r - 252, cy - 8, Theme.Small, Theme.Muted, 1);
                u.Divider(x, ry + row - 1, Ui.ContentW - 16);
                if (!play && !delete && !copy && !edit) continue;
                u.EndScroll();
                if (play) Flows.Own(a, o);
                else if (edit) a.Go(new OwnDrillEditor(o, null));
                else if (copy) a.Tell(a.Headless || a.Win.SetClipboardText(OwnDrills.Code(o)) ? "Copied. Paste it into a chat with your friend." : "Another program is using the clipboard. Try again.");
                else if (asked != o.Id) asked = o.Id;
                else { all.RemoveAt(i); asked = null; a.SaveProfile(); }
                return;
            }
            u.EndScroll();
        }
    }

    public sealed class OwnDrillEditor : Screen
    {
        readonly OwnDrill old;      // the one that is changed, or null
        readonly bool fromCode;
        OwnSpec s;
        string name;

        // The preview is a real run of the drill, played by nobody very good
        readonly LiveTarget[] live = new LiveTarget[8], drawn = new LiveTarget[8];
        IScenarioRun run;
        string runId;
        double began, aimYaw, aimPitch, click;
        int seed;

        public OwnDrillEditor(OwnDrill old, OwnDrill code)
        {
            this.old = old;
            fromCode = code != null;
            OwnDrill from = old ?? code;
            if (from == null || !OwnDrills.Read(from.Id, out s)) s = OwnDrills.Start();
            name = from == null ? "" : from.Name;
            // What is hidden now has a sensible value when it is needed
            if (s.Speed == 0) s.Speed = OwnDrills.Start().Speed;
        }

        public override bool FullView { get { return true; } }

        void Preview(App a, Ui u, float w)
        {
            string id = OwnDrills.Id(s);
            double t = a.Time - began;
            if (run == null || id != runId || t > 10 || t < 0)
            {
                run = Scenarios.Create(runId = id, 12, ++seed, a.P.Game, null);
                began = a.Time; t = 0; aimYaw = aimPitch = 0; click = 0.9;
            }
            run.Advance(t);
            int n = run.GetTargets(live);
            if (n > 0)
            {
                aimYaw += (live[0].Yaw - aimYaw) * 0.12; aimPitch += (live[0].Pitch - aimPitch) * 0.12;
                run.OnMouse(t, (float)aimYaw, (float)aimPitch);
                if (s.Count > 0 && t > click) { run.OnClick(t, live[0].Yaw, live[0].Pitch); click = t + 0.9; n = run.GetTargets(live); }
            }
            // Drawn from further away when the drill is wide, so that all of it is in the free part of the window
            const float vfov = 40;
            double half = Math.Tan(vfov * Math.PI / 360) * u.W / u.H, shift = Math.Atan(w / u.W * half) * 180 / Math.PI;
            double free = Math.Atan(half) * 180 / Math.PI - shift, wide = Math.Max(14, Math.Min(52, 1.3 * s.Distance));
            float k = (float)Math.Min(1, free / wide);
            for (int i = 0; i < n; i++)
            {
                drawn[i] = live[i];
                drawn[i].Yaw *= k; drawn[i].Pitch *= k; drawn[i].RadiusDeg *= k;
                drawn[i].Shape = s.Shape == 0 ? a.P.Style.Shape : (TargetShape)(s.Shape - 1);
            }
            a.Scene(drawn, n, null, 0, vfov, -shift, 0, new SceneColors(a.P.Style));
        }

        public override void Draw(App a, Ui u)
        {
            float w = u.X0 + 460 + 40, x = u.X0, r = w - 40;
            Preview(a, u, w);
            u.Rect(0, 0, w, u.H, Theme.Bg);
            u.Rect(w, 0, 1, u.H, Theme.Line);
            if (u.Header(old != null ? "Change drill" : fromCode ? "Drill from a code" : "New drill", null)) { a.Go(new OwnDrillsScreen()); return; }

            float y = 92;
            u.Field("ownname", ref name, x, y, r - x, Theme.Mid, OwnDrills.MaxName, "Name", false);
            y += 70;
            const float label = 120, step = 46;
            bool follow = s.Count == 0;
            Label(u, "Task", x, y);
            int task = u.Segments(new string[] { "Click", "Follow" }, follow ? 1 : 0, x + label, y - 16, r - x - label, Theme.Low);
            if (task == 1 && !follow) { s.Count = 0; if (s.Move == 0) s.Move = 1; }
            if (task == 0 && follow) s.Count = 1;
            follow = s.Count == 0;
            y += step;
            if (!follow)
            {
                Label(u, "Targets", x, y);
                s.Count = 1 + u.Segments(new string[] { "1", "2", "3", "4" }, s.Count - 1, x + label, y - 16, r - x - label, Theme.Low);
                y += step;
            }
            s.Radius = Slide(u, "Size", "ownsize", s.Radius, 2, 30, Num.F(s.Radius / 10.0, 1) + "\u00B0", x, y, r);
            y += step;
            s.Distance = Slide(u, follow ? "Area" : "Distance", "owndist", s.Distance, 4, 60, "to " + s.Distance + "\u00B0", x, y, r);
            y += step;
            Label(u, "Moves", x, y);
            string[] moves = follow ? new string[] { "Sideways", "All ways", "Jumps" } : new string[] { "Still", "Sideways", "All ways", "Jumps" };
            int first = follow ? 1 : 0;
            s.Move = first + u.Segments(moves, s.Move - first, x + label, y - 16, r - x - label, Theme.Low);
            y += step;
            if (s.Move > 0)
            {
                s.Speed = Slide(u, "Speed", "ownspeed", s.Speed, 2, 40, s.Speed + "\u00B0/s", x, y, r);
                y += step;
            }
            if (!follow)
            {
                // Right end = stays until it is hit
                int life = Slide(u, "Gone after", "ownlife", s.Life == 0 ? 51 : s.Life, 3, 51, s.Life == 0 ? "never" : Num.F(s.Life / 10.0, 1) + " s", x, y, r);
                s.Life = life > 50 ? 0 : life;
                y += step;
            }
            s.Length = Slide(u, "Length", "ownlen", s.Length, 1, 12, s.Seconds + " s", x, y, r);
            y += step;
            Label(u, "Shape", x, y);
            s.Shape = u.Segments(new string[] { "Mine", "Ball", "Cube", "Square" }, s.Shape, x + label, y - 16, r - x - label, Theme.Low);

            y = u.H - 74;
            if (old != null && OwnDrills.Id(s) != old.Id && a.Best(old.Id) != null) u.Text("A changed drill starts with a new best score.", x, y - 26, Theme.Small, Theme.Faint);
            if (u.Button("Save and play", x, y, 180, Theme.Big, Kind.Primary)) { OwnDrill o = Save(a); if (o != null) Flows.Own(a, o); return; }
            if (u.Button("Save", x + 192, y, 110, Theme.Big, Kind.Normal)) { if (Save(a) != null) a.Go(new OwnDrillsScreen()); }
        }

        /// <summary>Null when it was not saved; the player has been told why.</summary>
        OwnDrill Save(App a)
        {
            List<OwnDrill> all = a.P.OwnDrills;
            OwnDrill o = new OwnDrill();
            o.Id = OwnDrills.Id(s);
            o.Name = name.Trim().Length == 0 ? "My drill" : name.Trim();
            OwnDrill same = all.Find(delegate(OwnDrill d) { return d.Id == o.Id && d != old; });
            if (same != null) { a.Tell("You already have this drill. It is called " + same.Name + "."); return null; }
            int at = old == null ? -1 : all.IndexOf(old);
            if (at >= 0) all[at] = o;
            else if (all.Count >= OwnDrills.Most) { a.Tell("Fifty drills is the limit. Delete one first."); return null; }
            else all.Add(o);
            OwnDrills.Name(o.Id, o.Name);
            a.SaveProfile();
            return o;
        }

        static void Label(Ui u, string s, float x, float y) { u.TextMid(s, x, y, Theme.Body, Theme.Muted); }

        static int Slide(Ui u, string label, string id, int v, int min, int max, string shown, float x, float y, float r)
        {
            Label(u, label, x, y);
            u.TextMid(shown, r, y, Theme.Body, Theme.Text, false, 1);
            return (int)Math.Round(u.Slider(id, v, min, max, x + 120, y - 12, r - x - 200));
        }
    }
}
