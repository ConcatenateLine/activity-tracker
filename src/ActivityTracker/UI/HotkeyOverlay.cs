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

        private float _opacity = 0f;
        private bool _isClosing = false;

        public event Action<Keys>? SecondaryKeyPressed;

        private const int Diameter = 240;
        private const int HubRadius = 42;
        private const int ScreenMargin = 16;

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
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.BackColor = Color.FromArgb(18, 18, 18);
            this.Opacity = 0; // start invisible
            this.Width = Diameter;
            this.Height = Diameter;
            this.ShowInTaskbar = false;
            this.DoubleBuffered = true;

            var workArea = Screen.PrimaryScreen.WorkingArea;
            this.Location = new Point(workArea.Left + ScreenMargin, workArea.Top + ScreenMargin);

            this.Resize += (s, e) => ApplyCircularRegion();

            // Interaction is unchanged from before: keyboard only.
            this.KeyPreview = true;
            this.KeyDown += (s, e) => SecondaryKeyPressed?.Invoke(e.KeyCode);

            this.Paint += OnPaint;

            this.Shown += (s, e) =>
            {
                ApplyCircularRegion();
                FadeIn();
            };

            // Guaranteed cleanup no matter how/why the form closes
            this.FormClosed += (s, e) =>
            {
                _fadeTimer?.Stop();
                _fadeTimer?.Dispose();
                _fadeTimer = null;

                _timeoutTimer?.Stop();
                _timeoutTimer?.Dispose();
                _timeoutTimer = null;

                this.Region?.Dispose();
            };
        }

        public new void Show()
        {
            base.Show();
            this.Activate(); // force focus so KeyDown actually fires
        }

        private void ApplyCircularRegion()
        {
            var oldRegion = this.Region;

            var path = new GraphicsPath();
            path.AddEllipse(0, 0, this.Width, this.Height);
            this.Region = new Region(path);

            oldRegion?.Dispose();
        }

        private void OnPaint(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float cx = this.Width / 2f;
            float cy = this.Height / 2f;
            float outerRadius = Diameter / 2f - 1f;

            using var dividerPen = new Pen(Color.FromArgb(60, 255, 255, 255), 1f);
            using var sliceBrush = new SolidBrush(Color.FromArgb(28, 28, 28));
            using var textBrush = new SolidBrush(Color.White);
            using var shortFont = new Font("Segoe UI", 14, FontStyle.Bold);
            using var descFont = new Font("Segoe UI", 8, FontStyle.Regular);
            using var centerFormat = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };

            var outerRect = new RectangleF(cx - outerRadius, cy - outerRadius, outerRadius * 2, outerRadius * 2);

            foreach (var option in _options)
            {
                float startAngle = option.CenterAngle - 45f;

                using var slicePath = new GraphicsPath();
                slicePath.AddPie(outerRect.X, outerRect.Y, outerRect.Width, outerRect.Height, startAngle, 90f);
                g.FillPath(sliceBrush, slicePath);
                g.DrawPath(dividerPen, slicePath);

                // Label position: partway between hub edge and outer edge.
                float labelRadius = HubRadius + (outerRadius - HubRadius) * 0.62f;
                double rad = option.CenterAngle * Math.PI / 180.0;
                float labelX = cx + labelRadius * (float)Math.Cos(rad);
                float labelY = cy + labelRadius * (float)Math.Sin(rad);

                var shortSize = g.MeasureString(option.Short, shortFont);
                var descSize = g.MeasureString(option.Description, descFont);
                float totalHeight = shortSize.Height + descSize.Height - 2f;

                g.DrawString(option.Short, shortFont, textBrush,
                    labelX, labelY - totalHeight / 2f + shortSize.Height / 2f, centerFormat);
                g.DrawString(option.Description, descFont, textBrush,
                    labelX, labelY + totalHeight / 2f - descSize.Height / 2f, centerFormat);
            }

            // Hub: filled circle with a hamburger-style glyph, purely decorative.
            using var hubBrush = new SolidBrush(Color.FromArgb(240, 240, 240));
            g.FillEllipse(hubBrush, cx - HubRadius, cy - HubRadius, HubRadius * 2, HubRadius * 2);

            using var hubPen = new Pen(Color.FromArgb(60, 60, 60), 2.2f);
            float lineWidth = HubRadius * 0.7f;
            for (int line = -1; line <= 1; line++)
            {
                float y = cy + line * (HubRadius * 0.28f);
                g.DrawLine(hubPen, cx - lineWidth / 2f, y, cx + lineWidth / 2f, y);
            }
        }

        private void FadeIn()
        {
            _opacity = 0f;
            _fadeTimer = new Timer { Interval = 15 };
            _fadeTimer.Tick += (s, e) =>
            {
                if (this.IsDisposed) { _fadeTimer?.Stop(); return; }

                if (_opacity < 1f)
                {
                    _opacity = Math.Min(1f, _opacity + 0.1f);
                    this.Opacity = _opacity;
                }
                else
                {
                    _fadeTimer?.Stop();
                    StartTimeout(); // begin auto-close countdown
                }
            };
            _fadeTimer.Start();
        }

        private void StartTimeout()
        {
            _timeoutTimer = new Timer { Interval = 5000 }; // 5 seconds
            _timeoutTimer.Tick += (s, e) =>
            {
                if (this.IsDisposed) { _timeoutTimer?.Stop(); return; }

                _timeoutTimer?.Stop();
                CloseWithFade();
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

            _opacity = 1f;
            _fadeTimer = new Timer { Interval = 15 };
            _fadeTimer.Tick += (s, e) =>
            {
                if (this.IsDisposed) { _fadeTimer?.Stop(); return; }

                if (_opacity > 0f)
                {
                    _opacity = Math.Max(0f, _opacity - 0.1f);
                    this.Opacity = _opacity;
                }
                else
                {
                    _fadeTimer?.Stop();
                    this.Close();        // triggers FormClosed cleanup above
                    onClosed?.Invoke();  // now safe: overlay is fully gone
                }
            };
            _fadeTimer.Start();
        }
    }
}