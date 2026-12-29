#nullable enable
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace ActivityTracker.UI
{
    public enum TrayToastKind
    {
        Info,
        Success,
        Error
    }

    /// <summary>
    /// Themed replacement for NotifyIcon.ShowBalloonTip and native error
    /// MessageBoxes. Renders the three balloon states on canvas page 01:
    /// startup info, note-saved success, and the amber-bordered error state.
    /// Follows UiStyle light/dark control and never steals focus.
    /// </summary>
    public sealed class TrayToast : Form
    {
        private const int CornerRadius = 10;
        private const int InfoWidth = 330;
        private const int ErrorWidth = 300;
        private const int EdgeMargin = 14;

        // A toast must never take activation: if it did, a later ShowDialog()
        // could pick it as modal owner and closing the toast would close the
        // dialog (same pattern as ResumeNotification).
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private static TrayToast? _current;

        private readonly TrayToastKind _kind;
        private readonly Timer _dismissTimer;
        private readonly Func<Size, Point>? _placement;

        /// <param name="placement">Optional callback receiving the realized
        /// toast size and returning its top-left location. When null the toast
        /// anchors above the taskbar in the bottom-right corner.</param>
        public static void Show(
            TrayToastKind kind,
            string title,
            string body,
            int durationMs = 1500,
            Func<Size, Point>? placement = null)
        {
            if (_current is { IsDisposed: false })
                _current.Close();

            _current = new TrayToast(kind, title, body, durationMs, placement);
            _current.Show();
        }

        public static void ShowNoteSaved() =>
            Show(TrayToastKind.Success, "Note", "Note saved successfully", 1000);

        private TrayToast(TrayToastKind kind, string title, string body, int durationMs, Func<Size, Point>? placement = null)
        {
            _kind = kind;
            _placement = placement;
            int width = kind == TrayToastKind.Error ? ErrorWidth : InfoWidth;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = UiStyle.CardBackground;
            DoubleBuffered = true;
            Font = AppFonts.Body;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            MinimumSize = new Size(width, 0);
            MaximumSize = new Size(width, short.MaxValue);
            Padding = kind == TrayToastKind.Error
                ? new Padding(16, 10, 12, 10)
                : new Padding(15, 13, 12, 13);

            var content = new TableLayoutPanel
            {
                AutoSize = true,
                ColumnCount = 2,
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Margin = Padding.Empty
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, kind == TrayToastKind.Error ? 34 : 44));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var badge = new Label
            {
                AutoSize = false,
                Size = kind == TrayToastKind.Error ? new Size(28, 28) : new Size(36, 36),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = AppFonts.Caption,
                Text = kind == TrayToastKind.Error ? "!" : kind == TrayToastKind.Success ? "✓" : "AT",
                Margin = new Padding(0, 1, 0, 0)
            };
            UiStyle.ApplyRoundedRegion(badge, kind == TrayToastKind.Error ? 15 : 8);

            content.Controls.Add(badge, 0, 0);

            var textColumn = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Margin = Padding.Empty,
                BackColor = Color.Transparent
            };

            var titleLabel = new Label
            {
                AutoSize = true,
                Text = title,
                Font = kind == TrayToastKind.Error ? AppFonts.Body : AppFonts.SectionLabel,
                ForeColor = UiStyle.TextPrimary,
                Margin = new Padding(0, 0, 0, 3)
            };

            var bodyLabel = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(width - (kind == TrayToastKind.Error ? 60 : 76), 0),
                Text = body,
                Font = kind == TrayToastKind.Error ? AppFonts.Caption : AppFonts.Body,
                ForeColor = UiStyle.TextSecondary,
                Margin = Padding.Empty
            };
            textColumn.Controls.Add(titleLabel);
            textColumn.Controls.Add(bodyLabel);

            if (kind == TrayToastKind.Error)
            {
                var metaLabel = new Label
                {
                    AutoSize = true,
                    Text = $"{DateTime.Now:HH:mm} · Activity Tracker",
                    Font = AppFonts.Micro,
                    ForeColor = UiStyle.TextSecondary,
                    Margin = new Padding(0, 7, 0, 0)
                };
                textColumn.Controls.Add(metaLabel);
            }

            content.Controls.Add(textColumn, 1, 0);
            Controls.Add(content);

            void ApplyTheme()
            {
                if (IsDisposed) return;
                BackColor = UiStyle.CardBackground;
                titleLabel.ForeColor = UiStyle.TextPrimary;
                bodyLabel.ForeColor = UiStyle.TextSecondary;
                badge.BackColor = kind switch
                {
                    TrayToastKind.Error => UiStyle.PriorityHigh,
                    TrayToastKind.Success => UiStyle.StatusCompleted,
                    _ => UiStyle.Accent
                };
                badge.ForeColor = UiStyle.Background;
                Invalidate();
            }

            UiStyle.ThemeChanged += ApplyTheme;
            ApplyTheme();

            Resize += (s, e) => UiStyle.ApplyRoundedRegion(this, CornerRadius);
            Shown += (s, e) =>
            {
                UiStyle.ApplyRoundedRegion(this, CornerRadius);
                Location = _placement?.Invoke(Size) ?? TaskbarPosition();
            };
            Click += (s, e) => Close();
            UiStyle.CloseOnEscape(this, Close);

            FormClosed += (s, e) =>
            {
                UiStyle.ThemeChanged -= ApplyTheme;
                _dismissTimer?.Dispose();
                Region?.Dispose();
                if (_current == this)
                    _current = null;
            };

            _dismissTimer = new Timer { Interval = Math.Max(300, durationMs) };
            _dismissTimer.Tick += (s, e) => Close();
            _dismissTimer.Start();
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                const int CS_DROPSHADOW = 0x00020000;
                var cp = base.CreateParams;
                cp.ClassStyle |= CS_DROPSHADOW;
                cp.ExStyle |= WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = UiStyle.RoundedRectPath(bounds, CornerRadius))
            using (var pen = new Pen(UiStyle.Border, 1f))
            {
                e.Graphics.DrawPath(pen, path);
            }

            if (_kind == TrayToastKind.Error)
            {
                using var accent = new Pen(UiStyle.PriorityHigh, 3f);
                e.Graphics.DrawLine(accent, 1.5f, 10, 1.5f, Height - 10);
            }
        }

        private Point TaskbarPosition()
        {
            var screen = Screen.FromPoint(Cursor.Position);
            var area = screen.WorkingArea;
            return new Point(
                area.Right - Width - EdgeMargin,
                area.Bottom - Height - EdgeMargin);
        }
    }
}
