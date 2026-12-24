// Charts and the mistake markers. One axis per chart, thin lines, text in text colours, values on hover.
using System;
using System.Collections.Generic;
using AimTrainer.Core;

namespace AimTrainer.App
{
    public class Series
    {
        public string Name;
        public uint Color;
        /// <summary>NaN = no value here.</summary>
        public double[] Y;
        /// <summary>Marker shape, so a series is never told apart by colour alone.</summary>
        public FlickClass Shape;
        public Series(string name, uint color, FlickClass shape, double[] y) { Name = name; Color = color; Shape = shape; Y = y; }
    }

    public partial class Ui
    {
        public static uint ClassColor(FlickClass c)
        {
            switch (c)
            {
                case FlickClass.Overshoot: return Theme.Over;
                case FlickClass.Undershoot: return Theme.Under;
                case FlickClass.OffAxis: return Theme.OffAxis;
                default: return Theme.Clean;
            }
        }

        public static string ClassName(FlickClass c)
        {
            switch (c)
            {
                case FlickClass.Overshoot: return "Overshoot";
                case FlickClass.Undershoot: return "Undershoot";
                case FlickClass.OffAxis: return "Off to the side";
                default: return "Clean";
            }
        }

        readonly float[] shape = new float[16];

        /// <summary>Up triangle = too far, down triangle = too short, diamond = sideways, dot = clean.</summary>
        public void Marker(FlickClass k, float x, float y, float r, uint c)
        {
            if (k == FlickClass.Clean) { Circle(x, y, r * 0.85f, c); return; }
            float[] p = shape;
            if (k == FlickClass.Overshoot) { Set(p, x, y - r * 1.05f, x + r * 1.05f, y + r * 0.85f, x - r * 1.05f, y + r * 0.85f, 0, 0); Fill(p, 3, c); }
            else if (k == FlickClass.Undershoot) { Set(p, x, y + r * 1.05f, x - r * 1.05f, y - r * 0.85f, x + r * 1.05f, y - r * 0.85f, 0, 0); Fill(p, 3, c); }
            else { Set(p, x, y - r * 1.15f, x + r * 1.15f, y, x, y + r * 1.15f, x - r * 1.15f, y); Fill(p, 4, c); }
        }

        static void Set(float[] p, float a, float b, float c, float d, float e, float f, float g, float h)
        {
            p[0] = a; p[1] = b; p[2] = c; p[3] = d; p[4] = e; p[5] = f; p[6] = g; p[7] = h;
        }

        static double NiceStep(double raw)
        {
            if (!(raw > 0)) return 1;
            double p = Math.Pow(10, Math.Floor(Math.Log10(raw))), f = raw / p;
            return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 2.5 ? 2.5 : f <= 5 ? 5 : 10) * p;
        }

        float[] linePts = new float[512];

        /// <summary>
        /// Lines over runs. labels name each x position for the hover text. Values of all series share one unit.
        /// </summary>
        public void LineChart(string title, Series[] series, string[] labels, float x, float y, float w, float h,
            string unit, int decimals, bool fromZero, double maxWanted)
        {
            Text(title, x, y, Theme.Body, Theme.Text, true);
            int n = labels.Length;
            float top = y + 34, bottom = y + h - 22, left = x + 40, right = x + w - 10;
            if (series.Length > 1)
            {
                float lx = x + w;
                for (int i = series.Length - 1; i >= 0; i--)
                {
                    lx -= TextW(series[i].Name, Theme.Small, false);
                    Text(series[i].Name, lx, y + 1, Theme.Small, Theme.Muted);
                    Marker(series[i].Shape, lx - 10, y + 9.5f, 4.5f, series[i].Color);
                    lx -= 32;
                }
            }
            double min = double.MaxValue, max = double.MinValue;
            for (int s = 0; s < series.Length; s++)
                for (int i = 0; i < n; i++)
                {
                    double v = series[s].Y[i];
                    if (double.IsNaN(v)) continue;
                    if (v < min) min = v;
                    if (v > max) max = v;
                }
            if (max < min)
            {
                Rect(left, bottom, right - left, 1, Theme.Line);
                TextMid("No values yet", (left + right) / 2, (top + bottom) / 2, Theme.Small, Theme.Faint, false, 0.5f);
                return;
            }
            if (fromZero) min = 0;
            if (max - min < 1e-9) { max += Math.Max(1, Math.Abs(max) * 0.1); if (!fromZero) min -= Math.Max(1, Math.Abs(min) * 0.1); }
            double step = NiceStep((max - min) / 3);
            min = Math.Floor(min / step + 1e-9) * step;
            max = Math.Ceiling(max / step - 1e-9) * step;
            if (maxWanted > 0 && max > maxWanted) max = maxWanted;
            for (double g = min; g <= max + step * 0.01; g += step)
            {
                float gy = YAt(g, min, max, top, bottom);
                Rect(left, gy, right - left, 1, Theme.Line);
                TextMid(Num.Short(g, 2), left - 8, gy, Theme.Tiny, Theme.Faint, false, 1);
            }
            for (int s = 0; s < series.Length; s++) DrawSeries(series[s], n, min, max, left, right, top, bottom);
            if (n > 0)
            {
                Text(labels[0], left, bottom + 6, Theme.Tiny, Theme.Faint);
                if (n > 1) Text(labels[n - 1], right, bottom + 6, Theme.Tiny, Theme.Faint, false, 1);
            }
            if (n == 0 || !Over(left - 8, top - 8, right - left + 16, bottom - top + 16)) return;
            int at = n == 1 ? 0 : (int)Math.Round((In.MouseX - left) / (right - left) * (n - 1));
            at = Math.Max(0, Math.Min(n - 1, at));
            float hx = XAt(at, n, left, right);
            Rect(hx, top, 1, bottom - top, Theme.Faint);
            string[] tip = new string[series.Length + 1];
            tip[0] = labels[at];
            for (int s = 0; s < series.Length; s++)
            {
                double v = series[s].Y[at];
                if (!double.IsNaN(v)) Marker(series[s].Shape, hx, YAt(v, min, max, top, bottom), 5.5f, series[s].Color);
                string val = double.IsNaN(v) ? "no value" : Num.F(v, decimals) + unit;
                tip[s + 1] = series.Length > 1 ? series[s].Name + " " + val : val;
            }
            Tooltip(tip, hx, top);
        }

        static float XAt(int i, int n, float left, float right) { return n <= 1 ? (left + right) / 2 : left + (right - left) * i / (n - 1); }
        static float YAt(double v, double min, double max, float top, float bottom)
        {
            return bottom - (float)((Math.Max(min, Math.Min(max, v)) - min) / (max - min)) * (bottom - top);
        }

        void DrawSeries(Series s, int n, double min, double max, float left, float right, float top, float bottom)
        {
            if (linePts.Length < n * 2) linePts = new float[n * 2];
            int c = 0;
            for (int i = 0; i <= n; i++)
            {
                if (i < n && !double.IsNaN(s.Y[i]))
                {
                    linePts[c * 2] = XAt(i, n, left, right);
                    linePts[c * 2 + 1] = YAt(s.Y[i], min, max, top, bottom);
                    c++;
                    continue;
                }
                if (c > 1) Lines(linePts, c, 2, s.Color);
                c = 0;
            }
            if (n > 40) return;
            for (int i = 0; i < n; i++)
            {
                if (double.IsNaN(s.Y[i])) continue;
                float px = XAt(i, n, left, right), py = YAt(s.Y[i], min, max, top, bottom);
                Marker(s.Shape, px, py, n > 20 ? 4 : 5, s.Color);
            }
        }

        // Tooltips are kept until the end of the frame so nothing is drawn over them.
        string[] tipLines;
        float tipX, tipY;

        public void Tooltip(string[] lines, float x, float y) { tipLines = lines; tipX = x; tipY = y; }

        public void DrawTooltip()
        {
            if (tipLines == null) return;
            float w = 0;
            for (int i = 0; i < tipLines.Length; i++) w = Math.Max(w, TextW(tipLines[i], Theme.Small, i > 0));
            w += 24;
            float h = tipLines.Length * 19 + 15, x = tipX + 14, y = Math.Max(8, Math.Min(H - h - 8, tipY));
            if (x + w > W - 8) x = tipX - 14 - w;
            Border(x, y, w, h, Theme.RoundInner, Theme.Faint, Theme.Raised);
            for (int i = 0; i < tipLines.Length; i++) Text(tipLines[i], x + 12, y + 7 + i * 19, Theme.Small, i > 0 ? Theme.Text : Theme.Muted, i > 0);
            tipLines = null;
        }

        /// <summary>Overshoot / clean / undershoot / off-axis shares, 0..100, as one bar with a labelled legend.</summary>
        public void ShareBar(float over, float clean, float under, float off, float x, float y, float w)
        {
            // In the order of the movement: too short, on target, too far, sideways.
            float[] v = { under, clean, over, off };
            FlickClass[] k = { FlickClass.Undershoot, FlickClass.Clean, FlickClass.Overshoot, FlickClass.OffAxis };
            float sum = under + clean + over + off;
            if (sum <= 0) { Round(x, y, w, 18, 4, Theme.Raised); Text("No flicks to judge", x, y + 28, Theme.Small, Theme.Faint); return; }
            float cx = x;
            for (int i = 0; i < 4; i++)
            {
                float cw = w * v[i] / sum;
                if (cw >= 3) Round(cx, y, cw - 2, 18, 4, ClassColor(k[i]));
                cx += cw;
            }
            float lx = x, colW = w / 4;
            for (int i = 0; i < 4; i++)
            {
                Marker(k[i], lx + 6, y + 40, 5.5f, ClassColor(k[i]));
                TextMid(Num.F(v[i] / sum * 100, 0) + "%", lx + 18, y + 40, Theme.Body, Theme.Text, true);
                Text(ClassName(k[i]), lx + 18, y + 51, Theme.Small, Theme.Muted);
                lx += colW;
            }
        }

        /// <summary>
        /// Which directions go wrong: eight spokes, length = share of flicks that missed the first time, split into too
        /// far (outer, orange) and the rest. counts/over/under/off are per direction, starting right, counter-clockwise.
        /// </summary>
        public void DirectionChart(int[] counts, int[] over, int[] under, int[] off, float cx, float cy, float radius)
        {
            float inner = radius * 0.16f;
            float[] rings = { 0.5f, 1f };
            for (int i = 0; i < rings.Length; i++) Ring(cx, cy, inner + (radius - inner) * rings[i], 1, Theme.Line);
            // Between two spokes, where no bar can cover it
            float half = inner + (radius - inner) * 0.5f;
            TextMid("50%", cx + half * 0.383f, cy - half * 0.924f - 8, Theme.Tiny, Theme.Faint, false, 0.5f);
            string[] names = { "Right", "Up right", "Up", "Up left", "Left", "Down left", "Down", "Down right" };
            for (int d = 0; d < 8; d++)
            {
                double a = d * Math.PI / 4;
                float dx = (float)Math.Cos(a), dy = -(float)Math.Sin(a);
                float r = inner;
                Line(cx + dx * inner, cy + dy * inner, cx + dx * radius, cy + dy * radius, 1, Theme.Line);
                if (counts[d] > 0)
                {
                    r = Spoke(cx, cy, dx, dy, r, radius - inner, under[d] / (float)counts[d], FlickClass.Undershoot);
                    r = Spoke(cx, cy, dx, dy, r, radius - inner, over[d] / (float)counts[d], FlickClass.Overshoot);
                    r = Spoke(cx, cy, dx, dy, r, radius - inner, off[d] / (float)counts[d], FlickClass.OffAxis);
                }
                float tx = cx + dx * (radius + 10), ty = cy + dy * (radius + 12);
                TextMid(names[d], tx, ty, Theme.Tiny, counts[d] > 0 ? Theme.Muted : Theme.Faint, false, dx > 0.3f ? 0 : dx < -0.3f ? 1 : 0.5f);
                float mx = In.MouseX - cx, my = In.MouseY - cy;
                double dist = Math.Sqrt(mx * mx + my * my);
                if (dist < radius && dist > 4 && (mx * dx + my * dy) / dist > Math.Cos(Math.PI / 8) && Over(cx - radius, cy - radius, radius * 2, radius * 2))
                {
                    Tooltip(counts[d] == 0 ? new string[] { names[d], "No flicks yet" } : new string[] { names[d] + ", " + Num.Count(counts[d], "flick", "flicks"),
                        "Too far " + Pct(over[d], counts[d]), "Too short " + Pct(under[d], counts[d]), "Sideways " + Pct(off[d], counts[d]) }, In.MouseX, In.MouseY - 40);
                }
            }
            Circle(cx, cy, 3, Theme.Muted);
        }

        static string Pct(int n, int of) { return of <= 0 ? "0%" : Num.F(100.0 * n / of, 0) + "%"; }

        float Spoke(float cx, float cy, float dx, float dy, float r, float full, float share, FlickClass k)
        {
            float len = full * share;
            if (len < 0.5f) return r;
            float end = r + Math.Max(1, len - 1.5f);
            Line(cx + dx * r, cy + dy * r, cx + dx * end, cy + dy * end, 11, ClassColor(k));
            if (len > 16) Marker(k, cx + dx * (r + end) / 2, cy + dy * (r + end) / 2, 3, Theme.Bg);
            return r + len;
        }

        /// <summary>Horizontal bars with a name on the left and a value on the right. values 0..max.</summary>
        public void Bars(string[] names, double[] values, string[] shown, double max, uint color, float x, float y, float w, float rowH, float nameW)
        {
            for (int i = 0; i < names.Length; i++)
            {
                float cy = y + rowH * i + rowH / 2, bx = x + nameW, bw = w - nameW - 52;
                TextMid(Fit(names[i], nameW - 8, Theme.Body), x, cy, Theme.Body, Theme.Muted);
                Round(bx, cy - 4, bw, 8, 3, Theme.Raised);
                if (!double.IsNaN(values[i]) && values[i] > 0) Round(bx, cy - 4, Math.Max(6, (float)Math.Min(1, values[i] / max) * bw), 8, 3, color);
                TextMid(shown[i], x + w, cy, Theme.Body, double.IsNaN(values[i]) ? Theme.Faint : Theme.Text, false, 1);
            }
        }
    }
}
