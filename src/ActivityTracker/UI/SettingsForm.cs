#nullable enable
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Settings dialog per the page-06 spec: a rounded card with Tracking /
    /// Startup / Hotkeys / Data sections, an idle-threshold stepper, spec-style
    /// checkboxes and kbd chips, an Open-folder data link, and an inline save
    /// error state (banner + dimmed content + disabled Save).
    /// </summary>
    public class SettingsForm : Form
    {
        private const int FormWidth = 536;
        private const int FormHeight = 760;
        private const int PadX = 20;
        private const int PadTop = 18;
        private const int KeyColW = 132;
        private const int RowH = 30;

        private readonly AppSettings _settings;
        private readonly string _dbPath;

        private Label? _idleValue;
        private CheckRow? _clipboardCheck;
        private CheckRow? _resumeCheck;
        private CheckRow? _startupCheck;
        private OptionChip? _awayIdleStartOption;
        private OptionChip? _awayLastInputOption;
        private Label? _awaySourceHint;
        private Panel? _errorBanner;
        private Panel? _bodyPanel;
        private Panel? _dimOverlay;
        private Panel? _footerPanel;
        private SpecButton? _saveButton;
        private SpecButton? _cancelButton;
        private Label? _footerHint;
        private Label? _errorDetail;
        private int _bodyBaseY;
        private int _bodyErrorY;
        private int _idleMinutes;
        private ResumeAwayTimeSource _awayTimeSource;

        public SettingsForm(AppSettings settings)
        {
            _settings = settings;
            _idleMinutes = Math.Clamp(settings.IdleThresholdMinutes, 1, 120);
            _awayTimeSource = settings.AwayTimeSource;
            _dbPath = System.IO.Path.Combine(AppSettings.DataDirectory, "activity.db");

            Text = "Activity Tracker Settings";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            BackColor = UiStyle.Background;
            ClientSize = new Size(FormWidth, FormHeight);
            UiStyle.ApplyRoundedRegion(this, 14);
            UiStyle.CloseOnEscape(this, () => DialogResult = DialogResult.Cancel);

            var card = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = UiStyle.CardBackground,
                Padding = new Padding(PadX, PadTop, PadX, 16)
            };
            card.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var pen = new Pen(UiStyle.Border, 1);
                var bounds = new Rectangle(0, 0, card.Width - 1, card.Height - 1);
                using var path = UiStyle.RoundedRectPath(bounds, 14);
                e.Graphics.DrawPath(pen, path);
            };
            Controls.Add(card);

            // Children use absolute Bounds, so the card Padding doesn't apply —
            // start the flow at the top padding explicitly.
            int y = PadTop;

            // ── Header: title + subtitle + Esc chip ──
            card.Controls.Add(MakeLabel("Activity Tracker Settings", AppFonts.Title,
                UiStyle.TextPrimary, new Rectangle(PadX, y, FormWidth - PadX * 2 - 46, 24)));
            card.Controls.Add(MakeLabel("Configure tracking, startup, hotkeys, and local data.",
                AppFonts.Caption, UiStyle.TextSecondary,
                new Rectangle(PadX, y + 26, FormWidth - PadX * 2 - 46, 16)));
            var escChip = MakeLabel("Esc", AppFonts.Micro, UiStyle.TextSecondary,
                new Rectangle(FormWidth - PadX - 40, y + 2, 40, 20), ContentAlignment.MiddleCenter);
            escChip.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var pen = new Pen(UiStyle.Border, 1);
                using var path = UiStyle.RoundedRectPath(new Rectangle(0, 0, escChip.Width - 1, escChip.Height - 1), 6);
                g.DrawPath(pen, path);
            };
            escChip.BackColor = UiStyle.BackgroundAlt;
            card.Controls.Add(escChip);
            y += 52;
            card.Controls.Add(MakeDivider(PadX, y, FormWidth - PadX * 2));
            y += 16;

            // ── Error banner (hidden until a save fails) ──
            _errorBanner = BuildErrorBanner(PadX, y, FormWidth - PadX * 2);
            _errorBanner.Visible = false;
            card.Controls.Add(_errorBanner);
            int bannerH = 64;

            // ── Body: all sections ──
            // Sits right under the header divider normally; drops below the error
            // banner when a save fails (ShowError/ClearError move it).
            int bodyTop = y + 2;
            int footerTop = FormHeight - 62;
            _bodyBaseY = bodyTop;
            _bodyErrorY = y + bannerH + 6;
            int bodyH = footerTop - _bodyErrorY - 8;
            _bodyPanel = new Panel
            {
                Location = new Point(0, bodyTop),
                Size = new Size(FormWidth, bodyH),
                BackColor = Color.Transparent
            };
            card.Controls.Add(_bodyPanel);
            BuildSections(_bodyPanel);

            // Dim overlay shown over the body while the save-error state is up
            // (custom-drawn controls don't gray out on Enabled=false).
            _dimOverlay = new Panel
            {
                Location = new Point(0, bodyTop),
                Size = new Size(FormWidth, bodyH),
                BackColor = Color.FromArgb(165, UiStyle.CardBackground),
                Visible = false
            };
            card.Controls.Add(_dimOverlay);

            // ── Footer ──
            _footerPanel = new Panel
            {
                Location = new Point(PadX, FormHeight - 62),
                Size = new Size(FormWidth - PadX * 2, 46),
                BackColor = Color.Transparent
            };
            card.Controls.Add(_footerPanel);
            BuildFooter(_footerPanel);

            // Drag the window by the header area
            UiStyle.MakeDraggable(this, card);
        }

        // ── Sections ──────────────────────────────────────────────────────────

        private void BuildSections(Panel body)
        {
            int y = 0;
            int innerW = FormWidth - PadX * 2;

            // TRACKING
            body.Controls.Add(SectionLabel("TRACKING", y));
            y += 18;

            body.Controls.Add(KeyLabel("Idle threshold", y + 6));
            var stepper = BuildStepper(y, _idleMinutes);
            body.Controls.Add(stepper);
            body.Controls.Add(MakeLabel("minutes", AppFonts.Body, UiStyle.TextSecondary,
                new Rectangle(PadX + KeyColW + 96, y + 4, 60, 18)));
            body.Controls.Add(MakeLabel("Mark you idle after no keyboard or mouse input for this long.",
                AppFonts.Caption, UiStyle.TextSecondary,
                new Rectangle(PadX + KeyColW, y + RowH + 2, innerW - KeyColW, 30)));
            y += RowH + 34;

            _clipboardCheck = new CheckRow("Track clipboard content", _settings.TrackClipboard);
            _clipboardCheck.SetBounds(PadX + KeyColW + 2, y, innerW - KeyColW - 2, RowH);
            body.Controls.Add(_clipboardCheck);
            body.Controls.Add(KeyLabel("Clipboard", y + 6));
            body.Controls.Add(MakeLabel("Stores copied text locally in activity.db. Turn off to stop clipboard capture.",
                AppFonts.Caption, UiStyle.TextSecondary,
                new Rectangle(PadX + KeyColW, y + RowH + 2, innerW - KeyColW, 30)));
            y += RowH + 34;

            _resumeCheck = new CheckRow("Show resume notification after idle", _settings.ShowResumeNotification);
            _resumeCheck.SetBounds(PadX + KeyColW + 2, y, innerW - KeyColW - 2, RowH);
            _resumeCheck.CheckedChanged += (s, e) => UpdateAwaySourceEnabled();
            body.Controls.Add(_resumeCheck);
            body.Controls.Add(KeyLabel("Resume", y + 6));
            body.Controls.Add(MakeLabel("When you return after being idle, show the resume notch with recent activity.",
                AppFonts.Caption, UiStyle.TextSecondary,
                new Rectangle(PadX + KeyColW, y + RowH + 2, innerW - KeyColW, 30)));
            y += RowH + 34;

            body.Controls.Add(KeyLabel("Away time", y + 6));
            _awayIdleStartOption = new OptionChip("Idle start", 110);
            _awayIdleStartOption.Location = new Point(PadX + KeyColW, y + 2);
            _awayIdleStartOption.Click += (s, e) => SetAwayTimeSource(ResumeAwayTimeSource.IdleStart);
            body.Controls.Add(_awayIdleStartOption);

            _awayLastInputOption = new OptionChip("Last input (OS)", 128);
            _awayLastInputOption.Location = new Point(PadX + KeyColW + 118, y + 2);
            _awayLastInputOption.Click += (s, e) => SetAwayTimeSource(ResumeAwayTimeSource.LastInput);
            body.Controls.Add(_awayLastInputOption);

            _awaySourceHint = MakeLabel(AwaySourceHintText(_awayTimeSource), AppFonts.Caption, UiStyle.TextSecondary,
                new Rectangle(PadX + KeyColW, y + RowH + 4, innerW - KeyColW, 30));
            body.Controls.Add(_awaySourceHint);

            var previewLink = MakeLabel("Preview notification", AppFonts.Caption, UiStyle.Accent,
                new Rectangle(PadX + KeyColW, y + RowH + 44, 120, 16));
            previewLink.Cursor = Cursors.Hand;
            previewLink.MouseEnter += (s, e) => previewLink.Font = new Font(previewLink.Font, FontStyle.Underline);
            previewLink.MouseLeave += (s, e) => previewLink.Font = AppFonts.Caption;
            previewLink.Click += (s, e) => ShowPreviewNotification();
            body.Controls.Add(previewLink);
            body.Controls.Add(MakeLabel("Shows a test resume notch using the selected away-time source.",
                AppFonts.Caption, UiStyle.TextSecondary,
                new Rectangle(PadX + KeyColW + 126, y + RowH + 44, innerW - KeyColW - 126, 30)));

            y += RowH + 76;
            UpdateAwaySourceUi();

            y += 8;
            body.Controls.Add(MakeDivider(PadX, y, innerW));
            y += 14;

            // STARTUP
            body.Controls.Add(SectionLabel("STARTUP", y));
            y += 18;
            _startupCheck = new CheckRow("Start Activity Tracker with Windows", _settings.StartWithWindows);
            _startupCheck.SetBounds(PadX + KeyColW + 2, y, innerW - KeyColW - 2, RowH);
            body.Controls.Add(_startupCheck);
            body.Controls.Add(KeyLabel("Windows", y + 6));
            y += RowH + 14;

            y += 8;
            body.Controls.Add(MakeDivider(PadX, y, innerW));
            y += 14;

            // HOTKEYS
            body.Controls.Add(SectionLabel("HOTKEYS", y));
            y += 18;
            body.Controls.Add(KeyLabel("Leader key", y + 6));
            body.Controls.Add(KbdChip("Ctrl + Shift + Space", PadX + KeyColW, y, 150));
            body.Controls.Add(MakeLabel("fixed shortcut", AppFonts.Caption, UiStyle.TextSecondary,
                new Rectangle(PadX + KeyColW + 160, y + 5, 120, 16)));
            body.Controls.Add(MakeLabel("Opens the overlay. Then press N note · A activities · T tasks · L log · X exit.",
                AppFonts.Caption, UiStyle.TextSecondary,
                new Rectangle(PadX + KeyColW, y + RowH + 2, innerW - KeyColW, 30)));
            y += RowH + 34;

            body.Controls.Add(KeyLabel("Quick note", y + 6));
            body.Controls.Add(KbdChip("N", PadX + KeyColW, y, 72, center: true));
            body.Controls.Add(MakeLabel("after leader", AppFonts.Caption, UiStyle.TextSecondary,
                new Rectangle(PadX + KeyColW + 82, y + 5, 120, 16)));
            y += RowH + 14;

            y += 8;
            body.Controls.Add(MakeDivider(PadX, y, innerW));
            y += 14;

            // DATA
            body.Controls.Add(SectionLabel("DATA", y));
            y += 18;
            body.Controls.Add(KeyLabel("Database", y + 2));
            body.Controls.Add(MakeLabel(_dbPath, AppFonts.Caption, UiStyle.TextPrimary,
                new Rectangle(PadX + KeyColW, y + 2, innerW - KeyColW, 16)));
            var openLink = MakeLabel("Open folder", AppFonts.Caption, UiStyle.Accent,
                new Rectangle(PadX + KeyColW, y + 22, 90, 16));
            openLink.Cursor = Cursors.Hand;
            openLink.MouseEnter += (s, e) => openLink.Font = new Font(openLink.Font, FontStyle.Underline);
            openLink.MouseLeave += (s, e) => openLink.Font = AppFonts.Caption;
            openLink.Click += (s, e) =>
            {
                try { Process.Start("explorer.exe", AppSettings.DataDirectory); }
                catch { /* best effort */ }
            };
            body.Controls.Add(openLink);
            body.Controls.Add(MakeLabel("Local only · stored on this device",
                AppFonts.Caption, UiStyle.TextSecondary,
                new Rectangle(PadX + KeyColW + 100, y + 22, innerW - KeyColW - 100, 16)));
        }

        // ── Footer ────────────────────────────────────────────────────────────

        private void BuildFooter(Panel footer)
        {
            int w = footer.Width;

            _footerHint = MakeLabel("Save disabled until the error is resolved.",
                AppFonts.Caption, UiStyle.TextSecondary, new Rectangle(0, 14, w - 170, 18));
            _footerHint.Visible = false;
            footer.Controls.Add(_footerHint);

            _saveButton = new SpecButton("Save", SpecButton.ButtonKind.Primary, 76);
            _saveButton.Location = new Point(w - 76, 10);
            _saveButton.Click += (s, e) => Save();
            footer.Controls.Add(_saveButton);

            _cancelButton = new SpecButton("Cancel", SpecButton.ButtonKind.Ghost, 76);
            _cancelButton.Location = new Point(w - 76 - 10 - 76, 10);
            _cancelButton.Click += CancelHandler;
            footer.Controls.Add(_cancelButton);
        }

        private void CancelHandler(object? s, EventArgs e) => DialogResult = DialogResult.Cancel;
        private void DismissHandler(object? s, EventArgs e) => ClearError();

        // ── Error state ───────────────────────────────────────────────────────

        private Panel BuildErrorBanner(int x, int y, int w)
        {
            var banner = new Panel
            {
                Location = new Point(x, y),
                Size = new Size(w, 64),
                BackColor = Color.FromArgb(20, UiStyle.PriorityHigh),
                Cursor = Cursors.Default
            };
            banner.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = UiStyle.RoundedRectPath(new Rectangle(0, 0, banner.Width - 1, banner.Height - 1), 8);
                using (var fill = new SolidBrush(banner.BackColor)) g.FillPath(fill, path);
                using (var pen = new Pen(Color.FromArgb(115, UiStyle.PriorityHigh), 1)) g.DrawPath(pen, path);
                using (var edge = new Pen(UiStyle.PriorityHigh, 4))
                    g.DrawLine(edge, 0, 8, 0, banner.Height - 8);
            };

            var badge = new Panel { Location = new Point(12, 10), Size = new Size(18, 18) };
            badge.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var brush = new SolidBrush(Color.FromArgb(46, UiStyle.PriorityHigh));
                g.FillEllipse(brush, 0, 0, 17, 17);
                TextRenderer.DrawText(g, "!", AppFonts.Get(11f, FontStyle.Bold),
                    new Rectangle(0, 0, 18, 18), UiStyle.PriorityHigh,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            };
            banner.Controls.Add(badge);

            banner.Controls.Add(MakeLabel("Couldn't save settings", AppFonts.Body,
                UiStyle.TextPrimary, new Rectangle(38, 8, w - 50, 18)));
            _errorDetail = MakeLabel("", AppFonts.Caption, UiStyle.TextSecondary,
                new Rectangle(38, 28, w - 50, 30));
            banner.Controls.Add(_errorDetail);
            return banner;
        }

        private void ShowError(string message)
        {
            if (_errorDetail != null)
                _errorDetail.Text = string.IsNullOrWhiteSpace(message)
                    ? "%LOCALAPPDATA% is not writable. Check folder permissions or disk space, then try again."
                    : message;
            if (_errorBanner != null) _errorBanner.Visible = true;
            if (_bodyPanel != null) { _bodyPanel.Enabled = false; _bodyPanel.Top = _bodyErrorY; }
            if (_dimOverlay != null) { _dimOverlay.Visible = true; _dimOverlay.Top = _bodyErrorY; }
            if (_footerHint != null) _footerHint.Visible = true;
            // Cancel becomes "Dismiss" (clears the error); Save is disabled per spec.
            if (_cancelButton != null)
            {
                _cancelButton.Text = "Dismiss";
                _cancelButton.Click -= CancelHandler;
                _cancelButton.Click += DismissHandler;
            }
            if (_saveButton != null)
            {
                _saveButton.Enabled = false;
                _saveButton.Kind = SpecButton.ButtonKind.Disabled;
                _saveButton.Invalidate();
            }
        }

        private void ClearError()
        {
            if (_errorBanner != null) _errorBanner.Visible = false;
            if (_bodyPanel != null) { _bodyPanel.Enabled = true; _bodyPanel.Top = _bodyBaseY; }
            if (_dimOverlay != null) { _dimOverlay.Visible = false; _dimOverlay.Top = _bodyBaseY; }
            if (_footerHint != null) _footerHint.Visible = false;
            if (_cancelButton != null)
            {
                _cancelButton.Text = "Cancel";
                _cancelButton.Click -= DismissHandler;
                _cancelButton.Click += CancelHandler;
            }
            if (_saveButton != null)
            {
                _saveButton.Enabled = true;
                _saveButton.Kind = SpecButton.ButtonKind.Primary;
                _saveButton.Invalidate();
            }
        }

        // ── Save ──────────────────────────────────────────────────────────────

        private void Save()
        {
            _settings.IdleThresholdMinutes = _idleMinutes;
            _settings.TrackClipboard = _clipboardCheck?.Checked ?? true;
            _settings.ShowResumeNotification = _resumeCheck?.Checked ?? true;
            _settings.AwayTimeSource = _awayTimeSource;
            _settings.StartWithWindows = _startupCheck?.Checked ?? false;

            if (_settings.Save(out var error))
            {
                DialogResult = DialogResult.OK;
            }
            else
            {
                ShowError(error ?? "");
            }
        }

        // ── Control factories ─────────────────────────────────────────────────

        private static Label MakeLabel(string text, Font font, Color color, Rectangle bounds,
            ContentAlignment align = ContentAlignment.TopLeft)
        {
            return new Label
            {
                Text = text,
                Font = font,
                ForeColor = color,
                BackColor = Color.Transparent,
                Bounds = bounds,
                TextAlign = align
            };
        }

        private static Label SectionLabel(string text, int y)
        {
            return MakeLabel(text, AppFonts.Get(9.5f, FontStyle.Bold), UiStyle.TextSecondary,
                new Rectangle(PadX, y, 300, 16));
        }

        private static Label KeyLabel(string text, int y)
        {
            return MakeLabel(text, AppFonts.Body, UiStyle.TextPrimary,
                new Rectangle(PadX, y, KeyColW, 20));
        }

        private static Panel MakeDivider(int x, int y, int w)
        {
            var p = new Panel { Location = new Point(x, y), Size = new Size(w, 1), BackColor = UiStyle.Border };
            return p;
        }

        private Control BuildStepper(int y, int value)
        {
            var stepper = new Panel
            {
                Location = new Point(PadX + KeyColW, y - 1),
                Size = new Size(92, 28),
                BackColor = UiStyle.Background
            };
            stepper.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = UiStyle.RoundedRectPath(new Rectangle(0, 0, stepper.Width - 1, stepper.Height - 1), 6);
                using (var fill = new SolidBrush(UiStyle.BackgroundAlt)) g.FillPath(fill, path);
                using var pen = new Pen(UiStyle.Border, 1);
                g.DrawPath(pen, path);
            };

            var minus = StepButton("−", 0);
            var plus = StepButton("+", 68);
            _idleValue = MakeLabel(value.ToString(), AppFonts.Get(10.5f, FontStyle.Bold),
                UiStyle.TextPrimary, new Rectangle(28, 0, 36, 28), ContentAlignment.MiddleCenter);
            _idleValue.BackColor = Color.Transparent;

            minus.Click += (s, e) => SetIdle(Math.Max(1, _idleMinutes - 1));
            plus.Click += (s, e) => SetIdle(Math.Min(120, _idleMinutes + 1));

            stepper.Controls.Add(minus);
            stepper.Controls.Add(plus);
            stepper.Controls.Add(_idleValue);
            return stepper;
        }

        private void SetIdle(int v)
        {
            _idleMinutes = v;
            if (_idleValue != null) _idleValue.Text = v.ToString();
        }

        private static Panel StepButton(string glyph, int x)
        {
            var b = new Panel { Location = new Point(x, 0), Size = new Size(24, 28), Cursor = Cursors.Hand };
            bool hover = false;
            b.MouseEnter += (s, e) => { hover = true; b.Invalidate(); };
            b.MouseLeave += (s, e) => { hover = false; b.Invalidate(); };
            b.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // Accent-filled like the Save button; lighter on hover.
                Color bg = hover ? Color.FromArgb(215, UiStyle.Accent) : UiStyle.Accent;
                using (var fill = new SolidBrush(bg))
                using (var path = UiStyle.RoundedRectPath(new Rectangle(1, 1, 22, 26), 5))
                    g.FillPath(fill, path);
                TextRenderer.DrawText(g, glyph, AppFonts.Get(12f, FontStyle.Bold),
                    new Rectangle(0, 0, 24, 28), UiStyle.Background,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            };
            return b;
        }

        private void SetAwayTimeSource(ResumeAwayTimeSource source)
        {
            _awayTimeSource = source;
            UpdateAwaySourceUi();
        }

        private void UpdateAwaySourceUi()
        {
            if (_awayIdleStartOption != null)
                _awayIdleStartOption.Selected = _awayTimeSource == ResumeAwayTimeSource.IdleStart;
            if (_awayLastInputOption != null)
                _awayLastInputOption.Selected = _awayTimeSource == ResumeAwayTimeSource.LastInput;
            if (_awaySourceHint != null)
                _awaySourceHint.Text = AwaySourceHintText(_awayTimeSource);
            UpdateAwaySourceEnabled();
        }

        private void UpdateAwaySourceEnabled()
        {
            bool enabled = _resumeCheck?.Checked ?? true;
            if (_awayIdleStartOption != null) _awayIdleStartOption.EnabledChip = enabled;
            if (_awayLastInputOption != null) _awayLastInputOption.EnabledChip = enabled;
            if (_awaySourceHint != null) _awaySourceHint.ForeColor = enabled ? UiStyle.TextSecondary : UiStyle.Border;
        }

        private static string AwaySourceHintText(ResumeAwayTimeSource source)
        {
            return source == ResumeAwayTimeSource.LastInput
                ? "Uses the OS last keyboard/mouse input time (GetLastInputInfo). The away timer starts from that moment."
                : "Uses when Activity Tracker detected you became idle (after the idle threshold). The away timer starts from that moment.";
        }

        private void ShowPreviewNotification()
        {
            DateTime awayStartedAt = _awayTimeSource == ResumeAwayTimeSource.LastInput
                ? DateTime.Now - ActivityTracker.Win32.Win32Interop.GetSystemIdleTime()
                : DateTime.Now - TimeSpan.FromMinutes(Math.Max(1, _idleMinutes));

            if (awayStartedAt == DateTime.MinValue)
                awayStartedAt = DateTime.Now;

            var now = DateTime.Now;
            var work = new[]
            {
                new ResumeNotification.ActivityItem("ActivityTracker - Settings", now.AddMinutes(-2), ResumeNotification.ActivityKind.Work)
            };
            var notes = new[]
            {
                new ResumeNotification.ActivityItem("Preview note: away timer source = " + _awayTimeSource, now.AddMinutes(-1), ResumeNotification.ActivityKind.Note)
            };
            var copies = new[]
            {
                new ResumeNotification.ActivityItem("Preview copy item", now.AddSeconds(-30), ResumeNotification.ActivityKind.Copy)
            };

            ResumeNotification.ShowSingle(work, notes, copies, awayStartedAt);
        }

        private static Panel KbdChip(string text, int x, int y, int w, bool center = false)
        {
            var chip = new Panel
            {
                Location = new Point(x, y),
                Size = new Size(w, 26),
                BackColor = UiStyle.Background
            };
            chip.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = UiStyle.RoundedRectPath(new Rectangle(0, 0, chip.Width - 1, chip.Height - 1), 6);
                using (var fill = new SolidBrush(UiStyle.BackgroundAlt)) g.FillPath(fill, path);
                using var pen = new Pen(UiStyle.Border, 1);
                g.DrawPath(pen, path);
                TextRenderer.DrawText(g, text, AppFonts.Body,
                    new Rectangle(0, 0, chip.Width, chip.Height), UiStyle.TextPrimary,
                    center
                        ? TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding
                        : TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            };
            return chip;
        }

        /// <summary>Selectable option chip used for small enum choices in settings.</summary>
        private sealed class OptionChip : Panel
        {
            private readonly string _label;
            private bool _selected;
            private bool _enabledChip = true;
            private bool _hover;

            public bool Selected
            {
                get => _selected;
                set { _selected = value; Invalidate(); }
            }

            public bool EnabledChip
            {
                get => _enabledChip;
                set { _enabledChip = value; Cursor = value ? Cursors.Hand : Cursors.Default; Invalidate(); }
            }

            public OptionChip(string label, int width)
            {
                _label = label;
                Size = new Size(width, 26);
                Cursor = Cursors.Hand;
                BackColor = Color.Transparent;
                MouseEnter += (s, e) => { _hover = true; Invalidate(); };
                MouseLeave += (s, e) => { _hover = false; Invalidate(); };
            }

            protected override void OnClick(EventArgs e)
            {
                if (!_enabledChip) return;
                base.OnClick(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new Rectangle(0, 0, Width - 1, Height - 1);
                using var path = UiStyle.RoundedRectPath(rect, 6);

                Color bg;
                Color border;
                Color fg;
                if (!_enabledChip)
                {
                    bg = UiStyle.BackgroundAlt;
                    border = UiStyle.Border;
                    fg = UiStyle.TextSecondary;
                }
                else if (_selected)
                {
                    bg = Color.FromArgb(40, UiStyle.Accent);
                    border = UiStyle.Accent;
                    fg = UiStyle.TextPrimary;
                }
                else
                {
                    bg = _hover ? UiStyle.HoverBackground : UiStyle.BackgroundAlt;
                    border = _hover ? UiStyle.Accent : UiStyle.Border;
                    fg = UiStyle.TextPrimary;
                }

                using (var fill = new SolidBrush(bg)) g.FillPath(fill, path);
                using (var pen = new Pen(border, 1)) g.DrawPath(pen, path);
                TextRenderer.DrawText(g, _label, AppFonts.Caption,
                    new Rectangle(0, 0, Width, Height), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        /// <summary>Spec checkbox: 14px rounded box, accent fill + check when on.</summary>
        private sealed class CheckRow : Panel
        {
            private readonly string _label;
            private bool _checked;
            private readonly Font _font = AppFonts.Body;

            public event EventHandler? CheckedChanged;

            public bool Checked
            {
                get => _checked;
                set
                {
                    if (_checked == value) return;
                    _checked = value;
                    Invalidate();
                    CheckedChanged?.Invoke(this, EventArgs.Empty);
                }
            }

            public CheckRow(string label, bool @checked)
            {
                _label = label;
                _checked = @checked;
                Size = new Size(300, 28);
                Cursor = Cursors.Hand;
                BackColor = Color.Transparent;
                Click += (s, e) => Checked = !Checked;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var box = new Rectangle(0, 7, 14, 14);
                using (var path = UiStyle.RoundedRectPath(box, 3))
                {
                    if (_checked)
                    {
                        using var fill = new SolidBrush(UiStyle.Accent);
                        g.FillPath(fill, path);
                    }
                    else
                    {
                        using var fill = new SolidBrush(UiStyle.BackgroundAlt);
                        g.FillPath(fill, path);
                    }
                    using var pen = new Pen(UiStyle.Border, 1);
                    g.DrawPath(pen, path);
                }
                if (_checked)
                    TextRenderer.DrawText(g, "✓", AppFonts.Get(9f, FontStyle.Bold),
                        new Rectangle(1, 6, 14, 15), UiStyle.Background,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, _label, _font,
                    new Rectangle(22, 0, Width - 22, Height), UiStyle.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
        }

        /// <summary>Spec button: rounded 6px; ghost (border) or primary (accent).</summary>
        private sealed class SpecButton : Panel
        {
            public enum ButtonKind { Ghost, Primary, Disabled }

            private string _text;
            private ButtonKind _kind;
            private bool _hover;

            public new string Text
            {
                get => _text;
                set { _text = value; Invalidate(); }
            }

            public ButtonKind Kind
            {
                get => _kind;
                set { _kind = value; Invalidate(); }
            }

            public SpecButton(string text, ButtonKind kind, int width)
            {
                _text = text;
                _kind = kind;
                Size = new Size(width, 30);
                Cursor = Cursors.Hand;
                BackColor = Color.Transparent;
                MouseEnter += (s, e) => { _hover = true; Invalidate(); };
                MouseLeave += (s, e) => { _hover = false; Invalidate(); };
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new Rectangle(0, 0, Width - 1, Height - 1);
                using var path = UiStyle.RoundedRectPath(rect, 6);

                Color bg, border, fg;
                switch (_kind)
                {
                    case ButtonKind.Primary:
                        bg = _hover ? Color.FromArgb(215, UiStyle.Accent) : UiStyle.Accent;
                        border = bg; fg = UiStyle.Background; break;
                    case ButtonKind.Disabled:
                        bg = UiStyle.HoverBackground; border = UiStyle.Border; fg = UiStyle.TextSecondary; break;
                    default:
                        bg = _hover ? UiStyle.HoverBackground : UiStyle.BackgroundAlt;
                        border = _hover ? UiStyle.Accent : UiStyle.Border;
                        fg = UiStyle.TextPrimary; break;
                }
                using (var fill = new SolidBrush(bg)) g.FillPath(fill, path);
                using (var pen = new Pen(border, 1)) g.DrawPath(pen, path);
                TextRenderer.DrawText(g, _text, AppFonts.Get(10.5f, FontStyle.Bold),
                    new Rectangle(0, 0, Width, Height), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }
}
