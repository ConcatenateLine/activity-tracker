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
    /// ResumeWindow, EnhancedMenu, etc. visually consistent with
    /// HotkeyOverlay and ResumeNotification without duplicating constants
    /// in every file.
    /// </summary>
    internal static class UiStyle
    {
        public static readonly Color Background = Color.FromArgb(32, 32, 32);
        public static readonly Color BackgroundAlt = Color.FromArgb(24, 24, 24);
        public static readonly Color HoverBackground = Color.FromArgb(45, 45, 48);
        public static readonly Color Accent = Color.FromArgb(0, 153, 255);
        public static readonly Color TextPrimary = Color.FromArgb(230, 230, 230);
        public static readonly Color TextSecondary = Color.FromArgb(150, 150, 150);
        public static readonly Color Border = Color.FromArgb(60, 255, 255, 255);

        /// <summary>
        /// Solid (non-alpha) divider color. Control.BackColor doesn't support
        /// alpha blending the way Graphics.DrawRectangle/DrawPath do - using
        /// the translucent Border color here would render as solid opaque
        /// white instead of a subtle line, so this is a separate solid tone.
        /// </summary>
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
        /// Extends the DWM glass frame across the whole client area, which
        /// restores a subtle native drop shadow around a borderless
        /// (FormBorderStyle.None) form. Call once the form's handle exists,
        /// e.g. in a Shown handler.
        /// </summary>
        public static void ApplyDropShadow(Form form)
        {
            var margins = new Win32Interop.MARGINS
            {
                cxLeftWidth = -1,
                cxRightWidth = -1,
                cyTopHeight = -1,
                cyBottomHeight = -1
            };
            Win32Interop.DwmExtendFrameIntoClientArea(form.Handle, ref margins);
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
