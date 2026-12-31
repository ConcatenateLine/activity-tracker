using System;

#nullable enable
using System.Drawing;
using System.Windows.Forms;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Rounded, bordered text input matching the spec's search/filter fields.
    /// A Panel paints the themed fill + anti-aliased border while a
    /// padding-inset borderless TextBox handles editing \u2014 native TextBox
    /// painting can't draw the rounded outline itself. Theme-live through
    /// UiStyle.ThemeChanged; UiStyle.RetintTree skips the inner TextBox.
    /// </summary>
    internal sealed class RoundedInput : Panel
    {
        public TextBox Box { get; }

        /// <summary>
        /// Text treated as the placeholder: rendered secondary while the box
        /// shows it, primary once real content is typed.
        /// </summary>
        public string? Placeholder { get; set; }

        private readonly bool _altBackground;

        /// <param name="altBackground">true = BackgroundAlt fill (search),
        /// false = Background fill (filter inputs).</param>
        public RoundedInput(bool altBackground, int radius, float fontSize,
            string? placeholder = null)
        {
            _altBackground = altBackground;
            Placeholder = placeholder;

            // The inset keeps the square TextBox clear of the corner arcs, so
            // it never needs its own region.
            Padding = altBackground
                ? new Padding(10, 5, 10, 5)
                : new Padding(8, 4, 8, 4);
            BackColor = FillColor;

            UiStyle.ApplyRoundedRegion(this, radius);
            Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.Border, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, Width - 1, Height - 1), radius);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, path);
            };

            Box = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Fill,
                BackColor = FillColor,
                ForeColor = UiStyle.TextSecondary,
                Font = AppFonts.Get(fontSize)
            };
            Controls.Add(Box);
            Box.TextChanged += (s, e) => ApplyColors();

            UiStyle.ThemeChanged += ApplyColors;
            Disposed += (s, e) => UiStyle.ThemeChanged -= ApplyColors;
            ApplyColors();
        }

        private Color FillColor =>
            _altBackground ? UiStyle.BackgroundAlt : UiStyle.Background;

        private void ApplyColors()
        {
            BackColor = FillColor;
            Box.BackColor = FillColor;
            Box.ForeColor = Placeholder != null && Box.Text == Placeholder
                ? UiStyle.TextSecondary
                : UiStyle.TextPrimary;
            Invalidate();
        }
    }
}
