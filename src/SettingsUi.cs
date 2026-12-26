using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LaneReader
{
    /// <summary>
    /// Shared palette and drawing helpers for the settings window. Strict two-surface
    /// dark theme: #121212 window, #1C1C1E sidebar/fields, #2A2A2A cards, white primary
    /// text, #A0A0A0 secondary text and one single tech-blue accent #0A84FF. No other
    /// saturated colour is allowed anywhere in the UI.
    /// </summary>
    internal static class UiTheme
    {
        // Surfaces
        public static readonly Color Bg = Color.FromArgb(18, 18, 18);              // #121212 window
        public static readonly Color Sidebar = Color.FromArgb(28, 28, 30);         // #1C1C1E left nav
        public static readonly Color Card = Color.FromArgb(42, 42, 42);            // #2A2A2A card
        public static readonly Color CardBorder = Color.FromArgb(58, 58, 60);      // #3A3A3C card border
        public static readonly Color Field = Color.FromArgb(28, 28, 30);           // #1C1C1E input background
        public static readonly Color FieldBorder = Color.FromArgb(46, 46, 50);     // #2E2E32 input border / off track
        public static readonly Color Separator = Color.FromArgb(58, 58, 60);
        public static readonly Color KeyBadge = Color.FromArgb(31, 31, 34);

        // Accent
        public static readonly Color Accent = Color.FromArgb(10, 132, 255);        // #0A84FF on / primary
        public static readonly Color AccentHover = Color.FromArgb(42, 150, 255);
        public static readonly Color AccentPressed = Color.FromArgb(7, 108, 207);

        // Text
        public static readonly Color Text = Color.FromArgb(255, 255, 255);         // #FFFFFF primary
        public static readonly Color TextSecondary = Color.FromArgb(160, 160, 160);// #A0A0A0 secondary
        public static readonly Color Muted = Color.FromArgb(160, 160, 160);        // #A0A0A0 description
        public static readonly Color Dim = Color.FromArgb(110, 110, 114);          // disabled

        // Navigation / controls
        public static readonly Color NavActive = Color.FromArgb(26, 255, 255, 255);    // rgba(255,255,255,0.10)
        public static readonly Color NavHover = Color.FromArgb(15, 255, 255, 255);
        public static readonly Color Button = Color.FromArgb(58, 58, 60);              // #3A3A3C
        public static readonly Color ButtonHover = Color.FromArgb(69, 69, 72);
        public static readonly Color ButtonPressed = Color.FromArgb(48, 48, 50);
        public static readonly Color SwitchOff = Color.FromArgb(58, 58, 60);           // #3A3A3C  off switch track
        public static readonly Color SwitchKnobOff = Color.FromArgb(160, 160, 160);
        public static readonly Color ScrollThumb = Color.FromArgb(58, 58, 60);          // #3A3A3C thumb
        public static readonly Color ScrollThumbHover = Color.FromArgb(74, 74, 78);     // #4A4A4E hover thumb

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
        /// +4.8% and briefly dips to -1.6%, keeping the card bounce subtle.
        /// </summary>
        public static float EaseOutBack(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            const float c1 = 1.45f;
            float u = t - 1f;
            return 1f + (c1 + 1f) * u * u * u + c1 * u * u;
        }
    }

    /// <summary>
    /// High-frequency animation driver. A single background thread waits with 1ms
    /// resolution (timeBeginPeriod) and posts one UI-thread tick at a time while at least
    /// one subscriber is registered. Subscribers compute their progress from a Stopwatch,
    /// never from a per-tick increment, so a delayed message loop can never accumulate
    /// lag. Application.Idle is not used: it only fires a few times after the queue
    /// drains and cannot drive a smooth 300ms transition.
    /// </summary>
    internal static class AnimationPump
    {
        private static readonly object Sync = new object();
        private static readonly List<MethodInvoker> Frames = new List<MethodInvoker>();
        private static Control host;
        private static System.Threading.Thread thread;
        private static int pending;

        [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
        private static extern uint TimeBeginPeriod(uint period);
        [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
        private static extern uint TimeEndPeriod(uint period);

        public static void Register(Control owner, MethodInvoker frame)
        {
            lock (Sync)
            {
                if (Frames.Contains(frame)) return;
                Frames.Add(frame);
                if (thread == null)
                {
                    host = owner;
                    thread = new System.Threading.Thread(Loop)
                    {
                        IsBackground = true,
                        Name = "LaneReader animation pump"
                    };
                    thread.Start();
                }
            }
        }

        public static void Unregister(MethodInvoker frame)
        {
            System.Threading.Thread joined = null;
            lock (Sync)
            {
                Frames.Remove(frame);
                if (Frames.Count == 0)
                {
                    joined = thread;
                    thread = null;
                    host = null;
                }
            }
            if (joined != null)
            {
                try { joined.Join(200); } catch { }
            }
        }

        private static void Loop()
        {
            TimeBeginPeriod(1);
            try
            {
                while (true)
                {
                    Control owner;
                    lock (Sync)
                    {
                        if (thread == null) return;
                        owner = host;
                    }
                    if (owner == null || owner.IsDisposed || !owner.IsHandleCreated)
                    {
                        lock (Sync) { thread = null; Frames.Clear(); host = null; }
                        return;
                    }
                    if (System.Threading.Interlocked.CompareExchange(ref pending, 1, 0) == 0)
                    {
                        try
                        {
                            owner.BeginInvoke((MethodInvoker)delegate { Tick(); });
                        }
                        catch (InvalidOperationException)
                        {
                            lock (Sync) { thread = null; Frames.Clear(); host = null; }
                            System.Threading.Interlocked.Exchange(ref pending, 0);
                            return;
                        }
                    }
                    System.Threading.Thread.Sleep(1);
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
            MethodInvoker[] copy;
            lock (Sync) copy = Frames.ToArray();
            foreach (MethodInvoker frame in copy)
            {
                try { frame(); }
                catch { }
            }
        }
    }

    /// <summary>
    /// 16ms press-scale animator shared by every button. MouseDown snaps to 0.96 and the
    /// release eases back to 1.0 over ~120ms. It only mutates one float per frame and
    /// invalidates; no controls are created or destroyed during the animation.
    /// </summary>
    internal sealed class PressAnimator
    {
        private readonly Control owner;
        private readonly Timer timer;
        private float scale = 1f;
        private float start;
        private long startedAt;
        private bool releasing;

        public PressAnimator(Control control)
        {
            owner = control;
            timer = new Timer { Interval = 16 };
            timer.Tick += delegate { Step(); };
        }

        public float Scale { get { return scale; } }

        public void Down()
        {
            releasing = false;
            timer.Stop();
            scale = 0.96f;
            owner.Invalidate();
        }

        public void Up()
        {
            start = scale;
            startedAt = Environment.TickCount;
            releasing = true;
            timer.Start();
        }

        public void Dispose()
        {
            timer.Stop();
            timer.Dispose();
        }

        private void Step()
        {
            if (!releasing)
            {
                timer.Stop();
                return;
            }
            float t = (Environment.TickCount - startedAt) / 120f;
            if (t >= 1f)
            {
                t = 1f;
                releasing = false;
                timer.Stop();
            }
            scale = start + (1f - start) * Easing.EaseOutCubic(t);
            owner.Invalidate();
        }
    }

    /// <summary>
    /// Full-client overlay that paints the shared-container page transition. It sits on
    /// top of the settings form, is transparent to mouse input (clicks keep working on
    /// the real controls) and paints the whole client every frame, so no intermediate
    /// state can ever flash through.
    /// </summary>
    internal sealed class TransitionLayer : Control
    {
        private Bitmap baseFrame;
        private Bitmap newFrame;
        private Rectangle fromRect;
        private Rectangle toRect;
        private Rectangle newSrc;
        private float progress;
        private float fromRadius = 8f;
        private float toRadius = 14f;
        private bool active;
        private Rectangle lastContainer = Rectangle.Empty;

        /// <summary>
        /// Raised on left mouse down while a transition is active. The layer absorbs all
        /// input while it covers the client, so the form routes nav clicks through this
        /// event instead of letting the covered control tree repaint under the mouse.
        /// </summary>
        public event Action<Point> MouseClicked;

        public TransitionLayer()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            BackColor = UiTheme.Bg;
            Visible = false;
            TabStop = false;
            Cursor = Cursors.Default;
        }

        public bool Active { get { return active; } }

        public void Begin(Bitmap baseImage, Bitmap newImage,
            Rectangle from, Rectangle to, float startRadius, float endRadius)
        {
            DisposeFrames();
            baseFrame = baseImage;
            newFrame = newImage;
            newSrc = newImage != null
                ? new Rectangle(0, 0, newImage.Width, newImage.Height)
                : Rectangle.Empty;
            fromRect = from;
            toRect = to;
            fromRadius = startRadius;
            toRadius = endRadius;
            progress = 0f;
            active = true;
            Visible = true;
            BringToFront();
            lastContainer = Rectangle.Empty;
            Invalidate();
            Update();
        }

        public void SetProgress(float value)
        {
            progress = value;
            InvalidateDirtyRegion();
        }

        public void SetFrame(Bitmap image)
        {
            if (newFrame != null) newFrame.Dispose();
            newFrame = image;
            newSrc = image != null
                ? new Rectangle(0, 0, image.Width, image.Height)
                : Rectangle.Empty;
            InvalidateDirtyRegion();
        }

        /// <summary>
        /// The destination rectangle can change after the new page is laid out (a vertical
        /// scrollbar appearing or disappearing changes the content panel's client width).
        /// The container must finish on the FINAL client rectangle, never the one measured
        /// while the previous page still had its own scrollbar.
        /// </summary>
        public void SetDestRect(Rectangle rect)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            toRect = rect;
            Invalidate();
        }

        /// <summary>
        /// Swaps both snapshots in place (window resized mid-transition). The real tree
        /// below is laid out to its final size first, so the refreshed snapshots match
        /// what the final frame must look like.
        /// </summary>
        public void ReplaceFrames(Bitmap baseImage, Bitmap newImage)
        {
            DisposeFrames();
            baseFrame = baseImage;
            newFrame = newImage;
            newSrc = newImage != null
                ? new Rectangle(0, 0, newImage.Width, newImage.Height)
                : Rectangle.Empty;
            Invalidate();
        }

        public void Finish()
        {
            active = false;
            Visible = false;
            DisposeFrames();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!active || e.Button != MouseButtons.Left || MouseClicked == null) return;
            MouseClicked(new Point(e.X, e.Y));
        }

        /// <summary>
        /// Invalidates only the band touched by the moving container (previous rectangle
        /// union current rectangle). Everything outside keeps its already-painted pixels:
        /// with AllPaintingInWmPaint there is no background erase, so no flash and no
        /// full-client repaint per frame.
        /// </summary>
        private void InvalidateDirtyRegion()
        {
            if (!IsHandleCreated)
            {
                Invalidate();
                return;
            }
            Rectangle current = Rectangle.Round(ContainerRect());
            current.Inflate(6, 6);
            Rectangle region = lastContainer.IsEmpty
                ? current
                : Rectangle.Union(lastContainer, current);
            lastContainer = current;
            Invalidate(region);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintCore(e.Graphics, ClientSize.Width, ClientSize.Height);
        }

        /// <summary>Renders the current transition frame into a fresh bitmap (interrupt restart).</summary>
        public Bitmap CaptureComposite(int w, int h)
        {
            Bitmap bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
                PaintCore(g, w, h);
            return bmp;
        }

        /// <summary>
        /// Interrupt restart: paint the in-flight container onto a FRESH snapshot of the
        /// real control tree. The chrome (nav selection, page title) is current, while
        /// the moving container keeps its exact position - no stale frame and no jump.
        /// </summary>
        public Bitmap CaptureCompositeOn(Bitmap freshBase)
        {
            if (freshBase == null) return null;
            using (Graphics g = Graphics.FromImage(freshBase))
                DrawContainer(g);
            return freshBase;
        }

        private void PaintCore(Graphics g, int w, int h)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Default PixelOffsetMode (Half) lets a 1:1 DrawImage bleed a few pixels
            // outside the destination rectangle; the final handoff blit must land on the
            // exact pixels or the container's edge smears over the neighbouring chrome.
            g.PixelOffsetMode = PixelOffsetMode.None;
            // Fill respects the update-region clip: partial repaints never wipe the
            // retained pixels outside the invalidated band.
            using (SolidBrush bg = new SolidBrush(UiTheme.Bg))
                g.FillRectangle(bg, 0, 0, w, h);
            if (baseFrame == null) return;
            // The base frame is exactly the client area; when the layer was resized while
            // the scrollbar strip is excluded, the extra columns are simply clipped away.
            // DrawImageUnscaled keeps the original pixels: scaling 900 -> 883 would shift
            // every glyph by a sub-pixel amount and smear the handoff.
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(baseFrame, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;
            DrawContainer(g);
        }

        private void DrawContainer(Graphics g)
        {
            if (!active || newFrame == null || fromRect.Width <= 0 || toRect.Width <= 0) return;
            float eased = Easing.EaseOutCubic(progress);
            RectangleF rect = ContainerRect();
            float radius = fromRadius + (toRadius - fromRadius) * eased;

            // The old page is already visible underneath (base frame), so the crossfade
            // only needs the new page drawn into the moving container with the eased
            // alpha. The scaled old-page copy was pure double work: it cost a second
            // colour-matrix blit per frame without changing what the eye sees.
            if (eased >= 0.995f)
            {
                // Final frame: an exact 1:1, unclipped blit of the real target page into
                // the true content rectangle. No rounded clip, no border, no scaling, so
                // this frame is pixel-identical to the control tree that takes over.
                Rectangle dest = Rectangle.Round(rect);
                g.PixelOffsetMode = PixelOffsetMode.None;
                g.DrawImageUnscaled(newFrame, dest.X, dest.Y);
                return;
            }
            DrawFitted(g, newFrame, newSrc, rect, eased, radius);
            if (eased < 0.98f)
            {
                using (GraphicsPath gp = UiTheme.RoundPath(rect, radius))
                using (Pen border = new Pen(Color.FromArgb(90, 160, 160, 160), 1f))
                    g.DrawPath(border, gp);
            }
        }

        private RectangleF ContainerRect()
        {
            RectangleF rect = LerpRect(fromRect, toRect, Easing.EaseOutCubic(progress));
            if (rect.Width < 1f) rect.Width = 1f;
            if (rect.Height < 1f) rect.Height = 1f;
            return rect;
        }

        private static void DrawFitted(Graphics g, Bitmap image, Rectangle src, RectangleF dest, float alpha, float radius)
        {
            if (image == null || alpha <= 0.004f) return;
            GraphicsState state = g.Save();
            try
            {
                using (GraphicsPath gp = UiTheme.RoundPath(dest, radius))
                {
                    g.SetClip(gp, CombineMode.Intersect);
                    Rectangle d = Rectangle.Round(dest);
                    if (alpha >= 0.995f)
                    {
                        g.DrawImage(image, d, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel);
                        return;
                    }
                    using (ImageAttributes attrs = new ImageAttributes())
                    {
                        ColorMatrix matrix = new ColorMatrix();
                        matrix.Matrix33 = Math.Max(0f, Math.Min(1f, alpha));
                        attrs.SetColorMatrix(matrix);
                        g.DrawImage(image, d, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, attrs);
                    }
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        private static RectangleF LerpRect(Rectangle a, Rectangle b, float t)
        {
            float x = a.X + (b.X - a.X) * t;
            float y = a.Y + (b.Y - a.Y) * t;
            float w = a.Width + (b.Width - a.Width) * t;
            float h = a.Height + (b.Height - a.Height) * t;
            return new RectangleF(x, y, w, h);
        }

        private void DisposeFrames()
        {
            if (baseFrame != null) { baseFrame.Dispose(); baseFrame = null; }
            if (newFrame != null) { newFrame.Dispose(); newFrame = null; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeFrames();
            base.Dispose(disposing);
        }
    }

    /// <summary>Dark rounded card with a clickable header strip that collapses the body.</summary>
    public sealed class CollapsibleCard : CardPanel
    {
        public const int HeaderHeight = 40;
        private const int CollapseMs = 220;
        private readonly Stopwatch animClock = new Stopwatch();
        private readonly MethodInvoker animFrame;
        private float progress;      // 0 expanded .. 1 collapsed
        private int target;          // 0 expanded .. 1 collapsed
        private float fromProgress;
        private bool pumpRegistered;
        private int fullHeight;
        private bool hover;
        private bool pressed;
        private string title = "";

        public CollapsibleCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            animFrame = delegate { OnAnimFrame(); };
        }

        public string Title
        {
            get { return title; }
            set { title = value ?? ""; Invalidate(); }
        }

        public int FullHeight
        {
            get { return fullHeight; }
            set { fullHeight = value; }
        }

        public bool IsCollapsed { get { return target == 1; } }

        public void SetCollapsed(bool collapsed, bool animate)
        {
            target = collapsed ? 1 : 0;
            if (!animate)
            {
                progress = target;
                ApplyHeight();
                Invalidate();
                return;
            }
            fromProgress = progress;
            animClock.Restart();
            if (!pumpRegistered)
            {
                pumpRegistered = true;
                AnimationPump.Register(this, animFrame);
            }
        }

        /// <summary>
        /// Pump-driven frame: progress comes from the real elapsed time of a Stopwatch,
        /// never from a fixed per-tick increment, so a delayed message loop cannot make
        /// the animation stutter or lag behind.
        /// </summary>
        private void OnAnimFrame()
        {
            if (IsDisposed || !pumpRegistered)
            {
                Unregister();
                return;
            }
            float t = animClock.ElapsedMilliseconds / (float)CollapseMs;
            if (t >= 1f)
            {
                t = 1f;
                Unregister();
            }
            progress = fromProgress + (target - fromProgress) * t;
            ApplyHeight();
            Invalidate();
        }

        private void Unregister()
        {
            if (pumpRegistered)
            {
                pumpRegistered = false;
                AnimationPump.Unregister(animFrame);
            }
        }

        private void ApplyHeight()
        {
            int maxContent = Math.Max(0, fullHeight - HeaderHeight);
            float factor = 1f - Easing.EaseOutBack(progress);
            if (factor < 0f) factor = 0f;
            if (factor > 1f) factor = 1f;
            int h = HeaderHeight + (int)Math.Round(maxContent * factor);
            if (h != Height) Height = h;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool over = e.Y < HeaderHeight;
            if (over != hover) { hover = over; Cursor = over ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover) { hover = false; pressed = false; Cursor = Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.Y < HeaderHeight)
            {
                pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool toggle = pressed && e.Y < HeaderHeight;
            pressed = false;
            base.OnMouseUp(e);
            if (toggle) SetCollapsed(target == 0, true);
            else Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));
            UiTheme.FillRound(g, r, 14f, UiTheme.Card);
            UiTheme.DrawRound(g, r, 14f, UiTheme.CardBorder, 1f);

            // Header hover wash (only when the card is not collapsed, so the strip keeps
            // reading as a title row instead of a button in the collapsed state).
            if (hover && pressed) UiTheme.FillRound(g, new RectangleF(1f, 1f, Width - 2f, HeaderHeight - 1f), 13f, Color.FromArgb(18, 255, 255, 255));
            else if (hover) UiTheme.FillRound(g, new RectangleF(1f, 1f, Width - 2f, HeaderHeight - 1f), 13f, Color.FromArgb(10, 255, 255, 255));

            using (Font headFont = UiTheme.MakeFont(10.5f, FontStyle.Bold))
                TextRenderer.DrawText(g, title, headFont,
                    new Rectangle(18, 0, Math.Max(20, Width - 60), HeaderHeight),
                    UiTheme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left |
                    TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            // Chevron rotates with the collapse progress.
            float cx = Width - 26f, cy = HeaderHeight / 2f;
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(cx, cy);
                g.RotateTransform(-90f + 180f * progress);
                using (Pen pen = new Pen(UiTheme.TextSecondary, 1.8f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, new PointF[] {
                        new PointF(-3.5f, -2f), new PointF(0.5f, 2f), new PointF(4.5f, -2f)
                    });
                }
            }
            finally
            {
                g.Restore(state);
            }
            using (Pen sep = new Pen(UiTheme.Separator, 1f))
                g.DrawLine(sep, 14f, HeaderHeight - 1f, Width - 14f, HeaderHeight - 1f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Unregister();
            }
            base.Dispose(disposing);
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
            public override Color ToolStripDropDownBackground { get { return Color.FromArgb(28, 28, 30); } }
            public override Color ImageMarginGradientBegin { get { return Color.FromArgb(28, 28, 30); } }
            public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(28, 28, 30); } }
            public override Color ImageMarginGradientEnd { get { return Color.FromArgb(28, 28, 30); } }
            public override Color MenuBorder { get { return UiTheme.CardBorder; } }
            public override Color MenuItemBorder { get { return UiTheme.CardBorder; } }
            public override Color MenuItemSelected { get { return UiTheme.Card; } }
            public override Color SeparatorDark { get { return UiTheme.Separator; } }
            public override Color SeparatorLight { get { return UiTheme.Separator; } }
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
            // ~150ms for the whole switch at 16ms per frame, matching the state-fade spec.
            const float step = 0.11f;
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
        private readonly PressAnimator pressAnimator;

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
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left) { pressed = true; pressAnimator.Down(); }
            base.OnMouseDown(mevent);
        }
        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            if (pressed) pressAnimator.Up();
            pressed = false;
            base.OnMouseUp(mevent);
        }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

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

        protected override void Dispose(bool disposing)
        {
            if (disposing) pressAnimator.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Sidebar entry: soft translucent pill when selected plus a left accent bar.</summary>
    public sealed class NavButton : Button
    {
        private bool selected;
        private bool hovered;
        private readonly PressAnimator pressAnimator;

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
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left) pressAnimator.Down();
            base.OnMouseDown(mevent);
        }
        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            pressAnimator.Up();
            base.OnMouseUp(mevent);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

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
            finally
            {
                g.Restore(state);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) pressAnimator.Dispose();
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
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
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
            Height = 32;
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
            UiTheme.FillRound(g, r, 8f, UiTheme.Field);
            bool en = Enabled;
            UiTheme.DrawRound(g, r, 8f,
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
            Height = 32;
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
            UiTheme.FillRound(g, r, 8f, Enabled ? (hover ? UiTheme.ButtonHover : UiTheme.Field) : UiTheme.Field);
            bool focused = Focused;
            UiTheme.DrawRound(g, r, 8f, focused && Enabled ? UiTheme.Accent : UiTheme.FieldBorder, focused && Enabled ? 1.5f : 1f);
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
                        active ? UiTheme.ButtonHover : UiTheme.NavHover);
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
        private const int WM_NCMOUSEMOVE = 0x00A0;
        private const int WM_NCMOUSELEAVE = 0x02A2;
        private const int TME_LEAVE = 0x00000002;
        private const int TME_NONCLIENT = 0x00000010;

        private const int SB_HORZ = 0;
        private const int SB_VERT = 1;
        private const int SIF_RANGE = 0x1;
        private const int SIF_PAGE = 0x2;
        private const int SIF_POS = 0x4;
        private const int SIF_TRACKPOS = 0x10;
        private const int SIF_ALL = SIF_RANGE | SIF_PAGE | SIF_POS | SIF_TRACKPOS;

        private const int ThumbThickness = 8;

        // Self-drawn thumb hover state, tracked from the non-client mouse position so a
        // hovered thumb can brighten (and draw its accent outline) without the OS ever
        // repainting the light native scrollbar chrome.
        private bool vertThumbHot;
        private bool horzThumbHot;
        private bool leaveArmed;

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

        [StructLayout(LayoutKind.Sequential)]
        private struct TRACKMOUSEEVENT
        {
            public int cbSize;
            public int dwFlags;
            public IntPtr hwndTrack;
            public int dwHoverTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetScrollInfo(IntPtr hWnd, int nBar, ref SCROLLINFO si);
        [DllImport("user32.dll")]
        private static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT lpEventTrack);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDC(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        public ThemedScrollPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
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
                case WM_NCMOUSEMOVE:
                    base.WndProc(ref m);
                    UpdateThumbHover(DecodeScreenPos(m.LParam));
                    return;
                case WM_NCMOUSELEAVE:
                    base.WndProc(ref m);
                    leaveArmed = false;
                    if (vertThumbHot || horzThumbHot)
                    {
                        vertThumbHot = false;
                        horzThumbHot = false;
                        PaintScrollbars();
                    }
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

        private RectangleF GetThumbRect(int bar, Rectangle strip)
        {
            SCROLLINFO si = new SCROLLINFO();
            si.cbSize = Marshal.SizeOf(typeof(SCROLLINFO));
            si.fMask = SIF_ALL;
            if (!GetScrollInfo(Handle, bar, ref si)) return RectangleF.Empty;

            bool vert = bar == SB_VERT;
            int trackLen = vert ? strip.Height : strip.Width;
            if (trackLen <= 0) return RectangleF.Empty;

            int range = si.nMax - si.nMin;
            int page = Math.Max(1, si.nPage);
            float thumbLen = trackLen * (float)page / (range + page);
            if (thumbLen < 24f) thumbLen = 24f;
            if (thumbLen > trackLen) thumbLen = trackLen;

            float frac = range > 0 ? (float)(si.nPos - si.nMin) / range : 0f;
            if (frac < 0f) frac = 0f;
            if (frac > 1f) frac = 1f;
            float offset = frac * (trackLen - thumbLen);

            if (vert)
            {
                float x = strip.X + (strip.Width - ThumbThickness) / 2f;
                return new RectangleF(x, strip.Y + offset, ThumbThickness, thumbLen);
            }
            float y = strip.Y + (strip.Height - ThumbThickness) / 2f;
            return new RectangleF(strip.X + offset, y, thumbLen, ThumbThickness);
        }

        private void DrawThumb(Graphics g, int bar, Rectangle strip)
        {
            RectangleF thumb = GetThumbRect(bar, strip);
            if (thumb.Width <= 0 || thumb.Height <= 0) return;
            bool hot = bar == SB_VERT ? vertThumbHot : horzThumbHot;
            UiTheme.FillRound(g, thumb, ThumbThickness / 2f, hot ? UiTheme.ScrollThumbHover : UiTheme.ScrollThumb);
            if (hot)
                UiTheme.DrawRound(g, thumb, ThumbThickness / 2f, UiTheme.Accent, 1f);
        }

        private static Point DecodeScreenPos(IntPtr lParam)
        {
            int raw = unchecked((int)(long)lParam);
            return new Point((short)(raw & 0xFFFF), (short)((raw >> 16) & 0xFFFF));
        }

        private void UpdateThumbHover(Point screen)
        {
            if (!IsHandleCreated || IsDisposed) return;
            if (!leaveArmed)
            {
                leaveArmed = true;
                TRACKMOUSEEVENT tme = new TRACKMOUSEEVENT();
                tme.cbSize = Marshal.SizeOf(typeof(TRACKMOUSEEVENT));
                tme.dwFlags = TME_LEAVE | TME_NONCLIENT;
                tme.hwndTrack = Handle;
                tme.dwHoverTime = 0;
                TrackMouseEvent(ref tme);
            }
            bool newVert = IsOverThumb(screen, SB_VERT);
            bool newHorz = IsOverThumb(screen, SB_HORZ);
            if (newVert != vertThumbHot || newHorz != horzThumbHot)
            {
                vertThumbHot = newVert;
                horzThumbHot = newHorz;
                PaintScrollbars();
            }
        }

        private bool IsOverThumb(Point screen, int bar)
        {
            int cliW = ClientSize.Width;
            int cliH = ClientSize.Height;
            Rectangle strip;
            if (bar == SB_VERT)
            {
                int vw = Width - cliW;
                if (vw <= 0) return false;
                strip = new Rectangle(cliW, 0, vw, cliH);
            }
            else
            {
                int hh = Height - cliH;
                if (hh <= 0) return false;
                strip = new Rectangle(0, cliH, cliW, hh);
            }
            RectangleF thumb = GetThumbRect(bar, strip);
            if (thumb.Width <= 0 || thumb.Height <= 0) return false;
            Point origin = PointToScreen(Point.Empty);
            RectangleF screenThumb = new RectangleF(
                origin.X + thumb.X, origin.Y + thumb.Y, thumb.Width, thumb.Height);
            screenThumb.Inflate(2f, 2f);
            return screenThumb.Contains(screen.X, screen.Y);
        }
    }
}
