using System;

#nullable enable
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ActivityTracker.Database;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Activities tab: a unified, day-grouped timeline of app/window switches
    /// and logged commands. Rows carry a colored type chip (APP / CMD / FILE),
    /// an HH:mm:ss timestamp and the entry text. Sidebar DATE+TIME filters,
    /// the search box and the pager (one day-group per page) all feed the
    /// same <see cref="ListBox"/> rendered with OwnerDrawVariable.
    /// </summary>
    internal sealed class ActivitiesSurface : ResumeSurface
    {
        private enum ActivityKind { App, Command, File }

        private sealed class ActivityItem
        {
            public DateTime Timestamp;
            public ActivityKind Kind;
            public string Text = string.Empty;
        }

        private sealed class Row
        {
            public bool IsHeader;
            public string HeaderText = string.Empty;
            public ActivityItem? Item;
        }

        private const int FetchLimit = 400;
        private const int HeaderHeight = 24;
        private const int RowHeight = 24;
        private const int SurfacePaddingX = 12;
        private const int SurfacePaddingY = 10;

        private readonly List<ActivityItem> _all = new();
        private readonly List<Row> _pageRows = new();
        private readonly List<List<ActivityItem>> _dayGroups = new();
        private readonly BufferedListBox _list;

        public ActivitiesSurface(SQLiteDatabase database)
            : base(chrome: true, searchPlaceholder: "\u2315 Search activities\u2026")
        {
            LoadData(database);

            _list = new BufferedListBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = UiStyle.BackgroundAlt,
                ForeColor = UiStyle.TextPrimary,
                Font = AppFonts.Get(10f),
                IntegralHeight = false,
                DrawMode = DrawMode.OwnerDrawVariable,
                SelectionMode = SelectionMode.None,
                HorizontalScrollbar = false
            };
            EnableDoubleBuffer(_list);

            _list.MeasureItem += OnMeasureItem;
            _list.DrawItem += OnDrawItem;

            // Inset so the ListBox doesn't cover the surface's painted border
            // (spec surface padding: 10px vertical, 12px horizontal).
            void LayoutList()
            {
                _list.SetBounds(
                    SurfacePaddingX, SurfacePaddingY,
                    Math.Max(10, Surface.Width - SurfacePaddingX * 2),
                    Math.Max(10, Surface.Height - SurfacePaddingY * 2));
            }
            Surface.Resize += (s, e) => LayoutList();
            LayoutList();

            Surface.Controls.Add(_list);
            _list.BringToFront();
            // Keep the empty-state panel above the list.
            foreach (Control c in Surface.Controls)
                if (c is Panel) c.BringToFront();

            CountLabel.Visible = true;

            Pager.SetHint("pages = day groups \u00B7 search + sidebar filters");

            RefreshContent();
        }

        private void LoadData(SQLiteDatabase database)
        {
            foreach (var app in database.GetRecentAppActivity(FetchLimit))
            {
                var title = Migration.UnprotectTitle(app.TitleEncrypted);
                _all.Add(new ActivityItem
                {
                    Timestamp = app.Timestamp,
                    Kind = ActivityKind.App,
                    Text = $"{app.AppName} \u2014 {title}"
                });
            }

            foreach (var cmd in database.GetRecentCommands(FetchLimit))
            {
                _all.Add(new ActivityItem
                {
                    Timestamp = cmd.Timestamp,
                    Kind = ClassifyCommand(cmd.Command),
                    Text = cmd.Command
                });
            }

            _all.Sort((a, b) => b.Timestamp.CompareTo(a.Timestamp));
        }

        /// <summary>
        /// Commands that are really file paths get the FILE chip; everything
        /// else stays CMD. Heuristic: path separators plus a file extension.
        /// </summary>
        private static ActivityKind ClassifyCommand(string command)
        {
            var text = command.Trim().Trim('"');
            bool hasSeparator = text.Contains('\\') || text.Contains('/');
            bool hasExtension = Path.HasExtension(text);
            return hasSeparator && hasExtension ? ActivityKind.File : ActivityKind.Command;
        }

        protected override void RefreshContent()
        {
            // Filter
            var filtered = _all
                .Where(i => PassesFilters(i.Timestamp))
                .Where(i => SearchMatches(i.Text))
                .ToList();

            ReportCount(filtered.Count);
            CountLabel.Text = $"{filtered.Count} item{(filtered.Count == 1 ? "" : "s")}";

            // Group by day (desc)
            _dayGroups.Clear();
            foreach (var group in filtered.GroupBy(i => i.Timestamp.Date).OrderByDescending(g => g.Key))
                _dayGroups.Add(group.OrderByDescending(i => i.Timestamp).ToList());

            if (_dayGroups.Count == 0)
            {
                _pageRows.Clear();
                _list.Items.Clear();
                Pager.SetPages(1, 0);
                ShowEmpty(
                    "No activity matches the current filters.",
                    "No window or command activity recorded yet \u2014 start working and entries appear here automatically.");
                return;
            }

            HideEmpty();
            Pager.SetPages(_dayGroups.Count, Math.Min(Pager.CurrentPage, _dayGroups.Count - 1));
            ShowPage(Pager.CurrentPage);
        }

        private void ShowPage(int page)
        {
            _pageRows.Clear();
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();

                if (page < 0 || page >= _dayGroups.Count) return;

                var group = _dayGroups[page];
                var day = group[0].Timestamp.Date;
                string header = day == DateTime.Today ? "TODAY"
                    : day == DateTime.Today.AddDays(-1) ? "YESTERDAY"
                    : day.ToString("ddd, MMM d");

                _pageRows.Add(new Row
                {
                    IsHeader = true,
                    HeaderText = $"{header} \u00B7 {group.Count}"
                });

                foreach (var item in group)
                    _pageRows.Add(new Row { Item = item });

                foreach (var row in _pageRows)
                    _list.Items.Add(row);
            }
            finally
            {
                _list.EndUpdate();
            }
        }

        private void OnMeasureItem(object? sender, MeasureItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _pageRows.Count) return;
            e.ItemHeight = _pageRows[e.Index].IsHeader ? HeaderHeight : RowHeight;
        }

        private void OnDrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _pageRows.Count) return;

            var row = _pageRows[e.Index];
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            if (row.IsHeader)
            {
                using var font = AppFonts.Get(9f, FontStyle.Bold);
                TextRenderer.DrawText(
                    e.Graphics, row.HeaderText, font,
                    new Rectangle(e.Bounds.X + 2, e.Bounds.Y, e.Bounds.Width - 4, e.Bounds.Height),
                    UiStyle.Accent,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                return;
            }

            var item = row.Item!;
            var bounds = e.Bounds;

            // Spec row: 6px left pad, 30px chip, 8px gap, 48px time, 8px gap.
            // Type chip: fixed 30px column, bold colored text.
            var (kindText, kindColor) = item.Kind switch
            {
                ActivityKind.App => ("APP", UiStyle.StatusInProgress),
                ActivityKind.File => ("FILE", UiStyle.ContextTag),
                _ => ("CMD", UiStyle.PriorityMedium)
            };

            using var chipFont = AppFonts.Get(8.5f, FontStyle.Bold);
            TextRenderer.DrawText(
                e.Graphics, kindText, chipFont,
                new Rectangle(bounds.X + 6, bounds.Y, 30, bounds.Height),
                kindColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            // Timestamp: fixed 48px column, secondary.
            using var timeFont = AppFonts.Get(9f);
            TextRenderer.DrawText(
                e.Graphics, item.Timestamp.ToString("HH:mm:ss"), timeFont,
                new Rectangle(bounds.X + 44, bounds.Y, 48, bounds.Height),
                UiStyle.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            // Entry text: ellipsized, primary.
            using var textFont = AppFonts.Get(10f);
            TextRenderer.DrawText(
                e.Graphics, item.Text, textFont,
                new Rectangle(bounds.X + 100, bounds.Y, bounds.Width - 108, bounds.Height),
                UiStyle.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}


