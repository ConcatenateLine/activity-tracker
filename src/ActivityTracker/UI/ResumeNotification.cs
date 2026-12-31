using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
    /// Content: a full-width notch bar ("Resume · away X min"), then one card
    /// with three side-by-side sections — last activity, latest notes and last
    /// clipboard copies (click a copy chip to re-copy) — each row a compact
    /// timestamped chip. An all-empty state gets its own centered card.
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
        private const int ExpandedWidth = 960;
        private const int BottomRadius = 20;
        // Concave "inverted round" top corners — the signature notch silhouette.
        // Wide elliptical scoop (cornerWidth >> cornerHeight) reads as the
        // classic notch rather than a symmetric round.
        private const int NotchTopInset = 72;
        private const int NotchTopCurveDepth = 58;
        private const int TopRestMargin = 0;

        // Notch stack geometry. The top bar spans the full width; the content
        // card and footer sit below it on the notch background.
        private const int NotchBarHeight = 42;
        private const int CardGap = 8;
        private const int OuterPadding = 10;
        private const int CardPadding = 12;
        private const int ColumnGap = 12;
        private const int CardRadius = 14;
        private const int ContainerBorderWidth = 1;

        private const int ColumnHeaderHeight = 18;
        private const int ColumnHeaderGap = 7;
        private const int ChipHeight = 28;
        private const int ChipGap = 6;
        private const int MaxRowsPerColumn = 4;
        private const int ChipRadius = 8;

        private const int HoldDurationMs = 9500;

        private const int CloseGlyphSize = 28;

        private Timer? _phaseTimer;
        private Timer? _awayTimer;
        private Label? _awayLabel;
        private bool _isClosing = false;
        private bool _isHovering = false;
        private bool _isHoldPhaseActive = false;
        private int _restTop;
        private int _expandedHeight;
        private Rectangle _workArea;

        private readonly List<Control> _expandedControls = new();

        private IReadOnlyList<ActivityItem> _work = Array.Empty<ActivityItem>();
        private IReadOnlyList<ActivityItem> _notes = Array.Empty<ActivityItem>();
        private IReadOnlyList<ActivityItem> _copies = Array.Empty<ActivityItem>();
        private DateTime _idleStartedAt = DateTime.MinValue;
        private Action? _onViewAll;

        // == Singleton pattern for ResumeNotification ==
        private static ResumeNotification? _currentInstance;

        public static void ShowSingle(IReadOnlyList<ActivityItem> work,
            IReadOnlyList<ActivityItem> notes, IReadOnlyList<ActivityItem> copies,
            DateTime idleStartedAt, Action? onViewAll = null)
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

            _currentInstance = new ResumeNotification(work, notes, copies, idleStartedAt, onViewAll);
            _currentInstance.ShowSlide();
        }

        public ResumeNotification(IReadOnlyList<ActivityItem> work,
            IReadOnlyList<ActivityItem> notes, IReadOnlyList<ActivityItem> copies,
            DateTime idleStartedAt, Action? onViewAll = null)
        {
            UiStyle.ThemeChanged += OnThemeChanged;

            _work = work;
            _notes = notes;
            _copies = copies;
            _idleStartedAt = idleStartedAt;
            _onViewAll = onViewAll;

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
            BuildExpandedContent(); // fixed notch layout; content is visible for slide animation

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

            // Rebuild the whole content tree: chips, cards and labels all read
            // UiStyle colors at creation time, so a rebuild is the simplest
            // way to guarantee every surface repaints in the new theme.
            foreach (var control in _expandedControls)
            {
                this.Controls.Remove(control);
                control.Dispose();
            }
            _expandedControls.Clear();
            _awayLabel = null;

            BackColor = UiStyle.NotchBackground;
            BuildExpandedContent();
            StartAwayTimer();
        }

        private string FormatAwayText()
        {
            if (_idleStartedAt == DateTime.MinValue) return string.Empty;
            var elapsed = DateTime.Now - _idleStartedAt;
            if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
            int minutes = (int)elapsed.TotalMinutes;
            int seconds = elapsed.Seconds;
            return $"away {minutes} min {seconds} sec";
        }

        private void StartAwayTimer()
        {
            _awayTimer?.Stop();
            _awayTimer?.Dispose();
            _awayTimer = null;

            if (_awayLabel == null || _awayLabel.IsDisposed || _idleStartedAt == DateTime.MinValue) return;

            _awayLabel.Text = FormatAwayText();
            _awayTimer = new Timer { Interval = 1000 };
            _awayTimer.Tick += (s, e) =>
            {
                if (IsDisposed || _awayLabel == null || _awayLabel.IsDisposed)
                {
                    _awayTimer?.Stop();
                    return;
                }
                _awayLabel.Text = FormatAwayText();
            };
            _awayTimer.Start();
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

        // Content corridor: child HWNDs aren't clipped by the form Region, so
        // everything must be positioned inside the area left by the concave
        // top corners manually. The bar, card and footer all share these
        // bounds so their left/right edges line up.
        private const int ContentX = NotchTopInset + OuterPadding;
        private const int ContentWidth = ExpandedWidth - NotchTopInset * 2 - OuterPadding * 2;
        private const int BarX = ContentX;
        private const int BarWidth = ContentWidth;
        private const int BarBottomRadius = 16;

        private int ColumnWidth =>
            (ContentWidth - CardPadding * 2 - ColumnGap * 2) / 3;

        private const int SummaryCardHeight = CardPadding + ColumnHeaderHeight
            + ColumnHeaderGap + MaxRowsPerColumn * ChipHeight
            + (MaxRowsPerColumn - 1) * ChipGap + CardPadding;
        private const int EmptyCardHeight = 132;
        private const int FooterHeight = 22;

        private void BuildExpandedContent()
        {
            // Fixed notch layout: a full-width bar flush with the screen top,
            // one card holding three side-by-side timestamped sections, and a
            // footer row on the notch background.
            int y = 0;

            var notchBar = new Panel
            {
                Location = new Point(BarX, y),
                Size = new Size(BarWidth, NotchBarHeight),
                BackColor = UiStyle.NotchBar
            };
            UiStyle.ApplyTopAnchoredRegion(notchBar, BarBottomRadius);
            this.Controls.Add(notchBar);
            _expandedControls.Add(notchBar);

            var badge = new AccentBadge
            {
                Text = "AT",
                Font = AppFonts.MicroBold,
                ForeColor = UiStyle.Background,
                Location = new Point(16, 12),
                Size = new Size(18, 18)
            };
            notchBar.Controls.Add(badge);

            var title = new Label
            {
                Text = "Resume",
                Font = AppFonts.Title,
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(42, 0),
                Size = new Size(72, NotchBarHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.NotchBar
            };
            notchBar.Controls.Add(title);

            bool hasContent = _work.Count > 0 || _notes.Count > 0 || _copies.Count > 0;

            _awayLabel = new Label
            {
                Text = FormatAwayText(),
                Font = AppFonts.Get(9.5f, FontStyle.Italic),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(118, 0),
                Size = new Size(220, NotchBarHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.NotchBar,
                Visible = hasContent && _idleStartedAt != DateTime.MinValue
            };
            notchBar.Controls.Add(_awayLabel);

            var closeGlyph = UiStyle.CreateCloseGlyph(() => Dismiss());
            closeGlyph.Size = new Size(CloseGlyphSize, CloseGlyphSize);
            closeGlyph.Location = new Point(BarWidth - 16 - CloseGlyphSize, 7);
            closeGlyph.BackColor = UiStyle.NotchBar;
            notchBar.Controls.Add(closeGlyph);

            y = NotchBarHeight + CardGap;
            int cardWidth = ContentWidth;

            if (!hasContent)
            {
                BuildEmptyCard(new Rectangle(ContentX, y, cardWidth, EmptyCardHeight));
                y += EmptyCardHeight + CardGap;
            }
            else
            {
                var card = CreateCard(new Rectangle(ContentX, y, cardWidth, SummaryCardHeight));
                AddSummaryColumns(card);
                this.Controls.Add(card);
                _expandedControls.Add(card);
                y += SummaryCardHeight + CardGap;

                BuildFooter(y);
                y += FooterHeight;
            }

            _expandedHeight = y + OuterPadding;
        }

        private void AddSummaryColumns(Panel card)
        {
            AddColumn(card, 0, "LAST ACTIVITY", null, _work, false);
            AddColumn(card, 1, "LATEST NOTES", null, _notes, false);
            AddColumn(card, 2, "LAST COPIES", "· click to re-copy", _copies, true);
        }

        private void AddColumn(Panel card, int index, string header, string? suffix,
            IReadOnlyList<ActivityItem> items, bool isCopy)
        {
            int colX = CardPadding + index * (ColumnWidth + ColumnGap);

            var headerLabel = new Label
            {
                Text = header,
                Font = AppFonts.Get(9.5f),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(colX, CardPadding),
                Size = new Size(ColumnWidth, ColumnHeaderHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.CardBackground
            };
            card.Controls.Add(headerLabel);

            if (!string.IsNullOrEmpty(suffix))
            {
                int headerWidth = TextRenderer.MeasureText(header, headerLabel.Font).Width;
                card.Controls.Add(new Label
                {
                    Text = suffix,
                    Font = AppFonts.Get(8f),
                    ForeColor = UiStyle.TextSecondary,
                    Location = new Point(colX + headerWidth + 6, CardPadding + 4),
                    AutoSize = true,
                    BackColor = UiStyle.CardBackground
                });
            }

            int rowY = CardPadding + ColumnHeaderHeight + ColumnHeaderGap;
            foreach (var item in items.Take(MaxRowsPerColumn))
            {
                card.Controls.Add(CreateChip(
                    new Rectangle(colX, rowY, ColumnWidth, ChipHeight),
                    item, CollapseWhitespace(item.Text), isCopy));
                rowY += ChipHeight + ChipGap;
            }
        }

        private Control CreateChip(Rectangle bounds, ActivityItem item, string text, bool isCopy)
        {
            var chip = new Panel
            {
                Location = bounds.Location,
                Size = bounds.Size,
                BackColor = isCopy ? UiStyle.CopyBackground : UiStyle.BackgroundAlt,
                Cursor = isCopy ? Cursors.Hand : Cursors.Default
            };
            UiStyle.ApplyRoundedRegion(chip, ChipRadius);
            chip.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.Border, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, chip.Width - 1, chip.Height - 1), ChipRadius);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, path);
            };

            const int padX = 9;
            const int timeWidth = 44;

            var textLabel = new Label
            {
                Text = string.IsNullOrWhiteSpace(text) ? "(empty)" : text,
                Font = AppFonts.Get(9.5f),
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(padX, 0),
                Size = new Size(bounds.Width - padX * 2 - timeWidth - 4, bounds.Height),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                BackColor = chip.BackColor,
                Cursor = chip.Cursor
            };

            var timeLabel = new Label
            {
                Text = item.Timestamp.ToString("HH:mm"),
                Font = AppFonts.Get(8f),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(bounds.Width - padX - timeWidth, 0),
                Size = new Size(timeWidth, bounds.Height),
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = chip.BackColor
            };

            chip.Controls.Add(textLabel);
            chip.Controls.Add(timeLabel);

            if (isCopy)
            {
                void SetChipColor(Color c)
                {
                    chip.BackColor = c;
                    textLabel.BackColor = c;
                    timeLabel.BackColor = c;
                }

                EventHandler enter = (s, e) => SetChipColor(UiStyle.HoverBackground);
                EventHandler leave = (s, e) => SetChipColor(UiStyle.CopyBackground);
                chip.MouseEnter += enter;
                textLabel.MouseEnter += enter;
                timeLabel.MouseEnter += enter;
                chip.MouseLeave += leave;
                textLabel.MouseLeave += leave;
                timeLabel.MouseLeave += leave;

                EventHandler copy = (s, e) => CopyToClipboard(item.Text, textLabel);
                chip.Click += copy;
                textLabel.Click += copy;
            }

            return chip;
        }

        private void BuildEmptyCard(Rectangle bounds)
        {
            var card = CreateCard(bounds);
            int cx = card.Width / 2;

            var moon = new Panel
            {
                Location = new Point(cx - 20, CardPadding + 4),
                Size = new Size(40, 40),
                BackColor = UiStyle.BackgroundAlt
            };
            UiStyle.ApplyRoundedRegion(moon, 20);
            moon.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.Border, 1f);
                e.Graphics.DrawEllipse(pen, 0, 0, moon.Width - 1, moon.Height - 1);
            };
            moon.Controls.Add(new Label
            {
                Text = "☾",
                Font = AppFonts.Get(15f),
                ForeColor = UiStyle.TextSecondary,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = UiStyle.BackgroundAlt
            });
            card.Controls.Add(moon);

            card.Controls.Add(new Label
            {
                Text = "Nothing to resume yet",
                Font = AppFonts.Get(11f, FontStyle.Bold),
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(16, 66),
                Size = new Size(card.Width - 32, 18),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = UiStyle.CardBackground
            });

            card.Controls.Add(new Label
            {
                Text = "No notes, copies or activity recorded since the last idle period.\r\n" +
                       "Keep working — this fills in automatically.",
                Font = AppFonts.Get(9.5f),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(16, 90),
                Size = new Size(card.Width - 32, 30),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = UiStyle.CardBackground
            });

            this.Controls.Add(card);
            _expandedControls.Add(card);
        }

        private void BuildFooter(int y)
        {
            var viewAll = new Label
            {
                Text = "View all →",
                Font = AppFonts.Get(9.5f),
                ForeColor = UiStyle.Accent,
                Location = new Point(ContentX + 4, y + 4),
                AutoSize = true,
                Cursor = Cursors.Hand,
                BackColor = UiStyle.NotchBackground
            };
            viewAll.MouseEnter += (s, e) => viewAll.ForeColor = UiStyle.HoverText;
            viewAll.MouseLeave += (s, e) => viewAll.ForeColor = UiStyle.Accent;
            if (_onViewAll != null)
                viewAll.Click += (s, e) => _onViewAll();
            this.Controls.Add(viewAll);
            _expandedControls.Add(viewAll);

            string hintText = "hover to keep open · auto-dismiss";
            int hintWidth = TextRenderer.MeasureText(hintText, AppFonts.Caption).Width;
            var hint = new Label
            {
                Text = hintText,
                Font = AppFonts.Caption,
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(ContentX + ContentWidth - 4 - hintWidth, y + 5),
                Size = new Size(hintWidth, 14),
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = UiStyle.NotchBackground
            };
            this.Controls.Add(hint);
            _expandedControls.Add(hint);
        }

        private static string CollapseWhitespace(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return string.Join(" ",
                text.Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => line.Trim()));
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

        private void CopyToClipboard(string text, Label sourceLabel)
        {
            try
            {
                Clipboard.SetText(text);

                var originalText = sourceLabel.Text;
                sourceLabel.Text = "Copied ✓";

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
            UiStyle.ApplyWideNotchRegion(this, NotchTopInset, NotchTopCurveDepth, BottomRadius);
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

            StartAwayTimer();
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
            _awayTimer?.Stop();
            _awayTimer?.Dispose();
            _awayTimer = null;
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
            _awayTimer?.Stop();
            _awayTimer?.Dispose();
            _awayTimer = null;

            if (!IsHandleCreated)
            {
                Close();
                return;
            }

            SlideOut();
        }

        /// <summary>
        /// Owner-drawn accent badge: a Region clip can't anti-alias, so the
        /// rounded fill is painted directly with smoothing instead. Text uses
        /// NoPadding so the glyph centers optically in the 18px box, matching
        /// the tray menu header badge.
        /// </summary>
        private sealed class AccentBadge : Label
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(UiStyle.NotchBar);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

                var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
                using var path = UiStyle.RoundedRectPath(bounds, 4);
                using var brush = new SolidBrush(UiStyle.Accent);
                e.Graphics.FillPath(brush, path);

                TextRenderer.DrawText(
                    e.Graphics,
                    Text,
                    Font,
                    ClientRectangle,
                    ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }
}
