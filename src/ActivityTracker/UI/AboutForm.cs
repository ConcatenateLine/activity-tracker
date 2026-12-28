using System;
using System.Drawing;
using System.Windows.Forms;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Small themed About dialog opened from the tray context menu.
    /// Uses the shared UiStyle palette and Ubuntu Mono type scale.
    /// </summary>
    public sealed class AboutForm : Form
    {
        private const int Radius = 14;
        private const int WidthPx = 340;
        private const int HeightPx = 150;
        private const int PaddingX = 20;
        private const int PaddingY = 16;

        private readonly Label _title;
        private readonly Label _version;
        private readonly Label _description;
        private readonly Panel _card;
        private Size _regionSize;

        public AboutForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = UiStyle.CardBackground;
            ClientSize = new Size(WidthPx, HeightPx);
            DoubleBuffered = true;
            Font = AppFonts.Body;

            _card = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = UiStyle.CardBackground
            };

            _card.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.Border, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, _card.Width - 1, _card.Height - 1), Radius);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, path);
            };

            // Flow panel keeps title, close glyph, version and description aligned
            // to the same inner padding without hard-coded absolute coordinates.
            var content = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = false,
                BackColor = Color.Transparent,
                Padding = new Padding(PaddingX, PaddingY, PaddingX, PaddingY),
                Margin = Padding.Empty
            };

            var header = new Panel
            {
                Size = new Size(WidthPx - PaddingX * 2, 32),
                BackColor = Color.Transparent,
                Margin = Padding.Empty
            };

            _title = new Label
            {
                Text = "Activity Tracker",
                Font = AppFonts.Title,
                ForeColor = UiStyle.TextPrimary,
                AutoSize = true,
                Location = new Point(0, 3)
            };
            header.Controls.Add(_title);

            var close = UiStyle.CreateCloseGlyph(Close);
            close.Location = new Point(header.Width - close.Width, 0);
            close.BackColor = Color.Transparent;
            header.Controls.Add(close);

            _version = new Label
            {
                Text = $"v{Application.ProductVersion} · {Application.CompanyName}",
                Font = AppFonts.Caption,
                ForeColor = UiStyle.TextSecondary,
                AutoSize = true,
                Margin = new Padding(0, 4, 0, 0)
            };

            _description = new Label
            {
                Text = "Tray-based activity tracking utility with a\nleader-key overlay and local SQLite store.",
                Font = AppFonts.Caption,
                ForeColor = UiStyle.TextSecondary,
                AutoSize = true,
                MaximumSize = new Size(WidthPx - PaddingX * 2, 0),
                Margin = new Padding(0, 10, 0, 0)
            };

            content.Controls.Add(header);
            content.Controls.Add(_version);
            content.Controls.Add(_description);
            _card.Controls.Add(content);
            Controls.Add(_card);

            void ApplyTheme()
            {
                if (IsDisposed) return;
                BackColor = UiStyle.CardBackground;
                _card.BackColor = UiStyle.CardBackground;
                _title.ForeColor = UiStyle.TextPrimary;
                _version.ForeColor = UiStyle.TextSecondary;
                _description.ForeColor = UiStyle.TextSecondary;
                _card.Invalidate();
            }

            UiStyle.ThemeChanged += ApplyTheme;
            ApplyTheme();
            // Region must be applied after layout has sized the form;
            // applying it in the constructor would clip to the default size.
            Shown += (s, e) => ApplyRegionIfNeeded();
            SizeChanged += (s, e) => ApplyRegionIfNeeded();
            UiStyle.CloseOnEscape(this, Close);
            FormClosed += (s, e) =>
            {
                UiStyle.ThemeChanged -= ApplyTheme;
                Region?.Dispose();
            };
        }

        private void ApplyRegionIfNeeded()
        {
            if (IsDisposed || !IsHandleCreated || Size == _regionSize)
                return;

            UiStyle.ApplyRoundedRegion(this, Radius);
            _regionSize = Size;
        }
    }
}
