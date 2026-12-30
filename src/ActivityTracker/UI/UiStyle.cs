using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using ActivityTracker.Win32;
using Microsoft.Win32;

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
        #nullable enable
        public static Color Background { get; private set; }
        public static Color BackgroundAlt { get; private set; }
        public static Color HoverBackground { get; private set; }
        public static Color Accent { get; private set; }
        public static Color TextPrimary { get; private set; }
        public static Color TextSecondary { get; private set; }
        public static Color Border { get; private set; }
        public static Color ContainerBorder { get; private set; }
        public static Color NotchBackground { get; private set; }
        public static Color NotchBar { get; private set; }
        public static Color CardBackground { get; private set; }
        public static Color CopyBackground { get; private set; }
        public static Color HoverText { get; private set; }
        public static Color Divider { get; private set; }
        public static bool IsLight { get; private set; }

        // TODO-specific colors
        public static Color PriorityCritical { get; private set; }
        public static Color PriorityHigh { get; private set; }
        public static Color PriorityMedium { get; private set; }
        public static Color PriorityLow { get; private set; }
        public static Color StatusTodo { get; private set; }
        public static Color StatusInProgress { get; private set; }
        public static Color StatusReview { get; private set; }
        public static Color StatusCompleted { get; private set; }
        public static Color StatusArchived { get; private set; }
        public static Color ProjectTag { get; private set; }
        public static Color ContextTag { get; private set; }

        public const int CornerRadius = 14;

        /// <summary>Fired when the theme changes so open windows can repaint.</summary>
        public static event Action? ThemeChanged;

        static UiStyle()
        {
            ApplyTheme(WindowsTheme.IsLightTheme());
        }

        public static void ApplyTheme(bool light)
        {
            IsLight = light;

            if (light)
            {
                Background = Color.FromArgb(238, 238, 238);
                BackgroundAlt = Color.FromArgb(251, 251, 251);
                HoverBackground = Color.FromArgb(228, 228, 228);
                Accent = Color.FromArgb(51, 119, 133); // Windows accent blue
                TextPrimary = Color.FromArgb(26, 26, 26);
                TextSecondary = Color.FromArgb(147, 147, 147);
                Border = Color.FromArgb(190, 190, 190);
                ContainerBorder = Color.FromArgb(190, 190, 190);
                NotchBackground = Color.FromArgb(242, 242, 242);
                NotchBar = Color.FromArgb(238, 238, 238);
                CardBackground = Color.FromArgb(255, 255, 255);
                CopyBackground = Color.FromArgb(240, 240, 240);
                HoverText = Color.FromArgb(49, 100, 114);
                Divider = Color.FromArgb(190, 190, 190);

                // TODO colors - light theme
                PriorityCritical = Color.FromArgb(220, 53, 69); // Red
                PriorityHigh = Color.FromArgb(237, 118, 0); // Orange/Yellow
                PriorityMedium = Color.FromArgb(228,173,5); // Yellow
                PriorityLow = Color.FromArgb(108, 117, 125); // Gray
                StatusTodo = Color.FromArgb(108, 117, 125); // Gray
                StatusInProgress = Color.FromArgb(13, 202, 240); // Blue
                StatusReview = Color.FromArgb(228,173,5); // Yellow
                StatusCompleted = Color.FromArgb(25, 135, 84); // Green
                StatusArchived = Color.FromArgb(108, 117, 125); // Gray
                ProjectTag = Color.FromArgb(102, 16, 242); // Purple
                ContextTag = Color.FromArgb(32, 201, 151); // Teal
            }
            else
            {
                Background = Color.FromArgb(28, 28, 28);
                BackgroundAlt = Color.FromArgb(43, 43, 43);
                HoverBackground = Color.FromArgb(56, 56, 56);
                Accent = Color.FromArgb(113, 212, 219);
                TextPrimary = Color.FromArgb(247, 248, 248);
                TextSecondary = Color.FromArgb(129, 129, 129);
                Border = Color.FromArgb(64, 64, 64);
                ContainerBorder = Color.FromArgb(64, 64, 64);
                NotchBackground = Color.FromArgb(36, 36, 36);
                NotchBar = Color.FromArgb(28, 28, 28);
                CardBackground = Color.FromArgb(44, 44, 44);
                CopyBackground = Color.FromArgb(54, 55, 56);
                HoverText = Color.FromArgb(104, 193, 200);
                Divider = Color.FromArgb(64, 64, 64);

                // TODO colors - dark theme
                PriorityCritical = Color.FromArgb(220, 53, 69); // Red
                PriorityHigh = Color.FromArgb(237, 118, 0); // Orange/Yellow
                PriorityMedium = Color.FromArgb(228,173,5); // Yellow
                PriorityLow = Color.FromArgb(108, 117, 125); // Gray
                StatusTodo = Color.FromArgb(108, 117, 125); // Gray
                StatusInProgress = Color.FromArgb(13, 202, 240); // Blue
                StatusReview = Color.FromArgb(228,173,5); // Yellow
                StatusCompleted = Color.FromArgb(25, 135, 84); // Green
                StatusArchived = Color.FromArgb(108, 117, 125); // Gray
                ProjectTag = Color.FromArgb(102, 16, 242); // Purple
                ContextTag = Color.FromArgb(32, 201, 151); // Teal
            }

            ThemeChanged?.Invoke();
        }

        public static void RefreshFromSystem() => ApplyTheme(WindowsTheme.IsLightTheme());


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
        /// Paints a rounded card surface: border-colored outer fill, background
        /// inner fill, then an inset stroke to keep the border crisp on dark
        /// backgrounds (a plain 1px edge stroke gets eaten by the control region).
        /// </summary>
        public static void PaintCardSurface(Graphics g, int width, int height, int radius,
            Color borderColor, Color backgroundColor)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var outer = RoundedRectPath(new Rectangle(0, 0, width - 1, height - 1), radius);
            using var inner = RoundedRectPath(new Rectangle(1, 1, width - 3, height - 3), Math.Max(0, radius - 1));
            using (var borderBrush = new SolidBrush(borderColor))
                g.FillPath(borderBrush, outer);
            using (var bgBrush = new SolidBrush(backgroundColor))
                g.FillPath(bgBrush, inner);

            // Reinforce the edge so the border color reads clearly.
            using var pen = new Pen(borderColor, 1f) { Alignment = PenAlignment.Inset };
            g.DrawPath(pen, outer);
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

        private sealed class RegionState
        {
            public int Radius;
            public bool Hooked;
        }

        private static readonly ConditionalWeakTable<Control, RegionState> RegionStates = new();

        /// <summary>
        /// Rounds a control's corners and keeps the region in sync on resize —
        /// controls are often regioned before layout assigns them a real size,
        /// which would otherwise leave a degenerate clip and hide the surface.
        /// </summary>
        public static void ApplyRoundedRegion(Control control, int radius)
        {
            var state = RegionStates.GetValue(control, static _ => new RegionState());
            state.Radius = radius;
            ApplyRoundedRegionCore(control, radius);
            if (!state.Hooked)
            {
                state.Hooked = true;
                control.Resize += (s, e) =>
                {
                    if (!control.IsDisposed)
                        ApplyRoundedRegionCore(control, state.Radius);
                };
            }
        }

        private static void ApplyRoundedRegionCore(Control control, int radius)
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
        /// Notch silhouette with an asymmetric top-corner scoop: the concave
        /// corners are quarter-ellipses <paramref name="cornerWidth"/> wide and
        /// <paramref name="cornerHeight"/> deep, so the curve sweeps wider
        /// horizontally than it drops — the classic notch look. Bottom corners
        /// stay symmetric at <paramref name="bottomRadius"/>. When all three
        /// values are equal this produces the same shape as
        /// <see cref="ApplyNotchContainerRegion"/>.
        /// </summary>
        public static void ApplyWideNotchRegion(
            Control control,
            int cornerWidth,
            int cornerHeight,
            int bottomRadius)
        {
            int w = control.Width;
            int h = control.Height;

            int rx = Math.Max(1, cornerWidth);
            int ry = Math.Max(1, cornerHeight);
            int br = Math.Max(1, Math.Min(bottomRadius, h / 2));

            var path = new GraphicsPath();
            path.StartFigure();

            // Top edge — flush with the screen edge.
            path.AddLine(0, 0, w, 0);

            // Top-right concave quarter-ellipse: from the top edge curving
            // inward-down to the right side.
            path.AddBezier(
                w, 0,
                w - rx * 0.5523f, 0,
                w - rx, ry * 0.4477f,
                w - rx, ry);

            // Right side down to the bottom-right corner.
            path.AddLine(w - rx, ry, w - rx, h - br);

            // Bottom-right rounded corner (radius br, centered br in from the
            // side and bottom edges).
            path.AddArc(
                new Rectangle(w - rx - br * 2, h - br * 2, br * 2, br * 2),
                0, 90);

            // Bottom edge.
            path.AddLine(w - rx - br, h, rx + br, h);

            // Bottom-left rounded corner.
            path.AddArc(
                new Rectangle(rx, h - br * 2, br * 2, br * 2),
                90, 90);

            // Left side back up to the top-left curve.
            path.AddLine(rx, h - br, rx, ry);

            // Top-left concave quarter-ellipse, mirrored.
            path.AddBezier(
                rx, ry,
                rx, ry * 0.4477f,
                rx * 0.5523f, 0,
                0, 0);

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
            close.MouseEnter += (s, e) => close.ForeColor = HoverText;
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
    
        /// <summary>
        /// Walks a control tree re-applying current theme colors to common
        /// control types, then invalidates for repaint. Intended to be called
        /// from a form's ThemeChanged handler after UiStyle.ApplyTheme fires.
        /// Controls with custom/conditional coloring (e.g. an accent-colored
        /// selected tab) should still be handled explicitly by the caller.
        /// </summary>
        public static void RetintTree(Control root)
        {
            if (root is Form form)
                form.BackColor = Background;

            foreach (Control child in root.Controls)
            {
                switch (child)
                {
                    case TextBox tb:
                        // Inputs inside RoundedInput own their colors.
                        if (tb.Parent is not Resume.RoundedInput)
                        {
                            tb.BackColor = BackgroundAlt;
                            tb.ForeColor = TextPrimary;
                        }
                        break;
                    case ListBox lb:
                        lb.BackColor = BackgroundAlt;
                        lb.ForeColor = TextPrimary;
                        break;
                    case Label lbl:
                        // Labels vary (primary vs secondary text) - the
                        // subclasses below mark the intended role so the
                        // generic retint doesn't flatten them all to primary.
                        if (lbl is SecondaryLabel)
                            lbl.ForeColor = TextSecondary;
                        else if (lbl is AccentLabel)
                            lbl.ForeColor = Accent;
                        else if (lbl.ForeColor != Accent) // don't clobber accent-colored labels
                            lbl.ForeColor = TextPrimary;
                        break;
                    case Panel p:
                        // Card vs bar vs alt backgrounds aren't distinguishable
                        // generically - callers with meaningful panel roles should
                        // retint them explicitly instead of relying on this default.
                        break;
                }

                RetintTree(child);
            }

            root.Invalidate();
        }
    }

    /// <summary>Label that always renders in <see cref="UiStyle.TextSecondary"/>.</summary>
    internal class SecondaryLabel : Label { }

    /// <summary>Label that always renders in <see cref="UiStyle.Accent"/>.</summary>
    internal class AccentLabel : Label { }

    /// <summary>
    /// Grayscale-antialiased text drawing for dark cards. GDI ClearType assumes a
    /// white background, so mid-gray secondary text (#818181) turns into dark
    /// fringes that are unreadable on #2C2C2C; AntiAlias keeps the intended color.
    /// Also used for owner-drawn cards so no child label covers the 1px border.
    /// </summary>
    internal static class SmoothText
    {
        private static readonly StringFormat MeasureFormat = CreateFormat(StringAlignment.Near, StringTrimming.None);
        private static readonly StringFormat LeftFormat = CreateFormat(StringAlignment.Near, StringTrimming.EllipsisCharacter);
        private static readonly StringFormat RightFormat = CreateFormat(StringAlignment.Far, StringTrimming.EllipsisCharacter);
        private static readonly StringFormat CenterFormat = CreateFormat(StringAlignment.Center, StringTrimming.EllipsisCharacter);

        private static StringFormat CreateFormat(StringAlignment align, StringTrimming trimming)
        {
            var fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
            fmt.FormatFlags = StringFormatFlags.NoWrap;
            fmt.Alignment = align;
            fmt.LineAlignment = StringAlignment.Center;
            fmt.Trimming = trimming;
            return fmt;
        }

        public static float Measure(Graphics g, string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            return g.MeasureString(text, font, new SizeF(10000, 1000), MeasureFormat).Width;
        }

        public static void Draw(Graphics g, string text, Font font, Color color, RectangleF bounds,
            StringAlignment align = StringAlignment.Near)
        {
            if (string.IsNullOrEmpty(text) || bounds.Width <= 0 || bounds.Height <= 0) return;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            using var brush = new SolidBrush(color);
            var fmt = align switch
            {
                StringAlignment.Far => RightFormat,
                StringAlignment.Center => CenterFormat,
                _ => LeftFormat
            };
            g.DrawString(text, font, brush, bounds, fmt);
        }
    }

    internal static class WindowsTheme
    {
        private const string RegistryKeyPath =
            @"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string RegistryValueName = "AppsUseLightTheme";

        /// <summary>
        /// True if Windows apps are currently set to light mode.
        /// Defaults to true (light) if the key is missing, which can happen
        /// on older Windows builds that predate this setting.
        /// </summary>
        public static bool IsLightTheme()
        {
            try
            {
                var value = Registry.GetValue(RegistryKeyPath, RegistryValueName, 1);
                return value is int i && i > 0;
            }
            catch
            {
                return true;
            }
        }
    }
}
