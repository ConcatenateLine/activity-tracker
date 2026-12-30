#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using ActivityTracker.Database;
using System.Runtime.InteropServices;
using ActivityTracker.Win32;
using ActivityTracker.Commands;
using System.Diagnostics;
using System.Text.RegularExpressions;

using Timer = System.Windows.Forms.Timer;

namespace ActivityTracker.UI
{
    /// <summary>
    /// A borderless, top-center notch-style TODO window similar to ResumeNotification.
    /// Displays tasks with command-line interface for task management.
    /// </summary>
    public partial class TodoWindow : Form
    {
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
        private const int CardPadding = 12;          // command / reply horizontal inset (spec: 12px)
        private const int CardContentPadding = 14;   // task/detail card inner padding (spec: 14px)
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

        // Last command reply, rendered as an assistant card above the input
        // (spec: ✓/✕/→ icon + outcome-colored border; replaces MessageBox/toasts).
        private string? _lastReplyText;
        private string _lastReplyOutcome = "info";   // ok | info | error
        private const int ReplyCardHeight = 40;
        private const int ReplyAutoHideMs = 2000;
        private Timer? _replyTimer;

        // Error replies render INSIDE the command card (spec): the panel
        // grows a reply row under a divider instead of a separate card.
        private const int ErrorPaddingX = 12;
        private const int ErrorPaddingY = 8;
        private const int ErrorLineHeight = 16;   // 9.5px * 1.7 line-height
        private int _commandExtra;    // extra height of the error reply row
        private int _commandHeight;   // CommandInputHeight + _commandExtra

        private string? _searchText;
        private string _sortMode = "smart";   // smart | due | priority | created | key
        private const int MaxVisibleTasks = 12;

        // == Singleton pattern for TodoWindow ==
        private static TodoWindow? _currentInstance;

        private readonly ToolTip _toolTip = new() { InitialDelay = 400, AutoPopDelay = 8000 };

        private enum ViewMode { List, Task, Project, Gantt }
 
        private ViewMode _view = ViewMode.List;
        private string? _viewTaskKey;
        private string? _viewProject;

        // Shared fonts (never disposed on purpose: they live as long as the app)
        private static readonly Font FontTitle     = AppFonts.Title;
        private static readonly Font FontTileValue = AppFonts.Title;
        private static readonly Font FontBold      = AppFonts.SectionLabel;
        private static readonly Font FontBody      = AppFonts.Body;
        private static readonly Font FontSmall     = AppFonts.Caption;


        // ── Navigation ────────────────────────────────────────────────────────────
 
        private void ShowTask(string shortKey)
        {
            _view = ViewMode.Task;
            _viewTaskKey = shortKey;
            RefreshContent();
        }
 
        private void ShowProject(string project)
        {
            _view = ViewMode.Project;
            _viewProject = project;
            RefreshContent();
        }

        private void ShowGantt(string project)
        {
            _view = ViewMode.Gantt;
            _viewProject = project;
            RefreshContent();
        }
 
        private void GoBackToList()
        {
            _view = ViewMode.List;
            RefreshContent();
        }

        /// <summary>Falls back to the list when the task/project being shown no longer exists.</summary>
        private void EnsureValidView()
        {
            if (_view == ViewMode.Task &&
                (string.IsNullOrEmpty(_viewTaskKey) || _database.GetTodoByShortKey(_viewTaskKey) == null))
                _view = ViewMode.List;
 
            if ((_view == ViewMode.Project || _view == ViewMode.Gantt) &&
                (string.IsNullOrEmpty(_viewProject) || _database.GetTodos(null, null, _viewProject, null).Count == 0))
                _view = ViewMode.List;
        }
 
        private string GetViewTitle() => _view switch
        {
            ViewMode.Task => $"Task {_viewTaskKey}",
            ViewMode.Project => $"Project {_viewProject}",
            ViewMode.Gantt => $"Gantt {_viewProject}",
            _ => "Tasks"
        };

        // ── Task details ──────────────────────────────────────────────────────────
 
        private Panel? BuildTaskDetailCard(int x, int y, int width)
        {
            int pad = CardContentPadding;
            if (string.IsNullOrEmpty(_viewTaskKey)) return null;
            var todo = _database.GetTodoByShortKey(_viewTaskKey);
            if (todo == null) return null;
 
            var now = DateTime.Now;
            var timing = TodoMetrics.ForTask(todo, now);
            bool completed = TodoMetrics.IsCompleted(todo);
            bool archived = TodoMetrics.IsArchived(todo);
            bool hasDescription = !string.IsNullOrWhiteSpace(todo.Description);
            int inner = width - pad * 2;


            // Notes: newest first, capped, with a "+N earlier" line for the rest
            var notes = _database.GetTodoNotes(todo.ShortKey);
            notes.Reverse();
            const int MaxVisibleNotes = 4;
            var visibleNotes = notes.Take(MaxVisibleNotes).ToList();
            int extraNotes = notes.Count - visibleNotes.Count;

            // Wrapped-line measurements shared by layout and labels so
            // long titles/descriptions/notes grow the card instead of clipping.
            int titleH = WrappedHeight(todo.Title, inner, FontTitle, 4);
            int descH = hasDescription ? WrappedHeight(todo.Description!.Trim(), inner, FontBody, 8) : 0;
            var noteHeights = visibleNotes
                .Select(n => WrappedHeight(n.Text, inner - 90, FontBody, 4)).ToList();

            // Vertical cursor: every section flows from the measured height
            // of the one above it (single-line title reproduces the old layout).
            bool hasTimeline = todo.DueDate.HasValue;
            int cy = 34;
            int badgeY = cy + titleH + 8;
            int tlY = badgeY + 18 + 12;          // badges + gap
            int barY = tlY + 20;
            int labelY = tlY + 32;
            int tilesY = tlY + 56;
            int afterTimeline = hasTimeline ? (tilesY + 48 + 8) : tlY;

            int descHeaderY = afterTimeline;
            int descY = hasDescription ? descHeaderY + 16 : afterTimeline;
            int afterDesc = hasDescription ? descY + descH + 12 : afterTimeline;

            int notesHeaderY = afterDesc;
            int ny = notesHeaderY + 16;
            if (notes.Count == 0)
            {
                ny += 20;
            }
            else
            {
                for (int i = 0; i < visibleNotes.Count; i++)
                    ny += noteHeights[i] + 6;
                if (extraNotes > 0) ny += 18;
            }
            int hintY = ny + 6;
            int cardHeight = hintY + 16 + pad;

            var card = CreateCard(new Rectangle(x, y, width, cardHeight));
            AddBackLink(card);

            // Title (wraps up to 4 lines)
            card.Controls.Add(MakeLabel(todo.Title, FontTitle, UiStyle.TextPrimary,
                new Rectangle(pad, cy, inner, titleH)));
 
            // Key · priority · status · project · context
            int bx = pad;
            int keyW = TextRenderer.MeasureText(todo.ShortKey, FontBold).Width;
            card.Controls.Add(MakeLabel(todo.ShortKey, FontBold, UiStyle.TextSecondary,
                new Rectangle(bx, badgeY, keyW, 18), ContentAlignment.MiddleLeft, null, false));
            bx += keyW + 8;
 
            bx = AddBadge(card, todo.Priority.ToUpper(), DetailPriorityColor(todo.Priority), bx, badgeY) + 6;
            bx = AddBadge(card, GetStatusLabel(todo.Status), DetailStatusColor(todo.Status), bx, badgeY) + 12;
 
            var project = todo.Project;
            if (!string.IsNullOrWhiteSpace(project))
            {
                bx = AddChip(card, "+" + project,
                    SyntaxPalette.Get(SyntaxKind.Project, UiStyle.CardBackground, UiStyle.TextPrimary),
                    bx, badgeY, () => ShowProject(project!)) + 10;
            }
 
            var context = todo.Context;
            if (!string.IsNullOrWhiteSpace(context))
            {
                AddChip(card, "@" + context,
                    SyntaxPalette.Get(SyntaxKind.Context, UiStyle.CardBackground, UiStyle.TextPrimary),
                    bx, badgeY, null);
            }
 
            // Timeline (shown only when the task has a due date).
            if (hasTimeline)
            {
                card.Controls.Add(MakeLabel("TIMELINE", FontSmall, UiStyle.TextSecondary,
                    new Rectangle(pad, tlY, inner, 16)));

                int third = inner / 3;
                card.Controls.Add(MakeLabel("Created " + TodoMetrics.FormatDate(todo.CreatedDate), FontSmall,
                    UiStyle.TextSecondary, new Rectangle(pad, labelY, third, 16)));

                if (timing.ElapsedFraction.HasValue)
                {
                    Color barColor = UiStyle.StatusInProgress;
                    if (completed)
                        barColor = (timing.DaysEarlyLate ?? 0) >= 0 ? UiStyle.StatusCompleted : UiStyle.PriorityCritical;
                    else if ((timing.DaysToDue ?? 0) < 0)
                        barColor = UiStyle.PriorityCritical;

                    card.Controls.Add(MakeBar(new Rectangle(pad, barY, inner, 8),
                        Math.Min(1.0, timing.ElapsedFraction.Value), barColor));

                    // Start marker: shows when work actually started (derived from InProgress).
                    if (todo.StartDate.HasValue)
                    {
                        var plannedSpan = TodoMetrics.DueEnd(todo.DueDate!.Value) - todo.CreatedDate;
                        if (plannedSpan.TotalSeconds > 0)
                        {
                            double startFrac = Math.Clamp(
                                (todo.StartDate.Value - todo.CreatedDate).TotalSeconds / plannedSpan.TotalSeconds,
                                0, 1);
                            int markerX = pad + (int)Math.Round((inner - 1) * startFrac);
                            var marker = new Panel
                            {
                                Location = new Point(markerX - 1, barY - 2),
                                Size = new Size(2, 12),
                                BackColor = UiStyle.StatusInProgress
                            };
                            card.Controls.Add(marker);
                            marker.BringToFront();
                        }
                    }
                }

                card.Controls.Add(MakeLabel("Due " + TodoMetrics.FormatDate(todo.DueDate!.Value), FontSmall,
                    UiStyle.TextSecondary, new Rectangle(pad + third * 2, labelY, third, 16),
                    ContentAlignment.MiddleRight));

                if (completed && todo.CompletedDate.HasValue)
                {
                    card.Controls.Add(MakeLabel("Completed " + TodoMetrics.FormatDate(todo.CompletedDate.Value), FontSmall,
                        UiStyle.StatusCompleted, new Rectangle(pad + third, labelY, third, 16),
                        ContentAlignment.MiddleCenter));
                }
                else if (todo.StartDate.HasValue)
                {
                    card.Controls.Add(MakeLabel("Started " + TodoMetrics.FormatDate(todo.StartDate.Value), FontSmall,
                        UiStyle.StatusInProgress, new Rectangle(pad + third, labelY, third, 16),
                        ContentAlignment.MiddleCenter));
                }

                // Tiles: age/duration · planned · remaining/result
                string t1v, t1c, t2v, t2c, t3v, t3c;
                Color t3color = UiStyle.TextPrimary;

                if (completed)
                {
                    t1v = timing.Duration.HasValue ? TodoMetrics.Human(timing.Duration.Value) : "—";
                    t1c = "took";
                }
                else
                {
                    t1v = timing.Age.HasValue ? TodoMetrics.Human(timing.Age.Value) : "—";
                    t1c = archived ? "age" : "open for";
                }

                t2v = timing.Planned.HasValue ? TodoMetrics.Human(timing.Planned.Value) : "—";
                t2c = "planned";

                if (completed)
                {
                    if (timing.DaysEarlyLate is int diff)
                    {
                        if (diff > 0)      { t3v = $"{diff} d"; t3c = "early"; t3color = UiStyle.StatusCompleted; }
                        else if (diff == 0) { t3v = "On time";   t3c = "finished on the due day"; t3color = UiStyle.StatusCompleted; }
                        else               { t3v = $"{-diff} d"; t3c = "late"; t3color = UiStyle.PriorityCritical; }
                    }
                    else { t3v = "—"; t3c = "no due date"; }
                }
                else if (archived)
                {
                    t3v = "—"; t3c = "archived";
                }
                else if (timing.DaysToDue is int left)
                {
                    if (left > 0)       { t3v = $"{left} d"; t3c = "left"; }
                    else if (left == 0) { t3v = "Today";     t3c = "due"; t3color = UiStyle.PriorityMedium; }
                    else                { t3v = $"{-left} d"; t3c = "overdue"; t3color = UiStyle.PriorityCritical; }
                }
                else { t3v = "—"; t3c = "no due date"; }

                int tileW = (inner - 16) / 3;
                AddTile(card, pad, tilesY, tileW, t1v, t1c, UiStyle.TextPrimary);
                AddTile(card, pad + tileW + 8, tilesY, tileW, t2v, t2c, UiStyle.TextPrimary);
                AddTile(card, pad + (tileW + 8) * 2, tilesY, tileW, t3v, t3c, t3color);
            }
 
            // Description (wraps up to 8 lines, full text — height pre-measured)
            if (hasDescription)
            {
                card.Controls.Add(MakeLabel("DESCRIPTION", FontSmall, UiStyle.TextSecondary,
                    new Rectangle(pad, descHeaderY, inner, 16)));
                card.Controls.Add(MakeLabel(todo.Description!.Trim(), FontBody, UiStyle.TextPrimary,
                    new Rectangle(pad, descY, inner, descH), ContentAlignment.TopLeft));
            }

            // Notes
            card.Controls.Add(MakeLabel(notes.Count == 0 ? "NOTES" : $"NOTES ({notes.Count})", FontSmall,
                UiStyle.TextSecondary, new Rectangle(pad, notesHeaderY, inner, 16)));

            int dny = notesHeaderY + 16;
            if (notes.Count == 0)
            {
                card.Controls.Add(MakeLabel("No notes yet", FontBody,
                    UiStyle.TextSecondary, new Rectangle(pad, dny, inner, 20)));
            }
            else
            {
                for (int i = 0; i < visibleNotes.Count; i++)
                {
                    var note = visibleNotes[i];
                    int nh = noteHeights[i];
                    card.Controls.Add(MakeLabel(note.Text, FontBody, UiStyle.TextPrimary,
                        new Rectangle(pad, dny, inner - 90, nh), ContentAlignment.TopLeft));
                    card.Controls.Add(MakeLabel(FormatNoteTime(note.CreatedDate), FontSmall,
                        UiStyle.TextSecondary, new Rectangle(pad + inner - 90, dny, 90, nh),
                        ContentAlignment.MiddleRight));
                    dny += nh + 6;
                }

                if (extraNotes > 0)
                {
                    card.Controls.Add(MakeLabel($"+{extraNotes} earlier note{(extraNotes == 1 ? "" : "s")}",
                        FontSmall, UiStyle.TextSecondary, new Rectangle(pad, dny, inner, 18)));
                }
            }

            // Persistent footer hint (spec): how to add another note
            card.Controls.Add(MakeLabel($"/NOTE {todo.ShortKey} <text> adds another", FontSmall,
                UiStyle.TextSecondary, new Rectangle(pad, hintY, inner, 16)));

            return card;
        }

        // ── Project summary ───────────────────────────────────────────────────────
 
        private Panel? BuildProjectSummaryCard(int x, int y, int width)
        {
            int pad = CardContentPadding;
            if (string.IsNullOrEmpty(_viewProject)) return null;
 
            var tasks = _database.GetTodos(null, null, _viewProject, null);
            if (tasks.Count == 0) return null;
 
            var now = DateTime.Now;
            var s = TodoMetrics.ForProject(tasks[0].Project ?? _viewProject, tasks, now);
            int inner = width - pad * 2;
            int rowsBottom = s.Upcoming.Count == 0 ? 290 : 266 + s.Upcoming.Count * 28 - 4;
            var card = CreateCard(new Rectangle(x, y, width, rowsBottom + 36));
            AddBackLink(card);
 
            // Schedule badge (top right)
            var (scheduleText, scheduleColor) = s.Schedule switch
            {
                ProjectSchedule.Completed  => ("COMPLETED", UiStyle.StatusCompleted),
                ProjectSchedule.OnTrack    => ("ON TRACK", UiStyle.StatusInProgress),
                ProjectSchedule.Behind     => ("BEHIND SCHEDULE", UiStyle.PriorityCritical),
                ProjectSchedule.NoDeadline => ("NO DEADLINE", UiStyle.StatusArchived),
                _                          => ("NO ACTIVE TASKS", UiStyle.StatusArchived)
            };
            int badgeW = TextRenderer.MeasureText(scheduleText, FontBold).Width + 12;
            AddBadge(card, scheduleText, scheduleColor, width - pad - badgeW, 9);
 
            // Name + progress
            card.Controls.Add(MakeLabel("+" + s.Name, FontTitle,
                SyntaxPalette.Get(SyntaxKind.Project, UiStyle.CardBackground, UiStyle.TextPrimary),
                new Rectangle(pad, 34, inner / 2, 26)));
 
            int pct = (int)Math.Round(s.Progress * 100);
            card.Controls.Add(MakeLabel($"{s.Completed}/{s.Active} done · {pct}%", FontBold, UiStyle.TextPrimary,
                new Rectangle(pad + inner / 2, 34, inner / 2, 26), ContentAlignment.MiddleRight));
 
            card.Controls.Add(MakeBar(new Rectangle(pad, 64, inner, 10), s.Progress, UiStyle.StatusCompleted));
 
            // Status legend
            var legend = new (string Name, int Count, Color Color)[]
            {
                ("Todo",        s.Todo,       UiStyle.StatusTodo),
                ("In progress", s.InProgress, UiStyle.StatusInProgress),
                ("Review",      s.Review,     UiStyle.StatusReview),
                ("Completed",   s.Completed,  UiStyle.StatusCompleted),
                ("Archived",    s.Archived,   UiStyle.StatusArchived)
            };
            int lx = pad;
            foreach (var item in legend)
            {
                var dotColor = item.Color;
                var dot = new Panel { Location = new Point(lx, 86), Size = new Size(8, 8), BackColor = UiStyle.CardBackground };
                dot.Paint += (s, e) =>
                {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using var brush = new SolidBrush(dotColor);
                    e.Graphics.FillEllipse(brush, 0, 0, dot.Width - 1, dot.Height - 1);
                };
                card.Controls.Add(dot);
                string legendText = $"{item.Name} {item.Count}";
                int lw = TextRenderer.MeasureText(legendText, FontSmall).Width;
                card.Controls.Add(MakeLabel(legendText, FontSmall, UiStyle.TextSecondary,
                    new Rectangle(lx + 12, 81, lw, 18)));
                lx += 12 + lw + 14;
            }
 
            // Tiles: overdue · due soon · avg completion · duration
            int tileW = (inner - 24) / 4;
            AddTile(card, pad, 108, tileW, s.Overdue.ToString(), "overdue",
                s.Overdue > 0 ? UiStyle.PriorityCritical : UiStyle.TextPrimary);
            AddTile(card, pad + (tileW + 8), 108, tileW, s.DueSoon.ToString(), "due in 7 days",
                s.DueSoon > 0 ? UiStyle.PriorityMedium : UiStyle.TextPrimary);
            AddTile(card, pad + (tileW + 8) * 2, 108, tileW,
                s.AvgCompletion.HasValue ? TodoMetrics.Human(s.AvgCompletion.Value) : "—", "avg. to complete",
                UiStyle.TextPrimary);
 
            string durationValue = "—";
            string durationCaption = "duration";
            if (s.Start.HasValue)
            {
                if (s.Finished && s.FinishedOn.HasValue)
                {
                    durationValue = TodoMetrics.Human(s.FinishedOn.Value - s.Start.Value);
                    durationCaption = "total duration";
                }
                else
                {
                    durationValue = TodoMetrics.Human(now - s.Start.Value);
                    durationCaption = "running for";
                }
            }
            AddTile(card, pad + (tileW + 8) * 3, 108, tileW, durationValue, durationCaption, UiStyle.TextPrimary);
 
            // Timeline
            card.Controls.Add(MakeLabel("TIMELINE", FontSmall, UiStyle.TextSecondary,
                new Rectangle(pad, 164, inner, 16)));
 
            int third = inner / 3;
            if (s.Start.HasValue)
            {
                card.Controls.Add(MakeLabel("Started " + TodoMetrics.FormatDate(s.Start.Value), FontSmall,
                    UiStyle.TextSecondary, new Rectangle(pad, 196, third, 16)));
            }
 
            if (s.PlannedEnd.HasValue && s.Start.HasValue)
            {
                Color barColor = s.Schedule == ProjectSchedule.Completed ? UiStyle.StatusCompleted
                               : s.Schedule == ProjectSchedule.Behind ? UiStyle.PriorityCritical
                               : UiStyle.StatusInProgress;
                double fraction = s.Finished ? 1.0 : Math.Min(1.0, s.TimeElapsed ?? 0);
 
                card.Controls.Add(MakeBar(new Rectangle(pad, 184, inner, 8), fraction, barColor));
 
                card.Controls.Add(MakeLabel("Ends " + TodoMetrics.FormatDate(s.PlannedEnd.Value), FontSmall,
                    UiStyle.TextSecondary, new Rectangle(pad + third * 2, 196, third, 16),
                    ContentAlignment.MiddleRight));
 
                string middle;
                Color middleColor = UiStyle.TextSecondary;
                if (s.Finished)
                {
                    middle = s.FinishedOn.HasValue ? "Finished " + TodoMetrics.FormatDate(s.FinishedOn.Value) : "Finished";
                    middleColor = UiStyle.StatusCompleted;
                }
                else if (s.DaysLeft is int daysLeft)
                {
                    if (daysLeft >= 0) middle = $"{daysLeft} d left";
                    else { middle = $"Overdue by {-daysLeft} d"; middleColor = UiStyle.PriorityCritical; }
                }
                else middle = "";
 
                card.Controls.Add(MakeLabel(middle, FontSmall, middleColor,
                    new Rectangle(pad + third, 196, third, 16), ContentAlignment.MiddleCenter));
            }
            else
            {
                card.Controls.Add(MakeLabel("No due dates set", FontSmall, UiStyle.TextSecondary,
                    new Rectangle(pad + third * 2, 196, third, 16), ContentAlignment.MiddleRight));
            }
 
            // Open tasks by priority
            card.Controls.Add(MakeLabel("OPEN BY PRIORITY", FontSmall, UiStyle.TextSecondary,
                new Rectangle(pad, 221, 96, 18)));
 
            int px = pad + 100;
            foreach (var priority in TodoMetrics.PriorityOrder)
            {
                s.OpenByPriority.TryGetValue(priority, out int count);
                px = AddBadge(card, $"{priority.ToUpper()} {count}",
                    count > 0 ? DetailPriorityColor(priority) : UiStyle.StatusArchived, px, 221) + 6;
            }
 
            // Next up
            card.Controls.Add(MakeLabel("NEXT UP", FontSmall, UiStyle.TextSecondary,
                new Rectangle(pad, 248, inner, 16)));
 
            int ry = 266;
            if (s.Upcoming.Count == 0)
            {
                card.Controls.Add(MakeLabel("No open tasks", FontBody, UiStyle.TextSecondary,
                    new Rectangle(pad, ry, inner, 24)));
            }
            else
            {
                foreach (var t in s.Upcoming)
                {
                    card.Controls.Add(BuildUpcomingRow(t, new Rectangle(pad, ry, inner, 24)));
                    ry += 28;
                }
            }

            // Spec footer hint: the project's Gantt lives behind /GANTT
            card.Controls.Add(MakeLabel($"/GANTT {s.Name} opens the task schedule view", FontSmall,
                UiStyle.TextSecondary, new Rectangle(pad, rowsBottom + 8, inner, 16)));
 
            return card;
        }
 
        // ── Gantt view (/GANTT <project>) ────────────────────────────────────────

        private Panel? BuildGanttCard(int x, int y, int width)
        {
            int pad = CardContentPadding;
            if (string.IsNullOrEmpty(_viewProject)) return null;
            var tasks = _database.GetTodos(null, null, _viewProject, null);
            if (tasks.Count == 0) return null;

            var now = DateTime.Now;
            var today = now.Date;
            string projectName = tasks[0].Project ?? _viewProject;
            var metrics = TodoMetrics.ForProject(projectName, tasks, now);

            int inner = width - pad * 2;
            int keyW = Math.Min(230, inner * 35 / 100);
            int barX = pad + keyW + 10;
            int barW = inner - keyW - 10;

            // Date range always includes today; one day of padding past the end.
            var rangeStart = tasks.Min(t => (t.StartDate ?? t.CreatedDate).Date);
            var dues = tasks.Where(t => t.DueDate.HasValue).Select(t => t.DueDate!.Value.Date).ToList();
            var rangeEnd = dues.Count > 0 ? dues.Max() : rangeStart;
            if (today < rangeStart) rangeStart = today;
            if (today > rangeEnd) rangeEnd = today;
            rangeEnd = rangeEnd.AddDays(1);
            int spanDays = Math.Max(7, (int)(rangeEnd - rangeStart).TotalDays);
            rangeEnd = rangeStart.AddDays(spanDays);
            double rangeDays = spanDays;

            var ordered = tasks
                .OrderBy(t => (t.StartDate ?? t.CreatedDate).Date)
                .ThenBy(t => t.DueDate?.Date ?? DateTime.MaxValue)
                .ToList();

            const int RowPitch = 27, RowH = 22;
            int rowsTop = 100;

            // Cap rows so the card fits the work area; overflow shows "+N more"
            // like the task list instead of clipping the legend off-screen.
            int availH = _workArea.Height - NotchBarHeight - CardGap * 3 - OuterPadding * 2
                         - _commandHeight - 24;
            availH = Math.Max(300, availH);
            int maxRows = Math.Max(3, (availH - rowsTop - 42) / RowPitch);
            bool truncated = ordered.Count > maxRows;
            var shown = truncated ? ordered.Take(maxRows).ToList() : ordered;

            int rowsBottom = rowsTop + shown.Count * RowPitch - 5;
            int legendY = rowsBottom + 10;
            int cardHeight = legendY + 20 + pad;

            double XOf(DateTime d) => barX + (d.Date - rangeStart).TotalDays / rangeDays * barW;

            var card = CreateCard(new Rectangle(x, y, width, cardHeight));

            // Back link + command hint on one line (spec)
            string backText = "←  Back to list  (Esc)";
            int backW = TextRenderer.MeasureText(backText, FontBold).Width;
            var back = MakeLabel(backText, FontBold, UiStyle.TextSecondary,
                new Rectangle(pad, 8, backW + 8, 20), ContentAlignment.MiddleLeft, null, false);
            back.Cursor = Cursors.Hand;
            back.MouseEnter += (s, e) => back.ForeColor = UiStyle.TextPrimary;
            back.MouseLeave += (s, e) => back.ForeColor = UiStyle.TextSecondary;
            back.Click += (s, e) => BeginInvoke(new Action(GoBackToList));
            card.Controls.Add(back);
            card.Controls.Add(MakeLabel($"·  /GANTT {projectName}", FontSmall, UiStyle.TextSecondary,
                new Rectangle(pad + backW + 10, 8, inner - backW - 10, 20)));

            // Project name + progress
            card.Controls.Add(MakeLabel("+" + projectName, FontTitle,
                SyntaxPalette.Get(SyntaxKind.Project, UiStyle.CardBackground, UiStyle.TextPrimary),
                new Rectangle(pad, 34, inner / 2, 26)));
            int pct = (int)Math.Round(metrics.Progress * 100);
            card.Controls.Add(MakeLabel($"{metrics.Completed}/{metrics.Active} done · {pct}%",
                AppFonts.Get(10f, FontStyle.Bold), UiStyle.TextPrimary,
                new Rectangle(pad + inner / 2, 34, inner / 2, 26), ContentAlignment.MiddleRight));

            // Section header with the visible range
            card.Controls.Add(MakeLabel(
                $"TASK SCHEDULE · {rangeStart.ToString("MMM d").ToUpperInvariant()} → {rangeEnd.ToString("MMM d").ToUpperInvariant()}",
                FontSmall, UiStyle.TextSecondary, new Rectangle(pad, 66, inner, 14)));

            var tickFont = AppFonts.Get(8f);
            var legendFont = AppFonts.Caption;
            var rowFont = AppFonts.Get(9.5f);

            card.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                // ── Date ruler ticks (day numbers; "Jan 1" on month change) ──
                int tickStep = spanDays <= 10 ? 1 : spanDays <= 21 ? 2 : 7;
                DateTime? prevTick = null;
                for (var d = rangeStart; d < rangeEnd; d = d.AddDays(tickStep))
                {
                    int tx = (int)Math.Round(XOf(d));
                    bool monthStart = d.Day == 1 || (prevTick.HasValue && d.Month != prevTick.Value.Month);
                    string tickLabel = monthStart ? d.ToString("MMM d") : d.Day.ToString();
                    var tickColor = d.Date == today ? UiStyle.Accent : UiStyle.TextSecondary;
                    var tickSize = TextRenderer.MeasureText(tickLabel, tickFont);
                    TextRenderer.DrawText(g, tickLabel, tickFont,
                        new Rectangle(tx - tickSize.Width / 2, 84, tickSize.Width + 4, 14), tickColor,
                        TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                    prevTick = d;
                }

                // "task" column caption
                TextRenderer.DrawText(g, "task", tickFont,
                    new Rectangle(pad, 84, 40, 14), UiStyle.TextSecondary, TextFormatFlags.NoPadding);

                // ── Today marker: full-height accent line through the rows ──
                int todayX = (int)Math.Round(XOf(today));
                using (var todayPen = new Pen(Color.FromArgb(153, UiStyle.Accent), 1))
                    g.DrawLine(todayPen, todayX, rowsTop - 4, todayX, rowsBottom + 2);

                // ── Task rows ──
                for (int i = 0; i < shown.Count; i++)
                {
                    var t = shown[i];
                    int ry = rowsTop + i * RowPitch;
                    bool done = TodoMetrics.IsCompleted(t);
                    bool archived = TodoMetrics.IsArchived(t);
                    bool overdue = t.DueDate.HasValue && t.DueDate.Value.Date < today
                                   && !done && !archived;

                    // Key (measured, capped)
                    int keyTextW = Math.Min(48, TextRenderer.MeasureText(t.ShortKey, FontBold).Width);
                    TextRenderer.DrawText(g, t.ShortKey, FontBold,
                        new Rectangle(pad, ry + 3, keyTextW + 4, 16), UiStyle.TextSecondary,
                        TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

                    // Priority dot — completed tasks show the done color (spec)
                    Color dotColor = done ? UiStyle.StatusCompleted : DetailPriorityColor(t.Priority);
                    int dotX = pad + keyTextW + 8;
                    using (var dotBrush = new SolidBrush(dotColor))
                        g.FillEllipse(dotBrush, dotX, ry + 5, 11, 11);

                    // Title (ellipsized inside the key column)
                    int titleX = dotX + 17;
                    int titleW = Math.Max(20, pad + keyW - titleX);
                    Color titleColor = done || archived ? UiStyle.TextSecondary : UiStyle.TextPrimary;
                    var titleBounds = new Rectangle(titleX, ry + 1, titleW, RowH - 2);
                    TextRenderer.DrawText(g, t.Title, rowFont, titleBounds, titleColor,
                        TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
                    if (done)
                    {
                        int shownW = Math.Min(titleW, TextRenderer.MeasureText(t.Title, rowFont).Width);
                        using var strikePen = new Pen(UiStyle.TextSecondary, 1);
                        g.DrawLine(strikePen, titleX, ry + 11, titleX + shownW, ry + 11);
                    }

                    // Bar: start → due in status color; overdue tail in critical
                    var sDate = (t.StartDate ?? t.CreatedDate).Date;
                    DateTime? dDate = t.DueDate?.Date;
                    Color barColor = DetailStatusColor(t.Status);
                    if (done) barColor = Color.FromArgb(178, barColor);   // spec: done bars at ~70%
                    int by = ry + 5, bh = 12;
                    int bx1 = Math.Max(barX, (int)Math.Round(XOf(sDate)));

                    if (dDate.HasValue && dDate.Value > sDate)
                    {
                        int bx2 = Math.Min(barX + barW, (int)Math.Round(XOf(dDate.Value)));
                        if (bx2 - bx1 < 4) bx2 = Math.Min(barX + barW, bx1 + 4);
                        FillRoundRect(g, bx1, by, Math.Max(0, bx2 - bx1), bh, 3, barColor);

                        if (overdue)
                        {
                            int tx2 = Math.Min(barX + barW, (int)Math.Round(XOf(today)));
                            if (tx2 > bx2)
                                FillRoundRect(g, bx2, by, tx2 - bx2, bh, 3, UiStyle.PriorityCritical);
                        }

                        // Due tick (2px, taller than the bar)
                        if (!done && dDate.Value <= rangeEnd)
                        {
                            int dx = Math.Min(barX + barW, (int)Math.Round(XOf(dDate.Value)));
                            using var tickBrush = new SolidBrush(overdue ? UiStyle.PriorityCritical : UiStyle.TextPrimary);
                            g.FillRectangle(tickBrush, dx - 1, ry + 1, 2, 20);
                        }
                    }
                    else
                    {
                        // No due date (or same-day): short stub at the start
                        FillRoundRect(g, bx1, by, 8, bh, 3, barColor);
                        if (dDate.HasValue && !done)
                        {
                            int dx = Math.Min(barX + barW, (int)Math.Round(XOf(dDate.Value)));
                            using var tickBrush = new SolidBrush(UiStyle.TextPrimary);
                            g.FillRectangle(tickBrush, dx - 1, ry + 1, 2, 20);
                        }
                    }
                }

                // ── Legend ──
                var legendItems = new (string Name, Color Color)[]
                {
                    ("In progress", UiStyle.StatusInProgress),
                    ("Todo", UiStyle.StatusTodo),
                    ("Done", UiStyle.StatusCompleted),
                    ("Overdue", UiStyle.PriorityCritical),
                };
                int lx = pad;
                foreach (var (name, color) in legendItems)
                {
                    using (var brush = new SolidBrush(color))
                        g.FillPath(brush, UiStyle.RoundedRectPath(new Rectangle(lx, legendY + 3, 10, 8), 2));
                    int nameW = TextRenderer.MeasureText(name, legendFont).Width;
                    TextRenderer.DrawText(g, name, legendFont,
                        new Rectangle(lx + 14, legendY, nameW + 4, 14), UiStyle.TextSecondary, TextFormatFlags.NoPadding);
                    lx += 14 + nameW + 12;
                }
                const string legendHint = "bar = start → due · │ = today · ◇ = due date";
                int hintW = TextRenderer.MeasureText(legendHint, legendFont).Width;
                int hintX = pad + inner - hintW;
                if (truncated)
                {
                    string more = $"+{ordered.Count - shown.Count} more · /FILTER";
                    int moreW = TextRenderer.MeasureText(more, legendFont).Width;
                    if (lx + moreW + 12 <= hintX)
                    {
                        TextRenderer.DrawText(g, more, legendFont,
                            new Rectangle(lx + 4, legendY, moreW + 4, 14), UiStyle.TextSecondary, TextFormatFlags.NoPadding);
                    }
                }
                TextRenderer.DrawText(g, legendHint, legendFont,
                    new Rectangle(hintX, legendY, hintW + 4, 14), UiStyle.TextSecondary, TextFormatFlags.NoPadding);
            };

            // Click a row to open that task's detail (same as the list)
            card.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                int idx = (e.Y - rowsTop) / RowPitch;
                if (idx < 0 || idx >= shown.Count) return;
                if (e.Y - rowsTop - idx * RowPitch > RowH) return;
                var key = shown[idx].ShortKey;
                BeginInvoke(new Action(() => ShowTask(key)));
            };
            card.Cursor = Cursors.Hand;

            return card;
        }

        private static void FillRoundRect(Graphics g, int x, int y, int w, int h, int radius, Color color)
        {
            if (w <= 0 || h <= 0) return;
            using var brush = new SolidBrush(color);
            using var path = UiStyle.RoundedRectPath(new Rectangle(x, y, w, h), Math.Min(radius, h / 2));
            g.FillPath(brush, path);
        }

        private Panel BuildUpcomingRow(TodoEntry todo, Rectangle bounds)
        {
            var row = new Panel
            {
                Location = bounds.Location,
                Size = bounds.Size,
                BackColor = UiStyle.CardBackground,
                Cursor = Cursors.Hand
            };
            UiStyle.ApplyRoundedRegion(row, 6);

            Color dueColor = UiStyle.TextSecondary;
            string dueText = todo.DueDate.HasValue
                ? FormatDue(todo.DueDate.Value, todo.Status, out dueColor)   // from the task-row code
                : "no due date";

            const int padX = 8;
            var keyLabel = MakeLabel(todo.ShortKey, FontBold, UiStyle.TextSecondary, new Rectangle(padX, 0, 50, 24));

            string prioText = todo.Priority.Substring(0, 1).ToUpper();
            var prioColor = DetailPriorityColor(todo.Priority);
            var prio = new Panel
            {
                Location = new Point(padX + 55, 4),
                Size = new Size(15, 15),
                BackColor = UiStyle.CardBackground
            };
            prio.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = UiStyle.RoundedRectPath(new Rectangle(0, 0, prio.Width - 1, prio.Height - 1), 7);
                using var bg = new SolidBrush(prioColor);
                g.FillPath(bg, path);
                SmoothText.Draw(g, prioText, FontSmall, UiStyle.TextPrimary,
                    new RectangleF(0, 0, prio.Width, prio.Height), StringAlignment.Center);
            };

            var title = MakeLabel(todo.Title, FontBody, UiStyle.TextPrimary,
                new Rectangle(padX + 78, 0, bounds.Width - (padX * 2) - 78 - 96, 24));

            var due = MakeLabel(dueText, FontSmall, dueColor,
                new Rectangle(bounds.Width - padX - 92, 0, 92, 24), ContentAlignment.MiddleRight);

            row.Controls.AddRange(new Control[] { keyLabel, prio, title, due });

            var plain = new Control[] { keyLabel, title, due, prio };
            void SetHover(bool on)
            {
                var bg = on ? UiStyle.HoverBackground : UiStyle.CardBackground;
                row.BackColor = bg;
                foreach (var l in plain) l.BackColor = bg;
            }
            row.MouseEnter += (s, e) => SetHover(true);
            row.MouseLeave += (s, e) => SetHover(false);
            foreach (var l in plain)
            {
                l.MouseEnter += (s, e) => SetHover(true);
                l.MouseLeave += (s, e) => SetHover(false);
            }

            // Open that task (deferred: the click happens inside a control that RefreshContent disposes)
            EventHandler open = (s, e) => BeginInvoke(new Action(() => ShowTask(todo.ShortKey)));
            row.Click += open;
            foreach (Control child in row.Controls) child.Click += open;

            return row;
        }
 
        // ── Small UI helpers ──────────────────────────────────────────────────────
 
        private void AddBackLink(Panel card)
        {
            var back = MakeLabel("←  Back to list  (Esc)", FontBold, UiStyle.TextSecondary,
                new Rectangle(CardContentPadding, CardContentPadding, 170, 20), ContentAlignment.MiddleLeft, null, false);
            back.Cursor = Cursors.Hand;
            back.MouseEnter += (s, e) => back.ForeColor = UiStyle.TextPrimary;
            back.MouseLeave += (s, e) => back.ForeColor = UiStyle.TextSecondary;
            back.Click += (s, e) => BeginInvoke(new Action(GoBackToList));
            card.Controls.Add(back);
        }
 
        private static Label MakeLabel(string text, Font font, Color color, Rectangle bounds,
            ContentAlignment align = ContentAlignment.MiddleLeft, Color? back = null, bool ellipsis = true)
        {
            return new Label
            {
                Text = text,
                Font = font,
                ForeColor = color,
                BackColor = back ?? UiStyle.CardBackground,
                Location = bounds.Location,
                Size = bounds.Size,
                TextAlign = align,
                AutoEllipsis = ellipsis,
                UseMnemonic = false          // titles may contain '&'
            };
        }
 
        /// <summary>Colored rounded badge. Returns its right edge.</summary>
        private static int AddBadge(Panel card, string text, Color back, int x, int y)
        {
            var font = AppFonts.Get(8.5f, FontStyle.Bold);
            int w = TextRenderer.MeasureText(text, font).Width + 14;
            var badge = new Panel
            {
                Location = new Point(x, y),
                Size = new Size(w, 18),
                BackColor = UiStyle.CardBackground
            };
            badge.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = UiStyle.RoundedRectPath(new Rectangle(0, 0, badge.Width - 1, badge.Height - 1), 4);
                using var bg = new SolidBrush(back);
                g.FillPath(bg, path);
                SmoothText.Draw(g, text, font, UiStyle.TextPrimary,
                    new RectangleF(0, 0, badge.Width, badge.Height), StringAlignment.Center);
            };
            card.Controls.Add(badge);
            return x + w;
        }
 
        /// <summary>Colored text chip (+project / @context), optionally clickable. Returns its right edge.</summary>
        private int AddChip(Panel card, string text, Color color, int x, int y, Action? onClick)
        {
            int w = TextRenderer.MeasureText(text, FontBody).Width;
            var chip = MakeLabel(text, FontBody, color, new Rectangle(x, y, w, 18),
                ContentAlignment.MiddleLeft, null, false);
 
            if (onClick != null)
            {
                chip.Cursor = Cursors.Hand;
                chip.Click += (s, e) => BeginInvoke(onClick);
            }
 
            card.Controls.Add(chip);
            return x + w;
        }
 
        private static void AddTile(Panel card, int x, int y, int w, string value, string caption, Color valueColor)
        {
            var tile = new Panel
            {
                Location = new Point(x, y),
                Size = new Size(w, 48),
                BackColor = UiStyle.BackgroundAlt
            };
            UiStyle.ApplyRoundedRegion(tile, 8);
 
            tile.Controls.Add(MakeLabel(value, FontTileValue, valueColor,
                new Rectangle(10, 4, w - 20, 24), ContentAlignment.MiddleLeft, UiStyle.BackgroundAlt));
            tile.Controls.Add(MakeLabel(caption, FontSmall, UiStyle.TextSecondary,
                new Rectangle(10, 27, w - 20, 16), ContentAlignment.MiddleLeft, UiStyle.BackgroundAlt));
 
            card.Controls.Add(tile);
        }
 
        private static Panel MakeBar(Rectangle bounds, double fraction, Color fill)
        {
            var bar = new Panel
            {
                Location = bounds.Location,
                Size = bounds.Size,
                BackColor = UiStyle.CardBackground
            };
 
            bar.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
 
                var track = new Rectangle(0, 0, bar.Width - 1, bar.Height - 1);
                int radius = Math.Max(1, track.Height / 2);
 
                using (var trackBrush = new SolidBrush(UiStyle.HoverBackground))
                using (var trackPath = UiStyle.RoundedRectPath(track, radius))
                    g.FillPath(trackBrush, trackPath);
 
                if (fraction <= 0) return;
 
                int fillW = Math.Max(track.Height, (int)(track.Width * Math.Min(1.0, fraction)));
                using var fillBrush = new SolidBrush(fill);
                using var fillPath = UiStyle.RoundedRectPath(new Rectangle(0, 0, fillW, track.Height), radius);
                g.FillPath(fillBrush, fillPath);
            };
 
            return bar;
        }
 
        private static Color DetailPriorityColor(string priority) => priority.ToLowerInvariant() switch
        {
            "critical" => UiStyle.PriorityCritical,
            "high"     => UiStyle.PriorityHigh,
            "medium"   => UiStyle.PriorityMedium,
            _          => UiStyle.PriorityLow
        };
 
        private static Color DetailStatusColor(string status) => status.ToLowerInvariant() switch
        {
            "inprogress" => UiStyle.StatusInProgress,
            "review"     => UiStyle.StatusReview,
            "completed"  => UiStyle.StatusCompleted,
            "archived"   => UiStyle.StatusArchived,
            _            => UiStyle.StatusTodo
        };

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

        private List<TodoEntry> GetVisibleTasks(out int totalMatching)
        {
            var tasks = _database.GetTodos(_statusFilter, _priorityFilter, _projectFilter, _contextFilter);

            if (!string.IsNullOrWhiteSpace(_searchText))
            {
                tasks = tasks.Where(t =>
                    t.Title.Contains(_searchText, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(t.Description) &&
                    t.Description.Contains(_searchText, StringComparison.OrdinalIgnoreCase))
                ).ToList();
            }

            tasks = SortTasks(tasks);
            totalMatching = tasks.Count;
            return tasks.Take(MaxVisibleTasks).ToList();
        }

        private List<TodoEntry> SortTasks(List<TodoEntry> tasks)
        {
            static int StatusGroup(TodoEntry t) =>
                t.Status.Equals("Archived", StringComparison.OrdinalIgnoreCase) ? 2 :
                t.Status.Equals("Completed", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

            static int PriorityRank(string p)
            {
                var i = Array.FindIndex(TodoMetrics.PriorityOrder, x => x.Equals(p, StringComparison.OrdinalIgnoreCase));
                return i < 0 ? TodoMetrics.PriorityOrder.Length : i;
            }

            return _sortMode switch
            {
                "due" => tasks.OrderBy(t => t.DueDate.HasValue ? 0 : 1)
                            .ThenBy(t => t.DueDate ?? DateTime.MaxValue).ToList(),

                "priority" => tasks.OrderBy(t => PriorityRank(t.Priority))
                                    .ThenBy(t => t.CreatedDate).ToList(),

                "created" => tasks.OrderByDescending(t => t.CreatedDate).ToList(),

                "key" => tasks.OrderBy(t => t.ShortKey, StringComparer.OrdinalIgnoreCase).ToList(),

                // "smart" (default): open work first, soonest due date first, then priority
                _ => tasks.OrderBy(t => StatusGroup(t))
                        .ThenBy(t => t.DueDate.HasValue ? 0 : 1)
                        .ThenBy(t => t.DueDate ?? DateTime.MaxValue)
                        .ThenBy(t => PriorityRank(t.Priority)).ToList()
            };
        }

        public TodoWindow(SQLiteDatabase database)
        {
            _database = database;
            CommandAutocomplete.SetDatabase(_database);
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
                if (_view != ViewMode.List)
                {
                    GoBackToList();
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
            // Reply/command cards owner-draw their outcome colors and text.
            Invalidate(true);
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
            EnsureValidView();
            int y = 0;
            int RowGap = 2;
            int contentX = NotchTopInset + OuterPadding;
            int contentWidth = ExpandedWidth - (NotchTopInset * 2) - (OuterPadding * 2);

            // Command card height depends on whether an error reply is showing.
            // Spec: border-top divider + padding 8px 12px + 9.5px/1.7 wrapped text.
            _commandExtra = 0;
            if (_lastReplyOutcome == "error" && _lastReplyText != null)
            {
                using var measureBmp = new Bitmap(1, 1);
                using var measureG = Graphics.FromImage(measureBmp);
                const int iconGap = 8;
                float iconW = SmoothText.Measure(measureG, "✕", ErrorIconFont);
                int textX = ErrorPaddingX + (int)Math.Ceiling(iconW) + iconGap;
                var chunks = LayoutErrorText(_lastReplyText, contentWidth - textX - ErrorPaddingX, measureG);
                int lines = Math.Min(3, Math.Max(1,
                    chunks.Count == 0 ? 1 : chunks.Max(c => c.Line) + 1));
                _commandExtra = ErrorPaddingY * 2 + lines * ErrorLineHeight;
            }
            _commandHeight = CommandInputHeight + _commandExtra;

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
                Text = GetViewTitle(),
                Font = AppFonts.Title,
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

            Panel? detailCard = _view switch
            {
                ViewMode.Task    => BuildTaskDetailCard(contentX, y, contentWidth),
                ViewMode.Project => BuildProjectSummaryCard(contentX, y, contentWidth),
                ViewMode.Gantt   => BuildGanttCard(contentX, y, contentWidth),
                _ => null
            };
            if (detailCard != null)
            {
                this.Controls.Add(detailCard);
                _expandedControls.Add(detailCard);
                y += detailCard.Height + CardGap;
                AddReplyCard(contentX, ref y, contentWidth);
                _expandedHeight = y + OuterPadding + _commandHeight;
                return;
            }
            _view = ViewMode.List;

            // Task list area
            // var todos = _database.GetTodos(_statusFilter, _priorityFilter, _projectFilter, _contextFilter);
            var visibleTasks = GetVisibleTasks(out int totalMatching);
            // Spec empty state: centered icon, teaching copy, /HELP chip.
            int taskListHeight = visibleTasks.Count == 0
                ? 250
                : Math.Min(400, (CardContentPadding + 24) + Math.Max(1, visibleTasks.Count) * 28
                    + (totalMatching > visibleTasks.Count ? 22 : 0) + CardContentPadding);

            var taskListCard = CreateCard(new Rectangle(contentX, y, contentWidth, taskListHeight));
            var header = AddCardHeader(taskListCard, BuildScopeText());
            AddProgressIndicator(taskListCard, header);

            int taskY = CardContentPadding + 24;   // 14px padding + header + 10px gap (spec)
            if (visibleTasks.Count == 0)
            {
                BuildEmptyState(taskListCard);
            }
            else
            {
                foreach (var todo in visibleTasks)
                {
                    var item = CreateTaskItem(todo, new Point(CardContentPadding, taskY), taskListCard.Width - CardContentPadding * 2);
                    taskListCard.Controls.Add(item);
                    taskY += item.Height + RowGap;
                }

                if (totalMatching > visibleTasks.Count)
                {
                    var more = new Label
                    {
                        Text = $"+{totalMatching - visibleTasks.Count} more — refine with /FILTER or /FIND",
                        Font = AppFonts.Caption,
                        ForeColor = UiStyle.TextSecondary,
                        BackColor = UiStyle.CardBackground,
                        Location = new Point(CardContentPadding + 6, taskY + 4),
                        Size = new Size(taskListCard.Width - (CardContentPadding + 6) * 2, 18)
                    };
                    taskListCard.Controls.Add(more);
                    taskY += 22;
                }
            }

            this.Controls.Add(taskListCard);
            _expandedControls.Add(taskListCard);
            y += taskListCard.Height + CardGap;

            AddReplyCard(contentX, ref y, contentWidth);
            _expandedHeight = y + OuterPadding + _commandHeight;
        }

        /// <summary>Spec empty state: ✓ tile, "No tasks yet", an /ADD example
        /// and a /HELP chip — teaches the primary command instead of a blank list.</summary>
        private void BuildEmptyState(Panel card)
        {
            int cx = card.Width / 2;
            int top = 44;

            var iconTile = new Panel
            {
                Location = new Point(cx - 22, top),
                Size = new Size(44, 44),
                BackColor = UiStyle.BackgroundAlt
            };
            UiStyle.ApplyRoundedRegion(iconTile, 12);
            iconTile.Controls.Add(new Label
            {
                Text = "✓",
                Font = AppFonts.Get(18f, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = UiStyle.BackgroundAlt
            });
            card.Controls.Add(iconTile);

            card.Controls.Add(MakeLabel("No tasks yet", AppFonts.Get(11f, FontStyle.Bold),
                UiStyle.TextPrimary,
                new Rectangle(cx - 120, top + 56, 240, 18), ContentAlignment.MiddleCenter));

            card.Controls.Add(MakeLabel("Create your first task —", AppFonts.Get(9.5f),
                UiStyle.TextSecondary,
                new Rectangle(cx - 160, top + 80, 320, 16), ContentAlignment.MiddleCenter));
            card.Controls.Add(MakeLabel("/ADD Write release notes High +activity-tracker due:Fri",
                AppFonts.Get(9.5f), UiStyle.TextPrimary,
                new Rectangle(cx - 160, top + 98, 320, 16), ContentAlignment.MiddleCenter));

            string helpText = "/HELP shows every command";
            int chipW = TextRenderer.MeasureText(helpText, AppFonts.Caption).Width + 20;
            var chip = new Panel
            {
                Location = new Point(cx - chipW / 2, top + 128),
                Size = new Size(chipW, 24),
                BackColor = UiStyle.BackgroundAlt
            };
            UiStyle.ApplyRoundedRegion(chip, 6);
            chip.Controls.Add(new Label
            {
                Text = helpText,
                Font = AppFonts.Caption,
                ForeColor = UiStyle.TextSecondary,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = UiStyle.BackgroundAlt
            });
            card.Controls.Add(chip);
        }

        /// <summary>Assistant reply card between the content card and the
        /// command input — outcome-colored border + status icon (spec).</summary>
        private void AddReplyCard(int x, ref int y, int width)
        {
            // Errors render inside the command card instead (spec).
            if (_lastReplyText == null || _lastReplyOutcome == "error") return;
            var card = BuildReplyCard(x, y, width);
            this.Controls.Add(card);
            _expandedControls.Add(card);
            y += card.Height + CardGap;
        }

        private Panel BuildReplyCard(int x, int y, int width)
        {
            // Spec: 40px card, 12px inset, 8px gap, ✓ in status-completed,
            // 10.5px primary reply, 8.5px secondary hint on the right.
            Color border = _lastReplyOutcome switch
            {
                "ok" => UiStyle.StatusCompleted,
                "error" => UiStyle.PriorityCritical,
                _ => UiStyle.ContainerBorder
            };
            string icon = _lastReplyOutcome == "ok" ? "✓"
                : _lastReplyOutcome == "error" ? "✕" : "→";
            Color iconColor = _lastReplyOutcome == "ok" ? UiStyle.StatusCompleted
                : _lastReplyOutcome == "error" ? UiStyle.PriorityCritical
                : UiStyle.TextSecondary;

            var card = CreateCard(new Rectangle(x, y, width, ReplyCardHeight), border);

            // Owner-drawn so no child label's BackColor covers the 1px rounded
            // border, and so secondary text uses grayscale antialiasing.
            card.Paint += (s, e) =>
            {
                var g = e.Graphics;
                const int Gap = 8;
                const string hint = "reply persists in log";

                float iconW = SmoothText.Measure(g, icon, AppFonts.SectionLabel);
                float hintW = SmoothText.Measure(g, hint, AppFonts.Caption);
                int textX = (int)Math.Ceiling(CardPadding + iconW + Gap);
                int hintX = (int)(width - CardPadding - hintW);

                SmoothText.Draw(g, icon, AppFonts.SectionLabel, iconColor,
                    new RectangleF(CardPadding, 1, iconW + 2, ReplyCardHeight - 2));
                SmoothText.Draw(g, _lastReplyText ?? string.Empty, AppFonts.Body, UiStyle.TextPrimary,
                    new RectangleF(textX, 1, Math.Max(0, hintX - Gap - textX), ReplyCardHeight - 2));
                SmoothText.Draw(g, hint, AppFonts.Caption, UiStyle.TextSecondary,
                    new RectangleF(hintX, 1, hintW + 4, ReplyCardHeight - 2), StringAlignment.Far);
            };

            return card;
        }

        private Panel CreateTaskItem(TodoEntry todo, Point location, int width)
        {
            // Spec columns: key 50 · priority chip 22 · title flex ·
            // +project @context 150 (right) · due 72 (right) · status 40.
            // Row has 6px horizontal padding and 4px radius (page-05 spec).
            const int StatusW = 40, DueW = 72, MetaW = 150, Gap = 6, RowPadX = 6;
            int innerW = width - RowPadX * 2;
            int statusX = RowPadX + innerW - StatusW;
            int dueX    = statusX - Gap - DueW;
            int metaX   = dueX - Gap - MetaW;
            int titleX  = RowPadX + 80;
            int titleW  = Math.Max(60, metaX - Gap - titleX);

            var panel = new Panel
            {
                Location = location,
                Size = new Size(width, 26),
                BackColor = UiStyle.CardBackground,
                Cursor = Cursors.Hand
            };
            UiStyle.ApplyRoundedRegion(panel, 4);

            var shortKeyLabel = new Label
            {
                Text = todo.ShortKey,
                Font = AppFonts.SectionLabel,
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(RowPadX, 0),
                Size = new Size(50, 26),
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
            string priorityText = todo.Priority.Substring(0, 1).ToUpper();
            var priorityLabel = new Panel
            {
                Location = new Point(RowPadX + 50, 6),
                Size = new Size(22, 14),
                BackColor = UiStyle.CardBackground
            };
            priorityLabel.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = UiStyle.RoundedRectPath(new Rectangle(0, 0, priorityLabel.Width - 1, priorityLabel.Height - 1), 3);
                using var bg = new SolidBrush(priorityColor);
                g.FillPath(bg, path);
                SmoothText.Draw(g, priorityText, AppFonts.MicroBold, UiStyle.TextPrimary,
                    new RectangleF(0, 0, priorityLabel.Width, priorityLabel.Height), StringAlignment.Center);
            };

            var titleLabel = new Label
            {
                Text = Truncate(todo.Title,33),
                Font = AppFonts.Body,
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(titleX, 0),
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
                Font = AppFonts.Caption,
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(metaX, 0),
                Size = new Size(MetaW, 26),
                TextAlign = ContentAlignment.MiddleRight,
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
                Font = AppFonts.Caption,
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
            string statusText = GetStatusShort(todo.Status);
            var statusLabel = new Panel
            {
                Location = new Point(statusX, 6),
                Size = new Size(StatusW, 14),
                BackColor = UiStyle.CardBackground
            };
            statusLabel.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = UiStyle.RoundedRectPath(new Rectangle(0, 0, statusLabel.Width - 1, statusLabel.Height - 1), 3);
                using var bg = new SolidBrush(statusColor);
                g.FillPath(bg, path);
                SmoothText.Draw(g, statusText, AppFonts.Caption, UiStyle.TextPrimary,
                    new RectangleF(0, 0, statusLabel.Width, statusLabel.Height), StringAlignment.Center);
            };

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
            var hoverLabels = new Control[] { shortKeyLabel, titleLabel, metaLabel, dueLabel, priorityLabel, statusLabel };
            void SetHover(bool on)
            {
                var bg = on ? UiStyle.HoverBackground : UiStyle.CardBackground;
                panel.BackColor = bg;
                foreach (var l in hoverLabels) l.BackColor = bg;
            }
            panel.MouseEnter += (s, e) => SetHover(true);
            panel.MouseLeave += (s, e) => SetHover(false);
            foreach (var l in hoverLabels)
            {
                l.MouseEnter += (s, e) => SetHover(true);
                l.MouseLeave += (s, e) => SetHover(false);
            }

            EventHandler openDetails = (s, e) => BeginInvoke(new Action(() => ShowTask(todo.ShortKey)));
            panel.Click += openDetails;
            foreach (Control child in panel.Controls) child.Click += openDetails;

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
            int y = _expandedHeight - _commandHeight - OuterPadding;
            int contentX = NotchTopInset + OuterPadding;
            int contentWidth = ExpandedWidth - (NotchTopInset * 2) - (OuterPadding * 2);

            var commandPanel = new Panel
            {
                Location = new Point(contentX, y),
                Size = new Size(contentWidth, _commandHeight),
                BackColor = UiStyle.CardBackground
            };
            _commandPanel = commandPanel;
            UiStyle.ApplyRoundedRegion(commandPanel, CardRadius);

            const string helpText = "Type /HELP for commands";
            float helpW;
            using (var measureBmp = new Bitmap(1, 1))
            using (var measureG = Graphics.FromImage(measureBmp))
                helpW = SmoothText.Measure(measureG, helpText, AppFonts.Caption);
            int hintX = (int)(commandPanel.Width - CardPadding - helpW);

            // Paint rounded border + fill first (filled paths keep the border
            // color crisp; a 1px stroke at the region edge gets clipped), then
            // draw prompt + hint and any inline error row with smooth text.
            commandPanel.Paint += (s, e) =>
            {
                var g = e.Graphics;
                bool isError = _lastReplyOutcome == "error" && _lastReplyText != null && _commandExtra > 0;
                var border = isError ? UiStyle.PriorityCritical : UiStyle.ContainerBorder;
                UiStyle.PaintCardSurface(g, commandPanel.Width, commandPanel.Height, CardRadius,
                    border, UiStyle.CardBackground);

                Color promptColor = isError ? UiStyle.PriorityCritical : UiStyle.TextSecondary;
                SmoothText.Draw(g, ">", AppFonts.SectionLabel, promptColor,
                    new RectangleF(CardPadding, 1, 20, CommandInputHeight - 2));
                SmoothText.Draw(g, helpText, AppFonts.Caption, UiStyle.TextSecondary,
                    new RectangleF(hintX, 1, helpW + 4, CommandInputHeight - 2), StringAlignment.Far);

                if (!isError) return;

                // Full-width divider inside the card border.
                using (var pen = new Pen(UiStyle.Divider))
                    g.DrawLine(pen, 1, CommandInputHeight, commandPanel.Width - 2, CommandInputHeight);

                const int iconGap = 8;
                float iconW = SmoothText.Measure(g, "✕", ErrorIconFont);
                int textX = ErrorPaddingX + (int)Math.Ceiling(iconW) + iconGap;
                int maxWidth = commandPanel.Width - 2 - textX - ErrorPaddingX;

                SmoothText.Draw(g, "✕", ErrorIconFont, UiStyle.PriorityCritical,
                    new RectangleF(1 + ErrorPaddingX, CommandInputHeight + ErrorPaddingY, iconW + 2, ErrorLineHeight));

                foreach (var chunk in LayoutErrorText(_lastReplyText!, maxWidth, g))
                {
                    int rowY = CommandInputHeight + ErrorPaddingY + chunk.Line * ErrorLineHeight;
                    if (rowY + ErrorLineHeight > commandPanel.Height - 1) continue;
                    SmoothText.Draw(g, chunk.Text, chunk.Font, chunk.Color,
                        new RectangleF(1 + textX + chunk.X, rowY, chunk.Width + 2, ErrorLineHeight));
                }
            };

            _commandInput = new CommandInputBox
            {
                Location = new Point(32, 8),
                Size = new Size(hintX - 8 - 32, 24),
                Font = AppFonts.Body,
                ForeColor = UiStyle.TextPrimary,
                BackColor = UiStyle.CardBackground
            };
            commandPanel.Controls.Add(_commandInput);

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
                    RefreshContent();             // render the reply card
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

                if (suggestions.Count == 0)
                {
                    // Spec: a value context with no match shows ALL valid
                    // values under a "No matching argument — try:" header.
                    var fallback = CommandAutocomplete.GetFallbackSuggestions(text, cursor);
                    if (fallback != null && fallback.Count > 0)
                    {
                        _autocompleteDropdown.ShowSuggestions(fallback, GetDropdownPosition(),
                            showNoMatchHeader: true);
                        return;
                    }
                    _autocompleteDropdown.Hide();
                    return;
                }

                // Current word = text after the last space, before the cursor
                var before = text.Substring(0, cursor);
                var currentWord = before.Substring(before.LastIndexOf(' ') + 1);

                // Only suggestion is exactly what's already typed -> nothing left to complete
                if (suggestions.Count == 1 && currentWord.Length > 0 &&
                    suggestions[0].Text.Equals(currentWord, StringComparison.OrdinalIgnoreCase))
                {
                    suggestions.Clear();
                    _autocompleteDropdown.Hide();
                    return;
                }

                _autocompleteDropdown.ShowSuggestions(suggestions, GetDropdownPosition());
            }
            catch
            {
                // An autocomplete failure must never leave the popup stuck on screen
                _autocompleteDropdown.Hide();
            }
        }

        private Point GetDropdownPosition()
        {
            if (_commandInput?.Parent == null) return Point.Empty;

            // Page-05 spec: popup opens 4px below the command card, aligned with
            // the input's left edge (top: 44px on a 40px card, left: 32px).
            var panel = _commandInput.Parent;
            return panel.PointToScreen(new Point(_commandInput.Location.X, panel.Height + 4));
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
            void Fail(string error)
            {
                SetReply(error, "error");
                LogCommandExchange(commandText, error, "error");
            }

            try
            {
                var parsed = EnhancedCommandParser.Parse(commandText);
                if (parsed.HasErrors)
                {
                    Fail(string.Join("\n", parsed.Errors));
                    return false;
                }

                var command = CommandRegistry.CreateCommand(parsed.CommandName);
                if (command == null)
                {
                    Fail($"Unknown command: {parsed.CommandName}");
                    return false;
                }

                command.SetDatabase(_database);

                if (!command.Validate(parsed))
                {
                    Fail(string.Join("\n", parsed.Errors));
                    return false;
                }

                // /REMOVE asks for confirmation first (spec: inline confirm
                // card, Enter confirms, Esc cancels). The flag lets the real
                // delete through on the second pass.
                if (parsed.CommandName.Equals("REMOVE", StringComparison.OrdinalIgnoreCase) &&
                    !parsed.HasParameter("confirmed"))
                {
                    var key = parsed.GetParameter<string>("shortkey");
                    var todo = _database.GetTodoByShortKey(key);
                    if (todo != null && !ConfirmRemove(todo))
                    {
                        SetReply("Removal cancelled", "info");
                        LogCommandExchange(commandText, "Removal cancelled", "info");
                        return true;
                    }
                    parsed.Parameters["confirmed"] = true;
                }

                command.Execute(parsed);

                // Errors added inside Execute (e.g. UpdateCommand) were never shown before
                if (parsed.HasErrors)
                {
                    Fail(string.Join("\n", parsed.Errors));
                    return false;
                }

                if (parsed.HasParameter("action"))
                    HandleCommandAction(parsed.GetParameter<string>("action"), parsed);

                var reply = parsed.Reply ?? $"{parsed.CommandName} done";
                var outcome = OutcomeFor(parsed.CommandName);
                SetReply(reply, outcome);
                LogCommandExchange(commandText, reply, outcome);
                return true;
            }
            catch (Exception ex)
            {
                Fail($"Command failed: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Stores the last command reply for the assistant card above the
        /// input. Normalizes for single-line display: **bold** markers are
        /// stripped (the Log tab renders them) and newlines collapse.
        /// </summary>
        private void SetReply(string text, string outcome)
        {
            var normalized = text
                .Replace("**", string.Empty)
                .Replace("\r", string.Empty)
                .Trim();
            // Error rows wrap onto real lines (spec); single-line reply cards
            // collapse line breaks to a centered dot.
            _lastReplyText = outcome == "error"
                ? normalized
                : normalized.Replace("\n", " · ");
            _lastReplyOutcome = outcome;

            // Error replies tint the command card border + prompt (spec).
            _commandPanel?.Invalidate();

            // Auto-dismiss: the reply card fades away after a few seconds;
            // a newer reply simply restarts the timer.
            _replyTimer?.Stop();
            _replyTimer?.Dispose();
            _replyTimer = new Timer { Interval = ReplyAutoHideMs };
            _replyTimer.Tick += (s, e) =>
            {
                _replyTimer?.Stop();
                _replyTimer?.Dispose();
                _replyTimer = null;
                _lastReplyText = null;
                _lastReplyOutcome = "info";
                _commandPanel?.Invalidate();
                RefreshContent();
            };
            _replyTimer.Start();
        }

        // ── Error inline text layout (page-05 spec) ──────────────────────────────
        // 9.5px Ubuntu Mono on a 1.7 line-height (16px), with a critical bold
        // "✕ " prefix and accent-colored /COMMAND suggestions.

        private static readonly Font ErrorTextFont = AppFonts.Get(9.5f);
        private static readonly Font ErrorIconFont = AppFonts.Get(9.5f, FontStyle.Bold);
        private static readonly Regex ErrorCommandRegex =
            new(@"(/[A-Za-z]{2,}(?: [A-Za-z0-9_-]+)?)", RegexOptions.Compiled);

        private sealed class ErrorChunk
        {
            public string Text = string.Empty;
            public Font Font = ErrorTextFont;
            public Color Color;
            public int X;
            public int Line;
            public int Width;
        }

        private static List<ErrorChunk> LayoutErrorText(string message, int maxWidth, Graphics g)
        {
            var chunks = new List<ErrorChunk>();
            if (maxWidth < 20) return chunks;

            int x = 0, line = 0;
            void AddRun(string text, Color color, Font font)
            {
                int i = 0;
                while (i < text.Length)
                {
                    bool isSpace = char.IsWhiteSpace(text[i]);
                    int j = i;
                    while (j < text.Length && char.IsWhiteSpace(text[j]) == isSpace) j++;
                    string piece = text.Substring(i, j - i);
                    i = j;

                    int w = (int)Math.Ceiling(SmoothText.Measure(g, piece, font));
                    if (x > 0 && x + w > maxWidth)
                    {
                        x = 0;
                        line++;
                        if (isSpace) continue;
                    }

                    chunks.Add(new ErrorChunk
                    {
                        Text = piece,
                        Font = font,
                        Color = color,
                        X = x,
                        Line = line,
                        Width = w
                    });
                    x += w;
                }
            }

            int last = 0;
            foreach (Match match in ErrorCommandRegex.Matches(message))
            {
                if (match.Index > last)
                    AddRun(message.Substring(last, match.Index - last),
                        UiStyle.TextPrimary, ErrorTextFont);
                AddRun(match.Value, UiStyle.Accent, ErrorTextFont);
                last = match.Index + match.Length;
            }
            if (last < message.Length)
                AddRun(message.Substring(last), UiStyle.TextPrimary, ErrorTextFont);

            return chunks;
        }

        /// <summary>/REMOVE confirmation card — true means the user confirmed.</summary>
        private bool ConfirmRemove(TodoEntry todo)
        {
            using var dialog = new ConfirmRemoveDialog(todo);
            return dialog.ShowDialog(this) == DialogResult.OK;
        }

        /// <summary>Read-only commands get the "info" reply style in the Log tab.</summary>
        private static string OutcomeFor(string commandName)
        {
            switch (commandName.ToUpperInvariant())
            {
                case "FILTER":
                case "FIND":
                case "SHOW":
                case "SORT":
                case "HELP":
                case "?":
                case "DETAILS":
                case "CLEAR":
                    return "info";
                default:
                    return "ok";
            }
        }

        /// <summary>
        /// Writes the command bubble + reply rows to CommandLog. Logging is
        /// best-effort — a DB failure must never break command execution.
        /// </summary>
        private void LogCommandExchange(string commandText, string reply, string outcome)
        {
            try
            {
                if (_database == null) return;
                var now = DateTime.Now;
                long exchangeId = now.Ticks;
                _database.AddCommandLogEntry(now, exchangeId, true, commandText, outcome);
                _database.AddCommandLogEntry(now, exchangeId, false, reply, outcome);
            }
            catch
            {
                // Logging must never break commands.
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
                    _view = ViewMode.List;

                    RefreshContent();
                    break;
                case "task_added":
                case "task_removed":
                case "task_updated":
                    RefreshContent();
                    break;
                case "show_task":
                    if (context.HasParameter("shortkey"))
                        ShowTask(context.GetParameter<string>("shortkey"));
                    break;
                case "show_project":
                    if (context.HasParameter("project"))
                        ShowProject(context.GetParameter<string>("project"));
                    break;
                case "show_gantt":
                    if (context.HasParameter("project"))
                        ShowGantt(context.GetParameter<string>("project"));
                    break;
                case "gantt_usage":
                    // /GANTT with no project: hint reply already set by the command;
                    // keep the list visible so the user can pick via autocomplete.
                    break;
                case "apply_search":
                    _searchText = context.GetParameter<string>("text");
                    _view = ViewMode.List;
                    RefreshContent();
                    break;
                case "apply_sort":
                    _sortMode = context.GetParameter<string>("mode");
                    _view = ViewMode.List;
                    RefreshContent();
                    break;
                case "note_added":
                    if(context.HasParameter("shortkey"))
                        ShowTask(context.GetParameter<string>("shortkey"));
                break;
                case "export_done":
                {
                    var path = context.GetParameter<string>("path");
                    var result = MessageBox.Show(this, $"Exported to:\n{path}\n\nOpen the containing folder?",
                        "Export Complete", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                    if (result == DialogResult.Yes)
                    {
                        try { Process.Start("explorer.exe", $"/select,\"{path}\""); }
                        catch { /* best effort */ }
                        Dismiss();
                    }
                    else
                    {
                        FocusInput();
                    }
                    break;
                }
            }
        }

        private void ClearFilters()
        {
            _view = ViewMode.List;

            _statusFilter = null;
            _priorityFilter = null;
            _projectFilter = null;
            _contextFilter = null;
            _searchText = null;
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

            // Wrapped detail cards can grow tall — never let the window
            // exceed the work area (content caps keep this rare).
            if (_workArea.Height > 0)
            {
                int maxH = _workArea.Height - TopRestMargin - 16;
                if (_expandedHeight > maxH) _expandedHeight = maxH;
            }

            if (_commandPanel != null)
            {
                _commandPanel.Height = _commandHeight;
                _commandPanel.Top = _expandedHeight - _commandHeight - OuterPadding;
                // Region was built for the initial 40px height — refresh it so
                // the grown error card isn't clipped to the command row.
                UiStyle.ApplyRoundedRegion(_commandPanel, CardRadius);
                _commandPanel.Invalidate();
            }
            // Error row is drawn inside _commandPanel.Paint (no child panel, so
            // nothing covers the rounded border).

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

        private static CommandsHelpForm? _helpForm;   // static: survives Tasks window close/reopen

        private void ShowHelp()
        {
            // /HELP toggles: close if open, otherwise show modeless so the
            // command input stays usable while reading the reference.
            if (_helpForm != null && !_helpForm.IsDisposed)
            {
                _helpForm.Close();
                return;
            }
            _helpForm = new CommandsHelpForm();
            _helpForm.FormClosed += (s, e) => _helpForm = null;
            _helpForm.Show();   // unowned: survives the Tasks window closing
        }

        private Panel CreateCard(Rectangle bounds, Color? borderColor = null)
        {
            var card = new Panel
            {
                Location = bounds.Location,
                Size = bounds.Size,
                BackColor = UiStyle.CardBackground,
                Visible = true
            };

            typeof(Control).GetProperty("DoubleBuffered",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.SetValue(card, true);

            UiStyle.ApplyRoundedRegion(card, CardRadius);
            card.Paint += (s, e) =>
            {
                UiStyle.PaintCardSurface(e.Graphics, card.Width, card.Height, CardRadius,
                    borderColor ?? UiStyle.ContainerBorder, UiStyle.CardBackground);
            };

            return card;
        }

        private Label AddCardHeader(Panel card, string text)
        {
            var header = new Label
            {
                Text = text,
                Font = AppFonts.SectionLabel,
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(CardContentPadding, CardContentPadding),
                Size = new Size(card.Width - CardContentPadding * 2, 20),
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
            if (_searchText != null) parts.Add($"matching \"{_searchText}\"");
            if (_sortMode != "smart") parts.Add($"sorted by {_sortMode}");

            return parts.Count == 0 ? "Tasks · all" : "Tasks · " + string.Join(" · ", parts);
        }

        private (int done, int total) GetProgress()
        {
            // Status filter is ignored on purpose (it would make the bar trivially 0% or 100%)
            var scope = _database.GetTodos(null, _priorityFilter, _projectFilter, _contextFilter)
                .Where(t => !t.Status.Equals("Archived", StringComparison.OrdinalIgnoreCase));

            if (!string.IsNullOrWhiteSpace(_searchText))
            {
                scope = scope.Where(t =>
                    t.Title.Contains(_searchText, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(t.Description) &&
                    t.Description.Contains(_searchText, StringComparison.OrdinalIgnoreCase)));
            }

            var list = scope.ToList();
            int done = list.Count(t => t.Status.Equals("Completed", StringComparison.OrdinalIgnoreCase));
            return (done, list.Count);
        }

        private void AddProgressIndicator(Panel card, Label header)
        {
            var (done, total) = GetProgress();
            double fraction = total == 0 ? 0 : (double)done / total;

            var pctLabel = new Label
            {
                Text = total == 0 ? "No tasks" : $"{done}/{total} · {(int)Math.Round(fraction * 100)}%",
                Font = AppFonts.Caption,
                ForeColor = UiStyle.TextSecondary,
                BackColor = UiStyle.CardBackground,
                Size = new Size(90, 20),
                Location = new Point(card.Width - CardContentPadding - 90, CardContentPadding),
                TextAlign = ContentAlignment.MiddleRight
            };

            var bar = new Panel
            {
                Size = new Size(140, 8),
                Location = new Point(pctLabel.Left - 8 - 140, CardContentPadding + 6),
                BackColor = UiStyle.CardBackground
            };
            bar.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var track = new Rectangle(0, 0, bar.Width - 1, bar.Height - 1);

                using (var trackBrush = new SolidBrush(UiStyle.HoverBackground))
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

        /// <summary>Pixel height a Label needs to wrap `text` in `width`.
        /// maxLines caps the result (label ellipsizes beyond it).</summary>
        private static int WrappedHeight(string text, int width, Font font, int maxLines)
        {
            var size = TextRenderer.MeasureText(text, font, new Size(width, 8192),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            int h = size.Height + 2;   // slack so the last line never clips
            int cap = maxLines * font.Height + 2;
            return h > cap ? cap : h;
        }

        private static string Truncate(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxChars) return text;
            return text.Substring(0, maxChars - 1) + "…";
        }

        /// <summary>Spec note timestamp: "Today 14:32" / "Yesterday 17:05" /
        /// "Dec 22" for this year, "Dec 22, 2024" otherwise.</summary>
        private static string FormatNoteTime(DateTime dt)
        {
            var now = DateTime.Now;
            if (dt.Date == now.Date)
                return $"Today {dt:HH:mm}";
            if (dt.Date == now.Date.AddDays(-1))
                return $"Yesterday {dt:HH:mm}";
            return dt.Year == now.Year ? $"{dt:MMM d}" : $"{dt:MMM d, yyyy}";
        }

        /// <summary>Full status name for detail badges ("IN PROGRESS", not "INP").</summary>
        private static string GetStatusLabel(string status)
        {
            return status.ToLower() switch
            {
                "todo" => "TODO",
                "inprogress" => "IN PROGRESS",
                "review" => "REVIEW",
                "completed" => "DONE",
                "archived" => "ARCHIVED",
                _ => status.ToUpper()
            };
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

            _replyTimer?.Stop();
            _replyTimer?.Dispose();
            _replyTimer = null;

            if (!IsHandleCreated)
            {
                Close();
                return;
            }

            SlideOut();
        }
    }
}