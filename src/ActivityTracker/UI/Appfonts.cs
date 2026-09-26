#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Loads JetBrains Mono from embedded resources so the UI looks the same on
    /// every machine, with no install step. Falls back to Consolas (ships with
    /// Windows) if the .ttf resources aren't found yet, so a missing font file
    /// never crashes startup — it just looks like the old UI until you add them.
    /// </summary>
    public static class AppFonts
    {
        private static readonly PrivateFontCollection _fonts = new();
        // Font data must stay in unmanaged memory for as long as the app runs;
        // these handles are deliberately never freed.
        private static readonly List<IntPtr> _memoryHandles = new();

        public static FontFamily Bold { get; }
        public static FontFamily BoldItalic { get; }
        public static FontFamily Italic { get; }
        public static FontFamily Regular { get; }

        static AppFonts()
        {
            // Update this prefix if your project's default namespace isn't "ActivityTracker" —
            // see the troubleshooting note below for how to find the exact resource name.
            Regular = LoadEmbedded("ActivityTracker.Resources.Fonts.UbuntuMono-Regular.ttf") ?? new FontFamily("Consolas");
            Bold    = LoadEmbedded("ActivityTracker.Resources.Fonts.UbuntuMono-Bold.ttf")    ?? Regular;
            Italic  = LoadEmbedded("ActivityTracker.Resources.Fonts.UbuntuMono-Italic.ttf")  ?? Regular;
            BoldItalic = LoadEmbedded("ActivityTracker.Resources.Fonts.UbuntuMono-BoldItalic.ttf") ?? Bold;
        }

        /// <summary>Drop-in replacement for `new Font("Segoe UI", size, style)`.</summary>
        public static Font Get(float size, FontStyle style = FontStyle.Regular)
        {
            bool wantsBold = style.HasFlag(FontStyle.Bold);
            bool wantsItalic = style.HasFlag(FontStyle.Italic);
            
            var family = wantsBold ? (wantsItalic ? BoldItalic : Bold) : (wantsItalic ? Italic : Regular);

            // Bold is a separate embedded family here, not a style flag on Regular —
            // strip it so GDI+ doesn't also try to synthesize bold on top of it.
            var effectiveStyle = wantsBold ? (wantsItalic ? (style & ~FontStyle.Bold & ~FontStyle.Italic) : (style & ~FontStyle.Bold)) : (wantsItalic ? (style & ~FontStyle.Italic) : style);
            if (effectiveStyle == 0) effectiveStyle = FontStyle.Regular;

            return new Font(family, size, effectiveStyle);
        }

        private static FontFamily? LoadEmbedded(string resourceName)
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream == null) return null;

            var data = new byte[stream.Length];
            int offset = 0;
            while (offset < data.Length)
            {
                int read = stream.Read(data, offset, data.Length - offset);
                if (read == 0) break;
                offset += read;
            }

            var handle = Marshal.AllocCoTaskMem(data.Length);
            Marshal.Copy(data, 0, handle, data.Length);
            _memoryHandles.Add(handle);

            _fonts.AddMemoryFont(handle, data.Length);
            return _fonts.Families[_fonts.Families.Length - 1];
        }
    }
}
