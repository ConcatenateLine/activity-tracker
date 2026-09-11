using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using ActivityTracker.Win32;
using Timer = System.Windows.Forms.Timer;

namespace ActivityTracker.UI
{
    /// <summary>
    /// A borderless, top-center notch-style notification.
    /// Lifecycle: the complete notch stack slides down from above the screen,
    /// holds while visible (paused while hovered), then slides straight back
    /// up and closes. There is no resize, morph, or expand/collapse animation.
    ///
    /// Content: a "Last activity" section (recent work items), then two
    /// columns - latest notes (left) and last clipboard copies, click to
    /// re-copy (right). Every section is conditional on having data.
    /// </summary>
    public class ResumeNotification : Form
    {
        #nullable enable
        
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int SW_SHOWNOACTIVATE = 4;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        private const int WS_EX_COMPOSITED = 0x02000000;

        private const int SlideDurationMs = 280;

        private System.Diagnostics.Stopwatch? _animStopwatch;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int X,
            int Y,
            int cx,
            int cy,
            uint uFlags);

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

        // --- Shape / sizing ---
        private const int ExpandedWidth = 560;
        private const int MaxExpandedRadius = 20;
        // Large inward/concave top corners, matching the screen-attached
        // notch silhouette from the reference.
        private const int NotchTopInset = 20;
        private const int NotchTopCurveDepth = 20;
        private const int TopRestMargin = 0;

        // Notch stack geometry. The top bar and each content card are separate
        // surfaces, with the dark background visible in the gaps between them.
        private const int NotchBarWidth = 390;
        private const int NotchBarHeight = 42;
        private const int CardGap = 8;
        private const int OuterPadding = 10;
        private const int CardPadding = 12;
        private const int CardRadius = 14;
        private const int ContainerBorderWidth = 1;

        private const int HoldDurationMs = 9500;

        private const int MaxCopyChars = 300;
        private const int CloseGlyphRightMargin = 20;

        private Timer? _phaseTimer;
        private bool _isClosing = false;
        private bool _isHovering = false;
        private bool _isHoldPhaseActive = false;
        private int _restTop;
        private int _expandedHeight;
        private Rectangle _workArea;

        private readonly List<Control> _expandedControls = new();

        // == Singleton pattern for ResumeNotification ==
        private static ResumeNotification? _currentInstance;

        public static void ShowSingle(IReadOnlyList<ActivityItem> work,
            IReadOnlyList<ActivityItem> notes, IReadOnlyList<ActivityItem> copies)
        {
            if (_currentInstance is { IsDisposed: false })
            {
                // Bring it visually to the front WITHOUT activating it — this
                // notification must never steal keyboard focus (see constructor).
                SetWindowPos(
                    _currentInstance.Handle,
                    HWND_TOPMOST,
                    _currentInstance.Left,
                    _currentInstance.Top,
                    _currentInstance.Width,
                    _currentInstance.Height,
                    SWP_NOACTIVATE | SWP_SHOWWINDOW);

                return;
            }

            _currentInstance = new ResumeNotification(work, notes, copies);
            _currentInstance.ShowSlide();
        }

        public ResumeNotification(IReadOnlyList<ActivityItem> work,
            IReadOnlyList<ActivityItem> notes, IReadOnlyList<ActivityItem> copies)
        {
            UiStyle.ThemeChanged += OnThemeChanged;

            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.BackColor = UiStyle.NotchBackground;

            // Passive notification: the window must NEVER become the
            // foreground/active window. This is important because otherwise
            // the application the user is typing in can lose keyboard focus.
            this.SetStyle(ControlStyles.Selectable, false);
            this.DoubleBuffered = true;

            this.Width = ExpandedWidth;
            BuildExpandedContent(work, notes, copies); // fixed notch layout; content is visible for slide animation

            // Hover pauses only the hold timer. Entrance and exit remain simple
            // vertical slides; the notification never resizes or morphs.
            this.MouseEnter += (s, e) =>
            {
                _isHovering = true;
                if (_isHoldPhaseActive) _phaseTimer?.Stop();
            };

            this.MouseLeave += (s, e) =>
            {
                _isHovering = false;
                if (_isHoldPhaseActive && !_isClosing) StartHold();
            };

            this.FormClosed += (s, e) =>
            {
                UiStyle.ThemeChanged -= OnThemeChanged; // avoid a static event leak

                _phaseTimer?.Stop();
                _phaseTimer?.Dispose();
                _phaseTimer = null;

                this.Region?.Dispose();
                if (_currentInstance == this)
                    _currentInstance = null;
            };
        }

        private void OnThemeChanged()
        {
            if (InvokeRequired) { BeginInvoke(OnThemeChanged); return; }
            UiStyle.RetintTree(this);
            // plus any window-specific re-tinting: selected tab button colors,
            // the Paint-based border colors on cards/textboxes, etc.
        }


        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE;
                cp.ExStyle |= WS_EX_COMPOSITED; // composite all child controls as one unit while sliding
                return cp;
            }
        }

        /// <summary>
        /// Animates the window's Top position from <paramref name="fromTop"/> to
        /// <paramref name="toTop"/> over <paramref name="durationMs"/>, using an
        /// ease-out curve (fast start, gentle settle) and elapsed real time rather
        /// than a fixed pixel-per-tick step, so speed stays consistent regardless
        /// of system load or timer jitter. Movement goes through SetWindowPos to
        /// preserve the no-activate/topmost guarantees used elsewhere in this class.
        /// </summary>
        private void AnimateSlide(int fromTop, int toTop, int durationMs, Action? onComplete)
        {
            _phaseTimer?.Stop();
            _phaseTimer?.Dispose();

            _animStopwatch = System.Diagnostics.Stopwatch.StartNew();

            _phaseTimer = new Timer { Interval = 15 }; // ~60fps
            _phaseTimer.Tick += (s, e) =>
            {
                if (IsDisposed) { _phaseTimer?.Stop(); return; }

                double t = Math.Min(1.0, _animStopwatch!.Elapsed.TotalMilliseconds / durationMs);
                double eased = 1 - Math.Pow(1 - t, 3); // ease-out cubic

                int newTop = fromTop + (int)((toTop - fromTop) * eased);

                SetWindowPos(
                    Handle, HWND_TOPMOST,
                    Left, newTop, Width, Height,
                    SWP_NOACTIVATE | SWP_NOSIZE);

                if (t >= 1.0)
                {
                    _phaseTimer?.Stop();
                    _phaseTimer?.Dispose();
                    _phaseTimer = null;

                    SetWindowPos(
                        Handle, HWND_TOPMOST,
                        Left, toTop, Width, Height,
                        SWP_NOACTIVATE | SWP_NOSIZE);

                    onComplete?.Invoke();
                }
            };
            _phaseTimer.Start();
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_MOUSEACTIVATE = 0x0021;
            const int MA_NOACTIVATE = 0x0003;

            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }

            base.WndProc(ref m);
        }

        private void BuildExpandedContent(IReadOnlyList<ActivityItem> work,
            IReadOnlyList<ActivityItem> notes, IReadOnlyList<ActivityItem> copies)
        {
            // Fixed notch layout: the top bar sits in the screen-attached
            // notch, while all inner cards are constrained to the narrower
            // content corridor created by the concave top corners. This is
            // important: the outer Region clips anything outside that corridor.
            int y = 0;

            int contentX = NotchTopInset + OuterPadding;
            int contentWidth = ExpandedWidth - (NotchTopInset * 2) - (OuterPadding * 2);

            // Keep the header centered inside the same visible corridor.
            int barWidth = Math.Min(NotchBarWidth, ExpandedWidth - NotchTopInset * 2);
            int barX = (ExpandedWidth - barWidth) / 2;

            var notchBar = new Panel
            {
                Location = new Point(barX, y),
                Size = new Size(barWidth, NotchBarHeight),
                BackColor = UiStyle.NotchBar,
                Visible = true
            };
            UiStyle.ApplyTopAnchoredRegion(notchBar, NotchBarHeight / 2);
            this.Controls.Add(notchBar);
            _expandedControls.Add(notchBar);

            var icon = new PictureBox
            {
                Image = IconGenerator.CreateActivityIcon(),
                Size = new Size(18, 18),
                SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(12, 12),
                BackColor = UiStyle.NotchBar
            };
            notchBar.Controls.Add(icon);

            var title = new Label
            {
                Text = "Resume",
                Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(38, 0),
                Size = new Size(150, NotchBarHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.NotchBar
            };
            notchBar.Controls.Add(title);

            var closeGlyph = UiStyle.CreateCloseGlyph(() => Dismiss());
            closeGlyph.Size = new Size(28, 28);
            closeGlyph.Location = new Point(barWidth - 34, 7);
            notchBar.Controls.Add(closeGlyph);

            y = NotchBarHeight + CardGap;

            if (work.Count > 0)
            {
                int height = 38 + Math.Min(3, work.Count) * 22 + CardPadding;
                var card = CreateCard(new Rectangle(
                    contentX, y, contentWidth, height));
                AddCardHeader(card, "Last activity");

                int itemY = 34;
                foreach (var workItem in work.Take(3))
                {
                    var label = CreateCardLabel(
                        $"Recent work on {workItem.Text}",
                        new Point(CardPadding, itemY),
                        new Size(card.Width - CardPadding * 2, 20),
                        9f);
                    card.Controls.Add(label);
                    itemY += 22;
                }

                this.Controls.Add(card);
                _expandedControls.Add(card);
                y += height + CardGap;
            }

            bool hasNotes = notes.Count > 0;
            bool hasCopies = copies.Count > 0;

            if (hasNotes || hasCopies)
            {
                int availableWidth = contentWidth;
                int columnWidth = hasNotes && hasCopies
                    ? (availableWidth - CardGap) / 2
                    : availableWidth;

                int notesHeight = hasNotes
                    ? 38 + Math.Min(5, notes.Count) * 20 + CardPadding
                    : 0;
                int copiesHeight = hasCopies
                    ? 38 + Math.Min(5, copies.Count) * 32 + CardPadding
                    : 0;
                int cardHeight = Math.Max(notesHeight, copiesHeight);

                if (hasNotes)
                {
                    var notesCard = CreateCard(new Rectangle(
                        contentX, y, columnWidth, cardHeight));
                    AddCardHeader(notesCard, "Latest notes");

                    int noteY = 34;
                    foreach (var note in notes.Take(5))
                    {
                        var label = CreateCardLabel(
                            $"• {Truncate(note.Text, 52)}",
                            new Point(CardPadding, noteY),
                            new Size(columnWidth - CardPadding * 2, 18),
                            8.5f);
                        notesCard.Controls.Add(label);
                        noteY += 20;
                    }

                    this.Controls.Add(notesCard);
                    _expandedControls.Add(notesCard);
                }

                if (hasCopies)
                {
                    int rightX = contentX + columnWidth + CardGap;
                    var copiesCard = CreateCard(new Rectangle(
                        rightX, y, columnWidth, cardHeight));
                    AddCardHeader(copiesCard, "Last copies");

                    int copyY = 34;
                    foreach (var copy in copies.Take(5))
                    {
                        var copyPanel = new Panel
                        {
                            Location = new Point(CardPadding, copyY),
                            Size = new Size(columnWidth - CardPadding * 2, 28),
                            BackColor = UiStyle.CopyBackground,
                            Cursor = Cursors.Hand
                        };
                        UiStyle.ApplyRoundedRegion(copyPanel, 8);

                        var copyLabel = new Label
                        {
                            Text = Truncate(copy.Text, MaxCopyChars),
                            Font = new Font("Segoe UI", 8.5f),
                            ForeColor = UiStyle.TextPrimary,
                            Location = new Point(8, 0),
                            Size = new Size(copyPanel.Width - 16, copyPanel.Height),
                            TextAlign = ContentAlignment.MiddleLeft,
                            AutoEllipsis = true,
                            Cursor = Cursors.Hand,
                            BackColor = UiStyle.CopyBackground
                        };

                        copyPanel.Controls.Add(copyLabel);
                        copyPanel.Click += (s, e) => CopyToClipboard(copy.Text, copyLabel);
                        copyLabel.Click += (s, e) => CopyToClipboard(copy.Text, copyLabel);

                        EventHandler enter = (s, e) =>
                        {
                            copyPanel.BackColor = UiStyle.HoverBackground;
                            copyLabel.BackColor = UiStyle.HoverBackground;
                            copyLabel.ForeColor = UiStyle.HoverText;
                        };
                        EventHandler leave = (s, e) =>
                        {
                            copyPanel.BackColor = UiStyle.CopyBackground;
                            copyLabel.BackColor = UiStyle.CopyBackground;
                            copyLabel.ForeColor = UiStyle.TextPrimary;
                        };

                        copyPanel.MouseEnter += enter;
                        copyPanel.MouseLeave += leave;
                        copyLabel.MouseEnter += enter;
                        copyLabel.MouseLeave += leave;

                        copiesCard.Controls.Add(copyPanel);
                        copyY += 32;
                    }

                    this.Controls.Add(copiesCard);
                    _expandedControls.Add(copiesCard);
                }

                y += cardHeight + CardGap;
            }

            if (!hasNotes && !hasCopies && work.Count == 0)
            {
                var emptyCard = CreateCard(new Rectangle(
                    contentX, y, contentWidth, 58));
                var emptyLabel = new Label
                {
                    Text = "No recent activity to show.",
                    Font = new Font("Segoe UI", 9),
                    ForeColor = UiStyle.TextSecondary,
                    Location = new Point(CardPadding, 0),
                    Size = new Size(emptyCard.Width - CardPadding * 2, emptyCard.Height),
                    TextAlign = ContentAlignment.MiddleLeft,
                    BackColor = UiStyle.CardBackground
                };
                emptyCard.Controls.Add(emptyLabel);
                this.Controls.Add(emptyCard);
                _expandedControls.Add(emptyCard);
                y += emptyCard.Height + CardGap;
            }

            _expandedHeight = y + OuterPadding;
        }

        private Panel CreateCard(Rectangle bounds)
        {
            var card = new Panel
            {
                Location = bounds.Location,
                Size = bounds.Size,
                BackColor = UiStyle.CardBackground,
                Visible = true
            };

            UiStyle.ApplyRoundedRegion(card, CardRadius);
            card.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.ContainerBorder, ContainerBorderWidth);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, card.Width - 1, card.Height - 1), CardRadius);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, path);
            };

            return card;
        }

        private void AddCardHeader(Panel card, string text)
        {
            var header = new Label
            {
                Text = text,
                Font = new Font("Segoe UI Semibold", 8f, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(CardPadding, 8),
                Size = new Size(card.Width - CardPadding * 2, 20),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.CardBackground
            };
            card.Controls.Add(header);
        }

        private Label CreateCardLabel(string text, Point location, Size size, float fontSize)
        {
            return new Label
            {
                Text = text,
                Font = new Font("Segoe UI", fontSize),
                ForeColor = UiStyle.TextPrimary,
                Location = location,
                Size = size,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                BackColor = UiStyle.CardBackground
            };
        }

        private static string Truncate(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxChars) return text;
            return text.Substring(0, maxChars - 1) + "…";
        }

        private void CopyToClipboard(string text, Label sourceLabel)
        {
            try
            {
                Clipboard.SetText(text);

                var originalText = sourceLabel.Text;
                sourceLabel.Text = "Copied to clipboard!";

                var revertTimer = new Timer { Interval = 900 };
                revertTimer.Tick += (s, e) =>
                {
                    revertTimer.Stop();
                    revertTimer.Dispose();
                    if (!sourceLabel.IsDisposed) sourceLabel.Text = originalText;
                };
                revertTimer.Start();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to copy to clipboard: {ex.Message}");
            }
        }

        // --- Fixed-size slide animation ---

        private void ApplyFrame()
        {
            this.Width = ExpandedWidth;
            this.Height = _expandedHeight;
            this.Left = _workArea.Left + (_workArea.Width - this.Width) / 2;
            this.Top = _restTop;
            UiStyle.ApplyNotchContainerRegion(this, NotchTopInset, NotchTopCurveDepth, MaxExpandedRadius);
        }

        // The complete notch is rendered at its final size. Only its vertical
        // position changes, producing the clean slide-down / slide-out motion.
       public void ShowSlide()
        {
            // Remember whatever the user was interacting with (e.g. NoteDialog's
            // textbox) before this notification appears, so we can hand focus
            // straight back — WS_EX_NOACTIVATE alone doesn't always guarantee
            // keyboard focus stays put when a new topmost window shows up.
            var previousForeground = Win32Interop.GetForegroundWindow();

            _workArea = Screen.PrimaryScreen.WorkingArea;
            _restTop = _workArea.Top + TopRestMargin;

            ApplyFrame();
            foreach (var control in _expandedControls)
                control.Visible = true;

            this.Top = _workArea.Top - this.Height;

            base.Show();
            ShowWindow(this.Handle, SW_SHOWNOACTIVATE);
            SetWindowPos(
                this.Handle,
                HWND_TOPMOST,
                this.Left,
                this.Top,
                this.Width,
                this.Height,
                SWP_NOACTIVATE | SWP_SHOWWINDOW);

            if (previousForeground != IntPtr.Zero && previousForeground != this.Handle)
                Win32Interop.SetForegroundWindow(previousForeground);

            StartSlideDown();
        }
        
        private void StartSlideDown()
        {
            int startTop = _workArea.Top - this.Height;
            AnimateSlide(startTop, _restTop, SlideDurationMs, StartHold);
        }

        private void StartHold()
        {
            _isHoldPhaseActive = true;

            _phaseTimer?.Stop();
            _phaseTimer?.Dispose();

            _phaseTimer = new Timer { Interval = HoldDurationMs };
            _phaseTimer.Tick += (s, e) =>
            {
                if (this.IsDisposed) { _phaseTimer?.Stop(); return; }
                if (_isHovering) return;

                _phaseTimer?.Stop();
                _isHoldPhaseActive = false;
                SlideOut();
            };
            _phaseTimer.Start();
        }

        private void SlideOut()
        {
            int offscreenTop = _workArea.Top - this.Height;
            AnimateSlide(this.Top, offscreenTop, SlideDurationMs, () => this.Close());
        }

        /// <summary>
        /// Dismisses the notification early (close glyph) by starting the
        /// same slide-out animation used after the normal hold period.
        /// </summary>
        public void Dismiss()
        {
            if (_isClosing) return;
            _isClosing = true;
            _isHoldPhaseActive = false;

            _phaseTimer?.Stop();
            _phaseTimer?.Dispose();
            _phaseTimer = null;

            if (!IsHandleCreated)
            {
                Close();
                return;
            }

            SlideOut();
        }
    }
}
