using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using ActivityTracker.Database;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Centered activity resume window using the same visual language as
    /// ResumeNotification, NoteDialog and HotkeyOverlay:
    /// black header, dark card surfaces, subtle borders, rounded corners,
    /// shared UiStyle colors and Segoe UI typography.
    ///
    /// Layout: a left vertical tab rail (Activities / Notes / Copies) next
    /// to a content pane whose text swaps to match the selected tab.
    /// </summary>
    public class ResumeWindow : Form
    {
        #nullable enable
        
        private enum TabKind
        {
            Activities,
            Notes,
            Copies
        }

        private const int WindowWidth = 760;
        private const int WindowHeight = 550;

        private const int OuterPadding = 10;
        private const int HeaderHeight = 42;
        private const int CardRadius = 14;
        private const int ContentPadding = 12;
        private const int HeaderGap = 8;

        private const int SidebarWidth = 130;
        private const int SidebarGap = 12;
        private const int TabButtonHeight = 38;
        private const int TabButtonGap = 6;
        private const int TabRadius = 8;

        private readonly SQLiteDatabase _database;

        private TextBox? _box;
        private Label? _contentTitleLabel;
        private Panel? _dividerPanel;

        private const int CopyPreviewMaxLength = 120;

        private ListBox? _copiesListBox;
        private readonly List<string> _copyRawTexts = new();

        private Label? _copyActionButton;
        private System.Windows.Forms.Timer? _copyFeedbackTimer;


        private ListBox? _notesListBox;
        private readonly List<string> _noteRawTexts = new();
        private readonly List<DateTime> _noteTimestamps = new();

        private const int NoteItemHeight = 54;

        private readonly struct TabButtonControls
        {
            public Panel Container { get; }
            public Label Label { get; }

            public TabButtonControls(Panel container, Label label)
            {
                Container = container;
                Label = label;
            }
        }

        private readonly Dictionary<TabKind, TabButtonControls> _tabButtons = new();

        private readonly Dictionary<TabKind, string> _tabContent = new();
        private readonly Dictionary<TabKind, string> _tabTitles = new()
        {
            { TabKind.Activities, "Activity details" },
            { TabKind.Notes, "Notes" },
            { TabKind.Copies, "Clipboard copies" }
        };

        private TabKind _activeTab = TabKind.Activities;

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
            InitializeComponent();
            LoadResumeData();
            SelectTab(TabKind.Activities);

            FormClosed += (s, e) =>
            {
                UiStyle.ThemeChanged -= OnThemeChanged; // avoid a static event leak

                Region?.Dispose();
                _copyFeedbackTimer?.Dispose();

                if (_currentInstance == this)
                    _currentInstance = null;
            };
        }

        private void OnThemeChanged()
        {
            if (InvokeRequired) { BeginInvoke(OnThemeChanged); return; }
            UiStyle.RetintTree(this);
            // plus any window-specific re-tinting: selected tab button colors,
            // the Paint-based border colors on cards/textboxes, etc.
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

            if (keyData == (Keys.Control | Keys.C) &&
                (_activeTab == TabKind.Copies || _activeTab == TabKind.Notes))
            {
                CopySelectedEntryToClipboard();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>
        /// Moves the active tab forward (+1) or backward (-1) in <see cref="TabOrder"/>,
        /// wrapping around at the ends.
        /// </summary>
        private void CycleTab(int direction)
        {
            int index = Array.IndexOf(TabOrder, _activeTab);
            int next = (index + direction + TabOrder.Length) % TabOrder.Length;
            SelectTab(TabOrder[next]);
        }

        private void InitializeComponent()
        {
            SuspendLayout();

            Text = "Activity Tracker - Last Activity";
            Width = WindowWidth;
            Height = WindowHeight;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = UiStyle.Background;
            DoubleBuffered = true;

            // ---------------------------------------------------------
            // Header
            // ---------------------------------------------------------

            var headerPanel = new Panel
            {
                Location = new Point(OuterPadding, OuterPadding),
                Size = new Size(WindowWidth - OuterPadding * 2, HeaderHeight),
                BackColor = UiStyle.NotchBar
            };

            UiStyle.ApplyRoundedRegion(headerPanel, CardRadius);

            var headerLabel = new Label
            {
                Text = "Resume",
                Font = AppFonts.Title,
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(14, 0),
                Size = new Size(180, HeaderHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.NotchBar
            };

            headerPanel.Controls.Add(headerLabel);

            var subtitleLabel = new Label
            {
                Text = "Last activity",
                Font = AppFonts.Caption,
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(88, 0),
                Size = new Size(150, HeaderHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.NotchBar
            };

            headerPanel.Controls.Add(subtitleLabel);

            var closeGlyph = UiStyle.CreateCloseGlyph(() => Close());
            closeGlyph.Size = new Size(28, 28);
            closeGlyph.Location = new Point(headerPanel.Width - 34, 7);
            closeGlyph.BackColor = UiStyle.NotchBar;
            headerPanel.Controls.Add(closeGlyph);

            UiStyle.MakeDraggable(this, headerPanel);
            UiStyle.MakeDraggable(this, headerLabel);
            UiStyle.MakeDraggable(this, subtitleLabel);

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

            // -------------------------------------------------------
            // Left vertical tab rail
            // -------------------------------------------------------

            var sidebarPanel = new Panel
            {
                Location = new Point(ContentPadding, ContentPadding),
                Size = new Size(SidebarWidth, contentCard.Height - ContentPadding * 2),
                BackColor = UiStyle.CardBackground,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left
            };

            contentCard.Controls.Add(sidebarPanel);

            int tabTop = 0;
            AddTabButton(sidebarPanel, TabKind.Activities, "Activities", "ActivityIcon.png", ref tabTop);
            AddTabButton(sidebarPanel, TabKind.Notes, "Notes", "NoteIcon.png", ref tabTop);
            AddTabButton(sidebarPanel, TabKind.Copies, "Copies", "CmdIcon.png", ref tabTop);

            // Thin vertical divider between the tab rail and the content pane.
            _dividerPanel = new Panel
            {
                Location = new Point(ContentPadding + SidebarWidth + (SidebarGap / 2) - 1, ContentPadding),
                Size = new Size(1, contentCard.Height - ContentPadding * 2),
                BackColor = UiStyle.Divider,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left
            };

            contentCard.Controls.Add(_dividerPanel);

            // -------------------------------------------------------
            // Right content pane
            // -------------------------------------------------------

            int contentLeft = ContentPadding + SidebarWidth + SidebarGap;
            int contentWidth = contentCard.Width - contentLeft - ContentPadding;

            _contentTitleLabel = new Label
            {
                Text = _tabTitles[TabKind.Activities],
                Font = AppFonts.SectionLabel,
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(contentLeft, 8),
                Size = new Size(contentWidth, 20),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.CardBackground,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            contentCard.Controls.Add(_contentTitleLabel);

            // Inner text surface. It remains monospace because commands,
            // paths and Git output benefit from fixed-width alignment.
            _box = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                ReadOnly = true,
                Font = AppFonts.Body,
                BackColor = UiStyle.BackgroundAlt,
                ForeColor = UiStyle.TextPrimary,
                BorderStyle = BorderStyle.None,
                Location = new Point(contentLeft, 31),
                Size = new Size(
                    contentWidth,
                    contentCard.Height - 43),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                         AnchorStyles.Left | AnchorStyles.Right,
            };

            contentCard.Controls.Add(_box);

            // Subtle inner border around the text surface — rounded to match
            // the spec's 8px inner cards.
            const int SurfaceRadius = 8;
            UiStyle.ApplyRoundedRegion(_box, SurfaceRadius);
            _box.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.Border, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, _box.Width - 1, _box.Height - 1), SurfaceRadius);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, path);
            };

            Controls.Add(contentCard);
            Controls.Add(headerPanel);

            // Dedicated list for the Copies tab: each row is one clipboard entry,
            // selectable, so the user can pick one and copy it back out.
            _copiesListBox = new ListBox
            {
                Font = AppFonts.Body,
                BackColor = UiStyle.CardBackground,
                ForeColor = UiStyle.TextPrimary,
                BorderStyle = BorderStyle.None,
                IntegralHeight = false,
                Location = _box.Location,
                Size = _box.Size,
                Anchor = _box.Anchor,
                Visible = false
            };

            _copiesListBox.DrawMode = DrawMode.OwnerDrawFixed;
            _copiesListBox.ItemHeight = 20;

            _copiesListBox.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;

                e.DrawBackground();

                bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                var bg = selected ? UiStyle.HoverBackground : UiStyle.BackgroundAlt;
                var fg = selected ? UiStyle.HoverText : UiStyle.TextPrimary;

                using var bgBrush = new SolidBrush(bg);
                e.Graphics.FillRectangle(bgBrush, e.Bounds);

                var text = _copiesListBox!.Items[e.Index].ToString() ?? string.Empty;

                TextRenderer.DrawText(
                    e.Graphics,
                    text,
                    e.Font,
                    new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height),
                    fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };

            _copiesListBox.DoubleClick += (s, e) => CopySelectedEntryToClipboard();

            contentCard.Controls.Add(_copiesListBox);

            // Subtle inner border, matching the rounded TextBox surface.
            UiStyle.ApplyRoundedRegion(_copiesListBox, SurfaceRadius);
            _copiesListBox.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.Border, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, _copiesListBox.Width - 1, _copiesListBox.Height - 1), SurfaceRadius);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, path);
            };

            // Small "Copy" action, shown only on the Copies tab, aligned to the
            // right edge of the section title row.
            _copyActionButton = new Label
            {
                Text = "⧉ Copy",
                Font = AppFonts.SectionLabel,
                ForeColor = UiStyle.Accent,
                AutoSize = false,
                Size = new Size(70, 20),
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = UiStyle.CardBackground,
                Cursor = Cursors.Hand,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Visible = false
            };

            _copyActionButton.Location = new Point(
                contentCard.Width - ContentPadding - _copyActionButton.Width,
                8);

            _copyActionButton.MouseEnter += (s, e) => _copyActionButton.ForeColor = UiStyle.HoverText;
            _copyActionButton.MouseLeave += (s, e) => _copyActionButton.ForeColor = UiStyle.Accent;
            _copyActionButton.Click += (s, e) => CopySelectedEntryToClipboard();

            contentCard.Controls.Add(_copyActionButton);
            _copyActionButton.BringToFront();

            // Dedicated list for the Notes tab: each row renders as a small card —
            // note content as the main line, timestamp pinned bottom-right.
            _notesListBox = new ListBox
            {
                Font = AppFonts.Body,
                BackColor = UiStyle.BackgroundAlt,
                ForeColor = UiStyle.TextPrimary,
                BorderStyle = BorderStyle.None,
                IntegralHeight = false,
                Location = _box!.Location,
                Size = _box.Size,
                Anchor = _box.Anchor,
                Visible = false,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = NoteItemHeight
            };

            _notesListBox.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;

                e.DrawBackground();

                bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                var bg = selected ? UiStyle.HoverBackground : UiStyle.BackgroundAlt;

                using var bgBrush = new SolidBrush(bg);
                e.Graphics.FillRectangle(bgBrush, e.Bounds);

                var content = e.Index < _noteRawTexts.Count ? _noteRawTexts[e.Index] : string.Empty;
                var timestamp = e.Index < _noteTimestamps.Count ? _noteTimestamps[e.Index] : DateTime.MinValue;

                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                // Main content: takes the top portion of the row, wraps across
                // up to two lines, ellipsized if it still doesn't fit.
                var contentRect = new Rectangle(
                    e.Bounds.X + 10,
                    e.Bounds.Y + 6,
                    e.Bounds.Width - 20,
                    e.Bounds.Height - 22);

                var displayText = string.IsNullOrWhiteSpace(content) ? "(empty note)" : content;

                TextRenderer.DrawText(
                    e.Graphics,
                    displayText,
                    e.Font,
                    contentRect,
                    UiStyle.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);

                // Timestamp: small, secondary color, anchored bottom-right —
                // reads like a card footer instead of a list-row prefix.
                using var timeFont = AppFonts.Micro;
                var timeText = timestamp == DateTime.MinValue ? string.Empty : timestamp.ToString("HH:mm:ss");
                var timeSize = TextRenderer.MeasureText(e.Graphics, timeText, timeFont);

                var timeRect = new Rectangle(
                    e.Bounds.Right - timeSize.Width - 12,
                    e.Bounds.Bottom - timeSize.Height - 6,
                    timeSize.Width,
                    timeSize.Height);

                TextRenderer.DrawText(
                    e.Graphics,
                    timeText,
                    timeFont,
                    timeRect,
                    UiStyle.TextSecondary,
                    TextFormatFlags.Right);

                // Thin divider under each card so rows stay distinguishable even
                // without a background contrast (e.g. two unselected rows in a row).
                using var dividerPen = new Pen(UiStyle.Divider, 1f);
                e.Graphics.DrawLine(
                    dividerPen,
                    e.Bounds.X + 10,
                    e.Bounds.Bottom - 1,
                    e.Bounds.Right - 10,
                    e.Bounds.Bottom - 1);
            };

            _notesListBox.DoubleClick += (s, e) => CopySelectedEntryToClipboard();

            contentCard.Controls.Add(_notesListBox);

            UiStyle.ApplyRoundedRegion(_notesListBox, SurfaceRadius);
            _notesListBox.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.Border, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, _notesListBox.Width - 1, _notesListBox.Height - 1), SurfaceRadius);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, path);
            };

            Resize += (s, e) => ApplyWindowRegion();

            Shown += (s, e) =>
            {
                ApplyWindowRegion();
                _box?.Select(0, 0);
                ActiveControl = null;
                Activate();
            };

            UiStyle.CloseOnEscape(this);

            FormClosed += (s, e) =>
            {
                Region?.Dispose();
                _copyFeedbackTimer?.Dispose();
            };

            ResumeLayout(false);
        }

        /// <summary>
        /// Creates one vertical tab button, wires its click/hover behavior,
        /// and advances <paramref name="top"/> for the next button.
        /// </summary>
        private void AddTabButton(Panel sidebar, TabKind kind, string text, string iconFileName, ref int top)
        {
            var button = new Panel
            {
                Location = new Point(0, top),
                Size = new Size(SidebarWidth, TabButtonHeight),
                Cursor = Cursors.Hand,
                BackColor = UiStyle.CardBackground
            };

            UiStyle.ApplyRoundedRegion(button, TabRadius);

            var icon = new PictureBox
            {
                Image = AppIcons.Get(iconFileName),
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(16, 16),
                Location = new Point(12, (TabButtonHeight - 16) / 2),
                BackColor = Color.Transparent
            };

            var label = new Label
            {
                Text = text,
                Font = AppFonts.Body,
                Location = new Point(36, 0),
                Size = new Size(SidebarWidth - 40, TabButtonHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent,
                ForeColor = UiStyle.TextSecondary
            };

            button.Controls.Add(icon);
            button.Controls.Add(label);

            // Click/hover wired on all three surfaces (panel, icon, label) since
            // the icon and label sit on top of the panel and would otherwise
            // swallow the mouse events meant for the tab as a whole.
            EventHandler clickHandler = (s, e) => SelectTab(kind);
            button.Click += clickHandler;
            icon.Click += clickHandler;
            label.Click += clickHandler;

            EventHandler enter = (s, e) =>
            {
                if (_activeTab != kind) button.BackColor = UiStyle.HoverBackground;
            };
            EventHandler leave = (s, e) =>
            {
                if (_activeTab != kind) button.BackColor = UiStyle.CardBackground;
            };

            button.MouseEnter += enter;
            icon.MouseEnter += enter;
            label.MouseEnter += enter;
            button.MouseLeave += leave;
            icon.MouseLeave += leave;
            label.MouseLeave += leave;

            sidebar.Controls.Add(button);
            _tabButtons[kind] = new TabButtonControls(button, label);

            top += TabButtonHeight + TabButtonGap;
        }

        /// <summary>
        /// Switches the active tab: restyles the tab buttons and swaps the
        /// content pane's title/text to match the selected tab's data.
        /// </summary>
        private void SelectTab(TabKind kind)
        {
            _activeTab = kind;

            foreach (var pair in _tabButtons)
            {
                bool selected = pair.Key == kind;
                pair.Value.Container.BackColor = selected ? UiStyle.Accent : UiStyle.CardBackground;
                pair.Value.Label.ForeColor = selected ? UiStyle.TextPrimary : UiStyle.TextSecondary;
                pair.Value.Label.Font = selected ? AppFonts.SectionLabel : AppFonts.Body;
            }

            if (_contentTitleLabel != null)
                _contentTitleLabel.Text = _tabTitles[kind];

            bool isCopies = kind == TabKind.Copies;
            bool isNotes = kind == TabKind.Notes;
            bool isActivities = kind == TabKind.Activities;

            if (_box != null)
                _box.Visible = isActivities;

            if (_copiesListBox != null)
                _copiesListBox.Visible = isCopies;

            if (_notesListBox != null)
                _notesListBox.Visible = isNotes;

            // The copy action now applies to any list-based tab, not just Copies.
            if (_copyActionButton != null)
                _copyActionButton.Visible = isCopies || isNotes;

            if (isCopies)
            {
                RefreshCopiesListBox();
            }
            else if (isNotes)
            {
                RefreshNotesListBox();
            }
            else if (_box != null)
            {
                _box.Text = _tabContent.TryGetValue(kind, out var text) ? text : "(no data)";
                _box.Select(0, 0);
                _box.SelectionStart = 0;
            }
        }

        private void ApplyWindowRegion()
        {
            UiStyle.ApplyRoundedRegion(this, CardRadius);
        }

        /// <summary>
        /// Loads and pre-builds the text for each tab (Activities, Notes,
        /// Copies) so switching tabs is just a text swap.
        /// </summary>
        private void LoadResumeData()
        {
            _tabContent[TabKind.Activities] = BuildActivitiesText();
            LoadNotesData();
            LoadCopiesData();
        }

        private string BuildActivitiesText()
        {
            var sb = new StringBuilder();

            var recentCommands = _database.GetRecentCommands(200);
            var recentApps = _database.GetRecentAppActivity(15);

            if (recentCommands.Count > 0)
            {
                var lastEntry = recentCommands[0];
                var lastDir = lastEntry.Directory;
                var ago = DateTime.Now - lastEntry.Timestamp;

                sb.AppendLine($"Resuming from {ago.ToString(@"hh\:mm\:ss")} ago");
                sb.AppendLine($"Last directory: {lastDir}");
                sb.AppendLine();
            }
            else
            {
                sb.AppendLine("No terminal activity logged yet.");
                sb.AppendLine();
            }

            if (recentApps.Count > 0)
            {
                sb.AppendLine($"Last {recentApps.Count} app/window switches:");

                foreach (var app in recentApps)
                {
                    var plainTitle = Migration.UnprotectTitle(app.TitleEncrypted);

                    sb.AppendLine(
                        $"  [{app.Timestamp.ToString("HH\\:mm\\:ss")}] " +
                        $"{app.AppName} - {plainTitle}");
                }

                sb.AppendLine();
            }

            if (recentCommands.Count > 0)
            {
                sb.AppendLine("Last 8 commands:");

                var commands = _database.GetRecentCommands(8);

                foreach (var cmd in commands)
                {
                    sb.AppendLine(
                        $"  [{cmd.Timestamp.ToString("HH\\:mm\\:ss")}] {cmd.Command}");
                }

                sb.AppendLine();

                var lastDir = recentCommands[0].Directory;

                if (Directory.Exists(lastDir))
                {
                    sb.AppendLine($"Recently modified files in {lastDir}:");

                    try
                    {
                        var files = Directory.GetFiles(
                                lastDir,
                                "*",
                                SearchOption.AllDirectories)
                            .OrderByDescending(f => File.GetLastWriteTime(f))
                            .Take(8);

                        foreach (var file in files)
                        {
                            sb.AppendLine($"  {File.GetLastWriteTime(file)}  {file}");
                        }
                    }
                    catch
                    {
                        sb.AppendLine("  (couldn't scan directory)");
                    }

                    sb.AppendLine();

                    var gitDir = Path.Combine(lastDir, ".git");

                    if (Directory.Exists(gitDir))
                    {
                        sb.AppendLine($"Git status ({lastDir}):");

                        try
                        {
                            var psi = new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = "git",
                                Arguments = "status --short",
                                WorkingDirectory = lastDir,
                                RedirectStandardOutput = true,
                                UseShellExecute = false,
                                CreateNoWindow = true
                            };

                            using var process = System.Diagnostics.Process.Start(psi);

                            if (process != null)
                            {
                                var output = process.StandardOutput.ReadToEnd();
                                process.WaitForExit();
                                sb.AppendLine(output);
                            }
                        }
                        catch
                        {
                            sb.AppendLine("  (git not available)");
                        }
                    }
                }
            }

            return sb.Length > 0 ? sb.ToString() : "No activity logged yet.";
        }

        private void LoadNotesData()
        {
            _noteRawTexts.Clear();
            _noteTimestamps.Clear();

            var notes = _database.GetRecentNotes(20);

            foreach (var note in notes)
            {
                _noteRawTexts.Add(note.Text ?? string.Empty);
                _noteTimestamps.Add(note.Timestamp);
            }
        }

        private void RefreshNotesListBox()
        {
            if (_notesListBox == null) return;

            _notesListBox.Items.Clear();

            if (_noteRawTexts.Count == 0)
            {
                _notesListBox.Items.Add("No notes logged yet.");
                _notesListBox.Enabled = false;
                return;
            }

            _notesListBox.Enabled = true;

            for (int i = 0; i < _noteRawTexts.Count; i++)
            {
                _notesListBox.Items.Add(i);
            }

            _notesListBox.SelectedIndex = 0;
        }
        private void LoadCopiesData()
        {
            _copyRawTexts.Clear();

            var recentCopies = _database.GetRecentCopyActions(20);

            foreach (var copy in recentCopies)
            {
                _copyRawTexts.Add(copy.Text ?? string.Empty);
            }

            _copyTimestamps.Clear();
            foreach (var copy in recentCopies)
            {
                _copyTimestamps.Add(copy.Timestamp);
            }
        }

        private readonly List<DateTime> _copyTimestamps = new();

        private void RefreshCopiesListBox()
        {
            if (_copiesListBox == null) return;

            _copiesListBox.Items.Clear();

            if (_copyRawTexts.Count == 0)
            {
                _copiesListBox.Items.Add("No clipboard copies logged yet.");
                _copiesListBox.Enabled = false;
                return;
            }

            _copiesListBox.Enabled = true;

            for (int i = 0; i < _copyRawTexts.Count; i++)
            {
                var timestamp = i < _copyTimestamps.Count ? _copyTimestamps[i] : DateTime.MinValue;
                var preview = FormatCopyPreview(_copyRawTexts[i]);
                _copiesListBox.Items.Add($"[{timestamp:HH\\:mm\\:ss}] {preview}");
            }

            _copiesListBox.SelectedIndex = 0;
        }

        /// <summary>
        /// Collapses a clipboard entry to a single scannable line for the list
        /// row. Full text is preserved separately in <see cref="_copyRawTexts"/>
        /// for the actual copy action.
        /// </summary>
        private static string FormatCopyPreview(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "(empty)";

            var collapsed = string.Join(
                " ",
                text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => line.Trim()));

            const int maxLength = 100;

            return collapsed.Length > maxLength
                ? collapsed.Substring(0, maxLength) + "…"
                : collapsed;
        }

        private void FlashCopyFeedback()
        {
            if (_copyActionButton == null) return;

            _copyActionButton.Text = "✓ Copied";
            _copyActionButton.ForeColor = UiStyle.HoverText;

            _copyFeedbackTimer?.Stop();
            _copyFeedbackTimer?.Dispose();

            _copyFeedbackTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _copyFeedbackTimer.Tick += (s, e) =>
            {
                _copyActionButton.Text = "⧉ Copy";
                _copyActionButton.ForeColor = UiStyle.Accent;
                _copyFeedbackTimer?.Stop();
            };
            _copyFeedbackTimer.Start();
        }

        /// <summary>
        /// Copies the full (untruncated) text of the currently selected entry —
        /// from whichever list-based tab is active (Notes or Copies) — back onto
        /// the system clipboard, and briefly flashes the copy button as
        /// confirmation.
        /// </summary>
        private void CopySelectedEntryToClipboard()
        {
            string? fullText = _activeTab switch
            {
                TabKind.Copies => GetSelectedText(_copiesListBox, _copyRawTexts),
                TabKind.Notes => GetSelectedText(_notesListBox, _noteRawTexts),
                _ => null
            };

            if (string.IsNullOrEmpty(fullText)) return;

            try
            {
                Clipboard.SetText(fullText);
                FlashCopyFeedback();
            }
            catch
            {
                // Clipboard can throw if another process holds it briefly locked;
                // failing silently here is preferable to crashing the resume window.
            }
        }

        private static string? GetSelectedText(ListBox? listBox, List<string> rawTexts)
        {
            if (listBox == null) return null;

            int index = listBox.SelectedIndex;
            if (index < 0 || index >= rawTexts.Count) return null;

            return rawTexts[index];
        }

        private static readonly TabKind[] TabOrder =
        {
            TabKind.Activities,
            TabKind.Notes,
            TabKind.Copies
        };
    }
}
