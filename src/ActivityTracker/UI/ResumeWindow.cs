using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ActivityTracker.Database;
using ActivityTracker.UI.Resume;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Centered activity resume window, restyled to the page-04 Doop spec:
    /// 880px borderless window with a header bar (AT badge + "Resume" + close),
    /// a 560px card holding a 160px tab sidebar (Activities / Notes / Copies /
    /// Log / Projects) beside the active tab's surface.
    ///
    /// Slice 1 implements the shell plus the Activities and Copies surfaces
    /// (search, sidebar DATE+TIME filters, day-grouped pager). Notes, Log and
    /// Projects render placeholder panes until their slices land.
    /// </summary>
    public class ResumeWindow : Form
    {
        #nullable enable

        private enum TabKind
        {
            Activities,
            Notes,
            Copies,
            Log,
            Projects
        }

        private sealed class TabSpec
        {
            public TabKind Kind;
            public string Title = string.Empty;
            public string IconFile = string.Empty;
            public ResumeSurface Surface = null!;
            public Panel? Filters;
        }

        private const int WindowWidth = 880;
        private const int WindowHeight = 640;

        private const int OuterPadding = 10;
        private const int HeaderHeight = 42;
        private const int HeaderGap = 8;
        private const int CardRadius = 14;
        private const int ContentPadding = 12;

        private const int SidebarWidth = 160;
        private const int SidebarGap = 12;
        private const int TabButtonHeight = 38;
        private const int TabButtonGap = 6;
        private const int TabRadius = 8;
        private const int IconChipSize = 16;

        private readonly SQLiteDatabase _database;
        private readonly Dictionary<TabKind, TabSpec> _tabs = new();
        private readonly Dictionary<TabKind, TabButtonControls> _tabButtons = new();

        private Panel? _contentHost;
        private Panel? _filterHost;
        private TabKind _activeTab = TabKind.Activities;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x02000000; // WS_EX_COMPOSITED - reduce whole-window flicker
                return cp;
            }
        }

        // == Singleton pattern for ResumeWindow ==
        private static ResumeWindow? _currentInstance;

        public static void ShowSingle(SQLiteDatabase database)
        {
            if (_currentInstance is { IsDisposed: false })
            {
                if (_currentInstance.WindowState == FormWindowState.Minimized)
                    _currentInstance.WindowState = FormWindowState.Normal;

                _currentInstance.Activate();
                _currentInstance.BringToFront();
                return;
            }

            _currentInstance = new ResumeWindow(database);
            _currentInstance.Show();
        }

        public ResumeWindow(SQLiteDatabase database)
        {
            UiStyle.ThemeChanged += OnThemeChanged;

            _database = database;
            BuildTabs();
            InitializeComponent();
            SelectTab(TabKind.Activities);

            FormClosed += (s, e) =>
            {
                UiStyle.ThemeChanged -= OnThemeChanged;

                Region?.Dispose();

                if (_currentInstance == this)
                    _currentInstance = null;
            };
        }

        private void BuildTabs()
        {
            var activitiesFilters = new FilterPanel();
            var copiesFilters = new FilterPanel();

            _tabs[TabKind.Activities] = new TabSpec
            {
                Kind = TabKind.Activities,
                Title = "Activities",
                IconFile = "ActivityIcon.png",
                Surface = new ActivitiesSurface(_database),
                Filters = activitiesFilters
            };
            _tabs[TabKind.Activities].Surface.BindFilters(activitiesFilters);

            var notesFilters = new TopicFilterPanel();

            _tabs[TabKind.Notes] = new TabSpec
            {
                Kind = TabKind.Notes,
                Title = "Notes",
                IconFile = "NoteIcon.png",
                Surface = new NotesSurface(_database),
                Filters = notesFilters
            };
            _tabs[TabKind.Notes].Surface.BindFilters(notesFilters);

            _tabs[TabKind.Copies] = new TabSpec
            {
                Kind = TabKind.Copies,
                Title = "Copies",
                IconFile = "CmdIcon.png",
                Surface = new CopiesSurface(_database),
                Filters = copiesFilters
            };
            _tabs[TabKind.Copies].Surface.BindFilters(copiesFilters);

            var logFilters = new LogFilterPanel();

            _tabs[TabKind.Log] = new TabSpec
            {
                Kind = TabKind.Log,
                Title = "Log",
                IconFile = "CmdIcon.png",
                Surface = new LogSurface(_database),
                Filters = logFilters
            };
            _tabs[TabKind.Log].Surface.BindFilters(logFilters);

            var projectsFilters = new ProjectsFilterPanel();

            _tabs[TabKind.Projects] = new TabSpec
            {
                Kind = TabKind.Projects,
                Title = "Projects",
                IconFile = "FolderIcon.png",
                Surface = new ProjectsSurface(_database),
                Filters = projectsFilters
            };
            _tabs[TabKind.Projects].Surface.BindFilters(projectsFilters);
        }

        private void OnThemeChanged()
        {
            if (InvokeRequired) { BeginInvoke(OnThemeChanged); return; }
            UiStyle.RetintTree(this);
            SelectTab(_activeTab); // restyle tab buttons for the new theme
            foreach (var spec in _tabs.Values)
                spec.Surface.RetintTheme();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Tab))
            {
                CycleTab(1);
                return true;
            }

            if (keyData == (Keys.Control | Keys.Shift | Keys.Tab))
            {
                CycleTab(-1);
                return true;
            }

            if (keyData == (Keys.Control | Keys.C) && _activeTab == TabKind.Copies)
            {
                (_tabs[TabKind.Copies].Surface as CopiesSurface)?.CopySelected();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void CycleTab(int direction)
        {
            int index = Array.IndexOf(TabOrder, _activeTab);
            int next = (index + direction + TabOrder.Length) % TabOrder.Length;
            SelectTab(TabOrder[next]);
        }

        private void InitializeComponent()
        {
            SuspendLayout();

            Text = "Activity Tracker - Resume";
            Width = WindowWidth;
            Height = WindowHeight;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = UiStyle.Background;
            DoubleBuffered = true;

            // ---------------------------------------------------------
            // Header bar: AT badge + "Resume" + close glyph
            // ---------------------------------------------------------

            var headerPanel = new Panel
            {
                Location = new Point(OuterPadding, OuterPadding),
                Size = new Size(WindowWidth - OuterPadding * 2, HeaderHeight),
                BackColor = UiStyle.NotchBar
            };
            UiStyle.ApplyRoundedRegion(headerPanel, CardRadius);

            var badge = new AccentBadge
            {
                Text = "AT",
                Font = AppFonts.MicroBold,
                ForeColor = UiStyle.Background,
                Location = new Point(14, 12),
                Size = new Size(18, 18)
            };
            headerPanel.Controls.Add(badge);

            var headerLabel = new Label
            {
                Text = "Resume",
                Font = AppFonts.Title,
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(40, 0),
                Size = new Size(180, HeaderHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.NotchBar
            };
            headerPanel.Controls.Add(headerLabel);

            var closeGlyph = UiStyle.CreateCloseGlyph(() => Close());
            closeGlyph.Size = new Size(28, 28);
            closeGlyph.Location = new Point(headerPanel.Width - 34, 7);
            closeGlyph.BackColor = UiStyle.NotchBar;
            headerPanel.Controls.Add(closeGlyph);

            UiStyle.MakeDraggable(this, headerPanel);
            UiStyle.MakeDraggable(this, headerLabel);
            UiStyle.MakeDraggable(this, badge);

            // ---------------------------------------------------------
            // Content card
            // ---------------------------------------------------------

            int cardTop = OuterPadding + HeaderHeight + HeaderGap;
            int cardHeight = WindowHeight - cardTop - OuterPadding;

            var contentCard = new Panel
            {
                Location = new Point(OuterPadding, cardTop),
                Size = new Size(WindowWidth - OuterPadding * 2, cardHeight),
                BackColor = UiStyle.CardBackground
            };
            UiStyle.ApplyRoundedRegion(contentCard, CardRadius);
            contentCard.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.ContainerBorder, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, contentCard.Width - 1, contentCard.Height - 1),
                    CardRadius);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, path);
            };

            // ---------------------------------------------------------
            // Left tab rail
            // ---------------------------------------------------------

            var sidebarPanel = new Panel
            {
                Location = new Point(ContentPadding, ContentPadding),
                Size = new Size(SidebarWidth, contentCard.Height - ContentPadding * 2),
                BackColor = UiStyle.CardBackground
            };
            contentCard.Controls.Add(sidebarPanel);

            int tabTop = 0;
            foreach (var kind in TabOrder)
            {
                var spec = _tabs[kind];
                AddTabButton(sidebarPanel, spec, ref tabTop);
            }

            // Divider under the tab rail.
            var railDivider = new Panel
            {
                Location = new Point(0, tabTop + 4),
                Size = new Size(SidebarWidth, 1),
                BackColor = UiStyle.Divider
            };
            sidebarPanel.Controls.Add(railDivider);

            // Per-tab filter sections live here; only some tabs have one.
            _filterHost = new Panel
            {
                Location = new Point(0, railDivider.Bottom + 10),
                Size = new Size(SidebarWidth, sidebarPanel.Height - railDivider.Bottom - 10),
                BackColor = Color.Transparent
            };
            sidebarPanel.Controls.Add(_filterHost);

            // Filter panels stay parented (Visible-toggled) so they dispose
            // with the window instead of leaking ThemeChanged subscriptions.
            foreach (var spec in _tabs.Values)
            {
                if (spec.Filters == null) continue;
                spec.Filters.Parent = _filterHost;
                spec.Filters.Location = new Point(0, 0);
                spec.Filters.Visible = false;
            }

            // Spec: 12px gap, 1px divider, 12px gap between rail and content.
            var railDividerV = new FilterPanel.DividerLine
            {
                Location = new Point(ContentPadding + SidebarWidth + SidebarGap, ContentPadding),
                Size = new Size(1, contentCard.Height - ContentPadding * 2)
            };
            contentCard.Controls.Add(railDividerV);

            // ---------------------------------------------------------
            // Right content host
            // ---------------------------------------------------------

            int contentLeft = ContentPadding + SidebarWidth + SidebarGap + 1 + SidebarGap;
            int contentWidth = contentCard.Width - contentLeft - ContentPadding;

            _contentHost = new Panel
            {
                Location = new Point(contentLeft, ContentPadding),
                Size = new Size(contentWidth, contentCard.Height - ContentPadding * 2),
                BackColor = Color.Transparent
            };
            contentCard.Controls.Add(_contentHost);

            foreach (var spec in _tabs.Values)
            {
                spec.Surface.Parent = _contentHost;
                spec.Surface.Visible = false;
            }

            Controls.Add(contentCard);
            Controls.Add(headerPanel);

            Shown += (s, e) =>
            {
                ApplyWindowRegion();
                Activate();
            };

            Resize += (s, e) => ApplyWindowRegion();

            UiStyle.CloseOnEscape(this);

            ResumeLayout(false);
            PerformLayout();
        }

        private void AddTabButton(Panel sidebar, TabSpec spec, ref int top)
        {
            var button = new Panel
            {
                Location = new Point(0, top),
                Size = new Size(SidebarWidth, TabButtonHeight),
                Cursor = Cursors.Hand,
                BackColor = UiStyle.CardBackground
            };
            UiStyle.ApplyRoundedRegion(button, TabRadius);

            // Icon chip: rounded square tinted per selection state.
            var chip = new IconChip(spec.IconFile);
            chip.Location = new Point(12, (TabButtonHeight - IconChipSize) / 2);
            chip.Size = new Size(IconChipSize, IconChipSize);

            var label = new Label
            {
                Text = spec.Title,
                Font = AppFonts.Get(10.5f),
                Location = new Point(36, 0),
                Size = new Size(SidebarWidth - 40, TabButtonHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent,
                ForeColor = UiStyle.TextSecondary
            };

            button.Controls.Add(chip);
            button.Controls.Add(label);

            EventHandler clickHandler = (s, e) => SelectTab(spec.Kind);
            button.Click += clickHandler;
            chip.Click += clickHandler;
            label.Click += clickHandler;

            EventHandler enter = (s, e) =>
            {
                if (_activeTab != spec.Kind) button.BackColor = UiStyle.HoverBackground;
            };
            EventHandler leave = (s, e) =>
            {
                if (_activeTab != spec.Kind) button.BackColor = UiStyle.CardBackground;
            };

            button.MouseEnter += enter;
            chip.MouseEnter += enter;
            label.MouseEnter += enter;
            button.MouseLeave += leave;
            chip.MouseLeave += leave;
            label.MouseLeave += leave;

            sidebar.Controls.Add(button);
            _tabButtons[spec.Kind] = new TabButtonControls(button, label, chip);

            top += TabButtonHeight + TabButtonGap;
        }

        private void SelectTab(TabKind kind)
        {
            _activeTab = kind;
            SuspendLayout();
            try
            {
                foreach (var pair in _tabButtons)
                {
                    bool selected = pair.Key == kind;
                    var spec = _tabs[pair.Key];

                    pair.Value.Container.BackColor = selected ? UiStyle.Accent : UiStyle.CardBackground;
                    pair.Value.Label.ForeColor = selected ? UiStyle.TextPrimary : UiStyle.TextSecondary;
                    pair.Value.Label.Font = AppFonts.Get(10.5f, selected ? FontStyle.Bold : FontStyle.Regular);
                    pair.Value.Chip.IsSelected = selected;
                    spec.Surface.Visible = selected;
                }

                // Swap the sidebar filter section (panels stay parented; only
                // visibility changes so nothing is detached or leaked).
                if (_filterHost != null)
                {
                    var active = _tabs[kind].Filters;
                    foreach (Control c in _filterHost.Controls)
                        c.Visible = c == active;
                }
            }
            finally
            {
                ResumeLayout(true);
            }
        }

        private void ApplyWindowRegion()
        {
            UiStyle.ApplyRoundedRegion(this, CardRadius);
        }

        private readonly struct TabButtonControls
        {
            public Panel Container { get; }
            public Label Label { get; }
            public IconChip Chip { get; }

            public TabButtonControls(Panel container, Label label, IconChip chip)
            {
                Container = container;
                Label = label;
                Chip = chip;
            }
        }

        private static readonly TabKind[] TabOrder =
        {
            TabKind.Activities,
            TabKind.Notes,
            TabKind.Copies,
            TabKind.Log,
            TabKind.Projects
        };

        /// <summary>
        /// 16px rounded icon chip for the tab rail. Selected = Background fill
        /// with an accent-tinted icon; unselected = muted fill, secondary icon.
        /// </summary>
        private sealed class IconChip : Panel
        {
            private readonly string _iconFile;
            private bool _isSelected;

            public bool IsSelected
            {
                get => _isSelected;
                set
                {
                    if (_isSelected == value) return;
                    _isSelected = value;
                    Invalidate();
                }
            }

            public IconChip(string iconFile)
            {
                _iconFile = iconFile;
                BackColor = Color.Transparent;
                DoubleBuffered = true;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;

                var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
                using var path = UiStyle.RoundedRectPath(bounds, 4);
                e.Graphics.SetClip(path);

                // The source icons are full-color opaque PNGs; draw them directly.
                // (Tinting fully-opaque pixels produced a solid-color block.)
                var icon = AppIcons.Get(_iconFile);
                e.Graphics.DrawImage(icon, 0, 0, Width, Height);

                // Dim unselected icons slightly so the active tab stands out.
                if (!_isSelected)
                {
                    using var dim = new SolidBrush(Color.FromArgb(90, UiStyle.CardBackground));
                    e.Graphics.FillRectangle(dim, bounds);
                }

                e.Graphics.ResetClip();
            }
        }

        /// <summary>Owner-drawn accent badge (same technique as the notch bar).</summary>
        private sealed class AccentBadge : Label
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(UiStyle.NotchBar);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

                var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
                using var path = UiStyle.RoundedRectPath(bounds, 4);
                using var brush = new SolidBrush(UiStyle.Accent);
                e.Graphics.FillPath(brush, path);

                TextRenderer.DrawText(
                    e.Graphics,
                    Text,
                    Font,
                    ClientRectangle,
                    ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }
}
