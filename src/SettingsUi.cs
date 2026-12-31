using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LaneReader
{
    /// <summary>
    /// Shared palette and drawing helpers for the settings window. Strict two-surface
    /// dark theme: #121212 window, #1A1A1C sidebar/fields, #1E1E20 cards, white primary
    /// text, #A0A0A5 secondary text and one single tech-blue accent #0A84FF. No other
    /// saturated colour is allowed anywhere in the UI.
    /// </summary>
    internal static class UiTheme
    {
        // Surfaces
        public static readonly Color Bg = Color.FromArgb(18, 18, 18);              // #121212 window
        public static readonly Color Sidebar = Color.FromArgb(26, 26, 28);         // #1A1A1C left nav
        public static readonly Color Card = Color.FromArgb(30, 30, 32);            // #1E1E20 card
        public static readonly Color CardBorder = Color.FromArgb(46, 46, 50);      // #2E2E32 card border
        public static readonly Color Field = Color.FromArgb(26, 26, 28);           // #1A1A1C input background
        public static readonly Color FieldBorder = Color.FromArgb(46, 46, 50);     // #2E2E32 input border / off track
        public static readonly Color Separator = Color.FromArgb(46, 46, 50);       // #2E2E32 divider
        public static readonly Color KeyBadge = Color.FromArgb(36, 36, 38);        // #242426 key badge

        // Accent
        public static readonly Color Accent = Color.FromArgb(10, 132, 255);        // #0A84FF on / primary
        public static readonly Color AccentHover = Color.FromArgb(42, 150, 255);
        public static readonly Color AccentPressed = Color.FromArgb(7, 108, 207);

        // Text
        public static readonly Color Text = Color.FromArgb(255, 255, 255);         // #FFFFFF primary
        public static readonly Color TextSecondary = Color.FromArgb(160, 160, 165);// #A0A0A5 secondary
        public static readonly Color Muted = Color.FromArgb(160, 160, 165);        // #A0A0A5 description
        public static readonly Color Dim = Color.FromArgb(90, 90, 94);             // #5A5A5E disabled

        // Navigation / controls
        public static readonly Color NavActive = Color.FromArgb(26, 255, 255, 255);    // rgba(255,255,255,0.10)
        public static readonly Color NavHover = Color.FromArgb(15, 255, 255, 255);
        public static readonly Color Button = Color.FromArgb(36, 36, 38);              // #242426 secondary button
        public static readonly Color ButtonHover = Color.FromArgb(46, 46, 50);         // #2E2E32
        public static readonly Color ButtonPressed = Color.FromArgb(26, 26, 28);       // #1A1A1C
        public static readonly Color SwitchOff = Color.FromArgb(46, 46, 50);           // #2E2E32  off switch track
        public static readonly Color SwitchKnobOff = Color.FromArgb(160, 160, 165);    // #A0A0A5
        public static readonly Color ScrollThumb = Color.FromArgb(58, 58, 60);          // #3A3A3C thumb
        public static readonly Color ScrollThumbHover = Color.FromArgb(74, 74, 78);     // #4A4A4E hover thumb

        public const string UiFont = "Microsoft YaHei UI";

        // Shared UI resources. Painting text-heavy pages (or switching between them) must not
        // allocate and throw away fonts, brushes, pens or run TextRenderer.MeasureText again
        // for the same paragraph, so every repeated resource is created once and reused.
        // These live for the process lifetime; callers must never dispose anything returned
        // from MakeFont / GetBrush / GetPen.
        private static readonly Dictionary<int, Font> FontCache = new Dictionary<int, Font>();
        private static readonly Dictionary<int, SolidBrush> BrushCache = new Dictionary<int, SolidBrush>();
        private static readonly Dictionary<long, Pen> PenCache = new Dictionary<long, Pen>();
        private static readonly Dictionary<string, int> MeasureCache = new Dictionary<string, int>();

        public static Font MakeFont(float size, FontStyle style)
        {
            int key = ((int)Math.Round(size * 100f) << 4) | ((int)style & 0xF);
            Font cached;
            if (FontCache.TryGetValue(key, out cached)) return cached;
            Font font;
            try { font = new Font(UiFont, size, style); }
            catch { font = new Font("Segoe UI", size, style); }
            FontCache[key] = font;
            return font;
        }

        public static SolidBrush GetBrush(Color c)
        {
            int key = c.ToArgb();
            SolidBrush cached;
            if (BrushCache.TryGetValue(key, out cached)) return cached;
            SolidBrush brush = new SolidBrush(c);
            BrushCache[key] = brush;
            return brush;
        }

        public static Pen GetPen(Color c, float width)
        {
            int w = (int)Math.Round(width * 10f);
            if (w < 1) w = 1;
            long key = ((long)c.ToArgb() << 16) | (long)(w & 0xFFFF);
            Pen cached;
            if (PenCache.TryGetValue(key, out cached)) return cached;
            Pen pen = new Pen(c, w / 10f);
            PenCache[key] = pen;
            return pen;
        }

        /// <summary>
        /// Word-wrapped text height with a process-wide cache keyed by family, style, size,
        /// width and the text itself. Text layout is the expensive part of building the about
        /// page; reusing the measurement keeps a page switch to a single lookup.
        /// </summary>
        public static int MeasureWrappedHeight(string text, Font font, int width)
        {
            if (font == null) return 0;
            if (text == null) text = "";
            if (width < 1) width = 1;
            string key = font.FontFamily.Name + "|" + ((int)font.Style).ToString() + "|" +
                font.Size.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "|" +
                width.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + text;
            int cached;
            if (MeasureCache.TryGetValue(key, out cached)) return cached;
            if (MeasureCache.Count >= 512) MeasureCache.Clear();
            int height = TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue),
                TextFormatFlags.WordBreak).Height;
            MeasureCache[key] = height;
            return height;
        }

        // Brand assets embedded by build.bat under LaneReader.* manifest names. Images and
        // icons are cached for the process lifetime so rebuilding a page never re-decodes PNG
        // data and controls sharing the logo never dispose each other's image.
        private static readonly Dictionary<string, Image> ImageCache = new Dictionary<string, Image>();
        private static readonly Dictionary<string, Icon> IconCache = new Dictionary<string, Icon>();

        public static Bitmap LoadResourceBitmap(string resourceName)
        {
            Image cached;
            if (ImageCache.TryGetValue(resourceName, out cached)) return cached as Bitmap;
            try
            {
                Stream stream = typeof(UiTheme).Assembly.GetManifestResourceStream(resourceName);
                if (stream == null) { ImageCache[resourceName] = null; return null; }
                using (stream)
                using (Image source = Image.FromStream(stream))
                {
                    Bitmap copy = new Bitmap(source);
                    ImageCache[resourceName] = copy;
                    return copy;
                }
            }
            catch
            {
                ImageCache[resourceName] = null;
                return null;
            }
        }

        public static Icon LoadResourceIcon(string resourceName, int size)
        {
            string key = resourceName + "|" + size;
            Icon cached;
            if (IconCache.TryGetValue(key, out cached)) return cached;
            try
            {
                Stream stream = typeof(UiTheme).Assembly.GetManifestResourceStream(resourceName);
                if (stream == null) { IconCache[key] = null; return null; }
                using (stream)
                {
                    Icon icon = size > 0 ? new Icon(stream, size, size) : new Icon(stream);
                    IconCache[key] = icon;
                    return icon;
                }
            }
            catch
            {
                IconCache[key] = null;
                return null;
            }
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
                g.FillPath(GetBrush(c), gp);
        }

        public static void DrawRound(Graphics g, RectangleF r, float radius, Color c, float width)
        {
            if (r.Width <= 0f || r.Height <= 0f || c.A == 0) return;
            using (GraphicsPath gp = RoundPath(r, radius))
                g.DrawPath(GetPen(c, width), gp);
        }
    }

    /// <summary>Shared easing curves for the UI animations (all 0 -> 1).</summary>
    internal static class Easing
    {
        public static float EaseOutCubic(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float u = 1f - t;
            return 1f - u * u * u;
        }

        public static float EaseInCubic(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * t;
        }

        /// <summary>
        /// easeOutBack with a reduced overshoot coefficient: the curve peaks at about
        /// +4.1% around t = 0.66 and then settles to exactly 1, keeping the glide subtle.
        /// </summary>
        public static float EaseOutBack(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            const float c1 = 1.05f;
            float u = t - 1f;
            return 1f + (c1 + 1f) * u * u * u + c1 * u * u;
        }

        /// <summary>
        /// Light spring for the switch knob: peaks at about +6% around t = 0.62 and then
        /// settles to exactly 1, so the knob nudges just past its target and comes back
        /// without leaving the track.
        /// </summary>
        public static float SpringSoft(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            const float c1 = 1.3f;
            float u = t - 1f;
            return 1f + (c1 + 1f) * u * u * u + c1 * u * u;
        }

        /// <summary>
        /// Release spring for the button press scale: the curve peaks at about 2.0 around
        /// t = 0.4, which turns a 0.96 -> 1.0 release into a +4% overshoot before settling
        /// exactly on 1.0.
        /// </summary>
        public static float SpringBack(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            const float c1 = 8.5f;
            float u = t - 1f;
            return 1f + (c1 + 1f) * u * u * u + c1 * u * u;
        }
    }

    /// <summary>
    /// Shared 60fps animation driver. One background thread posts a single UI-thread tick at
    /// a time (~15ms cadence) while any frame is registered. Every animation computes its
    /// progress from a Stopwatch timestamp, never from a per-tick increment, so a delayed
    /// message loop cannot accumulate lag, and every UI transition shares this one pump
    /// instead of creating a Timer per control.
    /// </summary>
    internal static class AnimationPump
    {
        private sealed class Entry
        {
            public Control Owner;
            public MethodInvoker Frame;
        }

        private const int FrameIntervalMs = 15;
        private static readonly object Sync = new object();
        private static readonly List<Entry> Frames = new List<Entry>();
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static System.Threading.Thread thread;
        private static int pending;
        private static int pendingAt;

        private const int PendingTimeoutMs = 80;

        /// <summary>Milliseconds since the pump was first touched; the shared time base.</summary>
        public static double Now { get { return Clock.Elapsed.TotalMilliseconds; } }

        [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
        private static extern uint TimeBeginPeriod(uint period);
        [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
        private static extern uint TimeEndPeriod(uint period);

        public static void Register(Control owner, MethodInvoker frame)
        {
            if (owner == null || frame == null) return;
            lock (Sync)
            {
                for (int i = 0; i < Frames.Count; i++)
                {
                    if (ReferenceEquals(Frames[i].Frame, frame))
                    {
                        Frames[i].Owner = owner;
                        return;
                    }
                }
                Frames.Add(new Entry { Owner = owner, Frame = frame });
                if (thread == null)
                {
                    System.Threading.Thread started = new System.Threading.Thread(Loop);
                    started.IsBackground = true;
                    started.Name = "LaneReader animation pump";
                    thread = started;
                    System.Threading.Interlocked.Exchange(ref pending, 0);
                    started.Start();
                }
            }
        }

        public static void Unregister(MethodInvoker frame)
        {
            if (frame == null) return;
            lock (Sync)
            {
                for (int i = Frames.Count - 1; i >= 0; i--)
                {
                    if (ReferenceEquals(Frames[i].Frame, frame)) Frames.RemoveAt(i);
                }
                if (Frames.Count == 0) thread = null;
            }
        }

        private static void Loop()
        {
            System.Threading.Thread me = System.Threading.Thread.CurrentThread;
            TimeBeginPeriod(1);
            try
            {
                while (true)
                {
                    Control host = null;
                    lock (Sync)
                    {
                        if (!ReferenceEquals(thread, me)) return;
                        for (int i = Frames.Count - 1; i >= 0; i--)
                        {
                            Control owner = Frames[i].Owner;
                            if (owner == null || owner.IsDisposed) Frames.RemoveAt(i);
                        }
                        if (Frames.Count == 0)
                        {
                            thread = null;
                            System.Threading.Interlocked.Exchange(ref pending, 0);
                            return;
                        }
                        for (int i = 0; i < Frames.Count; i++)
                        {
                            Control owner = Frames[i].Owner;
                            if (owner.IsHandleCreated) { host = owner; break; }
                        }
                    }
                    // A tick posted to a window that was destroyed before the message was
                    // processed never runs and never clears pending. Without this watchdog the
                    // pump would silently stop driving every later animation.
                    if (System.Threading.Interlocked.CompareExchange(ref pending, 0, 0) == 1 &&
                        unchecked(Environment.TickCount - System.Threading.Interlocked.CompareExchange(ref pendingAt, 0, 0)) > PendingTimeoutMs)
                    {
                        System.Threading.Interlocked.Exchange(ref pending, 0);
                    }
                    if (host != null && System.Threading.Interlocked.CompareExchange(ref pending, 1, 0) == 0)
                    {
                        System.Threading.Interlocked.Exchange(ref pendingAt, Environment.TickCount);
                        try
                        {
                            host.BeginInvoke((MethodInvoker)delegate { Tick(); });
                        }
                        catch (InvalidOperationException)
                        {
                            System.Threading.Interlocked.Exchange(ref pending, 0);
                        }
                    }
                    System.Threading.Thread.Sleep(FrameIntervalMs);
                }
            }
            finally
            {
                TimeEndPeriod(1);
            }
        }

        private static void Tick()
        {
            System.Threading.Interlocked.Exchange(ref pending, 0);
            Entry[] copy;
            lock (Sync) copy = Frames.ToArray();
            for (int i = 0; i < copy.Length; i++)
            {
                Control owner = copy[i].Owner;
                if (owner == null || owner.IsDisposed || !owner.IsHandleCreated) continue;
                MethodInvoker frame = copy[i].Frame;
                try { if (frame != null) frame(); }
                catch { }
            }
        }
    }

    /// <summary>
    /// One-value transition (easeOutCubic) driven by the shared AnimationPump. The final
    /// frame always writes the exact target value. While the owning form is hidden or does
    /// not have focus the tween settles immediately instead of keeping repaints alive, so
    /// background/inactive windows never spin the animation pump.
    /// </summary>
    internal sealed class FloatTween
    {
        private readonly Control owner;
        private readonly float durationMs;
        private readonly Action<float> apply;
        private readonly Func<float, float> curve;
        private MethodInvoker frame;
        private float value;
        private float from;
        private float to;
        private double startedAt;
        private bool running;

        public FloatTween(Control owner, float durationMs, Action<float> apply)
            : this(owner, durationMs, apply, null)
        {
        }

        public FloatTween(Control owner, float durationMs, Action<float> apply,
            Func<float, float> curve)
        {
            this.owner = owner;
            this.durationMs = durationMs > 1f ? durationMs : 1f;
            this.apply = apply;
            this.curve = curve;
        }

        public float Value { get { return value; } }
        public bool Running { get { return running; } }

        private bool CanAnimate()
        {
            if (owner == null || owner.IsDisposed || !owner.IsHandleCreated || !owner.Visible) return false;
            Form form = owner.FindForm();
            if (form != null && (!form.Visible || !form.ContainsFocus)) return false;
            return true;
        }

        /// <summary>Jump to a value and stop any transition in flight (no animation).</summary>
        public void Set(float v)
        {
            if (running) Stop();
            value = v;
            from = v;
            to = v;
            Apply(value);
        }

        /// <summary>Ease from the current value to the target; retargets smoothly when busy.</summary>
        public void To(float target)
        {
            if (running)
            {
                if (Math.Abs(to - target) < 0.0001f) return;
                from = value;
                to = target;
                startedAt = AnimationPump.Now;
                Apply(value);
                return;
            }
            if (Math.Abs(value - target) < 0.0001f) { Set(target); return; }
            if (!CanAnimate()) { Set(target); return; }
            from = value;
            to = target;
            startedAt = AnimationPump.Now;
            running = true;
            if (frame == null) frame = Step;
            AnimationPump.Register(owner, frame);
        }

        public void Stop()
        {
            if (!running) return;
            running = false;
            AnimationPump.Unregister(frame);
        }

        public void Dispose()
        {
            if (running) Stop();
        }

        private void Apply(float v)
        {
            if (apply != null) apply(v);
        }

        private void Step()
        {
            if (!running)
            {
                AnimationPump.Unregister(frame);
                return;
            }
            if (!CanAnimate())
            {
                value = to;
                running = false;
                AnimationPump.Unregister(frame);
                Apply(to);
                return;
            }
            float t = (float)((AnimationPump.Now - startedAt) / durationMs);
            if (t >= 1f)
            {
                value = to;
                running = false;
                AnimationPump.Unregister(frame);
                Apply(to);
                return;
            }
            if (t < 0f) t = 0f;
            float eased = curve != null ? curve(t) : Easing.EaseOutCubic(t);
            value = from + (to - from) * eased;
            Apply(value);
        }
    }

    /// <summary>
    /// Press-scale animator shared by every button. Pressing eases from 1.0 down to 0.96
    /// over 90ms; releasing springs back to exactly 1.0 over 140ms with a +4% overshoot
    /// (easeOutBack, peak 2.0 on the 0.96 -> 1.0 range). Moving the mouse off the button,
    /// losing the capture or disabling the button cancels any press so it never stays
    /// shrunk.
    /// </summary>
    internal sealed class PressAnimator
    {
        private const float PressedScale = 0.96f;
        private const float PressInMs = 90f;
        private const float ReleaseMs = 140f;
        private readonly Control control;
        private readonly FloatTween downTween;
        private readonly FloatTween upTween;
        private float scale;

        public PressAnimator(Control control)
        {
            this.control = control;
            scale = 1f;
            downTween = new FloatTween(control, PressInMs, delegate(float v)
            {
                scale = v;
                if (this.control != null && !this.control.IsDisposed) this.control.Invalidate();
            });
            upTween = new FloatTween(control, ReleaseMs, delegate(float v)
            {
                scale = v;
                if (this.control != null && !this.control.IsDisposed) this.control.Invalidate();
            }, Easing.SpringBack);
            downTween.Set(1f);
            upTween.Set(1f);
        }

        public float Scale { get { return scale; } }

        public void Down()
        {
            upTween.Stop();
            downTween.Set(scale);
            downTween.To(PressedScale);
        }

        public void Up()
        {
            downTween.Stop();
            if (Math.Abs(scale - 1f) < 0.0001f) return;
            upTween.Set(scale);
            upTween.To(1f);
        }

        public void Cancel()
        {
            downTween.Stop();
            upTween.Stop();
            scale = 1f;
            if (control != null && !control.IsDisposed) control.Invalidate();
        }

        public void Dispose()
        {
            downTween.Dispose();
            upTween.Dispose();
        }
    }

    /// <summary>Dark rounded card with a clickable header strip that collapses the body.</summary>
    public sealed class CollapsibleCard : CardPanel
    {
        public const int HeaderHeight = 40;
        private string title = "";

        public CollapsibleCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
        }

        public string Title
        {
            get { return title; }
            set { title = value ?? ""; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));
            UiTheme.FillRound(g, r, 14f, UiTheme.Card);
            UiTheme.DrawRound(g, r, 14f, UiTheme.CardBorder, 1f);

            Font headFont = UiTheme.MakeFont(10.5f, FontStyle.Bold);
            TextRenderer.DrawText(g, title, headFont,
                new Rectangle(18, 0, Math.Max(20, Width - 40), HeaderHeight),
                UiTheme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            g.DrawLine(UiTheme.GetPen(UiTheme.Separator, 1f), 14f, HeaderHeight - 1f, Width - 14f, HeaderHeight - 1f);
        }
    }

    /// <summary>
    /// Dark menu renderer for the overlay context menu and the tray icon menu:
    /// #1C1C1E surface, #FFFFFF text, #2A2A2A hover and an accent-blue selection edge.
    /// </summary>
    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        private static readonly ProfessionalColorTable Colors = new DarkColorTable();

        public DarkMenuRenderer() : base(Colors) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Rectangle rect = new Rectangle(Point.Empty, e.Item.Size);
            if (e.Item.Selected)
            {
                using (SolidBrush brush = new SolidBrush(UiTheme.Card))
                    e.Graphics.FillRectangle(brush, rect);
                using (SolidBrush edge = new SolidBrush(UiTheme.Accent))
                    e.Graphics.FillRectangle(edge, 1, 1, 3, rect.Height - 2);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown)
                UiTheme.DrawRound(e.Graphics, new RectangleF(0.5f, 0.5f, e.ToolStrip.Width - 1f, e.ToolStrip.Height - 1f), 8f, UiTheme.CardBorder, 1f);
        }

        private sealed class DarkColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return UiTheme.Sidebar; } }
            public override Color ImageMarginGradientBegin { get { return UiTheme.Sidebar; } }
            public override Color ImageMarginGradientMiddle { get { return UiTheme.Sidebar; } }
            public override Color ImageMarginGradientEnd { get { return UiTheme.Sidebar; } }
            public override Color MenuBorder { get { return UiTheme.CardBorder; } }
            public override Color MenuItemBorder { get { return UiTheme.CardBorder; } }
            public override Color MenuItemSelected { get { return UiTheme.Card; } }
            public override Color SeparatorDark { get { return UiTheme.Separator; } }
            public override Color SeparatorLight { get { return UiTheme.Separator; } }
        }
    }

    /// <summary>
    /// Owner-drawn capsule switch. Still a real CheckBox, so keyboard and the layout tests
    /// keep working; the slide between off and on is a 150ms spring tween (light easeOutBack
    /// overshoot) driven by the shared pump, so rapid clicks interpolate from the current
    /// position and always settle on the exact Checked state.
    /// </summary>
    public sealed class ModernCheckBox : CheckBox
    {
        private readonly FloatTween animTween;
        private float anim;      // 0 = off, 1 = on (may overshoot slightly while springing)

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
            animTween = new FloatTween(this, 150f, delegate(float v)
            {
                anim = v;
                if (!IsDisposed) Invalidate();
            }, Easing.SpringSoft);
            animTween.Set(0f);
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            // Before the control has a handle (initial value in an object initializer)
            // this snaps straight to the target so the first paint is already correct.
            animTween.To(Checked ? 1f : 0f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && animTween != null) animTween.Dispose();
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
            SolidBrush kb = UiTheme.GetBrush(knob);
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
        private const float HoverMs = 110f;
        public bool Primary;
        public bool Ghost;
        public float CornerRadius = 6f;
        private bool pressed;
        private float hoverAnim;
        private readonly PressAnimator pressAnimator;
        private readonly FloatTween hoverTween;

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
            pressAnimator = new PressAnimator(this);
            hoverAnim = 0f;
            hoverTween = new FloatTween(this, HoverMs, delegate(float v)
            {
                hoverAnim = v;
                if (!IsDisposed) Invalidate();
            });
            hoverTween.Set(0f);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            if (Enabled) hoverTween.To(1f);
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (pressed) { pressed = false; pressAnimator.Cancel(); }
            hoverTween.To(0f);
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left && Enabled)
            {
                pressed = true;
                pressAnimator.Down();
            }
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            if (pressed)
            {
                pressed = false;
                pressAnimator.Up();
                Invalidate();
            }
            base.OnMouseUp(mevent);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture && pressed)
            {
                pressed = false;
                pressAnimator.Cancel();
                Invalidate();
            }
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            if (pressed)
            {
                pressed = false;
                pressAnimator.Cancel();
                Invalidate();
            }
            base.OnLostFocus(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            if (!Enabled)
            {
                pressed = false;
                pressAnimator.Cancel();
                hoverTween.Set(0f);
            }
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            float scale = pressAnimator.Scale;
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(Width / 2f, Height / 2f);
                g.ScaleTransform(scale, scale);
                g.TranslateTransform(-Width / 2f, -Height / 2f);
                PaintCore(g, r);
            }
            finally
            {
                g.Restore(state);
            }
        }

        private void PaintCore(Graphics g, RectangleF r)
        {
            Color bg, fg, border;
            if (Primary)
            {
                if (!Enabled) bg = Color.FromArgb(52, 60, 77);
                else if (pressed) bg = UiTheme.AccentPressed;
                else bg = UiTheme.Lerp(UiTheme.Accent, UiTheme.AccentHover, hoverAnim);
                fg = Color.White;
                border = Color.Transparent;
            }
            else if (Ghost)
            {
                if (!Enabled) bg = Color.Transparent;
                else if (pressed) bg = Color.FromArgb(30, 255, 255, 255);
                else bg = Color.FromArgb((int)Math.Round(16f * hoverAnim), 255, 255, 255);
                fg = Enabled ? UiTheme.Text : UiTheme.Dim;
                border = UiTheme.CardBorder;
            }
            else
            {
                if (!Enabled) bg = Color.FromArgb(35, 40, 51);
                else if (pressed) bg = UiTheme.ButtonPressed;
                else bg = UiTheme.Lerp(UiTheme.Button, UiTheme.ButtonHover, hoverAnim);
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

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                pressAnimator.Dispose();
                if (hoverTween != null) hoverTween.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Sidebar entry. The rounded selected pill and accent bar belong to the owning
    /// SidebarPanel so they can glide between entries; the button paints that indicator
    /// back into its own opaque surface and adds a short hover fade plus the press scale.
    /// </summary>
    public sealed class NavButton : Button
    {
        private const float HoverMs = 110f;
        private bool selected;
        private bool pressed;
        private float hoverAnim;
        private readonly PressAnimator pressAnimator;
        private readonly FloatTween hoverTween;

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
            pressAnimator = new PressAnimator(this);
            hoverAnim = 0f;
            hoverTween = new FloatTween(this, HoverMs, delegate(float v)
            {
                hoverAnim = v;
                if (!IsDisposed) Invalidate();
            });
            hoverTween.Set(0f);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            if (Enabled) hoverTween.To(1f);
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (pressed) { pressed = false; pressAnimator.Cancel(); }
            hoverTween.To(0f);
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left && Enabled)
            {
                pressed = true;
                pressAnimator.Down();
            }
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            if (pressed)
            {
                pressed = false;
                pressAnimator.Up();
                Invalidate();
            }
            base.OnMouseUp(mevent);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture && pressed)
            {
                pressed = false;
                pressAnimator.Cancel();
                Invalidate();
            }
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            if (pressed) { pressed = false; pressAnimator.Cancel(); }
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }

        protected override void OnEnabledChanged(EventArgs e)
        {
            if (!Enabled)
            {
                pressed = false;
                pressAnimator.Cancel();
                hoverTween.Set(0f);
            }
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            GraphicsState state = g.Save();
            try
            {
                float scale = pressAnimator.Scale;
                g.TranslateTransform(Width / 2f, Height / 2f);
                g.ScaleTransform(scale, scale);
                g.TranslateTransform(-Width / 2f, -Height / 2f);
                SidebarPanel panel = Parent as SidebarPanel;
                if (panel != null) panel.PaintIndicator(g, this);
                if (!selected && hoverAnim > 0.01f)
                {
                    RectangleF pill = new RectangleF(2f, 2f, Math.Max(1f, Width - 4f), Math.Max(1f, Height - 4f));
                    UiTheme.FillRound(g, pill, 8f, Color.FromArgb((int)Math.Round(UiTheme.NavHover.A * hoverAnim), 255, 255, 255));
                }
                Color fg = selected ? UiTheme.Text : UiTheme.Lerp(UiTheme.TextSecondary, UiTheme.Text, hoverAnim);
                TextRenderer.DrawText(g, Text, Font,
                    new Rectangle(26, 0, Math.Max(10, Width - 32), Height), fg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left |
                    TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                if (Focused && ShowFocusCues && Enabled)
                    UiTheme.DrawRound(g, new RectangleF(3f, 2f, Math.Max(1f, Width - 7f), Math.Max(1f, Height - 5f)),
                        7f, UiTheme.TextSecondary, 1f);
            }
            finally
            {
                g.Restore(state);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                pressAnimator.Dispose();
                if (hoverTween != null) hoverTween.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Left navigation surface. It owns the selected pill and its accent bar and glides
    /// them between entries (220ms easeOutBack, about 4% overshoot). Only the union of the
    /// previous and current pill rectangles is invalidated each frame; the nav buttons are
    /// asked to repaint only the part of that strip they overlap, so the sidebar never
    /// repaints as a whole while the indicator moves.
    /// </summary>
    internal sealed class SidebarPanel : Panel
    {
        private const float IndicatorMs = 220f;
        private RectangleF indicator;
        private RectangleF indicatorFrom;
        private RectangleF indicatorTo;
        private bool hasIndicator;
        private bool animating;
        private double startedAt;
        private readonly MethodInvoker frame;

        public SidebarPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            BackColor = UiTheme.Sidebar;
            frame = delegate { Step(); };
        }

        public bool IsAnimating { get { return animating; } }

        /// <summary>Move the selected pill to <paramref name="target"/> in panel coordinates.</summary>
        public void MoveIndicator(Rectangle target, bool animate)
        {
            RectangleF next = target;
            if (next.Width <= 0f || next.Height <= 0f) return;
            if (animating)
            {
                if (Same(indicatorTo, next)) return;
            }
            else if (hasIndicator && Same(indicator, next))
            {
                return;
            }
            RectangleF previous = indicator;
            bool hadPrevious = hasIndicator;
            indicatorFrom = hadPrevious ? indicator : next;
            indicatorTo = next;
            hasIndicator = true;
            if (!animate || !hadPrevious || !IsHandleCreated || !Visible)
            {
                StopAnimation();
                indicator = next;
                InvalidateIndicator(previous, indicator);
                Invalidate();
                return;
            }
            startedAt = AnimationPump.Now;
            animating = true;
            InvalidateIndicator(previous, indicatorTo);
            AnimationPump.Register(this, frame);
        }

        private static bool Same(RectangleF a, RectangleF b)
        {
            return Math.Abs(a.X - b.X) < 0.01f && Math.Abs(a.Y - b.Y) < 0.01f &&
                   Math.Abs(a.Width - b.Width) < 0.01f && Math.Abs(a.Height - b.Height) < 0.01f;
        }

        private void Step()
        {
            if (!animating)
            {
                AnimationPump.Unregister(frame);
                return;
            }
            if (IsDisposed)
            {
                animating = false;
                AnimationPump.Unregister(frame);
                return;
            }
            Form form = FindForm();
            if (!Visible || !IsHandleCreated || (form != null && (!form.Visible || !form.ContainsFocus)))
            {
                RectangleF beforeSnap = indicator;
                animating = false;
                indicator = indicatorTo;
                AnimationPump.Unregister(frame);
                InvalidateIndicator(beforeSnap, indicator);
                Invalidate();
                return;
            }
            double elapsed = AnimationPump.Now - startedAt;
            float t = (float)(elapsed / IndicatorMs);
            RectangleF previous = indicator;
            if (t >= 1f)
            {
                indicator = indicatorTo;
                animating = false;
                AnimationPump.Unregister(frame);
            }
            else
            {
                if (t < 0f) t = 0f;
                indicator = LerpRect(indicatorFrom, indicatorTo, Easing.EaseOutBack(t));
            }
            InvalidateIndicator(previous, indicator);
            Invalidate();
        }

        private static RectangleF LerpRect(RectangleF a, RectangleF b, float t)
        {
            return new RectangleF(
                a.X + (b.X - a.X) * t,
                a.Y + (b.Y - a.Y) * t,
                a.Width + (b.Width - a.Width) * t,
                a.Height + (b.Height - a.Height) * t);
        }

        private void StopAnimation()
        {
            if (!animating) return;
            animating = false;
            AnimationPump.Unregister(frame);
        }

        private void InvalidateIndicator(RectangleF a, RectangleF b)
        {
            if (IsDisposed) return;
            RectangleF union;
            if (a.Width <= 0f || a.Height <= 0f) union = b;
            else if (b.Width <= 0f || b.Height <= 0f) union = a;
            else union = RectangleF.Union(a, b);
            if (union.Width <= 0f || union.Height <= 0f) return;
            Rectangle dirty = Rectangle.Round(union);
            dirty.Inflate(6, 6);
            dirty.Intersect(ClientRectangle);
            if (dirty.Width <= 0 || dirty.Height <= 0) return;
            Invalidate(dirty);
            foreach (Control c in Controls)
            {
                if (c == null || c.IsDisposed || !c.Visible) continue;
                Rectangle local = dirty;
                local.Offset(-c.Left, -c.Top);
                local.Intersect(c.ClientRectangle);
                if (local.Width > 0 && local.Height > 0) c.Invalidate(local);
            }
        }

        /// <summary>Draws the current pill and accent bar translated into a child's surface.</summary>
        public void PaintIndicator(Graphics g, Control child)
        {
            if (!hasIndicator || child == null || indicator.Width <= 0f || indicator.Height <= 0f) return;
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(-child.Left, -child.Top);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                UiTheme.FillRound(g, indicator, 8f, UiTheme.NavActive);
                RectangleF bar = new RectangleF(indicator.X, indicator.Y + (indicator.Height - 18f) / 2f, 3f, 18f);
                UiTheme.FillRound(g, bar, 1.5f, UiTheme.Accent);
            }
            finally
            {
                g.Restore(state);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.FillRectangle(UiTheme.GetBrush(BackColor), ClientRectangle);
            base.OnPaint(e);
            if (!hasIndicator || indicator.Width <= 0f || indicator.Height <= 0f) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            UiTheme.FillRound(g, indicator, 8f, UiTheme.NavActive);
            RectangleF bar = new RectangleF(indicator.X, indicator.Y + (indicator.Height - 18f) / 2f, 3f, 18f);
            UiTheme.FillRound(g, bar, 1.5f, UiTheme.Accent);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) StopAnimation();
            base.Dispose(disposing);
        }
    }

    /// <summary>Rounded card: the corners are painted with the window background so the radius reads cleanly.</summary>
    public class CardPanel : Panel
    {
        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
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
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));
            UiTheme.FillRound(e.Graphics, r, 14f, UiTheme.Card);
            UiTheme.DrawRound(e.Graphics, r, 14f, UiTheme.CardBorder, 1f);
        }
    }

    /// <summary>
    /// Rounded dark input shell (8px) around a borderless TextBox / ComboBox. The border
    /// eases to the accent blue over 110ms on focus and back on blur instead of snapping,
    /// and settles immediately when the window is hidden or inactive.
    /// </summary>
    public sealed class FieldBox : Panel
    {
        public readonly Control Inner;
        private bool focused;
        private float focusAnim;
        private readonly FloatTween focusTween;

        public FieldBox(Control inner)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            BackColor = UiTheme.Card;
            Inner = inner;
            inner.Font = UiTheme.MakeFont(9.75f, FontStyle.Regular);
            inner.BackColor = UiTheme.Field;
            inner.ForeColor = UiTheme.Text;
            TextBox tb = inner as TextBox;
            if (tb != null)
            {
                tb.BorderStyle = BorderStyle.None;
                tb.TextAlign = HorizontalAlignment.Left;
            }
            ComboBox cb = inner as ComboBox;
            if (cb != null)
            {
                cb.FlatStyle = FlatStyle.Flat;
                cb.BackColor = UiTheme.Field;
                cb.ForeColor = UiTheme.Text;
            }
            Height = 32;
            Controls.Add(inner);
            focusAnim = 0f;
            focusTween = new FloatTween(this, 110f, delegate(float v)
            {
                focusAnim = v;
                if (!IsDisposed) Invalidate();
            });
            focusTween.Set(0f);
            inner.Enter += delegate { SetFocused(true); };
            inner.GotFocus += delegate { SetFocused(true); };
            inner.Leave += delegate { SetFocused(false); };
            inner.LostFocus += delegate { SetFocused(false); };
            Click += delegate { if (inner.CanFocus) inner.Focus(); };
            MouseDown += delegate { if (inner.CanFocus) inner.Focus(); };
            EnabledChanged += delegate { ApplyFocusAnimation(); };
        }

        private void SetFocused(bool value)
        {
            if (focused == value) return;
            focused = value;
            ApplyFocusAnimation();
            Invalidate();
        }

        private void ApplyFocusAnimation()
        {
            float target = focused && Enabled ? 1f : 0f;
            if (IsHandleCreated && Visible) focusTween.To(target);
            else focusTween.Set(target);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (Inner == null) return;
            int h;
            ComboBox combo = Inner as ComboBox;
            if (combo != null) h = combo.PreferredHeight;
            else if (Inner is TextBox) h = ((TextBox)Inner).PreferredHeight;
            else h = Height - 8;
            if (h > Height - 4) h = Height - 4;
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
            UiTheme.FillRound(g, r, 8f, UiTheme.Field);
            Color border = UiTheme.Lerp(UiTheme.FieldBorder, UiTheme.Accent, focusAnim);
            UiTheme.DrawRound(g, r, 8f, border, 1f + 0.5f * focusAnim);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && focusTween != null) focusTween.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>A modern flat dropdown: rounded shell (8px), hover highlight, no arrow glyph.</summary>
    public sealed class ModernComboBox : Control
    {
        private readonly List<string> items = new List<string>();
        private int selected = -1;
        private bool hover;
        private float hoverAnim;
        private float focusAnim;
        private readonly FloatTween hoverTween;
        private readonly FloatTween focusTween;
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
            Height = 32;
            TabStop = true;
            AccessibleRole = AccessibleRole.ComboBox;
            hoverAnim = 0f;
            focusAnim = 0f;
            hoverTween = new FloatTween(this, 110f, delegate(float v)
            {
                hoverAnim = v;
                if (!IsDisposed) Invalidate();
            });
            focusTween = new FloatTween(this, 110f, delegate(float v)
            {
                focusAnim = v;
                if (!IsDisposed) Invalidate();
            });
            hoverTween.Set(0f);
            focusTween.Set(0f);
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
            if (disposing)
            {
                if (hoverTween != null) hoverTween.Dispose();
                if (focusTween != null) focusTween.Dispose();
                ClosePopup();
            }
            base.Dispose(disposing);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled) ClosePopup();
            ApplyHoverAnimation();
            ApplyFocusAnimation();
            Invalidate();
        }

        private void ApplyHoverAnimation()
        {
            float target = Enabled && hover ? 1f : 0f;
            if (IsHandleCreated && Visible) hoverTween.To(target);
            else hoverTween.Set(target);
        }

        private void ApplyFocusAnimation()
        {
            float target = Enabled && Focused ? 1f : 0f;
            if (IsHandleCreated && Visible) focusTween.To(target);
            else focusTween.Set(target);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); ApplyFocusAnimation(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); ApplyFocusAnimation(); }

        protected override void OnMouseEnter(EventArgs e) { hover = true; ApplyHoverAnimation(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; ApplyHoverAnimation(); base.OnMouseLeave(e); }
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
            Color fill = Enabled ? UiTheme.Lerp(UiTheme.Field, UiTheme.ButtonHover, hoverAnim) : UiTheme.Field;
            UiTheme.FillRound(g, r, 8f, fill);
            Color border = UiTheme.Lerp(UiTheme.FieldBorder, UiTheme.Accent, focusAnim);
            UiTheme.DrawRound(g, r, 8f, border, 1f + 0.5f * focusAnim);
            string text = SelectedText;
            Rectangle textRect = new Rectangle(10, 0, Math.Max(4, Width - 20), Height);
            TextRenderer.DrawText(g, text, Font, textRect, Enabled ? UiTheme.Text : UiTheme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        private sealed class DropRow : Control
        {
            private const float HoverMs = 110f;
            private readonly string text;
            private readonly bool active;
            private float hoverAnim;
            private readonly FloatTween hoverTween;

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
                hoverAnim = 0f;
                hoverTween = new FloatTween(this, HoverMs, delegate(float v)
                {
                    hoverAnim = v;
                    if (!IsDisposed) Invalidate();
                });
                hoverTween.Set(0f);
            }

            protected override void OnMouseEnter(EventArgs e) { hoverTween.To(1f); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hoverTween.To(0f); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(UiTheme.Card);
                if (active)
                {
                    UiTheme.FillRound(g, new RectangleF(2f, 2f, Width - 4f, Height - 4f), 6f, UiTheme.ButtonHover);
                    UiTheme.FillRound(g, new RectangleF(4f, 6f, 3f, Height - 12f), 1.5f, UiTheme.Accent);
                }
                else if (hoverAnim > 0.01f)
                {
                    UiTheme.FillRound(g, new RectangleF(2f, 2f, Width - 4f, Height - 4f), 6f,
                        Color.FromArgb((int)Math.Round(UiTheme.NavHover.A * hoverAnim), 255, 255, 255));
                }
                Color fg = active ? UiTheme.Text : UiTheme.Lerp(UiTheme.TextSecondary, UiTheme.Text, hoverAnim);
                TextRenderer.DrawText(g, text, Font, new Rectangle(14, 0, Width - 20, Height), fg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && hoverTween != null) hoverTween.Dispose();
                base.Dispose(disposing);
            }
        }
    }

    /// <summary>
    /// Auto-scrolling panel with a fully self-drawn scrollbar. AutoScroll stays off and the
    /// whole content lives in one ContentHost translated by -scrollOffset, so a drag never
    /// reflows the cards. The thumb is painted in the right strip and the native chrome can
    /// never flash back; its hover color eases over 110ms. Dragging stays 1:1 with the
    /// mouse (no easing or delay).
    /// </summary>
    internal sealed class ThemedScrollPanel : Panel
    {
        private const int ThumbThickness = 6;   // drawn thumb width
        private const int TrackWidth = 10;      // reserved right strip the thumb lives in
        private const int TrackPad = 3;
        private const int ThumbMin = 24;
        private const int BottomPad = 14;       // trailing space after the last card
        private const float ThumbHoverMs = 110f;
        private const float PageFadeMs = 180f;
        private const float PageFadeStart = 0.20f;  // first frame already shows the page, never blank
        private const int PageRisePx = 10;

        private readonly ContentHost contentHost;
        private readonly FloatTween thumbHotTween;
        private int scrollOffset;
        private float thumbHotAnim;
        private bool thumbHot;
        private bool thumbDragging;
        private int dragStartY;
        private int dragStartOffset;

        // Page switch transition: one snapshot of the freshly built page is faded and risen
        // over 180ms, so the per-frame repaint cost stays a single constant blit instead of
        // repainting every label on a text-heavy page.
        private FloatTween pageTween;
        private Bitmap pageSnapshot;
        private ImageAttributes pageAttrs;
        private ColorMatrix pageMatrix;
        private float pageAlpha;
        private int pageOffset;
        private bool pageTransitioning;

        public ThemedScrollPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;

            // One fixed host holds every card at its logical position; scrolling only moves
            // this single container, so MouseMove never reflows the individual cards.
            // Created before the AutoScroll toggle below, because toggling scroll state
            // triggers a layout pass that dereferences contentHost.
            contentHost = new ContentHost
            {
                AutoScroll = false,
                BackColor = UiTheme.Bg,
                Dock = DockStyle.None,
                Location = Point.Empty,
                Size = new Size(0, 0)
            };
            Controls.Add(contentHost);

            AutoScroll = false;
            BackColor = UiTheme.Bg;

            thumbHotAnim = 0f;
            thumbHotTween = new FloatTween(this, ThumbHoverMs, delegate(float v)
            {
                thumbHotAnim = v;
                if (!IsDisposed) InvalidateThumb();
            });
            thumbHotTween.Set(0f);
        }

        public Panel Content { get { return contentHost; } }
        public int ScrollOffset { get { return scrollOffset; } }

        private sealed class ContentHost : Panel
        {
            public ContentHost()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.OptimizedDoubleBuffer, true);
                DoubleBuffered = true;
            }
        }

        private int ContentHeight()
        {
            if (contentHost == null) return 0;
            int bottom = 0;
            foreach (Control c in contentHost.Controls)
            {
                if (c == null || c.IsDisposed) continue;
                // While a page transition has contentHost hidden, its children report
                // Visible == false through their parent chain; the logical height must
                // still come from the cards so the scrollbar geometry never collapses.
                if (!pageTransitioning && !c.Visible) continue;
                bottom = Math.Max(bottom, c.Bottom);
            }
            return bottom + BottomPad;
        }

        private int MaxScroll()
        {
            return Math.Max(0, ContentHeight() - ClientSize.Height);
        }

        public void ScrollTo(int pos)
        {
            // Any scroll input ends the page fade immediately so the drag / wheel stays 1:1.
            if (pageTransitioning) FinishPageTransition();
            int max = MaxScroll();
            if (pos < 0) pos = 0;
            if (pos > max) pos = max;
            scrollOffset = pos;
            ApplyScrollPosition();
        }

        private void ApplyScrollPosition()
        {
            contentHost.Top = -scrollOffset;
            Invalidate();
        }

        /// <summary>Full viewport repaint for whole-content moves (page slide); never called while dragging.</summary>
        public void InvalidateViewport()
        {
            if (IsDisposed) return;
            Invalidate();
            if (contentHost != null && !contentHost.IsDisposed) contentHost.Invalidate();
        }

        // ------------------------------------------------------------ page transition

        /// <summary>
        /// Starts the 180ms page switch transition: the freshly built page is captured once
        /// into a viewport-sized snapshot, the real controls are hidden, and each animation
        /// frame only blits that snapshot with a fading alpha and a small upward offset.
        /// At the final frame the real controls come back at the exact scroll position, so a
        /// text-heavy page costs one constant-size blit per frame instead of repainting its
        /// whole label tree. The scrollbar is never covered: the snapshot stops at the
        /// content width.
        /// </summary>
        public void BeginPageTransition()
        {
            if (IsDisposed || contentHost == null) return;
            CancelPageTransition();
            if (!IsHandleCreated || !Visible) return;
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0 || contentHost.Width <= 0) return;
            Form form = FindForm();
            if (form != null && (!form.Visible || !form.ContainsFocus)) return;

            int viewW = contentHost.Width;
            int viewH = Math.Min(contentHost.Height, ClientSize.Height);
            if (viewH <= 0) return;
            Bitmap snapshot = null;
            try
            {
                snapshot = new Bitmap(viewW, viewH, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(snapshot))
                {
                    g.Clear(UiTheme.Bg);
                }
                contentHost.DrawToBitmap(snapshot, new Rectangle(0, 0, viewW, viewH));
            }
            catch
            {
                if (snapshot != null) snapshot.Dispose();
                return;
            }

            pageSnapshot = snapshot;
            pageAttrs = new ImageAttributes();
            pageTransitioning = true;
            pageAlpha = PageFadeStart;
            pageOffset = PageRisePx;
            contentHost.Visible = false;
            if (pageTween == null)
                pageTween = new FloatTween(this, PageFadeMs, ApplyPageTransition);
            pageTween.Set(0f);
            pageTween.To(1f);
            Invalidate();
        }

        /// <summary>Ends any in-flight page transition immediately, before the page is rebuilt.</summary>
        public void CancelPageTransition()
        {
            if (pageTween != null) pageTween.Stop();
            pageTransitioning = false;
            if (contentHost != null && !contentHost.IsDisposed) contentHost.Visible = true;
            DisposePageSnapshot();
        }

        private void ApplyPageTransition(float v)
        {
            if (IsDisposed) return;
            if (v >= 1f)
            {
                FinishPageTransition();
                return;
            }
            if (v < 0f) v = 0f;
            pageAlpha = PageFadeStart + (1f - PageFadeStart) * v;
            pageOffset = (int)Math.Round(PageRisePx * (1f - v));
            Invalidate();
        }

        private void FinishPageTransition()
        {
            pageTransitioning = false;
            if (pageTween != null) pageTween.Stop();
            if (contentHost != null && !contentHost.IsDisposed) contentHost.Visible = true;
            DisposePageSnapshot();
            if (!IsDisposed) Invalidate();
        }

        private void DisposePageSnapshot()
        {
            if (pageAttrs != null)
            {
                pageAttrs.Dispose();
                pageAttrs = null;
            }
            if (pageSnapshot != null)
            {
                pageSnapshot.Dispose();
                pageSnapshot = null;
            }
        }

        private void LayoutContent()
        {
            if (contentHost == null) return;
            int width = Math.Max(0, ClientSize.Width - TrackWidth);
            int height = ContentHeight();
            bool sizeChanged = contentHost.Width != width || contentHost.Height != height;
            // A real resize (or a page rebuild) invalidates the snapshot geometry; end the
            // fade so the real controls are laid out and painted at the new size right away.
            // Layout passes caused by toggling contentHost.Visible during the transition do
            // not change the size and must leave the fade running.
            if (sizeChanged && pageTransitioning) FinishPageTransition();
            if (sizeChanged) contentHost.Size = new Size(width, height);
            int max = MaxScroll();
            if (scrollOffset < 0) scrollOffset = 0;
            else if (scrollOffset > max) scrollOffset = max;
            ApplyScrollPosition();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            LayoutContent();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            LayoutContent();
        }

        private RectangleF ThumbRect()
        {
            int viewport = ClientSize.Height;
            int content = ContentHeight();
            int maxScroll = content - viewport;
            if (maxScroll <= 0) return RectangleF.Empty;

            Rectangle strip = new Rectangle(ClientSize.Width - TrackWidth, 0, TrackWidth, viewport);
            int trackLen = Math.Max(1, strip.Height - TrackPad * 2);

            float thumbLen = trackLen * (float)viewport / content;
            if (thumbLen < ThumbMin) thumbLen = ThumbMin;
            if (thumbLen > trackLen) thumbLen = trackLen;

            float frac = (float)scrollOffset / maxScroll;
            float thumbTop = strip.Top + TrackPad + frac * (trackLen - thumbLen);

            float x = strip.X + (strip.Width - ThumbThickness) / 2f;
            return new RectangleF(x, thumbTop, ThumbThickness, thumbLen);
        }

        private void InvalidateThumb()
        {
            if (IsDisposed) return;
            RectangleF thumb = ThumbRect();
            if (thumb.Width <= 0f || thumb.Height <= 0f) return;
            Rectangle dirty = Rectangle.Round(thumb);
            dirty.Inflate(4, 4);
            dirty.Intersect(ClientRectangle);
            if (dirty.Width > 0 && dirty.Height > 0) Invalidate(dirty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            if (pageTransitioning && pageSnapshot != null && pageAttrs != null)
                PaintPageSnapshot(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF thumb = ThumbRect();
            if (thumb.Width <= 0 || thumb.Height <= 0) return;
            Color thumbColor = UiTheme.Lerp(UiTheme.ScrollThumb, UiTheme.ScrollThumbHover, thumbHotAnim);
            UiTheme.FillRound(g, thumb, ThumbThickness / 2f, thumbColor);
            if (thumbHotAnim > 0.01f)
                UiTheme.DrawRound(g, thumb, ThumbThickness / 2f,
                    Color.FromArgb((int)Math.Round(255f * thumbHotAnim), UiTheme.Accent.R, UiTheme.Accent.G, UiTheme.Accent.B), 1f);
        }

        /// <summary>Blits the cached page snapshot for the current fade/rise frame.</summary>
        private void PaintPageSnapshot(Graphics g)
        {
            int w = pageSnapshot.Width;
            int h = pageSnapshot.Height;
            int destY = pageOffset;
            int destH = Math.Min(h, ClientSize.Height - destY);
            if (destH <= 0 || w <= 0) return;
            if (pageMatrix == null) pageMatrix = new ColorMatrix();
            pageMatrix.Matrix33 = pageAlpha;
            pageAttrs.SetColorMatrix(pageMatrix);
            g.DrawImage(pageSnapshot, new Rectangle(0, destY, w, destH),
                0, 0, w, destH, GraphicsUnit.Pixel, pageAttrs);
        }

        private bool IsOverThumb(Point client)
        {
            RectangleF thumb = ThumbRect();
            if (thumb.Width <= 0 || thumb.Height <= 0) return false;
            thumb.Inflate(3f, 3f);
            return thumb.Contains(client.X, client.Y);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollTo(scrollOffset - e.Delta / 3);
            HandledMouseEventArgs handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (thumbDragging)
            {
                DragThumb(e.Y);
                return;
            }
            bool hot = IsOverThumb(e.Location);
            if (hot != thumbHot)
            {
                thumbHot = hot;
                Cursor = hot ? Cursors.Hand : Cursors.Default;
                SetThumbHotAnimation(hot);
            }
        }

        private void SetThumbHotAnimation(bool hot)
        {
            float target = hot ? 1f : 0f;
            if (IsHandleCreated && Visible) thumbHotTween.To(target);
            else thumbHotTween.Set(target);
            InvalidateThumb();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            // A click on the page area during the 180ms fade ends the fade at once, so the
            // page is never left ignoring input for the rest of the transition.
            if (pageTransitioning) FinishPageTransition();
            if (IsOverThumb(e.Location))
            {
                thumbDragging = true;
                dragStartY = e.Y;
                dragStartOffset = scrollOffset;
                Capture = true;
            }
            else if (e.X >= ClientSize.Width - TrackWidth)
            {
                JumpTo(e.Y);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (thumbDragging)
            {
                thumbDragging = false;
                Capture = false;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!thumbDragging && thumbHot)
            {
                thumbHot = false;
                SetThumbHotAnimation(false);
            }
        }

        private void DragThumb(int y)
        {
            int max = MaxScroll();
            if (max <= 0) return;
            Rectangle strip = new Rectangle(ClientSize.Width - TrackWidth, 0, TrackWidth, ClientSize.Height);
            int trackLen = Math.Max(1, strip.Height - TrackPad * 2);
            float thumbLen = Math.Min(Math.Max(ThumbMin, trackLen * (float)ClientSize.Height / ContentHeight()), trackLen);
            float span = trackLen - thumbLen;
            if (span <= 0f) return;
            int delta = y - dragStartY;
            ScrollTo(dragStartOffset + (int)Math.Round(delta * max / span));
        }

        private void JumpTo(int y)
        {
            int max = MaxScroll();
            if (max <= 0) return;
            Rectangle strip = new Rectangle(ClientSize.Width - TrackWidth, 0, TrackWidth, ClientSize.Height);
            int trackLen = Math.Max(1, strip.Height - TrackPad * 2);
            float thumbLen = Math.Min(Math.Max(ThumbMin, trackLen * (float)ClientSize.Height / ContentHeight()), trackLen);
            float span = trackLen - thumbLen;
            if (span <= 0f) return;
            float frac = (y - strip.Top - TrackPad - thumbLen / 2f) / span;
            if (frac < 0f) frac = 0f;
            if (frac > 1f) frac = 1f;
            ScrollTo((int)Math.Round(frac * max));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (thumbHotTween != null) thumbHotTween.Dispose();
                if (pageTween != null) pageTween.Dispose();
                DisposePageSnapshot();
            }
            base.Dispose(disposing);
        }
    }
}
