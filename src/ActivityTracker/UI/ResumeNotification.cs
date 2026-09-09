using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace ActivityTracker.UI
{
    /// <summary>
    /// A borderless, rounded, dark "toast" that slides down from the top of
    /// the screen, holds for a few seconds, then slides back up and closes.
    /// Shows last activity section with recent work, followed by two columns:
    /// latest notes (left) and last clipboard copies truncated to 300 chars (right).
    /// </summary>
    public class ResumeNotification : Form
    {
        public enum ActivityKind { Work, Command, Note, Copy }

        public readonly struct ActivityItem
        {
            public string Text { get; }
            public DateTime Timestamp { get; }
            public ActivityKind Kind { get; }

            public ActivityItem(string text, DateTime timestamp, ActivityKind kind)
            {
                Text = text;
                Timestamp = timestamp;
                Kind = kind;
            }
        }

        private const int CardWidth = 420;
        private const int TopMargin = 24;      // final resting distance from top of screen
        private const int SlideStepPx = 10;
        private const int SlideIntervalMs = 12;
        private const int HoldDurationMs = 8500;
        private const int MaxContentChars = 70; // window titles run longer than note text
        private const int MaxCopyChars = 300; // truncate copy text to 300 characters
        private const int MaxRows = 3;

        private Timer? _slideTimer;
        private Timer? _holdTimer;
        private bool _isClosing = false;
        private int _targetTop;
        private int _startTop;
        private bool _isHovering = false;

        public ResumeNotification(string title, IReadOnlyList<ActivityItem> work,
            IReadOnlyList<ActivityItem> notes, IReadOnlyList<ActivityItem> copies)
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.BackColor = UiStyle.Background;
            this.DoubleBuffered = true;
            this.Width = CardWidth;

            BuildContent(title, work, notes, copies);

            this.Resize += (s, e) => UiStyle.ApplyRoundedRegion(this);

            // Add hover detection to pause auto-close
            this.MouseEnter += (s, e) =>
            {
                _isHovering = true;
                _holdTimer?.Stop();
            };

            this.MouseLeave += (s, e) =>
            {
                _isHovering = false;
                // Restart the hold timer when mouse leaves
                if (!_isClosing)
                {
                    StartHoldTimer();
                }
            };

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

        private void BuildContent(string title, IReadOnlyList<ActivityItem> work,
            IReadOnlyList<ActivityItem> notes, IReadOnlyList<ActivityItem> copies)
        {
            const int paddingX = 18;
            const int paddingTop = 12;
            const int headerRowHeight = 30;
            const int columnGap = 10;

            int y = paddingTop;

            // --- Card header: small icon + title + manual close ---
            var headerIcon = new PictureBox
            {
                Image = IconGenerator.CreateActivityIcon(),
                Size = new Size(18, 18),
                Location = new Point(paddingX, y + 4),
                SizeMode = PictureBoxSizeMode.Zoom
            };

            var titleLabel = new Label
            {
                Text = title,
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = false,
                Location = new Point(paddingX + 26, y),
                Size = new Size(CardWidth - paddingX * 2 - 26 - 32, headerRowHeight),
                TextAlign = ContentAlignment.MiddleLeft
            };

            var closeGlyph = UiStyle.CreateCloseGlyph(() => CloseWithSlideUp());
            closeGlyph.Location = new Point(CardWidth - 20 - closeGlyph.Width, y - 4);

            this.Controls.Add(headerIcon);
            this.Controls.Add(titleLabel);
            this.Controls.Add(closeGlyph);

            y += headerRowHeight + 6;

            // Divider under the header
            y = AddDivider(y, paddingX);
            y += 8;

            // --- Last activity section ---
            if (work.Count > 0)
            {
                var activityLabel = new Label
                {
                    Text = "Last activity:",
                    Font = new Font("Segoe UI", 8, FontStyle.Bold),
                    ForeColor = UiStyle.TextSecondary,
                    Location = new Point(paddingX, y),
                    Size = new Size(CardWidth - paddingX * 2, 16),
                    TextAlign = ContentAlignment.MiddleLeft
                };
                this.Controls.Add(activityLabel);
                y += 18;

                // Show work items in format: "recent work on Devin - TrayApp - Devin - ResumeNotification.cs"
                foreach (var workItem in work.Take(3))
                {
                    var workLabel = new Label
                    {
                        Text = $"recent work on {workItem.Text}",
                        Font = new Font("Segoe UI", 9),
                        ForeColor = UiStyle.TextPrimary,
                        Location = new Point(paddingX, y),
                        Size = new Size(CardWidth - paddingX * 2, 18),
                        TextAlign = ContentAlignment.MiddleLeft,
                        AutoEllipsis = true
                    };
                    this.Controls.Add(workLabel);
                    y += 18;
                }
                y += 6;
            }

            // Divider before columns
            y = AddDivider(y, paddingX);
            y += 8;

            // --- Two columns: Notes (left) and Copies (right) ---
            int contentWidth = CardWidth - paddingX * 2;
            int leftColumnWidth = (contentWidth - columnGap) / 2;
            int rightColumnWidth = contentWidth - leftColumnWidth - columnGap;

            // Calculate max height needed for both columns
            int leftColumnHeight = 0;
            int rightColumnHeight = 0;

            // Left column: Notes
            if (notes.Count > 0)
            {
                var notesHeader = new Label
                {
                    Text = "Latest notes:",
                    Font = new Font("Segoe UI", 8, FontStyle.Bold),
                    ForeColor = UiStyle.TextSecondary,
                    Location = new Point(paddingX, y),
                    Size = new Size(leftColumnWidth, 16),
                    TextAlign = ContentAlignment.MiddleLeft
                };
                this.Controls.Add(notesHeader);
                leftColumnHeight += 18;

                int noteY = y + 18;
                foreach (var note in notes.Take(5))
                {
                    var noteLabel = new Label
                    {
                        Text = $"• {Truncate(note.Text, 50)}",
                        Font = new Font("Segoe UI", 8.5f),
                        ForeColor = UiStyle.TextPrimary,
                        Location = new Point(paddingX, noteY),
                        Size = new Size(leftColumnWidth, 16),
                        TextAlign = ContentAlignment.MiddleLeft,
                        AutoEllipsis = true
                    };
                    this.Controls.Add(noteLabel);
                    noteY += 16;
                    leftColumnHeight += 16;
                }
            }

            // Right column: Copies
            if (copies.Count > 0)
            {
                var copiesHeader = new Label
                {
                    Text = "Last copies:",
                    Font = new Font("Segoe UI", 8, FontStyle.Bold),
                    ForeColor = UiStyle.TextSecondary,
                    Location = new Point(paddingX + leftColumnWidth + columnGap, y),
                    Size = new Size(rightColumnWidth, 16),
                    TextAlign = ContentAlignment.MiddleLeft
                };
                this.Controls.Add(copiesHeader);
                rightColumnHeight += 18;

                int copyY = y + 18;
                foreach (var copy in copies.Take(5))
                {
                    var copyPanel = new Panel
                    {
                        Location = new Point(paddingX + leftColumnWidth + columnGap, copyY),
                        Size = new Size(rightColumnWidth, 40), // Increased height for better click area
                        BackColor = Color.FromArgb(40, 40, 40), // Slightly darker than background
                        Cursor = Cursors.Hand,
                        Margin = new Padding(0, 2, 0, 2) // Increased spacing
                    };

                    var copyLabel = new Label
                    {
                        Text = Truncate(copy.Text, MaxCopyChars),
                        Font = new Font("Segoe UI", 8.5f),
                        ForeColor = UiStyle.TextPrimary,
                        Location = new Point(4, 6), // Better padding within panel
                        Size = new Size(rightColumnWidth - 8, 28), // 2 rows of text with padding
                        TextAlign = ContentAlignment.MiddleLeft,
                        AutoEllipsis = true,
                        Cursor = Cursors.Hand,
                        BackColor = Color.Transparent
                    };

                    copyPanel.Controls.Add(copyLabel);
                    
                    // Handle both panel and label events
                    copyPanel.Click += (s, e) => CopyToClipboard(copy.Text);
                    copyLabel.Click += (s, e) => CopyToClipboard(copy.Text);

                    // Panel hover effects
                    copyPanel.MouseEnter += (s, e) =>
                    {
                        copyPanel.BackColor = UiStyle.HoverBackground;
                        copyLabel.ForeColor = Color.White;
                        copyPanel.BorderStyle = BorderStyle.FixedSingle;
                    };

                    copyPanel.MouseLeave += (s, e) =>
                    {
                        copyPanel.BackColor = Color.FromArgb(40, 40, 40);
                        copyLabel.ForeColor = UiStyle.TextPrimary;
                        copyPanel.BorderStyle = BorderStyle.None;
                    };

                    // Label hover effects (to handle when hovering over text)
                    copyLabel.MouseEnter += (s, e) =>
                    {
                        copyPanel.BackColor = UiStyle.HoverBackground;
                        copyLabel.ForeColor = Color.White;
                        copyPanel.BorderStyle = BorderStyle.FixedSingle;
                    };

                    copyLabel.MouseLeave += (s, e) =>
                    {
                        copyPanel.BackColor = Color.FromArgb(40, 40, 40);
                        copyLabel.ForeColor = UiStyle.TextPrimary;
                        copyPanel.BorderStyle = BorderStyle.None;
                    };

                    this.Controls.Add(copyPanel);
                    copyY += 42; // 40 + 2 for spacing
                    rightColumnHeight += 42;
                }
            }

            // Add height of the taller column
            y += Math.Max(leftColumnHeight, rightColumnHeight);

            this.Height = y + 14;
        }



        private int AddDivider(int y, int paddingX)
        {
            var divider = new Panel
            {
                Location = new Point(paddingX, y),
                Size = new Size(CardWidth - paddingX * 2, 1),
                BackColor = UiStyle.Divider
            };
            this.Controls.Add(divider);
            return y + 1;
        }

        private static string Truncate(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxChars) return text;
            return text.Substring(0, maxChars - 1) + "…";
        }

        private void CopyToClipboard(string text)
        {
            try
            {
                Clipboard.SetText(text);
                
                // Visual feedback - temporarily change the cursor
                this.Cursor = Cursors.Default;
                
                // Optional: Show a brief tooltip or change color to indicate success
                // For now, the clipboard operation is silent but successful
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to copy to clipboard: {ex.Message}");
            }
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
            UiStyle.ApplyRoundedRegion(this);
            UiStyle.ApplyDropShadow(this);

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
            _holdTimer?.Stop();
            _holdTimer?.Dispose();
            
            _holdTimer = new Timer { Interval = HoldDurationMs };
            _holdTimer.Tick += (s, e) =>
            {
                if (this.IsDisposed) { _holdTimer?.Stop(); return; }

                // Don't auto-close if user is hovering
                if (_isHovering)
                {
                    return;
                }

                _holdTimer?.Stop();
                CloseWithSlideUp();
            };
            _holdTimer.Start();
        }

        /// <summary>
        /// Slides the toast back up off-screen, then closes it. Safe to call
        /// even mid-slide-down or mid-hold (e.g. the user dismisses it early
        /// via the close glyph).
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
