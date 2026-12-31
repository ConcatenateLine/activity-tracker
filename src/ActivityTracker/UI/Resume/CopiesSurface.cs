using System;

#nullable enable
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using ActivityTracker.Database;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Copies tab: clipboard history as flat rows ("[HH:mm:ss] preview") \u00E2\u20AC\u201D
    /// the spec shows no day grouping here, just divider-separated rows in a
    /// fixed-size pager. Shared DATE+TIME sidebar filters and search; the
    /// selected row gets the spec's rounded hover-box treatment and
    /// double-click or the " Copy" action re-copies the raw text.
    /// </summary>
    internal sealed class CopiesSurface : ResumeSurface
    {
        private sealed class CopyItem
        {
            public DateTime Timestamp;
            public string RawText = string.Empty;
            public string Preview = string.Empty;
        }

        private const int FetchLimit = 400;
        private const int RowHeight = 28;
        private const int SurfacePadding = 6;
        private const int PageSize = 12;

        private readonly List<CopyItem> _all = new();
        private readonly List<CopyItem> _filtered = new();
        private readonly BufferedListBox _list;
        private Label? _actionLabel;
        private System.Windows.Forms.Timer? _flashTimer;

        public CopiesSurface(SQLiteDatabase database)
            : base(chrome: true, searchPlaceholder: "\u2315 Search copies\u2026")
        {
            foreach (var copy in database.GetRecentCopyActions(FetchLimit))
            {
                _all.Add(new CopyItem
                {
                    Timestamp = copy.Timestamp,
                    RawText = copy.Text ?? string.Empty,
                    Preview = FormatPreview(copy.Text ?? string.Empty)
                });
            }
            _all.Sort((a, b) => b.Timestamp.CompareTo(a.Timestamp));

            _list = new BufferedListBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = UiStyle.BackgroundAlt,
                ForeColor = UiStyle.TextPrimary,
                Font = AppFonts.Get(10f),
                IntegralHeight = false,
                DrawMode = DrawMode.OwnerDrawVariable,
                SelectionMode = SelectionMode.One
            };
            EnableDoubleBuffer(_list);

            _list.MeasureItem += OnMeasureItem;
            _list.DrawItem += OnDrawItem;
            _list.DoubleClick += (s, e) => CopySelected();

            void LayoutList()
            {
                _list.SetBounds(
                    SurfacePadding, SurfacePadding,
                    Math.Max(10, Surface.Width - SurfacePadding * 2),
                    Math.Max(10, Surface.Height - SurfacePadding * 2));
            }
            Surface.Resize += (s, e) => LayoutList();
            LayoutList();

            Surface.Controls.Add(_list);
            _list.BringToFront();
            foreach (Control c in Surface.Controls)
                if (c is Panel) c.BringToFront();

            // The spec's copies header shows the " Copy" action instead of a
            // count label; the count lives in the pager hint.
            CountLabel.Visible = false;

            _actionLabel = ActionLabel;
            _actionLabel.Visible = true;
            _actionLabel.Click += (s, e) => CopySelected();

            RefreshContent();
        }

        private static string FormatPreview(string text)
        {
            if (string.IsNullOrEmpty(text)) return "(empty)";

            var collapsed = string.Join(
                " ",
                text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => line.Trim()));

            const int maxLength = 100;
            return collapsed.Length > maxLength
                ? collapsed.Substring(0, maxLength) + "\u2026"
                : collapsed;
        }

        /// <summary>Copies the selected row's raw clipboard text.</summary>
        public void CopySelected()
        {
            int index = _list.SelectedIndex;
            if (index < 0 || index >= _filtered.Count) return;

            int itemIndex = Pager.CurrentPage * PageSize + index;
            if (itemIndex < 0 || itemIndex >= _filtered.Count) return;

            var item = _filtered[itemIndex];
            if (string.IsNullOrEmpty(item.RawText)) return;

            try
            {
                Clipboard.SetText(item.RawText);
                FlashCopied();
            }
            catch
            {
                // Clipboard can be briefly locked by another process.
            }
        }

        private void FlashCopied()
        {
            if (_actionLabel == null) return;

            _actionLabel.Text = "Copied";
            _flashTimer?.Stop();
            _flashTimer?.Dispose();
            _flashTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _flashTimer.Tick += (s, e) =>
            {
                _actionLabel.Text = " Copy";
                _flashTimer?.Stop();
            };
            _flashTimer.Start();
        }

        protected override void RefreshContent()
        {
            _filtered.Clear();
            _filtered.AddRange(_all
                .Where(i => PassesFilters(i.Timestamp))
                .Where(i => SearchMatches(i.Preview)));

            int pages = Math.Max(1, (int)Math.Ceiling(_filtered.Count / (double)PageSize));
            ReportCount(_filtered.Count);
            Pager.SetHint($"{_filtered.Count} items \u00B7 double-click copies full text");

            if (_filtered.Count == 0)
            {
                _list.Items.Clear();
                Pager.SetPages(1, 0);
                ShowEmpty(
                    "No clipboard copies match the current filters.",
                    "Clipboard history is empty \u2014 copy something and it lands here within seconds.");
                return;
            }

            HideEmpty();
            Pager.SetPages(pages, Math.Min(Pager.CurrentPage, pages - 1));
            ShowPage(Pager.CurrentPage);
        }

        private void ShowPage(int page)
        {
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();

                int start = page * PageSize;
                int take = Math.Min(PageSize, _filtered.Count - start);
                if (take <= 0) return;

                for (int i = 0; i < take; i++)
                    _list.Items.Add(start + i); // stores index into _filtered

                if (_list.Items.Count > 0) _list.SelectedIndex = 0;
            }
            finally
            {
                _list.EndUpdate();
            }
        }

        private void OnMeasureItem(object? sender, MeasureItemEventArgs e)
        {
            e.ItemHeight = RowHeight;
        }

        private void OnDrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;

            int itemIndex = Pager.CurrentPage * PageSize + e.Index;
            if (itemIndex < 0 || itemIndex >= _filtered.Count) return;

            var item = _filtered[itemIndex];
            var bounds = e.Bounds;
            bool selected = (_list.SelectedIndex == e.Index);
            bool isLast = e.Index == _list.Items.Count - 1;

            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            // Selected row: rounded hover-box with border (spec).
            if (selected)
            {
                var box = new Rectangle(e.Bounds.X + 2, e.Bounds.Y + 1, e.Bounds.Width - 4, e.Bounds.Height - 2);
                using var path = UiStyle.RoundedRectPath(box, 6);
                using (var brush = new SolidBrush(UiStyle.HoverBackground))
                    e.Graphics.FillPath(brush, path);
                using (var pen = new Pen(UiStyle.Border, 1f))
                    e.Graphics.DrawPath(pen, path);
            }
            else if (!isLast)
            {
                // Flat rows are separated by a full-width bottom divider.
                using var pen = new Pen(UiStyle.Border, 1f);
                e.Graphics.DrawLine(pen, bounds.X, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
            }

            // "[HH:mm:ss]" timestamp prefix in secondary color (spec padding 9px).
            string timeText = $"[{item.Timestamp:HH\\:mm\\:ss}]";
            using var timeFont = AppFonts.Get(9f);
            var timeSize = TextRenderer.MeasureText(e.Graphics, timeText, timeFont);
            TextRenderer.DrawText(
                e.Graphics, timeText, timeFont,
                new Rectangle(bounds.X + 9, bounds.Y, timeSize.Width + 4, bounds.Height),
                UiStyle.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            // Preview text after a ~2-space gap, ellipsized.
            using var textFont = AppFonts.Get(10f);
            int textX = bounds.X + 9 + timeSize.Width + 14;
            TextRenderer.DrawText(
                e.Graphics, item.Preview, textFont,
                new Rectangle(textX, bounds.Y, bounds.Width - (textX - bounds.X) - 9, bounds.Height),
                UiStyle.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}


