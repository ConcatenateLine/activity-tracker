using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ActivityTracker.UI
{
    public class HotkeyOverlay : Form
    {
        #nullable enable

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(
            IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);
            
        private System.Windows.Forms.Timer? _fadeTimer;
        private System.Windows.Forms.Timer? _timeoutTimer;
        private System.Windows.Forms.Timer? _invalidTimer;

        private bool _isClosing = false;
        private bool _isSlidingOut = false;
        private int _selectedIndex = -1;
        private bool _invalidFlash = false;

        private int _restLeft;
        private int _restTop;
        private Timer? _slideTimer;
        private Action? _onClosed;

        public event Action<Keys>? SecondaryKeyPressed;

        /// <summary>Raised when Escape cancels the overlay without routing.</summary>
        public event Action? Cancelled;

        /// <summary>True while the overlay is sliding out / closing — hotkey
        /// presses during this window must not spawn a replacement overlay.</summary>
        public bool IsClosing => _isClosing || _isSlidingOut;

        private const int OverlayWidth = 520;
        private const int OverlayHeight = 40;
        private const int CornerRadius = 14;
        private const int ScreenMargin = 0;
        private const int ItemGap = 0;

        // Segment definitions matching the design frame: short key label,
        // description, and whether a route toast is shown. The toast is skipped
        // where the destination is its own confirmation (modal dialog, notch
        // window) or where the app exits immediately.
        private readonly (string Short, string Description, bool RouteToast, bool Danger)[] _options =
        {
            ("N", "Add Note",      false, false), // modal dialog is its own confirmation
            ("A", "Last Activity", true,  false),
            ("T", "Tasks",         false, false), // notch window is its own confirmation
            ("L", "Log Folder",    true,  false),
            ("X", "Exit",          false, true),  // app exits immediately — red indicator
        };

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOZORDER = 0x0004;

        private const int WS_EX_COMPOSITED = 0x02000000;

        private const int SlideDurationMs = 260;

        private System.Diagnostics.Stopwatch? _animStopwatch;

        // Shared fonts (never disposed on purpose: they live as long as the app)
        private static readonly Font shortFont  = AppFonts.Get(11f, FontStyle.Bold);
        private static readonly Font descFont   = AppFonts.Get(8.5f, FontStyle.Italic);

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_COMPOSITED; // composite child controls as one unit while sliding
                return cp;
            }
        }

        public HotkeyOverlay()
        {
            UiStyle.ThemeChanged += OnThemeChanged;
            
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.BackColor = UiStyle.CardBackground;
            this.Opacity = 1;
            this.Width = OverlayWidth;
            this.Height = OverlayHeight;
            this.ShowInTaskbar = false;
            this.DoubleBuffered = true;

            var workArea = Screen.PrimaryScreen.WorkingArea;
            _restLeft = workArea.Right - OverlayWidth - ScreenMargin-20;
            _restTop = workArea.Bottom - OverlayHeight - ScreenMargin;
            // Start below the working area so the overlay slides upward from the bottom.
            this.Location = new Point(_restLeft, workArea.Bottom);

            this.Resize += (s, e) => ApplyRoundedRegion();

            // Interaction is keyboard-only: N/A/T/L/X route, Esc cancels,
            // modified combos and everything else are ignored (with feedback).
            this.KeyPreview = true;
            this.KeyDown += (s, e) => HandleKeyDown(e);

            this.Paint += OnPaint;

            this.Shown += (s, e) =>
            {
                ApplyRoundedRegion();
                StartSlideIn();
            };

            // Guaranteed cleanup no matter how/why the form closes
            this.FormClosed += (s, e) =>
            {
                UiStyle.ThemeChanged -= OnThemeChanged; // avoid a static event leak

                _fadeTimer?.Stop();
                _fadeTimer?.Dispose();
                _fadeTimer = null;

                _timeoutTimer?.Stop();
                _timeoutTimer?.Dispose();
                _timeoutTimer = null;

                _invalidTimer?.Stop();
                _invalidTimer?.Dispose();
                _invalidTimer = null;

                _slideTimer?.Stop();
                _slideTimer?.Dispose();
                _slideTimer = null;

                this.Region?.Dispose();
            };
            
        }

        private void OnThemeChanged()
        {
            if (InvokeRequired) { BeginInvoke(OnThemeChanged); return; }
            UiStyle.RetintTree(this);
            // RetintTree resets Form.BackColor to Background — the bar is a
            // card surface per the design frame, so restore it.
            BackColor = UiStyle.CardBackground;
            // plus any window-specific re-tinting: selected tab button colors,
            // the Paint-based border colors on cards/textboxes, etc.
        }

        public new void Show()
        {
            base.Show();
            this.Activate(); // force focus so KeyDown actually fires
        }

        private void ApplyRoundedRegion()
        {
            var oldRegion = this.Region;

            using var path = new GraphicsPath();
            int d = CornerRadius * 2;

            // Top corners rounded; bottom corners are square (90 degrees).
            path.AddArc(new Rectangle(0, 0, d, d), 180, 90);
            path.AddArc(new Rectangle(Width - d, 0, d, d), 270, 90);
            path.AddLine(Width, CornerRadius, Width, Height);
            path.AddLine(Width, Height, 0, Height);
            path.AddLine(0, Height, 0, CornerRadius);
            path.CloseFigure();

            this.Region = new Region(path);
            oldRegion?.Dispose();
        }

       private void OnPaint(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float itemWidth = (Width - 2f) / _options.Length;

            // Selected segment gets the accent fill first so text and
            // dividers draw on top of it. Exit uses the danger red instead,
            // matching the routing-loop spec.
            if (_selectedIndex >= 0)
            {
                using var fill = new SolidBrush(
                    _options[_selectedIndex].Danger ? UiStyle.PriorityCritical : UiStyle.Accent);
                g.FillRectangle(fill,
                    _selectedIndex * itemWidth, 1f, itemWidth + 1f, Height - 2f);
            }

            using var dividerPen = new Pen(UiStyle.Divider, 1f);
            using var textBrush = new SolidBrush(UiStyle.TextPrimary);
            using var selectedBrush = new SolidBrush(UiStyle.Background);
            using var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };

            for (int i = 0; i < _options.Length; i++)
            {
                var option = _options[i];
                float x = i * itemWidth;
                // On the accent fill text flips to Background; on the danger
                // red it stays TextPrimary, matching the spec's
                // --color-text on --color-priority-critical badge.
                var brush = i != _selectedIndex || option.Danger ? textBrush : selectedBrush;

                // Full-height cell dividers, matching the design's border-right.
                if (i > 0)
                    g.DrawLine(dividerPen, x + 0.5f, 0, x + 0.5f, Height);

                g.DrawString(option.Description, descFont, brush,
                    new RectangleF(x + 6, 6, itemWidth - 12, 15), format);
                g.DrawString(option.Short, shortFont, brush,
                    new RectangleF(x + 4, 20, itemWidth - 8, 15), format);
            }

            // Rounded-top / square-bottom outline — amber while an invalid
            // keypress is flashing. The window Region already clips the fill
            // and dividers to this silhouette.
            var outer = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using var path = new GraphicsPath();
            float d = CornerRadius * 2f;
            path.AddArc(new RectangleF(outer.Left, outer.Top, d, d), 180, 90);
            path.AddArc(new RectangleF(outer.Right - d, outer.Top, d, d), 270, 90);
            path.AddLine(outer.Right, outer.Top + CornerRadius, outer.Right, outer.Bottom);
            path.AddLine(outer.Right, outer.Bottom, outer.Left, outer.Bottom);
            path.AddLine(outer.Left, outer.Bottom, outer.Left, outer.Top + CornerRadius);
            path.CloseFigure();

            using var borderPen = new Pen(
                _invalidFlash ? UiStyle.PriorityHigh : UiStyle.Border, 1f);
            g.DrawPath(borderPen, path);
        }


        /// <summary>
        /// Animates Top from <paramref name="fromTop"/> to <paramref name="toTop"/>
        /// over <paramref name="durationMs"/> using an ease-out curve and elapsed
        /// real time (rather than a fixed pixel-per-tick step), matching the
        /// smoothing applied to ResumeNotification. Movement goes through
        /// SetWindowPos so z-order stays exactly as requested at every frame -
        /// important here since this form intentionally drops behind the taskbar
        /// during motion and is only promoted back to topmost once at rest.
        /// </summary>
        private void AnimateSlide(
            int fromTop, int toTop, int durationMs, bool topMostDuringSlide, Action? onComplete)
        {
            _slideTimer?.Stop();
            _slideTimer?.Dispose();

            _animStopwatch = System.Diagnostics.Stopwatch.StartNew();
            var insertAfter = topMostDuringSlide ? HWND_TOPMOST : HWND_NOTOPMOST;

            _slideTimer = new Timer { Interval = 15 }; // ~60fps
            _slideTimer.Tick += (s, e) =>
            {
                if (IsDisposed) { _slideTimer?.Stop(); return; }

                double t = Math.Min(1.0, _animStopwatch!.Elapsed.TotalMilliseconds / durationMs);
                double eased = 1 - Math.Pow(1 - t, 3); // ease-out cubic

                int newTop = fromTop + (int)((toTop - fromTop) * eased);

                SetWindowPos(
                    Handle, insertAfter,
                    Left, newTop, 0, 0,
                    SWP_NOACTIVATE | SWP_NOSIZE);

                if (t >= 1.0)
                {
                    _slideTimer?.Stop();
                    _slideTimer?.Dispose();
                    _slideTimer = null;

                    SetWindowPos(
                        Handle, insertAfter,
                        Left, toTop, 0, 0,
                        SWP_NOACTIVATE | SWP_NOSIZE);

                    onComplete?.Invoke();
                }
            };
            _slideTimer.Start();
        }

        private void StartSlideIn()
        {
            var workArea = Screen.PrimaryScreen.WorkingArea;

            Left = _restLeft;
            Top = workArea.Bottom;
            // Stay behind the taskbar while the menu emerges; promoted to
            // TopMost only once the slide-in completes (see AnimateSlide's
            // topMostDuringSlide parameter).
            TopMost = false;

            AnimateSlide(workArea.Bottom, _restTop, SlideDurationMs, topMostDuringSlide: false, onComplete: () =>
            {
                TopMost = true;
                BringToFront();
                RestartTimeout();
            });
        }

        private void SlideOut()
        {
            if (_isSlidingOut || IsDisposed) return;
            _isSlidingOut = true;

            _timeoutTimer?.Stop();

            var workArea = Screen.PrimaryScreen.WorkingArea;
            TopMost = false;

            AnimateSlide(Top, workArea.Bottom, SlideDurationMs, topMostDuringSlide: false, onComplete: () =>
            {
                var callback = _onClosed;
                _onClosed = null;
                Close();
                callback?.Invoke();
            });
        }

        /// <summary>
        /// Key guard per the design spec: only the five route keys fire
        /// SecondaryKeyPressed, Escape raises Cancelled, modified combos are
        /// left alone, and any other key flashes the amber border + hint toast
        /// while the overlay stays open.
        /// </summary>
        private void HandleKeyDown(KeyEventArgs e)
        {
            if (_isClosing || _isSlidingOut || _selectedIndex >= 0) return;

            // Ctrl/Alt/Shift combos belong to the focused app — never route.
            if (e.Control || e.Alt || e.Shift) return;

            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                Cancelled?.Invoke();
                return;
            }

            int index = FindOptionIndex(e.KeyCode);
            if (index >= 0)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                _selectedIndex = index;
                Invalidate();
                if (_options[index].RouteToast)
                    ShowRouteToast(_options[index].Description);
                SecondaryKeyPressed?.Invoke(e.KeyCode);
                return;
            }

            // Rejected keys are still "handled" — they must not leak through
            // to whatever window gets focus after the overlay closes.
            e.Handled = true;
            e.SuppressKeyPress = true;
            FlashInvalid(e.KeyCode);
        }

        private int FindOptionIndex(Keys key)
        {
            string label = KeyLabel(key);
            for (int i = 0; i < _options.Length; i++)
            {
                if (string.Equals(_options[i].Short, label, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        /// <summary>Printable ASCII keys show as their character; the rest use the Keys name.</summary>
        private static string KeyLabel(Keys key)
        {
            int code = (int)key;
            return code is >= 0x20 and <= 0x7E
                ? char.ToString((char)code)
                : key.ToString();
        }

        private void FlashInvalid(Keys key)
        {
            _invalidFlash = true;
            Invalidate();

            _invalidTimer?.Stop();
            _invalidTimer?.Dispose();
            _invalidTimer = new Timer { Interval = 1600 };
            _invalidTimer.Tick += (s, e) =>
            {
                _invalidTimer?.Stop();
                _invalidFlash = false;
                Invalidate();
            };
            _invalidTimer.Start();

            // An invalid key shouldn't cost the user their remaining time.
            RestartTimeout();

            TrayToast.Show(
                TrayToastKind.Error,
                "Hotkey",
                $"{KeyLabel(key)} pressed — not a command · N A T L X to choose · Esc to cancel",
                placement: HintToastPlacement);
        }

        /// <summary>"Opening {Action}…" toast floated just above the bar.</summary>
        private void ShowRouteToast(string description)
        {
            TrayToast.Show(
                TrayToastKind.Info,
                $"Opening {description}…",
                "",
                placement: RouteToastPlacement);
        }

        private Point RouteToastPlacement(Size size)
        {
            var workArea = Screen.PrimaryScreen.WorkingArea;
            return new Point(
                workArea.Right - size.Width - 14,
                workArea.Bottom - OverlayHeight - size.Height - 8);
        }

        /// <summary>Hint pill centered under the bar, tucked over the taskbar edge.</summary>
        private Point HintToastPlacement(Size size)
        {
            var workArea = Screen.PrimaryScreen.WorkingArea;
            return new Point(
                _restLeft + (OverlayWidth - size.Width) / 2,
                workArea.Bottom + 4);
        }

        private void RestartTimeout()
        {
            _timeoutTimer?.Stop();
            _timeoutTimer?.Dispose();

            _timeoutTimer = new Timer { Interval = 5000 }; // 5 seconds
            _timeoutTimer.Tick += (s, e) =>
            {
                if (this.IsDisposed) { _timeoutTimer?.Stop(); return; }

                _timeoutTimer?.Stop();
                SlideOut();
            };
            _timeoutTimer.Start();
        }

        /// <summary>
        /// Fades the overlay out, then closes it. If <paramref name="onClosed"/>
        /// is provided, it runs only after the form has actually closed -
        /// safe to open another window (dialog, etc.) from inside it.
        /// </summary>
        public void CloseWithFade(Action? onClosed = null)
        {
            if (_isClosing)
            {
                onClosed?.Invoke();
                return;
            }
            _isClosing = true;

            _fadeTimer?.Stop();
            _timeoutTimer?.Stop();
            _slideTimer?.Stop();

            _onClosed = onClosed;
            SlideOut();
        }
    }
}
