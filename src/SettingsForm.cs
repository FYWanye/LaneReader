using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LaneReader
{
    /// <summary>
    /// Fluent-style settings. Edits stay in a private working copy until 应用; 取消 never
    /// writes to the caller. Persistence remains the Applied subscriber's responsibility.
    /// </summary>
    public sealed class SettingsForm : Form
    {
        public delegate void ApplyDelegate(OverlaySettings s);
        public event ApplyDelegate Applied;

        private readonly OverlaySettings cfg;
        private readonly OverlaySettings target;
        private readonly Panel card = new Panel();
        private readonly Button[] nav = new Button[4];
        private readonly Label pageTitle = new Label { Tag = "pageTitle" };
        private int currentSection = -1;
        private readonly List<string> errors = new List<string>();
        private Control firstBad;
        private Font baseFont;
        private Font headFont;
        private Font titleFont;
        private Label skinInfo;
        private SkinSwatch skinSwatch;
        private int skinGeneration;

        private sealed class SkinDescription
        {
            public readonly string Text;
            public readonly Color[] Colors;

            public SkinDescription(string text, Color[] colors)
            {
                Text = text;
                Colors = colors;
            }
        }

        private const int NavW = 172;
        private const int CardMargin = 24;
        private const int CardGap = 14;
        private const int RowHeight = 56;
        private const string BuiltInSkinText = "内置蓝白  ·  左手蓝色 / 右手白色";
        private static readonly Color Bg = UiTheme.Bg;
        private static readonly Color CardBg = UiTheme.Card;

        public SettingsForm(OverlaySettings initial)
        {
            cfg = initial != null ? initial.Clone() : new OverlaySettings();
            target = initial;

            Text = "LaneReader 设置";
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            BackColor = Bg;
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);

            baseFont = UiTheme.MakeFont(9f, FontStyle.Regular);
            headFont = UiTheme.MakeFont(9.5f, FontStyle.Bold);
            titleFont = UiTheme.MakeFont(17f, FontStyle.Regular);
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
            card.Padding = new Padding(0, 0, 4, 12);
            card.AutoScroll = true;
            card.Resize += delegate { LayoutCards(); };
            Controls.Add(card);

            var top = new Panel { Dock = DockStyle.Top, Height = 80, BackColor = Bg };
            pageTitle.AutoSize = true;
            pageTitle.ForeColor = UiTheme.Text;
            pageTitle.Font = titleFont;
            pageTitle.Location = new Point(CardMargin, 23);
            pageTitle.BackColor = Bg;
            top.Controls.Add(pageTitle);
            Controls.Add(top);

            var navPanel = new Panel { Dock = DockStyle.Left, Width = NavW, BackColor = UiTheme.Sidebar, Padding = new Padding(12, 22, 12, 0) };
            var appName = new Label
            {
                Text = "LaneReader", AutoSize = true, ForeColor = UiTheme.Text,
                Font = headFont, Location = new Point(24, 20), BackColor = UiTheme.Sidebar
            };
            var appKind = new Label
            {
                Text = "读谱辅助", AutoSize = true, ForeColor = UiTheme.Muted,
                Font = baseFont, Location = new Point(24, 45), BackColor = UiTheme.Sidebar
            };
            navPanel.Controls.Add(appName);
            navPanel.Controls.Add(appKind);
            string[] navNames = { "外观", "皮肤", "排键", "数据源与关于" };
            for (int i = nav.Length - 1; i >= 0; i--)
            {
                nav[i] = MakeNav(navNames[i], i);
                nav[i].Margin = new Padding(0, 0, 0, 6);
                navPanel.Controls.Add(nav[i]);
            }
            Controls.Add(navPanel);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 68, BackColor = Bg };
            var apply = new ModernButton
            {
                Text = "应用", Primary = true, Size = new Size(108, 34),
                Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(0, 16)
            };
            var cancel = new ModernButton
            {
                Text = "取消", Ghost = true, Size = new Size(88, 34),
                Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(0, 16)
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
                cancel.Location = new Point(bottom.Width - 88 - CardMargin, 16);
                apply.Location = new Point(bottom.Width - 88 - 108 - CardMargin - 10, 16);
            };
            cancel.Location = new Point(bottom.Width - 88 - CardMargin, 16);
            apply.Location = new Point(bottom.Width - 88 - 108 - CardMargin - 10, 16);
            Controls.Add(bottom);

            ShowSection(0);
        }

        private Button MakeNav(string text, int idx)
        {
            var b = new NavButton { Text = text, Height = 40, Dock = DockStyle.Top, Tag = idx };
            b.Click += delegate { ShowSection(idx); };
            return b;
        }

        private void ShowSection(int idx)
        {
            if (idx == currentSection) return;
            if (currentSection >= 0 && !ReadAll()) { ReportErrors(); return; }
            skinGeneration++;
            currentSection = idx;
            pageTitle.Text = new[] { "外观", "皮肤", "排键", "数据源与关于" }[idx];
            for (int i = 0; i < nav.Length; i++)
            {
                NavButton nb = nav[i] as NavButton;
                if (nb != null) nb.Selected = i == idx;
            }
            card.SuspendLayout();
            while (card.Controls.Count > 0) card.Controls[0].Dispose();
            switch (idx)
            {
                case 0: BuildLook(); break;
                case 1: BuildSkin(); break;
                case 2: BuildPlanner(); break;
                default: BuildSource(); break;
            }
            LayoutCards();
            card.ResumeLayout();
        }

        private int AvailableCardWidth()
        {
            int width = card.ClientSize.Width - CardMargin * 2 - SystemInformation.VerticalScrollBarWidth;
            return Math.Max(360, width);
        }

        private void LayoutCards()
        {
            if (card == null || card.IsDisposed) return;
            int width = AvailableCardWidth();
            foreach (Control c in card.Controls)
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

        private Panel Card(int y, int h)
        {
            return new CardPanel
            {
                Location = new Point(CardMargin, y), Size = new Size(AvailableCardWidth(), h),
                BackColor = CardBg, Anchor = AnchorStyles.Top | AnchorStyles.Left
            };
        }

        private Label Head(Panel p, string text)
        {
            var l = new Label
            {
                Text = text, AutoSize = true, Location = new Point(18, 15),
                ForeColor = UiTheme.Text, Font = headFont, BackColor = Color.Transparent
            };
            p.Controls.Add(l);
            return l;
        }

        private SettingRow Row(Panel p, string title, string description, Control editor, int y, bool child)
        {
            var row = new SettingRow(title, description, child) { Location = new Point(0, y), Size = new Size(p.ClientSize.Width, RowHeight) };
            row.SetEditor(editor);
            row.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            p.Controls.Add(row);
            return row;
        }

        private NumericUpDown Number(string tag, int min, int max, int value)
        {
            var n = new DarkNumericUpDown
            {
                Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, value)),
                Width = 86, Height = 28, Tag = tag, AccessibleName = tag
            };
            return n;
        }

        private DarkNumericUpDown DecimalNumber(string tag, double min, double max, double value, int decimals, double increment)
        {
            var n = new DarkNumericUpDown
            {
                Minimum = (decimal)min, Maximum = (decimal)max,
                DecimalPlaces = decimals, Increment = (decimal)increment,
                Width = 86, Height = 28, Tag = tag, AccessibleName = tag
            };
            n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, (decimal)value));
            return n;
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
                Text = text, Ghost = true, Size = new Size(width, 32), CornerRadius = 4f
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
                Size = new Size(226, 34), ColumnCount = 5, RowCount = 1,
                BackColor = CardBg, Margin = Padding.Empty, Padding = Padding.Empty
            };
            SetColumns(group, Abs(82), Abs(26), Abs(82), Abs(26), Pct(100));
            NumericUpDown width = Number("width", OverlaySettings.SizeMin, OverlaySettings.SizeMax, cfg.W);
            NumericUpDown height = Number("height", OverlaySettings.SizeMin, OverlaySettings.SizeMax, cfg.H);
            width.Dock = DockStyle.Fill; height.Dock = DockStyle.Fill;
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
                ForeColor = UiTheme.Muted, BackColor = CardBg, Margin = Padding.Empty
            };
        }

        private void AddFontSizeRow(Panel p, int y, CheckBox master)
        {
            var group = new TableLayoutPanel
            {
                Size = new Size(226, 34), ColumnCount = 4, RowCount = 1,
                BackColor = CardBg, Margin = Padding.Empty, Padding = Padding.Empty
            };
            SetColumns(group, Abs(82), Abs(44), Abs(82), Pct(100));
            NumericUpDown title = Number("hdrFontSize", OverlaySettings.FontSizeMin, OverlaySettings.FontSizeMax, cfg.HdrFontSize);
            NumericUpDown status = Number("subFontSize", OverlaySettings.FontSizeMin, OverlaySettings.FontSizeMax, cfg.SubFontSize);
            title.Dock = DockStyle.Fill; status.Dock = DockStyle.Fill;
            title.Enabled = status.Enabled = master.Checked;
            master.CheckedChanged += delegate { title.Enabled = status.Enabled = master.Checked; };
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
            Head(window, "窗口设置");
            SliderValuePair opacity = Slider("opacity", OverlaySettings.OpacityMin, OverlaySettings.OpacityMax, cfg.Opacity, "%", 0);
            opacity.AccessibleName = "整体透明度";
            Row(window, "整体透明度", "20–100%", opacity, 42, false);
            AddWindowSizeRow(window, 42 + RowHeight);
            Row(window, "音符高度", "设为 0 自动适配", Number("noteHeight", OverlaySettings.NoteHeightMin, OverlaySettings.NoteHeightMax, cfg.NoteHeight), 42 + RowHeight * 2, false);
            Row(window, "目标帧率", "30–360 FPS", Number("targetFps", OverlaySettings.TargetFpsMin, OverlaySettings.TargetFpsMax, cfg.TargetFps), 42 + RowHeight * 3, false);
            Row(window, "鼠标穿透", "开启后无法右键点击，按 F8 打开设置", Toggle("clickThrough", cfg.ClickThrough), 42 + RowHeight * 4, false);
            Row(window, "显示 FPS 与帧时间", "查看当前帧率及尾帧耗时", Toggle("showFps", cfg.ShowFps), 42 + RowHeight * 5, false);
            card.Controls.Add(window);
            y += window.Height + CardGap;

            var header = Card(y, 42 + RowHeight * 5);
            Head(header, "顶部信息栏");
            ModernCheckBox master = Toggle("showLabels", cfg.ShowLabels);
            Row(header, "显示顶部信息栏", "标题、状态与排键提示", master, 42, false);
            ModernCheckBox showTitle = Toggle("showTitle", cfg.ShowTitle);
            ModernCheckBox showStatus = Toggle("showStatus", cfg.ShowStatus);
            ModernCheckBox showPlan = Toggle("showPlan", cfg.ShowPlan);
            showTitle.Enabled = showStatus.Enabled = showPlan.Enabled = master.Checked;
            master.CheckedChanged += delegate { showTitle.Enabled = showStatus.Enabled = showPlan.Enabled = master.Checked; };
            Row(header, "显示标题", "", showTitle, 42 + RowHeight, true);
            Row(header, "显示状态栏", "", showStatus, 42 + RowHeight * 2, true);
            Row(header, "显示排键提示", "", showPlan, 42 + RowHeight * 3, true);
            AddFontSizeRow(header, 42 + RowHeight * 4, master);
            card.Controls.Add(header);
            y += header.Height + CardGap;

            var judgment = Card(y, 42 + RowHeight * 2);
            Head(judgment, "判定与轨道");
            SliderValuePair approach = Slider("approach", 30, 800, (int)Math.Round(cfg.Approach * 100), " 秒", 2);
            Row(judgment, "音符提前量", "数值越大越早看到音符，按 F4/F5 可微调", approach, 42, false);
            Row(judgment, "显示小节线", "", Toggle("showBarLines", cfg.ShowBarLines), 42 + RowHeight, false);
            card.Controls.Add(judgment);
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
            Row(paths, "皮肤来源", "可选择皮肤文件夹，或直接导入 .osk / PNG", sourceGroup, 42 + RowHeight * 2 + 4, false);
            card.Controls.Add(paths);
            y += paths.Height + CardGap;

            var rendering = Card(y, 42 + RowHeight * 3);
            Head(rendering, "渲染选项");
            Row(rendering, "音符使用皮肤图片", "关闭后使用皮肤配色绘制色块", Toggle("noteImages", cfg.NoteImages), 42, false);
            Row(rendering, "显示舞台边框与灯光", "", Toggle("showStage", cfg.ShowStage), 42 + RowHeight, false);
            Row(rendering, "判定线跟随皮肤 HitPosition", "使用皮肤定义的判定线位置", Toggle("skinSync", cfg.SkinSync), 42 + RowHeight * 2, false);
            card.Controls.Add(rendering);
            y += rendering.Height + CardGap;

            var speed = Card(y, 42 + RowHeight);
            Head(speed, "下落速度");
            SliderValuePair scroll = Slider("scrollSpeed", 1, 100, (int)Math.Round(cfg.ScrollSpeed), "", 0);
            Row(speed, "音符下落速度 (Scroll Speed)", "30 为标准速度", scroll, 42, false);
            card.Controls.Add(speed);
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
            var planner = new ModernComboBox { Tag = "planner", Width = 220, Height = 30, AccessibleName = "排键手法" };
            planner.AddItems(PlannerBridge.PlannerNames);
            if (cfg.Planner >= 0 && cfg.Planner < PlannerBridge.PlannerNames.Length) planner.SelectedIndex = cfg.Planner;
            Row(plannerCard, "排键手法", "选择分配轨道的手法", planner, 42, false);
            Row(plannerCard, "内轮优先", "开启后内侧手指优先落键", Toggle("outerRoll", cfg.OuterRoll), 42 + RowHeight, false);
            Row(plannerCard, "时间重置间隔 (ms)", "40–2000；同一手连续击键的重置间隔", DecimalNumber("resetMs", OverlaySettings.ResetMsMin, OverlaySettings.ResetMsMax, cfg.ResetMs, 1, 1), 42 + RowHeight * 2, false);
            Row(plannerCard, "轮指窗口 (ms)", "40–2000；判定相邻音符可使用轮指的时间范围", DecimalNumber("rollWindow", OverlaySettings.RollWindowMin, OverlaySettings.RollWindowMax, cfg.RollWindow, 1, 1), 42 + RowHeight * 3, false);
            Row(plannerCard, "双押合并阈值 (ms)", "0–500；设为 0 关闭合并", DecimalNumber("mergeMs", OverlaySettings.MergeMsMin, OverlaySettings.MergeMsMax, cfg.MergeMs, 1, 1), 42 + RowHeight * 4, false);
            card.Controls.Add(plannerCard);
        }

        // ------------------------------------------------------------ source / about

        private void BuildSource()
        {
            int y = 0;
            var sourceCard = Card(y, 42 + RowHeight * 2 + 4);
            Head(sourceCard, "谱面数据");
            var source = new ModernComboBox { Tag = "source", Width = 224, Height = 30, AccessibleName = "谱面数据源" };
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
            Row(sourceCard, "备用谱面路径", "用于自动回退或仅磁盘谱面模式", pathGroup, 42 + RowHeight + 4, false);
            card.Controls.Add(sourceCard);
            y += sourceCard.Height + CardGap;

            string[,] shortcuts =
            {
                { "F1", "切换鼠标穿透" }, { "F2", "显示 / 隐藏读谱窗口" },
                { "F3", "切换排键手法" }, { "F4", "减少音符提前量" },
                { "F5", "增加音符提前量" }, { "F6", "选择 .adofai 谱面" },
                { "F7", "强制刷新数据源" }, { "F8", "打开设置" },
                { "Ctrl+Alt+方向键", "移动读谱窗口" }
            };
            var keys = Card(y, 42 + shortcuts.GetLength(0) * 40 + 16);
            Head(keys, "快捷键一览");
            for (int i = 0; i < shortcuts.GetLength(0); i++)
            {
                var row = new ShortcutRow(shortcuts[i, 0], shortcuts[i, 1])
                {
                    Location = new Point(18, 44 + i * 40),
                    Size = new Size(keys.ClientSize.Width - 36, 38),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
                };
                keys.Controls.Add(row);
            }
            card.Controls.Add(keys);
            y += keys.Height + CardGap;

            var about = Card(y, 70);
            Head(about, "关于");
            var aboutText = new Label
            {
                Text = "LaneReader  ·  冰与火之舞读谱辅助", AutoSize = false,
                Location = new Point(18, 40), Size = new Size(about.ClientSize.Width - 36, 22),
                ForeColor = UiTheme.Muted, BackColor = CardBg,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            about.Controls.Add(aboutText);
            card.Controls.Add(about);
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

        private Control FindTagged(string tag) { return FindTagged(card, tag); }

        private void SetTag(string tag, string value)
        {
            Control c = FindTagged(tag);
            if (c == null) return;
            if (c is TextBox) ((TextBox)c).Text = value;
            else if (c is ModernComboBox)
            {
                int index;
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out index)) ((ModernComboBox)c).SelectedIndex = index;
            }
            else if (c is CheckBox) ((CheckBox)c).Checked = value == "1";
            else if (c is NumericUpDown)
            {
                decimal d;
                if (decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out d))
                {
                    NumericUpDown n = (NumericUpDown)c;
                    ((NumericUpDown)c).Value = Math.Max(n.Minimum, Math.Min(n.Maximum, d));
                }
            }
        }

        private string GetTag(string tag)
        {
            Control c = FindTagged(tag);
            if (c is TextBox) return ((TextBox)c).Text;
            if (c is ModernComboBox) return ((ModernComboBox)c).SelectedIndex.ToString(CultureInfo.InvariantCulture);
            if (c is CheckBox) return ((CheckBox)c).Checked ? "1" : "0";
            if (c is NumericUpDown) return ((NumericUpDown)c).Value.ToString(CultureInfo.InvariantCulture);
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
            base.Dispose(disposing);
            if (!disposing) return;
            if (headFont != null) { headFont.Dispose(); headFont = null; }
            if (titleFont != null) { titleFont.Dispose(); titleFont = null; }
            if (baseFont != null) { baseFont.Dispose(); baseFont = null; }
        }
    }
}
