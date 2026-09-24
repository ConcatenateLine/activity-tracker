using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using ActivityTracker.Win32;
using ActivityTracker.Database;
using ActivityTracker.Commands;
using Timer = System.Windows.Forms.Timer;

namespace ActivityTracker.UI
{
    /// <summary>
    /// A borderless, top-center notch-style TODO window similar to ResumeNotification.
    /// Displays tasks with command-line interface for task management.
    /// </summary>
    public class TodoWindow : Form
    {
    #nullable enable

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        private const int WS_EX_COMPOSITED = 0x02000000;
        private const int SlideDurationMs = 280;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int X,
            int Y,
            int cx,
            int cy,
            uint uFlags);

        private System.Diagnostics.Stopwatch? _animStopwatch;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        // --- Shape / sizing ---
        private const int ExpandedWidth = 680;
        private const int MaxExpandedRadius = 20;
        private const int NotchTopInset = 20;
        private const int NotchTopCurveDepth = 20;
        private const int TopRestMargin = 0;

        private const int NotchBarWidth = 450;
        private const int NotchBarHeight = 42;
        private const int CardGap = 8;
        private const int OuterPadding = 10;
        private const int CardPadding = 12;
        private const int CardRadius = 14;
        private const int ContainerBorderWidth = 1;

        private const int CommandInputHeight = 40;

        private Timer? _phaseTimer;
        private bool _isClosing = false;
        private int _restTop;
        private int _expandedHeight;
        private Rectangle _workArea;

        private readonly List<Control> _expandedControls = new();
        private readonly SQLiteDatabase _database;
        private string? _statusFilter;
        private string? _priorityFilter;
        private string? _projectFilter;
        private string? _contextFilter;
        private CommandInputBox? _commandInput;
        private AutocompleteDropdown? _autocompleteDropdown;
        private Panel? _commandPanel;

        // == Singleton pattern for TodoWindow ==
        private static TodoWindow? _currentInstance;

        private readonly ToolTip _toolTip = new() { InitialDelay = 400, AutoPopDelay = 8000 };

        public static void ShowSingle(SQLiteDatabase database)
        {
            if (_currentInstance is { IsDisposed: false })
            {
                SetWindowPos(
                    _currentInstance.Handle,
                    HWND_TOPMOST,
                    _currentInstance.Left,
                    _currentInstance.Top,
                    _currentInstance.Width,
                    _currentInstance.Height,
                    SWP_SHOWWINDOW);
                _currentInstance.Activate();
                return;
            }

            _currentInstance = new TodoWindow(database);
            _currentInstance.ShowSlide();
        }

        public TodoWindow(SQLiteDatabase database)
        {
            _database = database;
            UiStyle.ThemeChanged += OnThemeChanged;

            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.BackColor = UiStyle.NotchBackground;

            // Allow the window to be selectable for keyboard input
            this.DoubleBuffered = true;

            this.Width = ExpandedWidth;
            BuildContent();
            BuildCommandInput();
            InitializeAutocomplete();

            this.FormClosed += (s, e) =>
            {
                UiStyle.ThemeChanged -= OnThemeChanged;
                _phaseTimer?.Stop();
                _phaseTimer?.Dispose();
                _phaseTimer = null;
                this.Region?.Dispose();
                _autocompleteDropdown?.Dispose();
                _toolTip.Dispose();
                if (_currentInstance == this)
                    _currentInstance = null;
            };

            // Handle Escape key to close window
            this.KeyPreview = true; this.Deactivate += (s, e) => _autocompleteDropdown?.Hide();
            this.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape) return;

                if (_autocompleteDropdown?.Visible == true)
                {
                    _autocompleteDropdown.Hide();   // first Esc closes the popup only
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    return;
                }
                Dismiss();
            };
        }

        private void OnThemeChanged()
        {
            if (InvokeRequired) { BeginInvoke(OnThemeChanged); return; }
            UiStyle.RetintTree(this);
        }

        protected override bool ShowWithoutActivation => false;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // Remove WS_EX_NOACTIVATE to allow focus for command input
                cp.ExStyle |= WS_EX_COMPOSITED;
                return cp;
            }
        }

        private void AnimateSlide(int fromTop, int toTop, int durationMs, Action? onComplete)
        {
            _phaseTimer?.Stop();
            _phaseTimer?.Dispose();

            _animStopwatch = System.Diagnostics.Stopwatch.StartNew();

            _phaseTimer = new Timer { Interval = 15 };
            _phaseTimer.Tick += (s, e) =>
            {
                if (IsDisposed) { _phaseTimer?.Stop(); return; }

                double t = Math.Min(1.0, _animStopwatch!.Elapsed.TotalMilliseconds / durationMs);
                double eased = 1 - Math.Pow(1 - t, 3);

                int newTop = fromTop + (int)((toTop - fromTop) * eased);

                SetWindowPos(
                    Handle, HWND_TOPMOST,
                    Left, newTop, Width, Height,
                    SWP_NOSIZE);

                if (t >= 1.0)
                {
                    _phaseTimer?.Stop();
                    _phaseTimer?.Dispose();
                    _phaseTimer = null;

                    SetWindowPos(
                        Handle, HWND_TOPMOST,
                        Left, toTop, Width, Height,
                        SWP_NOSIZE);

                    onComplete?.Invoke();
                }
            };
            _phaseTimer.Start();
        }

        protected override void WndProc(ref Message m)
        {
            // Allow normal activation for keyboard input
            base.WndProc(ref m);
        }

        private void BuildContent()
        {
            int y = 0;
            int contentX = NotchTopInset + OuterPadding;
            int contentWidth = ExpandedWidth - (NotchTopInset * 2) - (OuterPadding * 2);

            int barWidth = Math.Min(NotchBarWidth, ExpandedWidth - NotchTopInset * 2);
            int barX = (ExpandedWidth - barWidth) / 2;

            var notchBar = new Panel
            {
                Location = new Point(barX, y),
                Size = new Size(barWidth, NotchBarHeight),
                BackColor = UiStyle.NotchBar,
                Visible = true
            };
            UiStyle.ApplyTopAnchoredRegion(notchBar, NotchBarHeight / 2);
            this.Controls.Add(notchBar);
            _expandedControls.Add(notchBar);

            var icon = new PictureBox
            {
                Image = IconGenerator.CreateActivityIcon(),
                Size = new Size(18, 18),
                SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(12, 12),
                BackColor = UiStyle.NotchBar
            };
            notchBar.Controls.Add(icon);

            var title = new Label
            {
                Text = "Tasks",
                Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(38, 0),
                Size = new Size(150, NotchBarHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.NotchBar
            };
            notchBar.Controls.Add(title);

            var closeGlyph = UiStyle.CreateCloseGlyph(() => Dismiss());
            closeGlyph.Size = new Size(28, 28);
            closeGlyph.Location = new Point(barWidth - 34, 7);
            notchBar.Controls.Add(closeGlyph);

            y = NotchBarHeight + CardGap;

            // Task list area
            var todos = _database.GetTodos(_statusFilter, _priorityFilter, _projectFilter, _contextFilter);
            int taskListHeight = Math.Min(400, 38 + Math.Max(1, todos.Count) * 28 + CardPadding);

            var taskListCard = CreateCard(new Rectangle(contentX, y, contentWidth, taskListHeight));
            var header = AddCardHeader(taskListCard, BuildScopeText());
            AddProgressIndicator(taskListCard, header);

            int taskY = 34;
            if (todos.Count == 0)
            {
                var emptyLabel = new Label
                {
                    Text = "No tasks found. Use /ADD to create a task.",
                    Font = new Font("Segoe UI", 9),
                    ForeColor = UiStyle.TextSecondary,
                    Location = new Point(CardPadding, 0),
                    Size = new Size(taskListCard.Width - CardPadding * 2, taskListCard.Height - 34),
                    TextAlign = ContentAlignment.MiddleLeft,
                    BackColor = UiStyle.CardBackground
                };
                taskListCard.Controls.Add(emptyLabel);
            }
            else
            {
                foreach (var todo in todos.Take(12))
                {
                    var taskPanel = CreateTaskItem(todo, new Point(CardPadding, taskY), taskListCard.Width - CardPadding * 2);
                    taskListCard.Controls.Add(taskPanel);
                    taskY += 28;
                }
            }

            this.Controls.Add(taskListCard);
            _expandedControls.Add(taskListCard);
            y += taskListCard.Height + CardGap;

            _expandedHeight = y + OuterPadding + CommandInputHeight;
        }

        private Panel CreateTaskItem(TodoEntry todo, Point location, int width)
        {
            const int StatusW = 40, DueW = 72, MetaW = 150, Gap = 6, TitleX = 72;
            int statusX = width - StatusW;
            int dueX    = statusX - Gap - DueW;
            int metaX   = dueX - Gap - MetaW;
            int titleW  = Math.Max(60, metaX - Gap - TitleX);

            var panel = new Panel
            {
                Location = location,
                Size = new Size(width, 26),
                BackColor = UiStyle.CardBackground,
                Cursor = Cursors.Hand
            };

            var shortKeyLabel = new Label
            {
                Text = todo.ShortKey,
                Font = new Font("Segoe UI Semibold", 8f, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(0, 0),
                Size = new Size(45, 26),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.CardBackground
            };

            var priorityColor = todo.Priority.ToLower() switch
            {
                "critical" => UiStyle.PriorityCritical,
                "high"     => UiStyle.PriorityHigh,
                "medium"   => UiStyle.PriorityMedium,
                _          => UiStyle.PriorityLow
            };
            var priorityLabel = new Label
            {
                Text = todo.Priority.Substring(0, 1).ToUpper(),
                Font = new Font("Segoe UI Semibold", 7f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = priorityColor,
                Location = new Point(50, 6),
                Size = new Size(16, 14),
                TextAlign = ContentAlignment.MiddleCenter
            };
            UiStyle.ApplyRoundedRegion(priorityLabel, 3);

            var titleLabel = new Label
            {
                Text = todo.Title,                       // AutoEllipsis handles long titles
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(TitleX, 0),
                Size = new Size(titleW, 26),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                BackColor = UiStyle.CardBackground
            };

            // Project / context
            string? project = todo.Project;
            string? context = todo.Context;
            var meta = new List<string>();
            if (!string.IsNullOrWhiteSpace(project)) meta.Add("+" + project);
            if (!string.IsNullOrWhiteSpace(context)) meta.Add("@" + context);

            var metaLabel = new Label
            {
                Text = string.Join("  ", meta),
                Font = new Font("Segoe UI", 8f),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(metaX, 0),
                Size = new Size(MetaW, 26),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                BackColor = UiStyle.CardBackground
            };

            // Due date
            DateTime? due = todo.DueDate;
            Color dueColor = UiStyle.TextSecondary;
            string dueText = due.HasValue ? FormatDue(due.Value, todo.Status, out dueColor) : "";

            var dueLabel = new Label
            {
                Text = dueText,
                Font = new Font("Segoe UI", 7.5f),
                ForeColor = dueColor,
                Location = new Point(dueX, 0),
                Size = new Size(DueW, 26),
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = UiStyle.CardBackground
            };

            var statusColor = todo.Status.ToLower() switch
            {
                "inprogress" => UiStyle.StatusInProgress,
                "review"     => UiStyle.StatusReview,
                "completed"  => UiStyle.StatusCompleted,
                "archived"   => UiStyle.StatusArchived,
                _            => UiStyle.StatusTodo
            };
            var statusLabel = new Label
            {
                Text = GetStatusShort(todo.Status),
                Font = new Font("Segoe UI", 7f),
                ForeColor = Color.White,
                BackColor = statusColor,
                Location = new Point(statusX, 6),
                Size = new Size(StatusW, 14),
                TextAlign = ContentAlignment.MiddleCenter
            };
            UiStyle.ApplyRoundedRegion(statusLabel, 3);

            panel.Controls.AddRange(new Control[]
                { shortKeyLabel, priorityLabel, titleLabel, metaLabel, dueLabel, statusLabel });

            // Tooltip with full details (set on children too, the panel is fully covered by them)
            var tip = new List<string>
            {
                $"{todo.ShortKey} · {todo.Title}",
                $"Status: {todo.Status}   Priority: {todo.Priority}"
            };
            if (!string.IsNullOrWhiteSpace(project)) tip.Add($"Project: {project}");
            if (!string.IsNullOrWhiteSpace(context)) tip.Add($"Context: {context}");
            if (due.HasValue)                        tip.Add($"Due: {due.Value:ddd, MMM d yyyy}");
            tip.Add($"Created: {todo.CreatedDate:MMM d yyyy, HH:mm}");
            if (todo.CompletedDate.HasValue)         tip.Add($"Completed: {todo.CompletedDate.Value:MMM d yyyy, HH:mm}");
            if (!string.IsNullOrWhiteSpace(todo.Description))
                tip.Add("\n" + Truncate(todo.Description, 200));

            // Hover
            var hoverLabels = new[] { shortKeyLabel, titleLabel, metaLabel, dueLabel };
            panel.MouseEnter += (s, e) =>
            {
                panel.BackColor = UiStyle.HoverBackground;
                foreach (var l in hoverLabels) l.BackColor = UiStyle.HoverBackground;
            };
            panel.MouseLeave += (s, e) =>
            {
                panel.BackColor = UiStyle.CardBackground;
                foreach (var l in hoverLabels) l.BackColor = UiStyle.CardBackground;
            };

            return panel;
        }

        private static string FormatDue(DateTime due, string status, out Color color)
        {
            color = UiStyle.TextSecondary;
            var days = (due.Date - DateTime.Today).Days;
            bool finished = status.Equals("Completed", StringComparison.OrdinalIgnoreCase) ||
                            status.Equals("Archived", StringComparison.OrdinalIgnoreCase);

            if (!finished)
            {
                if (days < 0)       color = UiStyle.PriorityCritical;
                else if (days <= 2) color = UiStyle.PriorityMedium;
            }

            if (!finished && days < 0) return $"Overdue {-days}d";
            if (days == 0) return "Today";
            if (days == 1) return "Tomorrow";
            return due.Year == DateTime.Today.Year ? due.ToString("MMM d") : due.ToString("MMM d yyyy");
        }

        private void BuildCommandInput()
        {
            int y = _expandedHeight - CommandInputHeight - OuterPadding;
            int contentX = NotchTopInset + OuterPadding;
            int contentWidth = ExpandedWidth - (NotchTopInset * 2) - (OuterPadding * 2);

            var commandPanel = new Panel
            {
                Location = new Point(contentX, y),
                Size = new Size(contentWidth, CommandInputHeight),
                BackColor = UiStyle.CardBackground
            };
            _commandPanel = commandPanel;
            UiStyle.ApplyRoundedRegion(commandPanel, CardRadius);
            commandPanel.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.ContainerBorder, ContainerBorderWidth);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, commandPanel.Width - 1, commandPanel.Height - 1), CardRadius);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, path);
            };

            var commandPrompt = new Label
            {
                Text = ">",
                Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(12, 0),
                Size = new Size(20, CommandInputHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.CardBackground
            };
            commandPanel.Controls.Add(commandPrompt);

            _commandInput = new CommandInputBox
            {
                Location = new Point(32, 8),
                Size = new Size(commandPanel.Width - 44, 24),
                Font = new Font("Segoe UI", 9f),
                ForeColor = UiStyle.TextPrimary,
                BackColor = UiStyle.BackgroundAlt
            };
            commandPanel.Controls.Add(_commandInput);

            var helpLabel = new Label
            {
                Text = "Type /HELP for commands",
                Font = new Font("Segoe UI", 7.5f),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(commandPanel.Width - 120, 0),
                Size = new Size(108, CommandInputHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.CardBackground
            };
            commandPanel.Controls.Add(helpLabel);

            _commandInput.KeyDown += (s, e) =>
            {
                // ── Dropdown navigation (focus stays on TextBox) ────────────────────
                if (e.KeyCode == Keys.Down && _autocompleteDropdown?.Visible == true)
                {
                    _autocompleteDropdown.SelectNext();
                    e.SuppressKeyPress = true;  // prevent caret movement in TextBox
                    e.Handled = true;
                    return;
                }

                if (e.KeyCode == Keys.Up && _autocompleteDropdown?.Visible == true)
                {
                    _autocompleteDropdown.SelectPrev();
                    e.SuppressKeyPress = true;
                    e.Handled = true;
                    return;
                }

                // Tab always accepts a highlighted suggestion if one exists
                if (e.KeyCode == Keys.Tab && _autocompleteDropdown?.HasSelection == true)
                {
                    _autocompleteDropdown.AcceptSelected();
                    e.SuppressKeyPress = true;
                    e.Handled = true;
                    return;
                }

                // Enter: accept suggestion if highlighted, otherwise execute the command
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    e.Handled = true;

                    if (_autocompleteDropdown?.AcceptSelected() == true) return;

                    var text = _commandInput!.Text.Trim();
                    if (text.Length == 0) return;

                    _autocompleteDropdown?.Hide();
                    if (ExecuteCommand(text))      // keep the text if the command failed
                        _commandInput.Clear();
                    FocusInput();
                    return;
                }

                if (e.KeyCode == Keys.Escape)
                {
                    _autocompleteDropdown?.Hide();
                }
            };

            _commandInput.TextChanged += (s, e) => OnCommandInputChanged();

            this.Controls.Add(commandPanel);
        }

        private void InitializeAutocomplete()
        {
            _autocompleteDropdown = new AutocompleteDropdown();
            _autocompleteDropdown.SuggestionSelected += OnSuggestionSelected;
            // Must be called after _commandInput is created
            if (_commandInput != null)
                _autocompleteDropdown.SetOwner(_commandInput);
        }

        private void OnCommandInputChanged()
        {
            if (_commandInput == null || _autocompleteDropdown == null) return;

            try
            {
                var text = _commandInput.Text;
                var cursor = Math.Min(_commandInput.SelectionStart, text.Length);
                var suggestions = CommandAutocomplete.GetSuggestions(text, cursor);

                // Current word = text after the last space, before the cursor
                var before = text.Substring(0, cursor);
                var currentWord = before.Substring(before.LastIndexOf(' ') + 1);

                // Only suggestion is exactly what's already typed -> nothing left to complete
                if (suggestions.Count == 1 && currentWord.Length > 0 &&
                    suggestions[0].Text.Equals(currentWord, StringComparison.OrdinalIgnoreCase))
                {
                    suggestions.Clear();
                }

                if (suggestions.Count > 0)
                    _autocompleteDropdown.ShowSuggestions(suggestions, GetDropdownPosition());
                else
                    _autocompleteDropdown.Hide();
            }
            catch
            {
                // An autocomplete failure must never leave the popup stuck on screen
                _autocompleteDropdown.Hide();
            }
        }

        private Point GetDropdownPosition()
        {
            if (_commandInput == null) return Point.Empty;

            var commandPanelLocation = _commandInput.Parent.PointToScreen(_commandInput.Location);
            return new Point(commandPanelLocation.X, commandPanelLocation.Y + _commandInput.Height);
        }

        private void OnSuggestionSelected(AutocompleteSuggestion suggestion)
        {
            if (_commandInput == null) return;

            // Parameter suggestions are hints ("shortkey", "value"...), not text to insert
            if (suggestion.Type == SuggestionType.Parameter) return;

            var currentText = _commandInput.Text;
            var cursorPosition = _commandInput.SelectionStart;

            // Find the word being completed
            var textBeforeCursor = currentText.Substring(0, cursorPosition);
            var lastSpaceIndex = textBeforeCursor.LastIndexOf(' ');
            var wordStartIndex = lastSpaceIndex >= 0 ? lastSpaceIndex + 1 : 0;

            // Replace the partial word with the suggestion and add trailing space
            var newText = currentText.Substring(0, wordStartIndex)
                        + suggestion.Text
                        + " "
                        + currentText.Substring(cursorPosition);
            var newCursorPosition = wordStartIndex + suggestion.Text.Length + 1;

            _commandInput.Text = newText;
            _commandInput.SelectionStart = Math.Min(newCursorPosition, newText.Length);
            _commandInput.SelectionLength = 0;

            // Restore focus to the TextBox asynchronously so it runs after popup closes
            BeginInvoke(new Action(() => _commandInput?.Focus()));
        }

        private bool ExecuteCommand(string commandText)
        {
            try
            {
                var parsed = EnhancedCommandParser.Parse(commandText);
                if (parsed.HasErrors) { ShowError(string.Join("\n", parsed.Errors)); return false; }

                var command = CommandRegistry.CreateCommand(parsed.CommandName);
                if (command == null) { ShowError($"Unknown command: {parsed.CommandName}"); return false; }

                command.SetDatabase(_database);

                if (!command.Validate(parsed)) { ShowError(string.Join("\n", parsed.Errors)); return false; }

                command.Execute(parsed);

                // Errors added inside Execute (e.g. UpdateCommand) were never shown before
                if (parsed.HasErrors) { ShowError(string.Join("\n", parsed.Errors)); return false; }

                if (parsed.HasParameter("action"))
                    HandleCommandAction(parsed.GetParameter<string>("action"), parsed);

                return true;
            }
            catch (Exception ex)
            {
                ShowError($"Command failed: {ex.Message}");
                return false;
            }
        }

        private void HandleCommandAction(string action, Commands.CommandContext context)
        {
            switch (action)
            {
                case "clear_filters":
                    ClearFilters();
                    break;
                case "show_help":
                    ShowHelp();
                    break;
                case "apply_filter":
                    if (context.HasParameter("filter_type") && context.HasParameter("filter_value"))
                    {
                        var filterType = context.GetParameter<string>("filter_type");
                        var filterValue = context.GetParameter<string>("filter_value");

                        switch (filterType.ToLower())
                        {
                            case "status":
                                _statusFilter = filterValue;
                                break;
                            case "priority":
                                _priorityFilter = filterValue;
                                break;
                            case "project":
                                _projectFilter = filterValue;
                                break;
                            case "context":
                                _contextFilter = filterValue;
                                break;
                        }
                    }
                    RefreshContent();
                    break;
                case "task_added":
                case "task_removed":
                case "task_updated":
                    RefreshContent();
                    break;
            }
        }

        private void ClearFilters()
        {
            _statusFilter = null;
            _priorityFilter = null;
            _projectFilter = null;
            _contextFilter = null;
            RefreshContent();
        }

        private void RefreshContent()
        {
        // Dispose only the task area; never touch the command panel
            foreach (var control in _expandedControls.ToList())
            {
                if (control == _commandPanel) continue;
                this.Controls.Remove(control);
                control.Dispose();
            }
            _expandedControls.RemoveAll(c => c != _commandPanel);

            BuildContent();   // recalculates _expandedHeight

            if (_commandPanel != null)
                _commandPanel.Top = _expandedHeight - CommandInputHeight - OuterPadding;

            this.Height = _expandedHeight;
            UiStyle.ApplyNotchContainerRegion(this, NotchTopInset, NotchTopCurveDepth, MaxExpandedRadius);
            Invalidate();

            FocusInput();
        }

        private void FocusInput()
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed) return;
                Activate();
                _commandInput?.Focus();
            }));
        }

        private void ShowError(string error)
        {
            // Simple error display - could be enhanced
            MessageBox.Show(this, error, "Command Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void ShowHelp()
        {
            var helpForm = new Form
            {
                Text = "TODO Commands Help",
                Width = 500,
                Height = 400,
                StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.Sizable,
                BackColor = UiStyle.Background
            };

            var helpText = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Fill,
                Text = EnhancedCommandParser.GetHelpText(),
                Font = new Font("Consolas", 9f),
                BackColor = UiStyle.BackgroundAlt,
                ForeColor = UiStyle.TextPrimary,
                BorderStyle = BorderStyle.None
            };

            helpForm.Controls.Add(helpText);
            helpForm.ShowDialog(this);
        }

        private Panel CreateCard(Rectangle bounds)
        {
            var card = new Panel
            {
                Location = bounds.Location,
                Size = bounds.Size,
                BackColor = UiStyle.CardBackground,
                Visible = true
            };

            UiStyle.ApplyRoundedRegion(card, CardRadius);
            card.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.ContainerBorder, ContainerBorderWidth);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, card.Width - 1, card.Height - 1), CardRadius);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, path);
            };

            return card;
        }

        private Label AddCardHeader(Panel card, string text)
        {
            var header = new Label
            {
                Text = text,
                Font = new Font("Segoe UI Semibold", 8f, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(CardPadding, 8),
                Size = new Size(card.Width - CardPadding * 2, 20),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.CardBackground
            };
            card.Controls.Add(header);

            return header;
        }

        private string BuildScopeText()
        {
            var parts = new List<string>();
            if (_statusFilter != null)   parts.Add($"status {_statusFilter}");
            if (_priorityFilter != null) parts.Add($"priority {_priorityFilter}");
            if (_projectFilter != null)  parts.Add($"project {_projectFilter}");
            if (_contextFilter != null)  parts.Add($"context {_contextFilter}");

            return parts.Count == 0 ? "Tasks · all" : "Tasks · " + string.Join(" · ", parts);
        }

        private (int done, int total) GetProgress()
        {
            // Status filter is ignored on purpose (it would make the bar trivially 0% or 100%)
            var scope = _database.GetTodos(null, _priorityFilter, _projectFilter, _contextFilter)
                .Where(t => !t.Status.Equals("Archived", StringComparison.OrdinalIgnoreCase))
                .ToList();

            int done = scope.Count(t => t.Status.Equals("Completed", StringComparison.OrdinalIgnoreCase));
            return (done, scope.Count);
        }

        private void AddProgressIndicator(Panel card, Label header)
        {
            var (done, total) = GetProgress();
            double fraction = total == 0 ? 0 : (double)done / total;

            var pctLabel = new Label
            {
                Text = total == 0 ? "No tasks" : $"{done}/{total} · {(int)Math.Round(fraction * 100)}%",
                Font = new Font("Segoe UI Semibold", 8f, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                BackColor = UiStyle.CardBackground,
                Size = new Size(90, 20),
                Location = new Point(card.Width - CardPadding - 90, 8),
                TextAlign = ContentAlignment.MiddleRight
            };

            var bar = new Panel
            {
                Size = new Size(140, 8),
                Location = new Point(pctLabel.Left - 8 - 140, 14),
                BackColor = UiStyle.CardBackground
            };
            bar.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var track = new Rectangle(0, 0, bar.Width - 1, bar.Height - 1);

                using (var trackBrush = new SolidBrush(UiStyle.BackgroundAlt))
                using (var trackPath = UiStyle.RoundedRectPath(track, track.Height / 2))
                    g.FillPath(trackBrush, trackPath);

                if (fraction <= 0) return;

                int fillW = Math.Max(track.Height, (int)(track.Width * fraction));
                using var fillBrush = new SolidBrush(UiStyle.StatusCompleted);
                using var fillPath = UiStyle.RoundedRectPath(new Rectangle(0, 0, fillW, track.Height), track.Height / 2);
                g.FillPath(fillBrush, fillPath);
            };

            card.Controls.Add(pctLabel);
            card.Controls.Add(bar);

            // Long filter descriptions get an ellipsis instead of running under the bar
            header.AutoEllipsis = true;
            header.Width = bar.Left - 8 - header.Left;
        }

        private static string Truncate(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxChars) return text;
            return text.Substring(0, maxChars - 1) + "…";
        }

        private static string GetStatusShort(string status)
        {
            return status.ToLower() switch
            {
                "todo" => "TODO",
                "inprogress" => "INP",
                "review" => "REV",
                "completed" => "DONE",
                "archived" => "ARC",
                _ => status.Substring(0, 3).ToUpper()
            };
        }

        private void ApplyFrame()
        {
            this.Width = ExpandedWidth;
            this.Height = _expandedHeight;
            this.Left = _workArea.Left + (_workArea.Width - this.Width) / 2;
            this.Top = _restTop;
            UiStyle.ApplyNotchContainerRegion(this, NotchTopInset, NotchTopCurveDepth, MaxExpandedRadius);
        }

        public void ShowSlide()
        {
            _workArea = Screen.PrimaryScreen.WorkingArea;
            _restTop = _workArea.Top + TopRestMargin;

            ApplyFrame();
            foreach (var control in _expandedControls)
                control.Visible = true;

            this.Top = _workArea.Top - this.Height;

            base.Show();
            // Activate the window to allow keyboard input
            this.Activate();

            StartSlideDown();

            // Focus the command input after animation completes
            var focusTimer = new Timer { Interval = SlideDurationMs + 50 };
            focusTimer.Tick += (s, e) =>
            {
                focusTimer.Stop();
                focusTimer.Dispose();
                if (_commandInput != null && !IsDisposed)
                {
                    _commandInput.Focus();
                }
            };
            focusTimer.Start();
        }

        private void StartSlideDown()
        {
            int startTop = _workArea.Top - this.Height;
            AnimateSlide(startTop, _restTop, SlideDurationMs, null);
        }

        private void SlideOut()
        {
            var workArea = Screen.PrimaryScreen.WorkingArea;
            int offscreenTop = workArea.Top - this.Height;
            AnimateSlide(this.Top, offscreenTop, SlideDurationMs, () => this.Close());
        }

        public void Dismiss()
        {
            _autocompleteDropdown?.Hide();

            if (_isClosing) return;
            _isClosing = true;

            _phaseTimer?.Stop();
            _phaseTimer?.Dispose();
            _phaseTimer = null;

            if (!IsHandleCreated)
            {
                Close();
                return;
            }

            SlideOut();
        }
    }
}