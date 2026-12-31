using System;

#nullable enable
using System.Drawing;
using System.Windows.Forms;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Base chrome for every Resume window tab: a search row (search box +
    /// right-side count/action label), a rounded BackgroundAlt content
    /// surface, a <see cref="PagerBar"/> footer and a centered two-line empty
    /// state. Subclasses fill <see cref="Surface"/> with their list and
    /// override <see cref="RefreshContent"/> to apply search + sidebar filters.
    /// </summary>
    internal class ResumeSurface : Panel
    {
        protected Panel Surface { get; }
        protected PagerBar Pager { get; }
        protected TextBox SearchBox { get; }
        protected Label CountLabel { get; }
        protected Label ActionLabel { get; }

        private readonly Label _emptyTitle;
        private readonly Label _emptyBody;
        private readonly Panel _emptyPanel;
        private readonly Panel _searchRow;
        private readonly RoundedInput _searchInput;
        private readonly bool _chrome;
        private readonly string _searchPlaceholder;
        private FilterPanel? _dateTimeFilters;
        private Panel? _filters;

        /// <summary>Raised when the filtered item count changes (for tab hints).</summary>
        public event Action<int>? ItemCountChanged;

        /// <summary>
        /// Whether <see cref="Surface"/> paints the spec's bg-alt card +
        /// border. Split-pane tabs (Notes) override to false and go transparent.
        /// </summary>
        protected virtual bool DrawSurfaceChrome => true;

        public string SearchText => SearchBox.Text;

        public ResumeSurface(bool chrome = true, string searchPlaceholder = "Search\u2026")
        {
            _chrome = chrome;
            _searchPlaceholder = searchPlaceholder;
            Dock = DockStyle.Fill;
            BackColor = Color.Transparent;
            DoubleBuffered = true;

            // ---- search row ----
            _searchRow = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(Width, 30),
                BackColor = Color.Transparent,
            };

            _searchInput = new RoundedInput(
                altBackground: true, radius: 8, fontSize: 10f,
                placeholder: searchPlaceholder);
            _searchInput.Box.Text = searchPlaceholder;
            SearchBox = _searchInput.Box;

            SearchBox.GotFocus += (s, e) =>
            {
                if (SearchBox.Text == searchPlaceholder)
                {
                    SearchBox.Text = string.Empty;
                    SearchBox.ForeColor = UiStyle.TextPrimary;
                }
            };
            SearchBox.LostFocus += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(SearchBox.Text))
                {
                    SearchBox.Text = searchPlaceholder;
                    SearchBox.ForeColor = UiStyle.TextSecondary;
                }
            };
            SearchBox.TextChanged += (s, e) => RefreshContent();

            CountLabel = new SecondaryLabel
            {
                Font = AppFonts.Get(9.5f),
                ForeColor = UiStyle.TextSecondary,
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = Color.Transparent,
                AutoSize = false,
                Visible = false
            };

            ActionLabel = new AccentLabel
            {
                Text = "\u29C9 Copy",
                Font = AppFonts.Get(10f),
                ForeColor = UiStyle.Accent,
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = Color.Transparent,
                AutoSize = false,
                Cursor = Cursors.Hand,
                Visible = false
            };
            ActionLabel.MouseEnter += (s, e) => ActionLabel.ForeColor = UiStyle.HoverText;
            ActionLabel.MouseLeave += (s, e) => ActionLabel.ForeColor = UiStyle.Accent;

            _searchRow.Controls.Add(_searchInput);
            _searchRow.Controls.Add(CountLabel);
            _searchRow.Controls.Add(ActionLabel);
            Controls.Add(_searchRow);

            // ---- content surface ----
            Surface = new Panel
            {
                Location = new Point(0, 38),
                Size = new Size(10, 10), // real bounds applied by LayoutChrome on resize
                BackColor = UiStyle.BackgroundAlt
            };
            EnableDoubleBuffer(Surface);
            UiStyle.ApplyRoundedRegion(Surface, 8);
            Surface.Paint += (s, e) =>
            {
                if (!DrawSurfaceChrome) return;
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var pen = new Pen(UiStyle.Border, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, Surface.Width - 1, Surface.Height - 1), 8);
                e.Graphics.DrawPath(pen, path);
            };
            Controls.Add(Surface);

            // ---- empty state (centered over the surface) ----
            _emptyPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Visible = false
            };

            _emptyTitle = new SecondaryLabel
            {
                Font = AppFonts.Get(10.5f),
                ForeColor = UiStyle.TextSecondary,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent,
                AutoSize = false
            };

            _emptyBody = new Label
            {
                Font = AppFonts.Get(10.5f),
                ForeColor = UiStyle.TextPrimary,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent,
                AutoSize = false
            };

            _emptyPanel.Controls.Add(_emptyTitle);
            _emptyPanel.Controls.Add(_emptyBody);
            _emptyPanel.Resize += (s, e) => LayoutEmptyState();
            Surface.Controls.Add(_emptyPanel);

            // ---- pager ----
            Pager = new PagerBar
            {
                Location = new Point(0, 0),
                Size = new Size(10, 30),
            };
            Pager.PageChanged += page => RefreshContent();
            Controls.Add(Pager);

            LayoutChrome(false);
        }

        /// <summary>Subclass hook: (re)build list content from current filters.</summary>
        protected virtual void RefreshContent() { }

        /// <summary>Binds a sidebar filter panel; its changes trigger refresh.</summary>
        public void BindFilters(Panel? filters)
        {
            if (_filters is IResumeFilter old) old.Changed -= OnFiltersChanged;
            _filters = filters;
            if (_filters is IResumeFilter filter) filter.Changed += OnFiltersChanged;
            _dateTimeFilters = filters as FilterPanel;
        }

        private void OnFiltersChanged() => RefreshContent();

        /// <summary>The currently bound sidebar filter panel (any type).</summary>
        protected Panel? BoundFilters => _filters;

        /// <summary>Shows the centered empty state instead of the list.</summary>
        protected void ShowEmpty(string line1, string line2)
        {
            _emptyTitle.Text = line1;
            _emptyBody.Text = line2;
            _emptyPanel.Visible = true;
            LayoutEmptyState();
        }

        protected void HideEmpty() => _emptyPanel.Visible = false;

        /// <summary>Reports the filtered count to the window (tab hint).</summary>
        protected void ReportCount(int count) => ItemCountChanged?.Invoke(count);

        /// <summary>True when the search box holds real text (not the placeholder).</summary>
        protected bool SearchMatches(string text)
        {
            if (string.IsNullOrWhiteSpace(SearchBox.Text) || SearchBox.Text == _searchPlaceholder)
                return true;
            return text.IndexOf(SearchBox.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Applies the shared date/time bounds to a timestamp.</summary>
        protected bool PassesFilters(DateTime timestamp)
        {
            var filters = _dateTimeFilters;
            if (filters == null) return true;

            var date = timestamp.Date;
            if (filters.DateFrom.HasValue && date < filters.DateFrom.Value.Date) return false;
            if (filters.DateTo.HasValue && date > filters.DateTo.Value.Date) return false;

            var time = timestamp.TimeOfDay;
            if (filters.TimeFrom.HasValue && time < filters.TimeFrom.Value) return false;
            if (filters.TimeTo.HasValue && time > filters.TimeTo.Value) return false;

            return true;
        }

        private void LayoutEmptyState()
        {
            int w = _emptyPanel.Width;
            int h = _emptyPanel.Height;

            _emptyTitle.SetBounds(20, h / 2 - 30, w - 40, 20);
            _emptyBody.SetBounds(20, h / 2 - 6, w - 40, 40);
        }

        private void LayoutChrome(bool performLayout)
        {
            if (Width <= 0 || Height <= 0) return;

            int searchH = _chrome ? 30 : 0;
            int pagerH = _chrome ? 34 : 0;

            _searchRow.SetBounds(0, 0, Width, searchH);
            _searchRow.Visible = _chrome;
            _searchInput.SetBounds(10, 0, Math.Max(40, Width - 140), searchH);
            CountLabel.SetBounds(Math.Max(0, Width - 124), 0, 112, searchH);
            ActionLabel.SetBounds(Math.Max(0, Width - 74), 0, 66, searchH);

            Surface.SetBounds(0, _chrome ? 38 : 0, Width, Height - (_chrome ? 38 : 0) - pagerH - 4);
            Pager.SetBounds(0, Height - pagerH, Width, 30);
            Pager.Visible = _chrome;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChrome(false);
        }

        /// <summary>
        /// Re-asserts colors RetintTree can't know about (e.g. the pager's
        /// current-page highlight). Called by the window after RetintTree.
        /// </summary>
        public virtual void RetintTheme() => Pager.RetintTheme();

        protected static void EnableDoubleBuffer(Control control)
        {
            try
            {
                var prop = typeof(Control).GetProperty("DoubleBuffered",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                prop?.SetValue(control, true);
            }
            catch
            {
                // Best-effort; flicker reduction only.
            }
        }
    }
}
