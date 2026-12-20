using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LaneReader
{
    /// <summary>
    /// Shared palette and drawing helpers for the settings window. New-Steam / Discord
    /// deep blue-grey dark theme: ink-window background, one slate card surface, a single
    /// #4f8ff7 accent, and low-saturation text layers.
    /// </summary>
    internal static class UiTheme
    {
        // Surfaces
        public static readonly Color Bg = Color.FromArgb(27, 31, 39);             // #1b1f27  window
        public static readonly Color Sidebar = Color.FromArgb(22, 26, 33);         // #161a21  left nav
        public static readonly Color Card = Color.FromArgb(35, 40, 51);            // #232833  card
        public static readonly Color CardBorder = Color.FromArgb(46, 53, 67);      // #2e3543  card border
        public static readonly Color Field = Color.FromArgb(23, 27, 34);           // #171b22  input background
        public static readonly Color FieldBorder = Color.FromArgb(52, 60, 77);     // #343c4d  input border / off track
        public static readonly Color Separator = Color.FromArgb(46, 53, 67);
        public static readonly Color KeyBadge = Color.FromArgb(28, 33, 44);

        // Accent
        public static readonly Color Accent = Color.FromArgb(79, 143, 247);        // #4f8ff7  on / primary
        public static readonly Color AccentHover = Color.FromArgb(96, 155, 250);
        public static readonly Color AccentPressed = Color.FromArgb(66, 128, 226);

        // Text
        public static readonly Color Text = Color.FromArgb(241, 245, 249);         // #f1f5f9  primary
        public static readonly Color TextSecondary = Color.FromArgb(154, 164, 178);// #9aa4b2  secondary
        public static readonly Color Muted = Color.FromArgb(107, 118, 134);        // #6b7686  description
        public static readonly Color Dim = Color.FromArgb(88, 97, 110);

        // Navigation / controls
        public static readonly Color NavActive = Color.FromArgb(20, 255, 255, 255);    // rgba(255,255,255,0.08)
        public static readonly Color NavHover = Color.FromArgb(13, 255, 255, 255);
        public static readonly Color Button = Color.FromArgb(52, 60, 77);              // #343c4d
        public static readonly Color ButtonHover = Color.FromArgb(61, 70, 89);
        public static readonly Color ButtonPressed = Color.FromArgb(44, 51, 65);
        public static readonly Color SwitchOff = Color.FromArgb(52, 60, 77);           // #343c4d  off switch track
        public static readonly Color SwitchKnobOff = Color.FromArgb(154, 164, 178);
        public static readonly Color ScrollThumb = Color.FromArgb(96, 154, 164, 178);  // 8px translucent scrollbar

        public const string UiFont = "Microsoft YaHei UI";

        public static Font MakeFont(float size, FontStyle style)
        {
            try { return new Font(UiFont, size, style); }
            catch { return new Font("Segoe UI", size, style); }
        }

        /// <summary>Linear interpolate between two ARGB colours; t is clamped to [0,1].</summary>
        public static Color Lerp(Color a, Color b, float t)
        {
            if (t <= 0f) return a;
            if (t >= 1f) return b;
            return Color.FromArgb(
                a.A + (int)((b.A - a.A) * t),
                a.R + (int)((b.R - a.R) * t),
                a.G + (int)((b.G - a.G) * t),
                a.B + (int)((b.B - a.B) * t));
        }

        public static GraphicsPath RoundPath(RectangleF r, float radius)
        {
            var gp = new GraphicsPath();
            float max = Math.Min(r.Width, r.Height) / 2f;
            if (radius > max) radius = max;
            if (radius < 0f) radius = 0f;
            if (radius < 0.5f)
            {
                gp.AddRectangle(r);
                return gp;
            }
            gp.AddArc(r.X, r.Y, radius * 2f, radius * 2f, 180, 90);
            gp.AddArc(r.Right - radius * 2f, r.Y, radius * 2f, radius * 2f, 270, 90);
            gp.AddArc(r.Right - radius * 2f, r.Bottom - radius * 2f, radius * 2f, radius * 2f, 0, 90);
            gp.AddArc(r.X, r.Bottom - radius * 2f, radius * 2f, radius * 2f, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color c)
        {
            if (r.Width <= 0f || r.Height <= 0f || c.A == 0) return;
            using (GraphicsPath gp = RoundPath(r, radius))
            using (SolidBrush b = new SolidBrush(c))
                g.FillPath(b, gp);
        }

        public static void DrawRound(Graphics g, RectangleF r, float radius, Color c, float width)
        {
            if (r.Width <= 0f || r.Height <= 0f || c.A == 0) return;
            using (GraphicsPath gp = RoundPath(r, radius))
            using (Pen p = new Pen(c, width))
                g.DrawPath(p, gp);
        }
    }

    /// <summary>
    /// Owner-drawn capsule switch with a short slide animation between the off
    /// (#343c4d) and on (#4f8ff7) states. Still a real CheckBox, so keyboard and the
    /// layout tests keep working; the animation only drives the visuals, never Checked.
    /// </summary>
    public sealed class ModernCheckBox : CheckBox
    {
        private readonly Timer animTimer;
        private float anim;      // 0 = off, 1 = on
        private float target;
        private bool animating;

        public ModernCheckBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoSize = false;
            Height = 26;
            BackColor = UiTheme.Card;
            ForeColor = UiTheme.Text;
            Font = UiTheme.MakeFont(9.75f, FontStyle.Regular);
            Cursor = Cursors.Hand;
            anim = 0f;
            target = 0f;
            animTimer = new Timer { Interval = 16 };
            animTimer.Tick += delegate { StepAnimation(); };
        }

        private void StepAnimation()
        {
            const float step = 0.24f;
            if (Math.Abs(target - anim) <= step)
            {
                anim = target;
                animating = false;
                animTimer.Stop();
            }
            else
            {
                anim += target > anim ? step : -step;
            }
            Invalidate();
        }

        private void StartAnimation()
        {
            target = Checked ? 1f : 0f;
            if (Math.Abs(anim - target) < 0.001f) { anim = target; return; }
            if (!animating)
            {
                animating = true;
                animTimer.Start();
            }
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            // Before the control has a handle (initial value in an object initializer)
            // jump straight to the target so the first paint is already correct.
            if (!IsHandleCreated) { anim = Checked ? 1f : 0f; target = anim; }
            else StartAnimation();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animTimer.Stop();
                animTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            bool en = Enabled;
            float trackW = 40f, trackH = 20f;
            float ty = (Height - trackH) / 2f;

            Color offTrack = en ? UiTheme.SwitchOff : Color.FromArgb(43, 49, 59);
            Color onTrack = en ? UiTheme.Accent : Color.FromArgb(58, 72, 102);
            Color track = UiTheme.Lerp(offTrack, onTrack, anim);
            RectangleF tr = new RectangleF(0.5f, ty, trackW, trackH);
            UiTheme.FillRound(g, tr, trackH / 2f, track);

            float knobD = 14f;
            float kxOff = 3f, kxOn = trackW - knobD - 3f;
            float kx = kxOff + (kxOn - kxOff) * anim;
            float ky = (Height - knobD) / 2f;
            Color offKnob = en ? UiTheme.SwitchKnobOff : Color.FromArgb(96, 106, 120);
            Color onKnob = en ? Color.White : Color.FromArgb(200, 210, 220);
            Color knob = UiTheme.Lerp(offKnob, onKnob, anim);
            using (SolidBrush kb = new SolidBrush(knob))
                g.FillEllipse(kb, kx, ky, knobD, knobD);

            Rectangle textRect = new Rectangle((int)trackW + 10, 0,
                Math.Max(0, Width - (int)trackW - 12), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, en ? UiTheme.Text : UiTheme.Dim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues && Enabled)
                UiTheme.DrawRound(g, new RectangleF(tr.X - 2f, tr.Y - 2f, tr.Width + 4f, tr.Height + 4f),
                    trackH / 2f + 2f, UiTheme.TextSecondary, 1f);
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
    }

    /// <summary>Rounded flat button: primary (accent + white) or ghost (transparent + thin border).</summary>
    public sealed class ModernButton : Button
    {
        public bool Primary;
        public bool Ghost;
        public float CornerRadius = 6f;
        private bool hovered, pressed;

        public ModernButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = UiTheme.Card;
            ForeColor = UiTheme.Text;
            Font = UiTheme.MakeFont(9.5f, FontStyle.Regular);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent) { if (mevent.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(mevent); }
        protected override void OnMouseUp(MouseEventArgs mevent) { pressed = false; Invalidate(); base.OnMouseUp(mevent); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));
            Color bg, fg, border;
            if (Primary)
            {
                bg = !Enabled ? Color.FromArgb(52, 60, 77)
                    : pressed ? UiTheme.AccentPressed : hovered ? UiTheme.AccentHover : UiTheme.Accent;
                fg = Color.White;
                border = Color.Transparent;
            }
            else if (Ghost)
            {
                bg = !Enabled ? Color.Transparent
                    : pressed ? Color.FromArgb(30, 255, 255, 255) : hovered ? Color.FromArgb(16, 255, 255, 255) : Color.Transparent;
                fg = Enabled ? UiTheme.Text : UiTheme.Dim;
                border = UiTheme.CardBorder;
            }
            else
            {
                bg = !Enabled ? Color.FromArgb(35, 40, 51)
                    : pressed ? UiTheme.ButtonPressed : hovered ? UiTheme.ButtonHover : UiTheme.Button;
                fg = Enabled ? UiTheme.Text : UiTheme.Dim;
                border = UiTheme.CardBorder;
            }
            if (bg.A > 0) UiTheme.FillRound(g, r, CornerRadius, bg);
            if (border.A > 0) UiTheme.DrawRound(g, r, CornerRadius, border, 1f);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues && Enabled)
                UiTheme.DrawRound(g, new RectangleF(1.5f, 1.5f, Math.Max(1f, Width - 3.5f), Math.Max(1f, Height - 3.5f)),
                    CornerRadius, UiTheme.TextSecondary, 1f);
        }
    }

    /// <summary>Sidebar entry: soft translucent pill when selected plus a left accent bar.</summary>
    public sealed class NavButton : Button
    {
        private bool selected;
        private bool hovered;

        public bool Selected
        {
            get { return selected; }
            set { if (selected != value) { selected = value; Invalidate(); } }
        }

        public NavButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = UiTheme.Sidebar;
            ForeColor = UiTheme.Text;
            Font = UiTheme.MakeFont(10f, FontStyle.Regular);
            TextAlign = ContentAlignment.MiddleLeft;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            RectangleF pill = new RectangleF(2f, 2f, Math.Max(1f, Width - 4f), Math.Max(1f, Height - 4f));
            if (selected)
                UiTheme.FillRound(g, pill, 8f, UiTheme.NavActive);
            else if (hovered)
                UiTheme.FillRound(g, pill, 8f, UiTheme.NavHover);
            if (selected)
                UiTheme.FillRound(g, new RectangleF(2f, (Height - 18f) / 2f, 3f, 18f), 1.5f, UiTheme.Accent);
            Color fg = selected ? UiTheme.Text : (hovered ? UiTheme.Text : UiTheme.TextSecondary);
            TextRenderer.DrawText(g, Text, Font,
                new Rectangle(26, 0, Math.Max(10, Width - 32), Height), fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues && Enabled)
                UiTheme.DrawRound(g, new RectangleF(3f, 2f, Math.Max(1f, Width - 7f), Math.Max(1f, Height - 5f)),
                    7f, UiTheme.TextSecondary, 1f);
        }
    }

    /// <summary>Rounded card: the corners are painted with the window background so the 10px radius reads cleanly.</summary>
    public sealed class CardPanel : Panel
    {
        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.Bg;
            Padding = new Padding(0);
            Margin = new Padding(0);
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));
            UiTheme.FillRound(e.Graphics, r, 10f, UiTheme.Card);
            UiTheme.DrawRound(e.Graphics, r, 10f, UiTheme.CardBorder, 1f);
        }
    }

    /// <summary>Rounded dark input shell (7px) around a borderless TextBox / NumericUpDown / ComboBox.</summary>
    public sealed class FieldBox : Panel
    {
        public readonly Control Inner;
        private bool focused;

        public FieldBox(Control inner)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.Card;
            Inner = inner;
            inner.Font = UiTheme.MakeFont(9.75f, FontStyle.Regular);
            inner.BackColor = UiTheme.Field;
            inner.ForeColor = UiTheme.Text;
            TextBox tb = inner as TextBox;
            if (tb != null) tb.BorderStyle = BorderStyle.None;
            NumericUpDown nu = inner as NumericUpDown;
            if (nu != null) { nu.BorderStyle = BorderStyle.None; nu.TextAlign = HorizontalAlignment.Left; }
            ComboBox cb = inner as ComboBox;
            if (cb != null)
            {
                cb.FlatStyle = FlatStyle.Flat;
                cb.BackColor = UiTheme.Field;
                cb.ForeColor = UiTheme.Text;
            }
            Height = 30;
            Controls.Add(inner);
            inner.Enter += delegate { focused = true; Invalidate(); };
            inner.GotFocus += delegate { focused = true; Invalidate(); };
            inner.Leave += delegate { focused = false; Invalidate(); };
            inner.LostFocus += delegate { focused = false; Invalidate(); };
            Click += delegate { if (inner.CanFocus) inner.Focus(); };
            MouseDown += delegate { if (inner.CanFocus) inner.Focus(); };
            EnabledChanged += delegate { Invalidate(); };
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (Inner == null) return;
            int h;
            ComboBox combo = Inner as ComboBox;
            if (combo != null) h = combo.PreferredHeight;
            else if (Inner is NumericUpDown) h = Height - 4;
            else h = Height - 8;
            if (h < 10) h = 10;
            int y = (Height - h) / 2;
            Inner.SetBounds(9, y, Math.Max(10, Width - 18), h);
        }

        public override string Text
        {
            get { return Inner != null ? Inner.Text : ""; }
            set { if (Inner != null) Inner.Text = value; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));
            UiTheme.FillRound(g, r, 7f, UiTheme.Field);
            bool en = Enabled;
            UiTheme.DrawRound(g, r, 7f,
                focused && en ? UiTheme.Accent : UiTheme.FieldBorder,
                focused && en ? 1.5f : 1f);
        }
    }

    /// <summary>A modern flat dropdown: rounded shell (7px), hover highlight, accent chevron.</summary>
    public sealed class ModernComboBox : Control
    {
        private readonly List<string> items = new List<string>();
        private int selected = -1;
        private bool hover;
        private ToolStripDropDown popup;

        public event EventHandler SelectedIndexChanged;

        public ModernComboBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = UiTheme.MakeFont(9.75f, FontStyle.Regular);
            BackColor = UiTheme.Card;
            ForeColor = UiTheme.Text;
            Cursor = Cursors.Hand;
            Height = 28;
            TabStop = true;
            AccessibleRole = AccessibleRole.ComboBox;
        }

        public int ItemCount { get { return items.Count; } }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                int v = value < 0 || value >= items.Count ? -1 : value;
                if (v == selected) return;
                selected = v;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public string SelectedText
        {
            get { return selected >= 0 && selected < items.Count ? items[selected] : ""; }
        }

        public void AddItems(string[] labels)
        {
            items.AddRange(labels);
            Invalidate();
        }

        public void AddItems(string label)
        {
            items.Add(label);
            Invalidate();
        }

        private void ClosePopup()
        {
            ToolStripDropDown old = popup;
            popup = null;
            if (old == null) return;
            old.Close();
            old.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ClosePopup();
            base.Dispose(disposing);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled) ClosePopup();
            Invalidate();
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus();
            ShowPopup();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.Alt && e.KeyCode == Keys.Down) { ShowPopup(); e.Handled = true; }
            else if (e.KeyCode == Keys.Down && items.Count > 0)
            { SelectedIndex = (selected + 1) % items.Count; e.Handled = true; }
            else if (e.KeyCode == Keys.Up && items.Count > 0)
            { SelectedIndex = selected <= 0 ? items.Count - 1 : selected - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Home && items.Count > 0) { SelectedIndex = 0; e.Handled = true; }
            else if (e.KeyCode == Keys.End && items.Count > 0) { SelectedIndex = items.Count - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Escape && popup != null) { ClosePopup(); e.Handled = true; }
            else if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { ShowPopup(); e.Handled = true; }
        }

        private void ShowPopup()
        {
            if (!Enabled || items.Count == 0) return;
            if (popup != null) { ClosePopup(); return; }
            popup = new ToolStripDropDown
            {
                AutoSize = true,
                Padding = Padding.Empty,
                Margin = Padding.Empty,
                BackColor = UiTheme.Card,
                DropShadowEnabled = false
            };
            ToolStripDropDown created = popup;
            created.Closed += delegate
            {
                if (ReferenceEquals(popup, created)) popup = null;
                created.Dispose();
            };
            for (int i = 0; i < items.Count; i++)
            {
                int idx = i;
                var host = new ToolStripControlHost(new DropRow(this, items[i], i == selected))
                {
                    AutoSize = true, Margin = Padding.Empty, Padding = Padding.Empty
                };
                ToolStripItem item = host;
                item.Click += delegate { SelectedIndex = idx; ClosePopup(); };
                popup.Items.Add(item);
            }
            popup.Show(this, new Point(0, Height + 2));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));
            UiTheme.FillRound(g, r, 7f, Enabled ? (hover ? UiTheme.ButtonHover : UiTheme.Field) : UiTheme.Field);
            bool focused = Focused;
            UiTheme.DrawRound(g, r, 7f, focused && Enabled ? UiTheme.Accent : UiTheme.FieldBorder, focused && Enabled ? 1.5f : 1f);
            string text = SelectedText;
            Rectangle textRect = new Rectangle(10, 0, Math.Max(4, Width - 34), Height);
            TextRenderer.DrawText(g, text, Font, textRect, Enabled ? UiTheme.Text : UiTheme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            // Chevron
            float cx = Width - 16f, cy = Height / 2f;
            using (Pen p = new Pen(Enabled ? UiTheme.TextSecondary : UiTheme.Dim, 1.6f))
            {
                p.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                p.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                g.DrawLines(p, new PointF[] { new PointF(cx - 4f, cy - 2f), new PointF(cx, cy + 2f), new PointF(cx + 4f, cy - 2f) });
            }
        }

        private sealed class DropRow : Control
        {
            private readonly string text;
            private readonly bool active;
            private bool hover;

            public DropRow(Control owner, string text, bool active)
            {
                this.text = text;
                this.active = active;
                Font = UiTheme.MakeFont(9.75f, FontStyle.Regular);
                Height = 30;
                Width = 220;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.OptimizedDoubleBuffer, true);
            }

            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(UiTheme.Card);
                if (active || hover)
                {
                    UiTheme.FillRound(g, new RectangleF(2f, 2f, Width - 4f, Height - 4f), 6f,
                        active ? Color.FromArgb(36, 52, 80) : UiTheme.ButtonHover);
                    if (active)
                        UiTheme.FillRound(g, new RectangleF(4f, 6f, 3f, Height - 12f), 1.5f, UiTheme.Accent);
                }
                TextRenderer.DrawText(g, text, Font, new Rectangle(14, 0, Width - 20, Height),
                    active ? UiTheme.Text : UiTheme.TextSecondary,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }

    /// <summary>
    /// Auto-scrolling panel with a themed 8px translucent rounded scrollbar. The native
    /// scrollbar is kept for interaction (click / drag still work); we only repaint its
    /// non-client strip so it never shows the light OS chrome.
    /// </summary>
    internal sealed class ThemedScrollPanel : Panel
    {
        private const int WM_NCPAINT = 0x0085;
        private const int WM_VSCROLL = 0x0115;
        private const int WM_HSCROLL = 0x0114;
        private const int WM_MOUSEWHEEL = 0x020A;
        private const int WM_SIZE = 0x0005;

        private const int SB_HORZ = 0;
        private const int SB_VERT = 1;
        private const int SIF_RANGE = 0x1;
        private const int SIF_PAGE = 0x2;
        private const int SIF_POS = 0x4;
        private const int SIF_TRACKPOS = 0x10;
        private const int SIF_ALL = SIF_RANGE | SIF_PAGE | SIF_POS | SIF_TRACKPOS;

        private const int ThumbThickness = 8;

        [StructLayout(LayoutKind.Sequential)]
        private struct SCROLLINFO
        {
            public int cbSize;
            public int fMask;
            public int nMin;
            public int nMax;
            public int nPage;
            public int nPos;
            public int nTrackPos;
        }

        [DllImport("user32.dll")]
        private static extern bool GetScrollInfo(IntPtr hWnd, int nBar, ref SCROLLINFO si);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDC(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        public ThemedScrollPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoScroll = true;
            BackColor = UiTheme.Bg;
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_NCPAINT:
                    base.WndProc(ref m);
                    PaintScrollbars();
                    return;
                case WM_VSCROLL:
                case WM_HSCROLL:
                case WM_MOUSEWHEEL:
                case WM_SIZE:
                    base.WndProc(ref m);
                    PaintScrollbars();
                    return;
            }
            base.WndProc(ref m);
        }

        private void PaintScrollbars()
        {
            if (!IsHandleCreated || IsDisposed) return;
            int cliW = ClientSize.Width;
            int cliH = ClientSize.Height;
            int vw = Width - cliW;    // vertical scrollbar strip width (0 when hidden)
            int hh = Height - cliH;   // horizontal scrollbar strip height (0 when hidden)
            if (vw <= 0 && hh <= 0) return;

            IntPtr hdc = GetWindowDC(Handle);
            if (hdc == IntPtr.Zero) return;
            try
            {
                using (Graphics g = Graphics.FromHdc(hdc))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (SolidBrush bg = new SolidBrush(UiTheme.Bg))
                    {
                        if (vw > 0)
                        {
                            Rectangle strip = new Rectangle(cliW, 0, vw, cliH);
                            g.FillRectangle(bg, strip);
                            DrawThumb(g, SB_VERT, strip);
                        }
                        if (hh > 0)
                        {
                            Rectangle strip = new Rectangle(0, cliH, cliW, hh);
                            g.FillRectangle(bg, strip);
                            DrawThumb(g, SB_HORZ, strip);
                        }
                        if (vw > 0 && hh > 0)
                            g.FillRectangle(bg, new Rectangle(cliW, cliH, vw, hh));
                    }
                }
            }
            finally
            {
                ReleaseDC(Handle, hdc);
            }
        }

        private void DrawThumb(Graphics g, int bar, Rectangle strip)
        {
            SCROLLINFO si = new SCROLLINFO();
            si.cbSize = Marshal.SizeOf(typeof(SCROLLINFO));
            si.fMask = SIF_ALL;
            if (!GetScrollInfo(Handle, bar, ref si)) return;

            bool vert = bar == SB_VERT;
            int trackLen = vert ? strip.Height : strip.Width;
            if (trackLen <= 0) return;

            int range = si.nMax - si.nMin;
            int page = Math.Max(1, si.nPage);
            float thumbLen = trackLen * (float)page / (range + page);
            if (thumbLen < 24f) thumbLen = 24f;
            if (thumbLen > trackLen) thumbLen = trackLen;

            float frac = range > 0 ? (float)(si.nPos - si.nMin) / range : 0f;
            if (frac < 0f) frac = 0f;
            if (frac > 1f) frac = 1f;
            float offset = frac * (trackLen - thumbLen);

            RectangleF thumb;
            if (vert)
            {
                float x = strip.X + (strip.Width - ThumbThickness) / 2f;
                thumb = new RectangleF(x, strip.Y + offset, ThumbThickness, thumbLen);
            }
            else
            {
                float y = strip.Y + (strip.Height - ThumbThickness) / 2f;
                thumb = new RectangleF(strip.X + offset, y, thumbLen, ThumbThickness);
            }
            UiTheme.FillRound(g, thumb, ThumbThickness / 2f, UiTheme.ScrollThumb);
        }
    }
}
