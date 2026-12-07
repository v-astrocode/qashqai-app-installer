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

        public static readonly Color Page = Color.FromArgb(244, 246, 251);
        public static readonly Color CardBg = Color.White;
        public static readonly Color Border = Color.FromArgb(226, 230, 239);
        public static readonly Color Ink = Color.FromArgb(17, 24, 39);
        public static readonly Color Muted = Color.FromArgb(100, 110, 128);
        public static readonly Color Accent = Color.FromArgb(79, 70, 229);
        public static readonly Color AccentDark = Color.FromArgb(67, 56, 202);
        public static readonly Color AccentSoft = Color.FromArgb(238, 237, 253);
        public static readonly Color Teal = Color.FromArgb(8, 178, 210);
        public static readonly Color Good = Color.FromArgb(16, 163, 110);
        public static readonly Color GoodSoft = Color.FromArgb(225, 247, 238);
        public static readonly Color Warn = Color.FromArgb(217, 119, 6);
        public static readonly Color WarnSoft = Color.FromArgb(254, 243, 224);
        public static readonly Color Bad = Color.FromArgb(220, 38, 38);
        public static readonly Color BadSoft = Color.FromArgb(254, 232, 232);
        public static readonly Color Side = Color.FromArgb(15, 18, 38);
        public static readonly Color SideText = Color.FromArgb(203, 210, 225);

        public static readonly string FontName = "Segoe UI";
        public static readonly string SemiName = "Segoe UI Semibold";
        public static readonly string GlyphName = "Segoe MDL2 Assets";
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        public static Font F(float size) { return Get(FontName, size, FontStyle.Regular); }
        public static Font Semi(float size) { return Get(SemiName, size, FontStyle.Regular); }
        public static Font Bold(float size) { return Get(FontName, size, FontStyle.Bold); }
        public static Font Glyph(float size) { return Get(GlyphName, size, FontStyle.Regular); }
        public static Font Mono(float size) { return Get("Consolas", size, FontStyle.Regular); }
        static Font Get(string name, float size, FontStyle style) {
            string key = name + "|" + size + "|" + style;
            Font f;
            if (!fonts.TryGetValue(key, out f)) {
                try { f = new Font(name, size, style); } catch (Exception) { f = new Font(FontName, size, style); }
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
            IcKey = "", IcLog = "", IcPhone = "", IcGlobe = "";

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
        protected override void OnLayout(LayoutEventArgs e) {
            int y = Padding.Top, inner = Math.Max(10, ClientSize.Width - Padding.Horizontal);
            bool first = true;
            foreach (Control c in Controls) {
                if (!IsVisibleChild(c)) continue;
                if (!first) y += Gap;
                first = false;
                int h = c.GetPreferredSize(new Size(inner, 0)).Height;
                c.SetBounds(Padding.Left, y, inner, h);
                y += h;
            }
        }
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : Width;
            return new Size(width, Arrange(width, false));
        }
    }

    internal class Flow : Panel {
        public int Gap;
        public Flow() : this(8) { }
        public Flow(int gap) { Gap = Ui.S(gap); }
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
        public Card() : base(10) {
            Padding = new Padding(Ui.S(20), Ui.S(16), Ui.S(20), Ui.S(18));
            BackColor = Ui.CardBg;
        }
        public Card Tint(Color fill, Color edge) { Fill = fill; Edge = edge; BackColor = fill; Invalidate(); return this; }
        protected override void OnPaintBackground(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(Ui.BackOf(this));
            Ui.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Ui.Round(r, Ui.Sf(12)))
            using (var brush = new SolidBrush(Fill))
            using (var pen = new Pen(Edge)) { g.FillPath(brush, path); g.DrawPath(pen, path); }
        }
    }

    internal class Txt : Control {
        public TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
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
        bool hover, down;
        public UiButton(string text, string glyph, Look kind) {
            Text = text; Glyph = glyph; Kind = kind;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = Ui.Semi(10); Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        }
        public override Size GetPreferredSize(Size proposed) {
            Size t = TextRenderer.MeasureText(Text ?? "", Font);
            int glyph = String.IsNullOrEmpty(Glyph) ? 0 : Ui.S(24);
            return new Size(t.Width + Ui.S(32) + glyph, Math.Max(Ui.S(40), t.Height + Ui.S(18)));
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(Ui.BackOf(this));
            Ui.Smooth(g);
            Color fill, text, edge;
            switch (Kind) {
                case Look.Primary: fill = Ui.Accent; text = Color.White; edge = fill; break;
                case Look.Danger: fill = Ui.Bad; text = Color.White; edge = fill; break;
                case Look.Success: fill = Ui.Good; text = Color.White; edge = fill; break;
                case Look.Ghost: fill = Ui.BackOf(this); text = Ui.Accent; edge = fill; break;
                default: fill = Color.White; text = Ui.Ink; edge = Ui.Border; break;
            }
            if (!Enabled) {
                fill = Kind == Look.Ghost ? fill : Color.FromArgb(235, 237, 242);
                text = Color.FromArgb(160, 166, 178); edge = Kind == Look.Ghost ? fill : Color.FromArgb(225, 228, 235);
            } else if (down) {
                fill = Kind == Look.Secondary || Kind == Look.Ghost ? Ui.Mix(fill, Ui.Accent, 0.14f) : Ui.Mix(fill, Color.Black, 0.18f);
            } else if (hover) {
                fill = Kind == Look.Secondary || Kind == Look.Ghost ? Ui.Mix(fill, Ui.Accent, 0.07f) : Ui.Mix(fill, Color.Black, 0.09f);
                if (Kind == Look.Secondary) edge = Ui.Mix(Ui.Border, Ui.Accent, 0.4f);
            }
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Ui.Round(r, Ui.Sf(9)))
            using (var b = new SolidBrush(fill))
            using (var p = new Pen(edge)) { g.FillPath(b, path); g.DrawPath(p, path); }
            if (Focused && ShowFocusCues && Enabled) {
                var fr = new RectangleF(2.5f, 2.5f, Width - 5.5f, Height - 5.5f);
                using (var path = Ui.Round(fr, Ui.Sf(7)))
                using (var p = new Pen(Color.FromArgb(Kind == Look.Secondary || Kind == Look.Ghost ? 140 : 200, Kind == Look.Secondary || Kind == Look.Ghost ? Ui.Accent : Color.White), 1.4f) { DashStyle = DashStyle.Dot })
                    g.DrawPath(p, path);
            }
            Size t = TextRenderer.MeasureText(Text ?? "", Font);
            int glyph = String.IsNullOrEmpty(Glyph) ? 0 : Ui.S(24);
            int x = (Width - t.Width - glyph) / 2;
            if (glyph > 0) {
                var gr = new Rectangle(x, 0, Ui.S(20), Height);
                TextRenderer.DrawText(g, Glyph, Ui.Glyph(10.5f), gr, text, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x + glyph, 0, t.Width + 2, Height), text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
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
        int ActionWidth { get { return Action != null && Stack.IsVisibleChild(Action) ? Action.GetPreferredSize(Size.Empty).Width + Ui.S(12) : 0; } }
        int TextWidth(int width) { return Math.Max(40, width - Ui.S(36) - ActionWidth); }
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : 500, tw = TextWidth(width);
            int h = TextRenderer.MeasureText(title, Ui.Semi(10), new Size(tw, Int32.MaxValue), Wrap).Height;
            if (detail != "") h += Ui.S(1) + TextRenderer.MeasureText(detail, Ui.F(9.5f), new Size(tw, Int32.MaxValue), Wrap).Height;
            int action = Action != null && Stack.IsVisibleChild(Action) ? Action.GetPreferredSize(Size.Empty).Height : 0;
            return new Size(width, Math.Max(Math.Max(h, Ui.S(26)), action) + Ui.S(2));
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
                case State.Busy: case State.Info: return Ui.Accent;
                default: return Color.FromArgb(170, 176, 190);
            }
        }
        public static string GlyphOf(State s) {
            switch (s) {
                case State.Ok: return Ui.IcCheck;
                case State.Warn: return "!";
                case State.Bad: return Ui.IcCancel;
                case State.Busy: return "";
                case State.Info: return "i";
                default: return "";
            }
        }
        public static void DrawBadge(Graphics g, Rectangle r, State s) {
            Color c = ColorOf(s);
            Ui.Smooth(g);
            if (s == State.Wait || s == State.None) {
                using (var p = new Pen(c, Ui.Sf(1.6f))) g.DrawEllipse(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
                return;
            }
            using (var b = new SolidBrush(c)) g.FillEllipse(b, r);
            string glyph = GlyphOf(s);
            bool letter = glyph == "!" || glyph == "i";
            TextRenderer.DrawText(g, glyph, letter ? Ui.Bold(9.5f) : Ui.Glyph(8f), r, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(Ui.BackOf(this));
            int d = Ui.S(22);
            DrawBadge(g, new Rectangle(0, Ui.S(1), d, d), state);
            int tw = TextWidth(Width), x = Ui.S(36);
            Size th = TextRenderer.MeasureText(title, Ui.Semi(10), new Size(tw, Int32.MaxValue), Wrap);
            TextRenderer.DrawText(g, title, Ui.Semi(10), new Rectangle(x, Ui.S(2), tw, th.Height), Ui.Ink, Wrap);
            if (detail != "")
                TextRenderer.DrawText(g, detail, Ui.F(9.5f), new Rectangle(x, Ui.S(3) + th.Height, tw, Height), Ui.Muted, Wrap);
        }
    }

    internal class Field : Control {
        string caption, value;
        readonly UiButton copy;
        public Field(string caption) {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            this.caption = caption; value = "—";
            copy = new UiButton("Копировать", Ui.IcCopy, Look.Secondary);
            copy.Click += (s, e) => { if (value != "—") { Ui.Copy(value); copy.Text = "Скопировано"; copy.Invalidate(); } };
            copy.MouseLeave += (s, e) => { if (copy.Text != "Копировать") { copy.Text = "Копировать"; copy.Invalidate(); } };
            Controls.Add(copy);
        }
        public string Value {
            get { return value; }
            set { string v = String.IsNullOrEmpty(value) ? "—" : value; if (v == this.value) return; this.value = v; copy.Enabled = v != "—"; Invalidate(); }
        }
        public override Size GetPreferredSize(Size proposed) {
            return new Size(proposed.Width > 1 ? proposed.Width : 400, Ui.S(58));
        }
        protected override void OnLayout(LayoutEventArgs e) {
            Size s = copy.GetPreferredSize(Size.Empty);
            copy.SetBounds(Width - s.Width - Ui.S(10), (Height - s.Height) / 2, s.Width, s.Height);
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(Ui.BackOf(this));
            Ui.Smooth(g);
            using (var path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Ui.Sf(10)))
            using (var b = new SolidBrush(Color.FromArgb(247, 248, 252)))
            using (var p = new Pen(Ui.Border)) { g.FillPath(b, path); g.DrawPath(p, path); }
            TextRenderer.DrawText(g, caption, Ui.F(8.5f), new Point(Ui.S(14), Ui.S(8)), Ui.Muted);
            TextRenderer.DrawText(g, value, Ui.Semi(13), new Rectangle(Ui.S(13), Ui.S(23), Width - Ui.S(160), Ui.S(30)), Ui.Ink,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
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
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : 500;
            int tw = width - Ui.S(120);
            int h = TextRenderer.MeasureText(title, Ui.Semi(12), new Size(tw, Int32.MaxValue), Wrap).Height +
                TextRenderer.MeasureText(body, Ui.F(9.5f), new Size(tw, Int32.MaxValue), Wrap).Height + Ui.S(40);
            return new Size(width, Math.Max(Ui.S(96), h));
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
            Color edge = Selected ? Ui.Accent : hover ? Ui.Mix(Ui.Border, Ui.Accent, 0.45f) : Ui.Border;
            Color fill = Selected ? Color.FromArgb(248, 247, 255) : Color.White;
            var r = new RectangleF(1, 1, Width - 2.5f, Height - 2.5f);
            using (var path = Ui.Round(r, Ui.Sf(14)))
            using (var b = new SolidBrush(fill))
            using (var p = new Pen(edge, Selected ? Ui.Sf(2) : 1f)) { g.FillPath(b, path); g.DrawPath(p, path); }
            int icon = Ui.S(52);
            var ir = new Rectangle(Ui.S(22), (Height - icon) / 2, icon, icon);
            using (var path = Ui.Round(ir, Ui.Sf(14)))
            using (var b = new LinearGradientBrush(ir, Selected ? Ui.Accent : Color.FromArgb(236, 238, 248), Selected ? Ui.Teal : Color.FromArgb(226, 232, 246), 45f))
                g.FillPath(b, path);
            TextRenderer.DrawText(g, glyph, Ui.Glyph(18), ir, Selected ? Color.White : Ui.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            int tx = Ui.S(94), tw = Width - Ui.S(120);
            Size th = TextRenderer.MeasureText(title, Ui.Semi(12), new Size(tw, Int32.MaxValue), Wrap);
            Size bh = TextRenderer.MeasureText(body, Ui.F(9.5f), new Size(tw, Int32.MaxValue), Wrap);
            int y = (Height - th.Height - bh.Height - Ui.S(4)) / 2;
            TextRenderer.DrawText(g, title, Ui.Semi(12), new Rectangle(tx, y, tw, th.Height), Ui.Ink, Wrap);
            TextRenderer.DrawText(g, body, Ui.F(9.5f), new Rectangle(tx, y + th.Height + Ui.S(4), tw, bh.Height), Ui.Muted, Wrap);
            if (Selected) {
                var cr = new Rectangle(Width - Ui.S(38), Ui.S(14), Ui.S(22), Ui.S(22));
                StatusRow.DrawBadge(g, cr, State.Ok);
            }
            if (Focused && ShowFocusCues) {
                using (var path = Ui.Round(new RectangleF(4, 4, Width - 9, Height - 9), Ui.Sf(11)))
                using (var p = new Pen(Color.FromArgb(120, Ui.Accent)) { DashStyle = DashStyle.Dot }) g.DrawPath(p, path);
            }
        }
    }

    internal class Spinner : Control {
        readonly Timer timer = new Timer { Interval = 40 };
        float angle;
        public Spinner() {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            timer.Tick += (s, e) => { angle = (angle + 18) % 360; Invalidate(); };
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
            using (var p = new Pen(Color.FromArgb(40, Ui.Accent), w)) g.DrawEllipse(p, r);
            using (var p = new Pen(Ui.Accent, w) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, r, angle, 100);
        }
        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    }

    internal class StepNav : Control {
        public sealed class Item { public string Title, Note = ""; public State Mark; }
        public readonly List<Item> Items = new List<Item>();
        public int Current;
        public string Footer = "", FooterNote = "";
        public State FooterState;
        public event Action<int> Picked;
        int hover = -1;
        Image logo;
        public StepNav() {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Stream s = Ui.Resource("logo.png");
            if (s != null) { try { logo = Image.FromStream(s); } catch (Exception) { } }
        }
        int Top0 { get { return Ui.S(112); } }
        int RowH { get { return Ui.S(58); } }
        int HitTest(Point p) {
            if (p.Y < Top0) return -1;
            int i = (p.Y - Top0) / RowH;
            return i >= 0 && i < Items.Count ? i : -1;
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            int h = HitTest(e.Location);
            if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) {
            int h = HitTest(e.Location);
            if (h >= 0 && Picked != null) Picked(h);
            base.OnMouseClick(e);
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            Ui.Smooth(g);
            using (var bg = new LinearGradientBrush(ClientRectangle, Color.FromArgb(17, 20, 46), Color.FromArgb(10, 12, 28), 90f))
                g.FillRectangle(bg, ClientRectangle);
            using (var glow = new GraphicsPath()) {
                glow.AddEllipse(-Width * 0.6f, -Ui.S(140), Width * 1.8f, Ui.S(320));
                using (var b = new PathGradientBrush(glow) { CenterColor = Color.FromArgb(60, 79, 70, 229), SurroundColors = new[] { Color.FromArgb(0, 79, 70, 229) } })
                    g.FillPath(b, glow);
            }
            int pad = Ui.S(22);
            if (logo != null) {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(logo, new Rectangle(pad, Ui.S(28), Ui.S(44), Ui.S(44)));
            }
            TextRenderer.DrawText(g, "Qashqai", Ui.Semi(14), new Point(pad + Ui.S(54), Ui.S(26)), Color.White);
            TextRenderer.DrawText(g, "установка приложений", Ui.F(9), new Point(pad + Ui.S(56), Ui.S(52)), Color.FromArgb(150, 160, 190));
            for (int i = 0; i < Items.Count; i++) {
                var it = Items[i];
                int y = Top0 + i * RowH;
                var row = new Rectangle(Ui.S(12), y + Ui.S(3), Width - Ui.S(24), RowH - Ui.S(6));
                if (i == Current || i == hover) {
                    using (var path = Ui.Round(row, Ui.Sf(10)))
                    using (var b = new SolidBrush(i == Current ? Color.FromArgb(44, 48, 92) : Color.FromArgb(28, 32, 64)))
                        g.FillPath(b, path);
                    if (i == Current)
                        using (var b = new SolidBrush(Color.FromArgb(129, 140, 248)))
                            g.FillRectangle(b, row.X, row.Y + Ui.S(12), Ui.S(3), row.Height - Ui.S(24));
                }
                int d = Ui.S(28), cx = Ui.S(26), cy = y + (RowH - d) / 2;
                if (i < Items.Count - 1)
                    using (var p = new Pen(Color.FromArgb(55, 62, 100), Ui.Sf(1.5f)))
                        g.DrawLine(p, cx + d / 2, cy + d + Ui.S(4), cx + d / 2, cy + RowH - Ui.S(4));
                var circle = new Rectangle(cx, cy, d, d);
                if (it.Mark == State.Ok) {
                    using (var b = new SolidBrush(Ui.Good)) g.FillEllipse(b, circle);
                    TextRenderer.DrawText(g, Ui.IcCheck, Ui.Glyph(9.5f), circle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                } else if (it.Mark == State.Warn || it.Mark == State.Bad) {
                    using (var b = new SolidBrush(it.Mark == State.Warn ? Ui.Warn : Ui.Bad)) g.FillEllipse(b, circle);
                    TextRenderer.DrawText(g, "!", Ui.Bold(10), circle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                } else {
                    bool cur = i == Current;
                    using (var b = new SolidBrush(cur ? Ui.Accent : Color.FromArgb(30, 34, 66))) g.FillEllipse(b, circle);
                    using (var p = new Pen(cur ? Color.FromArgb(129, 140, 248) : Color.FromArgb(70, 78, 120), Ui.Sf(1.4f))) g.DrawEllipse(p, circle);
                    TextRenderer.DrawText(g, (i + 1).ToString(), Ui.Semi(9.5f), circle, cur ? Color.White : Color.FromArgb(160, 168, 200),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                int tx = cx + d + Ui.S(14), tw = Width - tx - Ui.S(18);
                TextRenderer.DrawText(g, it.Title, Ui.Semi(10), new Rectangle(tx, y + Ui.S(10), tw, Ui.S(22)),
                    i == Current ? Color.White : Ui.SideText, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                Color note = it.Mark == State.Ok ? Color.FromArgb(110, 215, 170) : it.Mark == State.Warn ? Color.FromArgb(250, 190, 90) :
                    it.Mark == State.Bad ? Color.FromArgb(250, 130, 130) : Color.FromArgb(130, 140, 175);
                TextRenderer.DrawText(g, it.Note, Ui.F(8.5f), new Rectangle(tx, y + Ui.S(31), tw, Ui.S(20)), note,
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            if (Footer != "") {
                var box = new Rectangle(Ui.S(14), Height - Ui.S(84), Width - Ui.S(28), Ui.S(66));
                using (var path = Ui.Round(box, Ui.Sf(12)))
                using (var b = new SolidBrush(Color.FromArgb(26, 30, 60)))
                using (var p = new Pen(Color.FromArgb(48, 54, 96))) { g.FillPath(b, path); g.DrawPath(p, path); }
                Color dot = FooterState == State.Ok ? Color.FromArgb(52, 211, 153) : FooterState == State.Warn ? Color.FromArgb(251, 191, 36) : Color.FromArgb(120, 128, 160);
                using (var b = new SolidBrush(Color.FromArgb(60, dot))) g.FillEllipse(b, box.X + Ui.S(12), box.Y + Ui.S(14), Ui.S(14), Ui.S(14));
                using (var b = new SolidBrush(dot)) g.FillEllipse(b, box.X + Ui.S(15), box.Y + Ui.S(17), Ui.S(8), Ui.S(8));
                TextRenderer.DrawText(g, Footer, Ui.Semi(9.5f), new Rectangle(box.X + Ui.S(34), box.Y + Ui.S(10), box.Width - Ui.S(42), Ui.S(22)), Color.White, TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, FooterNote, Ui.F(8.5f), new Rectangle(box.X + Ui.S(34), box.Y + Ui.S(32), box.Width - Ui.S(42), Ui.S(30)),
                    Color.FromArgb(150, 160, 190), TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
            }
        }
        protected override void Dispose(bool disposing) { if (disposing && logo != null) logo.Dispose(); base.Dispose(disposing); }
    }
}
