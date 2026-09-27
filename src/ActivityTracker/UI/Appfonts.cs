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
    /// Loads Ubuntu Mono from embedded resources so the UI looks the same on every
    /// machine, with no install step. Falls back to Consolas (ships with Windows)
    /// if the .ttf resources aren't found yet, so a missing font file never crashes
    /// startup — it just looks like the old UI until you add them.
    /// </summary>
    public static class AppFonts
    {
        private static readonly PrivateFontCollection _fonts = new();
        // Font data must stay in unmanaged memory for as long as the app runs;
        // these handles are deliberately never freed.
        private static readonly List<IntPtr> _memoryHandles = new();

        // ── Families ──────────────────────────────────────────────────────────────

        public static FontFamily Regular { get; }
        public static FontFamily Bold { get; }
        public static FontFamily Italic { get; }
        public static FontFamily BoldItalic { get; }

        // ── Type scale ────────────────────────────────────────────────────────────
        // One named font per UI role. When adding a new label, pick the role that
        // matches the CONTENT ("is this a title? a caption? body text?"), not a
        // pixel size — picking by size is how Title and TileValue ended up as
        // accidental duplicates before this scale existed. Drop to AppFonts.Get()
        // directly only for a genuine one-off that doesn't fit any role below.

        /// <summary>Screen/section titles, task/project names, big tile numbers.</summary>
        public static Font Title { get; }

        /// <summary>Small bold section headers ("NOTES", "TIMELINE"), badges, short keys.</summary>
        public static Font SectionLabel { get; }

        /// <summary>Primary readable content: row titles, descriptions, note text.</summary>
        public static Font Body { get; }

        /// <summary>Secondary/meta text: dates, hints, tooltips.</summary>
        public static Font Caption { get; }

        /// <summary>Dense UI text in tight spaces: list-row badges, pill text.</summary>
        public static Font Micro { get; }

        /// <summary>Same as <see cref="Micro"/>, bold — e.g. the priority-letter pill.</summary>
        public static Font MicroBold { get; }

        static AppFonts()
        {
            // Update this prefix if your project's default namespace / resource
            // folder structure changes — verify with GetManifestResourceNames().
            Regular    = LoadEmbedded("ActivityTracker.Resources.Fonts.UbuntuMono-Regular.ttf")    ?? new FontFamily("Consolas");
            Bold       = LoadEmbedded("ActivityTracker.Resources.Fonts.UbuntuMono-Bold.ttf")       ?? Regular;
            Italic     = LoadEmbedded("ActivityTracker.Resources.Fonts.UbuntuMono-Italic.ttf")     ?? Regular;
            BoldItalic = LoadEmbedded("ActivityTracker.Resources.Fonts.UbuntuMono-BoldItalic.ttf") ?? Bold;

            // Built after the families above, deliberately: these must NOT be property
            // initializers, since C# runs those before this constructor body, which
            // would call Get() while Regular/Bold are still unset.
            Title         = Get(13f, FontStyle.Bold);
            SectionLabel  = Get(10f, FontStyle.Bold);
            Body          = Get(10.5f);
            Caption       = Get(8.5f);
            Micro         = Get(7.5f);
            MicroBold     = Get(7.5f, FontStyle.Bold);
        }

        /// <summary>Drop-in replacement for `new Font("Segoe UI", size, style)`. Prefer the named
        /// type-scale properties above; use this directly only for a genuine one-off size.</summary>
        public static Font Get(float size, FontStyle style = FontStyle.Regular)
        {
            bool bold = style.HasFlag(FontStyle.Bold);
            bool italic = style.HasFlag(FontStyle.Italic);

            var family = (bold, italic) switch
            {
                (true, true) => BoldItalic,
                (true, false) => Bold,
                (false, true) => Italic,
                (false, false) => Regular
            };

            // Bold/Italic are baked into the chosen family, not style flags on Regular —
            // strip them so GDI+ doesn't also try to synthesize them on top.
            var effectiveStyle = style & ~(FontStyle.Bold | FontStyle.Italic);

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