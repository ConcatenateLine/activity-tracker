using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Builds the themed tray ContextMenuStrip matching canvas page 01
    /// (Tray icon + context menu). Pause Tracking is deliberately excluded.
    /// All item colors and icons refresh when UiStyle.ThemeChanged fires.
    /// </summary>
    internal sealed class TrayMenu : IDisposable
    {
        private const int MenuWidth = 220;
        private const int ItemHeight = 29;
        private const int DividerHeight = 9;
        private const int HeaderHeight = 38;

        private readonly List<Bitmap> _icons = new();
        private readonly List<(ToolStripMenuItem Item, TrayMenuGlyph Glyph)> _entries = new();

        public ContextMenuStrip Menu { get; }

        public TrayMenu(
            Action showLastActivity,
            Action addNote,
            Action tasks,
            Action settings,
            Action openDataFolder,
            Action exit,
            Action about)
        {
            Menu = new ContextMenuStrip
            {
                AutoSize = true,
                MinimumSize = new Size(MenuWidth, 0),
                MaximumSize = new Size(MenuWidth, 0), // fixed width; height still auto
                ImageScalingSize = new Size(16, 16),
                // Icons are drawn manually at a fixed lane by TrayMenuRenderer,
                // so the built-in image-margin gutter would just add dead space.
                ShowImageMargin = false,
                ShowCheckMargin = false,
                DropShadowEnabled = true,
                Padding = new Padding(0, 0, 0, 4),
                Font = AppFonts.Body,
                BackColor = UiStyle.CardBackground,
                ForeColor = UiStyle.TextPrimary,
                // Setting Renderer automatically switches RenderMode to Custom;
                // assigning RenderMode explicitly throws NotSupportedException.
                Renderer = new TrayMenuRenderer()
            };

            Menu.Opening += (s, e) => TrayMenuRenderer.ApplyRegion(Menu);
            UiStyle.ThemeChanged += RefreshTheme;

            Menu.Items.Add(new ToolStripLabel
            {
                Tag = TrayMenuRenderer.HeaderTag,
                AutoSize = false,
                Size = new Size(MenuWidth, HeaderHeight),
                Enabled = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            });

            AddItem("Show Last Activity", TrayMenuGlyph.Clock, showLastActivity);
            AddItem("Add Note…", TrayMenuGlyph.Pencil, addNote);
            AddItem("Tasks…", TrayMenuGlyph.List, tasks);
            AddDivider();
            AddItem("Settings…", TrayMenuGlyph.Settings, settings);
            AddItem("Open Data Folder", TrayMenuGlyph.Folder, openDataFolder);
            AddItem("Exit", TrayMenuGlyph.Exit, exit);
            AddDivider();
            AddItem("About — v1.0.0", TrayMenuGlyph.Info, about, secondary: true);

            RefreshTheme();
        }

        private void AddItem(
            string text,
            TrayMenuGlyph glyph,
            Action onClick,
            bool secondary = false)
        {
            var item = new ToolStripMenuItem(text)
            {
                AutoSize = false,
                Size = new Size(MenuWidth - 8, ItemHeight),
                Margin = new Padding(4, 1, 4, 1),
                Padding = new Padding(0),
                Font = AppFonts.Body,
                ImageScaling = ToolStripItemImageScaling.None,
                TextAlign = ContentAlignment.MiddleLeft,
                Tag = secondary ? "TraySecondary" : null
            };

            item.Click += (s, e) => onClick();
            Menu.Items.Add(item);
            _entries.Add((item, glyph));
        }

        private void AddDivider()
        {
            Menu.Items.Add(new ToolStripSeparator
            {
                Tag = TrayMenuRenderer.DividerTag,
                AutoSize = false,
                Size = new Size(MenuWidth, DividerHeight),
                Margin = new Padding(0, 4, 0, 4),
                Padding = Padding.Empty
            });
        }

        private void RefreshTheme()
        {
            if (Menu.IsDisposed) return;

            Menu.BackColor = UiStyle.CardBackground;
            Menu.ForeColor = UiStyle.TextPrimary;

            foreach (var icon in _icons)
                icon.Dispose();
            _icons.Clear();

            foreach (var (item, glyph) in _entries)
            {
                var color = glyph == TrayMenuGlyph.Exit
                    ? UiStyle.PriorityCritical
                    : UiStyle.TextSecondary;
                var bitmap = IconGenerator.CreateMenuIcon(glyph, color);
                _icons.Add(bitmap);
                item.Image = bitmap;

                item.ForeColor = glyph == TrayMenuGlyph.Exit
                    ? UiStyle.PriorityCritical
                    : item.Tag as string == "TraySecondary"
                        ? UiStyle.TextSecondary
                        : UiStyle.TextPrimary;
                item.Font = AppFonts.Body;
            }
        }

        public void Dispose()
        {
            UiStyle.ThemeChanged -= RefreshTheme;
            foreach (var icon in _icons)
                icon.Dispose();
            _icons.Clear();
            Menu.Dispose();
        }
    }
}
