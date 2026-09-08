using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ActivityTracker.UI
{
    public static class IconGenerator
    {
        public static Icon CreateCustomIcon()
        {
            var bitmap = new Bitmap(32, 32);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            // Background - light gray
            graphics.Clear(Color.FromArgb(240, 240, 240));

            // Draw a stylized clock/activity symbol in professional blue
            using var pen = new Pen(Color.FromArgb(0, 120, 212), 3);
            using var brush = new SolidBrush(Color.FromArgb(0, 120, 212));

            // Outer circle
            graphics.DrawEllipse(pen, 4, 4, 24, 24);

            // Clock hands
            graphics.DrawLine(pen, 16, 16, 16, 8);  // Hour hand
            graphics.DrawLine(pen, 16, 16, 22, 16); // Minute hand

            // Center dot
            graphics.FillEllipse(brush, 14, 14, 4, 4);

            // Convert to icon
            var icon = Icon.FromHandle(bitmap.GetHicon());
            return icon;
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
}
