using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace LaneReader
{
    /// <summary>A consistent two-column setting: title and concise help left, editor right-aligned.</summary>
    public sealed class SettingRow : Panel
    {
        private readonly Label titleLabel;
        private readonly Label descriptionLabel;
        private readonly Panel editorHost;
        private readonly bool child;
        private Control editor;

        public SettingRow(string title, string description, bool indented)
        {
            child = indented;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.Card;
            Margin = Padding.Empty;
            Padding = Padding.Empty;
            int left = indented ? 40 : 18;
            titleLabel = new Label
            {
                Text = title, AutoSize = false, AutoEllipsis = true,
                Font = UiTheme.MakeFont(9.75f, FontStyle.Regular),
                ForeColor = UiTheme.Text, BackColor = UiTheme.Card,
                Location = new Point(left, 8), TextAlign = ContentAlignment.MiddleLeft
            };
            descriptionLabel = new Label
            {
                Text = description, AutoSize = false, AutoEllipsis = true,
                Font = UiTheme.MakeFont(8.5f, FontStyle.Regular),
                ForeColor = UiTheme.Muted, BackColor = UiTheme.Card,
                Location = new Point(left, 31), TextAlign = ContentAlignment.MiddleLeft,
                Visible = !string.IsNullOrEmpty(description)
            };
            editorHost = new Panel { BackColor = UiTheme.Card, Margin = Padding.Empty };
            Controls.Add(titleLabel);
            Controls.Add(descriptionLabel);
            Controls.Add(editorHost);
            LayoutRow();
        }

        public string Description
        {
            get { return descriptionLabel.Text; }
            set
            {
                descriptionLabel.Text = value ?? "";
                descriptionLabel.Visible = descriptionLabel.Text.Length > 0;
                LayoutRow();
            }
        }

        public void SetEditor(Control value)
        {
            editor = value;
            if (editor == null) return;
            editor.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            editorHost.Controls.Add(editor);
            editor.EnabledChanged += delegate
            {
                titleLabel.ForeColor = editor.Enabled ? UiTheme.Text : UiTheme.Dim;
                descriptionLabel.ForeColor = editor.Enabled ? UiTheme.Muted : UiTheme.Dim;
                Invalidate();
            };
            LayoutRow();
        }

        private void LayoutRow()
        {
            if (titleLabel == null || editorHost == null) return;
            int editorWidth = editor != null ? Math.Max(44, editor.Width) : 44;
            int left = child ? 40 : 18;
            int editorX = Math.Max(left + 170, Width - editorWidth - 18);
            editorHost.SetBounds(editorX, 0, Math.Max(44, Width - editorX - 18), Height);
            if (editor != null)
            {
                int h = Math.Min(editor.Height, Height - 12);
                editor.Location = new Point(Math.Max(0, editorHost.Width - editor.Width), (Height - h) / 2);
            }
            int textWidth = Math.Max(60, editorX - left - 18);
            titleLabel.SetBounds(left, string.IsNullOrEmpty(descriptionLabel.Text) ? 0 : 7,
                textWidth, string.IsNullOrEmpty(descriptionLabel.Text) ? Height : 24);
            descriptionLabel.SetBounds(left, 30, textWidth, 18);
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            LayoutRow();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen line = new Pen(UiTheme.Separator, 1f))
                e.Graphics.DrawLine(line, child ? 40 : 18, Height - 1, Width - 18, Height - 1);
        }
    }

    /// <summary>Compact key badge and function description used by the shortcut list.</summary>
    public sealed class ShortcutRow : Panel
    {
        private readonly KeyBadge badge;
        private readonly Label action;

        public ShortcutRow(string key, string description)
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = UiTheme.Card;
            badge = new KeyBadge { Text = key, Size = new Size(key.Length > 8 ? 142 : 64, 26), Location = new Point(0, 5) };
            action = new Label
            {
                Text = description, AutoSize = false, AutoEllipsis = true,
                ForeColor = UiTheme.TextSecondary, BackColor = UiTheme.Card,
                Font = UiTheme.MakeFont(9.5f, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft, Location = new Point(badge.Width + 18, 0)
            };
            Controls.Add(badge);
            Controls.Add(action);
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            if (action != null && badge != null)
                action.Size = new Size(Math.Max(60, Width - badge.Width - 18), Height);
        }
    }

    public sealed class KeyBadge : Control
    {
        public KeyBadge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = new Font("Consolas", 9f, FontStyle.Regular);
            BackColor = UiTheme.Card;
            ForeColor = UiTheme.TextSecondary;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            UiTheme.FillRound(g, r, 4f, UiTheme.KeyBadge);
            UiTheme.DrawRound(g, r, 4f, UiTheme.FieldBorder, 1f);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, UiTheme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Two colour chips make the active skin identifiable without another dialog.</summary>
    public sealed class SkinSwatch : Control
    {
        private Color first = Color.FromArgb(73, 158, 255);
        private Color second = Color.FromArgb(237, 242, 251);

        public SkinSwatch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = UiTheme.Card;
        }

        public void SetColors(Color[] colors)
        {
            if (colors != null && colors.Length > 0)
            {
                first = colors[0];
                second = colors.Length > 1 ? colors[1] : colors[0];
            }
            else
            {
                first = Color.FromArgb(73, 158, 255);
                second = Color.FromArgb(237, 242, 251);
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            UiTheme.FillRound(e.Graphics, new RectangleF(0, 0, Width / 2f + 2, Height), 3f, first);
            UiTheme.FillRound(e.Graphics, new RectangleF(Width / 2f - 2, 0, Width / 2f + 2, Height), 3f, second);
        }
    }

    /// <summary>Dark rounded numeric editor (7px), including its spin buttons.</summary>
    public sealed class DarkNumericUpDown : NumericUpDown
    {
        private readonly TextBox textBox;
        private readonly SpinButton upButton;
        private readonly SpinButton downButton;

        public DarkNumericUpDown()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            BorderStyle = BorderStyle.None;
            BackColor = UiTheme.Field;
            ForeColor = UiTheme.Text;
            Font = UiTheme.MakeFont(9.75f, FontStyle.Regular);
            TextAlign = HorizontalAlignment.Center;
            Height = 28;
            textBox = FindNativeTextBox(this);
            if (textBox != null)
            {
                textBox.BorderStyle = BorderStyle.None;
                textBox.BackColor = UiTheme.Field;
                textBox.ForeColor = UiTheme.Text;
                textBox.Enter += delegate { Invalidate(); };
                textBox.Leave += delegate { Invalidate(); };
            }
            upButton = new SpinButton(true) { Dock = DockStyle.Right, Width = 16 };
            downButton = new SpinButton(false) { Dock = DockStyle.Right, Width = 16 };
            upButton.Click += delegate { if (Enabled) UpButton(); };
            downButton.Click += delegate { if (Enabled) DownButton(); };
            Controls.Add(upButton);
            Controls.Add(downButton);
            UpdateTextColor();
        }

        private static TextBox FindNativeTextBox(Control root)
        {
            foreach (Control c in root.Controls)
            {
                TextBox box = c as TextBox;
                if (box != null) return box;
                TextBox nested = FindNativeTextBox(c);
                if (nested != null) return nested;
            }
            return null;
        }

        private void UpdateTextColor()
        {
            if (textBox != null)
            {
                textBox.BackColor = UiTheme.Field;
                textBox.ForeColor = Enabled ? UiTheme.Text : UiTheme.Dim;
            }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (upButton != null) upButton.Enabled = Enabled;
            if (downButton != null) downButton.Enabled = Enabled;
            UpdateTextColor();
            Invalidate(true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            bool focus = ContainsFocus;
            UiTheme.DrawRound(e.Graphics, r, 7f, focus ? UiTheme.Accent : UiTheme.FieldBorder, focus ? 1.5f : 1f);
        }

        private sealed class SpinButton : Button
        {
            private readonly bool up;
            private bool hover;

            public SpinButton(bool increase)
            {
                up = increase;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                BackColor = UiTheme.Field;
                TabStop = false;
                Cursor = Cursors.Hand;
            }

            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(hover && Enabled ? UiTheme.ButtonHover : UiTheme.Field);
                float x = Width / 2f, y = Height / 2f;
                using (Pen pen = new Pen(Enabled ? UiTheme.TextSecondary : UiTheme.Dim, 1.4f))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, up
                        ? new[] { new PointF(x - 3, y + 1), new PointF(x, y - 2), new PointF(x + 3, y + 1) }
                        : new[] { new PointF(x - 3, y - 1), new PointF(x, y + 2), new PointF(x + 3, y - 1) });
                }
            }
        }
    }

    /// <summary>
    /// Keyboard-accessible slider with an editable numeric field. The NumericUpDown carries
    /// the original settings Tag, so the existing validation and persistence remain intact.
    /// </summary>
    public sealed class SliderValuePair : TableLayoutPanel
    {
        private readonly ModernSlider slider;
        private readonly DarkNumericUpDown number;
        private readonly int scale;
        private bool syncing;

        public SliderValuePair(string tag, int min, int max, int value, string suffix, int decimals)
        {
            scale = decimals == 2 ? 100 : 1;
            BackColor = UiTheme.Card;
            Margin = Padding.Empty;
            Padding = Padding.Empty;
            ColumnCount = 3;
            RowCount = 1;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70f));
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, string.IsNullOrEmpty(suffix) ? 0f : 30f));
            slider = new ModernSlider
            {
                Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, value)),
                Dock = DockStyle.Fill, AccessibleName = tag
            };
            number = new DarkNumericUpDown
            {
                Minimum = (decimal)min / scale, Maximum = (decimal)max / scale,
                DecimalPlaces = decimals, Increment = decimals == 2 ? 0.05m : 1m,
                Tag = tag, Dock = DockStyle.Fill, AccessibleName = tag
            };
            number.Value = (decimal)slider.Value / scale;
            slider.ValueChanged += delegate { SyncFromSlider(); };
            number.ValueChanged += delegate { SyncFromNumber(); };
            Controls.Add(slider, 0, 0);
            Controls.Add(number, 1, 0);
            if (!string.IsNullOrEmpty(suffix)) Controls.Add(new Label
            {
                Text = suffix, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = UiTheme.Muted, BackColor = UiTheme.Card, Margin = new Padding(4, 0, 0, 0)
            }, 2, 0);
        }

        private void SyncFromSlider()
        {
            if (syncing) return;
            syncing = true;
            decimal value = (decimal)slider.Value / scale;
            number.Value = Math.Max(number.Minimum, Math.Min(number.Maximum, value));
            syncing = false;
        }

        private void SyncFromNumber()
        {
            if (syncing) return;
            syncing = true;
            int value = (int)Math.Round(number.Value * scale);
            slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, value));
            syncing = false;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (slider != null) slider.Enabled = Enabled;
            if (number != null) number.Enabled = Enabled;
        }
    }

    /// <summary>Thin-track slider with a round thumb.</summary>
    public sealed class ModernSlider : Control
    {
        private int minimum;
        private int maximum = 100;
        private int value;
        private bool dragging;

        public event EventHandler ValueChanged;

        public ModernSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.Selectable, true);
            BackColor = UiTheme.Card;
            Cursor = Cursors.Hand;
            TabStop = true;
            Height = 30;
        }

        public int Minimum
        {
            get { return minimum; }
            set { minimum = value; if (maximum < minimum) maximum = minimum; Value = this.value; Invalidate(); }
        }

        public int Maximum
        {
            get { return maximum; }
            set { maximum = Math.Max(minimum, value); Value = this.value; Invalidate(); }
        }

        public int Value
        {
            get { return value; }
            set
            {
                int next = Math.Max(minimum, Math.Min(maximum, value));
                if (next == this.value) return;
                this.value = next;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        private void SetFromX(int x)
        {
            const int pad = 7;
            double fraction = Math.Max(0, Math.Min(1, (x - pad) / (double)Math.Max(1, Width - pad * 2)));
            Value = minimum + (int)Math.Round(fraction * (maximum - minimum));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus(); dragging = true; Capture = true; SetFromX(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) SetFromX(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false; Capture = false;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int step = Math.Max(1, (maximum - minimum) / 100);
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) Value -= step;
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) Value += step;
            else if (e.KeyCode == Keys.Home) Value = minimum;
            else if (e.KeyCode == Keys.End) Value = maximum;
            else return;
            e.Handled = true;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            const int pad = 7;
            float y = Height / 2f;
            float trackWidth = Math.Max(1f, Width - pad * 2);
            float fraction = maximum == minimum ? 0f : (value - minimum) / (float)(maximum - minimum);
            float thumbX = pad + trackWidth * fraction;
            using (Pen track = new Pen(Enabled ? UiTheme.FieldBorder : UiTheme.CardBorder, 2f))
            {
                track.StartCap = LineCap.Round; track.EndCap = LineCap.Round;
                g.DrawLine(track, pad, y, Width - pad, y);
            }
            using (Pen active = new Pen(Enabled ? UiTheme.Accent : UiTheme.Dim, 2f))
            {
                active.StartCap = LineCap.Round; active.EndCap = LineCap.Round;
                g.DrawLine(active, pad, y, thumbX, y);
            }
            using (SolidBrush thumb = new SolidBrush(Enabled ? UiTheme.Text : UiTheme.Dim))
                g.FillEllipse(thumb, thumbX - 6f, y - 6f, 12f, 12f);
            if (Focused && ShowFocusCues && Enabled)
                UiTheme.DrawRound(g, new RectangleF(1, y - 10, Width - 2, 20), 4f, UiTheme.TextSecondary, 1f);
        }
    }
}
