using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LaneReader
{
    /// <summary>
    /// Fluent-style settings. Edits stay in a private working copy until 应用; 取消 never
    /// writes to the caller. Persistence remains the Applied subscriber's responsibility.
    ///
    /// Section switches keep the page structure static and animate only the transition:
    /// the content container slides 8px upward while settling (180ms easeOutCubic), the
    /// page title fades in (120ms), and the sidebar selection pill glides between entries
    /// (220ms easeOutBack, about 4% overshoot). All of them run on the single shared
    /// AnimationPump and always end on exact final values. The content scroll is not
    /// touched here: dragging the scrollbar still moves ContentHost directly at 1:1 with no
    /// easing or delay.
    /// </summary>
    public sealed class SettingsForm : Form
    {
        public delegate void ApplyDelegate(OverlaySettings s);
        public event ApplyDelegate Applied;

        private const string AppVersion = "v1.2.0";
        private const string AppAuthor = "FY_Wanye";
        private const string ProjectUrl = "https://github.com/FYWanye/LaneReader";

        private readonly OverlaySettings cfg;
        private readonly OverlaySettings target;
        private readonly ThemedScrollPanel card = new ThemedScrollPanel();
        private readonly SidebarPanel navPanel;
        private readonly Button[] nav = new Button[5];
        private readonly Label pageTitle = new Label { Tag = "pageTitle" };
        private readonly FloatTween pageTitleFade;
        private int currentSection = -1;
        private readonly List<string> errors = new List<string>();
        private Control firstBad;
        private Font baseFont;
        private Font headFont;
        private Font titleFont;
        private Font brandFont;
        private Label skinInfo;
        private SkinSwatch skinSwatch;
        private int skinGeneration;
        private Control[] currentCards = new Control[0];

        private const int NavW = 172;
        private const int CardMargin = 24;
        private const int CardGap = 14;
        private const int CardBottomPad = 14;   // matches the 14px card corner radius
        private const int RowHeight = 56;
        private const int PageTitleFadeMs = 120;
        private const string BuiltInSkinText = "内置蓝白  ·  左手蓝色 / 右手白色";
        private static readonly Color Bg = UiTheme.Bg;
        private static readonly Color CardBg = UiTheme.Card;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int attributeValue, int attributeSize);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        private const int WM_SETICON = 0x0080;
        private const int IconResourceSmall = 0;
        private const int IconResourceBig = 1;

        private const int DwmImmersiveDarkMode = 20;        // Windows 10 20H1+ / Windows 11
        private const int DwmImmersiveDarkModeLegacy = 19;  // Windows 10 1809..1903

        /// <summary>
        /// Paints the standard caption in DWM dark mode so the title bar matches the dark
        /// client instead of the default white chrome. Attribute 20 is the current value;
        /// attribute 19 keeps pre-20H1 Windows 10 dark. Both failing leaves the ordinary
        /// caption, so window behaviour (drag / min / max / close) is untouched.
        /// </summary>
        private void ApplyDarkTitleBar()
        {
            int useDark = 1;
            if (DwmSetWindowAttribute(Handle, DwmImmersiveDarkMode, ref useDark, 4) != 0)
            {
                DwmSetWindowAttribute(Handle, DwmImmersiveDarkModeLegacy, ref useDark, 4);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDarkTitleBar();
            ApplyWindowIcons();
        }

        /// <summary>
        /// Sends the embedded 16px and 32px icon frames to the caption and taskbar slots so
        /// both sizes render native instead of being scaled from one bitmap. Icons are owned
        /// by the UiTheme cache and must not be disposed here.
        /// </summary>
        private void ApplyWindowIcons()
        {
            Icon small = UiTheme.LoadResourceIcon("LaneReader.lanereader.ico", 16);
            Icon big = UiTheme.LoadResourceIcon("LaneReader.lanereader.ico", 32);
            if (small != null) SendMessage(Handle, WM_SETICON, (IntPtr)IconResourceSmall, small.Handle);
            if (big != null) SendMessage(Handle, WM_SETICON, (IntPtr)IconResourceBig, big.Handle);
        }

        public SettingsForm(OverlaySettings initial)
        {
            cfg = initial != null ? initial.Clone() : new OverlaySettings();
            target = initial;

            Text = "LaneReader 设置";
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = true;
            ShowIcon = true;   // keep the embedded LaneReader icon in the dark caption
            Icon appIcon = UiTheme.LoadResourceIcon("LaneReader.lanereader.ico", 32);
            if (appIcon != null) Icon = appIcon;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            BackColor = Bg;
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            baseFont = UiTheme.MakeFont(9.75f, FontStyle.Regular);
            headFont = UiTheme.MakeFont(10.5f, FontStyle.Bold);
            titleFont = UiTheme.MakeFont(16f, FontStyle.Regular);
            brandFont = UiTheme.MakeFont(13f, FontStyle.Bold);
            Font = baseFont;

            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(
                Math.Max(820, Math.Min(900, wa.Width - 48)),
                Math.Max(660, Math.Min(760, wa.Height - 72)));
            MinimumSize = new Size(840, 680);
            Location = new Point(wa.Left + Math.Max(0, (wa.Width - Width) / 2),
                wa.Top + Math.Max(0, (wa.Height - Height) / 2));

            card.Dock = DockStyle.Fill;
            card.BackColor = Bg;
            card.Content.Tag = "settingsContent";
            card.Resize += delegate { LayoutCards(); };
            Controls.Add(card);

            var top = new Panel { Dock = DockStyle.Top, Height = 80, BackColor = Bg };
            pageTitle.AutoSize = true;
            pageTitle.ForeColor = UiTheme.Text;
            pageTitle.Font = titleFont;
            pageTitle.Location = new Point(CardMargin, 24);
            pageTitle.BackColor = Bg;
            top.Controls.Add(pageTitle);
            Controls.Add(top);

            pageTitleFade = new FloatTween(pageTitle, PageTitleFadeMs, delegate(float v)
            {
                pageTitle.ForeColor = UiTheme.Lerp(UiTheme.TextSecondary, UiTheme.Text, v);
            });
            pageTitleFade.Set(1f);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 72, BackColor = Bg };
            var apply = new ModernButton
            {
                Text = "应用", Primary = true, Size = new Size(108, 36),
                Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(0, 18)
            };
            var cancel = new ModernButton
            {
                Text = "取消", Ghost = true, Size = new Size(88, 36),
                Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(0, 18)
            };
            AcceptButton = apply;
            CancelButton = cancel;
            apply.Click += delegate
            {
                if (!ReadAll()) { ReportErrors(); return; }
                if (target != null) target.CopyFrom(cfg);
                try { if (Applied != null) Applied(target != null ? target : cfg); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "应用设置失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                Close();
            };
            cancel.Click += delegate { Close(); };
            bottom.Controls.Add(cancel);
            bottom.Controls.Add(apply);
            bottom.Resize += delegate
            {
                cancel.Location = new Point(bottom.Width - 88 - CardMargin, 18);
                apply.Location = new Point(bottom.Width - 88 - 108 - CardMargin - 10, 18);
            };
            cancel.Location = new Point(bottom.Width - 88 - CardMargin, 18);
            apply.Location = new Point(bottom.Width - 88 - 108 - CardMargin - 10, 18);
            Controls.Add(bottom);

            navPanel = new SidebarPanel
            {
                Dock = DockStyle.Left, Width = NavW, BackColor = UiTheme.Sidebar,
                Padding = new Padding(16, 0, 16, 0)
            };
            for (int i = nav.Length - 1; i >= 0; i--)
            {
                nav[i] = MakeNav(SectionName(i), i);
                nav[i].Margin = new Padding(0, 0, 0, 6);
                navPanel.Controls.Add(nav[i]);
            }
            // Brand header added last so it docks to the very top, clear of the nav buttons.
            var header = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = UiTheme.Sidebar };
            Bitmap logo = UiTheme.LoadResourceBitmap("LaneReader.logo.png");
            var appKind = new Label
            {
                Text = "读谱辅助", AutoSize = true, ForeColor = UiTheme.Muted,
                BackColor = UiTheme.Sidebar
            };
            if (logo != null)
            {
                var logoBox = new PictureBox
                {
                    Image = logo, SizeMode = PictureBoxSizeMode.Zoom,
                    Size = new Size(140, 41), Location = new Point(0, 12),
                    BackColor = UiTheme.Sidebar, TabStop = false
                };
                appKind.Font = baseFont;
                appKind.Location = new Point(2, 56);
                header.Controls.Add(logoBox);
            }
            else
            {
                var appName = new Label
                {
                    Text = "LaneReader", AutoSize = true, ForeColor = UiTheme.Text,
                    Font = brandFont, Location = new Point(2, 18), BackColor = UiTheme.Sidebar
                };
                appKind.Font = baseFont;
                appKind.Location = new Point(2, 46);
                header.Controls.Add(appName);
            }
            header.Controls.Add(appKind);
            navPanel.Controls.Add(header);
            Controls.Add(navPanel);
            navPanel.Layout += delegate
            {
                if (navPanel != null && !navPanel.IsAnimating) MoveNavIndicator(currentSection, false);
            };


            ShowSection(0);
        }

        private static string SectionName(int index)
        {
            string[] names = { "外观", "皮肤", "排键", "数据源", "关于" };
            return names[index];
        }

        private Button MakeNav(string text, int idx)
        {
            var b = new NavButton { Text = text, Height = 40, Dock = DockStyle.Top, Tag = idx };
            b.Click += delegate { ShowSection(idx); };
            return b;
        }

        // ------------------------------------------------------------ page transition

        private void ShowSection(int idx)
        {
            if (idx < 0 || idx >= nav.Length) return;
            if (idx == currentSection) return;
            if (currentSection >= 0 && !ReadAll()) { ReportErrors(); return; }

            // Animate only on a real, visible switch between two pages. The very first page
            // built in the constructor snaps into place before the form is shown.
            //
            // Sidebar indicator, page title colour and the page body animate. The body swap
            // itself is synchronous; the 180ms fade/rise is a single snapshot blit per frame
            // (see ThemedScrollPanel.BeginPageTransition), so a text-heavy page is never
            // repainted label-by-label and the labels never flash.
            bool animate = Visible && IsHandleCreated && currentSection >= 0;
            skinGeneration++;
            currentSection = idx;
            pageTitle.Text = SectionName(idx);
            pageTitleFade.Set(0f);
            if (animate) pageTitleFade.To(1f);
            else pageTitleFade.Set(1f);
            for (int i = 0; i < nav.Length; i++)
            {
                NavButton nb = nav[i] as NavButton;
                if (nb != null) nb.Selected = i == idx;
            }
            MoveNavIndicator(idx, animate);

            // Build the new page in one suspended layout pass, replacing the old controls
            // before anything paints, so no frame ever shows a half-built page.
            card.CancelPageTransition();
            card.SuspendLayout();
            card.Content.SuspendLayout();
            DisposeCards(currentCards);
            currentCards = new Control[0];
            card.ScrollTo(0);
            switch (idx)
            {
                case 0: BuildLook(); break;
                case 1: BuildSkin(); break;
                case 2: BuildPlanner(); break;
                case 3: BuildSource(); break;
                default: BuildAbout(); break;
            }
            LayoutCards();
            currentCards = CardList();
            card.Content.ResumeLayout(false);
            card.ResumeLayout();
            card.Content.PerformLayout();
            // Flush the panel's own layout before the snapshot is taken: contentHost must already
            // have the new page's final height, otherwise the layout that lands one message later
            // sees a size change and ends the fade on its very first frame.
            card.PerformLayout();
            if (animate) card.BeginPageTransition();
            else card.InvalidateViewport();
        }

        /// <summary>Places the sidebar selection pill on the nav entry, optionally gliding there.</summary>
        private void MoveNavIndicator(int idx, bool animate)
        {
            if (navPanel == null || navPanel.IsDisposed) return;
            if (idx < 0 || idx >= nav.Length) return;
            NavButton b = nav[idx] as NavButton;
            if (b == null || b.IsDisposed || b.Width <= 0 || b.Height <= 0) return;
            navPanel.MoveIndicator(new Rectangle(b.Left + 2, b.Top + 2,
                Math.Max(1, b.Width - 4), Math.Max(1, b.Height - 4)), animate);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (navPanel != null && !navPanel.IsAnimating) MoveNavIndicator(currentSection, false);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            MoveNavIndicator(currentSection, false);
        }

        private Control[] CardList()
        {
            var list = new List<Control>();
            foreach (Control c in card.Content.Controls) list.Add(c);
            return list.ToArray();
        }

        private static void DisposeCards(Control[] cards)
        {
            foreach (Control c in cards)
                if (c != null && !c.IsDisposed) c.Dispose();
        }

        private Rectangle NavButtonRect(int idx)
        {
            if (idx < 0 || idx >= nav.Length || nav[idx] == null || nav[idx].IsDisposed)
                return Rectangle.Empty;
            return RectangleToClient(nav[idx].RectangleToScreen(nav[idx].ClientRectangle));
        }

        private Rectangle CardClientRect()
        {
            return RectangleToClient(card.RectangleToScreen(card.ClientRectangle));
        }

        // ------------------------------------------------------------ layout helpers

        private int AvailableCardWidth()
        {
            int width = card.ClientSize.Width - CardMargin * 2 - SystemInformation.VerticalScrollBarWidth;
            return Math.Max(360, width);
        }

        private void LayoutCards()
        {
            if (card == null || card.IsDisposed) return;
            int width = AvailableCardWidth();
            foreach (Control c in card.Content.Controls)
            {
                Panel p = c as Panel;
                if (p != null && p.Width != width) p.Width = width;
            }
        }

        private static ColumnStyle Abs(int width) { return new ColumnStyle(SizeType.Absolute, width); }
        private static ColumnStyle Pct(float share) { return new ColumnStyle(SizeType.Percent, share); }

        private static void SetColumns(TableLayoutPanel g, params ColumnStyle[] styles)
        {
            g.ColumnCount = styles.Length;
            g.ColumnStyles.Clear();
            foreach (ColumnStyle s in styles) g.ColumnStyles.Add(s);
        }

        private CollapsibleCard Card(int y, int h)
        {
            // Bottom padding keeps the last row clear of the card's rounded bottom corner,
            // so the opaque row background can never square the corner off.
            int total = h + CardBottomPad;
            return new CollapsibleCard
            {
                Location = new Point(CardMargin, y), Size = new Size(AvailableCardWidth(), total),
                Anchor = AnchorStyles.Top | AnchorStyles.Left
            };
        }

        private static void Head(Panel p, string text)
        {
            CollapsibleCard c = p as CollapsibleCard;
            if (c != null) c.Title = text;
        }

        private SettingRow Row(Panel p, string title, string description, Control editor, int y, bool child)
        {
            var row = new SettingRow(title, description, child) { Location = new Point(0, y), Size = new Size(p.ClientSize.Width, RowHeight) };
            row.SetEditor(editor);
            row.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            p.Controls.Add(row);
            return row;
        }

        private FieldBox Number(string tag, int min, int max, int value)
        {
            var n = new DarkNumericUpDown
            {
                Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, value)),
                Tag = tag, AccessibleName = tag
            };
            return new FieldBox(n) { Size = new Size(86, 32), BackColor = CardBg };
        }

        private FieldBox DecimalNumber(string tag, double min, double max, double value, int decimals, double increment)
        {
            var n = new DarkNumericUpDown
            {
                Minimum = (decimal)min, Maximum = (decimal)max,
                DecimalPlaces = decimals, Increment = (decimal)increment,
                Tag = tag, AccessibleName = tag
            };
            n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, (decimal)value));
            return new FieldBox(n) { Size = new Size(86, 32), BackColor = CardBg };
        }

        private ModernCheckBox Toggle(string tag, bool value)
        {
            return new ModernCheckBox
            {
                Text = "", Tag = tag, Checked = value, Size = new Size(44, 26),
                BackColor = CardBg, AccessibleName = tag
            };
        }

        private FieldBox TextField(string tag, string value, bool readOnly)
        {
            var text = new TextBox
            {
                Text = value, Tag = tag, ReadOnly = readOnly,
                AccessibleName = tag, TabStop = true
            };
            return new FieldBox(text) { Size = new Size(240, 32), BackColor = CardBg };
        }

        private ModernButton SecondaryButton(string text, int width)
        {
            return new ModernButton
            {
                Text = text, Ghost = true, Size = new Size(width, 32), CornerRadius = 6f
            };
        }

        private SliderValuePair Slider(string tag, int min, int max, int value, string suffix, int decimals)
        {
            var pair = new SliderValuePair(tag, min, max, value, suffix, decimals);
            pair.Size = new Size(252, 36);
            return pair;
        }

        private void AddWindowSizeRow(Panel p, int y)
        {
            var group = new TableLayoutPanel
            {
                Size = new Size(242, 32), ColumnCount = 4, RowCount = 1,
                BackColor = CardBg, Margin = Padding.Empty, Padding = Padding.Empty
            };
            SetColumns(group, Abs(86), Abs(26), Abs(86), Abs(44));
            group.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            FieldBox width = Number("width", OverlaySettings.SizeMin, OverlaySettings.SizeMax, cfg.W);
            FieldBox height = Number("height", OverlaySettings.SizeMin, OverlaySettings.SizeMax, cfg.H);
            width.Dock = DockStyle.Fill; height.Dock = DockStyle.Fill;
            width.Margin = Padding.Empty; height.Margin = Padding.Empty;
            group.Controls.Add(width, 0, 0);
            group.Controls.Add(UnitLabel("宽"), 1, 0);
            group.Controls.Add(height, 2, 0);
            group.Controls.Add(UnitLabel("高 px"), 3, 0);
            Row(p, "窗口尺寸", "宽度和高度，最小 240 px", group, y, false);
        }

        private static Label UnitLabel(string text)
        {
            return new Label
            {
                Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = UiTheme.Muted, BackColor = UiTheme.Card, Margin = Padding.Empty
            };
        }

        private void AddFontSizeRow(Panel p, int y, CheckBox master)
        {
            var group = new TableLayoutPanel
            {
                Size = new Size(216, 32), ColumnCount = 3, RowCount = 1,
                BackColor = CardBg, Margin = Padding.Empty, Padding = Padding.Empty
            };
            SetColumns(group, Abs(86), Abs(44), Abs(86));
            group.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            FieldBox title = Number("hdrFontSize", OverlaySettings.FontSizeMin, OverlaySettings.FontSizeMax, cfg.HdrFontSize);
            FieldBox status = Number("subFontSize", OverlaySettings.FontSizeMin, OverlaySettings.FontSizeMax, cfg.SubFontSize);
            title.Dock = DockStyle.Fill; status.Dock = DockStyle.Fill;
            title.Margin = Padding.Empty; status.Margin = Padding.Empty;
            title.Enabled = title.Inner.Enabled = master.Checked;
            status.Enabled = status.Inner.Enabled = master.Checked;
            master.CheckedChanged += delegate
            {
                title.Enabled = title.Inner.Enabled = master.Checked;
                status.Enabled = status.Inner.Enabled = master.Checked;
            };
            group.Controls.Add(title, 0, 0);
            group.Controls.Add(UnitLabel("标题"), 1, 0);
            group.Controls.Add(status, 2, 0);
            Row(p, "文字大小", "标题 / 状态，单位 pt", group, y, true);
        }

        // ------------------------------------------------------------ appearance

        private void BuildLook()
        {
            int y = 0;
            var window = Card(y, 42 + RowHeight * 6);
            Head(window, "悬浮窗");
            SliderValuePair opacity = Slider("opacity", OverlaySettings.OpacityMin, OverlaySettings.OpacityMax, cfg.Opacity, "%", 0);
            opacity.AccessibleName = "整体透明度";
            Row(window, "整体透明度", "设置悬浮窗整体的不透明度，数值越大越不透明", opacity, 42, false);
            AddWindowSizeRow(window, 42 + RowHeight);
            Row(window, "音符高度", "设为 0 时根据皮肤与轨道宽度自动适配", Number("noteHeight", OverlaySettings.NoteHeightMin, OverlaySettings.NoteHeightMax, cfg.NoteHeight), 42 + RowHeight * 2, false);
            Row(window, "目标帧率", "悬浮窗渲染帧率，越高越流畅、占用越高", Number("targetFps", OverlaySettings.TargetFpsMin, OverlaySettings.TargetFpsMax, cfg.TargetFps), 42 + RowHeight * 3, false);
            Row(window, "鼠标穿透", "开启后悬浮窗不响应鼠标，可在托盘图标菜单中关闭", Toggle("clickThrough", cfg.ClickThrough), 42 + RowHeight * 4, false);
            Row(window, "显示 FPS 与帧时间", "在悬浮窗右上角显示帧率与尾帧耗时", Toggle("showFps", cfg.ShowFps), 42 + RowHeight * 5, false);
            card.Content.Controls.Add(window);
            y += window.Height + CardGap;

            var header = Card(y, 42 + RowHeight * 5);
            Head(header, "顶部信息栏");
            ModernCheckBox master = Toggle("showLabels", cfg.ShowLabels);
            Row(header, "显示顶部信息栏", "显示标题、状态与排键提示", master, 42, false);
            ModernCheckBox showTitle = Toggle("showTitle", cfg.ShowTitle);
            ModernCheckBox showStatus = Toggle("showStatus", cfg.ShowStatus);
            ModernCheckBox showPlan = Toggle("showPlan", cfg.ShowPlan);
            showTitle.Enabled = showStatus.Enabled = showPlan.Enabled = master.Checked;
            master.CheckedChanged += delegate { showTitle.Enabled = showStatus.Enabled = showPlan.Enabled = master.Checked; };
            Row(header, "显示标题", "", showTitle, 42 + RowHeight, true);
            Row(header, "显示状态栏", "", showStatus, 42 + RowHeight * 2, true);
            Row(header, "显示排键提示", "", showPlan, 42 + RowHeight * 3, true);
            AddFontSizeRow(header, 42 + RowHeight * 4, master);
            card.Content.Controls.Add(header);
            y += header.Height + CardGap;

            var judgment = Card(y, 42 + RowHeight * 2);
            Head(judgment, "判定与下落");
            SliderValuePair approach = Slider("approach", 30, 800, (int)Math.Round(cfg.Approach * 100), " 秒", 2);
            Row(judgment, "音符提前量", "数值越大，音符越早进入视野", approach, 42, false);
            Row(judgment, "显示小节线", "在轨道之间显示小节分隔线", Toggle("showBarLines", cfg.ShowBarLines), 42 + RowHeight, false);
            card.Content.Controls.Add(judgment);
        }

        // ------------------------------------------------------------ skin

        private void BuildSkin()
        {
            int y = 0;
            var paths = Card(y, 42 + RowHeight * 3 + 8);
            Head(paths, "皮肤");
            ModernCheckBox useSkin = Toggle("useSkin", cfg.UseSkin);
            useSkin.CheckedChanged += delegate { RefreshSkinDescription(); };
            Row(paths, "启用自定义皮肤", "使用 osu! 皮肤资源渲染读谱窗口", useSkin, 42, false);

            var current = new Panel { Size = new Size(318, 36), BackColor = CardBg };
            skinSwatch = new SkinSwatch { Size = new Size(36, 20), Location = new Point(0, 8) };
            skinInfo = new Label
            {
                Text = BuiltInSkinText, AutoSize = false, AutoEllipsis = true,
                Location = new Point(46, 0), Size = new Size(146, 36),
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.TextSecondary,
                BackColor = CardBg, Font = baseFont
            };
            var builtIn = SecondaryButton("恢复默认蓝白", 108);
            builtIn.Location = new Point(202, 2);
            builtIn.Click += delegate { UseBuiltInSkin(); };
            current.Controls.Add(skinSwatch);
            current.Controls.Add(skinInfo);
            current.Controls.Add(builtIn);
            Row(paths, "当前皮肤", "名称与配色预览", current, 42 + RowHeight, false);

            var sourceGroup = new TableLayoutPanel
            {
                Size = new Size(394, 34), ColumnCount = 3, RowCount = 1,
                BackColor = CardBg, Margin = Padding.Empty, Padding = Padding.Empty
            };
            SetColumns(sourceGroup, Pct(100), Abs(96), Abs(118));
            FieldBox skinPath = TextField("skinPath", cfg.SkinPath, true);
            skinPath.Dock = DockStyle.Fill;
            skinPath.Margin = new Padding(0, 1, 8, 1);
            var browse = SecondaryButton("浏览文件夹", 88);
            browse.Dock = DockStyle.Fill; browse.Margin = new Padding(0, 1, 8, 1);
            browse.Click += delegate
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "选择 osu! 皮肤文件夹（含 skin.ini 或 mania-*.png）";
                    if (dlg.ShowDialog(this) == DialogResult.OK) ApplySkinSelection(dlg.SelectedPath);
                }
            };
            var import = SecondaryButton("导入 .osk / PNG", 110);
            import.Dock = DockStyle.Fill; import.Margin = new Padding(0, 1, 0, 1);
            import.Click += delegate
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Title = "导入 osu! 皮肤包或皮肤 PNG";
                    dlg.Filter = "osu! 皮肤包 (*.osk;*.zip)|*.osk;*.zip|皮肤图片 (*.png)|*.png|所有文件 (*.*)|*.*";
                    dlg.CheckFileExists = true;
                    if (dlg.ShowDialog(this) == DialogResult.OK) ApplySkinSelection(dlg.FileName);
                }
            };
            sourceGroup.Controls.Add(skinPath, 0, 0);
            sourceGroup.Controls.Add(browse, 1, 0);
            sourceGroup.Controls.Add(import, 2, 0);
            Row(paths, "皮肤来源", "选择皮肤文件夹，或直接导入 .osk / PNG", sourceGroup, 42 + RowHeight * 2 + 4, false);
            card.Content.Controls.Add(paths);
            y += paths.Height + CardGap;

            var rendering = Card(y, 42 + RowHeight * 3);
            Head(rendering, "渲染选项");
            Row(rendering, "音符使用皮肤图片", "关闭后改用皮肤配色绘制色块", Toggle("noteImages", cfg.NoteImages), 42, false);
            Row(rendering, "显示舞台边框与灯光", "显示轨道两侧与判定线上的装饰", Toggle("showStage", cfg.ShowStage), 42 + RowHeight, false);
            Row(rendering, "判定线跟随皮肤 HitPosition", "使用皮肤定义的判定线位置", Toggle("skinSync", cfg.SkinSync), 42 + RowHeight * 2, false);
            card.Content.Controls.Add(rendering);
            y += rendering.Height + CardGap;

            var speed = Card(y, 42 + RowHeight);
            Head(speed, "下落速度");
            SliderValuePair scroll = Slider("scrollSpeed", 1, 100, (int)Math.Round(cfg.ScrollSpeed), "", 0);
            Row(speed, "下落速度", "30 为标准速度，数值越大下落越快", scroll, 42, false);
            card.Content.Controls.Add(speed);
            RefreshSkinDescription();
        }

        private void RefreshSkinDescription()
        {
            skinGeneration++;
            int token = skinGeneration;
            if (skinInfo == null || skinInfo.IsDisposed) return;
            string path = GetTag("skinPath") ?? "";
            bool useSkin = GetTag("useSkin") == "1";
            skinInfo.Text = useSkin ? "正在读取皮肤信息…" : BuiltInSkinText;
            if (!useSkin) return;
            Task.Factory.StartNew(delegate { return DescribeSkinSafe(path); })
                .ContinueWith(delegate(Task<string> t)
                {
                    string text = t.Status == TaskStatus.RanToCompletion && t.Result != null
                        ? t.Result : "皮肤信息读取失败";
                    DeliverSkinInfo(token, text);
                }, TaskScheduler.Default);
        }

        private void DeliverSkinInfo(int token, string text)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((MethodInvoker)delegate { DeliverSkinInfo(token, text); }); }
                catch { }
                return;
            }
            if (IsDisposed || token != skinGeneration || skinInfo == null || skinInfo.IsDisposed) return;
            skinInfo.Text = text;
        }

        private static string ShortMessage(Exception ex)
        {
            if (ex == null) return "未知错误";
            Exception inner = ex;
            while (inner.InnerException != null) inner = inner.InnerException;
            string msg = inner.Message ?? "未知错误";
            int nl = msg.IndexOf('\n');
            if (nl >= 0) msg = msg.Substring(0, nl);
            return msg.Length > 80 ? msg.Substring(0, 80) + "…" : msg;
        }

        private string DescribeSkinSafe(string preferred)
        {
            try { return DescribeSkin(preferred); }
            catch (Exception ex) { return "读取皮肤信息失败：" + ShortMessage(ex); }
        }

        private string DescribeSkin(string preferred)
        {
            string err;
            List<string> candidates = OsuSkin.Discover(preferred);
            if (candidates.Count == 0) return "未检测到皮肤";
            using (OsuSkin skin = OsuSkin.Load(candidates[0], candidates.GetRange(1, candidates.Count - 1), out err))
            {
                if (!skin.Valid) return "未检测到有效皮肤";
                string colors = skin.ComboColors.Length > 0
                    ? "  ·  " + string.Join(" ", Array.ConvertAll(skin.ComboColors,
                        delegate(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }))
                    : "";
                return skin.Name + colors;
            }
        }

        private void ApplySkinSelection(string selectedPath)
        {
            string error;
            string resolved = OsuSkinImporter.ImportSelection(selectedPath, out error);
            if (string.IsNullOrEmpty(resolved))
            {
                MessageBox.Show(this, error, "皮肤导入失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            SetTag("skinPath", resolved);
            SetTag("useSkin", "1");
            SetTag("noteImages", "1");
            RefreshSkinDescription();
        }

        private void UseBuiltInSkin()
        {
            SetTag("skinPath", "");
            SetTag("useSkin", "0");
            SetTag("noteImages", "1");
            RefreshSkinDescription();
        }

        // ------------------------------------------------------------ planner

        private void BuildPlanner()
        {
            var plannerCard = Card(0, 42 + RowHeight * 5);
            Head(plannerCard, "排键设置");
            var planner = new ModernComboBox { Tag = "planner", Width = 220, Height = 32, AccessibleName = "排键手法" };
            planner.AddItems(PlannerBridge.PlannerNames);
            if (cfg.Planner >= 0 && cfg.Planner < PlannerBridge.PlannerNames.Length) planner.SelectedIndex = cfg.Planner;
            Row(plannerCard, "排键手法", "选择分配轨道的手法", planner, 42, false);
            Row(plannerCard, "内轮优先", "开启后内侧手指优先落键", Toggle("outerRoll", cfg.OuterRoll), 42 + RowHeight, false);
            Row(plannerCard, "时间重置间隔 (ms)", "同一手连续击键的重置间隔，40–2000", DecimalNumber("resetMs", OverlaySettings.ResetMsMin, OverlaySettings.ResetMsMax, cfg.ResetMs, 1, 1), 42 + RowHeight * 2, false);
            Row(plannerCard, "轮指窗口 (ms)", "相邻音符可使用轮指的时间范围，40–2000", DecimalNumber("rollWindow", OverlaySettings.RollWindowMin, OverlaySettings.RollWindowMax, cfg.RollWindow, 1, 1), 42 + RowHeight * 3, false);
            Row(plannerCard, "双押合并阈值 (ms)", "设为 0 关闭双押合并，0–500", DecimalNumber("mergeMs", OverlaySettings.MergeMsMin, OverlaySettings.MergeMsMax, cfg.MergeMs, 1, 1), 42 + RowHeight * 4, false);
            card.Content.Controls.Add(plannerCard);
        }

        // ------------------------------------------------------------ source

        private void BuildSource()
        {
            var sourceCard = Card(0, 42 + RowHeight * 2 + 4);
            Head(sourceCard, "谱面数据");
            var source = new ModernComboBox { Tag = "source", Width = 224, Height = 32, AccessibleName = "谱面数据源" };
            source.AddItems(new[] { "自动（优先游戏内存）", "仅游戏内存", "仅磁盘谱面" });
            source.SelectedIndex = cfg.Source == "live" ? 1 : cfg.Source == "disk" ? 2 : 0;
            Row(sourceCard, "谱面数据源", "自动模式在游戏内存不可用时回退到磁盘谱面", source, 42, false);
            var pathGroup = new TableLayoutPanel
            {
                Size = new Size(342, 34), ColumnCount = 2, RowCount = 1,
                BackColor = CardBg, Margin = Padding.Empty, Padding = Padding.Empty
            };
            SetColumns(pathGroup, Pct(100), Abs(80));
            FieldBox chartPath = TextField("chartPath", cfg.ChartPath, false);
            chartPath.Dock = DockStyle.Fill; chartPath.Margin = new Padding(0, 1, 8, 1);
            var browse = SecondaryButton("浏览…", 80);
            browse.Dock = DockStyle.Fill; browse.Margin = new Padding(0, 1, 0, 1);
            browse.Click += delegate
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Filter = "ADOFAI 谱面 (*.adofai)|*.adofai|所有文件 (*.*)|*.*";
                    if (dlg.ShowDialog(this) == DialogResult.OK) SetTag("chartPath", dlg.FileName);
                }
            };
            pathGroup.Controls.Add(chartPath, 0, 0);
            pathGroup.Controls.Add(browse, 1, 0);
            Row(sourceCard, "备用谱面路径", "自动回退或仅磁盘谱面模式使用的谱面文件", pathGroup, 42 + RowHeight + 4, false);
            card.Content.Controls.Add(sourceCard);
        }

        // ------------------------------------------------------------ about

        private void BuildAbout()
        {
            int w = AvailableCardWidth() - 36;
            int y = 42;
            Font appFont = UiTheme.MakeFont(16f, FontStyle.Bold);
            string intro =
                "LaneReader 是《冰与火之舞》(A Dance of Fire and Ice) 的读谱悬浮窗。进入关卡后，它会实时读取谱面与歌曲时钟，把后续音符与落键提示叠加显示在屏幕上。你可以导入 osu! 皮肤自定义外观，也可以调节透明度、下落速度与排键手法等参数。";
            string features =
                "通过游戏内共享内存实时读取谱面与歌曲时钟，进入关卡后自动显示后续音符与排键提示，无需手动选谱。\n" +
                "在内存读取不可用时自动回退：扫描游戏进程定位当前 .adofai 谱面，结合磁盘谱面与只读时钟继续同步显示。\n" +
                "提供指法、时间重置、分手三种排键手法，并可调节内轮优先、轮指窗口、双押合并与音符提前量。\n" +
                "支持导入 osu! 皮肤（.osk / PNG）并自动配色，音符样式、判定线、文字与透明度均可自定义。\n" +
                "内置 FrostBeat 补丁的一键安装与修复，自动完成游戏内读取模块的部署与升级。";
            string license =
                "本软件以 MIT 许可证开源：允许任何人自由使用、复制、修改、合并、发布与再许可，仅需保留版权与许可声明。";
            string thanks =
                "感谢冰与火之舞与 osu! 社区的谱面、皮肤与模组生态，以及所有为读谱体验提供反馈的玩家。";

            // Measure each paragraph once. The height is reused both for the card height and
            // for the label itself, so building the page never runs TextRenderer twice per
            // block; repeated visits hit the shared measurement cache in UiTheme.
            const int iconSize = 44;
            const int iconGap = 12;
            int titleX = 18 + iconSize + iconGap;
            int titleW = w - iconSize - iconGap;
            int hProduct = MeasureAbout("LaneReader", appFont, titleW);
            int hVersion = MeasureAbout("版本 " + AppVersion + "  ·  作者 " + AppAuthor, baseFont, w);
            int hIntro = MeasureAbout(intro, baseFont, w);
            int hFeaturesHead = MeasureAbout("主要功能", headFont, w);
            int hFeatures = MeasureAbout(features, baseFont, w);
            int hLicenseHead = MeasureAbout("开源许可", headFont, w);
            int hLicense = MeasureAbout(license, baseFont, w);
            int hLinkHead = MeasureAbout("项目链接", headFont, w);
            int hLink = MeasureAbout(ProjectUrl, baseFont, w);
            int hThanksHead = MeasureAbout("致谢", headFont, w);
            int hThanks = MeasureAbout(thanks, baseFont, w);
            int productRow = Math.Max(iconSize, hProduct);

            int contentBottom = y
                + productRow + 6
                + hVersion + 14
                + hIntro + 16
                + hFeaturesHead + 8
                + hFeatures + 16
                + hLicenseHead + 8
                + hLicense + 16
                + hLinkHead + 8
                + hLink + 8
                + hThanksHead + 8
                + hThanks + 4;

            var about = Card(0, contentBottom);
            Head(about, "关于");
            about.SuspendLayout();

            Bitmap appIconImage = UiTheme.LoadResourceBitmap("LaneReader.icon.png");
            if (appIconImage != null)
            {
                var iconBox = new PictureBox
                {
                    Image = appIconImage, SizeMode = PictureBoxSizeMode.Zoom,
                    Location = new Point(18, y + Math.Max(0, (productRow - iconSize) / 2)),
                    Size = new Size(iconSize, iconSize),
                    BackColor = UiTheme.Card, TabStop = false
                };
                about.Controls.Add(iconBox);
            }
            int titleY = y + Math.Max(0, (productRow - hProduct) / 2);
            AddAboutTextAt(about, "LaneReader", appFont, UiTheme.Text, titleX, titleY, titleW, hProduct);
            y += productRow + 6;
            y = AddAboutText(about, "版本 " + AppVersion + "  ·  作者 " + AppAuthor, baseFont, UiTheme.TextSecondary, w, y, hVersion, 14);
            y = AddAboutText(about, intro, baseFont, UiTheme.Text, w, y, hIntro, 16);
            y = AddAboutText(about, "主要功能", headFont, UiTheme.Text, w, y, hFeaturesHead, 8);
            y = AddAboutText(about, features, baseFont, UiTheme.TextSecondary, w, y, hFeatures, 16);
            y = AddAboutText(about, "开源许可", headFont, UiTheme.Text, w, y, hLicenseHead, 8);
            y = AddAboutText(about, license, baseFont, UiTheme.TextSecondary, w, y, hLicense, 16);
            y = AddAboutText(about, "项目链接", headFont, UiTheme.Text, w, y, hLinkHead, 8);

            var link = new LinkLabel
            {
                Text = ProjectUrl, AutoSize = true,
                Location = new Point(18, y),
                Font = baseFont, LinkColor = UiTheme.Accent,
                ActiveLinkColor = UiTheme.AccentHover,
                VisitedLinkColor = UiTheme.Accent,
                BackColor = UiTheme.Card
            };
            link.LinkClicked += delegate(object sender, LinkLabelLinkClickedEventArgs e)
            {
                try { Process.Start(ProjectUrl); }
                catch { }
            };
            about.Controls.Add(link);
            y += link.Height + 8;

            y = AddAboutText(about, "致谢", headFont, UiTheme.Text, w, y, hThanksHead, 8);
            AddAboutText(about, thanks, baseFont, UiTheme.TextSecondary, w, y, hThanks, 4);

            card.Content.Controls.Add(about);
            about.ResumeLayout(true);
        }

        private static int AddAboutText(Panel card, string text, Font font, Color color, int width, int y, int height, int gapAfter)
        {
            AddAboutTextAt(card, text, font, color, 18, y, width, height);
            return y + height + gapAfter;
        }

        private static void AddAboutTextAt(Panel card, string text, Font font, Color color, int x, int y, int width, int height)
        {
            var label = new Label
            {
                Text = text, AutoSize = false,
                Location = new Point(x, y), Size = new Size(width, height),
                ForeColor = color, BackColor = UiTheme.Card,
                Font = font, TextAlign = ContentAlignment.TopLeft
            };
            card.Controls.Add(label);
        }

        private static int MeasureAbout(string text, Font font, int width)
        {
            return UiTheme.MeasureWrappedHeight(text, font, width) + 4;
        }

        // ------------------------------------------------------------ readback

        private static Control FindTagged(Control parent, string tag)
        {
            foreach (Control c in parent.Controls)
            {
                if (c.Tag != null && string.Equals(c.Tag.ToString(), tag, StringComparison.OrdinalIgnoreCase)) return c;
                Control nested = FindTagged(c, tag);
                if (nested != null) return nested;
            }
            return null;
        }

        private Control FindTagged(string tag) { return FindTagged(card.Content, tag); }

        private void SetTag(string tag, string value)
        {
            Control c = FindTagged(tag);
            if (c == null) return;
            DarkNumericUpDown numeric = c as DarkNumericUpDown;
            if (numeric != null)
            {
                decimal d;
                if (decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out d))
                    numeric.Value = Math.Max(numeric.Minimum, Math.Min(numeric.Maximum, d));
                return;
            }
            if (c is TextBox) ((TextBox)c).Text = value;
            else if (c is ModernComboBox)
            {
                int index;
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out index)) ((ModernComboBox)c).SelectedIndex = index;
            }
            else if (c is CheckBox) ((CheckBox)c).Checked = value == "1";
        }

        private string GetTag(string tag)
        {
            Control c = FindTagged(tag);
            DarkNumericUpDown numeric = c as DarkNumericUpDown;
            if (numeric != null) return numeric.Value.ToString(CultureInfo.InvariantCulture);
            if (c is TextBox) return ((TextBox)c).Text;
            if (c is ModernComboBox) return ((ModernComboBox)c).SelectedIndex.ToString(CultureInfo.InvariantCulture);
            if (c is CheckBox) return ((CheckBox)c).Checked ? "1" : "0";
            return null;
        }

        private void Fail(string tag, string message)
        {
            errors.Add(message);
            if (firstBad == null) firstBad = FindTagged(tag);
        }

        private void ReadInt(string tag, string label, int min, int max, Action<int> apply)
        {
            string v = GetTag(tag);
            if (v == null) return;
            int parsed;
            if (OverlaySettings.TryParseInt(v, min, max, out parsed)) apply(parsed);
            else Fail(tag, label + " 需要 " + min + "–" + max + " 之间的整数，当前为 “" + v.Trim() + "”");
        }

        private void ReadDouble(string tag, string label, double min, double max, Action<double> apply)
        {
            string v = GetTag(tag);
            if (v == null) return;
            double parsed;
            if (OverlaySettings.TryParseDouble(v, min, max, out parsed)) apply(parsed);
            else Fail(tag, label + " 需要 " + OverlaySettings.FormatDouble(min) + "–" + OverlaySettings.FormatDouble(max) + " 之间的数值，当前为 “" + v.Trim() + "”");
        }

        private void ReadBool(string tag, Action<bool> apply)
        {
            string v = GetTag(tag);
            if (v != null) apply(v == "1");
        }

        private void ReadText(string tag, Action<string> apply)
        {
            string v = GetTag(tag);
            if (v != null) apply(v.Trim());
        }

        private bool ReadAll()
        {
            errors.Clear();
            firstBad = null;
            ReadInt("opacity", "整体透明度 %", OverlaySettings.OpacityMin, OverlaySettings.OpacityMax, delegate(int v) { cfg.Opacity = v; });
            ReadInt("width", "窗口宽度 px", OverlaySettings.SizeMin, OverlaySettings.SizeMax, delegate(int v) { cfg.W = v; });
            ReadInt("height", "窗口高度 px", OverlaySettings.SizeMin, OverlaySettings.SizeMax, delegate(int v) { cfg.H = v; });
            ReadInt("noteHeight", "音符高度 px", OverlaySettings.NoteHeightMin, OverlaySettings.NoteHeightMax, delegate(int v) { cfg.NoteHeight = v; });
            ReadBool("clickThrough", delegate(bool v) { cfg.ClickThrough = v; });
            ReadBool("showLabels", delegate(bool v) { cfg.ShowLabels = v; });
            ReadBool("showFps", delegate(bool v) { cfg.ShowFps = v; });
            ReadInt("targetFps", "目标帧率 FPS", OverlaySettings.TargetFpsMin, OverlaySettings.TargetFpsMax, delegate(int v) { cfg.TargetFps = v; });
            ReadBool("showTitle", delegate(bool v) { cfg.ShowTitle = v; });
            ReadBool("showStatus", delegate(bool v) { cfg.ShowStatus = v; });
            ReadBool("showPlan", delegate(bool v) { cfg.ShowPlan = v; });
            ReadInt("hdrFontSize", "标题字号 pt", OverlaySettings.FontSizeMin, OverlaySettings.FontSizeMax, delegate(int v) { cfg.HdrFontSize = v; });
            ReadInt("subFontSize", "状态字号 pt", OverlaySettings.FontSizeMin, OverlaySettings.FontSizeMax, delegate(int v) { cfg.SubFontSize = v; });
            ReadDouble("approach", "提前量", OverlaySettings.ApproachMin, OverlaySettings.ApproachMax, delegate(double v) { cfg.Approach = Math.Round(v, 2); });
            cfg.ShowKeyLabels = false;
            cfg.ShowKeys = false;
            ReadBool("showBarLines", delegate(bool v) { cfg.ShowBarLines = v; });
            ReadBool("useSkin", delegate(bool v) { cfg.UseSkin = v; });
            ReadBool("noteImages", delegate(bool v) { cfg.NoteImages = v; });
            ReadBool("showStage", delegate(bool v) { cfg.ShowStage = v; });
            ReadBool("skinSync", delegate(bool v) { cfg.SkinSync = v; });
            ReadText("skinPath", delegate(string v) { cfg.SkinPath = v; });
            ReadDouble("scrollSpeed", "下落速度", OverlaySettings.ScrollSpeedMin, OverlaySettings.ScrollSpeedMax, delegate(double v) { cfg.ScrollSpeed = v; });
            ReadInt("planner", "排键手法", 0, 2, delegate(int v) { cfg.Planner = v; });
            ReadBool("outerRoll", delegate(bool v) { cfg.OuterRoll = v; });
            ReadDouble("resetMs", "时间重置间隔 ms", OverlaySettings.ResetMsMin, OverlaySettings.ResetMsMax, delegate(double v) { cfg.ResetMs = v; });
            ReadDouble("rollWindow", "轮指窗口 ms", OverlaySettings.RollWindowMin, OverlaySettings.RollWindowMax, delegate(double v) { cfg.RollWindow = v; });
            ReadDouble("mergeMs", "双押合并阈值 ms", OverlaySettings.MergeMsMin, OverlaySettings.MergeMsMax, delegate(double v) { cfg.MergeMs = v; });
            ReadInt("source", "谱面数据源", 0, 2, delegate(int v) { cfg.Source = v == 1 ? "live" : v == 2 ? "disk" : "auto"; });
            ReadText("chartPath", delegate(string v) { cfg.ChartPath = v; });
            cfg.KeyHeight = OverlaySettings.DefaultKeyHeight;
            return errors.Count == 0;
        }

        private void ReportErrors()
        {
            MessageBox.Show(this, "以下设置无法应用，请修正后重试：\n\n" + string.Join("\n", errors.ToArray()),
                "设置有误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (firstBad != null && !firstBad.IsDisposed && firstBad.CanFocus) firstBad.Focus();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (pageTitleFade != null) pageTitleFade.Dispose();
                // baseFont / headFont / titleFont / brandFont come from the shared UiTheme
                // font cache and are reused by the next settings window, so they must not be
                // disposed here.
                baseFont = null;
                headFont = null;
                titleFont = null;
                brandFont = null;
            }
            base.Dispose(disposing);
        }
    }
}
