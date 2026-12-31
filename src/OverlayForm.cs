using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LaneReader
{
    /// <summary>
    /// The LaneReader overlay: a topmost transparent window styled like a lightweight
    /// osu!mania client. Live chart comes from the game's shared memory (macro channel);
    /// fallback is disk chart + read-only clock scan. Skin bitmaps/colours/layout come
    /// from an osu! skin folder (E:\CCW_Test\osu_skin by default).
    /// </summary>
    public sealed class OverlayForm : Form
    {
        private const double DefaultScrollSpeed = 30.0;
        private const string DefaultNoteBlueResource = "LaneReader.DefaultNoteBlue.png";
        private const string DefaultNoteWhiteResource = "LaneReader.DefaultNoteWhite.png";
        private const string DefaultNoteBlueHoldResource = "LaneReader.DefaultNoteBlueHold.png";
        private const string DefaultNoteWhiteHoldResource = "LaneReader.DefaultNoteWhiteHold.png";
        private const int WS_EX_LAYERED = 0x80000;
        private const int WS_EX_TRANSPARENT = 0x20;
        private const int GWL_EXSTYLE = -20;
        private const int ULW_ALPHA = 2;
        private const int AC_SRC_ALPHA = 1;
        private const uint SRCCOPY = 0x00CC0020;

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int W, H; public SIZE(int w, int h) { W = w; H = h; } }
        [StructLayout(LayoutKind.Sequential)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint Size;
            public int Width;
            public int Height;
            public ushort Planes;
            public ushort BitCount;
            public uint Compression;
            public uint SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public uint ClrUsed;
            public uint ClrImportant;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER Header;
            public uint Color;
        }

        [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT dst, ref SIZE size, IntPtr hdcSrc, ref POINT src, int crKey, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")] private static extern uint TimeBeginPeriod(uint period);
        [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")] private static extern uint TimeEndPeriod(uint period);
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();

        private readonly SongClock clock = new SongClock();
        private readonly LiveChart live = new LiveChart();
        private readonly ChartPathScanner scanner = new ChartPathScanner();
        private readonly BridgePatcher bridgePatcher = new BridgePatcher();
        private string settingsPath;
        private OverlaySettings cfg;
        private OsuSkin skin = new OsuSkin();
        private SettingsForm settingsForm;
        private NotifyIcon trayIcon;
        private Icon trayIconObject;
        private IntPtr trayIconHandle;
        private ToolStripMenuItem overlayClickThroughItem;
        private ToolStripMenuItem trayClickThroughItem;
        private Rectangle bridgeBannerRect = Rectangle.Empty;
        private Point mouseDownPos;
        private bool mouseMoved;

        // ---- tray restore fade + status/banner state fades (time based, frame-pump driven) ----
        private long fadeStartQpc, fadeUntilQpc;
        private long statusChangeQpc;
        private string lastStatus = "";
        private long bannerChangeQpc;
        private bool bannerLastVisible;
        private float bannerAlpha;
        private const long FadeMs = 150;

        private int gamePid;
        private long lastFindMs;
        private long lastScanMs;
        private long liveLostAt;
        private long lastLiveReadQpc;

        private Note[] notes = new Note[0];
        private int[] lanes = new int[0];
        private Note[] noteRangeSource;
        private bool noteRangeSorted;
        private int[] holdIndex = new int[0];
        private int holdCount;
        private int holdCursor;
        private double holdCursorSong = double.NaN;
        private const double PastJudgeSeconds = 0.35;
        private readonly MethodInvoker tickInvoker;
        private string chartTitle = "";
        private bool liveMode;
        private double lastSong = double.NaN;
        private string planSummary = "";
        private string status = "";
        private readonly AdofaiChart chart = new AdofaiChart();
        private readonly long[] keyFlashUntil = new long[4];

        // ---- render caches (the whole point of the performance pass) ----
        private Bitmap staticBmp;              // playfield / stage / columns / keys / labels, rebuilt only on change
        private Bitmap keysTopBmp;             // the key plane, blitted AFTER the notes so they slide under it
        private bool keysPlaneReady;
        private Bitmap frameBmp;               // reused per-frame surface
        private Graphics frameG;
        private Font hdrFont, subFont, keyFont;
        private SolidBrush hdrBrush, statusBrush, planBrush, keyLabelBrush, fpsBgBrush;
        private Bitmap[] cNotes = new Bitmap[4], cNotesH = new Bitmap[4], cNotesL = new Bitmap[4];
        private Bitmap[] cKeys = new Bitmap[4], cKeysD = new Bitmap[4];
        private Bitmap cStageLeft, cStageRight, cStageBottom, cStageLight;
        private IntPtr hScreenDC, hMemDC, hDib, hOldDib;
        private IntPtr hStaticDC, hStaticDib, hOldStaticDib;
        private SolidBrush[] cFill = new SolidBrush[4], cFillDim = new SolidBrush[4];
        private Pen[] cBorder = new Pen[4];
        private bool staticDirty = true;
        private bool presented;
        private string lastHeader = "";
        private string lastLine1, lastLine2, lastPlan = "";
        private string liveLine2Cache;
        private int liveLine2Planner = -1;
        private string liveLine2Status, liveLine2Extra;
        private double lastRenderedSong = double.NaN;
        private StageLayout cachedLayout;
        private double perfSumMs;
        private int perfFrames;
        private long perfLastLog;
        private double drawMs, presentMs, tickMs;
        private int renderCount, staticRebuilds;
        private long framePeriodQpc, lastPresentQpc;
        private readonly long[] frameIntervals = new long[120];
        private int frameIntervalCount, frameIntervalIndex;
        private long lastFrameSampleQpc, lastFpsUpdateQpc;
        private string fpsText = "";
        /// <summary>Primary FPS reading, drawn bright: the number a player actually watches.</summary>
        private string fpsPrimaryText = "";
        /// <summary>Tail frame-time metrics, drawn dim so they never compete with the title.</summary>
        private string fpsTailText = "";
        private Bitmap headerBmp;
        private string headerVisualKey = "";
        private Bitmap fpsBmp;
        private string fpsBmpKey = "";
        private Rectangle fpsSlot;
        private SolidBrush fpsTailBrush;
        private SolidBrush fpsPrimaryBrush;
        private Pen fpsSepPen;
        /// <summary>Measured width of the bright FPS tier, used to place the divider and the tail.</summary>
        private int fpsPrimaryWidth;
        private const int FpsGap = 12;
        private const float FpsRadius = 7f;
        private readonly long[] sortedFrameIntervals = new long[120];
        private Thread frameThread;
        private volatile bool frameThreadRunning;
        private volatile bool fastPump;
        private int tickPending;
        private long tickPostedQpc;
        private long dispatchSumQpc, dispatchWorstQpc;
        private int dispatchSamples;
        private long sourceReadSumQpc, sourceReadWorstQpc;
        private int sourceReadSamples;
        private long lastMotionQpc;
        private double motionResidualSumMs, motionWorstLeadMs, motionWorstLagMs;
        private int motionSamples;

        public OverlayForm(string settingsPath)
        {
            this.settingsPath = settingsPath;
            Text = "LaneReader Overlay";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Color.Black;
            framePeriodQpc = Clock.Frequency / 60;
            // One reusable delegate: the pump posts this instead of allocating a new
            // closure on every frame.
            tickInvoker = delegate { Tick(this, EventArgs.Empty); };

            cfg = OverlaySettings.Load(settingsPath);
            ApplyProgramOverrides();
            if (cfg.X != int.MinValue) { Left = cfg.X; Top = cfg.Y; }
            else
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                Left = wa.Right - cfg.W - 24;
                Top = wa.Top + 24;
            }
            ClientSize = new Size(cfg.W, cfg.H);
            ClampToScreen();
            ApplyPlannerToLive();
            ReloadSkin();

            BuildContextMenu();
        }

        private void BuildContextMenu()
        {
            var menu = new ContextMenuStrip
            {
                BackColor = Color.FromArgb(28, 28, 30),
                ForeColor = Color.White,
                ShowImageMargin = false,
                Renderer = new DarkMenuRenderer()
            };
            var settingsItem = new ToolStripMenuItem("设置…");
            settingsItem.Click += delegate { OpenSettings(); };
            menu.Items.Add(settingsItem);
            var chartItem = new ToolStripMenuItem("选择谱面…");
            chartItem.Click += delegate { PickChart(); };
            menu.Items.Add(chartItem);
            overlayClickThroughItem = new ToolStripMenuItem("鼠标穿透");
            overlayClickThroughItem.Click += delegate { SetClickThrough(!cfg.ClickThrough); };
            menu.Items.Add(overlayClickThroughItem);
            var hideItem = new ToolStripMenuItem("隐藏到托盘");
            hideItem.Click += delegate { HideToTray(); };
            menu.Items.Add(hideItem);
            var repairItem = new ToolStripMenuItem("安装/修复 FrostBeat 补丁");
            repairItem.Click += delegate { RequestBridgeRepair(); };
            menu.Items.Add(repairItem);
            menu.Items.Add(new ToolStripSeparator());
            var exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { Close(); };
            menu.Items.Add(exitItem);
            ContextMenuStrip = menu;
            UpdateClickThroughLabels();
        }

        private void ApplyProgramOverrides()
        {
            if (Program.SourceMode != null) cfg.Source = Program.SourceMode;
            if (Program.ChartPath != null && Program.ChartPath.Length > 0)
            {
                cfg.ChartPath = Program.ChartPath;
                LoadChart(cfg.ChartPath);
            }
        }

        private void ApplyPlannerToLive()
        {
            live.Options.Kind = (PlannerBridge.PlannerKind)cfg.Planner;
            live.Options.ResetMs = cfg.ResetMs;
            live.Options.RollWindowMs = cfg.RollWindow;
            live.Options.MergeMs = cfg.MergeMs;
            live.Options.MaxHardResistBpm = 840.0;
            live.Options.OuterRoll = cfg.OuterRoll;
        }

        public void ReloadSkin()
        {
            OsuSkin next = null;
            try
            {
                var candidates = OsuSkin.Discover(cfg.SkinPath);
                if (candidates.Count > 0)
                {
                    string err;
                    next = OsuSkin.Load(candidates[0], candidates.GetRange(1, candidates.Count - 1), out err);
                }
            }
            catch { }
            if (skin != null) skin.Dispose();
            skin = next ?? new OsuSkin();
            staticDirty = true;
        }

        /// <summary>
        /// Scroll speed is an independent timing control. A synced external skin maps
        /// HitPosition and osu! scroll speed to the travel time; otherwise the manual
        /// approach is treated as the travel time at the default speed of 30.
        /// </summary>
        private double EffectiveApproach()
        {
            double speed = Math.Max(1.0, cfg.ScrollSpeed);
            double seconds;
            if (cfg.UseSkin && cfg.SkinSync && skin.Valid)
                seconds = (skin.HitPosition / 480.0) / (speed / 27.0);
            else
                seconds = cfg.Approach * DefaultScrollSpeed / speed;
            if (seconds < 0.3) seconds = 0.3;
            if (seconds > 8.0) seconds = 8.0;
            return seconds;
        }

        /// <summary>
        /// Keeps the overlay fully inside a screen's working area. A saved size taller than
        /// the display (e.g. h=1400 on a 1080p screen) used to push the key row and labels
        /// off-screen, and a window dragged beyond an edge became impossible to click back.
        /// </summary>
        private static Rectangle FitBoundsToScreen(int left, int top, int w, int h)
        {
            Rectangle wa = Screen.FromPoint(new Point(left + w / 2, top + h / 2)).WorkingArea;
            int maxW = Math.Max(OverlaySettings.SizeMin, wa.Width);
            int maxH = Math.Max(OverlaySettings.SizeMin, wa.Height);
            if (w < OverlaySettings.SizeMin) w = OverlaySettings.SizeMin;
            if (w > maxW) w = maxW;
            if (h < OverlaySettings.SizeMin) h = OverlaySettings.SizeMin;
            if (h > maxH) h = maxH;
            if (left < wa.Left) left = wa.Left;
            if (left > wa.Right - w) left = wa.Right - w;
            if (top < wa.Top) top = wa.Top;
            if (top > wa.Bottom - h) top = wa.Bottom - h;
            return new Rectangle(left, top, w, h);
        }

        private void ClampToScreen()
        {
            Rectangle fit = FitBoundsToScreen(Left, Top, cfg.W, cfg.H);
            if (fit.Width != cfg.W || fit.Height != cfg.H)
            {
                cfg.W = fit.Width;
                cfg.H = fit.Height;
                ClientSize = new Size(cfg.W, cfg.H);
            }
            Left = fit.Left;
            Top = fit.Top;
            cfg.X = Left;
            cfg.Y = Top;
        }

        private void ApplySettings(OverlaySettings s)
        {
            int oldW = cfg.W, oldH = cfg.H;
            cfg = s;
            cfg.X = Left;
            cfg.Y = Top;
            if (oldW != cfg.W || oldH != cfg.H)
            {
                ClientSize = new Size(cfg.W, cfg.H);
                int dw = cfg.W - oldW;
                Left -= dw / 2;
                Top -= (cfg.H - oldH) / 2;
            }
            ClampToScreen();
            // Deliberately not TrySaveSettings: SettingsForm catches whatever Applied
            // throws and reports "应用设置失败" while keeping the window open.
            PersistSettings(true);
            ApplyPlannerToLive();
            ReloadSkin();
            ApplyClickThrough();
            UpdateClickThroughLabels();
            UpdateRefresh();
            staticDirty = true;
            RebuildCurrent();
        }

        /// <summary>
        /// Write the settings to the first location that accepts them. When the loaded
        /// file is not writable (read-only %APPDATA%, a locked file) the portable file
        /// named by <see cref="Program.FallbackSettingsPath"/> takes the write and then
        /// becomes the live path, so later saves are not lost either.
        /// </summary>
        /// <param name="throwOnFailure">
        /// Rethrow when nothing could be written. SettingsForm relies on the exception
        /// to report "应用设置失败"; paths that cannot show a dialog pass false.
        /// </param>
        private void PersistSettings(bool throwOnFailure)
        {
            Exception firstError = null;
            try
            {
                cfg.Save(settingsPath);
                return;
            }
            catch (Exception ex) { firstError = ex; }

            string fallback = Program.FallbackSettingsPath;
            if (!string.IsNullOrEmpty(fallback) &&
                !string.Equals(fallback, settingsPath, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    cfg.Save(fallback);
                    settingsPath = fallback;
                    Program.FallbackSettingsPath = null;
                    status = "设置已保存到便携文件：" + Path.GetFileName(fallback);
                    return;
                }
                catch (Exception ex) { firstError = ex; }
            }

            if (throwOnFailure) throw new IOException("无法保存 LaneReader 设置：" + settingsPath, firstError);
            status = "设置未保存：" + firstError.Message;
        }

        /// <summary>
        /// Persist settings from a path that cannot show a dialog (drag, tray hide, closing).
        /// A failure here only degrades the status line.
        /// </summary>
        private void TrySaveSettings()
        {
            PersistSettings(false);
        }

        private void OpenSettings()
        {
            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                settingsForm.Activate();
                return;
            }
            settingsForm = new SettingsForm(CloneCfg());
            settingsForm.Applied += ApplySettings;
            settingsForm.Show(this);
            settingsForm.Activate();
        }

        private OverlaySettings CloneCfg()
        {
            var c = new OverlaySettings();
            c.Source = cfg.Source; c.Planner = cfg.Planner; c.ResetMs = cfg.ResetMs;
            c.RollWindow = cfg.RollWindow; c.MergeMs = cfg.MergeMs; c.OuterRoll = cfg.OuterRoll;
            c.Approach = cfg.Approach; c.Opacity = cfg.Opacity; c.ClickThrough = cfg.ClickThrough;
            c.X = Left; c.Y = Top; c.W = cfg.W; c.H = cfg.H; c.ChartPath = cfg.ChartPath;
            c.SkinPath = cfg.SkinPath; c.UseSkin = cfg.UseSkin; c.SkinSync = cfg.SkinSync;
            c.ScrollSpeed = cfg.ScrollSpeed; c.ShowStage = cfg.ShowStage; c.ShowKeys = cfg.ShowKeys;
            c.ShowLabels = cfg.ShowLabels; c.ShowFps = cfg.ShowFps; c.ShowBarLines = cfg.ShowBarLines;
            c.LaneLabels = cfg.LaneLabels; c.NoteImages = cfg.NoteImages;
            c.NoteScale = cfg.NoteScale; c.NoteHeight = cfg.NoteHeight;
            c.StageBg = cfg.StageBg; c.StageBgA = cfg.StageBgA; c.ColTintA = cfg.ColTintA;
            c.JudgeLineColor = cfg.JudgeLineColor; c.JudgeLineA = cfg.JudgeLineA;
            c.BarLineColor = cfg.BarLineColor; c.BarLineA = cfg.BarLineA; c.KeyHeight = cfg.KeyHeight;
            c.NoteColor0 = cfg.NoteColor0; c.NoteColor1 = cfg.NoteColor1;
            c.NoteColor2 = cfg.NoteColor2; c.NoteColor3 = cfg.NoteColor3;
            c.HdrFontSize = cfg.HdrFontSize; c.SubFontSize = cfg.SubFontSize;
            c.HdrColor = cfg.HdrColor; c.StatusColor = cfg.StatusColor; c.PlanColor = cfg.PlanColor;
            c.ShowTitle = cfg.ShowTitle; c.ShowStatus = cfg.ShowStatus; c.ShowPlan = cfg.ShowPlan;
            c.KeyLabelSize = cfg.KeyLabelSize; c.KeyLabelColor = cfg.KeyLabelColor;
            c.ShowKeyLabels = cfg.ShowKeyLabels;
            c.TargetFps = cfg.TargetFps;
            return c;
        }

        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= WS_EX_LAYERED; return cp; }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            bridgePatcher.Start();
            TimeBeginPeriod(1);
            ApplyClickThrough();
            UpdateRefresh();
            CreateTrayIcon();
            StartFramePump();
            if ((cfg.Source == "disk") && (cfg.ChartPath.Length == 0 || !File.Exists(cfg.ChartPath))) PickChart();
        }

        private void PickChart()
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = "选择 .adofai 谱面（磁盘兜底，只读）";
            dlg.Filter = "ADOFAI 谱面 (*.adofai)|*.adofai|所有文件 (*.*)|*.*";
            dlg.CheckFileExists = true;
            try
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    cfg.Source = "disk";
                    LoadChart(dlg.FileName);
                }
                else status = "未选择谱面（可在右键菜单中选择谱面）";
            }
            catch (Exception ex) { status = "选择谱面失败: " + ex.Message; }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            StopFramePump();
            bridgePatcher.Dispose();
            TimeEndPeriod(1);
            DisposeTrayIcon();
            cfg.X = Left; cfg.Y = Top;
            TrySaveSettings();
            clock.Dispose();
            live.Dispose();
            skin.Dispose();
            DisposeCaches();
            base.OnFormClosing(e);
        }

        /// <summary>
        /// The tray icon is the single home base of the window: it is always present while
        /// the program runs, so a hidden overlay can always be brought back. The icon comes
        /// from the embedded LaneReader icon resource; a small in-memory drawing remains as a
        /// fallback for builds that were assembled without the resource.
        /// </summary>
        private void CreateTrayIcon()
        {
            trayIcon = new NotifyIcon { Text = "LaneReader 读谱悬浮窗" };
            trayIconObject = UiTheme.LoadResourceIcon("LaneReader.lanereader.ico", 32);
            if (trayIconObject == null)
            {
                using (Bitmap bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.Clear(Color.Transparent);
                        using (Brush baseBrush = new SolidBrush(Color.FromArgb(255, 18, 18, 18)))
                            FillRoundRect(g, 2f, 2f, 28f, 28f, 7f, baseBrush);
                        using (Pen blue = new Pen(Color.FromArgb(255, 10, 132, 255), 2.2f))
                        {
                            blue.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                            blue.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                            g.DrawLines(blue, new PointF[] {
                                new PointF(8f, 23f), new PointF(13f, 23f),
                                new PointF(13f, 13f), new PointF(18f, 13f),
                                new PointF(18f, 18f)
                            });
                        }
                        using (Pen white = new Pen(Color.FromArgb(255, 255, 255, 255), 2.2f))
                        {
                            white.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                            white.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                            g.DrawLine(white, 18f, 18f, 24f, 18f);
                            g.DrawLine(white, 24f, 18f, 24f, 9f);
                        }
                        using (Brush node = new SolidBrush(Color.FromArgb(255, 255, 255, 255)))
                            g.FillEllipse(node, 6.5f, 21.5f, 3f, 3f);
                        using (Brush node = new SolidBrush(Color.FromArgb(255, 10, 132, 255)))
                            g.FillEllipse(node, 22.5f, 7.5f, 3f, 3f);
                    }
                    trayIconHandle = bmp.GetHicon();
                    trayIconObject = Icon.FromHandle(trayIconHandle);
                }
            }
            trayIcon.Icon = trayIconObject;

            var trayMenu = new ContextMenuStrip
            {
                BackColor = Color.FromArgb(28, 28, 30),
                ForeColor = Color.White,
                ShowImageMargin = false,
                Renderer = new DarkMenuRenderer()
            };
            var showItem = new ToolStripMenuItem("显示悬浮窗");
            showItem.Click += delegate { ShowFromTray(); };
            trayMenu.Items.Add(showItem);
            var hideItem = new ToolStripMenuItem("隐藏到托盘");
            hideItem.Click += delegate { HideToTray(); };
            trayMenu.Items.Add(hideItem);
            trayClickThroughItem = new ToolStripMenuItem("鼠标穿透");
            trayClickThroughItem.Click += delegate { SetClickThrough(!cfg.ClickThrough); };
            trayMenu.Items.Add(trayClickThroughItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            var exitItem = new ToolStripMenuItem("退出程序");
            exitItem.Click += delegate { Close(); };
            trayMenu.Items.Add(exitItem);
            trayIcon.ContextMenuStrip = trayMenu;

            // Left click and double click both restore the window; right click opens the
            // menu above.
            trayIcon.MouseClick += delegate(object sender, MouseEventArgs args)
            {
                if (args.Button == MouseButtons.Left) ShowFromTray();
            };
            trayIcon.DoubleClick += delegate(object sender, EventArgs args) { ShowFromTray(); };
            trayIcon.Visible = true;
            UpdateClickThroughLabels();
        }

        private void DisposeTrayIcon()
        {
            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                trayIcon.ContextMenuStrip = null;
                trayIcon.Icon = null;
                trayIcon.Dispose();
                trayIcon = null;
            }
            if (trayIconObject != null) { trayIconObject.Dispose(); trayIconObject = null; }
            if (trayIconHandle != IntPtr.Zero) { DestroyIcon(trayIconHandle); trayIconHandle = IntPtr.Zero; }
        }

        /// <summary>Hide the window completely: no taskbar entry, no window, tray only.</summary>
        private void HideToTray()
        {
            Hide();
            status = "已隐藏到托盘：点击托盘图标可恢复悬浮窗";
        }

        /// <summary>Restore from the tray with a short fade so it never pops abruptly.</summary>
        private void ShowFromTray()
        {
            if (!Visible) Show();
            else BringToFront();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            TopMost = true;
            BeginFadeIn();
            Activate();
        }

        private void BeginFadeIn()
        {
            fadeStartQpc = Clock.Now;
            fadeUntilQpc = fadeStartQpc + Clock.Frequency * FadeMs / 1000;
        }

        private void UpdateClickThroughLabels()
        {
            string text = cfg.ClickThrough ? "鼠标穿透：开" : "鼠标穿透：关";
            if (overlayClickThroughItem != null) overlayClickThroughItem.Text = text;
            if (trayClickThroughItem != null) trayClickThroughItem.Text = text;
        }

        private void StartFramePump()
        {
            if (frameThread != null) return;
            frameThreadRunning = true;
            frameThread = new Thread(FramePump)
            {
                IsBackground = true,
                Name = "LaneReader frame pump"
            };
            frameThread.Start();
        }

        private void StopFramePump()
        {
            frameThreadRunning = false;
            Thread thread = frameThread;
            frameThread = null;
            if (thread != null && thread != Thread.CurrentThread && thread.IsAlive)
                thread.Join(500);
        }

        private void FramePump()
        {
            // WM_TIMER coalesces to roughly 31ms on some Windows configurations even when
            // asked for 4-16ms. This thread schedules the next present from the previous
            // present timestamp instead of firing a fixed stream of useless UI callbacks.
            long slowNext = Clock.Now;
            long lastPost = 0;
            long lastSeenPresent = 0;
            while (frameThreadRunning)
            {
                long now = Clock.Now;
                long due;
                if (fastPump)
                {
                    long period = framePeriodQpc > 0 ? framePeriodQpc : Clock.Frequency / 60;
                    due = lastPresentQpc > 0 ? lastPresentQpc + period : now;
                    if (lastPresentQpc == lastSeenPresent && now - lastPost < Clock.Frequency / 200)
                        due = now + Clock.Frequency / 200;
                    else if (lastPresentQpc != lastSeenPresent)
                        lastSeenPresent = lastPresentQpc;
                }
                else
                {
                    due = slowNext;
                }

                if (now >= due)
                {
                    if (Interlocked.CompareExchange(ref tickPending, 1, 0) == 0)
                    {
                        try
                        {
                            Interlocked.Exchange(ref tickPostedQpc, now);
                            BeginInvoke(tickInvoker);
                        }
                        catch (InvalidOperationException)
                        {
                            Interlocked.Exchange(ref tickPending, 0);
                            break;
                        }
                    }
                    lastPost = now;
                    if (!fastPump)
                    {
                        slowNext = now + Clock.Frequency / 30;
                        if (slowNext < now) slowNext = now + 1;
                    }
                }
                // Sleep until just before the next due time instead of waking every
                // millisecond: the pump used to burn a core on ~1000 wake-ups a second
                // to post ~70 frames. The wait is capped so a change of fastPump or of the
                // refresh rate is still picked up promptly.
                long remaining = due - now;
                if (remaining > Clock.Frequency / 500)
                {
                    long sleepMs = remaining * 1000 / Clock.Frequency - 1;
                    if (sleepMs > 12) sleepMs = 12;
                    if (sleepMs > 0) Thread.Sleep((int)sleepMs);
                }
                // Never Thread.Sleep(0) here: that is a yield, not a wait, and the pump
                // spun on a full core for the last millisecond of every frame period.
                else Thread.Sleep(1);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            staticDirty = true;
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            UpdateRefresh();
        }

        /// <summary>
        /// Frame pacing comes from the user's chosen target, not from probing the monitor:
        /// virtual display adapters (remote desktop, emulators) report refresh rates no panel
        /// can show, which scheduled frames that were never presented and read as stutter.
        /// </summary>
        private void UpdateRefresh()
        {
            int fps = cfg.TargetFps > 0 ? cfg.TargetFps : 60;
            long period = Clock.Frequency / fps;
            if (period != framePeriodQpc)
            {
                framePeriodQpc = period;
                if (Program.PerfLogging) PerfLog("target fps: " + fps + ", frame period " + period + " qpc");
            }
        }

        private void DisposeCaches()
        {
            ReleaseFrameSurface();
            ReleaseStaticSurface();
            for (int i = 0; i < 4; i++)
            {
                Bitmap[][] arrs = { cNotes, cNotesH, cNotesL, cKeys, cKeysD };
                foreach (Bitmap[] a in arrs) if (a[i] != null) { a[i].Dispose(); a[i] = null; }
                if (cFill[i] != null) { cFill[i].Dispose(); cFill[i] = null; }
                if (cFillDim[i] != null) { cFillDim[i].Dispose(); cFillDim[i] = null; }
                if (cBorder[i] != null) { cBorder[i].Dispose(); cBorder[i] = null; }
            }
            foreach (Bitmap b in new[] { cStageLeft, cStageRight, cStageBottom, cStageLight })
                if (b != null) b.Dispose();
            cStageLeft = cStageRight = cStageBottom = cStageLight = null;
            if (hScreenDC != IntPtr.Zero) { ReleaseDC(IntPtr.Zero, hScreenDC); hScreenDC = IntPtr.Zero; }
            if (hMemDC != IntPtr.Zero) { DeleteDC(hMemDC); hMemDC = IntPtr.Zero; }
            if (hStaticDC != IntPtr.Zero) { DeleteDC(hStaticDC); hStaticDC = IntPtr.Zero; }
            if (hdrFont != null) hdrFont.Dispose();
            if (subFont != null) subFont.Dispose();
            if (keyFont != null) keyFont.Dispose();
            if (hdrBrush != null) hdrBrush.Dispose();
            if (statusBrush != null) statusBrush.Dispose();
            if (planBrush != null) planBrush.Dispose();
            if (keyLabelBrush != null) keyLabelBrush.Dispose();
            if (fpsBgBrush != null) fpsBgBrush.Dispose();
            if (fpsPrimaryBrush != null) fpsPrimaryBrush.Dispose();
            if (fpsTailBrush != null) fpsTailBrush.Dispose();
            if (fpsSepPen != null) fpsSepPen.Dispose();
            hdrFont = subFont = keyFont = null;
            hdrBrush = statusBrush = planBrush = keyLabelBrush = fpsBgBrush = null;
            fpsPrimaryBrush = fpsTailBrush = null;
            fpsSepPen = null;
        }

        private void SetClickThrough(bool on)
        {
            cfg.ClickThrough = on;
            ApplyClickThrough();
            TrySaveSettings();
            status = on ? "鼠标穿透：开" : "鼠标穿透：关";
            UpdateClickThroughLabels();
        }

        /// <summary>
        /// Entry point for the one-click repair: banner pill, banner click or the
        /// context-menu item. The actual install runs on BridgePatcher's worker
        /// thread; if the game is running it waits for the user to close it.
        /// </summary>
        private void RequestBridgeRepair()
        {
            if (bridgePatcher.Working) return;
            bridgePatcher.RequestRepair();
            status = "已请求安装/修复 FrostBeat 补丁";
        }

        private void ApplyClickThrough()
        {
            int ex = GetWindowLong(Handle, GWL_EXSTYLE);
            ex = cfg.ClickThrough ? (ex | WS_EX_TRANSPARENT) : (ex & ~WS_EX_TRANSPARENT);
            SetWindowLong(Handle, GWL_EXSTYLE, ex);
        }

        // ------------------------------------------------------------ charts

        private bool LoadChart(string path)
        {
            string err;
            if (!chart.Load(path, out err))
            {
                status = err;
                return false;
            }
            cfg.ChartPath = path;
            RebuildCurrent();
            status = "谱面已载入：" + chart.Title + " (" + chart.Beats.Length + " 拍)";
            TrySaveSettings();
            return true;
        }

        private void RebuildCurrent()
        {
            if (liveMode)
            {
                ApplyPlannerToLive();
                live.Reset();
                lastLiveReadQpc = 0;
                return;
            }
            if (chart.Beats == null || chart.Beats.Length == 0) return;
            double bpm = chart.BaseBpm > 0 ? chart.BaseBpm : 0;
            notes = PlannerBridge.BuildNotes(chart.Beats, out lanes,
                new PlannerBridge.PlannerOptions
                {
                    Kind = (PlannerBridge.PlannerKind)cfg.Planner,
                    ResetMs = cfg.ResetMs,
                    RollWindowMs = cfg.RollWindow,
                    MergeMs = cfg.MergeMs,
                    OuterRoll = cfg.OuterRoll
                }, bpm, out planSummary);
            chartTitle = TitleText.Clean(chart.Title);
        }

        // ------------------------------------------------------------ main loop

        private void Tick(object sender, EventArgs e)
        {
            long tt0 = Environment.TickCount;
            try
            {
                long postedQpc = Interlocked.Exchange(ref tickPostedQpc, 0);
                if (postedQpc > 0)
                {
                    long delay = Clock.Now - postedQpc;
                    dispatchSumQpc += delay;
                    if (delay > dispatchWorstQpc) dispatchWorstQpc = delay;
                    dispatchSamples++;
                }
                if (Program.DebugLog) LogTick("tick: pid=" + gamePid + " live=" + live.Connected + " inLevel=" + live.InLevel + " total=" + live.Total + " notes=" + notes.Length);
                long nowMs = DateTime.UtcNow.Ticks / 10000;
                UpdateRefresh();

                if (cfg.Source != "disk")
                {
                    long sourceNow = Clock.Now;
                    if (lastLiveReadQpc == 0 || sourceNow - lastLiveReadQpc >= Clock.Frequency / 125)
                    {
                        long readStart = Clock.Now;
                        live.Tick();
                        long readElapsed = Clock.Now - readStart;
                        sourceReadSumQpc += readElapsed;
                        if (readElapsed > sourceReadWorstQpc) sourceReadWorstQpc = readElapsed;
                        sourceReadSamples++;
                        lastLiveReadQpc = sourceNow;
                    }
                    else
                    {
                        live.AdvanceClock();
                    }
                    if (live.ProcessId != gamePid)
                    {
                        gamePid = live.ProcessId;
                        if (gamePid > 0) { clock.Connect(gamePid); clock.Reset(); }
                    }
                    if (live.InLevel)
                    {
                        liveLostAt = 0;
                        liveMode = true;
                        notes = live.Notes;
                        lanes = live.Lanes;
                        chartTitle = TitleText.Clean(live.Title);
                        planSummary = live.PlanSummary;
                        RenderLive();
                    }
                    else
                    {
                        if (live.Connected)
                        {
                            liveLostAt = 0;
                            if (liveMode)
                            {
                                liveMode = false;
                                notes = new Note[0];
                                lanes = new int[0];
                            }
                            Render(double.NaN, false, false, "LaneReader —— 等待进入关卡",
                                live.Error && live.Reason.Length > 0
                                    ? live.Reason
                                    : "游戏内读取模块已连接 | 进入任意关卡后自动出谱 | " + live.Status);
                        }
                        else
                        {
                            // Give the shared memory a moment to come back (level transitions
                            // close the snapshot briefly) before starting the slow disk fallback.
                            if (liveLostAt == 0) liveLostAt = nowMs;
                            if (nowMs - liveLostAt < 3000)
                            {
                                // Keep the last chart frame on screen (frozen) while the shared
                                // memory comes back; only the status line changes.
                                string l1 = chartTitle.Length > 0 ? chartTitle : "LaneReader —— 等待进入关卡";
                                Render(double.NaN, liveMode, false, l1, "正在重新连接游戏内存…");
                            }
                            else
                            {
                                if (liveMode)
                                {
                                    liveMode = false;
                                    notes = new Note[0];
                                    lanes = new int[0];
                                }
                                FallbackTick();
                            }
                        }
                    }
                }
                else
                {
                    if (nowMs - lastFindMs > 1000)
                    {
                        lastFindMs = nowMs;
                        int pid = GameFinder.Find();
                        if (pid != gamePid)
                        {
                            gamePid = pid;
                            if (pid > 0) { clock.Connect(pid); clock.Reset(); }
                        }
                    }
                    DiskTick();
                }
            }
            finally
            {
                tickMs += Environment.TickCount - tt0;
                Interlocked.Exchange(ref tickPending, 0);
            }
        }

        private void RenderLive()
        {
            string line1 = chartTitle.Length > 0 ? chartTitle : "已进入关卡（等待歌曲开始）";
            string line2 = string.Format("游戏内存 | {0} | {1}", PlannerBridge.PlannerNames[cfg.Planner], live.Status);
            if (status.Length > 0) line2 += " | " + status;
            Render(live.Song, true, live.Playing || live.InLevel, line1, line2);
        }

        private void FallbackTick()
        {
            MaybeScanForChart();
            if (scanner.Dirty) ConsiderScannedCandidates();

            if (notes.Length == 0 && cfg.ChartPath.Length > 0 && chart.Beats.Length == 0)
            {
                if (!File.Exists(cfg.ChartPath)) cfg.ChartPath = "";
                else LoadChart(cfg.ChartPath);
            }

            double song = clock.Read();
            if (gamePid <= 0) song = double.NaN;
            if (!double.IsNaN(song))
            {
                if (!double.IsNaN(lastSong) && song < lastSong - 0.5)
                {
                    clock.Reset();
                    lastScanMs = 0;
                }
                lastSong = song;
            }

            if (notes.Length > 0 && !double.IsNaN(song))
            {
                string line1 = chartTitle.Length > 0 ? chartTitle : Path.GetFileName(cfg.ChartPath);
                string line2 = string.Format("磁盘谱面 | {0} | {1}", PlannerBridge.PlannerNames[cfg.Planner], clock.Status);
                if (status.Length > 0) line2 += " | " + status;
                Render(song, true, true, line1, line2);
            }
            else
            {
                string line2 = "时钟: " + (double.IsNaN(song) ? clock.Status : "已锁定") +
                               " | 谱面: " + (cfg.ChartPath.Length > 0 ? Path.GetFileName(cfg.ChartPath) : "自动搜索中");
                if (scanner.Running) line2 += "（内存扫描…）";
                Render(double.NaN, false, false, "LaneReader —— 等待进入关卡", line2);
            }
        }

        private void DiskTick()
        {
            if (notes.Length == 0 && cfg.ChartPath.Length > 0 && chart.Beats.Length == 0 && File.Exists(cfg.ChartPath))
                LoadChart(cfg.ChartPath);
            double song = gamePid > 0 ? clock.Read() : double.NaN;
            if (notes.Length > 0 && !double.IsNaN(song))
            {
                string line1 = chartTitle.Length > 0 ? chartTitle : Path.GetFileName(cfg.ChartPath);
                string line2 = string.Format("磁盘谱面 | {0} | {1}", PlannerBridge.PlannerNames[cfg.Planner], clock.Status);
                if (status.Length > 0) line2 += " | " + status;
                Render(song, true, true, line1, line2);
            }
            else
            {
                Render(double.NaN, false, false, "LaneReader",
                    "在右键菜单中选择 .adofai 谱面；开始游玩后自动同步");
            }
        }

        private void MaybeScanForChart()
        {
            long nowMs = DateTime.UtcNow.Ticks / 10000;
            if (gamePid <= 0 || scanner.Running) return;
            if (cfg.ChartPath.Length > 0 && lastScanMs != 0) return;
            if (nowMs - lastScanMs < 20000 && cfg.ChartPath.Length > 0) return;
            lastScanMs = nowMs;
            scanner.Begin(gamePid);
        }

        private void ConsiderScannedCandidates()
        {
            scanner.Dirty = false;
            IList<string> cands = scanner.Candidates;
            if (cands.Count == 0) return;
            string best = null;
            double bestScore = double.MinValue;
            DateTime now = DateTime.UtcNow;
            foreach (string c in cands)
            {
                if (c.Length > 520 || !File.Exists(c)) continue;
                double score = -Math.Min(3650.0, (now - File.GetLastWriteTimeUtc(c)).TotalDays);
                string lower = c.ToLowerInvariant();
                if (lower.Contains("workshop")) score += 1000;
                else if (lower.Contains("levels") || lower.Contains("downloads")) score += 500;
                if (lower.EndsWith("backup.adofai")) score -= 800;
                if (score > bestScore) { bestScore = score; best = c; }
            }
            if (best != null && !string.Equals(best, cfg.ChartPath, StringComparison.OrdinalIgnoreCase))
            {
                if (LoadChart(best)) status = "自动识别当前谱面: " + Path.GetFileName(best);
            }
        }

        // ------------------------------------------------------------ renderer (cached, low-alloc)

        private struct StageLayout
        {
            public float Top, JudgeY, KeyTop, KeyH, PxPerSec;
            public float[] ColX;
            public float ColW;
        }

        private void EnsureTextResources()
        {
            if (hdrFont != null && subFont != null) return;
            RebuildTextResources();
        }

        /// <summary>
        /// Header row geometry, derived from the real font heights so a large
        /// HdrFontSize/SubFontSize cannot overlap the next row or the playfield.
        /// </summary>
        private void GetHeaderMetrics(out float titleY, out float statusY, out float planY, out float bottom)
        {
            EnsureTextResources();
            int titleH = hdrFont != null ? hdrFont.Height : 18;
            int subH = subFont != null ? subFont.Height : 15;
            titleY = 4f;
            statusY = titleY + (cfg.ShowTitle ? titleH + 1f : 0f);
            planY = statusY + (cfg.ShowStatus ? subH + 1f : 0f);
            // Reserve the plan row whenever the plan line is enabled, not only when a
            // summary happens to be loaded: the playfield must not jump when a chart
            // is picked up mid-session.
            bottom = planY + (cfg.ShowPlan ? subH + 1f : 0f);
            if (bottom < 8f) bottom = 8f;
        }

        private StageLayout GetLayout(int w, int h)
        {
            var L = new StageLayout();
            float titleY, statusY, planY, headerBottom;
            GetHeaderMetrics(out titleY, out statusY, out planY, out headerBottom);
            // The stage card is drawn from Top-4, so leave a clear band under the
            // last header row instead of letting it touch the plan text.
            L.Top = (cfg.ShowLabels && (cfg.ShowTitle || cfg.ShowStatus || cfg.ShowPlan))
                ? headerBottom + 8f
                : 4f;
            bool skinned = cfg.UseSkin && skin.Valid;
            L.JudgeY = h - 88f;
            if (skinned && cfg.SkinSync)
            {
                L.JudgeY = (float)(h * (skin.HitPosition / 480.0));
                L.JudgeY = Math.Max(h * 0.55f, Math.Min(h * 0.92f, L.JudgeY));
            }
            // The bottom key strip is gone: the judge line is the last row of the overlay.
            L.KeyTop = L.JudgeY;
            L.KeyH = 0f;
            L.PxPerSec = (L.JudgeY - L.Top) / (float)EffectiveApproach();
            L.ColX = new float[4];
            if (skinned && !double.IsNaN(skin.ColumnWidth) && skin.ColumnWidth > 0 && !double.IsNaN(skin.ColumnStart))
            {
                float scale = w / 512f;
                float cw = (float)(skin.ColumnWidth * scale);
                if (cw < 26f) cw = 26f;
                float gap = (float)(((double.IsNaN(skin.ColumnSpacing) ? 0 : skin.ColumnSpacing) +
                                     (double.IsNaN(skin.ColumnLineWidth) ? 0 : skin.ColumnLineWidth)) * scale);
                float total = 4f * cw + 3f * gap;
                if (total > w - 12f) cw = Math.Max(20f, (w - 12f - 3f * gap) / 4f);
                float padX = (w - (4f * cw + 3f * gap)) / 2f;
                for (int i = 0; i < 4; i++) L.ColX[i] = padX + i * (cw + gap);
                L.ColW = cw;
            }
            else
            {
                float padX = Math.Max(10f, w * 0.04f);
                float laneW = (w - padX * 2f) / 4f;
                for (int i = 0; i < 4; i++) L.ColX[i] = padX + i * laneW;
                L.ColW = laneW - 2f;
            }
            return L;
        }

        private void Render(double song, bool showFrame, bool showNotes, string line1, string line2)
        {
            long t0 = Environment.TickCount;
            int w = Width, h = Height;
            if (w < 20 || h < 20) return;
            long qpc = Clock.Now;
            // The status line fades in over 150ms whenever the message changes.
            float statusAlpha = 1f;
            if (!string.Equals(status, lastStatus, StringComparison.Ordinal))
            {
                lastStatus = status;
                statusChangeQpc = qpc;
            }
            if (statusChangeQpc > 0 && qpc - statusChangeQpc < Clock.Frequency * FadeMs / 1000)
            {
                double p = (qpc - statusChangeQpc) * 1000.0 / Clock.Frequency / FadeMs;
                statusAlpha = Easing.EaseOutCubic((float)p);
                if (statusAlpha <= 0.01f) statusAlpha = 0.01f;
            }
            bool fadingIn = fadeUntilQpc > 0;
            bool bannerAnim = bridgePatcher.BannerVisible &&
                qpc - bannerChangeQpc < Clock.Frequency * FadeMs / 1000;
            bool fading = fadingIn || statusAlpha < 1f || bannerAnim;
            fastPump = Visible && (fading ||
                (showFrame && showNotes && !double.IsNaN(song)));
            EnsureSurfaces(w, h);
            bool justRebuilt = staticDirty;
            if (staticDirty) RebuildStaticLayer(w, h);

            // Frame cap: never present faster than the user's chosen target FPS.
            if (!justRebuilt && qpc - lastPresentQpc < framePeriodQpc) return;
            UpdateFpsText(qpc);
            RecordMotion(qpc, song, showNotes);

            string header = line1 + "\n" + line2 + (planSummary.Length > 0 ? "\n" + planSummary : "");
            if (bridgePatcher.BannerVisible) header += "\n<bridge>" + bridgePatcher.BannerText;
            bool moving = showFrame && showNotes && !double.IsNaN(song) &&
                          (!presented || Math.Abs(song - lastRenderedSong) > 1e-6);
            bool flashActive = false;
            long now = Environment.TickCount;
            for (int i = 0; i < 4; i++) if (now < keyFlashUntil[i]) { flashActive = true; break; }
            if (!Visible) return;
            if (!justRebuilt && !moving && !flashActive && !fading && header == lastHeader && presented) return;

            if (!BitBlt(hMemDC, 0, 0, w, h, hStaticDC, 0, 0, SRCCOPY))
            {
                frameG.CompositingMode = CompositingMode.SourceCopy;
                frameG.Clear(Color.Transparent);
                frameG.DrawImageUnscaled(staticBmp, 0, 0);
            }
            frameG.CompositingMode = CompositingMode.SourceOver;
            // Reserve the FPS slot first: the header cache key depends on it, so the
            // title rectangle is laid out against the real slot width from the start.
            EnsureFpsSlot();
            if (cfg.ShowLabels) DrawHeader(line1, line2, statusAlpha);
            DrawPerformanceMonitor();
            if (showFrame && showNotes && !double.IsNaN(song)) DrawNotesFast(song);
            DrawBridgeBanner(w, h);
            long t1 = Environment.TickCount;

            lastHeader = header;
            lastRenderedSong = song;
            presented = true;
            int alphaPct = cfg.Opacity;
            if (fadeUntilQpc > 0 && fadeStartQpc > 0)
            {
                long nowQpc = Clock.Now;
                if (nowQpc >= fadeUntilQpc)
                {
                    fadeUntilQpc = 0;
                }
                else
                {
                    double p = (double)(nowQpc - fadeStartQpc) / (double)(fadeUntilQpc - fadeStartQpc);
                    if (p < 0.0) p = 0.0;
                    if (p > 1.0) p = 1.0;
                    alphaPct = Math.Max(1, (int)Math.Round(cfg.Opacity * Easing.EaseOutCubic((float)p)));
                }
            }
            Present(w, h, alphaPct);
            long t2 = Environment.TickCount;
            drawMs += t1 - t0;
            presentMs += t2 - t1;
            // Record when the presentation request is queued, not after it returns:
            // this measures the render cadence without charging GDI's Present stall twice.
            lastPresentQpc = qpc;
            RecordFrame(qpc);
            renderCount++;

            if (Program.PerfLogging)
            {
                perfSumMs += Environment.TickCount - t0;
                perfFrames++;
                if (Environment.TickCount - perfLastLog > 2000)
                {
                    LogTick(string.Format("render avg {0:F1}ms fps~{1}", perfSumMs / Math.Max(1, perfFrames), perfFrames / 2.0));
                    PerfLog(string.Format("draw {0:F2}ms present {1:F2}ms; renders {2}; staticRebuilds {3}; tickTotal {4}ms; {5}; {6}; {7}",
                        drawMs / Math.Max(1, renderCount), presentMs / Math.Max(1, renderCount),
                        renderCount, staticRebuilds, (int)tickMs, FrameStats(),
                        DispatchStats(), SourceReadStats()));
                    PerfLog(MotionStats());
                    dispatchSumQpc = dispatchWorstQpc = 0;
                    dispatchSamples = 0;
                    sourceReadSumQpc = sourceReadWorstQpc = 0;
                    sourceReadSamples = 0;
                    motionResidualSumMs = motionWorstLeadMs = motionWorstLagMs = 0;
                    motionSamples = 0;
                    drawMs = presentMs = 0;
                    tickMs = 0;
                    renderCount = 0;
                    perfSumMs = 0; perfFrames = 0; perfLastLog = Environment.TickCount;
                }
            }
        }

        private static long lastDumpMs;

        private void EnsureSurfaces(int w, int h)
        {
            if (frameBmp != null && frameBmp.Width == w && frameBmp.Height == h &&
                staticBmp != null && staticBmp.Width == w && staticBmp.Height == h &&
                keysTopBmp != null && keysTopBmp.Width == w && keysTopBmp.Height == h &&
                hdrFont != null && hDib != IntPtr.Zero) return;

            ReleaseFrameSurface();
            ReleaseStaticSurface();

            if (hScreenDC == IntPtr.Zero) hScreenDC = GetDC(IntPtr.Zero);
            if (hMemDC == IntPtr.Zero && hScreenDC != IntPtr.Zero) hMemDC = CreateCompatibleDC(hScreenDC);
            if (hStaticDC == IntPtr.Zero && hScreenDC != IntPtr.Zero) hStaticDC = CreateCompatibleDC(hScreenDC);
            if (hScreenDC == IntPtr.Zero || hMemDC == IntPtr.Zero || hStaticDC == IntPtr.Zero) return;

            BITMAPINFO bmi = new BITMAPINFO();
            bmi.Header.Size = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.Header.Width = w;
            bmi.Header.Height = -h;
            bmi.Header.Planes = 1;
            bmi.Header.BitCount = 32;
            IntPtr bits;
            hDib = CreateDIBSection(hScreenDC, ref bmi, 0, out bits, IntPtr.Zero, 0);
            if (hDib == IntPtr.Zero) return;
            hOldDib = SelectObject(hMemDC, hDib);

            IntPtr staticBits;
            hStaticDib = CreateDIBSection(hScreenDC, ref bmi, 0, out staticBits, IntPtr.Zero, 0);
            if (hStaticDib == IntPtr.Zero) return;
            hOldStaticDib = SelectObject(hStaticDC, hStaticDib);

            frameBmp = new Bitmap(w, h, w * 4,
                System.Drawing.Imaging.PixelFormat.Format32bppPArgb, bits);
            frameG = Graphics.FromImage(frameBmp);
            frameG.CompositingMode = CompositingMode.SourceOver;
            frameG.SmoothingMode = SmoothingMode.None;
            frameG.InterpolationMode = InterpolationMode.NearestNeighbor;
            frameG.PixelOffsetMode = PixelOffsetMode.None;
            frameG.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            // The receptor plane is static and opaque: its bottom edge is the exact
            // judge-line mask. Notes can continue moving below it without leaking.
            frameG.SetClip(new Rectangle(0, 0, w, h), CombineMode.Replace);
            staticBmp = new Bitmap(w, h, w * 4,
                System.Drawing.Imaging.PixelFormat.Format32bppPArgb, staticBits);
            if (keysTopBmp != null) { keysTopBmp.Dispose(); keysTopBmp = null; }
            keysTopBmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            keysPlaneReady = false;
            RebuildTextResources();
            staticDirty = true;
        }

        private void ReleaseFrameSurface()
        {
            if (frameG != null) { frameG.Dispose(); frameG = null; }
            if (frameBmp != null) { frameBmp.Dispose(); frameBmp = null; }
            if (hMemDC != IntPtr.Zero && hDib != IntPtr.Zero && hOldDib != IntPtr.Zero)
                SelectObject(hMemDC, hOldDib);
            hOldDib = IntPtr.Zero;
            if (hDib != IntPtr.Zero) { DeleteObject(hDib); hDib = IntPtr.Zero; }
        }

        private void ReleaseStaticSurface()
        {
            if (keysTopBmp != null) { keysTopBmp.Dispose(); keysTopBmp = null; }
            keysPlaneReady = false;
            if (staticBmp != null) { staticBmp.Dispose(); staticBmp = null; }
            if (hStaticDC != IntPtr.Zero && hStaticDib != IntPtr.Zero && hOldStaticDib != IntPtr.Zero)
                SelectObject(hStaticDC, hOldStaticDib);
            hOldStaticDib = IntPtr.Zero;
            if (hStaticDib != IntPtr.Zero) { DeleteObject(hStaticDib); hStaticDib = IntPtr.Zero; }
        }

        private void RebuildTextResources()
        {
            if (headerBmp != null) { headerBmp.Dispose(); headerBmp = null; }
            headerVisualKey = "";
            if (fpsBmp != null) { fpsBmp.Dispose(); fpsBmp = null; }
            fpsBmpKey = "";
            fpsSlot = Rectangle.Empty;
            if (hdrFont != null) hdrFont.Dispose();
            if (subFont != null) subFont.Dispose();
            if (keyFont != null) keyFont.Dispose();
            if (hdrBrush != null) hdrBrush.Dispose();
            if (statusBrush != null) statusBrush.Dispose();
            if (planBrush != null) planBrush.Dispose();
            if (keyLabelBrush != null) keyLabelBrush.Dispose();
            if (fpsBgBrush != null) fpsBgBrush.Dispose();
            if (fpsPrimaryBrush != null) fpsPrimaryBrush.Dispose();
            if (fpsTailBrush != null) fpsTailBrush.Dispose();
            if (fpsSepPen != null) fpsSepPen.Dispose();
            hdrFont = new Font("Segoe UI", cfg.HdrFontSize, FontStyle.Bold);
            subFont = new Font("Segoe UI", cfg.SubFontSize);
            keyFont = new Font("Segoe UI", cfg.KeyLabelSize, FontStyle.Bold);
            hdrBrush = new SolidBrush(OverlaySettings.ParseHexColor(cfg.HdrColor, Color.FromArgb(240, 240, 245)));
            statusBrush = new SolidBrush(OverlaySettings.ParseHexColor(cfg.StatusColor, Color.FromArgb(208, 208, 220)));
            planBrush = new SolidBrush(OverlaySettings.ParseHexColor(cfg.PlanColor, Color.FromArgb(168, 168, 184)));
            keyLabelBrush = new SolidBrush(OverlaySettings.ParseHexColor(cfg.KeyLabelColor, Color.FromArgb(245, 245, 250)));
            fpsBgBrush = new SolidBrush(Color.FromArgb(255, 28, 28, 30));
            // The bright tier is near-white so the number pops off the dark capsule; the tail
            // metrics sit at roughly half luminance so the eye can skip them at a glance.
            fpsPrimaryBrush = new SolidBrush(Color.FromArgb(255, 255, 255, 255));
            fpsTailBrush = new SolidBrush(Color.FromArgb(255, 160, 160, 160));
            fpsSepPen = new Pen(Color.FromArgb(90, 160, 160, 160), 1f);
            fpsPrimaryWidth = 0;
        }

        private void RebuildStaticLayer(int w, int h)
        {
            staticRebuilds++;
            RebuildTextResources();
            var L = GetLayout(w, h);
            cachedLayout = L;
            bool skinned = cfg.UseSkin && skin.Valid;
            Color[] laneCols = new Color[4];
            for (int i = 0; i < 4; i++) laneCols[i] = LaneColor(i);
            RebuildImageCache(L, laneCols, skinned);

            using (Graphics g = Graphics.FromImage(staticBmp))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.SmoothingMode = SmoothingMode.None;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;

                float cardL = L.ColX[0] - 8f;
                float cardR = L.ColX[3] + L.ColW + 8f;

                using (Brush b = new SolidBrush(Color.FromArgb(cfg.StageBgA,
                    OverlaySettings.ParseHexColor(cfg.StageBg, Color.FromArgb(7, 7, 11)))))
                    FillRoundRect(g, cardL, L.Top - 4f, cardR - cardL, L.KeyTop - L.Top + 4f, 8f, b);

                if (cfg.ShowStage)
                {
                    if (cStageLeft != null)
                        g.DrawImage(cStageLeft, (int)(cardL - cStageLeft.Width - 1f), (int)(L.Top - 4f));
                    else
                        using (Pen p = new Pen(Color.FromArgb(160, laneCols[0]), 2f))
                            g.DrawLine(p, cardL + 1f, L.Top, cardL + 1f, L.KeyTop);
                    if (cStageRight != null)
                        g.DrawImage(cStageRight, (int)(cardR + 1f), (int)(L.Top - 4f));
                    else
                        using (Pen p = new Pen(Color.FromArgb(160, laneCols[3]), 2f))
                            g.DrawLine(p, cardR - 1f, L.Top, cardR - 1f, L.KeyTop);
                    if (cStageBottom != null)
                        g.DrawImage(cStageBottom, (int)cardL, (int)(L.KeyTop - 2f));
                }

                for (int i = 0; i < 4; i++)
                {
                    using (Brush b = new SolidBrush(Color.FromArgb(cfg.ColTintA, laneCols[i])))
                        g.FillRectangle(b, L.ColX[i] - 1f, L.Top, L.ColW + 2f, L.KeyTop - L.Top);
                }
                if (cfg.ShowBarLines)
                {
                    using (Pen p = new Pen(Color.FromArgb(cfg.BarLineA,
                        OverlaySettings.ParseHexColor(cfg.BarLineColor, Color.White))))
                        for (int i = 1; i < 4; i++)
                        {
                            float x = (L.ColX[i - 1] + L.ColW + L.ColX[i]) / 2f;
                            g.DrawLine(p, x, L.Top, x, L.KeyTop);
                        }
                }

                using (Pen p = new Pen(Color.FromArgb(cfg.JudgeLineA,
                    OverlaySettings.ParseHexColor(cfg.JudgeLineColor, Color.White)), 2f))
                    g.DrawLine(p, cardL, L.JudgeY, cardR, L.JudgeY);
                for (int i = 0; i < 4; i++)
                {
                    if (cfg.ShowStage && cStageLight != null)
                        g.DrawImage(cStageLight, (int)(L.ColX[i] + L.ColW / 2f - cStageLight.Width / 2f),
                            (int)(L.JudgeY - cStageLight.Height + 2f));
                    else
                        using (Brush b = new SolidBrush(Color.FromArgb(Math.Min(255, cfg.JudgeLineA + 52),
                            OverlaySettings.ParseHexColor(cfg.JudgeLineColor, Color.White))))
                            g.FillRectangle(b, L.ColX[i], L.JudgeY - 1.5f, L.ColW, 3f);
                }

                g.Flush(FlushIntention.Sync);
            }
            staticDirty = false;
        }

        /// <summary>
        /// The receptor plane, painted into its own layer. It is blitted after the note
        /// layer, so a note that passed the judge line keeps falling and slides UNDER the
        /// key caps instead of vanishing at the line.
        /// </summary>
        private void DrawKeyPlane(StageLayout L, Color[] laneCols)
        {
            if (keysTopBmp == null) return;
            using (Graphics g = Graphics.FromImage(keysTopBmp))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.SmoothingMode = SmoothingMode.None;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;

                int top = Math.Max(0, (int)Math.Floor(L.KeyTop));
                // Opaque backing below the judge line: whatever falls past the line is
                // hidden by this plane, never by dropping the note early.
                using (Brush b = new SolidBrush(Color.FromArgb(255,
                    OverlaySettings.ParseHexColor(cfg.StageBg, Color.FromArgb(7, 7, 11)))))
                    g.FillRectangle(b, 0, top, keysTopBmp.Width, keysTopBmp.Height - top);

                if (cfg.ShowKeys)
                {
                        for (int i = 0; i < 4; i++)
                        {
                            Bitmap key = (cKeys[i] != null && cfg.NoteImages) ? cKeys[i] : null;
                            if (key != null)
                                g.DrawImage(key, (int)(L.ColX[i] + L.ColW / 2f - key.Width / 2f),
                                    (int)(L.KeyTop + (L.KeyH - key.Height) / 2f));
                            else
                            {
                                using (Brush b = new SolidBrush(Color.FromArgb(95, 28, 28, 38)))
                                    FillRoundRect(g, L.ColX[i] - 1f, L.KeyTop, L.ColW + 2f, L.KeyH, 6f, b);
                                using (Pen p = new Pen(Color.FromArgb(140, laneCols[i])))
                                    DrawRoundRect(g, L.ColX[i] - 1f, L.KeyTop, L.ColW + 2f, L.KeyH, 6f, p);
                            }
                            if (cfg.ShowKeyLabels)
                            {
                                string label = OverlaySettings.NormalizeLaneLabels(cfg.LaneLabels).Substring(i, 1);
                                SizeF ts = g.MeasureString(label, keyFont);
                                g.DrawString(label, keyFont, keyLabelBrush,
                                    L.ColX[i] + L.ColW / 2f - ts.Width / 2f,
                                    L.KeyTop + L.KeyH / 2f - ts.Height / 2f);
                            }
                        }
                }
                g.Flush(FlushIntention.Sync);
            }
            keysPlaneReady = true;
        }

        private StageLayout GetCachedLayout(int w, int h)
        {
            if (cachedLayout.ColX == null || cachedLayout.ColW <= 0)
                cachedLayout = GetLayout(w, h);
            return cachedLayout;
        }

        private static Bitmap ScaleTo(Bitmap src, int w, int h)
        {
            if (src == null || w < 2 || h < 2) return null;
            var b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.None;
                g.DrawImage(src, 0, 0, w, h);
            }
            return b;
        }

        private static string DefaultNoteResource(int lane)
        {
            return lane < 2 ? DefaultNoteBlueResource : DefaultNoteWhiteResource;
        }

        private static string DefaultNoteHoldResource(int lane)
        {
            return lane < 2 ? DefaultNoteBlueHoldResource : DefaultNoteWhiteHoldResource;
        }

        private static Bitmap LoadEmbeddedBitmap(string resourceName)
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (stream == null) return null;
                    using (Image image = Image.FromStream(stream))
                        return new Bitmap(image);
                }
            }
            catch
            {
                return null;
            }
        }

        private void RebuildImageCache(StageLayout L, Color[] laneCols, bool skinned)
        {
            for (int i = 0; i < 4; i++)
            {
                if (cNotes[i] != null) cNotes[i].Dispose();
                if (cNotesH[i] != null) cNotesH[i].Dispose();
                if (cNotesL[i] != null) cNotesL[i].Dispose();
                if (cKeys[i] != null) cKeys[i].Dispose();
                if (cKeysD[i] != null) cKeysD[i].Dispose();
                if (cFill[i] != null) cFill[i].Dispose();
                if (cFillDim[i] != null) cFillDim[i].Dispose();
                if (cBorder[i] != null) cBorder[i].Dispose();
                cNotes[i] = cNotesH[i] = cNotesL[i] = cKeys[i] = cKeysD[i] = null;
                cFill[i] = null;
                cFillDim[i] = null;
                cBorder[i] = null;
            }
            foreach (Bitmap b in new[] { cStageLeft, cStageRight, cStageBottom, cStageLight })
                if (b != null) b.Dispose();
            cStageLeft = cStageRight = cStageBottom = cStageLight = null;

            float scale = (float)cfg.NoteScale;
            for (int i = 0; i < 4; i++)
            {
                bool explicitHeight = cfg.NoteHeight > 0;
                int noteW = (int)(L.ColW * 1.02f * scale);
                if (noteW < 12) noteW = 12;
                if (skinned && cfg.NoteImages)
                {
                    if (skin.Notes[i] != null)
                    {
                        int noteH = explicitHeight
                            ? cfg.NoteHeight
                            : (int)(noteW * skin.Notes[i].Height / (float)skin.Notes[i].Width);
                        if (!explicitHeight && noteH > 30)
                        {
                            noteH = 30;
                            noteW = (int)(noteH * skin.Notes[i].Width / (float)skin.Notes[i].Height);
                        }
                        cNotes[i] = ScaleTo(skin.Notes[i], noteW, Math.Max(6, noteH));
                    }
                    Bitmap hsrc = skin.NotesH[i] ?? skin.Notes[i];
                    if (hsrc != null)
                    {
                        int hh = explicitHeight
                            ? cfg.NoteHeight
                            : Math.Max(6, (int)(noteW * hsrc.Height / (float)hsrc.Width));
                        int hw = noteW;
                        if (!explicitHeight && hh > 34)
                        {
                            hh = 34;
                            hw = Math.Max(10, (int)(hh * hsrc.Width / (float)hsrc.Height));
                        }
                        cNotesH[i] = ScaleTo(hsrc, hw, hh);
                    }
                    if (skin.NotesL[i] != null)
                    {
                        cNotesL[i] = ScaleHoldTileTo(skin.NotesL[i], noteW, 128);
                    }
                }
                if (cNotes[i] == null && cfg.NoteImages)
                {
                    using (Bitmap noteSource = LoadEmbeddedBitmap(DefaultNoteResource(i)))
                    {
                        if (noteSource != null)
                        {
                            int noteH = explicitHeight
                                ? cfg.NoteHeight
                                : Math.Max(6, (int)Math.Round(noteW * noteSource.Height / (double)noteSource.Width));
                            cNotes[i] = ScaleTo(noteSource, noteW, noteH);
                            cNotesH[i] = ScaleTo(noteSource, noteW, noteH);
                        }
                    }
                    using (Bitmap holdSource = LoadEmbeddedBitmap(DefaultNoteHoldResource(i)))
                    {
                        if (holdSource != null)
                        {
                            cNotesL[i] = ScaleHoldTileTo(holdSource, noteW, 128);
                        }
                    }
                }
                if (cNotes[i] == null)
                {
                    int nw = (int)(L.ColW * 0.98f * scale);
                    if (nw > (int)(L.ColW * 1.12f)) nw = (int)(L.ColW * 1.12f);
                    int nh = explicitHeight
                        ? cfg.NoteHeight
                        : Math.Max(9, Math.Min(20, (int)(nw * 0.30f) + 2));
                    cNotes[i] = MakeBlock(nw, nh, laneCols[i]);
                    cNotesH[i] = MakeBlock(nw, explicitHeight ? nh : nh + 2, laneCols[i]);
                }

                int keyW = (int)(L.ColW * 1.05f);
                int keyH = (int)Math.Max(10f, L.KeyH - 8f);
                if (keyH < 10) keyH = 10;
                if (skinned && cfg.NoteImages && skin.Keys[i] != null)
                {
                    int kw = keyW, kh = keyH;
                    int iw = skin.Keys[i].Width, ih = skin.Keys[i].Height;
                    kh = (int)(kw * ih / (float)iw);
                    if (kh > keyH) { kh = keyH; kw = Math.Max(8, (int)(kh * iw / (float)ih)); }
                    cKeys[i] = ScaleTo(skin.Keys[i], kw, kh);
                }
                if (skinned && cfg.NoteImages && skin.KeysD[i] != null && cKeys[i] != null)
                    cKeysD[i] = ScaleTo(skin.KeysD[i], cKeys[i].Width, cKeys[i].Height);
                if (cKeys[i] == null)
                    cKeys[i] = MakeKey(keyW, keyH, laneCols[i]);

                cFill[i] = new SolidBrush(Color.FromArgb(236, laneCols[i]));
                cFillDim[i] = new SolidBrush(Color.FromArgb(150, laneCols[i]));
                cBorder[i] = new Pen(Color.FromArgb(235, 255, 255, 255), 1f);
            }

            if (skinned)
            {
                int stageH = (int)(L.KeyTop - L.Top + 4f);
                if (skin.StageLeft != null) cStageLeft = ScaleTo(skin.StageLeft, Math.Min(34, (int)(stageH * skin.StageLeft.Width / (float)skin.StageLeft.Height)), stageH);
                if (skin.StageRight != null) cStageRight = ScaleTo(skin.StageRight, Math.Min(34, (int)(stageH * skin.StageRight.Width / (float)skin.StageRight.Height)), stageH);
                if (skin.StageBottom != null)
                {
                    int bw = (int)(L.ColX[3] + L.ColW + 8f - (L.ColX[0] - 8f));
                    cStageBottom = ScaleTo(skin.StageBottom, bw, Math.Min((int)(L.KeyH + 10f), (int)(bw * skin.StageBottom.Height / (float)skin.StageBottom.Width)));
                }
                if (skin.StageLight != null)
                {
                    int lw = (int)(L.ColW * 1.25f);
                    int lh = Math.Max(4, (int)(lw * skin.StageLight.Height / (float)skin.StageLight.Width));
                    // A square/tall light texture must not blow up into a big white slab:
                    // cap the height and shrink the width accordingly.
                    if (lh > L.ColW * 0.45f)
                    {
                        lh = (int)(L.ColW * 0.45f);
                        lw = Math.Max(8, (int)(lh * skin.StageLight.Width / (float)skin.StageLight.Height));
                    }
                    cStageLight = ScaleTo(skin.StageLight, lw, lh);
                }
            }
        }

        private static Bitmap MakeBlock(int w, int h, Color c)
        {
            var b = new Bitmap(Math.Max(4, w), Math.Max(4, h), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float radius = 10f;
                using (Brush fb = new SolidBrush(Color.FromArgb(238, c)))
                    FillRoundRect(g, 0.5f, 0.5f, b.Width - 1f, b.Height - 1f, radius, fb);
                using (Pen p = new Pen(Color.FromArgb(235, 255, 255, 255), 1f))
                    DrawRoundRect(g, 0.5f, 0.5f, b.Width - 1f, b.Height - 1f, radius, p);
            }
            return b;
        }

        private static Bitmap ScaleHoldTileTo(Bitmap src, int width, int maxHeight)
        {
            if (src == null || width < 2) return null;
            int sourceY = 0;
            int sourceHeight = src.Height;
            // Some skins ship a 138x40000 strip. Scaling the whole strip produced an
            // ~23,000px bitmap per lane and stalled every frame. A central slice preserves
            // the body texture while keeping the drawable tile small and repeatable.
            if (sourceHeight > 256)
            {
                sourceHeight = Math.Min(64, sourceHeight);
                sourceY = (src.Height - sourceHeight) / 2;
            }
            int height = Math.Max(8, (int)(width * sourceHeight / (float)src.Width));
            height = Math.Min(maxHeight, height);
            var b = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.None;
                g.DrawImage(src, new Rectangle(0, 0, width, height),
                    new Rectangle(0, sourceY, src.Width, sourceHeight), GraphicsUnit.Pixel);
            }
            return b;
        }

        private static Bitmap MakeKey(int w, int h, Color c)
        {
            var b = new Bitmap(Math.Max(8, w), Math.Max(8, h), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.None;
                using (Brush fb = new SolidBrush(Color.FromArgb(95, 28, 28, 38)))
                    FillRoundRect(g, 0, 0, b.Width, b.Height, 6f, fb);
                using (Pen p = new Pen(Color.FromArgb(150, c)))
                    DrawRoundRect(g, 0, 0, b.Width, b.Height, 6f, p);
            }
            return b;
        }

        private static string HeaderDisplayText(string raw, bool title)
        {
            string cleaned = TitleText.Clean(raw ?? "");
            if (cleaned.Length == 0) return title ? "等待谱面信息" : "";

            string[] parts = cleaned.Split('|');
            bool hasVisiblePart = false;
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                if (part.Length == 0) continue;
                int space = part.IndexOfAny(new[] { ' ', '\t' });
                string firstToken = space >= 0 ? part.Substring(0, space) : part;
                // Shared-memory diagnostics may expose identifiers such as scnGame or
                // scnLevelSelect. They are display noise, not useful chart information.
                if (firstToken.StartsWith("scn", StringComparison.OrdinalIgnoreCase))
                {
                    if (space >= 0)
                    {
                        part = part.Substring(space).TrimStart();
                        if (part.Length == 0) continue;
                    }
                    else
                    {
                        parts[i] = "";
                        continue;
                    }
                }
                parts[i] = part;
                hasVisiblePart = true;
            }
            if (!hasVisiblePart) return title ? "当前关卡" : "";
            return string.Join(" | ", Array.FindAll(parts, part => part.Length > 0));
        }

        private static float HeaderTextWidth(Graphics g, string text, Font font, float maxWidth)
        {
            // Match DrawString's GenericTypographic layout when sizing the backing strip.
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.FormatFlags = StringFormatFlags.NoWrap;
                SizeF measured = g.MeasureString(text, font, new SizeF(maxWidth, font.Height + 4), format);
                return Math.Min(maxWidth, measured.Width);
            }
        }

        private static void DrawHeaderBacking(Graphics g, string text, Font font,
            RectangleF textBounds, Brush brush)
        {
            float textWidth = HeaderTextWidth(g, text, font, textBounds.Width);
            float stripWidth = Math.Min(textBounds.Width, textWidth + 12f);
            FillRoundRect(g, textBounds.X - 6f, textBounds.Y - 1f,
                stripWidth, textBounds.Height, 4f, brush);
        }

        private void DrawHeader(string line1, string line2, float statusAlpha)
        {
            if (!cfg.ShowLabels) return;
            int w = frameBmp.Width;
            int reserved = cfg.ShowFps ? fpsSlot.Width + 6 : 6;
            int available = Math.Max(0, Math.Min(w - 20, w - reserved - 10));
            string titleText = cfg.ShowTitle ? HeaderDisplayText(line1, true) : "";
            string statusText = cfg.ShowStatus ? HeaderDisplayText(line2, false) : "";
            string planText = cfg.ShowPlan && planSummary.Length > 0
                ? HeaderDisplayText(planSummary, false) : "";
            int statusAlphaByte = (int)Math.Round(Math.Max(0f, Math.Min(1f, statusAlpha)) * 255f);
            float titleY, statusY, planY, headerBottom;
            GetHeaderMetrics(out titleY, out statusY, out planY, out headerBottom);
            // Extreme user font sizes must not allocate a header bitmap taller than
            // the window itself. The layout contract still reserves the configured
            // rows; on a tiny window GDI clips the lower rows without covering notes.
            int bitmapHeight = Math.Min(frameBmp.Height, (int)Math.Ceiling(headerBottom) + 4);
            string key = string.Join("\u001f", new string[] {
                titleText, statusText, planText, w.ToString(), available.ToString(),
                bitmapHeight.ToString(), titleY.ToString("R"), statusY.ToString("R"),
                planY.ToString("R"), hdrFont.Height.ToString(), subFont.Height.ToString(),
                hdrBrush.Color.ToArgb().ToString(), statusBrush.Color.ToArgb().ToString(),
                planBrush.Color.ToArgb().ToString(), statusAlphaByte.ToString()
            });
            if (headerBmp == null || headerVisualKey != key)
            {
                if (headerBmp != null) headerBmp.Dispose();
                headerBmp = new Bitmap(w, bitmapHeight, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                headerVisualKey = key;
                using (Graphics g = Graphics.FromImage(headerBmp))
                {
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    RectangleF titleBounds = new RectangleF(10, titleY, available, hdrFont.Height + 2);
                    RectangleF statusBounds = new RectangleF(10, statusY, available, subFont.Height + 2);
                    RectangleF planBounds = new RectangleF(10, planY, available, subFont.Height + 2);
                    using (StringFormat ellipsis = new StringFormat(StringFormat.GenericTypographic)
                    {
                        Trimming = StringTrimming.EllipsisCharacter,
                        FormatFlags = StringFormatFlags.NoWrap
                    })
                    using (Brush titleBacking = new SolidBrush(Color.FromArgb(205, 28, 28, 30)))
                    using (Brush statusBacking = new SolidBrush(Color.FromArgb(
                        (int)(205 * statusAlpha), 28, 28, 30)))
                    using (Brush planBacking = new SolidBrush(Color.FromArgb(205, 28, 28, 30)))
                    using (Brush statusTextBrush = new SolidBrush(Color.FromArgb(
                        statusAlphaByte, statusBrush.Color.R, statusBrush.Color.G, statusBrush.Color.B)))
                    {
                        if (titleText.Length > 0)
                        {
                            DrawHeaderBacking(g, titleText, hdrFont, titleBounds, titleBacking);
                            g.DrawString(titleText, hdrFont, hdrBrush, titleBounds, ellipsis);
                        }
                        if (statusText.Length > 0)
                        {
                            DrawHeaderBacking(g, statusText, subFont, statusBounds, statusBacking);
                            g.DrawString(statusText, subFont, statusTextBrush, statusBounds, ellipsis);
                        }
                        if (planText.Length > 0)
                        {
                            DrawHeaderBacking(g, planText, subFont, planBounds, planBacking);
                            g.DrawString(planText, subFont, planBrush, planBounds, ellipsis);
                        }
                    }
                }
            }
            frameG.DrawImageUnscaled(headerBmp, 0, 0);
        }

        /// <summary>
        /// In-panel status banner for the FrostBeat bridge. It appears only when
        /// there is something to tell (not installed, broken, installing, result),
        /// drawn over the top of the playfield so existing UI keeps its layout.
        /// </summary>
        private void DrawBridgeBanner(int w, int h)
        {
            bridgeBannerRect = Rectangle.Empty;
            if (bridgePatcher.BannerVisible != bannerLastVisible)
            {
                bannerLastVisible = bridgePatcher.BannerVisible;
                bannerChangeQpc = Clock.Now;
            }
            if (!bridgePatcher.BannerVisible || frameG == null) return;
            bannerAlpha = 1f;
            long sinceVisible = Clock.Now - bannerChangeQpc;
            if (sinceVisible < Clock.Frequency * FadeMs / 1000)
            {
                bannerAlpha = Easing.EaseOutCubic((float)(sinceVisible * 1000.0 / Clock.Frequency / FadeMs));
                if (bannerAlpha <= 0.01f) bannerAlpha = 0.01f;
            }
            int backA = (int)Math.Round(235 * bannerAlpha);
            int pillA = (int)Math.Round(250 * bannerAlpha);
            int textA = (int)Math.Round(255 * bannerAlpha);
            EnsureTextResources();
            float titleY, statusY, planY, headerBottom;
            GetHeaderMetrics(out titleY, out statusY, out planY, out headerBottom);

            int bh = 34;
            int by = (int)headerBottom + 4;
            if (by + bh > h - 4) by = Math.Max(4, h - bh - 4);
            Rectangle rect = new Rectangle(8, by, Math.Max(20, w - 16), bh);

            string text = bridgePatcher.BannerText;
            int pillReserve = 0;
            Rectangle pillRect = Rectangle.Empty;
            const string PillText = "一键修复";
            if (bridgePatcher.ActionAvailable)
            {
                SizeF ps = frameG.MeasureString(PillText, subFont);
                int pillW = (int)ps.Width + 22;
                pillRect = new Rectangle(rect.Right - pillW - 8, rect.Y + 5, pillW, rect.Height - 10);
                pillReserve = pillW + 12;
            }
            RectangleF textRect = new RectangleF(
                rect.X + 10, rect.Y, rect.Width - 18 - pillReserve, rect.Height);

            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush back = new SolidBrush(Color.FromArgb(backA, 28, 28, 30)))
                {
                    FillRoundRect(frameG, rect.X, rect.Y, rect.Width, rect.Height, 6f, back);
                }
                using (SolidBrush bannerTextBrush = new SolidBrush(Color.FromArgb(textA, 255, 255, 255)))
                    frameG.DrawString(text, subFont, bannerTextBrush, textRect, sf);
                if (pillRect.Width > 0)
                {
                    using (SolidBrush pill = new SolidBrush(Color.FromArgb(pillA, 10, 132, 255)))
                    using (SolidBrush pillText = new SolidBrush(Color.FromArgb(textA, 255, 255, 255)))
                    {
                        FillRoundRect(frameG, pillRect.X, pillRect.Y, pillRect.Width, pillRect.Height, 5f, pill);
                        frameG.DrawString(PillText, subFont, pillText,
                            new RectangleF(pillRect.X, pillRect.Y, pillRect.Width, pillRect.Height), sf);
                    }
                }
            }
            bridgeBannerRect = rect;
        }

        private void RecordFrame(long now)
        {
            if (lastFrameSampleQpc > 0)
            {
                long delta = now - lastFrameSampleQpc;
                if (delta > Clock.Frequency / 2)
                {
                    frameIntervalCount = 0;
                    frameIntervalIndex = 0;
                }
                else if (delta > 0)
                {
                    frameIntervals[frameIntervalIndex] = delta;
                    frameIntervalIndex = (frameIntervalIndex + 1) % frameIntervals.Length;
                    if (frameIntervalCount < frameIntervals.Length) frameIntervalCount++;
                }
            }
            lastFrameSampleQpc = now;
        }

        private void UpdateFpsText(long now)
        {
            if (frameIntervalCount < 2) return;
            if (fpsText.Length > 0 && now - lastFpsUpdateQpc < Clock.Frequency / 4) return;
            long total = 0;
            for (int i = 0; i < frameIntervalCount; i++) total += frameIntervals[i];
            if (total <= 0) return;
            double fps = frameIntervalCount * (double)Clock.Frequency / total;
            int count = frameIntervalCount;
            long[] sorted = sortedFrameIntervals;
            Array.Copy(frameIntervals, sorted, count);
            Array.Sort(sorted, 0, count);
            // Index by the number of live samples, not the buffer capacity: a partially
            // filled window used to read stale slots and report a 0.0ms P99/MAX.
            long p99 = sorted[(int)Math.Floor((count - 1) * 0.99)];
            double p99Ms = p99 * 1000.0 / Clock.Frequency;
            double maxMs = sorted[count - 1] * 1000.0 / Clock.Frequency;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            // Two levels on purpose: the number a player watches stays bright and alone,
            // the tail-frame diagnostics drop to a dim tone so they never compete with it.
            fpsPrimaryText = fps.ToString("0.0", inv) + " FPS";
            fpsTailText = "P99 " + p99Ms.ToString("0.0", inv) +
                          " · MAX " + maxMs.ToString("0.0", inv) + " ms";
            fpsText = fpsPrimaryText + " | " + fpsTailText;
            lastFpsUpdateQpc = now;
        }

        private string FrameStats()
        {
            int count = frameIntervalCount;
            if (count == 0) return "frame pacing: n/a";
            long[] samples = new long[count];
            Array.Copy(frameIntervals, samples, count);
            Array.Sort(samples);
            long p50 = samples[(int)Math.Floor((count - 1) * 0.50)];
            long p95 = samples[(int)Math.Floor((count - 1) * 0.95)];
            long p99 = samples[(int)Math.Floor((count - 1) * 0.99)];
            long max = samples[count - 1];
            return string.Format("frame pacing p50/p95/p99/max {0:F2}/{1:F2}/{2:F2}/{3:F2}ms",
                p50 * 1000.0 / Clock.Frequency,
                p95 * 1000.0 / Clock.Frequency,
                p99 * 1000.0 / Clock.Frequency,
                max * 1000.0 / Clock.Frequency);
        }

        private string DispatchStats()
        {
            if (dispatchSamples == 0) return "dispatch n/a";
            return string.Format("dispatch avg/max {0:F2}/{1:F2}ms",
                dispatchSumQpc / (double)dispatchSamples * 1000.0 / Clock.Frequency,
                dispatchWorstQpc * 1000.0 / Clock.Frequency);
        }

        private string SourceReadStats()
        {
            if (sourceReadSamples == 0) return "source read n/a";
            return string.Format("source read avg/max {0:F2}/{1:F2}ms",
                sourceReadSumQpc / (double)sourceReadSamples * 1000.0 / Clock.Frequency,
                sourceReadWorstQpc * 1000.0 / Clock.Frequency);
        }

        private void RecordMotion(long qpc, double song, bool showNotes)
        {
            if (!showNotes || !liveMode || !live.Playing || double.IsNaN(song) ||
                double.IsNaN(lastRenderedSong) || lastMotionQpc <= 0)
            {
                lastMotionQpc = qpc;
                return;
            }
            double wallSeconds = (qpc - lastMotionQpc) / (double)Clock.Frequency;
            if (wallSeconds <= 0 || wallSeconds > 0.1)
            {
                lastMotionQpc = qpc;
                return;
            }
            double residualMs = ((song - lastRenderedSong) - wallSeconds * live.Pitch) * 1000.0;
            motionResidualSumMs += residualMs;
            if (residualMs > motionWorstLeadMs) motionWorstLeadMs = residualMs;
            if (residualMs < motionWorstLagMs) motionWorstLagMs = residualMs;
            motionSamples++;
            lastMotionQpc = qpc;
        }

        private string MotionStats()
        {
            if (motionSamples == 0) return "motion clock n/a";
            return string.Format("motion clock avg/lead/lag {0:F2}/{1:F2}/{2:F2}ms",
                motionResidualSumMs / motionSamples, motionWorstLeadMs, motionWorstLagMs);
        }

        /// <summary>
        /// Reserves the FPS slot before the header is drawn, from a worst-case sample
        /// string, so the title/status rectangle can never run underneath it and the
        /// slot does not jitter when the digits change width.
        /// </summary>
        private void EnsureFpsSlot()
        {
            if (!cfg.ShowFps || frameG == null || subFont == null) return;
            if (!fpsSlot.IsEmpty && fpsSlot.Right <= Width) return;
            // Worst-case width for BOTH tiers, measured separately, so the capsule keeps a
            // stable width while the digits change and the title rectangle never runs under it.
            SizeF primary = frameG.MeasureString("99.9 FPS", subFont);
            SizeF tail = frameG.MeasureString("P99 99.9 · MAX 999.9 ms", subFont);
            fpsPrimaryWidth = (int)Math.Ceiling(primary.Width);
            // In a very narrow window the full diagnostic line cannot coexist with a
            // readable header. Keep the FPS tier and drop only its diagnostic tail;
            // this is presentation state, never a change to the user's FPS setting.
            bool compact = Width < 360;
            int inner = fpsPrimaryWidth + (compact ? 0 : FpsGap + (int)Math.Ceiling(tail.Width));
            int slotH = subFont.Height + 8;
            // Vertically centre the capsule on the title row so the two read as one band.
            int titleH = hdrFont != null ? hdrFont.Height : 18;
            int y = cfg.ShowLabels && cfg.ShowTitle ? 4 + Math.Max(0, (titleH - slotH) / 2) : 3;
            fpsSlot = new Rectangle(0, y, inner + 20, slotH);
        }

        private void DrawPerformanceMonitor()
        {
            if (!cfg.ShowFps || fpsText.Length == 0 || frameG == null) return;
            EnsureFpsSlot();
            if (fpsSlot.IsEmpty) return;
            int x = Width - fpsSlot.Width - 6;
            // The text changes at most four times a second, so rasterize it once and
            // blit it in between instead of running a GDI+ text layout every frame.
            string visualKey = fpsText + "|" + fpsSlot.Width + "|" + fpsSlot.Height + "|" + subFont.Height;
            if (fpsBmp == null || fpsBmpKey != visualKey)
            {
                if (fpsBmp != null) fpsBmp.Dispose();
                fpsBmp = new Bitmap(fpsSlot.Width, fpsSlot.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                fpsBmpKey = visualKey;
                using (Graphics g = Graphics.FromImage(fpsBmp))
                {
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    // Opaque rounded capsule: the test contract requires alpha >= 240, and a
                    // rounded corner must not let the falling notes show through the text.
                    FillRoundRect(g, 0f, 0f, fpsSlot.Width, fpsSlot.Height, FpsRadius, fpsBgBrush);
                    bool hasTail = fpsSlot.Width > fpsPrimaryWidth + 20 + FpsGap;
                    if (hasTail && fpsSepPen != null)
                        g.DrawLine(fpsSepPen, 10f + fpsPrimaryWidth + FpsGap / 2f, 5f,
                                   10f + fpsPrimaryWidth + FpsGap / 2f, fpsSlot.Height - 5f);
                    g.DrawString(fpsPrimaryText, subFont, fpsPrimaryBrush, 10, 4);
                    if (hasTail)
                        g.DrawString(fpsTailText, subFont, fpsTailBrush, 10 + fpsPrimaryWidth + FpsGap, 4);
                }
            }
            frameG.DrawImageUnscaled(fpsBmp, x, fpsSlot.Y);
        }

        private int FallbackNoteHeight(float colW)
        {
            int nw = (int)(colW * 0.98f * cfg.NoteScale);
            if (nw > (int)(colW * 1.12f)) nw = (int)(colW * 1.12f);
            return cfg.NoteHeight > 0
                ? cfg.NoteHeight
                : Math.Max(9, Math.Min(20, (int)(nw * 0.30f) + 2));
        }

        /// <summary>
        /// Where a falling note stops being drawn. With the key plane shown it is the bottom
        /// of that plane, so a note travels the whole way below the judge line and is
        /// occluded there; without it, the judge line itself is the mask.
        /// </summary>
        private int NoteClipBottom(StageLayout L)
        {
            int bottom = (int)Math.Ceiling(L.JudgeY) + 1;
            if (frameBmp != null && bottom > frameBmp.Height) bottom = frameBmp.Height;
            return bottom;
        }

        /// <summary>Seconds a note needs to travel from the judge line to the clip edge.</summary>
        private double ExitWindowSeconds(StageLayout L)
        {
            double window = PastJudgeSeconds;
            if (L.PxPerSec > 1f)
            {
                double dist = 0f;
                Bitmap sample = cfg.NoteImages ? (cNotesH[0] ?? cNotes[0]) : null;
                double need = (dist + NoteHalfHeight(sample, L.ColW)) / L.PxPerSec + 0.02;
                if (need > window) window = need;
            }
            return window;
        }

        private static bool IsNotePastJudge(int noteTop, int clipBottom)
        {
            return noteTop >= clipBottom;
        }

        /// <summary>Half the height of the sprite a note head is drawn with, in pixels.</summary>
        private int NoteHalfHeight(Bitmap image, float colW)
        {
            return (image != null ? image.Height : FallbackNoteHeight(colW)) / 2;
        }

        private void DrawNotesFast(double song)
        {
            var L = GetCachedLayout(Width, Height);
            double approach = EffectiveApproach();
            int first, end;
            if (!TryGetVisibleNoteRange(song, out first, out end)) return;
            int clipBottom = NoteClipBottom(L);
            if (clipBottom <= 0) return;
            GraphicsState oldClip = frameG.Save();
            try
            {
                frameG.SetClip(new Rectangle(0, 0, frameBmp.Width, clipBottom), CombineMode.Replace);
                for (int i = first; i < end && i < lanes.Length; i++)
                {
                    Note note = notes[i];
                    if (note.HoldSeconds > 0) continue;       // holds come from the hold index
                    int lane = lanes[i];
                    if (lane < 0 || lane > 3) continue;
                    if (liveMode && live.StartSeq > 0 && note.SeqId <= live.StartSeq) continue;
                    double dt = note.HitTime - song;
                    if (dt > approach) continue;
                    // The key flash belongs to the moment of crossing, so it is armed before
                    // the note itself is dropped.
                    if (dt <= 0 && dt > -0.06) keyFlashUntil[lane] = Environment.TickCount + 110;
                    int cx = (int)(L.ColX[lane] + L.ColW / 2f);
                    int y = (int)Math.Round(L.JudgeY - dt * L.PxPerSec);
                    Bitmap headImage = cfg.NoteImages ? cNotes[lane] : null;
                    // A note that crossed the judge line must not keep sliding down under the
                    // key caps, but it also must not vanish while half of it is still visible:
                    // it keeps falling and the clip above hides the part below the line.
                    if (IsNotePastJudge(y - NoteHalfHeight(headImage, L.ColW), clipBottom)) continue;
                    if (headImage != null) frameG.DrawImageUnscaled(headImage, cx - headImage.Width / 2, y - headImage.Height / 2);
                    else DrawBlockFast(lane, cx, y, L.ColW, true);
                }
                DrawHoldsFast(song, L, approach, clipBottom);
            }
            finally { frameG.Restore(oldClip); }
        }

        private void DrawHoldsFast(double song, StageLayout L, double approach, int clipBottom)
        {
            if (holdCount == 0) return;
            // A head that has fully passed the judge line needs at most the time its own
            // sprite height takes to get there, not the whole PastJudgeSeconds window.
            double exitSeconds = ExitWindowSeconds(L);
            // Advance the cursor past holds that ended before this frame.
            if (double.IsNaN(holdCursorSong) || song < holdCursorSong) holdCursor = 0;
            holdCursorSong = song;
            while (holdCursor < holdCount)
            {
                Note h = notes[holdIndex[holdCursor]];
                if (h.HitTime + h.HoldSeconds + exitSeconds < song) holdCursor++;
                else break;
            }
            for (int k = holdCursor; k < holdCount; k++)
            {
                int i = holdIndex[k];
                if (i >= lanes.Length) continue;
                Note note = notes[i];
                double dt = note.HitTime - song;
                if (dt > approach) break;                     // sorted by head time
                int lane = lanes[i];
                if (lane < 0 || lane > 3) continue;
                if (liveMode && live.StartSeq > 0 && note.SeqId <= live.StartSeq) continue;
                double dtTail = dt + note.HoldSeconds;
                int cx = (int)(L.ColX[lane] + L.ColW / 2f);
                int y = (int)Math.Round(L.JudgeY - dt * L.PxPerSec);
                int yTail = (int)Math.Round(L.JudgeY - dtTail * L.PxPerSec);
                int yTopC = Math.Max((int)(L.Top - 40f), Math.Min(y, yTail));
                int yBot = Math.Min(clipBottom, Math.Max(y, yTail));
                if (yBot > yTopC + 1)
                {
                    Bitmap body = cfg.NoteImages ? cNotesL[lane] : null;
                    if (body != null && body.Height > 0)
                    {
                        // One blit per tile. The tile grid is anchored to the tail, not to
                        // the clipped top edge, so the texture scrolls with the note instead
                        // of swimming in screen space.
                        int bw = body.Width, bh = body.Height;
                        int x0 = cx - bw / 2;
                        int firstTile = (int)Math.Floor((yTopC - yTail) / (double)bh);
                        for (int t = firstTile; ; t++)
                        {
                            int ty = yTail + t * bh;
                            if (ty >= yBot) break;
                            int top = Math.Max(ty, yTopC);
                            int bottom = Math.Min(ty + bh, yBot);
                            if (bottom <= top) continue;
                            frameG.DrawImage(body, new Rectangle(x0, top, bw, bottom - top),
                                new Rectangle(0, top - ty, bw, bottom - top), GraphicsUnit.Pixel);
                        }
                    }
                    else
                    {
                        int bodyW = (int)(L.ColW * 0.56f);
                        frameG.FillRectangle(cFillDim[lane], cx - bodyW / 2, yTopC, bodyW, yBot - yTopC);
                    }
                }
                if (dtTail <= approach)
                {
                    Bitmap tailImage = cfg.NoteImages ? cNotes[lane] : null;
                    if (!IsNotePastJudge(yTail - NoteHalfHeight(tailImage, L.ColW), clipBottom))
                    {
                        if (tailImage != null) frameG.DrawImageUnscaled(tailImage, cx - tailImage.Width / 2, yTail - tailImage.Height / 2);
                        else DrawBlockFast(lane, cx, yTail, L.ColW, false);
                    }
                }
                // The key flash belongs to the moment of crossing, so it is armed before the
                // head is dropped.
                if (dt <= 0 && dt > -0.06) keyFlashUntil[lane] = Environment.TickCount + 110;
                // Same rule as a plain note: the head keeps falling until the judge line has
                // eaten all of it, while the body drains down into the line and is clipped there.
                Bitmap headImage = cfg.NoteImages ? (cNotesH[lane] ?? cNotes[lane]) : null;
                if (IsNotePastJudge(y - NoteHalfHeight(headImage, L.ColW), clipBottom)) continue;
                if (headImage != null) frameG.DrawImageUnscaled(headImage, cx - headImage.Width / 2, y - headImage.Height / 2);
                else DrawBlockFast(lane, cx, y, L.ColW, true);
            }
        }

        /// <summary>
        /// Restricts per-frame drawing to notes that can cross the screen. Ordinary notes
        /// use a plain time window; holds are indexed separately so one very long hold
        /// cannot widen the window for every other note.
        /// </summary>
        private bool TryGetVisibleNoteRange(double song, out int first, out int end)
        {
            first = 0;
            end = 0;
            if (double.IsNaN(song) || notes == null || notes.Length == 0 || song < -3.0) return false;
            EnsureNoteIndex();

            end = notes.Length;
            if (!noteRangeSorted) return true;
            double window = PastJudgeSeconds;
            if (cachedLayout.ColX != null && cachedLayout.PxPerSec > 1f)
            {
                double need = ExitWindowSeconds(cachedLayout);
                if (need > window) window = need;
            }
            double lowerTime = song - window;
            double upperTime = song + EffectiveApproach();
            first = FindFirstNoteAtOrAfter(lowerTime);
            end = FindFirstNoteAtOrAfter(upperTime + 1e-9);
            return first < end || holdCount > 0;
        }

        private void EnsureNoteIndex()
        {
            if (ReferenceEquals(noteRangeSource, notes)) return;
            noteRangeSource = notes;
            noteRangeSorted = true;
            int holds = 0;
            for (int i = 0; i < notes.Length; i++)
            {
                if (i > 0 && notes[i].HitTime < notes[i - 1].HitTime) noteRangeSorted = false;
                if (notes[i].HoldSeconds > 0) holds++;
            }
            holdIndex = new int[holds];
            int k = 0;
            for (int i = 0; i < notes.Length; i++)
                if (notes[i].HoldSeconds > 0) holdIndex[k++] = i;
            holdCount = holds;
            holdCursor = 0;
            holdCursorSong = double.NaN;
        }

        private int FindFirstNoteAtOrAfter(double time)
        {
            int low = 0, high = notes.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (notes[middle].HitTime < time) low = middle + 1;
                else high = middle;
            }
            return low;
        }

        private Color LaneColor(int lane)
        {
            string[] ov = { cfg.NoteColor0, cfg.NoteColor1, cfg.NoteColor2, cfg.NoteColor3 };
            if (lane >= 0 && lane < 4 && ov[lane].Trim().Length > 0)
                return OverlaySettings.ParseHexColor(ov[lane], Color.White);
            return (cfg.UseSkin && skin.Valid) ? skin.ComboColors[lane] : LaneColorsFallback[lane];
        }

        private void DrawBlockFast(int lane, int cx, int y, float colW, bool bright)
        {
            int nw = (int)(colW * 0.98f * cfg.NoteScale);
            if (nw > (int)(colW * 1.12f)) nw = (int)(colW * 1.12f);
            int nh = FallbackNoteHeight(colW);
            if (bright)
            {
                frameG.FillRectangle(cFill[lane], cx - nw / 2, y - nh / 2, nw, nh);
                frameG.DrawRectangle(cBorder[lane], cx - nw / 2, y - nh / 2, nw, nh);
            }
            else
            {
                frameG.FillRectangle(cFillDim[lane], cx - nw / 2, y - nh / 2, nw, nh);
            }
        }

        private void DrawKeyPlaneOverNotes(int w, int h)
        {
            return;
            var L = GetCachedLayout(w, h);
            int top = Math.Max(0, (int)Math.Floor(L.KeyTop));
            if (top >= h) return;
            frameG.DrawImage(keysTopBmp, new Rectangle(0, top, w, h - top),
                new Rectangle(0, top, w, h - top), GraphicsUnit.Pixel);
        }

        private void DrawKeyFlash()
        {
            var L = GetCachedLayout(Width, Height);
            long now = Environment.TickCount;
            for (int i = 0; i < 4; i++)
            {
                if (now >= keyFlashUntil[i]) continue;
                Bitmap kd = cKeysD[i];
                if (kd == null) continue;
                frameG.DrawImageUnscaled(kd, (int)(L.ColX[i] + L.ColW / 2f - kd.Width / 2f),
                    (int)(L.KeyTop + (L.KeyH - kd.Height) / 2f));
            }
        }

        private static readonly Color[] LaneColorsFallback = {
            Color.FromArgb(105, 181, 235),  // left hand blue
            Color.FromArgb(105, 181, 235),  // left hand blue
            Color.FromArgb(251, 251, 251),  // right hand white
            Color.FromArgb(251, 251, 251)   // right hand white
        };

        private static void FillRoundRect(Graphics g, float x, float y, float w2, float h2, float r, Brush b)
        {
            if (w2 <= 0 || h2 <= 0) return;
            r = Math.Min(r, Math.Min(w2, h2) / 2f);
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddArc(x, y, r, r, 180, 90); gp.AddArc(x + w2 - r, y, r, r, 270, 90);
                gp.AddArc(x + w2 - r, y + h2 - r, r, r, 0, 90); gp.AddArc(x, y + h2 - r, r, r, 90, 90);
                gp.CloseFigure(); g.FillPath(b, gp);
            }
        }
        private static void DrawRoundRect(Graphics g, float x, float y, float w2, float h2, float r, Pen p)
        {
            if (w2 <= 0 || h2 <= 0) return;
            r = Math.Min(r, Math.Min(w2, h2) / 2f);
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddArc(x, y, r, r, 180, 90); gp.AddArc(x + w2 - r, y, r, r, 270, 90);
                gp.AddArc(x + w2 - r, y + h2 - r, r, r, 0, 90); gp.AddArc(x, y + h2 - r, r, r, 90, 90);
                gp.CloseFigure(); g.DrawPath(p, gp);
            }
        }

        private void Present(int width, int height, int alphaPct)
        {
            if (hScreenDC == IntPtr.Zero) hScreenDC = GetDC(IntPtr.Zero);
            if (hMemDC == IntPtr.Zero && hScreenDC != IntPtr.Zero) hMemDC = CreateCompatibleDC(hScreenDC);
            if (hScreenDC == IntPtr.Zero || hMemDC == IntPtr.Zero || hDib == IntPtr.Zero) return;
            if (frameG != null) frameG.Flush(FlushIntention.Sync);
            POINT dst = new POINT(Left, Top);
            SIZE size = new SIZE(width, height);
            POINT src = new POINT(0, 0);
            BLENDFUNCTION blend = new BLENDFUNCTION();
            blend.BlendOp = 0; blend.BlendFlags = 0;
            blend.SourceConstantAlpha = (byte)Math.Max(1, Math.Min(255, alphaPct * 255 / 100));
            blend.AlphaFormat = AC_SRC_ALPHA;
            bool ok = UpdateLayeredWindow(Handle, hScreenDC, ref dst, ref size, hMemDC, ref src, 0, ref blend, ULW_ALPHA);
            if (Program.DebugLog && !ok) LogTick("UpdateLayeredWindow failed err=" + Marshal.GetLastWin32Error());
        }

        private static long lastLogMs;
        private static void PerfLog(string m)
        {
            try
            {
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lanereader.perf.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + m + Environment.NewLine);
            }
            catch { }
        }
        private static void LogTick(string m)
        {
            long now = DateTime.UtcNow.Ticks / 10000;
            if (now - lastLogMs < 1000) return;
            lastLogMs = now;
            try
            {
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lanereader.debug.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + m + Environment.NewLine);
            }
            catch { }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (cfg.ClickThrough) { base.OnMouseDown(e); return; }
            if (e.Button == MouseButtons.Left)
            {
                dragging = true;
                dragOffset = new Point(e.X, e.Y);
                mouseDownPos = new Point(e.X, e.Y);
                mouseMoved = false;
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging)
            {
                if (!mouseMoved &&
                    (Math.Abs(e.X - mouseDownPos.X) > 3 || Math.Abs(e.Y - mouseDownPos.Y) > 3))
                {
                    mouseMoved = true;
                }
                // Free drag across monitors and below the work area; clamping only happens
                // on startup / settings apply, never while the user is moving the window.
                Left = Control.MousePosition.X - dragOffset.X;
                Top = Control.MousePosition.Y - dragOffset.Y;
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragging)
            {
                dragging = false;
                if (!mouseMoved && e.Button == MouseButtons.Left &&
                    bridgeBannerRect.Width > 0 && bridgeBannerRect.Contains(e.Location))
                {
                    RequestBridgeRepair();
                }
                else
                {
                    cfg.X = Left; cfg.Y = Top;
                    TrySaveSettings();
                }
            }
            base.OnMouseUp(e);
        }

        private bool dragging;
        private Point dragOffset;
    }
}
