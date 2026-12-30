using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Theme-aware renderer for the dark/light tray ContextMenuStrip.
    /// Reads UiStyle tokens on every paint so switching Windows light/dark
    /// mode restyles the menu without rebuilding it.
    /// </summary>
    internal sealed class TrayMenuRenderer : ToolStripRenderer
    {
        internal const string HeaderTag = "TrayHeader";
        internal const string DividerTag = "TrayDivider";

        private const int Radius = 10;
        private const int HeaderHeight = 38;
        private const int ItemInsetX = 4;
        private const int IconX = 12;
        private const int IconSize = 16;
        private const int TextX = 36;
        private const int ItemRadius = 6;

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            var bounds = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            using (var brush = new SolidBrush(UiStyle.CardBackground))
            using (var path = UiStyle.RoundedRectPath(bounds, Radius))
            {
                e.Graphics.FillPath(brush, path);
            }

            using (var pen = new Pen(UiStyle.Border, 1f))
            using (var path = UiStyle.RoundedRectPath(bounds, Radius))
            {
                e.Graphics.DrawPath(pen, path);
            }

            // Header row: accent "AT" badge + title + bottom divider.
            // Items are inset by ItemInsetX, so offset the header by the same
            // amount to keep the badge, icons and labels in one vertical lane.
            int headerIconX = IconX + ItemInsetX;
            int headerTextX = TextX + ItemInsetX;

            using (var badgeBrush = new SolidBrush(UiStyle.Accent))
            using (var badgePath = UiStyle.RoundedRectPath(new Rectangle(headerIconX, 11, IconSize, IconSize), 4))
            {
                e.Graphics.FillPath(badgeBrush, badgePath);
            }

            TextRenderer.DrawText(
                e.Graphics,
                "AT",
                AppFonts.MicroBold,
                new Rectangle(headerIconX, 11, IconSize, IconSize),
                UiStyle.Background,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(
                e.Graphics,
                "Activity Tracker",
                AppFonts.Body,
                new Rectangle(headerTextX, 10, e.ToolStrip.Width - headerTextX - 12, 22),
                UiStyle.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            using (var divider = new Pen(UiStyle.Divider, 1f))
            {
                e.Graphics.DrawLine(divider, 0, HeaderHeight, e.ToolStrip.Width, HeaderHeight);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            // Border is drawn with the rounded background.
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // The gutter is transparent; icons are drawn at a fixed lane by OnRenderItemImage.
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Tag as string == HeaderTag || e.Item is ToolStripSeparator)
                return;

            if (!e.Item.Enabled && !e.Item.Selected)
                return;

            if (!e.Item.Selected && !e.Item.Pressed)
                return;

            // Item render callbacks receive a Graphics translated/clipped to the
            // item, so use item-local coordinates (not e.Item.Bounds).
            var rect = new Rectangle(
                ItemInsetX,
                1,
                e.Item.Width - ItemInsetX * 2,
                e.Item.Height - 2);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            using var brush = new SolidBrush(UiStyle.HoverBackground);
            using var path = UiStyle.RoundedRectPath(rect, ItemRadius);
            e.Graphics.FillPath(brush, path);
        }

        protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
        {
            // Drawn in OnRenderItemText for reliability (ShowImageMargin=false
            // can prevent this callback from firing on some systems).
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item.Tag as string == HeaderTag)
                return; // Header title is drawn with the background.

            if (e.Item is ToolStripSeparator)
                return;

            if (e.Item.Image != null)
            {
                var iconRect = new Rectangle(
                    IconX,
                    (e.Item.Height - IconSize) / 2,
                    IconSize,
                    IconSize);
                e.Graphics.DrawImage(e.Item.Image, iconRect);
            }

            var rect = new Rectangle(
                TextX,
                0,
                e.Item.Width - TextX - 8,
                e.Item.Height);

            TextRenderer.DrawText(
                e.Graphics,
                e.Text,
                e.Item.Font,
                rect,
                e.Item.ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            if (e.Item.Tag as string != DividerTag)
                return;

            int y = e.Item.Height / 2;
            using var pen = new Pen(UiStyle.Divider, 1f);
            e.Graphics.DrawLine(pen, 12, y, e.Item.Width - 12, y);
        }

        /// <summary>Applies the rounded card region once the menu has laid out.</summary>
        internal static void ApplyRegion(ContextMenuStrip menu)
        {
            var bounds = new Rectangle(0, 0, menu.Width, menu.Height);
            var old = menu.Region;
            menu.Region = new Region(UiStyle.RoundedRectPath(bounds, Radius));
            old?.Dispose();
        }
    }
}
