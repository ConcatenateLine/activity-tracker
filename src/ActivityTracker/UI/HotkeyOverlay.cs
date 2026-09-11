using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ActivityTracker.UI
{
    public class HotkeyOverlay : Form
    {
        private System.Windows.Forms.Timer? _fadeTimer;
        private System.Windows.Forms.Timer? _timeoutTimer;

        private float _opacity = 1f;
        private bool _isClosing = false;
        private bool _isSlidingOut = false;

        private int _restLeft;
        private int _restTop;
        private Timer? _slideTimer;
        private Action? _onClosed;

        public event Action<Keys>? SecondaryKeyPressed;

        private const int OverlayWidth = 420;
        private const int OverlayHeight = 38;
        private const int CornerRadius = 14;
        private const int ScreenMargin = 0;
        private const int ItemGap = 0;
        private const int SlideStepPx = 18;
        private const int SlideIntervalMs = 10;

        // Slice definitions: short key label, description, and the compass
        // angle it's centered on (GDI+ convention: 0=east, 90=south,
        // 180=west, 270=north, measured clockwise).
        private readonly (string Short, string Description, float CenterAngle)[] _options =
        {
            ("N", "Add Note",       270f), // top
            ("A", "Last Activity",    0f), // right
            ("L", "Log Folder",      90f), // bottom
            ("X", "Exit",           180f), // left
        };

        public HotkeyOverlay()
        {
            UiStyle.ThemeChanged += OnThemeChanged;
            
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.BackColor = UiStyle.Background;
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

            // Interaction is unchanged from before: keyboard only.
            this.KeyPreview = true;
            this.KeyDown += (s, e) => SecondaryKeyPressed?.Invoke(e.KeyCode);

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

            using var dividerPen = new Pen(UiStyle.Border, 1f);
            using var textBrush = new SolidBrush(UiStyle.TextPrimary);
            using var shortFont =  new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
            using var descFont = new Font("Segoe UI", 8, FontStyle.Regular);
            using var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };

            var outer = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using var path = new GraphicsPath();
            float d = CornerRadius * 2f;
            path.AddArc(new RectangleF(outer.Left, outer.Top, d, d), 180, 90);
            path.AddArc(new RectangleF(outer.Right - d, outer.Top, d, d), 270, 90);
            path.AddLine(outer.Right, outer.Top + CornerRadius, outer.Right, outer.Bottom);
            path.AddLine(outer.Right, outer.Bottom, outer.Left, outer.Bottom);
            path.AddLine(outer.Left, outer.Bottom, outer.Left, outer.Top + CornerRadius);
            path.CloseFigure();

            float itemWidth = (Width - 2f) / _options.Length;
            for (int i = 0; i < _options.Length; i++)
            {
                var option = _options[i];
                float x = i * itemWidth;

                if (i > 0)
                    g.DrawLine(dividerPen, x, 10, x, Height - 10);

                g.DrawString(option.Description, descFont, textBrush,
                    new RectangleF(x + 6, 6, itemWidth - 12, 10), format);
                g.DrawString(option.Short, shortFont, textBrush,
                    new RectangleF(x + 4, 20, itemWidth - 8, 10), format);
            }
        }

        private void StartSlideIn()
        {
            _slideTimer?.Stop();
            _slideTimer?.Dispose();

            var workArea = Screen.PrimaryScreen.WorkingArea;

            // Start completely below the taskbar/work area and slide upward
            // into the resting position.
            Left = _restLeft;
            Top = workArea.Bottom;
            // Stay behind the taskbar while the menu emerges. It is promoted
            // back to TopMost only after the slide-in completes.
            TopMost = false;

            _slideTimer = new Timer { Interval = SlideIntervalMs };
            _slideTimer.Tick += (s, e) =>
            {
                if (IsDisposed) { _slideTimer?.Stop(); return; }

                if (Top > _restTop)
                    Top = Math.Max(_restTop, Top - SlideStepPx);
                else
                {
                    _slideTimer?.Stop();
                    _slideTimer?.Dispose();
                    _slideTimer = null;
                    TopMost = true;
                    BringToFront();
                    StartTimeout();
                }
            };
            _slideTimer.Start();
        }

        private void SlideOut()
        {
            if (_isSlidingOut || IsDisposed) return;
            _isSlidingOut = true;

            _timeoutTimer?.Stop();
            _slideTimer?.Stop();
            _slideTimer?.Dispose();

            var workArea = Screen.PrimaryScreen.WorkingArea;
            // Drop from the resting position to the taskbar edge while staying
            // behind the taskbar, then stop there.
            TopMost = false;
            _slideTimer = new Timer { Interval = SlideIntervalMs };
            _slideTimer.Tick += (s, e) =>
            {
                if (IsDisposed) { _slideTimer?.Stop(); return; }

                if (Top < workArea.Bottom)
                    Top = Math.Min(workArea.Bottom, Top + SlideStepPx);
                else
                {
                    _slideTimer?.Stop();
                    _slideTimer?.Dispose();
                    _slideTimer = null;
                    var callback = _onClosed;
                    _onClosed = null;
                    Close();
                    callback?.Invoke();
                }
            };
            _slideTimer.Start();
        }

        private void StartTimeout()
        {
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
