using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ActivityTracker.UI
{
    public static class IconGenerator
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private static readonly Color LegacyBlue = Color.FromArgb(0, 120, 212);

        public static Icon CreateCustomIcon() => CreateCustomIcon(LegacyBlue);

        /// <summary>
        /// Tray glyph clock drawn in the supplied theme color (UiStyle.Accent
        /// for the themed tray icon). Callers own the returned Icon.
        /// </summary>
        public static Icon CreateCustomIcon(Color color)
        {
            var bitmap = new Bitmap(32, 32);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var pen = new Pen(color, 3);
                using var brush = new SolidBrush(color);

                // Outer circle
                graphics.DrawEllipse(pen, 4, 4, 24, 24);

                // Clock hands
                graphics.DrawLine(pen, 16, 16, 16, 8);  // Hour hand
                graphics.DrawLine(pen, 16, 16, 22, 16); // Minute hand

                // Center dot
                graphics.FillEllipse(brush, 14, 14, 4, 4);
            }

            // Icon.FromHandle wraps the HICON; clone so the bitmap can be disposed
            // and destroy the temporary HICON to avoid leaking GDI handles.
            var hicon = bitmap.GetHicon();
            using var temp = Icon.FromHandle(hicon);
            var icon = (Icon)temp.Clone();
            DestroyIcon(hicon);
            return icon;
        }

        /// <summary>
        /// 16x16 line icons for the themed tray context menu. Strokes mirror
        /// the SVG glyphs on canvas page 01; color comes from UiStyle tokens so
        /// they follow the active light/dark theme.
        /// </summary>
        public static Bitmap CreateMenuIcon(TrayMenuGlyph glyph, Color color)
        {
            var bitmap = new Bitmap(16, 16);
            using var g = Graphics.FromImage(bitmap);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(color, 1.35f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            using var brush = new SolidBrush(color);

            switch (glyph)
            {
                case TrayMenuGlyph.Clock:
                    g.DrawEllipse(pen, 2, 2, 12, 12);
                    g.DrawLine(pen, 8, 4.7f, 8, 8);
                    g.DrawLine(pen, 8, 8, 10.2f, 9.5f);
                    break;

                case TrayMenuGlyph.Pencil:
                    g.DrawLine(pen, 12.1f, 2.7f, 13.3f, 3.9f);
                    g.DrawLine(pen, 12.1f, 2.7f, 6.6f, 10.6f);
                    g.DrawLine(pen, 3.2f, 11f, 3.5f, 13f);
                    g.DrawLine(pen, 3.5f, 13f, 5.5f, 12.7f);
                    g.DrawLine(pen, 5.5f, 12.7f, 12.1f, 2.7f);
                    break;

                case TrayMenuGlyph.List:
                    g.DrawLine(pen, 3f, 5.5f, 13f, 5.5f);
                    g.DrawLine(pen, 3f, 8f, 13f, 8f);
                    g.DrawLine(pen, 3f, 10.5f, 9.5f, 10.5f);
                    break;

                case TrayMenuGlyph.Settings:
                    g.DrawEllipse(pen, 2.5f, 2.5f, 11f, 11f);
                    g.DrawLine(pen, 8, 7.5f, 8, 10.5f);
                    g.FillEllipse(brush, 7.3f, 4.8f, 1.4f, 1.4f);
                    break;

                case TrayMenuGlyph.Folder:
                    g.DrawLine(pen, 2.2f, 5.2f, 5.6f, 5.2f);
                    g.DrawLine(pen, 5.6f, 5.2f, 6.8f, 3.5f);
                    g.DrawLine(pen, 6.8f, 3.5f, 11.6f, 3.5f);
                    g.DrawLine(pen, 11.6f, 3.5f, 11.6f, 5.2f);
                    g.DrawLine(pen, 11.6f, 5.2f, 2.2f, 5.2f);
                    g.DrawLine(pen, 2.2f, 5.2f, 2.2f, 12.5f);
                    g.DrawLine(pen, 2.2f, 12.5f, 13.8f, 12.5f);
                    g.DrawLine(pen, 13.8f, 12.5f, 13.8f, 3.5f);
                    break;

                case TrayMenuGlyph.Exit:
                    g.DrawLine(pen, 4, 4, 12, 12);
                    g.DrawLine(pen, 12, 4, 4, 12);
                    break;

                case TrayMenuGlyph.Info:
                    g.DrawEllipse(pen, 2.5f, 2.5f, 11f, 11f);
                    g.DrawLine(pen, 8, 7f, 8, 10.5f);
                    g.FillEllipse(brush, 7.3f, 4.7f, 1.4f, 1.4f);
                    break;
            }

            return bitmap;
        }

        public static Bitmap CreateCmdIcon()
        {
            var bitmap = new Bitmap(20, 20);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);

            using var pen = new Pen(Color.FromArgb(0, 120, 212), 2);
            using var brush = new SolidBrush(Color.FromArgb(0, 120, 212));

            // Terminal square
            graphics.DrawRectangle(pen, 2, 4, 16, 12);
            // Prompt symbol >
            graphics.DrawLine(pen, 5, 10, 9, 14);
            graphics.DrawLine(pen, 5, 14, 9, 10);
            graphics.DrawLine(pen, 9, 14, 14, 14);

            return bitmap;
        }

        public static Bitmap CreateNoteIcon()
        {
            var bitmap = new Bitmap(20, 20);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);

            using var pen = new Pen(Color.FromArgb(0, 120, 212), 2);

            // Document rectangle
            graphics.DrawRectangle(pen, 3, 2, 14, 16);
            // Lines
            graphics.DrawLine(pen, 5, 6, 15, 6);
            graphics.DrawLine(pen, 5, 10, 15, 10);
            graphics.DrawLine(pen, 5, 14, 12, 14);

            return bitmap;
        }

        public static Bitmap CreateActivityIcon()
        {
            var bitmap = new Bitmap(20, 20);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);

            using var pen = new Pen(Color.FromArgb(0, 120, 212), 2);
            using var brush = new SolidBrush(Color.FromArgb(0, 120, 212));

            // Circle
            graphics.DrawEllipse(pen, 2, 2, 16, 16);
            // Hands
            graphics.DrawLine(pen, 10, 10, 10, 5);
            graphics.DrawLine(pen, 10, 10, 14, 10);
            // Center dot
            graphics.FillEllipse(brush, 9, 9, 2, 2);

            return bitmap;
        }

        public static Bitmap CreateFolderIcon()
        {
            var bitmap = new Bitmap(20, 20);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);

            using var pen = new Pen(Color.FromArgb(0, 120, 212), 2);

            // Folder shape
            graphics.DrawLine(pen, 2, 6, 8, 6);
            graphics.DrawLine(pen, 8, 6, 10, 4);
            graphics.DrawLine(pen, 10, 4, 18, 4);
            graphics.DrawLine(pen, 18, 4, 18, 16);
            graphics.DrawLine(pen, 18, 16, 2, 16);
            graphics.DrawLine(pen, 2, 16, 2, 6);

            return bitmap;
        }

        public static Bitmap CreateExitIcon()
        {
            var bitmap = new Bitmap(20, 20);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);

            using var pen = new Pen(Color.FromArgb(200, 50, 50), 2);

            // X shape
            graphics.DrawLine(pen, 5, 5, 15, 15);
            graphics.DrawLine(pen, 15, 5, 5, 15);

            return bitmap;
        }

        public static Bitmap CreateAddIcon()
        {
            var bitmap = new Bitmap(20, 20);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);

            using var pen = new Pen(Color.FromArgb(0, 120, 212), 2);

            // Plus sign
            graphics.DrawLine(pen, 10, 4, 10, 16);
            graphics.DrawLine(pen, 4, 10, 16, 10);

            return bitmap;
        }
    }

    public enum TrayMenuGlyph
    {
        Clock,
        Pencil,
        List,
        Settings,
        Folder,
        Exit,
        Info
    }
}
