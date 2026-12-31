using System;

#nullable enable
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using ActivityTracker.Database;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Projects tab per the page-04 spec: a Gantt chart of every task grouped
    /// into project lanes ("+project" plus a "No project" lane). Bars span
    /// start\u2192due in the status color; overdue tails render critical, done
    /// tasks fade and strike through. Clicking a task row expands an inline
    /// detail card; a legend and "N tasks \u00B7 M projects" footer close it out.
    ///
    /// Range presets (This week / 2 weeks / Month / All) set the visible
    /// window; STATUS chips multi-toggle which statuses appear. Bar start is
    /// Todos.StartDate, falling back to CreatedDate.
    /// </summary>
    internal sealed class ProjectsSurface : ResumeSurface
    {
        private sealed class Group
        {
            public string? Project;          // null = "No project" lane
            public string Label = string.Empty;
            public readonly List<TodoEntry> Tasks = new();
            public int DoneCount;
        }

        private enum RowKind { GroupHeader, Task, Detail, Legend }

        private sealed class Row
        {
            public RowKind Kind;
            public Group? Group;
            public TodoEntry? Task;
            public int Y;
            public int Height;
        }

        private const int CanvasPadding = 10;
        private const int HeaderHeight = 40;   // title + ruler
        private const int LabelCol = 210;
        private const int GroupHeaderHeight = 26;
        private const int TaskRowHeight = 20;
        private const int BarHeight = 11;
        private const int LegendHeight = 22;
        private const int RulerTicks = 10;

        private readonly SQLiteDatabase _database;
        private readonly GanttCanvas _canvas;
        private readonly ToolTip _tip = new() { AutomaticDelay = 350, InitialDelay = 350 };
        private string _tipText = string.Empty;
        private readonly Label _footerCount;
        private readonly Label _footerHint;

        private List<TodoEntry> _all = new();
        private readonly List<Group> _groups = new();
        private readonly List<Row> _rows = new();
        private DateTime _rangeStart;
        private DateTime _rangeEnd;
        private string _expandedKey = string.Empty;
        private List<TodoNote> _expandedNotes = new();
        private int _contentHeight;
        private int _scrollY;

        public ProjectsSurface(SQLiteDatabase database)
            : base(chrome: true, searchPlaceholder: "\u2315 Search tasks\u2026")
        {
            _database = database;
            LoadData();

            _canvas = new GanttCanvas
            {
                BackColor = UiStyle.BackgroundAlt,
                Location = new Point(CanvasPadding, CanvasPadding),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                         AnchorStyles.Left | AnchorStyles.Right
            };
            _canvas.WheelScrolled += delta =>
            {
                _scrollY -= delta / 2;
                ClampScroll();
                _canvas.Invalidate();
            };
            _canvas.Paint += OnPaintCanvas;
            _canvas.MouseClick += OnCanvasClick;
            _canvas.MouseMove += OnCanvasMouseMove;
            _canvas.Resize += (s, e) => { LayoutCanvas(); RefreshContent(); };
            Surface.Controls.Add(_canvas);
            _canvas.BringToFront();
            foreach (Control c in Surface.Controls)
                if (c is Panel && c != _canvas) c.BringToFront();

            // Footer strip (pager zone): "N tasks \u00B7 M projects" left,
            // guidance right \u2014 the gantt has no pages.
            Pager.Visible = false;
            _footerCount = new SecondaryLabel
            {
                Font = AppFonts.Get(9.5f),
                ForeColor = UiStyle.TextSecondary,
                AutoSize = true,
                BackColor = Color.Transparent
            };
            _footerHint = new SecondaryLabel
            {
                Text = "bar = start \u2192 due \u00B7 click a row for detail",
                Font = AppFonts.Get(9f),
                ForeColor = UiStyle.TextSecondary,
                AutoSize = true,
                BackColor = Color.Transparent
            };
            Controls.Add(_footerCount);
            Controls.Add(_footerHint);
            Resize += (s, e) => LayoutFooter();
            LayoutFooter();

            CountLabel.Visible = true;
            Pager.SetHint(string.Empty);

            LayoutCanvas();
            RefreshContent();
        }

        public override void RetintTheme()
        {
            base.RetintTheme();
            _canvas.BackColor = UiStyle.BackgroundAlt;
        }

        /// <summary>
        /// Selectable panel so it can take focus \u2014 WinForms only delivers
        /// WM_MOUSEWHEEL to the focused control, so the gantt needs to be
        /// clickable-focusable for scroll to work.
        /// </summary>
        private sealed class GanttCanvas : Panel
        {
            public event Action<int>? WheelScrolled;

            public GanttCanvas()
            {
                SetStyle(ControlStyles.Selectable, true);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                WheelScrolled?.Invoke(e.Delta);
                base.OnMouseWheel(e);
            }
        }

        private void LayoutCanvas()
        {
            if (Surface.Width <= 0 || Surface.Height <= 0) return;
            _canvas.SetBounds(CanvasPadding, CanvasPadding,
                Math.Max(10, Surface.Width - CanvasPadding * 2),
                Math.Max(10, Surface.Height - CanvasPadding * 2));
        }

        private void LayoutFooter()
        {
            int y = Height - 30;
            _footerCount.Location = new Point(4, y);
            // Right-align the hint against the surface edge.
            _footerHint.Location = new Point(
                Math.Max(_footerCount.Right + 8, Width - _footerHint.Width - 6), y);
        }

        // ---------------------------------------------------------------
        // Data
        // ---------------------------------------------------------------

        private void LoadData()
        {
            _all = _database.GetTodos();
        }

        private static bool IsDone(string status) =>
            status.Equals("Completed", StringComparison.OrdinalIgnoreCase) ||
            status.Equals("Archived", StringComparison.OrdinalIgnoreCase);

        private static Color StatusColor(string status) => status.ToLowerInvariant() switch
        {
            "todo" => UiStyle.StatusTodo,
            "inprogress" => UiStyle.StatusInProgress,
            "review" => UiStyle.StatusReview,
            "completed" => UiStyle.StatusCompleted,
            "archived" => UiStyle.StatusArchived,
            _ => UiStyle.StatusTodo
        };

        private static Color PriorityColor(string priority) => priority.ToLowerInvariant() switch
        {
            "critical" => UiStyle.PriorityCritical,
            "high" => UiStyle.PriorityHigh,
            "low" => UiStyle.PriorityLow,
            _ => UiStyle.PriorityMedium
        };

        private static DateTime BarStart(TodoEntry t) =>
            (t.StartDate ?? t.CreatedDate).Date;

        // ---------------------------------------------------------------
        // Filtering / layout
        // ---------------------------------------------------------------

        protected override void RefreshContent()
        {
            var filters = BoundFilters as ProjectsFilterPanel;
            var enabled = filters?.EnabledStatuses ?? (IReadOnlyCollection<string>)Array.Empty<string>();

            var filtered = _all
                .Where(t => enabled.Contains(t.Status))
                .Where(t => SearchMatches(
                    $"{t.ShortKey} {t.Title} {t.Project} {t.Context}"))
                .ToList();

            ComputeRange(filtered, filters?.SelectedRange ?? "2 weeks");
            BuildGroups(filtered);
            BuildRows();

            int projectCount = _groups.Count(g => g.Project != null);
            int noProject = _groups.Any(g => g.Project == null) ? 1 : 0;
            CountLabel.Text = $"{filtered.Count} task{(filtered.Count == 1 ? "" : "s")}";
            _footerCount.Text = $"{filtered.Count} task{(filtered.Count == 1 ? "" : "s")} \u00B7 " +
                $"{projectCount} project{(projectCount == 1 ? "" : "s")}" +
                (noProject > 0 ? " + no project" : string.Empty);
            LayoutFooter();

            if (_rows.Count == 0)
            {
                _rows.Clear();
                _contentHeight = 0;
                ShowEmpty(
                    "No tasks match the current filters.",
                    "No tasks yet \u2014 add one with /ADD and it appears here as a bar.");
            }
            else
            {
                HideEmpty();
            }

            ClampScroll();
            _canvas.Invalidate();
        }

        private void ComputeRange(List<TodoEntry> tasks, string preset)
        {
            var today = DateTime.Today;
            switch (preset)
            {
                case "This week":
                {
                    int offset = ((int)today.DayOfWeek + 6) % 7; // Monday start
                    _rangeStart = today.AddDays(-offset);
                    _rangeEnd = _rangeStart.AddDays(7);
                    break;
                }
                case "Month":
                    _rangeStart = today.AddDays(-15);
                    _rangeEnd = today.AddDays(15);
                    break;
                case "All":
                {
                    if (tasks.Count == 0)
                    {
                        _rangeStart = today.AddDays(-7);
                        _rangeEnd = today.AddDays(7);
                        break;
                    }
                    var min = tasks.Min(t => BarStart(t));
                    var maxDue = tasks.Where(t => t.DueDate.HasValue)
                        .Select(t => t.DueDate!.Value.Date)
                        .DefaultIfEmpty(min).Max();
                    var maxStart = tasks.Max(t => BarStart(t));
                    _rangeStart = new[] { min, maxStart }.Min().AddDays(-2);
                    _rangeEnd = new[] { maxDue, maxStart }.Max().AddDays(3);
                    break;
                }
                default: // "2 weeks"
                    _rangeStart = today.AddDays(-10);
                    _rangeEnd = today.AddDays(10);
                    break;
            }
        }

        private void BuildGroups(List<TodoEntry> tasks)
        {
            _groups.Clear();
            foreach (var group in tasks.GroupBy(t => t.Project))
            {
                var g = new Group
                {
                    Project = group.Key,
                    Label = group.Key == null
                        ? "No project \u00B7 tasks without +project"
                        : "+" + group.Key
                };
                g.Tasks.AddRange(group.OrderBy(t => BarStart(t)).ThenBy(t => t.ShortKey));
                g.DoneCount = g.Tasks.Count(t => IsDone(t.Status));
                _groups.Add(g);
            }

            // Named projects first (by name), "No project" lane last.
            _groups.Sort((a, b) =>
            {
                if (a.Project == null) return 1;
                if (b.Project == null) return -1;
                return string.Compare(a.Project, b.Project, StringComparison.OrdinalIgnoreCase);
            });
        }

        private void BuildRows()
        {
            _rows.Clear();
            _expandedNotes = new List<TodoNote>();
            int y = 0;

            foreach (var group in _groups)
            {
                _rows.Add(new Row
                {
                    Kind = RowKind.GroupHeader,
                    Group = group,
                    Y = y,
                    Height = GroupHeaderHeight
                });
                y += GroupHeaderHeight;

                foreach (var task in group.Tasks)
                {
                    bool expanded = task.ShortKey.Equals(_expandedKey, StringComparison.OrdinalIgnoreCase);
                    _rows.Add(new Row
                    {
                        Kind = RowKind.Task,
                        Group = group,
                        Task = task,
                        Y = y,
                        Height = TaskRowHeight
                    });
                    y += TaskRowHeight;

                    if (expanded)
                    {
                        _expandedNotes = LoadNotes(task.ShortKey);
                        int cardH = MeasureDetailCard(task);
                        _rows.Add(new Row
                        {
                            Kind = RowKind.Detail,
                            Task = task,
                            Y = y,
                            Height = cardH
                        });
                        y += cardH;
                    }
                }
            }

            // Legend row at the end of the scroll content.
            _rows.Add(new Row { Kind = RowKind.Legend, Y = y + 6, Height = LegendHeight });
            y += 6 + LegendHeight + 8;

            _contentHeight = y;
        }

        /// <summary>
        /// Word-wraps text to <paramref name="width"/> pixels, honoring '\n'
        /// as hard breaks and capping at <paramref name="maxLines"/> lines
        /// (the last line is drawn ellipsized, full text stays in the tooltip
        /// and /SHOW detail).
        /// </summary>
        private static List<string> WrapText(string text, Font font, int width, int maxLines)
        {
            var result = new List<string>();
            foreach (var para in (text ?? string.Empty).Replace("\r", string.Empty).Split('\n'))
            {
                var words = para.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                var cur = new System.Text.StringBuilder();
                foreach (var word in words)
                {
                    var candidate = cur.Length == 0 ? word : cur.ToString() + " " + word;
                    if (cur.Length > 0 &&
                        TextRenderer.MeasureText(candidate, font).Width > width)
                    {
                        result.Add(cur.ToString());
                        cur.Clear().Append(word);
                        if (result.Count >= maxLines) return result;
                    }
                    else
                    {
                        cur.Clear().Append(candidate);
                    }
                }
                if (cur.Length > 0)
                {
                    result.Add(cur.ToString());
                    if (result.Count >= maxLines) return result;
                }
                else if (words.Length == 0 && result.Count < maxLines)
                {
                    result.Add(string.Empty); // blank line in the source
                }
            }
            return result;
        }

        private List<TodoNote> LoadNotes(string shortKey)
        {
            try
            {
                var notes = _database.GetTodoNotes(shortKey);
                notes.Reverse(); // DB returns ASC \u2014 show newest first
                return notes;
            }
            catch { return new List<TodoNote>(); }
        }

        private int MeasureDetailCard(TodoEntry t)
        {
            int w = Math.Max(200, _canvas.Width - 44 - 8);
            // +6 = the row's vertical margin around the card.
            return BuildDetailLayout(t, 0, 0, w).Height + 6;
        }

        /// <summary>
        /// Positions every element of the expanded detail card so measure and
        /// draw can't disagree. Chips/tags flow left\u2192right and wrap to a
        /// second line when the row is narrow; the title ellipsizes only
        /// within the space left of the right-aligned dates.
        /// </summary>
        private sealed class DetailLayout
        {
            public int Height;
            public int KeyX, KeyY, KeyW;
            public int TitleX, TitleY, TitleMaxW;
            public int ChipY;
            public readonly List<(int X, int Y, string Text, Color Bg, bool IsChip)> Items = new();
            public string DatesText = string.Empty;
            public int DatesX, DatesY, DatesW;
            public int DescX, DescY, DescW, DescLines, LineH;
            public int NotesY = -1;   // -1 = no notes section
            public sealed class NoteBlock
            {
                public int Y;
                public readonly List<string> Lines = new();
                public bool IsMore;
            }
            public readonly List<NoteBlock> Notes = new();
            public int MetaY;
        }

        private DetailLayout BuildDetailLayout(TodoEntry t, int cardX, int cardY, int cardW)
        {
            var L = new DetailLayout();
            int innerX = cardX + 10;
            int innerW = Math.Max(40, cardW - 20);
            int y = cardY + 10;

            using var boldFont = AppFonts.Get(9.5f, FontStyle.Bold);
            using var textFont = AppFonts.Get(9.5f);
            using var chipFont = AppFonts.Get(8f, FontStyle.Bold);
            using var smallFont = AppFonts.Get(8.5f);

            // Right-aligned dates reserve their width on line 1.
            L.DatesText = $"Created {BarStart(t):MMM d}" +
                (t.DueDate.HasValue ? $" \u2192 Due {t.DueDate.Value:MMM d}" : string.Empty);
            L.DatesW = TextRenderer.MeasureText(L.DatesText, smallFont).Width;
            int lineRight = cardX + cardW - 10 - L.DatesW - 8;

            // Key + title.
            L.KeyX = innerX; L.KeyY = y;
            L.KeyW = TextRenderer.MeasureText(t.ShortKey, boldFont).Width + 6;
            L.TitleX = innerX + L.KeyW;
            L.TitleY = y - 1;
            L.TitleMaxW = Math.Max(20, lineRight - L.TitleX - 4);
            int titleDrawW = TextRenderer.MeasureText(t.Title, textFont,
                new Size(L.TitleMaxW, 0), TextFormatFlags.EndEllipsis).Width;
            L.DatesX = cardX + cardW - 10 - L.DatesW;
            L.DatesY = y;

            // Flow items: PRIORITY + STATUS chips, then +project / @context tags.
            var flow = new List<(string Text, Color Color, bool IsChip)>();
            flow.Add((t.Priority.ToUpperInvariant(), PriorityColor(t.Priority), true));
            flow.Add((t.Status.Replace("InProgress", "IN PROGRESS").ToUpperInvariant(),
                StatusColor(t.Status), true));
            if (!string.IsNullOrEmpty(t.Project))
                flow.Add(("+" + t.Project, UiStyle.ProjectTag, false));
            if (!string.IsNullOrEmpty(t.Context))
                flow.Add(("@" + t.Context, UiStyle.ContextTag, false));

            int cx = L.TitleX + titleDrawW + 6;
            int cy = y - 1;
            bool wrapped = false;
            foreach (var (text, color, isChip) in flow)
            {
                int itemW = TextRenderer.MeasureText(text,
                    isChip ? chipFont : smallFont).Width + (isChip ? 12 : 0);
                if (cx + itemW > lineRight && cx > innerX)
                {
                    cx = innerX;
                    cy += 16;
                    wrapped = true;
                }
                L.Items.Add((cx, cy, text, color, isChip));
                cx += itemW + (isChip ? 5 : 8);
            }
            L.ChipY = cy;

            // Description: up to 3 wrapped lines.
            int descTop = cy + (wrapped ? 16 : 0) + 18;
            int descLines = 0;
            if (!string.IsNullOrWhiteSpace(t.Description))
            {
                var size = TextRenderer.MeasureText(t.Description!, smallFont,
                    new Size(innerW, 0), TextFormatFlags.WordBreak);
                descLines = Math.Min(3, Math.Max(1,
                    (int)Math.Ceiling(size.Height / (double)smallFont.Height)));
            }
            L.DescX = innerX; L.DescY = descTop; L.DescW = innerW;
            L.DescLines = descLines;
            L.LineH = smallFont.Height;

            // Notes stack: "NOTES" header + each note word-wrapped into up
            // to 3 lines (newest first, capped) + a "+N earlier" overflow
            // line \u2014 vertical, never clipped mid-glyph.
            int contentBottom = descTop + descLines * L.LineH;
            if (_expandedNotes.Count > 0)
            {
                const int MaxNotes = 4;
                const int MaxNoteLines = 3;
                int visible = Math.Min(MaxNotes, _expandedNotes.Count);
                int extra = _expandedNotes.Count - visible;
                L.NotesY = contentBottom + 6;
                int ny = L.NotesY + 13;
                int noteTextW = innerW - 11; // bullet gutter
                for (int i = 0; i < visible; i++)
                {
                    var block = new DetailLayout.NoteBlock { Y = ny };
                    block.Lines.AddRange(WrapText(
                        _expandedNotes[i].Text ?? string.Empty,
                        smallFont, noteTextW, MaxNoteLines));
                    if (block.Lines.Count == 0) block.Lines.Add(string.Empty);
                    L.Notes.Add(block);
                    ny += block.Lines.Count * L.LineH + 3;
                }
                if (extra > 0)
                {
                    var more = new DetailLayout.NoteBlock
                    {
                        Y = ny,
                        IsMore = true
                    };
                    more.Lines.Add($"+{extra} earlier note{(extra == 1 ? "" : "s")}");
                    L.Notes.Add(more);
                    ny += L.LineH;
                }
                contentBottom = ny;
            }

            // Meta line + bottom padding.
            L.MetaY = contentBottom + 6;
            L.Height = (L.MetaY - cardY) + 12 + 10;
            return L;
        }

        // ---------------------------------------------------------------
        // Canvas paint
        // ---------------------------------------------------------------

        private int PlotLeft => LabelCol;
        private int PlotWidth => Math.Max(40, _canvas.Width - LabelCol - 6);
        private double RangeDays => Math.Max(1, (_rangeEnd - _rangeStart).TotalDays);

        private float DateToX(DateTime date)
        {
            double t = (date.Date - _rangeStart.Date).TotalDays / RangeDays;
            return PlotLeft + (float)Math.Max(0, Math.Min(1, t)) * PlotWidth;
        }

        private void OnPaintCanvas(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int w = _canvas.Width, h = _canvas.Height;
            if (w <= 0 || h <= 0) return;

            // ---- fixed header: title + date ruler ----
            DrawHeader(g, w);

            // ---- scrollable body ----
            var bodyClip = new Rectangle(0, HeaderHeight, w, h - HeaderHeight);
            var oldClip = g.Clip;
            g.SetClip(bodyClip);

            // Today marker line (full body height).
            float todayX = DateToX(DateTime.Today);
            using (var pen = new Pen(UiStyle.Accent) { Width = 1f })
            {
                pen.Color = Color.FromArgb(140, UiStyle.Accent);
                g.DrawLine(pen, todayX, HeaderHeight, todayX, h);
            }

            foreach (var row in _rows)
            {
                int y = row.Y - _scrollY + HeaderHeight;
                if (y + row.Height < HeaderHeight || y > h) continue;
                switch (row.Kind)
                {
                    case RowKind.GroupHeader: DrawGroupHeader(g, row, y, w); break;
                    case RowKind.Task: DrawTaskRow(g, row, y, w); break;
                    case RowKind.Detail: DrawDetailCard(g, row, y, w); break;
                    case RowKind.Legend: DrawLegend(g, row, y, w); break;
                }
            }

            g.Clip = oldClip;
        }

        private void DrawHeader(Graphics g, int w)
        {
            // Title: "DEC 22 \u2192 JAN 11 \u00B7 4 PROJECTS + NO PROJECT"
            string range = $"{_rangeStart:MMM d}".ToUpperInvariant() +
                $" \u2192 {_rangeEnd:MMM d}".ToUpperInvariant();
            int projectCount = _groups.Count(gp => gp.Project != null);
            bool hasNoProject = _groups.Any(gp => gp.Project == null);
            string title = $"{range} \u00B7 {projectCount} PROJECT{(projectCount == 1 ? "" : "S")}" +
                (hasNoProject ? " + NO PROJECT" : string.Empty);

            using var titleFont = AppFonts.Get(8.5f, FontStyle.Bold);
            TextRenderer.DrawText(g, title, titleFont,
                new Rectangle(2, 2, w - 4, 12), UiStyle.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            // Date ruler ticks.
            using var tickFont = AppFonts.Get(8f);
            for (int i = 0; i <= RulerTicks; i++)
            {
                float t = i / (float)RulerTicks;
                var tickDate = _rangeStart.AddDays(t * RangeDays);
                float x = PlotLeft + t * PlotWidth;
                bool isToday = tickDate.Date == DateTime.Today;
                string label = tickDate.Day == 1
                    ? tickDate.ToString("MMM d").ToUpperInvariant()
                    : tickDate.Day.ToString();
                var color = isToday ? UiStyle.Accent : UiStyle.TextSecondary;
                TextRenderer.DrawText(g, label, tickFont,
                    new Rectangle((int)x - 14, 16, 28, 12), color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            }
        }

        private void DrawGroupHeader(Graphics g, Row row, int y, int w)
        {
            var group = row.Group!;
            // Divider + padding above the lane.
            using (var pen = new Pen(UiStyle.Divider))
                g.DrawLine(pen, 0, y, w, y);

            int done = group.DoneCount, total = group.Tasks.Count;
            int pct = total == 0 ? 0 : (int)Math.Round(100.0 * done / total);
            string meta = $"{done}/{total} done \u00B7 {pct}%";
            using var metaFont = AppFonts.Get(8.5f);
            var metaSize = TextRenderer.MeasureText(meta, metaFont);
            int metaX = w - metaSize.Width - 6;

            using var nameFont = AppFonts.Get(9f, FontStyle.Bold);
            Color nameColor = group.Project == null
                ? UiStyle.TextSecondary
                : UiStyle.ProjectTag;
            // Name gets everything left of the progress meta \u2014 ellipsized,
            // full text available via the hover tooltip.
            TextRenderer.DrawText(g, group.Label, nameFont,
                new Rectangle(4, y + 4, Math.Max(20, metaX - 14), 14),
                nameColor,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, meta, metaFont,
                new Rectangle(metaX, y + 5, metaSize.Width + 4, 13),
                UiStyle.TextSecondary,
                TextFormatFlags.Right | TextFormatFlags.NoPadding);
        }

        private void DrawTaskRow(Graphics g, Row row, int y, int w)
        {
            var t = row.Task!;
            bool done = IsDone(t.Status);
            int cy = y + (row.Height - 12) / 2;

            // ---- label column: key + priority dot + title ----
            // Key width is measured per row \u2014 keys are PREFIX+NNN and can
            // run well past 3 chars, so a fixed column clips them.
            using var keyFont = AppFonts.Get(9f, FontStyle.Bold);
            int keyW = Math.Min(110,
                TextRenderer.MeasureText(t.ShortKey, keyFont).Width + 4);
            TextRenderer.DrawText(g, t.ShortKey, keyFont,
                new Rectangle(4, cy - 1, keyW, 14), UiStyle.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            int dotX = 8 + keyW + 4;
            var dotColor = done ? UiStyle.StatusCompleted : PriorityColor(t.Priority);
            using (var brush = new SolidBrush(dotColor))
                g.FillEllipse(brush, dotX, cy - 1, 10, 10);

            var titleColor = done ? UiStyle.TextSecondary : UiStyle.TextPrimary;
            var titleRect = new Rectangle(dotX + 16, cy - 1, LabelCol - dotX - 22, 14);
            TextRenderer.DrawText(g, t.Title, AppFonts.Get(9.5f), titleRect,
                titleColor,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            if (done)
            {
                int lineY = cy + 5;
                using var pen = new Pen(UiStyle.TextSecondary, 1f);
                g.DrawLine(pen, titleRect.X, lineY,
                    Math.Min(titleRect.Right, titleRect.X + TextRenderer
                        .MeasureText(t.Title, AppFonts.Get(9.5f),
                            new Size(titleRect.Width, 0),
                            TextFormatFlags.EndEllipsis).Width), lineY);
            }

            // ---- bar ----
            DrawBar(g, t, cy, w);
        }

        private void DrawBar(Graphics g, TodoEntry t, int cy, int w)
        {
            var start = BarStart(t);
            var due = t.DueDate?.Date;
            bool done = IsDone(t.Status);
            var barColor = StatusColor(t.Status);
            if (done) barColor = Color.FromArgb(178, barColor); // spec opacity .7

            float startX = DateToX(start);
            float barTop = cy - BarHeight / 2;
            var plotRect = new RectangleF(PlotLeft, barTop, PlotWidth, BarHeight);

            if (due.HasValue)
            {
                float dueX = DateToX(due.Value);
                float barEnd = Math.Max(dueX, startX + 3);
                var barRect = RectangleF.Intersect(
                    new RectangleF(startX, barTop, barEnd - startX, BarHeight), plotRect);

                if (!barRect.IsEmpty)
                {
                    using var path = UiStyle.RoundedRectPath(
                        Rectangle.Round(barRect), 3);
                    using var brush = new SolidBrush(barColor);
                    g.FillPath(brush, path);
                }

                // Overdue tail: due -> today in critical (skipped when done).
                bool overdue = due.Value.Date < DateTime.Today && !done;
                if (overdue)
                {
                    float todayX = DateToX(DateTime.Today);
                    var tailRect = RectangleF.Intersect(
                        new RectangleF(dueX, barTop, Math.Max(0, todayX - dueX), BarHeight), plotRect);
                    if (!tailRect.IsEmpty)
                    {
                        using var path = UiStyle.RoundedRectPath(
                            Rectangle.Round(tailRect), 3);
                        using var brush = new SolidBrush(UiStyle.PriorityCritical);
                        g.FillPath(brush, path);
                    }
                }

                // \u25C7 due-date diamond at the bar's due end.
                DrawDiamond(g, Math.Min(dueX, PlotLeft + PlotWidth), cy, UiStyle.TextSecondary);
            }
            else
            {
                // No due date: small start stub so the task still marks a point.
                var stub = RectangleF.Intersect(
                    new RectangleF(startX, barTop, 8, BarHeight), plotRect);
                if (!stub.IsEmpty)
                {
                    using var path = UiStyle.RoundedRectPath(Rectangle.Round(stub), 3);
                    using var brush = new SolidBrush(Color.FromArgb(120, barColor));
                    g.FillPath(brush, path);
                }
            }
        }

        private static void DrawDiamond(Graphics g, float cx, float cy, Color color)
        {
            var pts = new[]
            {
                new PointF(cx, cy - 4), new PointF(cx + 4, cy),
                new PointF(cx, cy + 4), new PointF(cx - 4, cy)
            };
            using var pen = new Pen(color, 1f);
            g.DrawPolygon(pen, pts);
        }

        private void DrawDetailCard(Graphics g, Row row, int y, int w)
        {
            var t = row.Task!;
            int x = 44, cardW = Math.Max(120, w - 44 - 8);
            var card = new Rectangle(x, y + 3, cardW, row.Height - 6);

            using (var path = UiStyle.RoundedRectPath(card, 6))
            using (var brush = new SolidBrush(UiStyle.Background))
                g.FillPath(brush, path);
            using (var path = UiStyle.RoundedRectPath(
                new Rectangle(card.X, card.Y, card.Width - 1, card.Height - 1), 6))
            using (var pen = new Pen(UiStyle.Border))
                g.DrawPath(pen, path);
            // Left accent edge in the status color (spec border-left:2px).
            using (var accentPen = new Pen(StatusColor(t.Status), 2f))
                g.DrawLine(accentPen, card.X, card.Y + 6, card.X, card.Bottom - 6);

            var L = BuildDetailLayout(t, card.X, card.Y, card.Width);

            using var boldFont = AppFonts.Get(9.5f, FontStyle.Bold);
            using var textFont = AppFonts.Get(9.5f);
            using var chipFont = AppFonts.Get(8f, FontStyle.Bold);
            using var smallFont = AppFonts.Get(8.5f);

            // Line 1: **KEY** title \u2026 dates (right)
            TextRenderer.DrawText(g, t.ShortKey, boldFont,
                new Rectangle(L.KeyX, L.KeyY, L.KeyW, 14), UiStyle.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, t.Title, textFont,
                new Rectangle(L.TitleX, L.TitleY, L.TitleMaxW, 15), UiStyle.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, L.DatesText, smallFont,
                new Rectangle(L.DatesX, L.DatesY, L.DatesW + 4, 13), UiStyle.TextSecondary,
                TextFormatFlags.Right | TextFormatFlags.NoPadding);

            // Flow items (chips + tags), possibly wrapped to a second line.
            foreach (var (ix, iy, text, color, isChip) in L.Items)
            {
                if (isChip)
                {
                    var chipRect = new Rectangle(ix, iy, 0, 14);
                    var chipSize = TextRenderer.MeasureText(text, chipFont);
                    chipRect.Width = chipSize.Width + 12;
                    using (var path = UiStyle.RoundedRectPath(chipRect, 3))
                    using (var brush = new SolidBrush(color))
                        g.FillPath(brush, path);
                    TextRenderer.DrawText(g, text, chipFont, chipRect, UiStyle.TextPrimary,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                else
                {
                    TextRenderer.DrawText(g, text, smallFont, new Point(ix, iy + 1),
                        color, TextFormatFlags.NoPadding);
                }
            }

            // Description (up to L.DescLines wrapped lines at the real font
            // line height \u2014 11px guesses clip glyphs mid-character).
            if (L.DescLines > 0 && !string.IsNullOrWhiteSpace(t.Description))
            {
                TextRenderer.DrawText(g, t.Description!, smallFont,
                    new Rectangle(L.DescX, L.DescY, L.DescW, L.DescLines * L.LineH),
                    UiStyle.TextSecondary,
                    TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.Top | TextFormatFlags.NoPadding);
            }

            // Notes stack: bullet on the first wrapped line, continuation
            // lines align under the text; "+N earlier" has no bullet.
            if (L.NotesY >= 0)
            {
                using var notesHeaderFont = AppFonts.Get(8f, FontStyle.Bold);
                TextRenderer.DrawText(g, "NOTES", notesHeaderFont,
                    new Point(L.DescX, L.NotesY), UiStyle.TextSecondary,
                    TextFormatFlags.NoPadding);
                foreach (var block in L.Notes)
                {
                    for (int i = 0; i < block.Lines.Count; i++)
                    {
                        int ly = block.Y + i * L.LineH;
                        var lineRect = new Rectangle(L.DescX + 11, ly, L.DescW - 11, L.LineH);
                        if (block.IsMore)
                        {
                            TextRenderer.DrawText(g, block.Lines[i], smallFont,
                                new Rectangle(L.DescX, ly, L.DescW, L.LineH),
                                UiStyle.TextSecondary,
                                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                        }
                        else
                        {
                            if (i == 0)
                                TextRenderer.DrawText(g, "\u2022", smallFont,
                                    new Point(L.DescX, ly), UiStyle.TextSecondary,
                                    TextFormatFlags.NoPadding);
                            TextRenderer.DrawText(g, block.Lines[i], smallFont, lineRect,
                                UiStyle.TextSecondary,
                                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                        }
                    }
                }
            }

            // Meta line: open time / planned / notes + collapse hint.
            int openDays = Math.Max(0, (DateTime.Today - BarStart(t)).Days);
            string planned = t.DueDate.HasValue
                ? $"planned {(t.DueDate.Value - BarStart(t)).TotalHours:F0} h"
                : "no due date";
            int noteCount = _expandedNotes.Count;
            string meta = $"\u00B7 open {openDays} d \u00B7 {planned} \u00B7 {noteCount} note{(noteCount == 1 ? "" : "s")}";
            TextRenderer.DrawText(g, meta, smallFont,
                new Rectangle(L.DescX, L.MetaY, L.DescW / 2, 12), UiStyle.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.NoPadding);
            string hint = $"/SHOW {t.ShortKey} opens full detail \u00B7 click row to collapse";
            var hintSize = TextRenderer.MeasureText(hint, smallFont);
            TextRenderer.DrawText(g, hint, smallFont,
                new Rectangle(card.Right - hintSize.Width - 10, L.MetaY, hintSize.Width + 4, 12),
                UiStyle.TextSecondary,
                TextFormatFlags.Right | TextFormatFlags.NoPadding);
        }

        private void DrawLegend(Graphics g, Row row, int y, int w)
        {
            using var pen = new Pen(UiStyle.Divider);
            g.DrawLine(pen, 0, y, w, y);

            int x = 8;
            foreach (var (label, color) in new (string, Color)[]
            {
                ("In progress", UiStyle.StatusInProgress),
                ("Todo", UiStyle.StatusTodo),
                ("Review", UiStyle.StatusReview),
                ("Done", UiStyle.StatusCompleted),
                ("Overdue", UiStyle.PriorityCritical),
            })
            {
                using var brush = new SolidBrush(color);
                g.FillRectangle(brush, x, y + 8, 10, 8);
                using var font = AppFonts.Get(8.5f);
                TextRenderer.DrawText(g, label, font, new Point(x + 14, y + 6),
                    UiStyle.TextSecondary, TextFormatFlags.NoPadding);
                x += 14 + TextRenderer.MeasureText(label, font).Width + 14;
                if (x > w - 20) break;
            }
        }

        // ---------------------------------------------------------------
        // Interaction: scroll + click-to-expand
        // ---------------------------------------------------------------

        private void ClampScroll()
        {
            int max = Math.Max(0, _contentHeight - Math.Max(0, _canvas.Height - HeaderHeight));
            _scrollY = Math.Max(0, Math.Min(_scrollY, max));
        }

        private void OnCanvasMouseMove(object? sender, MouseEventArgs e)
        {
            // Tooltip for clipped text: full task info on task rows, the full
            // description on expanded detail cards, group progress on headers.
            string text = string.Empty;
            if (e.Y >= HeaderHeight)
            {
                int contentY = e.Y - HeaderHeight + _scrollY;
                var row = _rows.FirstOrDefault(r =>
                    contentY >= r.Y && contentY < r.Y + r.Height);
                switch (row?.Kind)
                {
                    case RowKind.Task when row.Task != null:
                    {
                        var t = row.Task;
                        text = $"{t.ShortKey} \u2014 {t.Title}\n" +
                            $"{t.Status} \u00B7 {t.Priority}" +
                            (string.IsNullOrEmpty(t.Project) ? "" : $" \u00B7 +{t.Project}") +
                            (t.DueDate.HasValue ? $"\nDue {t.DueDate.Value:MMM d}" : "");
                        break;
                    }
                    case RowKind.Detail when row.Task != null:
                        text = row.Task.Description ?? string.Empty;
                        break;
                    case RowKind.GroupHeader when row.Group != null:
                    {
                        var g = row.Group;
                        text = $"{g.Label}\n{g.DoneCount}/{g.Tasks.Count} done";
                        break;
                    }
                }
            }

            if (text != _tipText)
            {
                _tipText = text;
                _tip.SetToolTip(_canvas, text);
            }
        }

        private void OnCanvasClick(object? sender, MouseEventArgs e)
        {
            _canvas.Focus();
            if (e.Button != MouseButtons.Left) return;
            if (e.Y < HeaderHeight) return;

            int contentY = e.Y - HeaderHeight + _scrollY;
            foreach (var row in _rows)
            {
                if (contentY < row.Y || contentY >= row.Y + row.Height) continue;
                if (row.Kind == RowKind.Task && row.Task != null)
                {
                    string key = row.Task.ShortKey;
                    _expandedKey = _expandedKey.Equals(key, StringComparison.OrdinalIgnoreCase)
                        ? string.Empty
                        : key;
                    BuildRows();
                    ClampScroll();
                    _canvas.Invalidate();
                }
                return;
            }
        }
    }
}

