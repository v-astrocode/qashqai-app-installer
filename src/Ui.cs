using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace Qashqai {
    internal static class Ui {
        public static float Scale = 1f;
        public static int S(int v) { return (int)Math.Round(v * Scale); }
        public static float Sf(float v) { return v * Scale; }

        public static readonly Color Page = Color.FromArgb(19, 20, 25);
        public static readonly Color CardBg = Color.FromArgb(29, 31, 38);
        public static readonly Color Well = Color.FromArgb(22, 23, 29);
        public static readonly Color Border = Color.FromArgb(43, 46, 55);
        public static readonly Color BorderStrong = Color.FromArgb(62, 66, 78);
        public static readonly Color Ink = Color.FromArgb(237, 239, 244);
        public static readonly Color Muted = Color.FromArgb(150, 156, 170);
        public static readonly Color Faint = Color.FromArgb(98, 104, 118);
        public static readonly Color Graphite = Color.FromArgb(58, 62, 74);
        public static readonly Color Accent = Color.FromArgb(226, 36, 64);
        public static readonly Color AccentDark = Color.FromArgb(170, 16, 42);
        public static readonly Color AccentSoft = Color.FromArgb(52, 24, 32);
        public static readonly Color Info = Color.FromArgb(98, 160, 255);
        public static readonly Color InfoSoft = Color.FromArgb(25, 37, 58);
        public static readonly Color InfoEdge = Color.FromArgb(42, 64, 102);
        public static readonly Color Good = Color.FromArgb(48, 205, 130);
        public static readonly Color GoodSoft = Color.FromArgb(21, 46, 36);
        public static readonly Color Warn = Color.FromArgb(246, 170, 46);
        public static readonly Color WarnSoft = Color.FromArgb(44, 36, 22);
        public static readonly Color WarnEdge = Color.FromArgb(88, 68, 32);
        public static readonly Color Bad = Color.FromArgb(244, 86, 96);
        public static readonly Color BadSoft = Color.FromArgb(54, 25, 30);
        public static readonly Color Side = Color.FromArgb(13, 14, 17);
        public static readonly Color SideText = Color.FromArgb(198, 202, 211);
        public static readonly Color Surface = Color.FromArgb(37, 40, 48);

        public static readonly string FontName = "Segoe UI";
        public static readonly string SemiName = "Segoe UI Semibold";
        public static readonly string GlyphName = "Segoe MDL2 Assets";
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static readonly Dictionary<Font, int> lines = new Dictionary<Font, int>();
        public static Font F(float size) { return Get(FontName, size, FontStyle.Regular); }
        public static Font Semi(float size) { return Get(SemiName, size, FontStyle.Regular); }
        public static Font Bold(float size) { return Get(FontName, size, FontStyle.Bold); }
        public static Font Glyph(float size) { return Get(GlyphName, size, FontStyle.Regular); }
        public static Font Mono(float size) { return Get("Consolas", size, FontStyle.Regular); }
        static Font Get(string name, float size, FontStyle style) {
            float px = (float)Math.Round(size * 4f / 3f * Scale * 4f) / 4f;
            string key = name + "|" + px + "|" + style;
            Font f;
            if (!fonts.TryGetValue(key, out f)) {
                try { f = new Font(name, px, style, GraphicsUnit.Pixel); } catch (Exception) { f = new Font(FontName, px, style, GraphicsUnit.Pixel); }
                fonts[key] = f;
            }
            return f;
        }

        public const string IcWifi = "", IcHotspot = "", IcRouter = "", IcUsb = "",
            IcStore = "", IcCar = "", IcPlug = "", IcSettings = "", IcFlag = "",
            IcCheck = "", IcCancel = "", IcWarn = "", IcInfo = "", IcPlay = "",
            IcStop = "", IcRefresh = "", IcDownload = "", IcCopy = "", IcSearch = "",
            IcFolder = "", IcSave = "", IcMap = "", IcDelete = "", IcShield = "",
            IcBack = "", IcNext = "", IcLink = "", IcAdmin = "", IcApp = "",
            IcKey = "", IcLog = "", IcPhone = "", IcGlobe = "", IcSync = "";

        public const TextFormatFlags Line = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        public const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        public const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        static readonly Size Huge = new Size(Int32.MaxValue, Int32.MaxValue);

        public static int LineHeight(Font f) {
            int h;
            if (!lines.TryGetValue(f, out h)) { h = TextRenderer.MeasureText("Ag", f, Huge, Line).Height; lines[f] = h; }
            return h;
        }
        public static int TextWidth(string text, Font f) {
            return String.IsNullOrEmpty(text) ? 0 : TextRenderer.MeasureText(text, f, Huge, Line).Width;
        }
        public static int WrapHeight(string text, Font f, int width) {
            if (String.IsNullOrEmpty(text)) return 0;
            return TextRenderer.MeasureText(text, f, new Size(Math.Max(1, width), Int32.MaxValue), Wrap).Height;
        }
        public static string Fit(string text, Font f, int width) {
            if (String.IsNullOrEmpty(text) || width <= 0) return "";
            if (TextWidth(text, f) <= width) return text;
            int lo = 0, hi = text.Length;
            while (lo < hi) {
                int mid = (lo + hi + 1) / 2;
                if (TextWidth(text.Substring(0, mid).TrimEnd() + "…", f) <= width) lo = mid; else hi = mid - 1;
            }
            return lo == 0 ? "" : text.Substring(0, lo).TrimEnd() + "…";
        }
        public static void Label(Graphics g, string text, Font f, Rectangle r, Color c) {
            TextRenderer.DrawText(g, Fit(text, f, r.Width), f, r, c, Line | TextFormatFlags.VerticalCenter);
        }

        public static GraphicsPath Round(RectangleF r, float radius) {
            var p = new GraphicsPath();
            float d = Math.Max(1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        public static void Box(Graphics g, RectangleF r, float radius, Color fill, Color edge, float width) {
            if (r.Width < 1 || r.Height < 1) return;
            using (var path = Round(r, radius)) {
                if (fill.A > 0) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (edge.A > 0 && width > 0) using (var p = new Pen(edge, width)) g.DrawPath(p, path);
            }
        }
        public static void Lift(Graphics g, RectangleF r, float radius, int strength) {
            float step = Math.Max(1f, Sf(1));
            for (int i = 2; i >= 1; i--) {
                var s = new RectangleF(r.X, r.Y + step * i, r.Width, r.Height);
                using (var path = Round(s, radius))
                using (var b = new SolidBrush(Color.FromArgb(Math.Min(255, strength / i), 0, 0, 0))) g.FillPath(b, path);
            }
        }
        public static void Smooth(Graphics g) {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }
        public static Color Mix(Color a, Color b, float t) {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        public static Color BackOf(Control c) {
            for (var p = c.Parent; p != null; p = p.Parent) if (p.BackColor.A == 255) return p.BackColor;
            return Page;
        }
        public static Stream Resource(string name) {
            try { return Assembly.GetExecutingAssembly().GetManifestResourceStream("Qashqai." + name); }
            catch (Exception) { return null; }
        }
        public static void Reflow(Control root) {
            if (root == null) return;
            root.PerformLayout();
            foreach (Control c in root.Controls) if (c is Stack || c is Flow) Reflow(c);
        }
        public static void Copy(string text) {
            try { Clipboard.SetText(text); } catch (Exception) { }
        }
        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        public static void DarkFrame(Form f) {
            try { int on = 1; if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4); } catch (Exception) { }
        }
        public static void DarkScroll(Control c) {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch (Exception) { }
        }
        public static void DarkInput(Control c) {
            c.BackColor = Surface; c.ForeColor = Ink;
            if (c.IsHandleCreated) DarkScroll(c); else c.HandleCreated += (s, e) => DarkScroll(c);
        }
        public static Color Tone(State s) { return StatusRow.ColorOf(s); }
    }

    internal class Stack : Panel {
        public int Gap;
        public Stack() : this(10) { }
        public Stack(int gap) {
            Gap = Ui.S(gap);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }
        int Arrange(int width, bool apply) {
            int y = Padding.Top, inner = Math.Max(10, width - Padding.Horizontal);
            bool first = true;
            foreach (Control c in Controls) {
                if (!IsVisibleChild(c)) continue;
                if (!first) y += Gap;
                first = false;
                int h = c.GetPreferredSize(new Size(inner, 0)).Height;
                if (apply) c.SetBounds(Padding.Left, y, inner, h);
                y += h;
            }
            return y + Padding.Bottom;
        }
        static readonly MethodInfo getState = typeof(Control).GetMethod("GetState", BindingFlags.Instance | BindingFlags.NonPublic);
        internal static bool IsVisibleChild(Control c) {
            try { return (bool)getState.Invoke(c, new object[] { 2 }); } catch (Exception) { return c.Visible; }
        }
        protected override void OnLayout(LayoutEventArgs e) { Arrange(ClientSize.Width, true); }
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : Width;
            return new Size(width, Arrange(width, false));
        }
    }

    internal class Flow : Panel {
        public int Gap;
        public Flow() : this(8) { }
        public Flow(int gap) {
            Gap = Ui.S(gap);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }
        int Arrange(int width, bool apply) {
            int x = 0, y = 0, line = 0;
            foreach (Control c in Controls) {
                if (!Stack.IsVisibleChild(c)) continue;
                Size s = c.GetPreferredSize(Size.Empty);
                if (s.Width > width) s.Width = width;
                if (x > 0 && x + s.Width > width) { x = 0; y += line + Gap; line = 0; }
                if (apply) c.SetBounds(x, y, s.Width, s.Height);
                x += s.Width + Gap;
                line = Math.Max(line, s.Height);
            }
            return y + line;
        }
        protected override void OnLayout(LayoutEventArgs e) { Arrange(Math.Max(10, ClientSize.Width), true); }
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : Math.Max(Width, 10);
            return new Size(width, Arrange(width, false));
        }
    }

    internal class Card : Stack {
        public Color Fill = Ui.CardBg, Edge = Ui.Border;
        public Card() : base(12) {
            Padding = new Padding(Ui.S(24), Ui.S(20), Ui.S(24), Ui.S(22));
            BackColor = Ui.CardBg;
        }
        public Card Tint(Color fill, Color edge) { Fill = fill; Edge = edge; BackColor = fill; Invalidate(); return this; }
        protected override void OnPaintBackground(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(Ui.BackOf(this));
            Ui.Smooth(g);
            float lift = Math.Max(1f, Ui.Sf(2));
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f - lift);
            float radius = Ui.Sf(14);
            Ui.Lift(g, r, radius, 60);
            Ui.Box(g, r, radius, Fill, Edge, 1f);
            using (var p = new Pen(Color.FromArgb(14, 255, 255, 255))) g.DrawLine(p, r.X + radius, r.Y + 1.5f, r.Right - radius, r.Y + 1.5f);
        }
    }

    internal class Txt : Control {
        public TextFormatFlags Flags = Ui.Wrap;
        public Txt(string text, Font font, Color color) {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            Text = text; Font = font; ForeColor = color; TabStop = false;
        }
        public Txt(string text) : this(text, Ui.F(10), Ui.Ink) { }
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : 2000;
            if (String.IsNullOrEmpty(Text)) return new Size(proposed.Width > 1 ? proposed.Width : 0, 0);
            Size s = TextRenderer.MeasureText(Text, Font, new Size(width, Int32.MaxValue), Flags);
            return new Size(proposed.Width > 1 ? proposed.Width : s.Width, s.Height);
        }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); if (Parent != null) Parent.PerformLayout(); }
        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.Clear(Ui.BackOf(this));
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, Flags);
        }
    }

    internal enum Look { Primary, Secondary, Ghost, Danger, Success }

    internal class UiButton : Button {
        public Look Kind;
        public string Glyph;
        public bool Compact;
        bool hover, down;
        public UiButton(string text, string glyph, Look kind) {
            Text = text; Glyph = glyph; Kind = kind;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = Ui.Semi(10); Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        }
        int GlyphBox { get { return String.IsNullOrEmpty(Glyph) ? 0 : Ui.S(Compact ? 14 : 16); } }
        int GlyphGap { get { return String.IsNullOrEmpty(Glyph) ? 0 : Ui.S(8); } }
        int Side { get { return Ui.S(Compact ? 14 : 18); } }
        public int WidthFor(string text) { return Ui.TextWidth(text ?? "", Font) + GlyphBox + GlyphGap + 2 * Side; }
        public override Size GetPreferredSize(Size proposed) {
            int h = Math.Max(Ui.S(Compact ? 32 : 40), Ui.LineHeight(Font) + Ui.S(Compact ? 12 : 20));
            return new Size(WidthFor(Text), h);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) { hover = false; down = false; } Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        bool Solid { get { return Kind == Look.Primary || Kind == Look.Danger || Kind == Look.Success; } }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            Color back = Ui.BackOf(this);
            g.Clear(back);
            Ui.Smooth(g);
            Color fill, text, edge, glyph;
            switch (Kind) {
                case Look.Primary: fill = Ui.Accent; break;
                case Look.Danger: fill = Ui.Bad; break;
                case Look.Success: fill = Ui.Good; break;
                case Look.Ghost: fill = back; break;
                default: fill = Ui.Surface; break;
            }
            if (Solid) {
                text = Color.White; glyph = Color.White; edge = fill;
                if (down) fill = Ui.Mix(fill, Color.Black, 0.28f);
                else if (hover) fill = Ui.Mix(fill, Color.White, 0.1f);
                edge = fill;
            } else if (Kind == Look.Ghost) {
                text = Ui.Ink; glyph = Ui.Accent; edge = Color.Empty;
                if (down) fill = Ui.Mix(back, Color.White, 0.1f);
                else if (hover) fill = Ui.Mix(back, Color.White, 0.06f);
            } else {
                text = Ui.Ink; glyph = Ui.Ink; edge = Ui.BorderStrong;
                if (down) { fill = Ui.Mix(Ui.Surface, Color.White, 0.12f); edge = Ui.Mix(Ui.BorderStrong, Color.White, 0.2f); }
                else if (hover) { fill = Ui.Mix(Ui.Surface, Color.White, 0.07f); edge = Ui.Mix(Ui.BorderStrong, Color.White, 0.14f); }
            }
            if (!Enabled) {
                if (Kind != Look.Ghost) { fill = Color.FromArgb(33, 35, 42); edge = Ui.Border; }
                text = Color.FromArgb(92, 98, 112); glyph = text;
            }
            float radius = Ui.Sf(Compact ? 7 : 9);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (Solid && Enabled) {
                using (var path = Ui.Round(r, radius))
                using (var b = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(1, Width), Math.Max(1, Height)), Ui.Mix(fill, Color.White, 0.12f), Ui.Mix(fill, Color.Black, 0.08f), 90f))
                    g.FillPath(b, path);
            } else {
                Ui.Box(g, r, radius, fill, edge.IsEmpty ? Color.Transparent : edge, 1f);
            }
            if (Focused && ShowFocusCues && Enabled) {
                float inset = Ui.Sf(2.5f);
                var fr = new RectangleF(inset, inset, Width - 1 - 2 * inset, Height - 1 - 2 * inset);
                Ui.Box(g, fr, Math.Max(1f, radius - inset / 2), Color.Transparent, Solid ? Color.FromArgb(190, 255, 255, 255) : Color.FromArgb(200, Ui.Accent), Ui.Sf(1.5f));
            }
            int gw = GlyphBox, gap = GlyphGap, side = Side;
            int avail = Math.Max(0, Width - 2 * side - gw - gap);
            string label = Ui.Fit(Text, Font, avail);
            int tw = Ui.TextWidth(label, Font);
            int x = Math.Max(side, (Width - tw - gw - gap) / 2);
            bool trailing = Glyph == Ui.IcNext;
            int tx = trailing ? x : x + gw + gap, gx = trailing ? x + tw + gap : x;
            if (gw > 0)
                TextRenderer.DrawText(g, Glyph, Ui.Glyph(Compact ? 9.5f : 10.5f), new Rectangle(gx, 0, gw, Height), glyph, Ui.Center);
            TextRenderer.DrawText(g, label, Font, new Rectangle(tx, 0, tw + 1, Height), text, Ui.Line | TextFormatFlags.VerticalCenter);
        }
    }

    internal enum State { None, Ok, Warn, Bad, Wait, Busy, Info }

    internal class StatusRow : Control {
        State state;
        string title = "", detail = "";
        public Control Action;
        public StatusRow(string title) {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            this.title = title; state = State.Wait; TabStop = false;
        }
        public StatusRow WithAction(Control action) {
            Action = action; Controls.Add(action); PerformLayout(); return this;
        }
        public void Set(State s, string newTitle, string newDetail) {
            newTitle = newTitle ?? title; newDetail = newDetail ?? "";
            if (s == state && newTitle == title && newDetail == detail) return;
            bool resize = newDetail != detail || newTitle != title;
            state = s; title = newTitle; detail = newDetail;
            Invalidate();
            if (resize && Parent != null) Parent.PerformLayout();
        }
        public State Current { get { return state; } }
        static Font TitleFont { get { return Ui.Semi(10); } }
        static Font DetailFont { get { return Ui.F(9.5f); } }
        static int Badge { get { return Ui.S(22); } }
        static int TextX { get { return Badge + Ui.S(12); } }
        int ActionWidth { get { return Action != null && Stack.IsVisibleChild(Action) ? Action.GetPreferredSize(Size.Empty).Width + Ui.S(16) : 0; } }
        int TextWidth(int width) { return Math.Max(Ui.S(40), width - TextX - ActionWidth); }
        int TitleTop { get { return Math.Max(0, (Badge - Ui.LineHeight(TitleFont)) / 2); } }
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : 500, tw = TextWidth(width);
            int h = TitleTop + Ui.WrapHeight(title, TitleFont, tw);
            if (detail != "") h += Ui.S(2) + Ui.WrapHeight(detail, DetailFont, tw);
            int action = Action != null && Stack.IsVisibleChild(Action) ? Action.GetPreferredSize(Size.Empty).Height : 0;
            return new Size(width, Math.Max(Math.Max(h + Ui.S(2), Badge + Ui.S(2)), action));
        }
        protected override void OnLayout(LayoutEventArgs e) {
            if (Action == null) return;
            Size s = Action.GetPreferredSize(Size.Empty);
            Action.SetBounds(Width - s.Width, Math.Max(0, (Height - s.Height) / 2), s.Width, s.Height);
        }
        public static Color ColorOf(State s) {
            switch (s) {
                case State.Ok: return Ui.Good;
                case State.Warn: return Ui.Warn;
                case State.Bad: return Ui.Bad;
                case State.Busy: case State.Info: return Ui.Info;
                default: return Color.FromArgb(78, 83, 97);
            }
        }
        public static string GlyphOf(State s) {
            switch (s) {
                case State.Ok: return Ui.IcCheck;
                case State.Warn: return "!";
                case State.Bad: return Ui.IcCancel;
                case State.Busy: return Ui.IcSync;
                case State.Info: return "i";
                default: return "";
            }
        }
        public static void DrawBadge(Graphics g, Rectangle r, State s) {
            Color c = ColorOf(s);
            Ui.Smooth(g);
            var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f);
            if (s == State.Wait || s == State.None) {
                float w = Ui.Sf(1.6f);
                using (var p = new Pen(c, w)) g.DrawEllipse(p, rf.X + w / 2, rf.Y + w / 2, rf.Width - w, rf.Height - w);
                return;
            }
            if (s == State.Info || s == State.Busy) {
                using (var b = new SolidBrush(Ui.InfoSoft)) g.FillEllipse(b, rf);
                using (var p = new Pen(Ui.InfoEdge, 1f)) g.DrawEllipse(p, rf);
                if (s == State.Busy) {
                    float w = Ui.Sf(2f), inset = Ui.Sf(5f);
                    var ar = new RectangleF(rf.X + inset, rf.Y + inset, rf.Width - 2 * inset, rf.Height - 2 * inset);
                    using (var p = new Pen(Color.FromArgb(70, c), w)) g.DrawEllipse(p, ar);
                    using (var p = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, ar, -90, 120);
                } else {
                    TextRenderer.DrawText(g, "i", Ui.Bold(9.5f), r, c, Ui.Center);
                }
                return;
            }
            using (var b = new SolidBrush(c)) g.FillEllipse(b, rf);
            string glyph = GlyphOf(s);
            bool letter = glyph == "!";
            TextRenderer.DrawText(g, glyph, letter ? Ui.Bold(9.5f) : Ui.Glyph(s == State.Bad ? 7f : 8f), r, Color.White, Ui.Center);
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(Ui.BackOf(this));
            int d = Badge;
            DrawBadge(g, new Rectangle(0, 0, d, d), state);
            int tw = TextWidth(Width), x = TextX, y = TitleTop;
            int th = Ui.WrapHeight(title, TitleFont, tw);
            TextRenderer.DrawText(g, title, TitleFont, new Rectangle(x, y, tw, th), Ui.Ink, Ui.Wrap);
            if (detail != "")
                TextRenderer.DrawText(g, detail, DetailFont, new Rectangle(x, y + th + Ui.S(2), tw, Math.Max(0, Height - y - th - Ui.S(2))), Ui.Muted, Ui.Wrap);
        }
    }

    internal class Field : Control {
        const string CopyText = "Копировать", CopiedText = "Скопировано";
        string caption, value;
        readonly UiButton copy;
        public Field(string caption) {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            this.caption = caption; value = "—";
            copy = new UiButton(CopyText, Ui.IcCopy, Look.Secondary) { Compact = true, Font = Ui.Semi(9.5f) };
            copy.Click += (s, e) => { if (value != "—") { Ui.Copy(value); copy.Text = CopiedText; copy.Invalidate(); } };
            copy.MouseLeave += (s, e) => { if (copy.Text != CopyText) { copy.Text = CopyText; copy.Invalidate(); } };
            copy.Enabled = false;
            Controls.Add(copy);
        }
        public string Value {
            get { return value; }
            set { string v = String.IsNullOrEmpty(value) ? "—" : value; if (v == this.value) return; this.value = v; copy.Enabled = v != "—"; Invalidate(); }
        }
        static Font CaptionFont { get { return Ui.Semi(8); } }
        static Font ValueFont { get { return Ui.Semi(13); } }
        int Pad { get { return Ui.S(16); } }
        public override Size GetPreferredSize(Size proposed) {
            int h = Ui.S(12) + Ui.LineHeight(CaptionFont) + Ui.S(3) + Ui.LineHeight(ValueFont) + Ui.S(12);
            int button = copy.GetPreferredSize(Size.Empty).Height + Ui.S(20);
            return new Size(proposed.Width > 1 ? proposed.Width : 400, Math.Max(Ui.S(62), Math.Max(h, button)));
        }
        protected override void OnLayout(LayoutEventArgs e) {
            int w = Math.Max(copy.WidthFor(CopyText), copy.WidthFor(CopiedText));
            int h = copy.GetPreferredSize(Size.Empty).Height;
            copy.SetBounds(Width - w - Ui.S(12), (Height - h) / 2, w, h);
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(Ui.BackOf(this));
            Ui.Smooth(g);
            Ui.Box(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Ui.Sf(10), Ui.Well, Ui.Border, 1f);
            int ch = Ui.LineHeight(CaptionFont), vh = Ui.LineHeight(ValueFont);
            int top = (Height - ch - Ui.S(3) - vh) / 2;
            int tw = Math.Max(0, copy.Left - Ui.S(12) - Pad);
            Ui.Label(g, caption, CaptionFont, new Rectangle(Pad, top, tw, ch), Ui.Muted);
            Ui.Label(g, value, ValueFont, new Rectangle(Pad, top + ch + Ui.S(3), tw, vh), value == "—" ? Ui.Faint : Ui.Ink);
        }
    }

    internal class Choice : Control {
        public bool Selected;
        readonly string glyph, title, body;
        bool hover;
        public Choice(string glyph, string title, string body) {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            this.glyph = glyph; this.title = title; this.body = body; Cursor = Cursors.Hand; TabStop = true;
        }
        static Font TitleFont { get { return Ui.Semi(12); } }
        static Font BodyFont { get { return Ui.F(9.5f); } }
        int Icon { get { return Ui.S(52); } }
        int TextX { get { return Ui.S(24) + Icon + Ui.S(20); } }
        int TextW(int width) { return Math.Max(Ui.S(60), width - TextX - Ui.S(52)); }
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : 500;
            int tw = TextW(width);
            int h = Ui.WrapHeight(title, TitleFont, tw) + Ui.S(4) + Ui.WrapHeight(body, BodyFont, tw) + Ui.S(44);
            return new Size(width, Math.Max(Ui.S(100), h));
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Space || keyData == Keys.Enter || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(EventArgs.Empty); base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(Ui.BackOf(this));
            Ui.Smooth(g);
            float lift = Math.Max(1f, Ui.Sf(2));
            float bw = Selected ? Ui.Sf(2) : 1f;
            var r = new RectangleF(bw / 2 + 0.5f, bw / 2 + 0.5f, Width - bw - 1.5f, Height - bw - 1.5f - lift);
            float radius = Ui.Sf(14);
            Ui.Lift(g, r, radius, Selected || hover ? 70 : 50);
            Color edge = Selected ? Ui.Accent : hover ? Ui.BorderStrong : Ui.Border;
            Color fill = Selected ? Ui.Mix(Ui.CardBg, Ui.Accent, 0.1f) : hover ? Ui.Mix(Ui.CardBg, Color.White, 0.03f) : Ui.CardBg;
            Ui.Box(g, r, radius, fill, edge, bw);
            int icon = Icon;
            var ir = new Rectangle(Ui.S(24), (int)((r.Height - icon) / 2 + r.Y), icon, icon);
            using (var path = Ui.Round(ir, Ui.Sf(14))) {
                if (Selected) {
                    using (var b = new LinearGradientBrush(ir, Color.FromArgb(226, 40, 68), Ui.AccentDark, 60f)) g.FillPath(b, path);
                } else {
                    using (var b = new LinearGradientBrush(ir, Color.FromArgb(48, 51, 61), Color.FromArgb(36, 38, 46), 60f)) g.FillPath(b, path);
                    using (var p = new Pen(Ui.BorderStrong)) g.DrawPath(p, path);
                }
            }
            TextRenderer.DrawText(g, glyph, Ui.Glyph(18), ir, Selected ? Color.White : Ui.Ink, Ui.Center);
            int tx = TextX, tw = TextW(Width);
            int th = Ui.WrapHeight(title, TitleFont, tw), bh = Ui.WrapHeight(body, BodyFont, tw);
            int y = (int)(r.Y + (r.Height - th - bh - Ui.S(4)) / 2);
            TextRenderer.DrawText(g, title, TitleFont, new Rectangle(tx, y, tw, th), Ui.Ink, Ui.Wrap);
            TextRenderer.DrawText(g, body, BodyFont, new Rectangle(tx, y + th + Ui.S(4), tw, bh), Ui.Muted, Ui.Wrap);
            int d = Ui.S(22);
            var cr = new Rectangle(Width - Ui.S(18) - d, (int)r.Y + Ui.S(16), d, d);
            if (Selected) {
                using (var b = new SolidBrush(Ui.Accent)) g.FillEllipse(b, cr.X + 0.5f, cr.Y + 0.5f, cr.Width - 1.5f, cr.Height - 1.5f);
                TextRenderer.DrawText(g, Ui.IcCheck, Ui.Glyph(8f), cr, Color.White, Ui.Center);
            } else {
                float w = Ui.Sf(1.6f);
                using (var p = new Pen(hover ? Ui.Mix(Ui.BorderStrong, Color.White, 0.25f) : Ui.BorderStrong, w))
                    g.DrawEllipse(p, cr.X + w / 2 + 0.5f, cr.Y + w / 2 + 0.5f, cr.Width - w - 1.5f, cr.Height - w - 1.5f);
            }
            if (Focused && ShowFocusCues) {
                float inset = Ui.Sf(4);
                Ui.Box(g, new RectangleF(r.X + inset, r.Y + inset, r.Width - 2 * inset, r.Height - 2 * inset), radius - inset / 2, Color.Transparent, Color.FromArgb(150, Ui.Accent), Ui.Sf(1.5f));
            }
        }
    }

    internal class Tick : Control {
        public bool Checked, Caution;
        readonly string title, note;
        bool hover;
        public event Action Changed;
        public Tick(string title, string note) {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            this.title = title; this.note = note ?? ""; Cursor = Cursors.Hand; TabStop = true;
        }
        static Font TitleFont { get { return Ui.Semi(10); } }
        static Font NoteFont { get { return Ui.F(9f); } }
        static int Box0 { get { return Ui.S(20); } }
        static int TextX { get { return Ui.S(14) + Box0 + Ui.S(12); } }
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : 500;
            int tw = Math.Max(Ui.S(60), width - TextX - Ui.S(14));
            int h = Ui.LineHeight(TitleFont) + (note == "" ? 0 : Ui.S(2) + Ui.WrapHeight(note, NoteFont, tw));
            return new Size(width, Math.Max(Box0, h) + Ui.S(20));
        }
        void Toggle() { if (!Enabled) return; Checked = !Checked; Invalidate(); if (Changed != null) Changed(); }
        protected override void OnClick(EventArgs e) { Toggle(); base.OnClick(e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Space || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Toggle(); base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            Color back = Ui.BackOf(this);
            g.Clear(back);
            Ui.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill = Checked ? Ui.Mix(Ui.CardBg, Ui.Accent, 0.1f) : hover && Enabled ? Ui.Mix(Ui.CardBg, Color.White, 0.04f) : Ui.CardBg;
            Color edge = Checked ? Ui.Mix(Ui.Border, Ui.Accent, 0.45f) : hover && Enabled ? Ui.BorderStrong : Ui.Border;
            Ui.Box(g, r, Ui.Sf(10), fill, edge, 1f);
            int bx = Ui.S(14), by = (Height - Box0) / 2;
            var box = new RectangleF(bx + 0.5f, by + 0.5f, Box0 - 1, Box0 - 1);
            if (Checked) {
                Ui.Box(g, box, Ui.Sf(5), Enabled ? Ui.Accent : Ui.Faint, Color.Transparent, 0);
                TextRenderer.DrawText(g, Ui.IcCheck, Ui.Glyph(8f), new Rectangle(bx, by, Box0, Box0), Color.White, Ui.Center);
            } else {
                Ui.Box(g, box, Ui.Sf(5), Ui.Well, hover && Enabled ? Ui.Mix(Ui.BorderStrong, Color.White, 0.25f) : Ui.BorderStrong, Ui.Sf(1.5f));
            }
            int tx = TextX, tw = Math.Max(Ui.S(60), Width - tx - Ui.S(14));
            int th = Ui.LineHeight(TitleFont), nh = note == "" ? 0 : Ui.WrapHeight(note, NoteFont, tw);
            int ty = (Height - th - (nh > 0 ? nh + Ui.S(2) : 0)) / 2;
            Ui.Label(g, title, TitleFont, new Rectangle(tx, ty, tw, th), Enabled ? Ui.Ink : Ui.Faint);
            if (nh > 0) TextRenderer.DrawText(g, note, NoteFont, new Rectangle(tx, ty + th + Ui.S(2), tw, nh), Caution ? Ui.Warn : Ui.Muted, Ui.Wrap);
            if (Focused && ShowFocusCues) Ui.Box(g, new RectangleF(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4), Ui.Sf(8), Color.Transparent, Color.FromArgb(150, Ui.Accent), Ui.Sf(1.5f));
        }
    }

    internal class Spinner : Control {
        readonly Timer timer = new Timer { Interval = 33 };
        float angle;
        public Spinner() {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            timer.Tick += (s, e) => { angle = (angle + 14) % 360; Invalidate(); };
            Visible = false;
        }
        public bool Active {
            get { return timer.Enabled; }
            set { timer.Enabled = value; Visible = value; }
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(Ui.BackOf(this));
            Ui.Smooth(g);
            float w = Ui.Sf(2.6f);
            var r = new RectangleF(w, w, Width - 2 * w - 1, Height - 2 * w - 1);
            if (r.Width < 1 || r.Height < 1) return;
            using (var p = new Pen(Color.FromArgb(36, Ui.Accent), w)) g.DrawEllipse(p, r);
            using (var p = new Pen(Ui.Accent, w) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, r, angle, 110);
        }
        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    }

    internal class StepNav : Control {
        public sealed class Item { public string Title, Note = ""; public State Mark; public bool Locked; }
        public readonly List<Item> Items = new List<Item>();
        public int Current;
        public string Footer = "", FooterNote = "";
        public State FooterState;
        public event Action<int> Picked;
        int hover = -1;
        Image logo;
        public StepNav() {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Ui.Side;
            Stream s = Ui.Resource("logo.png");
            if (s != null) { try { logo = Image.FromStream(s); } catch (Exception) { } }
        }
        static Font TitleFont { get { return Ui.Semi(10); } }
        static Font NoteFont { get { return Ui.F(8.5f); } }
        static Font FooterFont { get { return Ui.Semi(9.5f); } }
        int Top0 { get { return Ui.S(108); } }
        int FooterHeight {
            get { return Ui.S(14) + Ui.LineHeight(FooterFont) + Ui.S(4) + 2 * Ui.LineHeight(NoteFont) + Ui.S(14); }
        }
        int FooterTop { get { return Height - FooterHeight - Ui.S(16); } }
        int RowH {
            get {
                int n = Math.Max(1, Items.Count);
                int h = ((Footer != "" ? FooterTop - Ui.S(12) : Height - Ui.S(12)) - Top0) / n;
                if (h < Ui.S(44) && Footer != "") h = (Height - Ui.S(12) - Top0) / n;
                return Math.Max(Ui.S(40), Math.Min(Ui.S(56), h));
            }
        }
        bool FooterVisible { get { return Footer != "" && Top0 + RowH * Items.Count + Ui.S(8) <= FooterTop; } }
        int HitTest(Point p) {
            if (p.Y < Top0 || p.X < 0 || p.X >= Width) return -1;
            int i = (p.Y - Top0) / RowH;
            return i >= 0 && i < Items.Count ? i : -1;
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            int h = HitTest(e.Location);
            if (h >= 0 && Items[h].Locked) h = -1;
            if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) {
            int h = HitTest(e.Location);
            if (h >= 0 && Picked != null) Picked(h);
            base.OnMouseClick(e);
        }
        static Color NoteColor(State s) {
            switch (s) {
                case State.Ok: return Color.FromArgb(108, 206, 158);
                case State.Warn: return Color.FromArgb(244, 184, 84);
                case State.Bad: return Color.FromArgb(246, 128, 128);
                default: return Color.FromArgb(124, 130, 143);
            }
        }
        static Color MarkColor(State s) {
            switch (s) {
                case State.Ok: return Color.FromArgb(28, 166, 104);
                case State.Warn: return Color.FromArgb(222, 140, 20);
                case State.Bad: return Color.FromArgb(222, 54, 64);
                default: return Color.Empty;
            }
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            if (Width < 2 || Height < 2) { g.Clear(Ui.Side); return; }
            Ui.Smooth(g);
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), Color.FromArgb(32, 34, 41), Color.FromArgb(17, 18, 22), 90f))
                g.FillRectangle(bg, ClientRectangle);
            using (var glow = new GraphicsPath()) {
                glow.AddEllipse(-Width * 0.7f, -Ui.S(170), Width * 2f, Ui.S(360));
                using (var b = new PathGradientBrush(glow) { CenterColor = Color.FromArgb(22, 255, 255, 255), SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) } })
                    g.FillPath(b, glow);
            }
            using (var glow = new GraphicsPath()) {
                glow.AddEllipse(-Width * 0.8f, Height - Ui.S(190), Width * 1.9f, Ui.S(380));
                using (var b = new PathGradientBrush(glow) { CenterColor = Color.FromArgb(34, 200, 22, 50), SurroundColors = new[] { Color.FromArgb(0, 200, 22, 50) } })
                    g.FillPath(b, glow);
            }
            using (var p = new Pen(Color.FromArgb(70, 0, 0, 0))) g.DrawLine(p, Width - 1, 0, Width - 1, Height);

            int pad = Ui.S(22), ls = Ui.S(42), ly = Ui.S(26);
            if (logo != null) {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(logo, new Rectangle(pad, ly, ls, ls));
            }
            Font brand = Ui.Semi(14), sub = Ui.F(8.5f);
            int bh = Ui.LineHeight(brand), sh = Ui.LineHeight(sub);
            int bx = pad + ls + Ui.S(12), bw = Width - bx - pad, by = ly + (ls - bh - sh) / 2;
            Ui.Label(g, "Qashqai", brand, new Rectangle(bx, by, bw, bh), Color.White);
            Ui.Label(g, "установка приложений", sub, new Rectangle(bx, by + bh, bw, sh), Color.FromArgb(146, 152, 165));
            using (var p = new Pen(Color.FromArgb(20, 255, 255, 255))) g.DrawLine(p, pad, Top0 - Ui.S(14), Width - pad, Top0 - Ui.S(14));

            int rh = RowH, d = Ui.S(26), cx = Ui.S(26);
            int th = Ui.LineHeight(TitleFont), nh = Ui.LineHeight(NoteFont);
            for (int i = 0; i < Items.Count; i++) {
                var it = Items[i];
                bool cur = i == Current;
                int y = Top0 + i * rh;
                var row = new Rectangle(Ui.S(12), y + Ui.S(2), Width - Ui.S(24), rh - Ui.S(4));
                if (cur) {
                    Ui.Box(g, row, Ui.Sf(10), Color.FromArgb(20, 255, 255, 255), Color.FromArgb(16, 255, 255, 255), 1f);
                    Ui.Box(g, new RectangleF(row.X, row.Y + Ui.S(10), Ui.Sf(3), row.Height - Ui.S(20)), Ui.Sf(1.5f), Ui.Accent, Color.Transparent, 0);
                } else if (i == hover) {
                    Ui.Box(g, row, Ui.Sf(10), Color.FromArgb(10, 255, 255, 255), Color.Transparent, 0);
                }
                int cy = y + (rh - d) / 2;
                if (i < Items.Count - 1) {
                    Color line = it.Mark == State.Ok && Items[i + 1].Mark == State.Ok ? Color.FromArgb(120, 28, 166, 104) : Color.FromArgb(34, 255, 255, 255);
                    using (var p = new Pen(line, Ui.Sf(1.5f)))
                        g.DrawLine(p, cx + d / 2f, cy + d + Ui.S(4), cx + d / 2f, cy + rh - Ui.S(4));
                }
                var circle = new RectangleF(cx + 0.5f, cy + 0.5f, d - 1, d - 1);
                var cell = new Rectangle(cx, cy, d, d);
                Color mark = MarkColor(it.Mark);
                if (!mark.IsEmpty) {
                    if (cur) {
                        float o = Ui.Sf(3.5f);
                        using (var p = new Pen(Color.FromArgb(230, Ui.Accent), Ui.Sf(1.6f))) g.DrawEllipse(p, circle.X - o, circle.Y - o, circle.Width + 2 * o, circle.Height + 2 * o);
                    }
                    using (var b = new SolidBrush(mark)) g.FillEllipse(b, circle);
                    if (it.Mark == State.Ok) TextRenderer.DrawText(g, Ui.IcCheck, Ui.Glyph(9f), cell, Color.White, Ui.Center);
                    else TextRenderer.DrawText(g, "!", Ui.Bold(10), cell, Color.White, Ui.Center);
                } else if (cur) {
                    using (var b = new LinearGradientBrush(cell, Color.FromArgb(228, 44, 72), Ui.AccentDark, 90f)) g.FillEllipse(b, circle);
                    TextRenderer.DrawText(g, (i + 1).ToString(), Ui.Semi(9.5f), cell, Color.White, Ui.Center);
                } else {
                    using (var b = new SolidBrush(Color.FromArgb(10, 255, 255, 255))) g.FillEllipse(b, circle);
                    using (var p = new Pen(Color.FromArgb(i == hover ? 110 : it.Locked ? 34 : 70, 255, 255, 255), Ui.Sf(1.4f))) g.DrawEllipse(p, circle);
                    TextRenderer.DrawText(g, (i + 1).ToString(), Ui.Semi(9.5f), cell, i == hover ? Color.FromArgb(222, 226, 234) : it.Locked ? Color.FromArgb(96, 102, 114) : Color.FromArgb(168, 174, 186), Ui.Center);
                }
                int tx = cx + d + Ui.S(14), tw = row.Right - Ui.S(10) - tx;
                bool note = !String.IsNullOrEmpty(it.Note);
                int block = th + (note ? Ui.S(2) + nh : 0);
                int ty = y + (rh - block) / 2;
                Color tc = cur ? Color.White : i == hover ? Color.FromArgb(232, 234, 238) : it.Locked ? Color.FromArgb(104, 110, 122) : Ui.SideText;
                Ui.Label(g, it.Title, TitleFont, new Rectangle(tx, ty, tw, th), tc);
                if (note) Ui.Label(g, it.Note, NoteFont, new Rectangle(tx, ty + th + Ui.S(2), tw, nh), it.Locked ? Color.FromArgb(92, 98, 110) : NoteColor(it.Mark));
            }
            if (FooterVisible) {
                var box = new Rectangle(Ui.S(14), FooterTop, Width - Ui.S(28), FooterHeight);
                Ui.Box(g, box, Ui.Sf(12), Color.FromArgb(14, 255, 255, 255), Color.FromArgb(26, 255, 255, 255), 1f);
                Color dot = FooterState == State.Ok ? Color.FromArgb(52, 211, 153) : FooterState == State.Warn ? Color.FromArgb(251, 191, 36) : Color.FromArgb(128, 134, 148);
                int fh = Ui.LineHeight(FooterFont), ty = box.Y + Ui.S(14);
                int halo = Ui.S(14), core = Ui.S(8), dx = box.X + Ui.S(14), dy = ty + (fh - halo) / 2;
                using (var b = new SolidBrush(Color.FromArgb(56, dot))) g.FillEllipse(b, dx, dy, halo, halo);
                using (var b = new SolidBrush(dot)) g.FillEllipse(b, dx + (halo - core) / 2f, dy + (halo - core) / 2f, core, core);
                int tx = dx + halo + Ui.S(10), tw = box.Right - Ui.S(14) - tx;
                Ui.Label(g, Footer, FooterFont, new Rectangle(tx, ty, tw, fh), Color.White);
                TextRenderer.DrawText(g, FooterNote, NoteFont, new Rectangle(tx, ty + fh + Ui.S(4), tw, 2 * Ui.LineHeight(NoteFont)),
                    Color.FromArgb(150, 156, 168), Ui.Wrap | TextFormatFlags.EndEllipsis);
            }
        }
        protected override void Dispose(bool disposing) { if (disposing && logo != null) logo.Dispose(); base.Dispose(disposing); }
    }

    internal sealed class Chip {
        public State State;
        public string Text;
        public Chip(State state, string text) { State = state; Text = text; }
    }

    internal class Hero : Control {
        State state = State.Wait;
        string title = "", sub = "";
        readonly string glyph;
        public readonly Flow Actions = new Flow(8);
        List<Chip> chips = new List<Chip>();
        public Hero(string glyph) {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            this.glyph = glyph;
            Actions.BackColor = Ui.CardBg;
            Controls.Add(Actions);
        }
        public Hero Add(params Control[] actions) { Actions.Controls.AddRange(actions); PerformLayout(); return this; }
        public void Set(State s, string newTitle, string newSub, params Chip[] newChips) {
            newSub = newSub ?? "";
            var list = newChips == null ? new List<Chip>() : new List<Chip>(newChips);
            bool same = s == state && newTitle == title && newSub == sub && list.Count == chips.Count;
            if (same) for (int i = 0; i < list.Count; i++) if (list[i].State != chips[i].State || list[i].Text != chips[i].Text) { same = false; break; }
            if (same) return;
            bool resize = newTitle != title || newSub != sub || list.Count != chips.Count;
            state = s; title = newTitle; sub = newSub; chips = list;
            Actions.BackColor = Fill;
            Invalidate(); Actions.Invalidate();
            foreach (Control c in Actions.Controls) c.Invalidate();
            if (resize && Parent != null) Parent.PerformLayout(); else PerformLayout();
        }
        public State Current { get { return state; } }
        Color Tone { get { return state == State.Wait || state == State.None ? Ui.Faint : StatusRow.ColorOf(state); } }
        Color Fill { get { return Ui.Mix(Ui.CardBg, Tone, 0.04f); } }
        static Font TitleFont { get { return Ui.Semi(16); } }
        static Font SubFont { get { return Ui.F(10); } }
        static Font ChipFont { get { return Ui.Semi(9); } }
        int Pad { get { return Ui.S(24); } }
        int Icon { get { return Ui.S(58); } }
        int TextX { get { return Pad + Icon + Ui.S(20); } }
        int ChipH { get { return Ui.LineHeight(ChipFont) + Ui.S(10); } }
        Size ActionSize(int width) {
            if (Actions.Controls.Count == 0 || !Stack.IsVisibleChild(Actions)) return Size.Empty;
            int w = 0, h = 0;
            foreach (Control c in Actions.Controls) {
                if (!Stack.IsVisibleChild(c)) continue;
                Size s = c.GetPreferredSize(Size.Empty);
                w += s.Width + Ui.S(8); h = Math.Max(h, s.Height);
            }
            return w == 0 ? Size.Empty : new Size(w - Ui.S(8), h);
        }
        bool Stacked(int width) { Size a = ActionSize(width); return a.Width > 0 && width - TextX - a.Width - Pad - Ui.S(20) < Ui.S(260); }
        int TextW(int width) {
            Size a = ActionSize(width);
            return Math.Max(Ui.S(80), width - TextX - Pad - (Stacked(width) || a.Width == 0 ? 0 : a.Width + Ui.S(20)));
        }
        int ChipRows(int tw) {
            if (chips.Count == 0) return 0;
            int x = 0, rows = 1;
            foreach (var c in chips) {
                int w = ChipWidth(c);
                if (x > 0 && x + w > tw) { rows++; x = 0; }
                x += w + Ui.S(8);
            }
            return rows;
        }
        int ChipWidth(Chip c) { return Ui.TextWidth(c.Text, ChipFont) + Ui.S(10) + Ui.S(8) + Ui.S(20); }
        int Content(int width) {
            int tw = TextW(width);
            int h = Ui.WrapHeight(title, TitleFont, tw);
            if (sub != "") h += Ui.S(4) + Ui.WrapHeight(sub, SubFont, tw);
            int rows = ChipRows(tw);
            if (rows > 0) h += Ui.S(12) + rows * ChipH + (rows - 1) * Ui.S(6);
            return h;
        }
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : 700;
            int h = Math.Max(Icon, Content(width)) + 2 * Ui.S(24);
            if (Stacked(width)) h += ActionSize(width).Height + Ui.S(16);
            return new Size(width, Math.Max(Ui.S(116), h));
        }
        protected override void OnLayout(LayoutEventArgs e) {
            Size a = ActionSize(Width);
            if (a.Width == 0) { Actions.Visible = Actions.Controls.Count > 0; Actions.SetBounds(0, 0, 0, 0); return; }
            if (Stacked(Width)) Actions.SetBounds(TextX, Height - Ui.S(24) - a.Height, Width - TextX - Pad, a.Height);
            else Actions.SetBounds(Width - Pad - a.Width, (Height - a.Height) / 2, a.Width + 1, a.Height);
            Actions.PerformLayout();
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(Ui.BackOf(this));
            Ui.Smooth(g);
            Color tone = Tone;
            float lift = Math.Max(1f, Ui.Sf(2));
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f - lift);
            float radius = Ui.Sf(18);
            Ui.Lift(g, r, radius, 70);
            using (var path = Ui.Round(r, radius)) {
                using (var b = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(1, Width), Math.Max(1, Height)), Ui.Mix(Ui.CardBg, tone, 0.16f), Ui.Mix(Ui.CardBg, tone, 0.03f), 0f))
                    g.FillPath(b, path);
                g.SetClip(path);
                using (var glow = new GraphicsPath()) {
                    glow.AddEllipse(-Ui.S(80), -Ui.S(90), Ui.S(320), Ui.S(260));
                    using (var b = new PathGradientBrush(glow) { CenterColor = Color.FromArgb(46, tone), SurroundColors = new[] { Color.FromArgb(0, tone) } }) g.FillPath(b, glow);
                }
                g.ResetClip();
                using (var p = new Pen(Ui.Mix(Ui.Border, tone, 0.35f), 1f)) g.DrawPath(p, path);
            }
            int top = Ui.S(24);
            int content = Content(Width);
            int block = Math.Max(Icon, content);
            int iy = top + (block - Icon) / 2;
            var ir = new Rectangle(Pad, iy, Icon, Icon);
            using (var halo = new SolidBrush(Color.FromArgb(40, tone))) g.FillEllipse(halo, ir.X - Ui.S(6), ir.Y - Ui.S(6), ir.Width + Ui.S(12), ir.Height + Ui.S(12));
            using (var b = new LinearGradientBrush(ir, Ui.Mix(tone, Color.White, 0.18f), Ui.Mix(tone, Color.Black, 0.25f), 90f)) g.FillEllipse(b, ir);
            string mark = state == State.Ok ? Ui.IcCheck : state == State.Bad ? Ui.IcCancel : state == State.Warn ? Ui.IcWarn : state == State.Busy ? Ui.IcSync : glyph;
            TextRenderer.DrawText(g, mark, Ui.Glyph(state == State.Ok || state == State.Bad ? 18 : 20), ir, Color.White, Ui.Center);
            int tw = TextW(Width), x = TextX, y = top + (block - content) / 2;
            int th = Ui.WrapHeight(title, TitleFont, tw);
            TextRenderer.DrawText(g, title, TitleFont, new Rectangle(x, y, tw, th), Ui.Ink, Ui.Wrap);
            y += th;
            if (sub != "") {
                int sh = Ui.WrapHeight(sub, SubFont, tw);
                TextRenderer.DrawText(g, sub, SubFont, new Rectangle(x, y + Ui.S(4), tw, sh), Ui.Muted, Ui.Wrap);
                y += Ui.S(4) + sh;
            }
            if (chips.Count > 0) {
                y += Ui.S(12);
                int cx = x, ch = ChipH;
                foreach (var c in chips) {
                    int w = ChipWidth(c);
                    if (cx > x && cx + w > x + tw) { cx = x; y += ch + Ui.S(6); }
                    Color ct = c.State == State.Wait || c.State == State.None ? Ui.Faint : StatusRow.ColorOf(c.State);
                    var cr = new RectangleF(cx + 0.5f, y + 0.5f, Math.Min(w, tw) - 1, ch - 1);
                    Ui.Box(g, cr, ch / 2f, Color.FromArgb(34, ct), Color.FromArgb(70, ct), 1f);
                    int dot = Ui.S(8);
                    using (var b = new SolidBrush(ct)) g.FillEllipse(b, cx + Ui.S(10), y + (ch - dot) / 2f, dot, dot);
                    Ui.Label(g, c.Text, ChipFont, new Rectangle(cx + Ui.S(10) + dot + Ui.S(8), y, Math.Min(w, tw) - Ui.S(36), ch), c.State == State.Wait || c.State == State.None ? Ui.Muted : Ui.Ink);
                    cx += w + Ui.S(8);
                }
            }
        }
    }

    internal class Fold : Stack {
        readonly Head head;
        public readonly Stack Body = new Stack(10);
        bool open;
        sealed class Head : Control {
            readonly Fold owner;
            bool hover;
            public Head(Fold owner, string text) {
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
                this.owner = owner; Text = text; Cursor = Cursors.Hand; TabStop = true;
            }
            public override Size GetPreferredSize(Size proposed) { return new Size(proposed.Width > 1 ? proposed.Width : 400, Ui.S(46)); }
            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnClick(EventArgs e) { owner.Toggle(); base.OnClick(e); }
            protected override bool IsInputKey(Keys k) { return k == Keys.Space || k == Keys.Enter || base.IsInputKey(k); }
            protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) owner.Toggle(); base.OnKeyDown(e); }
            protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
            protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
            protected override void OnPaint(PaintEventArgs e) {
                var g = e.Graphics;
                g.Clear(Ui.BackOf(this));
                Ui.Smooth(g);
                var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                Ui.Box(g, r, Ui.Sf(12), hover ? Ui.Mix(Ui.Page, Color.White, 0.05f) : Ui.Mix(Ui.Page, Color.White, 0.025f), Ui.Border, 1f);
                int d = Ui.S(16);
                TextRenderer.DrawText(g, owner.open ? "" : "", Ui.Glyph(9f), new Rectangle(Ui.S(16), (Height - d) / 2, d, d), Ui.Muted, Ui.Center);
                Ui.Label(g, Text, Ui.Semi(10), new Rectangle(Ui.S(42), 0, Width - Ui.S(58), Height), hover ? Ui.Ink : Ui.Mix(Ui.Muted, Ui.Ink, 0.4f));
                if (Focused && ShowFocusCues) Ui.Box(g, new RectangleF(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4), Ui.Sf(10), Color.Transparent, Color.FromArgb(150, Ui.Accent), Ui.Sf(1.5f));
            }
        }
        public Fold(string title) : base(10) {
            head = new Head(this, title);
            Body.Visible = false;
            Controls.Add(head);
            Controls.Add(Body);
        }
        public Fold Add(params Control[] items) { Body.Controls.AddRange(items); return this; }
        public void Toggle() {
            open = !open;
            Body.Visible = open;
            head.Invalidate();
            for (Control p = this; p != null; p = p.Parent) p.PerformLayout();
            var top = FindForm() as IFit;
            if (top != null) top.Refit();
        }
    }

    internal interface IFit { void Refit(); }

    internal class Grid : Panel {
        public int Gap;
        public int MinColumn = 300;
        public Grid(int gap) {
            Gap = Ui.S(gap);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }
        int Columns(int width) { return Math.Max(1, Math.Min(3, (width + Gap) / (Ui.S(MinColumn) + Gap))); }
        int Arrange(int width, bool apply) {
            var items = new List<Control>();
            foreach (Control c in Controls) if (Stack.IsVisibleChild(c)) items.Add(c);
            int cols = Columns(width), cw = (width - Gap * (cols - 1)) / cols, y = 0;
            for (int i = 0; i < items.Count; i += cols) {
                int h = 0;
                for (int j = i; j < Math.Min(items.Count, i + cols); j++) h = Math.Max(h, items[j].GetPreferredSize(new Size(cw, 0)).Height);
                if (apply) for (int j = i; j < Math.Min(items.Count, i + cols); j++) items[j].SetBounds((j - i) * (cw + Gap), y, cw, h);
                y += h + Gap;
            }
            return Math.Max(0, y - Gap);
        }
        protected override void OnLayout(LayoutEventArgs e) { Arrange(Math.Max(10, ClientSize.Width), true); }
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : Math.Max(Width, 10);
            return new Size(width, Arrange(width, false));
        }
    }

    internal class Tile : Card {
        readonly string glyph, title;
        public readonly StatusRow Status;
        public readonly Flow Buttons = new Flow(8);
        readonly Txt about;
        public Tile(string glyph, string title, string about, string number) {
            this.glyph = glyph; this.title = title;
            Gap = Ui.S(14);
            Padding = new Padding(Ui.S(20), Ui.S(20) + Ui.S(44) + Ui.S(14), Ui.S(20), Ui.S(20));
            this.about = new Txt(about, Ui.F(9.5f), Ui.Muted);
            Status = new StatusRow(title);
            Controls.Add(this.about);
            Controls.Add(Status);
            Controls.Add(Buttons);
            Number = number;
        }
        public string Number;
        public Tile Add(params Control[] buttons) {
            foreach (var b in buttons) { var u = b as UiButton; if (u != null) u.Compact = true; }
            Buttons.Controls.AddRange(buttons); return this;
        }
        protected override void OnLayout(LayoutEventArgs e) {
            base.OnLayout(e);
            if (!Stack.IsVisibleChild(Buttons)) return;
            int h = Buttons.GetPreferredSize(new Size(Width - Padding.Horizontal, 0)).Height;
            Buttons.SetBounds(Padding.Left, Height - Padding.Bottom - h - Ui.S(2), Width - Padding.Horizontal, h);
        }
        public override Size GetPreferredSize(Size proposed) {
            Size s = base.GetPreferredSize(proposed);
            return new Size(s.Width, s.Height + Ui.S(6));
        }
        protected override void OnPaintBackground(PaintEventArgs e) {
            base.OnPaintBackground(e);
            var g = e.Graphics;
            Ui.Smooth(g);
            State st = Status.Current;
            Color tone = st == State.Ok ? Ui.Good : st == State.Warn ? Ui.Warn : st == State.Bad ? Ui.Bad : Ui.Accent;
            int d = Ui.S(44), x = Ui.S(20), y = Ui.S(20);
            var ir = new Rectangle(x, y, d, d);
            using (var path = Ui.Round(ir, Ui.Sf(12)))
            using (var b = new LinearGradientBrush(ir, Color.FromArgb(70, tone), Color.FromArgb(26, tone), 60f)) g.FillPath(b, path);
            TextRenderer.DrawText(g, glyph, Ui.Glyph(15), ir, Ui.Mix(tone, Color.White, 0.25f), Ui.Center);
            int tx = x + d + Ui.S(14), tw = Width - tx - Ui.S(20);
            Font tf = Ui.Semi(12), nf = Ui.Semi(8.5f);
            int th = Ui.LineHeight(tf), nh = Ui.LineHeight(nf);
            int ty = y + (d - th - nh - Ui.S(2)) / 2;
            Ui.Label(g, Number, nf, new Rectangle(tx, ty, tw, nh), Ui.Faint);
            Ui.Label(g, title, tf, new Rectangle(tx, ty + nh + Ui.S(2), tw, th), Ui.Ink);
        }
    }
}
