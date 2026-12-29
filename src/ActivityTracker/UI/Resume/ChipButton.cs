using System;

#nullable enable
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Pill-shaped toggle chip used by the Resume window's sidebar filter
    /// sections. Owner-drawn so the rounded outline is anti-aliased and the
    /// colors stay theme-live (UiStyle is read at paint time).
    ///
    /// Selected: accent fill + Background text (bold).
    /// Normal: transparent fill + Border outline + secondary text.
    /// <see cref="AccentText"/> optionally tints the label (topic chips).
    /// </summary>
    internal sealed class ChipButton : Control
    {
        private bool _isSelected;
        private bool _hovered;
        private string _text = string.Empty;

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                Invalidate();
            }
        }

        /// <summary>Optional label color override (e.g. topic chips).</summary>
        public Color? AccentText { get; set; }

        /// <summary>Optional selected-state fill override (e.g. status chips).</summary>
        public Color? SelectedFill { get; set; }

        /// <summary>Optional selected-state text color override.</summary>
        public Color? SelectedText { get; set; }

        public string ChipText => _text;

        public event Action<ChipButton>? Clicked;

        public ChipButton(string text)
        {
            SetText(text);
            Height = 20;
            // SupportsTransparentBackColor must be enabled BEFORE assigning
            // Color.Transparent, otherwise the setter throws.
            SetStyle(ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;

            MouseEnter += (s, e) => { _hovered = true; Invalidate(); };
            MouseLeave += (s, e) => { _hovered = false; Invalidate(); };
            MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) Clicked?.Invoke(this);
            };
        }

        public void SetText(string text)
        {
            var font = AppFonts.Get(8.5f, FontStyle.Bold);
            var size = TextRenderer.MeasureText(text, font);
            Width = Math.Max(20, size.Width + 18);
            _text = text;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using var path = UiStyle.RoundedRectPath(bounds, 10);

            Color fill;
            Color textColor;
            Font font;

            if (_isSelected)
            {
                fill = SelectedFill ?? UiStyle.Accent;
                textColor = SelectedText ?? UiStyle.Background;
                font = AppFonts.Get(8.5f, FontStyle.Bold);
            }
            else
            {
                fill = _hovered ? UiStyle.HoverBackground : Color.Transparent;
                textColor = AccentText ?? UiStyle.TextSecondary;
                font = AppFonts.Get(8.5f);
            }

            if (fill != Color.Transparent)
            {
                using var brush = new SolidBrush(fill);
                e.Graphics.FillPath(brush, path);
            }

            if (!_isSelected)
            {
                using var pen = new Pen(UiStyle.Border, 1f);
                e.Graphics.DrawPath(pen, path);
            }

            TextRenderer.DrawText(
                e.Graphics,
                _text,
                font,
                ClientRectangle,
                textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
