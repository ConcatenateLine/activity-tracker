using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ActivityTracker.Win32;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Shared visual language for the app's popup/overlay-style windows
    /// (dark rounded cards, accent blue, Segoe UI). Keeps NoteDialog,
    /// ResumeWindow, etc. visually consistent with
    /// HotkeyOverlay and ResumeNotification without duplicating constants
    /// in every file.
    /// </summary>
    internal static class UiStyle
    {
        public static readonly Color Background = Color.FromArgb(41, 42, 42);
        public static readonly Color BackgroundAlt = Color.FromArgb(49, 50, 51);
        public static readonly Color HoverBackground = Color.FromArgb(61, 62, 63);
        public static readonly Color Accent = Color.FromArgb(72, 178, 233);
        public static readonly Color TextPrimary = Color.FromArgb(247, 248, 248);
        public static readonly Color TextSecondary = Color.FromArgb(150, 150, 150);
        public static readonly Color Border = Color.FromArgb(88, 89, 90);
        public static readonly Color ContainerBorder = Color.FromArgb(68, 69, 70);

        /// <summary>
        /// Solid (non-alpha) divider color. Control.BackColor doesn't support
        /// alpha blending the way Graphics.DrawRectangle/DrawPath do - using
        /// the translucent Border color here would render as solid opaque
        /// white instead of a subtle line, so this is a separate solid tone.
        /// </summary>
        // Notch-specific solid surfaces. No alpha colors or gradients.
        public static readonly Color NotchBackground = Color.FromArgb(24, 24, 24);
        public static readonly Color NotchBar = Color.FromArgb(0, 0, 0);
        public static readonly Color CardBackground = Color.FromArgb(42, 43, 44);
        public static readonly Color CopyBackground = Color.FromArgb(54, 55, 56);
        public static readonly Color HoverText = Color.White;

        public static readonly Color Divider = Color.FromArgb(55, 55, 55);

        public const int CornerRadius = 14;

        public static GraphicsPath RoundedRectPath(Rectangle bounds, int radius)
        {
            int diameter = radius * 2;
            var path = new GraphicsPath();

            var arc = new Rectangle(bounds.Location, new Size(diameter, diameter));
            path.AddArc(arc, 180, 90);

            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);

            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);

            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);

            path.CloseFigure();
            return path;
        }

        /// <summary>
        /// Applies a rounded region to the given form, disposing the
        /// previous region to avoid leaking GDI handles.
        /// </summary>
        public static void ApplyRoundedRegion(Form form, int radius = CornerRadius)
        {
            var oldRegion = form.Region;
            var bounds = new Rectangle(0, 0, form.Width, form.Height);
            form.Region = new Region(RoundedRectPath(bounds, radius));
            oldRegion?.Dispose();
        }

        public static void ApplyRoundedRegion(Control control, int radius)
        {
            var oldRegion = control.Region;
            var bounds = new Rectangle(0, 0, control.Width, control.Height);
            control.Region = new Region(RoundedRectPath(bounds, radius));
            oldRegion?.Dispose();
        }

        /// <summary>
        /// Applies the screen-attached notch silhouette used by
        /// ResumeNotification.
        ///
        /// The top edge is completely flush with the monitor edge. Instead of
        /// ordinary rounded top corners, each upper corner curves inward
        /// (concave) before reaching the narrower vertical side. This creates
        /// the "inverted round" transition visible in the reference image.
        /// The bottom corners remain conventionally rounded.
        /// </summary>
       
       public static void ApplyNotchContainerRegion(
            Control control,
            int topInset,
            int topCurveDepth,
            int bottomRadius)
        {
            int w = control.Width;
            int h = control.Height;

            int r = Math.Max(
                1,
                Math.Min(
                    bottomRadius,
                    Math.Min(topInset, topCurveDepth)));

            var path = new GraphicsPath();

            path.StartFigure();

            // =========================================================
            // TOP EDGE - KEEP AS IS
            // =========================================================

            path.AddLine(0, 0, w, 0);

            // =========================================================
            // TOP-RIGHT - KEEP AS IS
            // =========================================================

            path.AddBezier(
                w, 0,
                w - r * 0.5523f, 0,
                w - r, r * 0.4477f,
                w - r, r);

            // =========================================================
            // RIGHT SIDE
            // =========================================================

            path.AddLine(
                w - r,
                r,
                w - r,
                h - r);

            // =========================================================
            // BOTTOM-RIGHT - NORMAL 90° ROUND
            // =========================================================

            path.AddArc(
                new Rectangle(
                    w - r * 3,
                    h - r * 2,
                    r * 2,
                    r * 2),
                0,
                90);

            // =========================================================
            // BOTTOM - STRAIGHT
            // =========================================================

            path.AddLine(
                w - r * 2,
                h,
                r * 2,
                h);

            // =========================================================
            // BOTTOM-LEFT - NORMAL 90° ROUND
            // =========================================================

            path.AddArc(
                new Rectangle(
                    r,
                    h - r * 2,
                    r * 2,
                    r * 2),
                90,
                90);

            // =========================================================
            // LEFT SIDE
            // =========================================================

            path.AddLine(
                r,
                h - r,
                r,
                r);

            // =========================================================
            // TOP-LEFT - KEEP AS IS
            // =========================================================

            path.AddBezier(
                r,
                r,
                r,
                r * 0.4477f,
                r * 0.5523f,
                0,
                0,
                0);

            path.CloseFigure();

            var oldRegion = control.Region;

            control.Region = new Region(path);

            oldRegion?.Dispose();
            path.Dispose();
        }

        /// <summary>
        /// Shape for a small inner notch/header: top edge flush with its
        /// parent and only its bottom corners rounded.
        /// </summary>
        public static void ApplyTopAnchoredRegion(Control control, int radius)
        {
            int w = control.Width;
            int h = control.Height;
            int r = Math.Min(radius, h / 2);

            var path = new GraphicsPath();
            path.StartFigure();
            path.AddLine(0, 0, w, 0);
            path.AddLine(w, 0, w, h - r);

            var bottomRight = new Rectangle(w - r * 2, h - r * 2, r * 2, r * 2);
            path.AddArc(bottomRight, 0, 90);

            path.AddLine(w - r, h, r, h);

            var bottomLeft = new Rectangle(0, h - r * 2, r * 2, r * 2);
            path.AddArc(bottomLeft, 90, 90);

            path.AddLine(0, h - r, 0, 0);
            path.CloseFigure();

            var oldRegion = control.Region;
            control.Region = new Region(path);
            oldRegion?.Dispose();
            path.Dispose();
        }

        /// <summary>
        /// Lets the user drag a borderless form by clicking and dragging the
        /// given handle control (typically a header panel).
        /// </summary>
        public static void MakeDraggable(Form form, Control dragHandle)
        {
            Point dragStart = Point.Empty;
            bool dragging = false;

            dragHandle.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                dragging = true;
                dragStart = e.Location;
            };

            dragHandle.MouseMove += (s, e) =>
            {
                if (!dragging) return;
                form.Left += e.X - dragStart.X;
                form.Top += e.Y - dragStart.Y;
            };

            dragHandle.MouseUp += (s, e) => dragging = false;
        }

        /// <summary>Creates a flat "×" close button styled for a dark header bar.</summary>
        public static Label CreateCloseGlyph(Action onClick)
        {
            var close = new Label
            {
                Text = "✕",
                Font = new Font("Segoe UI", 10),
                ForeColor = TextSecondary,
                Size = new Size(32, 32),
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand
            };
            close.MouseEnter += (s, e) => close.ForeColor = Color.White;
            close.MouseLeave += (s, e) => close.ForeColor = TextSecondary;
            close.Click += (s, e) => onClick();
            return close;
        }

        /// <summary>
        /// Wires Escape to close a borderless form. Form.CancelButton already
        /// does this when set, but borderless forms with no Cancel button
        /// (e.g. ResumeWindow) need this explicitly, and it's a harmless
        /// belt-and-suspenders addition where CancelButton is already set.
        /// </summary>
        public static void CloseOnEscape(Form form, Action? onEscape = null)
        {
            form.KeyPreview = true;
            form.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape) return;

                if (onEscape != null)
                {
                    onEscape();
                }
                else
                {
                    form.Close();
                }
            };
        }
    }
}
