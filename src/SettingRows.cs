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
        private int editorWidth;
        private int editorHeight;

        public SettingRow(string title, string description, bool indented)
        {
            child = indented;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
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
            editorWidth = Math.Max(44, value.Width);
            editorHeight = Math.Max(12, value.Height);
            editor.Anchor = AnchorStyles.Top | AnchorStyles.Left;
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
            int preferredWidth = editor != null ? Math.Max(44, editorWidth) : 44;
            int left = child ? 40 : 18;
            int editorX = Width - preferredWidth - 18;
            int labelWidth = Math.Max(120, (int)(Width * 0.40f));
            if (editorX - left < labelWidth + 14) labelWidth = Math.Max(80, editorX - left - 14);
            editorHost.SetBounds(editorX, 0, Math.Max(44, Width - editorX - 18), Height);
            if (editor != null)
            {
                int h = Math.Min(editorHeight, Math.Max(12, Height - 12));
                int w = Math.Min(preferredWidth, editorHost.Width);
                editor.SetBounds(Math.Max(0, editorHost.Width - w), (Height - h) / 2, w, h);
            }
            int textWidth = labelWidth;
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

    /// <summary>
    /// Borderless dark numeric editor built on a plain TextBox: no child controls, no step
    /// buttons and no reserved right-hand strip. The field is hosted inside a FieldBox that
    /// provides the shared rounded shell and focus border.
    /// </summary>
    public sealed class DarkNumericUpDown : TextBox
    {
        private decimal minimum;
        private decimal maximum = 100m;
        private decimal increment = 1m;
        private decimal value;
        private int decimalPlaces;
        private bool syncing;

        public event EventHandler ValueChanged;

        public DarkNumericUpDown()
        {
            AutoSize = false;
            BorderStyle = BorderStyle.None;
            BackColor = UiTheme.Field;
            ForeColor = UiTheme.Text;
            Font = UiTheme.MakeFont(9.75f, FontStyle.Regular);
            TextAlign = HorizontalAlignment.Left;
            ShortcutsEnabled = true;
            MaxLength = 20;
            syncing = true;
            Text = FormatValue(value);
            syncing = false;
        }

        public decimal Minimum
        {
            get { return minimum; }
            set
            {
                minimum = value;
                if (maximum < minimum) maximum = minimum;
                Value = this.value;
            }
        }

        public decimal Maximum
        {
            get { return maximum; }
            set
            {
                maximum = value < minimum ? minimum : value;
                Value = this.value;
            }
        }

        public decimal Increment
        {
            get { return increment; }
            set { increment = value > 0m ? value : 1m; }
        }

        public int DecimalPlaces
        {
            get { return decimalPlaces; }
            set
            {
                int next = value;
                if (next < 0) next = 0;
                if (next > 6) next = 6;
                if (next == decimalPlaces) return;
                decimalPlaces = next;
                UpdateText();
            }
        }

        public decimal Value
        {
            get { return value; }
            set
            {
                decimal clamped = Clamp(value);
                bool changed = clamped != this.value;
                this.value = clamped;
                UpdateText();
                if (changed) OnValueChanged();
            }
        }

        private void OnValueChanged()
        {
            EventHandler handler = ValueChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private decimal Clamp(decimal v)
        {
            if (v < minimum) v = minimum;
            if (v > maximum) v = maximum;
            return v;
        }

        private string FormatValue(decimal v)
        {
            decimal rounded = Math.Round(v, decimalPlaces);
            return rounded.ToString("F" + decimalPlaces.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentCulture);
        }

        private void UpdateText()
        {
            string formatted = FormatValue(value);
            if (string.Equals(Text, formatted, StringComparison.Ordinal)) return;
            syncing = true;
            Text = formatted;
            syncing = false;
        }

        private static bool TryParseValue(string text, out decimal result)
        {
            if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out result)) return true;
            return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out result);
        }

        private void CommitAndFormat()
        {
            decimal parsed;
            decimal next = TryParseValue(Text.Trim(), out parsed)
                ? Clamp(Math.Round(parsed, decimalPlaces))
                : value;
            bool changed = next != value;
            value = next;
            UpdateText();
            if (changed) OnValueChanged();
        }

        private void Step(int direction)
        {
            decimal next = Clamp(Math.Round(value + increment * direction, decimalPlaces));
            bool changed = next != value;
            value = next;
            UpdateText();
            if (changed) OnValueChanged();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (syncing) return;
            decimal parsed;
            if (!TryParseValue(Text.Trim(), out parsed)) return;
            if (parsed < minimum || parsed > maximum) return;
            decimal next = Clamp(Math.Round(parsed, decimalPlaces));
            if (next == value) return;
            value = next;
            OnValueChanged();
        }

        protected override void OnLeave(EventArgs e)
        {
            CommitAndFormat();
            base.OnLeave(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled) return;
            if (e.KeyCode == Keys.Up) { Step(1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { Step(-1); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter)
            {
                CommitAndFormat();
                SelectAll();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!Enabled || !Focused) return;
            Step(e.Delta > 0 ? 1 : -1);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            SelectAll();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            ForeColor = Enabled ? UiTheme.Text : UiTheme.Dim;
            BackColor = UiTheme.Field;
        }
    }

    /// <summary>
    /// Keyboard-accessible slider with an editable numeric field. The numeric editor carries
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
            RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            slider = new ModernSlider
            {
                Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, value)),
                Dock = DockStyle.Fill, AccessibleName = tag
            };
            number = new DarkNumericUpDown
            {
                Minimum = (decimal)min / scale, Maximum = (decimal)max / scale,
                DecimalPlaces = decimals, Increment = decimals == 2 ? 0.05m : 1m,
                Tag = tag, AccessibleName = tag
            };
            number.Value = (decimal)slider.Value / scale;
            slider.ValueChanged += delegate { SyncFromSlider(); };
            number.ValueChanged += delegate { SyncFromNumber(); };
            FieldBox numberBox = new FieldBox(number)
            {
                Dock = DockStyle.Fill, Margin = new Padding(2, 2, 0, 2), BackColor = UiTheme.Card
            };
            Controls.Add(slider, 0, 0);
            Controls.Add(numberBox, 1, 0);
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
            int left = 7;
            int right = Math.Max(left + 1, Width - 7);
            if (x < left) x = left;
            if (x > right) x = right;
            double fraction = (x - left) / (double)(right - left);
            int next = minimum + (int)Math.Round(fraction * (maximum - minimum));
            if (next < minimum) next = minimum;
            if (next > maximum) next = maximum;
            Value = next;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left || Width <= 14) return;
            Focus(); dragging = true; Capture = true; SetFromX(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging && Enabled) SetFromX(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            dragging = false; Capture = false; Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) dragging = false;
        }

        private void StopDragging()
        {
            if (!dragging && !Capture) return;
            dragging = false;
            Capture = false;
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
        protected override void OnEnabledChanged(EventArgs e)
        {
            if (!Enabled) StopDragging();
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            g.SetClip(ClientRectangle);
            const int pad = 7;
            const float radius = 6f;
            float left = pad;
            float right = Math.Max(left + 1f, Width - pad);
            float y = Height / 2f;
            float fraction = maximum == minimum ? 0f : (value - minimum) / (float)(maximum - minimum);
            if (fraction < 0f) fraction = 0f;
            if (fraction > 1f) fraction = 1f;
            float thumbX = left + (right - left) * fraction;
            if (thumbX < left) thumbX = left;
            if (thumbX > right) thumbX = right;
            using (Pen track = new Pen(Enabled ? UiTheme.FieldBorder : UiTheme.CardBorder, 2f))
            {
                track.StartCap = LineCap.Round; track.EndCap = LineCap.Round;
                g.DrawLine(track, left, y, right, y);
            }
            using (Pen active = new Pen(Enabled ? UiTheme.Accent : UiTheme.Dim, 2f))
            {
                active.StartCap = LineCap.Round; active.EndCap = LineCap.Round;
                g.DrawLine(active, left, y, thumbX, y);
            }
            using (SolidBrush thumb = new SolidBrush(Enabled ? UiTheme.Text : UiTheme.Dim))
                g.FillEllipse(thumb, thumbX - radius, y - radius, radius * 2f, radius * 2f);
            if (Focused && ShowFocusCues && Enabled)
                UiTheme.DrawRound(g, new RectangleF(1, y - 10, Width - 2, 20), 4f, UiTheme.TextSecondary, 1f);
        }
    }
}
