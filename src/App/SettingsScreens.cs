// Settings and the target editor.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using AimTrainer.Core;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    /// <summary>A row of colours plus a field for any #RRGGBB value.</summary>
    public sealed class ColorRow
    {
        static readonly string[] choices = { "#E8EAED", "#47CBA8", "#1E7D64", "#4FC3F7", "#FFD54A", "#FF8A3D", "#FF4D4D", "#FF5EC4", "#B388FF", "#000000" };
        readonly string id;
        string text, shown;
        public ColorRow(string id) { this.id = id; }

        public bool Draw(Ui u, ref string color, float x, float cy)
        {
            bool changed = false;
            for (int i = 0; i < choices.Length; i++)
            {
                float cx = x + 11 + i * 27;
                bool same = string.Equals(choices[i], color, StringComparison.OrdinalIgnoreCase);
                if (same) u.Ring(cx, cy, 12.5f, 1.8f, Theme.Text);
                u.Circle(cx, cy, 8.5f, Theme.FromHex(choices[i], 0));
                if (choices[i] == "#000000") u.Ring(cx, cy, 8.5f, 1, Theme.Faint);
                if (u.Clicked(cx - 13, cy - 14, 27, 28)) { color = choices[i]; changed = true; }
            }
            if (shown != color || !u.Focused(id)) text = shown = color;
            if (u.Field(id, ref text, x + 11 + choices.Length * 27, cy - 16, 96, 32, 7, "#RRGGBB", false))
            {
                string t = text.StartsWith("#", StringComparison.Ordinal) ? text : "#" + text;
                bool valid = t.Length == 7;
                for (int j = 1; valid && j < t.Length; j++) valid = Uri.IsHexDigit(t[j]);
                if (valid) { color = shown = t.ToUpperInvariant(); changed = true; }
            }
            if (u.Focused(id) && text.Length != 0 && !string.Equals(text.TrimStart('#'), color.Substring(1), StringComparison.OrdinalIgnoreCase))
                u.Outline(x + 11 + choices.Length * 27, cy - 16, 96, 32, Theme.RoundControl, 1, Theme.Warn);
            return changed;
        }
    }

    public sealed class TargetScreen : Screen
    {
        readonly Action back;
        readonly ColorRow color = new ColorRow("color"), hot = new ColorRow("hot"), line = new ColorRow("line");
        string name = "";
        bool dirty;
        readonly LiveTarget[] demo = new LiveTarget[3];
        static readonly string[] shapes = { "Ball", "Cube", "Square" };

        public TargetScreen(Action back) { this.back = back; }
        public override bool FullView { get { return true; } }

        public override void Enter(App a) { name = a.P.Style.Name == "Default" ? "" : a.P.Style.Name; }

        public override void Leave(App a) { if (dirty) a.SaveProfile(); dirty = false; }

        public override void Draw(App a, Ui u)
        {
            TargetStyle s = a.P.Style;
            // The same left margin and header as every other page
            float w = u.X0 + 420 + 40;
            // Preview: the real view, shifted so the targets sit in the free part of the window
            double t = Theme.Reduced ? 0 : a.Time * s.SpeedScale;
            float vfov = 50;
            float hfov = (float)(2 * Math.Atan(Math.Tan(vfov * Math.PI / 360) * u.W / u.H) * 180 / Math.PI);
            float shift = hfov * (w / u.W) * 0.46f;
            for (int i = 0; i < 3; i++)
            {
                demo[i].Shape = s.Shape;
                demo[i].RadiusDeg = (float)((i == 1 ? 3.2 : 2.2) * s.SizeScale);
                demo[i].Yaw = (float)(shift + (i - 1) * 13 + (i == 1 ? 0 : 3 * Math.Sin(t * 1.4 + i)));
                demo[i].Pitch = (float)(i == 1 ? 1 : (i == 0 ? 6 : -6) + 1.5 * Math.Sin(t * 0.9 + i * 2));
                demo[i].Hot = i == 2;
            }
            a.Scene(demo, 3, null, 0, vfov, 0, 0, new SceneColors(s));
            u.Rect(0, 0, w, u.H, Theme.Bg);
            u.Rect(w, 0, 1, u.H, Theme.Line);

            float x = u.X0, r = w - 40, y;
            if (u.Header("Targets", null)) { back(); return; }

            y = 108;
            u.TextMid("Shape", x, y, Theme.Body, Theme.Muted);
            int sh = u.Segments(shapes, (int)s.Shape, x + 110, y - 16, r - x - 110, Theme.Low);
            if (sh != (int)s.Shape) { s.Shape = (TargetShape)sh; dirty = true; }
            y += 50;
            Scale(u, "Size", "size", ref s.SizeScale, x, y, r);
            y += 44;
            Scale(u, "Speed", "speed", ref s.SpeedScale, x, y, r);
            y += 32;
            u.Text(s.ChangesDifficulty ? "With changed size or speed, runs are not ranked." : "Changed size or speed is not ranked. Looks always are.", x + 110, y, Theme.Tiny, s.ChangesDifficulty ? Theme.Warn : Theme.Faint);
            y += 50;
            u.Text("Colour", x, y - 9, Theme.Body, Theme.Muted);
            y += 32;
            dirty |= color.Draw(u, ref s.Color, x, y);
            y += 42;
            u.Text("Colour while you are on it, in tracking", x, y - 9, Theme.Body, Theme.Muted);
            y += 32;
            dirty |= hot.Draw(u, ref s.HotColor, x, y);
            y += 48;
            u.TextMid("Outline", x, y, Theme.Body, Theme.Muted);
            bool o = u.Toggle("outline", s.Outline, r - 44, y - 12);
            if (o != s.Outline) { s.Outline = o; dirty = true; }
            y += 40;
            if (s.Outline) dirty |= line.Draw(u, ref s.OutlineColor, x, y);

            // Presets
            y = u.H - 158;
            u.Divider(x, y, r - x);
            u.Text("Presets", x, y + 14, Theme.Small, Theme.Faint);
            float px = x, py = y + 38;
            if (Chip(u, "Default", ref px, py, r)) { a.P.Style = new TargetStyle(); name = ""; dirty = true; return; }
            for (int i = 0; i < a.P.StylePresets.Count; i++)
            {
                TargetStyle p = a.P.StylePresets[i];
                if (px + 60 > r) break;
                if (Chip(u, u.Fit(p.Name, 90, 13), ref px, py, r)) { a.P.Style = App.CopyStyle(p, p.Name); name = p.Name; dirty = true; return; }
            }
            y = u.H - 64;
            u.Field("preset", ref name, x, y, 230, Theme.Mid, 20, "Name of this look", false);
            string n = name.Trim();
            int at = a.P.StylePresets.FindIndex(delegate(TargetStyle p) { return p.Name == n; });
            if (u.Button(at >= 0 ? "Update" : "Save", x + 240, y, 86, Theme.Mid, Kind.Normal, n.Length > 0 && n != "Default"))
            {
                s.Name = n;
                if (at >= 0) a.P.StylePresets[at] = App.CopyStyle(s, n);
                else if (a.P.StylePresets.Count >= 12) { a.Tell("Twelve presets is the limit. Delete one first."); return; }
                else a.P.StylePresets.Add(App.CopyStyle(s, n));
                a.SaveProfile();
                a.Tell("Saved as " + n + ".");
            }
            if (at >= 0 && u.Button("Delete", x + 332, y, 80, Theme.Mid, Kind.Quiet)) { a.P.StylePresets.RemoveAt(at); name = ""; a.SaveProfile(); }
        }

        void Scale(Ui u, string label, string id, ref double v, float x, float y, float r)
        {
            u.TextMid(label, x, y, Theme.Body, Theme.Muted);
            // Middle of the slider = 100 %; it snaps there.
            double f = v <= 1 ? (v - 0.4) / 0.6 * 0.5 : 0.5 + (v - 1) / 1.5 * 0.5;
            double g = u.Slider(id, f, 0, 1, x + 110, y - 12, r - x - 180);
            if (g != f)
            {
                if (Math.Abs(g - 0.5) < 0.025) g = 0.5;
                v = Math.Round((g <= 0.5 ? 0.4 + g / 0.5 * 0.6 : 1 + (g - 0.5) / 0.5 * 1.5) * 20) / 20;
                dirty = true;
            }
            u.TextMid(Num.F(v * 100, 0) + "%", r, y, Theme.Body, Theme.Text, false, 1);
        }

        static bool Chip(Ui u, string s, ref float x, float y, float right)
        {
            float w = u.TextW(s, Theme.Body, false) + 28;
            if (x + w > right) return false;
            bool hit = u.Button(s, x, y, w, Theme.Low, Kind.Normal);
            x += w + 8;
            return hit;
        }
    }

    public sealed partial class SettingsScreen : Screen
    {
        string oldName;
        bool reading;               // the page with the whole message about online scores
        public void ReadProblem() { reading = true; }
        bool confirm;               // the question before deleting online scores
        public void AskDelete() { confirm = true; }
        readonly MouseForm form = new MouseForm();
        string name, cap, scopeText, optic;
        bool dirty, setDirty;
        readonly ColorRow cross = new ColorRow("cross");
        readonly MoveKeyRow moveKeys = new MoveKeyRow();
        internal Action ReturnTo;
        internal bool Capturing { get { return binding >= 0 || moveKeys.Waiting; } }
        static readonly string[] displayModes = { "Windowed", "Borderless fullscreen" };

        static void DisplayMode(App a, Ui u, float x, float y, float width)
        {
            int mode = u.Segments(displayModes, a.Settings.Fullscreen ? 1 : 0, x, y, width, Theme.Mid);
            a.SetDisplayMode(mode == 1);
        }

        public override void Enter(App a)
        {
            form.Load(a.P);
            name = oldName = a.P.Name;
            confirm = reading = false;
            cap = a.Settings.FrameCap <= 0 ? "" : a.Settings.FrameCap.ToString(Num.Inv);
            if (Optics.Get(a.P.Game, optic) == null) optic = a.LastOptic != null && Optics.Get(a.P.Game, a.LastOptic) != null ? a.LastOptic : Optics.For(a.P.Game)[0].Id;
            scopeText = null;
        }

        public override void Leave(App a)
        {
            preview = -1; binding = -1; moveKeys.Cancel();
            if (dirty && a.P.Name != oldName) a.SaveNewName(); else if (dirty) a.SaveProfile();
            if (setDirty) a.SaveSettings();
            dirty = setDirty = false;
        }

        public override void Draw(App a, Ui u)
        {
            string problem = a.OnlineThere ? a.OnlineProblem : null;
            if (reading && problem != null) { Problem(a, u, problem); return; }
            reading = false;
            bool capture = Capturing;
            if (Tab == 2 && binding >= 0) Rebind(a, u);
            if (u.Header("Settings", null) && !capture) { if (ReturnTo != null) ReturnTo(); else a.MenuBack(); return; }
            bool inDrill = ReturnTo != null;
            if (inDrill)
            {
                u.Rect(u.X0 + 655, 35, 1, 26, Theme.Line);
                DisplayMode(a, u, u.X0 + 668, 28, 294);
                if (u.Button("Back to drill", u.X0 + Ui.ContentW - 142, 28, 142, Theme.Mid, Kind.Normal)) { ReturnTo(); return; }
            }
            else u.TextMid("Version " + Program.Version, u.X0 + Ui.ContentW, 48, Theme.Small, Theme.Faint, false, 1);
            string[] tabs = inDrill ? inDrillTabs : settingTabs;
            int index = inDrill ? Math.Max(0, Array.IndexOf(inDrillPages, Tab)) : Tab;
            index = u.Tabs(tabs, index, u.X0 + 172, 28, inDrill ? 470 : 812, Theme.Mid, !capture);
            int tab = inDrill ? inDrillPages[index] : index;
            if (tab != Tab) { moveKeys.Cancel(); binding = -1; u.Focus(null); Tab = tab; }
            if (Tab != 1) preview = -1;
            if (Tab == 1) { AudioPage(a, u); return; }
            if (Tab == 2) { MovementPage(a, u); return; }
            if (Tab == 3) { ReplayPage(a, u); return; }
            if (Tab == 4) { CrosshairPage(a, u); return; }
            if (Tab == 5) { InterfacePage(a, u); return; }
            if (Tab == 6) { PracticePage(a, u); return; }
            if (Tab == 7) { RecoilPage(a, u); return; }
            float x = u.X0, y = 92;
            const float lw = 530;
            u.Text("Name", x, y, Theme.Small, Theme.Muted);
            if (u.Field("name", ref name, x, y + 22, lw, Theme.Mid, 24, "", false) && name.Trim().Length > 0) { a.P.Name = name.Trim(); dirty = true; }
            y += 78;
            bool changed;
            y += form.Draw(a, u, x, y, lw, out changed) + 4;
            if (changed)
            {
                double dpi, sens;
                if (form.Read(out dpi, out sens))
                {
                    bool other = a.P.Game != form.Game;
                    a.P.Game = form.Game; a.P.Dpi = dpi; a.P.Sens = sens;
                    dirty = true;
                    if (other) { optic = Optics.For(a.P.Game)[0].Id; scopeText = null; }
                }
            }
            u.Divider(x, y, lw);
            y += 34;
            u.TextMid("Scope", x, y, Theme.Body, Theme.Text);
            string id = PlayScreen.OpticPicker(a, u, optic, false, x + lw, y);
            if (id != optic) { optic = id; scopeText = null; }
            OpticInfo o = Optics.Get(a.P.Game, optic);
            y += 46;
            u.TextMid(u.Fit(o.SettingLabel, 400, Theme.Body), x, y, Theme.Body, Theme.Muted);
            if (scopeText == null) scopeText = Num.Short(RunSession.ScopeSetting(a.P, o.Id), 3);
            if (u.Field("scope", ref scopeText, x + lw - 100, y - 16, 100, Theme.Low, 7, "", true))
            {
                double v;
                if (Num.TryParse(scopeText, out v) && v >= o.SettingMin && v <= o.SettingMax) { a.P.ScopeSens[RunSession.ScopeKey(a.P.Game, o.Id)] = v; dirty = true; }
            }
            y += 24;
            if (o.Approximate) u.Text("Zoom and speed are our best estimate. Change the value until it feels like your game.", x, y, Theme.Tiny, Theme.Faint);
            y += 40;
            u.TextMid("Right mouse button", x, y, Theme.Body, Theme.Text);
            int hold = u.Segments(new string[] { "Hold to scope", "Click to scope" }, a.Settings.ScopeToggle ? 1 : 0, x + lw - 270, y - 16, 270, Theme.Low);
            if ((hold == 1) != a.Settings.ScopeToggle) { a.Settings.ScopeToggle = hold == 1; setDirty = true; }
            y += 28;
            u.Divider(x, y, lw);
            y += 26;
            u.TextMid("Enemies shoot back", x, y, Theme.Body, Theme.Text);
            u.TextMid("off = not ranked", x + 150, y, Theme.Small, Theme.Faint);
            bool fire = u.Toggle("fire", !a.Settings.HoldFire, x + lw - 44, y - 12);
            if (fire == a.Settings.HoldFire) { a.Settings.HoldFire = !fire; setDirty = true; }
            y += 36;
            u.TextMid("Darker flash", x, y, Theme.Body, Theme.Text);
            u.TextMid("in Flash dodge, for sensitive eyes", x + 98, y, Theme.Small, Theme.Faint);
            bool dark = u.Toggle("darkflash", a.Settings.DarkFlash, x + lw - 44, y - 12);
            if (dark != a.Settings.DarkFlash) { a.Settings.DarkFlash = dark; setDirty = true; }

            // Right side: picture, sound, data
            float rx = x + 600, rw = 520, rr = rx + rw;
            y = 110;
            AppSettings s = a.Settings;
            u.TextMid("Display mode", rx, s.HideShortcuts ? y : y - 8, Theme.Body, Theme.Text, true);
            if (!s.HideShortcuts) u.TextMid("F11 or Alt+Enter", rx, y + 11, Theme.Small, Theme.Muted);
            DisplayMode(a, u, rr - 352, y - 20, 352);
            y += 44;
            u.TextMid("Vsync", rx, y, Theme.Body, Theme.Text);
            u.TextMid("no tearing, but more delay", rx + 60, y, Theme.Small, Theme.Faint);
            bool f = u.Toggle("vsync", s.Vsync, rr - 44, y - 12);
            if (f != s.Vsync) { s.Vsync = f; setDirty = true; a.ApplyVideo(); }
            y += 44;
            u.TextMid("Frame limit", rx, y, Theme.Body, Theme.Text);
            u.TextMid("empty = as many as possible", rx + 94, y, Theme.Small, Theme.Faint);
            if (u.Field("cap", ref cap, rr - 100, y - 16, 100, Theme.Low, 4, "none", true))
            {
                double v;
                if (cap.Length == 0) { s.FrameCap = 0; setDirty = true; }
                else if (Num.TryParse(cap, out v) && v >= 30 && v <= 2000) { s.FrameCap = (int)v; setDirty = true; }
            }
            y += 44;
            u.TextMid("Volume", rx, y, Theme.Body, Theme.Text);
            double vol = u.Slider("volume", s.Volume, 0, 1, rr - 200, y - 12, 200);
            if (vol != s.Volume) { s.Volume = vol; setDirty = true; }
            if (u.In.Released && u.Over(rr - 210, y - 20, 220, 40)) a.Play(SoundId.Hit);
            y += 34;
            u.Divider(rx, y, rw);
            y += 32;
            u.Round(rx, y - 16, 86, 80, Theme.RoundControl, Theme.Raised);
            u.Clip(rx, y - 16, 86, 80);
            a.Crosshair(rx + 43, y + 24, s.CrosshairSize, a.CrosshairArgb);
            u.Unclip();
            u.TextMid("Crosshair", rx + 104, y + 10, Theme.Body, Theme.Text, true);
            u.TextMid(sightShapes[s.CrosshairType] + "    " + s.CrosshairColor, rx + 104, y + 37, Theme.Small, Theme.Muted);
            if (u.Button("Edit crosshair", rr - 146, y + 4, 146, Theme.Mid, Kind.Normal)) Tab = 4;
            y += 48;
            y += 54;
            u.TextMid("Targets", rx, y, Theme.Body, Theme.Text);
            u.TextMid(u.Fit(a.StyleText(a.P.Style), 300, Theme.Body), rr - 100, y, Theme.Body, Theme.Muted, false, 1);
            if (u.Button("Change", rr - 84, y - 16, 84, Theme.Low, Kind.Normal)) { SettingsScreen self = this; a.Go(new TargetScreen(delegate { a.Go(self); })); return; }
            y += 40;
            moveKeys.Draw(a, u, rx, y, rr, true);
            y += 30;
            u.Divider(rx, y, rw);
            y += 28;
            double hz = a.Input == null ? 0 : a.Input.PollingHz;
            u.TextMid("Mouse reports", rx, y, Theme.Body, Theme.Text);
            u.TextMid(hz > 0 ? "about " + Num.F(Math.Round(hz / 5) * 5, 0) + " per second" : "move the mouse to measure", rr, y, Theme.Body, Theme.Muted, false, 1);
            y += 40;
            u.TextMid("Your data", rx, y, Theme.Body, Theme.Text);
            if (u.Button("Open folder", rr - 110, y - 16, 110, Theme.Low, Kind.Normal) && !a.Headless)
            {
                try { Process.Start("explorer.exe", "\"" + a.Data.DataDir + "\""); }
                catch (Exception e) { a.Tell("The folder could not be opened: " + e.Message); }
            }
            u.TextMid(u.Fit(a.Headless ? @"%LOCALAPPDATA%\AimTrainerData" : a.Data.DataDir, 300, Theme.Tiny), rr - 126, y, Theme.Tiny, Theme.Faint, false, 1);
            if (a.OnlineThere)
            {
                y += 44;
                u.TextMid("Online scores", rx, y, Theme.Body, Theme.Text);
                u.TextMid(a.OnlineOn ? u.Fit("shown as " + a.P.Name, 300, Theme.Small) : "nothing is sent", rx + 110, y, Theme.Small, Theme.Faint);
                f = u.Toggle("online", a.OnlineOn, rr - 44, y - 12);
                // Turning it on goes past the page that says what is sent.
                if (f && !a.OnlineOn) { a.Navigate(new LeaderboardScreen(null, true)); return; }
                if (!f && a.OnlineOn) a.AnswerOnline(false);
                y += 40;
                if (a.OnlineDeletePending) u.TextMid("Your online scores are deleted as soon as the board can be reached.", rx, y, Theme.Small, Theme.Muted);
                else if (!confirm) { if (u.Link("Delete my online scores", rx, y - 9, Theme.Small, Theme.Muted)) confirm = true; }
                else
                {
                    u.TextMid("Delete them for good and turn this off?", rx, y, Theme.Small, Theme.Text);
                    if (u.Button("Delete", rr - 176, y - 16, 84, Theme.Low, Kind.Normal)) { confirm = false; a.DeleteOnline(); }
                    if (u.Button("Keep", rr - 84, y - 16, 84, Theme.Low, Kind.Quiet)) confirm = false;
                }
            }
            if (problem == null) return;
            y += 30;
            float link = u.TextW("Read it", Theme.Small, false);
            u.TextMid(u.Fit(problem, rw - link - 16, Theme.Small), rx, y, Theme.Small, Theme.Warn);
            if (u.Link("Read it", rr - link, y - 9, Theme.Small, Theme.Accent)) reading = true;
        }

        /// <summary>The message can be long and names the player number, which the owner of the board needs.</summary>
        void Problem(App a, Ui u, string text)
        {
            float x = u.X0;
            if (u.Header("Online scores", null) || u.In.Escape) { reading = false; return; }
            float y = 130 + u.Para(text, x, 130, 640, Theme.Lead, Theme.Text) + 32;
            if (u.Button("Copy this message", x, y, 200, Theme.Big, Kind.Normal))
                a.Tell(a.Headless || a.Win.SetClipboardText(text) ? "Copied." : "It could not be copied. Please try again.");
            if (u.Button("Back", x + 212, y, 100, Theme.Big, Kind.Quiet)) reading = false;
        }
    }
}
