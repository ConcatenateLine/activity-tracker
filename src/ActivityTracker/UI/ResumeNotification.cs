using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace ActivityTracker.UI
{
    /// <summary>
    /// A borderless, rounded, dark "toast" that slides down from the top of
    /// the screen, holds for a few seconds, then slides back up and closes.
    /// Styled after the Windows virtual-desktop-switch notification.
    /// Shows the last few commands and notes as two labeled groups.
    /// </summary>
    public class ResumeNotification : Form
    {
        private const int CardWidth = 420;
        private const int CornerRadius = 14;
        private const int TopMargin = 24;      // final resting distance from top of screen
        private const int SlideStepPx = 10;
        private const int SlideIntervalMs = 12;
        private const int HoldDurationMs = 7500;

        private Timer? _slideTimer;
        private Timer? _holdTimer;
        private bool _isClosing = false;
        private int _targetTop;
        private int _startTop;

        public ResumeNotification(string title, IReadOnlyList<string> commands, IReadOnlyList<string> notes)
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.BackColor = Color.FromArgb(32, 32, 32);
            this.DoubleBuffered = true;
            this.Width = CardWidth;

            BuildContent(title, commands, notes);

            this.Resize += (s, e) => ApplyRoundedRegion();

            this.FormClosed += (s, e) =>
            {
                _slideTimer?.Stop();
                _slideTimer?.Dispose();
                _slideTimer = null;

                _holdTimer?.Stop();
                _holdTimer?.Dispose();
                _holdTimer = null;

                this.Region?.Dispose();
            };
        }

        private void BuildContent(string title, IReadOnlyList<string> commands, IReadOnlyList<string> notes)
        {
            const int paddingX = 20;
            const int paddingTop = 16;
            const int lineHeight = 24;
            const int headerHeight = 22;
            const int groupGap = 8;

            var titleLabel = new Label
            {
                Text = title,
                Font = new Font("Segoe UI", 11, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = false,
                Location = new Point(paddingX, paddingTop),
                Size = new Size(CardWidth - paddingX * 2, 24),
                TextAlign = ContentAlignment.MiddleLeft
            };
            this.Controls.Add(titleLabel);

            int y = paddingTop + 32;

            y = AddGroup(y, "COMMANDS", commands, paddingX, headerHeight, lineHeight, groupGap, s => $"CMD: {s}");
            y = AddGroup(y, "NOTES", notes, paddingX, headerHeight, lineHeight, groupGap, s => s);

            if (commands.Count == 0 && notes.Count == 0)
            {
                var emptyLabel = new Label
                {
                    Text = "No recent activity to show.",
                    Font = new Font("Segoe UI", 9),
                    ForeColor = Color.FromArgb(180, 180, 180),
                    Location = new Point(paddingX, y),
                    Size = new Size(CardWidth - paddingX * 2, lineHeight),
                    TextAlign = ContentAlignment.MiddleLeft
                };
                this.Controls.Add(emptyLabel);
                y += lineHeight;
            }

            this.Height = y + 16;
        }

        /// <summary>
        /// Adds a section header + its items (each prefixed with a chevron
        /// marker) if the group has any items. Returns the new y-offset.
        /// </summary>
        private int AddGroup(int y, string headerText, IReadOnlyList<string> items, int paddingX,
            int headerHeight, int lineHeight, int groupGap, Func<string, string> formatLine)
        {
            if (items.Count == 0) return y;

            var header = new Label
            {
                Text = headerText,
                Font = new Font("Segoe UI", 8, FontStyle.Bold),
                ForeColor = Color.FromArgb(150, 150, 150),
                Location = new Point(paddingX, y),
                Size = new Size(CardWidth - paddingX * 2, headerHeight),
                TextAlign = ContentAlignment.MiddleLeft
            };
            this.Controls.Add(header);
            y += headerHeight;

            foreach (var item in items)
            {
                var arrow = new Label
                {
                    Text = "▸",
                    Font = new Font("Segoe UI", 10, FontStyle.Bold),
                    ForeColor = Color.FromArgb(0, 153, 255),
                    Location = new Point(paddingX, y),
                    Size = new Size(18, lineHeight),
                    TextAlign = ContentAlignment.MiddleLeft
                };

                var text = new Label
                {
                    Text = Truncate(formatLine(item), 48),
                    Font = new Font("Segoe UI", 9),
                    ForeColor = Color.FromArgb(230, 230, 230),
                    Location = new Point(paddingX + 20, y),
                    Size = new Size(CardWidth - paddingX * 2 - 20, lineHeight),
                    TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = true
                };

                this.Controls.Add(arrow);
                this.Controls.Add(text);
                y += lineHeight;
            }

            y += groupGap;
            return y;
        }

        private static string Truncate(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxChars) return text;
            return text.Substring(0, maxChars - 1) + "…";
        }

        private void ApplyRoundedRegion()
        {
            var oldRegion = this.Region;

            var bounds = new Rectangle(0, 0, this.Width, this.Height);
            this.Region = new Region(RoundedRectPath(bounds, CornerRadius));

            oldRegion?.Dispose();
        }

        private static GraphicsPath RoundedRectPath(Rectangle bounds, int radius)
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
        /// Positions the toast off-screen above the work area, shows it,
        /// then animates it sliding down into view, holding, and sliding
        /// back up before closing itself.
        /// </summary>
        public void ShowSlide()
        {
            var workArea = Screen.PrimaryScreen.WorkingArea;

            this.Left = workArea.Left + (workArea.Width - this.Width) / 2;
            _targetTop = workArea.Top + TopMargin;
            _startTop = workArea.Top - this.Height; // fully off-screen above

            this.Top = _startTop;
            ApplyRoundedRegion();

            base.Show();

            _slideTimer = new Timer { Interval = SlideIntervalMs };
            _slideTimer.Tick += (s, e) =>
            {
                if (this.IsDisposed) { _slideTimer?.Stop(); return; }

                int newTop = Math.Min(_targetTop, this.Top + SlideStepPx);
                this.Top = newTop;

                if (newTop >= _targetTop)
                {
                    _slideTimer?.Stop();
                    StartHoldTimer();
                }
            };
            _slideTimer.Start();
        }

        private void StartHoldTimer()
        {
            _holdTimer = new Timer { Interval = HoldDurationMs };
            _holdTimer.Tick += (s, e) =>
            {
                if (this.IsDisposed) { _holdTimer?.Stop(); return; }

                _holdTimer?.Stop();
                CloseWithSlideUp();
            };
            _holdTimer.Start();
        }

        /// <summary>
        /// Slides the toast back up off-screen, then closes it. Safe to call
        /// even mid-slide-down or mid-hold (e.g. user dismisses it early).
        /// </summary>
        public void CloseWithSlideUp(Action? onClosed = null)
        {
            if (_isClosing)
            {
                onClosed?.Invoke();
                return;
            }
            _isClosing = true;

            _slideTimer?.Stop();
            _holdTimer?.Stop();

            _slideTimer = new Timer { Interval = SlideIntervalMs };
            _slideTimer.Tick += (s, e) =>
            {
                if (this.IsDisposed) { _slideTimer?.Stop(); return; }

                int newTop = Math.Max(_startTop, this.Top - SlideStepPx);
                this.Top = newTop;

                if (newTop <= _startTop)
                {
                    _slideTimer?.Stop();
                    this.Close();        // triggers FormClosed cleanup above
                    onClosed?.Invoke();
                }
            };
            _slideTimer.Start();
        }
    }
}
