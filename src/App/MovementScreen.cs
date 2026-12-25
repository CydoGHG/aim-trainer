// How the hand moves: the typical way from the start to the target, its bend in every direction, and the speed on the way.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public sealed class MovementScreen : Screen
    {
        const int Runs = 10;

        /// <summary>One of the two things to look at, such as this run or the last ten.</summary>
        sealed class Look
        {
            public MovementResult Result;
            public int Runs;
            public string[] Labels = new string[0];
            public double[] Bend = new double[0], Spread = new double[0];
        }

        readonly string drill;
        readonly RunRecord record;
        readonly RunAnalysis analysis;
        readonly Action back;
        readonly Look[] looks = new Look[2];
        int shown, direction = -1, asked;
        bool failed;

        /// <summary>From a result: that run, or the last runs of its drill.</summary>
        public MovementScreen(RunRecord r, RunAnalysis a, Action back) { drill = r.ScenarioId; record = r; analysis = a; this.back = back; }
        /// <summary>From Progress: the last runs of a drill, or of all drills with flicks.</summary>
        public MovementScreen(string drill, Action back) { this.drill = drill; this.back = back; }

        /// <summary>For pictures and tests.</summary>
        public void Pick(int look, int dir) { shown = look; direction = dir; }
        public bool Ready { get { return looks[0] != null && looks[1] != null; } }

        public override void Enter(App a)
        {
            if (Ready) return;
            int ticket = ++asked;
            List<RunSummary> own = Last(a.P.History, drill), all = record == null ? Last(a.P.History, null) : null;
            a.Work.Post(delegate
            {
                Dictionary<string, MoveRun> read = new Dictionary<string, MoveRun>();
                if (record != null && record.Id != null) read[record.Id] = Movement.Read(record, analysis);
                Look last = Sum(Read(a, own, read), false);
                if (record == null) return new Look[] { last, Sum(Read(a, all, read), true) };
                Look one = new Look();
                one.Runs = 1;
                one.Result = Movement.Analyze(new MoveRun[] { record.Id != null ? read[record.Id] : Movement.Read(record, analysis) });
                one.Labels = last.Labels; one.Bend = last.Bend; one.Spread = last.Spread;
                return new Look[] { one, last };
            }, delegate(object o, Exception e)
            {
                if (ticket != asked) return;
                if (e != null) { failed = true; Program.Log(a, e); return; }
                Look[] l = (Look[])o;
                looks[0] = l[0]; looks[1] = l[1];
            });
        }

        static List<RunSummary> Last(List<RunSummary> history, string id)
        {
            List<RunSummary> l = new List<RunSummary>();
            for (int i = history.Count - 1; i >= 0 && l.Count < Runs; i--)
            {
                RunSummary s = history[i];
                if (s.Mode != "warmup" && (id != null ? s.ScenarioId == id : Movement.Fits(s.ScenarioId))) l.Insert(0, s);
            }
            return l;
        }

        static List<MoveRun> Read(App a, List<RunSummary> list, Dictionary<string, MoveRun> read)
        {
            List<MoveRun> l = new List<MoveRun>();
            foreach (RunSummary s in list)
            {
                if (s.RunId == null) continue;
                MoveRun m;
                if (!read.TryGetValue(s.RunId, out m))
                {
                    RunRecord r = a.Data.LoadRun(s.RunId);
                    read[s.RunId] = m = r == null ? null : Movement.Read(r, Analyzer.Analyze(r));
                }
                if (m != null) l.Add(m);
            }
            return l;
        }

        static Look Sum(List<MoveRun> runs, bool mixed)
        {
            Look k = new Look();
            k.Runs = runs.Count;
            k.Result = Movement.Analyze(runs);
            k.Labels = new string[runs.Count]; k.Bend = new double[runs.Count]; k.Spread = new double[runs.Count];
            for (int i = 0; i < runs.Count; i++)
            {
                MovementResult r = Movement.Analyze(new MoveRun[] { runs[i] });
                k.Labels[i] = Num.Date(runs[i].When) + (mixed ? ", " + Scenarios.Get(runs[i].ScenarioId).Name : "");
                k.Bend[i] = r.Enough ? 100 * r.Bend : double.NaN;
                k.Spread[i] = r.Enough && r.Spread > 0 ? 100 * r.Spread : double.NaN;
            }
            return k;
        }

        // ---- drawing ----

        const float Left = 740;

        public override void Draw(App a, Ui u)
        {
            float x = u.X0, right = x + Ui.ContentW;
            ScenarioInfo info = Scenarios.Get(drill);
            if (u.Header("Movement", info.Name)) { back(); return; }
            string[] names = record != null ? new string[] { "This run", "Last 10 runs" } : new string[] { "This drill", "All drills" };
            int pick = u.Segments(names, shown, x, 84, 240, Theme.Low);
            if (pick != shown) { shown = pick; direction = -1; }
            if (failed) { u.Text("These runs could not be read.", x, 170, Theme.Lead, Theme.Text); return; }
            Look k = looks[shown];
            if (k == null) { u.Text("Looking at every movement", x, 170, Theme.Lead, Theme.Muted); return; }
            MovementResult r = k.Result;
            if (!r.Enough) { Few(a, u, info, r, x); return; }

            u.TextMid(Num.Count(r.Count, "flick", "flicks") + " in " + Num.Count(k.Runs, "run", "runs"), x + 256, 100, Theme.Small, Theme.Muted);
            int off = r.Moving + r.Other;
            if (off > 0) u.TextMid(off + " left out: shot in passing, given up, too short" + (r.Moving > 0 ? " or moving target" : ""), right, 100, Theme.Small, Theme.Faint, false, 1);
            Way(u, r, x, 132, Left);
            if (Said(a, u, r, x, 340, Left)) return;
            SpeedShape(u, r, x, u.H - 214, 340);
            Trend(u, k, x + 390, u.H - 214, 350);
            Rose(u, r, x + 800, 132, 320);
            Numbers(u, r, x + 800, 380, 320);
        }

        void Few(App a, Ui u, ScenarioInfo info, MovementResult r, float x)
        {
            string head, text;
            bool all = record == null && shown == 1;
            if (info.IsTracking && !all)
            {
                head = "This page is about flicks";
                text = "In this drill you follow a target. The movement of following is not analysed here yet; its lag and tremble are on the result and in Progress.";
            }
            else if (r.Moving > r.Count && !all)
            {
                head = "The targets move here";
                text = "Your hand has to bend its way when the target walks off, so these flicks say nothing about your own curve. They are left out.";
            }
            else if (!Movement.Fits(info.Id) && !all)
            {
                head = "No flicks to look at in this drill";
                text = "This page needs flicks to single targets that stand still.";
            }
            else
            {
                head = "Not enough flicks yet";
                text = (r.Count == 0 ? "None" : "Only " + r.Count) + " can be used so far. From " + Movement.Least + " on you see your typical way to the target, and the more there are, the surer it gets.";
            }
            u.Text(head, x, 170, Theme.Title, Theme.Text, true);
            float y = 212 + u.Para(text, x, 212, 620, Theme.Body, Theme.Muted) + 24;
            ScenarioInfo to = Movement.Fits(info.Id) ? info : Scenarios.Get("wide_flick");
            if (u.Button("Start " + to.Name, x, y, u.TextW("Start " + to.Name, Theme.Lead, true) + 56, Theme.Big, Kind.Primary)) Flows.Drill(a, to.Id, null);
        }

        static readonly string[] Names = { "to the right", "to the upper right", "straight up", "to the upper left", "to the left", "to the lower left", "straight down", "to the lower right" };

        /// <summary>The typical way in its true proportions: as high as it is wide.</summary>
        void Way(Ui u, MovementResult r, float x, float y, float w)
        {
            MoveGroup g = direction >= 0 ? r.Directions[direction] : r.All;
            u.Text("Your typical way to the target", x, y, Theme.Lead, Theme.Text, true);
            string of = direction >= 0 ? "Flicks " + Names[direction] : g.Upright ? "Flicks up and down" : "Flicks to all sides";
            of += ", " + Num.Count(g.Count, "flick", "flicks");
            if (direction >= 0)
            {
                u.Text(of, x, y + 25, Theme.Small, Theme.Muted);
                if (u.Link("Show all", x + u.TextW(of, Theme.Small, false) + 16, y + 25, Theme.Small, Theme.Accent)) { direction = -1; return; }
            }
            else u.Text(of + (g.Upright ? ". Turned so that they run to the right." : ". Those to the left are mirrored; straight up and down is left out."), x, y + 25, Theme.Small, Theme.Muted);

            if (g.Mid == null) { u.TextMid("Too few flicks in this direction", x + w / 2, y + 120, Theme.Body, Theme.Faint, false, 0.5f); return; }
            // Always in true proportions: a large bend makes the whole picture smaller instead of flat at the top.
            const float room = 96;
            float up = 0.02f, down = 0.02f;
            for (int i = 0; i < Movement.Points; i++) if (!float.IsNaN(g.Hi[i])) { up = Math.Max(up, g.Hi[i]); down = Math.Max(down, -g.Lo[i]); }
            float x0 = x + 24, len = Math.Min(w - 84, room / (up + down)), x1 = x0 + len, cy = y + (g.Bow > 0 ? 68 : 84) + (room - (up + down) * len) / 2 + up * len;
            float px = 1 / u.S;
            for (float at = x0; at < x1; at += px)
            {
                float lo = At(g.Lo, (at - x0) / len), hi = At(g.Hi, (at - x0) / len);
                if (float.IsNaN(lo) || float.IsNaN(hi)) continue;
                float top = cy - hi * len, bottom = cy - lo * len;
                if (bottom > top) u.Rect(at, top, px, bottom - top, Theme.Alpha(Theme.Accent, 0.2f));
            }
            for (float at = x0; at < x1 - 6; at += 12) u.Rect(at, cy - 0.5f, 6, 1, Theme.Faint);
            int n = 0;
            for (int i = 0; i < Movement.Points; i++)
            {
                if (float.IsNaN(g.Mid[i])) break;
                pts[n * 2] = x0 + len * i / (Movement.Points - 1);
                pts[n * 2 + 1] = cy - g.Mid[i] * len;
                n++;
            }
            if (n > 1) u.Lines(pts, n, 2.5f, Theme.Accent);
            u.Circle(x0, cy, 5, Theme.Text);
            u.Ring(x1, cy, 12, 2, Theme.Text);
            u.TextMid("Start", x0, cy + (g.Bow > 0 ? 22 : -22), Theme.Small, Theme.Muted, false, 0.5f);
            u.TextMid("Target", x1, cy + (g.Bow > 0 ? 28 : -28), Theme.Small, Theme.Muted, false, 0.5f);
            if (g.Clear)
            {
                float bx = x0 + len * (float)g.BowAt, by = cy - At(g.Mid, (float)g.BowAt) * len, edge = g.Bow > 0 ? cy - At(g.Hi, (float)g.BowAt) * len - 12 : cy - At(g.Lo, (float)g.BowAt) * len + 12;
                u.Rect(bx - 0.5f, Math.Min(cy, by), 1, Math.Abs(by - cy), Theme.Text);
                u.TextMid(Percent(Math.Abs(g.Bow)) + " " + Movement.Side(g.Bow, g.Upright), bx, edge, Theme.Body, Theme.Text, true, 0.5f);
            }
            // What the picture means, beside the title
            float lx = x + w - 250;
            u.Rect(lx, y + 10, 18, 2.5f, Theme.Accent);
            u.TextMid("typical way", lx + 25, y + 11, Theme.Tiny, Theme.Muted);
            u.Rect(lx + 103, y + 5, 18, 12, Theme.Alpha(Theme.Accent, 0.2f));
            u.TextMid("middle half of all ways", x + w, y + 11, Theme.Tiny, Theme.Muted, false, 1);
            string first = Math.Abs(g.StartDeg) < 3 ? "Sets off straight at the target" : "Sets off " + Num.F(Math.Abs(g.StartDeg), 0) + "\u00B0 "
                + (g.Upright ? (g.StartDeg > 0 ? "too far right" : "too far left") : g.StartDeg > 0 ? "too high" : "too low");
            u.Text(first, x + w, y + 25, Theme.Small, Theme.Muted, false, 1);
        }

        readonly float[] pts = new float[2 * Movement.Points];

        static float At(float[] v, float share)
        {
            float q = Math.Max(0, Math.Min(1, share)) * (Movement.Points - 1);
            int i = Math.Min(Movement.Points - 2, (int)q);
            return v[i] + (v[i + 1] - v[i]) * (q - i);
        }

        static string Percent(double share) { return Num.F(100 * share, 0) + "%"; }

        /// <summary>The findings. True when a drill was started.</summary>
        bool Said(App a, Ui u, MovementResult r, float x, float y, float w)
        {
            u.Divider(x, y, w);
            y += 10;
            if (r.Findings.Count == 0)
            {
                u.Text("No clear bend", x, y, Theme.Body, Theme.Text, true);
                u.Para("Some flicks bend a little, but not to one side more than chance would do. Nothing to change here.", x, y + 24, w, Theme.Body, Theme.Muted);
                return false;
            }
            float end = u.H - 220;
            for (int i = 0; i < r.Findings.Count; i++)
            {
                MoveFinding f = r.Findings[i];
                float tw = f.Costs ? w - 190 : w, h = Math.Max(f.Costs ? 48 : 0, 23 + u.ParaH(f.Detail, tw, Theme.Body));
                if (y + h > end) break;
                u.Text(f.Title, x, y, Theme.Body, Theme.Text, true);
                u.Para(f.Detail, x, y + 23, tw, Theme.Body, Theme.Muted);
                if (f.Costs && u.Button(Scenarios.Get(f.TrainScenarioId).Name, x + w - 170, y + 4, 170, Theme.Mid, i == 0 ? Kind.Primary : Kind.Normal)) { Flows.Drill(a, f.TrainScenarioId, null); return true; }
                y += h + 6;
            }
            return false;
        }

        /// <summary>Speed of the first movement over time, as a share of each flick's own top speed.</summary>
        void SpeedShape(Ui u, MovementResult r, float x, float y, float w)
        {
            u.Text("Speed on the way", x, y, Theme.Body, Theme.Text, true);
            float left = x + 40, right = x + w - 10, top = y + 34, bottom = y + 168;
            for (int i = 0; i <= 2; i++)
            {
                float gy = bottom - (bottom - top) * i / 2;
                u.Rect(left, gy, right - left, 1, Theme.Line);
                u.TextMid(50 * i + "%", left - 8, gy, Theme.Tiny, Theme.Faint, false, 1);
            }
            float px = 1 / u.S;
            for (float at = left; at < right; at += px)
            {
                float s = (at - left) / (right - left), lo = At(r.SpeedLo, s) * (bottom - top), hi = At(r.SpeedHi, s) * (bottom - top);
                u.Rect(at, bottom - hi, px, hi - lo, Theme.Alpha(Theme.Accent, 0.2f));
            }
            for (int i = 0; i < Movement.Points; i++)
            {
                pts[i * 2] = left + (right - left) * i / (Movement.Points - 1);
                pts[i * 2 + 1] = bottom - r.Speed[i] * (bottom - top);
            }
            u.Lines(pts, Movement.Points, 2, Theme.Accent);
            double all = r.UpMs + r.DownMs;
            float peak = left + (right - left) * (float)(r.UpMs / all);
            u.Rect(peak, top, 1, bottom - top, Theme.Faint);
            u.Text("0 ms", left, bottom + 6, Theme.Tiny, Theme.Faint);
            u.Text("top speed at " + Num.F(r.UpMs, 0), peak, bottom + 6, Theme.Tiny, Theme.Muted, false, 0.5f);
            u.Text(Num.F(all, 0) + " ms", right, bottom + 6, Theme.Tiny, Theme.Faint, false, 1);
            if (u.Over(left, top, right - left, bottom - top))
            {
                float s = (u.In.MouseX - left) / (right - left);
                u.Tooltip(new string[] { Num.F(s * all, 0) + " ms", Percent(At(r.Speed, s)) + " of top speed" }, u.In.MouseX, top);
            }
        }

        void Trend(Ui u, Look k, float x, float y, float w)
        {
            int n = 0;
            foreach (double v in k.Bend) if (!double.IsNaN(v)) n++;
            if (n < 2)
            {
                u.Text("From run to run", x, y, Theme.Body, Theme.Text, true);
                u.Para("With a second run you see here whether your way gets straighter and more even.", x, y + 34, w, Theme.Body, Theme.Faint);
                return;
            }
            u.LineChart("From run to run, %", new Series[] {
                new Series("Bend", Theme.Accent, FlickClass.Clean, k.Bend),
                new Series("Unevenness", Theme.Under, FlickClass.OffAxis, k.Spread) }, k.Labels, x, y, w, 190, "%", 1, true, 0);
        }

        /// <summary>The typical way in each direction, as it looks on the screen. A click shows it large.</summary>
        void Rose(Ui u, MovementResult r, float x, float y, float w)
        {
            u.Text("In every direction", x, y, Theme.Body, Theme.Text, true);
            u.Text("Click one to see it large", x + w, y + 2, Theme.Tiny, Theme.Faint, false, 1);
            float cx = x + w / 2, cy = y + 128, inner = 12, len = 74;
            string[] names = { "Right", "Up right", "Up", "Up left", "Left", "Down left", "Down", "Down right" };
            int over = -1;
            float mx = u.In.MouseX - cx, my = u.In.MouseY - cy;
            double dist = Math.Sqrt(mx * mx + my * my);
            if (dist > 8 && dist < inner + len + 26 && u.Over(cx - 130, cy - 110, 260, 220))
                over = ((int)Math.Floor((Math.Atan2(-my, mx) / Math.PI * 180 + 382.5) / 45)) % 8;
            for (int d = 0; d < 8; d++)
            {
                MoveGroup g = r.Directions[d];
                double an = d * Math.PI / 4;
                float ux = (float)Math.Cos(an), uy = -(float)Math.Sin(an);
                float x0 = cx + ux * inner, y0 = cy + uy * inner;
                u.Line(x0, y0, x0 + ux * len, y0 + uy * len, 1, Theme.Line);
                if (g.Mid != null)
                {
                    // Up on the screen, or to the right for the two upright ones
                    float nx = uy, ny = -ux;
                    if (d == 2 || d == 6 ? nx < 0 : ny > 0) { nx = -nx; ny = -ny; }
                    int n = 0;
                    for (int i = 0; i < Movement.Points && !float.IsNaN(g.Mid[i]); i += 4, n++)
                    {
                        float s = len * i / (Movement.Points - 1), h = Math.Max(-0.25f, Math.Min(0.25f, g.Mid[i])) * len;
                        pts[n * 2] = x0 + ux * s + nx * h; pts[n * 2 + 1] = y0 + uy * s + ny * h;
                    }
                    if (n > 1) u.Lines(pts, n, d == direction ? 3 : 2, g.Clear || d == direction ? Theme.Accent : d == over ? Theme.Text : Theme.Muted);
                }
                float tx = cx + ux * (inner + len + 12), ty = cy + uy * (inner + len + 13);
                u.TextMid(names[d], tx, ty, Theme.Tiny, d == direction ? Theme.Accent : d == over ? Theme.Text : g.Mid != null ? Theme.Muted : Theme.Faint, false, ux > 0.3f ? 0 : ux < -0.3f ? 1 : 0.5f);
            }
            if (over < 0) return;
            MoveGroup o = r.Directions[over];
            u.Tooltip(o.Mid == null ? new string[] { names[over], Num.Count(o.Count, "flick", "flicks") + ", too few" }
                : new string[] { names[over] + ", " + Num.Count(o.Count, "flick", "flicks"), o.Clear ? "bows " + Percent(Math.Abs(o.Bow)) + " " + Movement.Side(o.Bow, o.Upright) : "no clear bend" }, u.In.MouseX, u.In.MouseY - 40);
            if (u.In.Pressed) direction = over == direction ? -1 : over;
        }

        static void Numbers(Ui u, MovementResult r, float x, float y, float w)
        {
            string[] n = { "Bend", "Way travelled", "Speeding up", "Speed peaks", "Stops before the target", "Unevenness" };
            string[] v = { Percent(r.Bend), "+" + Percent(r.Length - 1), Num.F(r.UpMs, 0) + " ms", Num.F(r.Peaks, 1), Percent(r.PauseShare), Num.F(100 * r.Spread, 1) + "%" };
            string[] t =
            {
                "away from the straight line, to either side",
                "longer than straight, " + Percent(r.CorrectionShare) + " of it corrections",
                "then " + Num.F(r.DownMs, 0) + " ms to slow down",
                "per flick; 1 is one smooth movement",
                r.PauseShare > 0 ? "of flicks, for about " + Num.F(r.PauseMs, 0) + " ms" : "of flicks; you never stand still halfway",
                "how far a flick is from your usual way"
            };
            float row = (u.H - 24 - y) / n.Length;
            for (int i = 0; i < n.Length; i++, y += row)
            {
                u.Divider(x, y, w);
                u.TextMid(n[i], x, y + 16, Theme.Body, Theme.Text);
                u.TextMid(u.Fit(t[i], w - 4, Theme.Small), x, y + 36, Theme.Small, Theme.Faint);
                u.TextMid(v[i], x + w, y + 16, Theme.Lead, Theme.Text, true, 1);
            }
        }
    }
}
