// The app's own small immediate-mode UI. All coordinates are "virtual": the window is always 720 units high (or 1280
// wide, whichever is tighter), so every screen scales from 1280x720 to 4K without its own code.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    /// <summary>
    /// Menu colours, text sizes, corners and heights. Theme changes leave the meaning of the
    /// three labelled mistake colours and the player's own target colours intact. Colours are 0xAARRGGBB.
    /// </summary>
    public static partial class Theme
    {
        // Greys, dark to light
        public static uint Bg = 0xFF0C1114;
        public static uint Panel = 0xFF13191C;
        public static uint Raised = 0xFF1D2327;
        public static uint Hover = 0xFF272E33;
        public static uint Line = 0xFF252B2F;
        public static uint Faint = 0xFF7E888E;
        public static uint Muted = 0xFFA3ACB2;
        public const uint Text = 0xFFEAEDF0;
        /// <summary>Behind something modal.</summary>
        public const uint Shade = 0xA0070A0C;
        public const uint Dark = 0xF205080A;            // around the scope
        public const uint Tint = 0x26EAEDF0;            // see-through light grey

        // The practice room, in the same hue
        public const uint Floor = 0xFF1A2125; // Floor, Wall and Grid: same distance between red, green and blue, see Draw3D
        public const uint Wall = 0xFF131A1E;
        public const uint Grid = 0x70474E52;
        public const uint Cover = 0xFF2C363D;
        public const uint Smoke = 0xFF4A555C;

        /// <summary>A target that does not want to be shot yet: clearly there, clearly not teal.</summary>
        public const uint Waiting = 0xFF6B757B;
        /// <summary>Flash timeline marker, default wash and darker setting.</summary>
        public const uint Orb = 0xFFFFB46F, FlashLight = 0xFFFFF6E8, FlashDark = 0xFF353D43;

        public static uint Accent = 0xFF47CBA8;
        public static uint AccentHover = 0xFF70DBBC;
        public static uint OnAccent = 0xFF022018;
        public const uint Warn = 0xFFE6B865;

        public const uint Over = 0xFFE7885D;
        public const uint Under = 0xFF60AAF3;
        public const uint OffAxis = 0xFFD285CB;
        public const uint Clean = 0xFFCAD2D8;

        // Text sizes
        public const float Tiny = 12, Small = 13, Body = 15, Lead = 17, Title = 24, Hero = 36, Score = 52;
        // Corners: things inside a control, controls, panels
        public const float RoundInner = 6, RoundControl = 8, RoundPanel = 12;
        // Heights of buttons and fields
        public const float Low = 32, Mid = 40, Big = 48;

        public static uint Mix(uint a, uint b, float f)
        {
            uint c = 0;
            for (int s = 0; s < 32; s += 8)
            {
                float x = (a >> s) & 255, y = (b >> s) & 255;
                c |= (uint)(x + (y - x) * f + 0.5f) << s;
            }
            return c;
        }

        public static uint Alpha(uint c, float a)
        {
            if (a < 0) a = 0; if (a > 1) a = 1;
            return (c & 0xFFFFFFu) | ((uint)((c >> 24) * a) << 24);
        }

        public static uint FromHex(string s, uint fallback)
        {
            uint v;
            if (s == null || s.Length != 7 || s[0] != '#') return fallback;
            if (!uint.TryParse(s.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return fallback;
            return 0xFF000000u | v;
        }

        public static string ToHex(uint c) { return "#" + (c & 0xFFFFFFu).ToString("X6", CultureInfo.InvariantCulture); }
    }

    /// <summary>What the player did since the last frame. Positions are virtual units.</summary>
    public class UiInput
    {
        public float MouseX = -1000, MouseY = -1000;
        public bool Pressed, Released, Down;
        /// <summary>Notches, away from the player positive.</summary>
        public float Wheel;
        public readonly StringBuilder Typed = new StringBuilder();
        public bool Backspace, Enter, Escape, Tab, Left, Right, Space, Paste;
        public bool Up, DownArrow, Find, Search, SelectAll, PreviousTab, NextTab, Bookmark;
        public int Destination;
        /// <summary>The key pressed since the last frame, see KeyEvent.Scan; 0 = none.</summary>
        public int Scan;

        public void ClearEdges()
        {
            Pressed = Released = Backspace = Enter = Escape = Tab = Left = Right = Space = Paste = false;
            Up = DownArrow = Find = Search = SelectAll = PreviousTab = NextTab = Bookmark = false;
            Destination = 0;
            Wheel = 0;
            Scan = 0;
            Typed.Length = 0;
        }
    }

    public enum Kind { Primary, Normal, Quiet }

    public static class Num
    {
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Accepts a decimal comma as well as a point.</summary>
        public static bool TryParse(string s, out double v)
        {
            v = 0;
            if (string.IsNullOrEmpty(s)) return false;
            if (!double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, Inv, out v)) return false;
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        public static string F(double v, int decimals)
        {
            string s = v.ToString("F" + decimals, Inv);
            // No "-0" or "-0.0".
            if (s.Length > 1 && s[0] == '-' && s.Trim('-', '0', '.').Length == 0) s = s.Substring(1);
            return s;
        }

        /// <summary>At most this many decimals, without trailing zeros.</summary>
        public static string Short(double v, int decimals)
        {
            string s = F(v, decimals);
            if (s.IndexOf('.') >= 0) s = s.TrimEnd('0').TrimEnd('.');
            return s;
        }

        public static string Score(double v) { return Math.Round(v).ToString("#,0", Inv).Replace(',', ' '); }

        public static string Count(int n, string one, string many) { return n.ToString(Inv) + " " + (n == 1 ? one : many); }

        public static string Ago(DateTime utc, DateTime nowUtc)
        {
            double d = (nowUtc - utc).TotalDays;
            if (d < 0.75 / 24) return "just now";
            if (d < 1) return Count((int)Math.Max(1, Math.Round(d * 24)), "hour ago", "hours ago");
            if (d < 1.75) return "yesterday";
            if (d < 30) return Count((int)Math.Round(d), "day ago", "days ago");
            return Date(utc);
        }

        public static string Date(DateTime utc) { return utc.ToLocalTime().ToString("d MMM yyyy", Inv); }
    }

    public partial class Ui
    {
        public Draw2D D;
        public float S = 1;
        public float W = 1280, H = 720;
        public UiInput In = new UiInput();
        /// <summary>Seconds, for the caret and small animations.</summary>
        public double Time;

        string focus, selectAll;
        string activeDrag;
        float scrollRight, scrollTop, scrollGrip;
        readonly List<string> fields = new List<string>();
        readonly List<string> lastFields = new List<string>();
        bool blocked;

        /// <summary>Centre column used by most screens.</summary>
        public float X0 { get { return (W - ContentW) / 2; } }
        public const float ContentW = 1120;

        public static float ScaleFor(int w, int h) { return Math.Min(w / 1280f, h / 720f); }

        public void Begin(int pixelW, int pixelH)
        {
            S = ScaleFor(pixelW, pixelH);
            W = pixelW / S;
            H = pixelH / S;
            fields.Clear();
            blocked = false;
        }

        public void End()
        {
            if (In.Tab && fields.Count > 0)
            {
                int i = focus == null ? -1 : fields.IndexOf(focus);
                focus = fields[(i + 1) % fields.Count];
            }
            if (focus != null && !fields.Contains(focus)) focus = null;
            if (selectAll != focus) selectAll = null;
            if (!In.Down) activeDrag = null;
        }

        public void Focus(string id) { if (focus != id) selectAll = null; focus = id; }
        public bool HasFocus { get { return focus != null; } }
        public bool Focused(string id) { return focus == id; }

        /// <summary>While true, widgets draw but ignore the mouse (something modal is on top).</summary>
        public bool Blocked { get { return blocked; } set { blocked = value; } }

        // ---- shapes ----
        public void Rect(float x, float y, float w, float h, uint c) { D.Rect(x, y, w, h, c); }
        public void Round(float x, float y, float w, float h, float r, uint c) { D.RoundRect(x, y, w, h, r, c); }
        public void Outline(float x, float y, float w, float h, float r, float th, uint c) { D.RoundRectOutline(x, y, w, h, r, th, c); }
        public void Line(float x1, float y1, float x2, float y2, float th, uint c) { D.Line(x1, y1, x2, y2, th, c); }
        public void Lines(float[] xy, int count, float th, uint c) { D.Polyline(xy, count, th, c); }
        public void Fill(float[] xy, int count, uint c) { D.Fan(xy, count, c); }
        public void Circle(float x, float y, float r, uint c) { D.Circle(x, y, r, c); }
        public void Ring(float x, float y, float r, float th, uint c) { D.Ring(x, y, r, th, c); }

        public void Border(float x, float y, float w, float h, float r, uint border, uint fill)
        {
            Round(x, y, w, h, r, fill);
            Outline(x, y, w, h, r, 1, border);
        }

        public void Divider(float x, float y, float w) { Rect(x, y, w, 1, Theme.Line); }

        // ---- text ----
        static FontWeight Weight(bool bold) { return bold ? FontWeight.Semibold : FontWeight.Regular; }
        static TextAlign Side(float a) { return a == 0 ? TextAlign.Left : a == 1 ? TextAlign.Right : TextAlign.Center; }

        public float TextW(string s, float size, bool bold) { return D.MeasureText(s, size, Weight(bold)); }

        /// <summary>align: 0 left, 0.5 centre, 1 right. y is the top of the line.</summary>
        public void Text(string s, float x, float y, float size, uint c, bool bold = false, float align = 0)
        {
            D.Text(s, x, y, size, c, Side(align), Weight(bold));
        }

        /// <summary>Capitals and digits centred on cy.</summary>
        public void TextMid(string s, float x, float cy, float size, uint c, bool bold = false, float align = 0)
        {
            D.TextMiddle(s, x, cy, size, c, Side(align), Weight(bold));
        }

        public float LineH(float size) { return D.LineHeight(size, FontWeight.Regular); }

        /// <summary>Shortens with an ellipsis so it fits.</summary>
        public string Fit(string s, float maxW, float size, bool bold = false)
        {
            if (string.IsNullOrEmpty(s) || TextW(s, size, bold) <= maxW) return s;
            int lo = 0, hi = s.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (TextW(s.Substring(0, mid).TrimEnd() + "\u2026", size, bold) <= maxW) lo = mid; else hi = mid - 1;
            }
            return s.Substring(0, lo).TrimEnd() + "\u2026";
        }

        struct WrapKey : IEquatable<WrapKey>
        {
            public string Text; public float W, Size, Scale; public bool Bold;
            public bool Equals(WrapKey o) { return W == o.W && Size == o.Size && Scale == o.Scale && Bold == o.Bold && Text == o.Text; }
            public override bool Equals(object o) { return o is WrapKey && Equals((WrapKey)o); }
            public override int GetHashCode() { return Text.GetHashCode() ^ W.GetHashCode() * 31 ^ Size.GetHashCode(); }
        }
        readonly Dictionary<WrapKey, string[]> wraps = new Dictionary<WrapKey, string[]>();

        public string[] Wrap(string s, float maxW, float size, bool bold)
        {
            WrapKey key;
            key.Text = (s ?? "").Replace(" %", "%"); key.W = maxW; key.Size = size; key.Scale = S; key.Bold = bold;
            string[] lines;
            if (wraps.TryGetValue(key, out lines)) return lines;
            List<string> res = new List<string>();
            foreach (string para in key.Text.Replace("\r", "").Split('\n'))
            {
                string line = "";
                foreach (string word in para.Split(' '))
                {
                    string next = line.Length == 0 ? word : line + " " + word;
                    if (line.Length > 0 && TextW(next, size, bold) > maxW) { res.Add(line); line = word; }
                    else line = next;
                }
                res.Add(line);
            }
            lines = res.ToArray();
            if (wraps.Count > 600) wraps.Clear();
            wraps[key] = lines;
            return lines;
        }

        /// <summary>Draws wrapped text and returns the height used. maxLines 0 = no limit.</summary>
        public float Para(string s, float x, float y, float maxW, float size, uint c, bool bold = false, int maxLines = 0)
        {
            string[] lines = Wrap(s, maxW, size, bold);
            float step = size * 1.45f;
            int n = maxLines > 0 ? Math.Min(maxLines, lines.Length) : lines.Length;
            for (int i = 0; i < n; i++)
            {
                string t = lines[i];
                if (i == n - 1 && n < lines.Length) t = Fit(t + " \u2026\u2026", maxW, size, bold).TrimEnd('\u2026', ' ') + "\u2026";
                Text(t, x, y + i * step, size, c, bold);
            }
            return n * step;
        }

        public float ParaH(string s, float maxW, float size, bool bold = false) { return Wrap(s, maxW, size, bold).Length * size * 1.45f; }

        // ---- widgets ----
        /// <summary>Set by the app: seconds since the last frame; 0 = no animations (pictures, tests).</summary>
        public float Step;
        readonly Dictionary<long, float> eased = new Dictionary<long, float>();
        public void ForgetHover() { eased.Clear(); }

        /// <summary>0..1, follows the mouse over the thing at x, y within about 120 ms.</summary>
        public float Ease(float x, float y, bool over)
        {
            if (Step <= 0 || Theme.Reduced) return over ? 1 : 0;
            long key = (long)(x * 4) * 100000 + (long)(y * 4);
            float v;
            eased.TryGetValue(key, out v);
            v = Math.Max(0, Math.Min(1, v + (over ? Step : -Step) / 0.12f));
            if (v > 0) eased[key] = v; else eased.Remove(key);
            return v;
        }

        public bool Over(float x, float y, float w, float h)
        {
            if (blocked || activeDrag == "scroll") return false;
            if (clipOn && (In.MouseY < clipY || In.MouseY >= clipY + clipH || In.MouseX < clipX || In.MouseX >= clipX + clipW)) return false;
            return In.MouseX >= x && In.MouseX < x + w && In.MouseY >= y && In.MouseY < y + h;
        }

        public bool Clicked(float x, float y, float w, float h) { return In.Pressed && Over(x, y, w, h); }

        public bool Button(string label, float x, float y, float w, float h, Kind kind, bool enabled = true)
        {
            bool over = enabled && Over(x, y, w, h);
            uint fill, text;
            float f = Ease(x, y, over);
            if (kind == Kind.Primary) { fill = Theme.Mix(Theme.Accent, Theme.AccentHover, f); text = Theme.OnAccent; }
            else if (kind == Kind.Normal) { fill = Theme.Mix(Theme.Raised, Theme.Hover, f); text = Theme.Text; }
            else { fill = Theme.Alpha(Theme.Raised, f); text = Theme.Mix(Theme.Muted, Theme.Text, f); }
            if (!enabled) { fill = Theme.Panel; text = Theme.Faint; }
            if (fill >> 24 != 0) Round(x, y, w, h, Theme.RoundControl, fill);
            float size = h >= 48 ? 17 : (h < 32 ? Theme.Small : Theme.Body);
            TextMid(Fit(label, w - 12, size, kind == Kind.Primary), x + w / 2, y + h / 2, size, text, kind == Kind.Primary, 0.5f);
            return over && In.Pressed;
        }

        /// <summary>A button as wide as its label. Returns its width through the out parameter.</summary>
        public bool ButtonAuto(string label, float x, float y, float h, Kind kind, out float w)
        {
            w = (float)Math.Ceiling(TextW(label, h >= 48 ? 17 : (h < 32 ? Theme.Small : Theme.Body), kind == Kind.Primary)) + (h >= 48 ? 56 : 32);
            return Button(label, x, y, w, h, kind);
        }

        /// <summary>Plain text that reacts to the mouse.</summary>
        public bool Link(string label, float x, float y, float size, uint c, float align = 0)
        {
            float w = TextW(label, size, false), h = LineH(size);
            float left = x - w * align;
            bool over = Over(left - 6, y - 6, w + 12, h + 12);
            Text(label, left, y, size, over ? Theme.Text : c);
            if (over) Rect(left, y + h, w, 1, Theme.Muted);
            return over && In.Pressed;
        }

        /// <summary>One of a few choices side by side. Returns the new index.</summary>
        public int Tabs(string[] labels, int index, float x, float y, float w, float h, bool shortcuts = true)
        {
            if (shortcuts && !blocked && (In.PreviousTab || In.NextTab))
                index = (index + (In.NextTab ? 1 : labels.Length - 1)) % labels.Length;
            return Segments(labels, index, x, y, w, h);
        }

        public int Segments(string[] labels, int index, float x, float y, float w, float h)
        {
            Round(x, y, w, h, Theme.RoundControl, Theme.Panel);
            float total = 0, size = Theme.Body;
            for (int i = 0; i < labels.Length; i++) total += TextW(labels[i], size, false);
            if (total + labels.Length * 14 > w) { size = Theme.Small; total = 0; for (int i = 0; i < labels.Length; i++) total += TextW(labels[i], size, false); }
            float pad = Math.Max(4, (w - total) / labels.Length), cx = x;
            for (int i = 0; i < labels.Length; i++)
            {
                float cw = TextW(labels[i], size, false) + pad;
                bool over = Over(cx, y, cw, h);
                if (i == index) Round(cx + 3, y + 3, cw - 6, h - 6, Theme.RoundInner, Theme.Hover);
                TextMid(labels[i], cx + cw / 2, y + h / 2, size, i == index || over ? Theme.Text : Theme.Muted, false, 0.5f);
                if (over && In.Pressed) index = i;
                cx += cw;
            }
            return index;
        }

        public bool Toggle(string id, bool on, float x, float y)
        {
            bool over = Over(x - 6, y - 6, 56, 36);
            Round(x, y, 44, 24, 12, on ? (over ? Theme.AccentHover : Theme.Accent) : (over ? Theme.Hover : Theme.Raised));
            Circle(on ? x + 32 : x + 12, y + 12, 8, on ? Theme.OnAccent : Theme.Muted);
            return over && In.Pressed ? !on : on;
        }

        public double Slider(string id, double v, double min, double max, float x, float y, float w)
        {
            bool over = Over(x - 8, y - 4, w + 16, 32);
            if (over && In.Pressed) activeDrag = id;
            bool drag = activeDrag == id && In.Down;
            if (drag) v = min + (max - min) * Math.Max(0, Math.Min(1, (In.MouseX - x) / w));
            float f = (float)Math.Max(0, Math.Min(1, (v - min) / (max - min)));
            Round(x, y + 10, w, 4, 2, Theme.Hover);
            Round(x, y + 10, Math.Max(4, w * f), 4, 2, Theme.Accent);
            Circle(x + w * f, y + 12, over || drag ? 9 : 8, Theme.Text);
            return v;
        }

        /// <summary>Single-line input. Returns true when the text changed.</summary>
        public bool Field(string id, ref string text, float x, float y, float w, float h, int maxLen, string hint, bool numeric)
        {
            if (!blocked) fields.Add(id);
            bool over = Over(x, y, w, h), has = focus == id && !blocked, changed = false;
            if (In.Pressed && !blocked) { if (over) focus = id; else if (has) focus = null; has = focus == id; }
            if (text == null) text = "";
            if (has)
            {
                if (In.SelectAll) selectAll = id;
                if (In.Pressed) selectAll = null;
                if (In.Backspace && text.Length > 0) { text = selectAll == id ? "" : text.Substring(0, text.Length - 1); changed = true; selectAll = null; }
                for (int i = 0; i < In.Typed.Length; i++)
                {
                    char ch = In.Typed[i];
                    if (char.IsControl(ch) || (text.Length >= maxLen && selectAll != id)) continue;
                    if (numeric && !(ch >= '0' && ch <= '9') && ch != '.' && ch != ',') continue;
                    if (selectAll == id) { text = ""; selectAll = null; }
                    text += ch; changed = true;
                }
            }
            Border(x, y, w, h, Theme.RoundControl, has ? Theme.Accent : (over ? Theme.Faint : Theme.Line), Theme.Panel);
            string shown = text;
            float room = w - 28;
            while (shown.Length > 1 && TextW(shown, Theme.Body, false) > room) shown = shown.Substring(1);
            if (shown.Length == 0) TextMid(Fit(hint, room, Theme.Body), x + (has ? 19 : 14), y + h / 2, Theme.Body, Theme.Faint);
            else
            {
                if (has && selectAll == id) Round(x + 12, y + h / 2 - 11, TextW(shown, Theme.Body, false) + 4, 22, 3, Theme.Alpha(Theme.Accent, 0.32f));
                TextMid(shown, x + 14, y + h / 2, Theme.Body, Theme.Text);
            }
            if (has && (Time % 1.06) < 0.6) Rect(x + 15 + TextW(shown, Theme.Body, false), y + h / 2 - 10, 1.5f, Theme.Lead, Theme.Accent);
            return changed;
        }

        // ---- clipping and scrolling ----
        bool clipOn;
        float clipX, clipY, clipW, clipH;

        public void Clip(float x, float y, float w, float h)
        {
            D.PushClip(x, y, w, h);
            clipOn = true; clipX = x; clipY = y; clipW = w; clipH = h;
        }

        public void Unclip() { D.PopClip(); clipOn = false; }

        /// <summary>Begins a scroll area and returns the offset to subtract. Call EndScroll after the content.</summary>
        public float BeginScroll(ref float offset, float x, float y, float w, float h, float contentH)
        {
            float max = Math.Max(0, contentH - h);
            if (Over(x, y, w, h)) offset -= In.Wheel * 60;
            if (offset > max) offset = max;
            if (offset < 0) offset = 0;
            Clip(x, y, w, h);
            if (max > 0 && h > 32)
            {
                float bar = Math.Max(30, h * h / contentH);
                float start = y + (h - bar) * (offset / max);
                bool over = Over(x + w - 12, y, 12, h);
                if (over && In.Pressed)
                {
                    activeDrag = "scroll"; scrollRight = x + w; scrollTop = y;
                    scrollGrip = In.MouseY >= start && In.MouseY <= start + bar ? In.MouseY - start : bar / 2;
                }
                bool drag = !blocked && activeDrag == "scroll" && x + w == scrollRight && y == scrollTop;
                if (drag && (In.Down || In.Pressed))
                    offset = max * Math.Min(1, Math.Max(0, (In.MouseY - y - scrollGrip) / (h - bar)));
                float size = over || drag ? 8 : 5;
                Round(x + w - size, y + (h - bar) * (offset / max), size, bar, size / 2, drag ? Theme.Accent : over ? Theme.Muted : Theme.Hover);
            }
            return offset;
        }

        public void EndScroll() { Unclip(); }

        // ---- page furniture ----
        /// <summary>Back arrow and title. True when the player wants to go back.</summary>
        public bool Header(string title, string right)
        {
            float x = X0;
            bool over = Over(x - 12, 28, 40, 40);
            if (over) Round(x - 10, 30, 32, 36, Theme.RoundControl, Theme.Raised);
            uint c = over ? Theme.Text : Theme.Muted;
            Line(x + 9, 40, x + 1, 48, 2, c);
            Line(x + 1, 48, x + 9, 56, 2, c);
            Text(title, x + 32, 32, Theme.Title, Theme.Text, true);
            if (right != null) TextMid(right, x + ContentW, 48, Theme.Small, Theme.Faint, false, 1);
            return (over && In.Pressed) || (In.Escape && !blocked);
        }
    }
}
