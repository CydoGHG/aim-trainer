// Choosing the keys to walk with: on the start panel of walking drills and in the settings.
using System;
using AimTrainer.Core;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    public sealed class MoveKeyRow
    {
        const float KeyW = 92, SlimW = 84;
        static readonly string[] names = { "Left", "Right", "Ahead", "Back" };
        int waiting = -1;
        internal bool Waiting { get { return waiting >= 0; } }
        internal void Cancel() { waiting = -1; }
        int[] shown;
        bool four;
        readonly string[] texts = new string[names.Length];

        /// <summary>One button for each key, ending at right. all: also ahead and back, for the drill with rooms. Escape stops waiting for a key.</summary>
        public void Draw(App a, Ui u, float x, float cy, float right, bool all)
        {
            int[] keys = a.Settings.MoveKeys;
            int count = all ? 4 : 2;
            float keyW = all ? SlimW : KeyW;
            if (all != four) { four = all; shown = null; waiting = -1; }
            u.TextMid("Move with", x, cy, Theme.Body, Theme.Text);
            if (waiting >= 0)
            {
                int scan = u.In.Scan;
                if (u.In.Escape || scan == 0x1C || u.In.Pressed) waiting = -1;
                else if (scan > 1)
                {
                    // A key that is already in use changes places with this one
                    int other = Array.IndexOf(keys, scan);
                    int[] now = (int[])keys.Clone();
                    if (other >= 0) now[other] = keys[waiting];
                    now[waiting] = scan;
                    a.Settings.MoveKeys = keys = now;
                    a.SaveSettings();
                    waiting = -1;
                }
                // The key belongs to this row, not to the page around it
                u.In.Escape = u.In.Enter = u.In.Space = u.In.Left = u.In.Right = false;
            }
            if (shown != keys)
            {
                shown = keys;
                for (int i = 0; i < count; i++) texts[i] = names[i] + ":  " + u.Fit(AppWindow.KeyName(keys[i]), KeyW - 58, Theme.Body);
            }
            float at = right - count * keyW - (count - 1) * 8;
            // Four buttons leave no room for the hint
            if (!all || waiting >= 0) u.TextMid(waiting >= 0 ? "Press a key" : "click to change", at - 12, cy, Theme.Small, waiting >= 0 ? Theme.Accent : Theme.Faint, false, 1);
            for (int i = 0; i < count; i++, at += keyW + 8)
                if (u.Button(waiting == i ? "..." : texts[i], at, cy - 16, keyW, Theme.Low, Kind.Normal)) waiting = i;
        }
    }
}
