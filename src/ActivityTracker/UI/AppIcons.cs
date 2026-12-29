using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Loads and caches PNG icons embedded as assembly resources under
    /// Resources/Icons/. Loading each icon once and caching it avoids
    /// re-decoding the PNG (and re-allocating a GDI+ Image) every time a
    /// window that uses it is opened.
    /// </summary>
    internal static class AppIcons
    {
        private static readonly Assembly Assembly = Assembly.GetExecutingAssembly();
        private static readonly Dictionary<string, Image> Cache = new();

        // Update this if your project's default namespace differs.
        private const string ResourcePrefix = "ActivityTracker.Resources.Icons.";

        /// <summary>
        /// Loads (or returns a cached copy of) an icon by its file name,
        /// e.g. "sparkle.png". Throws with a helpful message listing all
        /// available embedded resources if the name doesn't match.
        /// </summary>
        public static Image Get(string fileName)
        {
            if (Cache.TryGetValue(fileName, out var cached))
                return cached;

            var resourceName = ResourcePrefix + fileName;

            using var stream = Assembly.GetManifestResourceStream(resourceName);

            if (stream == null)
            {
                var available = string.Join(", ", Assembly.GetManifestResourceNames());
                throw new FileNotFoundException(
                    $"Embedded icon resource not found: '{resourceName}'. " +
                    $"Available resources: {available}");
            }

            var image = Image.FromStream(stream);
            Cache[fileName] = image;
            return image;
        }

        private static readonly Dictionary<string, Image> TintedCache = new();

        /// <summary>
        /// Returns a cached, solid-color version of an embedded icon: every
        /// non-transparent pixel is repainted with <paramref name="color"/>,
        /// preserving alpha. Used for state-tinted glyphs (e.g. tab chips).
        /// </summary>
        public static Image GetTinted(string fileName, int width, int height, Color color)
        {
            var key = $"{fileName}|{width}x{height}|{color.ToArgb()}";
            if (TintedCache.TryGetValue(key, out var cached))
                return cached;

            var src = Get(fileName);
            var bmp = new Bitmap(width, height);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, 0, 0, width, height);
            }

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var p = bmp.GetPixel(x, y);
                if (p.A > 0)
                    bmp.SetPixel(x, y, Color.FromArgb(p.A, color));
            }

            TintedCache[key] = bmp;
            return bmp;
        }
    }
}