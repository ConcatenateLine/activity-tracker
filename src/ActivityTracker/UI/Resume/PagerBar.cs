using System;

#nullable enable
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Footer pager for Resume surfaces: "\u2039 Prev  1 2 3 \u2026 N  Next \u203A" plus an
    /// optional right-aligned hint. Labels size to their text for the spec's
    /// compact number row; page buttons are rebuilt whenever the page count
    /// changes and clicking raises <see cref="PageChanged"/>.
    /// </summary>
    internal sealed class PagerBar : Panel
    {
        public int CurrentPage { get; private set; }
        public int PageCount { get; private set; } = 1;

        public event Action<int>? PageChanged;

        private readonly List<Label> _pageLabels = new();
        private readonly Label _prevLabel;
        private readonly Label _nextLabel;
        private Label? _hintLabel;

        private const int ItemGap = 8;
        private const int TextPadding = 6;

        public PagerBar()
        {
            BackColor = Color.Transparent;
            DoubleBuffered = true;

            _prevLabel = CreateLabel("\u2039 Prev");
            _prevLabel.Click += (s, e) => GoToPage(CurrentPage - 1);
            Controls.Add(_prevLabel);

            _nextLabel = CreateLabel("Next \u203A");
            _nextLabel.Click += (s, e) => GoToPage(CurrentPage + 1);
            Controls.Add(_nextLabel);

            // Set last: assigning Height fires OnResize -> LayoutItems, which
            // needs the labels above to exist already.
            Height = 30;
        }

        public void SetHint(string hint)
        {
            _hintLabel ??= CreateLabel(string.Empty, ContentAlignment.MiddleRight);
            _hintLabel.Text = hint;
            _hintLabel.Font = AppFonts.Get(9f);
            if (!Controls.Contains(_hintLabel)) Controls.Add(_hintLabel);
            LayoutItems();
        }

        /// <summary>Updates page count/current page and rebuilds the number row.</summary>
        public void SetPages(int pageCount, int currentPage = 0)
        {
            PageCount = Math.Max(1, pageCount);
            CurrentPage = Math.Min(Math.Max(0, currentPage), PageCount - 1);
            RebuildPageLabels();
            UpdateStates();
            LayoutItems();
        }

        private void RebuildPageLabels()
        {
            foreach (var label in _pageLabels)
            {
                Controls.Remove(label);
                label.Dispose();
            }
            _pageLabels.Clear();

            // Pages to show: all when few, otherwise a window around current
            // with "\u2026" markers inline where pages are elided.
            var pages = new List<int>();
            if (PageCount <= 7)
            {
                for (int i = 0; i < PageCount; i++) pages.Add(i);
            }
            else
            {
                pages.Add(0);
                int start = Math.Max(1, CurrentPage - 1);
                int end = Math.Min(PageCount - 2, CurrentPage + 1);
                if (start > 1) pages.Add(-1); // ellipsis marker
                for (int i = start; i <= end; i++) pages.Add(i);
                if (end < PageCount - 2) pages.Add(-1);
                pages.Add(PageCount - 1);
            }

            foreach (var page in pages)
            {
                Label label;
                if (page == -1)
                {
                    label = CreateLabel("\u2026", ContentAlignment.MiddleCenter);
                }
                else
                {
                    label = CreateLabel((page + 1).ToString(), ContentAlignment.MiddleCenter);
                    label.Tag = page;
                    label.Click += (s, e) =>
                    {
                        if (s is Label l && l.Tag is int p) GoToPage(p);
                    };
                }

                _pageLabels.Add(label);
                Controls.Add(label);
            }
        }

        private void GoToPage(int page)
        {
            page = Math.Min(Math.Max(0, page), PageCount - 1);
            if (page == CurrentPage) return;
            CurrentPage = page;
            UpdateStates();
            LayoutItems();
            PageChanged?.Invoke(page);
        }

        private void UpdateStates()
        {
            _prevLabel.Enabled = CurrentPage > 0;
            _nextLabel.Enabled = CurrentPage < PageCount - 1;

            foreach (var label in _pageLabels)
            {
                bool current = label.Tag is int p && p == CurrentPage;
                label.Font = AppFonts.Get(10f, current ? FontStyle.Bold : FontStyle.Regular);
                label.ForeColor = current ? UiStyle.TextPrimary : UiStyle.TextSecondary;
            }
        }

        /// <summary>
        /// Re-applies colors after a theme switch \u2014 RetintTree flattens every
        /// SecondaryLabel to TextSecondary, so the current page's primary
        /// highlight has to be restored here.
        /// </summary>
        public void RetintTheme()
        {
            UpdateStates();
            if (_hintLabel != null) _hintLabel.ForeColor = UiStyle.TextSecondary;
        }

        private void LayoutItems()
        {
            int x = 4;
            int y = 0;
            int h = Height;

            int Place(Label? label)
            {
                if (label == null) return x;
                int w = TextRenderer.MeasureText(label.Text, label.Font).Width + TextPadding * 2;
                label.SetBounds(x, y, w, h);
                x += w + ItemGap;
                return x;
            }

            Place(_prevLabel);
            foreach (var label in _pageLabels) Place(label);
            Place(_nextLabel);

            if (_hintLabel != null)
            {
                int hintWidth = Math.Min(260, Math.Max(0, Width - x - 8));
                _hintLabel.SetBounds(Math.Max(x, Width - hintWidth - 4), y, hintWidth, h);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutItems();
        }

        private static Label CreateLabel(string text, ContentAlignment align = ContentAlignment.MiddleLeft)
        {
            return new SecondaryLabel
            {
                Text = text,
                Font = AppFonts.Get(10f),
                ForeColor = UiStyle.TextSecondary,
                TextAlign = align,
                BackColor = Color.Transparent,
                AutoSize = false,
                Cursor = Cursors.Hand
            };
        }
    }
}
