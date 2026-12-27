// The audio previews use the very same voices, levels and panning as live play.
using System;
using AimTrainer.Core;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    public sealed partial class SettingsScreen
    {
        static readonly string[] settingTabs = { "General", "Audio", "Movement", "Replay", "Crosshair", "Interface", "Practice", "Recoil" };
        static readonly string[] inDrillTabs = { "Crosshair", "Audio", "Recoil", "Practice" };
        static readonly int[] inDrillPages = { 4, 1, 7, 6 };
        static readonly string[] keyLabels = { "Left", "Right", "Forward", "Back", "Walk" };
        static readonly string[] sideNames = { "Left", "Centre", "Right" };
        internal int Tab;
        int direction, binding = -1, preview = -1;
        long previewStart;

        void Level(Ui u, string name, ref double value, float x, float y)
        {
            u.TextMid(name, x, y, Theme.Body, Theme.Text);
            double f = u.Slider(name, value, 0, 1, x + 169, y - 12, 267);
            if (f != value) { value = Math.Round(f, 2); setDirty = true; }
            u.TextMid(Num.F(value * 100, 0) + "%", x + 500, y, Theme.Body, Theme.Muted, false, 1);
        }

        void Option(Ui u, string title, string sub, ref bool on, float x, float y, bool invert = false)
        {
            u.Text(title, x, y, Theme.Body, Theme.Text, true);
            u.Text(sub, x, y + 23, Theme.Small, Theme.Muted);
            if (u.Toggle(title, on ^ invert, x + 456, y + 8) != (on ^ invert))
            {
                on = !on;
                setDirty = true;
            }
        }

        static void Section(Ui u, string title, float x, float y)
        {
            u.Text(title, x, y, Theme.Lead, Theme.Text, true);
            u.Divider(x, y + 36, 500);
        }

        void AudioPage(App a, Ui u)
        {
            AppSettings s = a.Settings;
            float x = u.X0 + 14, rx = x + 590;
            Section(u, "Volume", x, 101);
            Level(u, "Master", ref s.Volume, x, 172);
            Level(u, "Hits & headshots", ref s.HitVolume, x, 216);
            Level(u, "Misses", ref s.MissVolume, x, 260);
            Level(u, "Flash cues", ref s.FlashVolume, x, 304);
            Level(u, "Ringing after a flash", ref s.RingVolume, x, 348);
            Level(u, "Drill & timer sounds", ref s.EffectsVolume, x, 392);
            Level(u, "Running footsteps", ref s.StepVolume, x, 436);
            if (u.In.Released && u.Over(x + 161, 420, 283, 32) && a.Snd != null)
                a.Snd.PlayStep(0, s.StepVolume * s.Volume, s.MonoCues);
            Section(u, "Mix", x, 478);
            Option(u, "Directional audio", "Pan flash cues towards the throw and alternate footsteps.", ref s.MonoCues, x, 534, true);
            Option(u, "Headshot sound", "Use a separate cue for head hits.", ref s.DisableHeadCue, x, 600, true);

            Section(u, "Listen to the mix", rx, 101);
            if (u.Button("Hit", rx, 156, 100, Theme.Mid, Kind.Normal)) a.Play(SoundId.Hit);
            if (u.Button("Headshot", rx + 110, 156, 135, Theme.Mid, Kind.Normal)) a.Play(SoundId.Head);
            if (u.Button("Miss", rx + 255, 156, 110, Theme.Mid, Kind.Normal)) a.Play(SoundId.Miss);
            if (u.Button("Round end", rx + 375, 156, 125, Theme.Mid, Kind.Normal)) a.Play(SoundId.Done);
            u.TextMid("Flash direction", rx, 239, Theme.Body, Theme.Text);
            direction = u.Segments(sideNames, direction, rx + 177, 221, 323, 36);
            double pan = s.MonoCues ? 0 : (direction - 1) * 34;
            double level = s.Volume * s.FlashVolume;
            const double flight = 0.6;
            for (int i = 0; i < 8; i++)
            {
                float bx = rx + (i % 4) * 128, by = 276 + (i / 4) * 52;
                if (u.Button(((FlashModel)i).ToString(), bx, by, 116, 42, preview == i ? Kind.Primary : Kind.Normal))
                {
                    if (a.Snd == null) continue;
                    previewStart = Clock.Now;
                    preview = i;
                    a.Snd.PlayIncoming((FlashModel)i, pan, level, flight);
                }
            }
            if (preview >= 0)
            {
                double time = Clock.Seconds(Clock.Now - previewStart);
                u.Rect(rx, 385, (float)(500 * Math.Min(time / flight, 1)), 2, Theme.Accent);
                if (time >= flight)
                {
                    if (a.Snd != null) a.Snd.PlayFlash((FlashModel)preview, pan, level, false, 1.25, s.RingVolume);
                    preview = -1;
                }
            }
            u.Text("Choose a flash to hear its approach, pop and ringing.", rx, 399, Theme.Small, Theme.Muted);
            Section(u, "Effects", rx, 451);
            Option(u, "Classic feedback", "Use simple tones for shots, countdowns and results.", ref s.ClassicSounds, rx, 505);
            Option(u, "Smoke animation", "Turn off the swirling surface while keeping the same cover.", ref s.StillSmoke, rx, 562, true);
            Option(u, "Darker flashes", "Reduce the brightness of the screen wash.", ref s.DarkFlash, rx, 619);
        }

        void ReplayPage(App a, Ui u)
        {
            AppSettings s = a.Settings;
            float x = u.X0 + 14, rx = x + 590;
            Section(u, "Playback defaults", x, 101);
            u.Text("Starting speed", x, 167, Theme.Body, Theme.Text, true);
            int speed = u.Segments(ReplayScreen.SpeedNames, s.ReplaySpeed, x + 184, 157, 316, Theme.Mid);
            if (speed != s.ReplaySpeed) { s.ReplaySpeed = speed; setDirty = true; }
            Option(u, "Loop playback", "Return to the start when a replay reaches the end.", ref s.LoopReplay, x, 233);
            Option(u, "Aim error graph", "Start with distance to the target instead of mouse speed.", ref s.ErrorGraph, x, 310);
            Option(u, "Shot markers", "Mark hits, misses and late shots on the timeline.", ref s.HideShotMarks, x, 387, true);
            Section(u, "Replay controls", rx, 101);
            string[] actions = { "Play or pause", "Previous or next attempt", "Move through the timeline", "Step by one millisecond" };
            string[] keys = { "Space", "Left / right", "Drag the graph", "Mouse wheel or ±1 ms" };
            for (int i = 0; i < actions.Length; i++)
            {
                u.TextMid(actions[i], rx, 177 + i * 58, Theme.Body, Theme.Text);
                u.TextMid(keys[i], rx + 500, 177 + i * 58, Theme.Body, Theme.Accent, true, 1);
                u.Divider(rx, 206 + i * 58, 500);
            }
            u.Para("Use the shot map in a result to pause a replay at a particular shot. The timing chart opens the full attempt.", rx, 429, 470, Theme.Body, Theme.Muted);
            u.Round(x, 536, 1090, 100, Theme.RoundPanel, Theme.Panel);
            u.Text("Reading the graph", x + 20, 553, Theme.Lead, Theme.Text, true);
            u.Text("Mouse speed shows how fast you turned. Aim error shows the angle from the crosshair to the moving target centre.", x + 20, 593, Theme.Body, Theme.Muted);
        }

        void Rebind(App a, Ui u)
        {
            int k = u.In.Scan;
            if (u.In.Escape || k == 0x1C || u.In.Pressed) binding = -1;
            else if (k > 1 && k < 0x200)
            {
                int[] keys = (int[])a.Settings.MoveKeys.Clone();
                int swap = Array.IndexOf(keys, k);
                if (swap >= 0) keys[swap] = keys[binding];
                keys[binding] = k;
                a.Settings.MoveKeys = keys;
                setDirty = true;
                binding = -1;
            }
            u.In.Escape = u.In.Enter = u.In.Space = u.In.Left = u.In.Right = false;
        }

        void MovementPage(App a, Ui u)
        {
            AppSettings s = a.Settings;
            float x = u.X0 + 14, rx = x + 590;
            Section(u, "Movement keys", x, 101);
            for (int i = 0; i < keyLabels.Length; i++)
            {
                float y = 179 + i * 58;
                u.TextMid(i == 4 && s.WalkByDefault ? "Run" : keyLabels[i], x, y, Theme.Body, Theme.Text);
                if (u.Button(binding == i ? "Press a key" : AppWindow.KeyName(s.MoveKeys[i]), x + 248, y - 20, 252, 40,
                    binding == i ? Kind.Primary : Kind.Normal)) binding = i;
            }
            u.Text(binding < 0 ? "Select a binding to change it. Keys already in use swap places." : "Press Escape to cancel.",
                x, 463, Theme.Small, binding < 0 ? Theme.Muted : Theme.Accent);
            if (u.Button("Reset keys", x, 504, 146, Theme.Mid, Kind.Normal))
            {
                s.MoveKeys = new AppSettings().MoveKeys;
                setDirty = true;
                binding = -1;
            }
            Option(u, "Walk by default", "Hold the modifier to run. Counter-strafe requires a run.", ref s.WalkByDefault, x, 593);

            Section(u, "Feedback while moving", rx, 101);
            Option(u, "Speed meter", "Show your speed and the point where shots become accurate.", ref s.SpeedMeter, rx, 165);
            Option(u, "Movement crosshair", "Open the centre gap when a moving shot would miss.", ref s.MovementCrosshair, rx, 242);
            Option(u, "Movement feedback", "Show your result after each peek and hints about running.", ref s.HideMovementHints, rx, 319, true);
            u.Round(rx, 411, 500, 207, Theme.RoundPanel, Theme.Panel);
            u.Text("When to fire", rx + 23, 433, Theme.Lead, Theme.Text, true);
            float left = rx + 24, end = left + 452, mark = left + (float)(452 * Walker.Still / Walker.Full);
            u.Rect(left, 491, mark - left, 6, Theme.Accent);
            u.Rect(mark, 491, end - mark, 6, Theme.Warn);
            u.Rect(mark - 1, 485, 2, 18, Theme.Text);
            u.Text("Ready", left, 512, Theme.Small, Theme.Accent, true);
            u.Text(Num.F(Walker.Still, 2) + " m/s", mark, 512, Theme.Small, Theme.Text, false, 0.5f);
            u.Text("Full run    5.4 m/s", end, 512, Theme.Small, Theme.Muted, false, 1);
            u.Text("Ease off the movement keys before taking your shot.", left, 550, Theme.Body, Theme.Text);
            u.Text("Walking is slower, but you still need to stop.", left, 575, Theme.Body, Theme.Muted);
        }
    }
}
