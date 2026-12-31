using System;

#nullable enable
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Projects tab sidebar per the page-04 spec: a RANGE section
    /// (This week / 2 weeks / Month / All \u2014 single select, "2 weeks" default)
    /// and a STATUS section of multi-toggle chips (In progress / Todo / Done)
    /// whose selected fill is the matching status color, plus the legend
    /// footer hint pinned to the rail bottom.
    /// </summary>
    internal sealed class ProjectsFilterPanel : Panel, IResumeFilter
    {
        /// <summary>"This week", "2 weeks", "Month" or "All".</summary>
        public string SelectedRange { get; private set; } = "2 weeks";

        /// <summary>Status groups currently enabled (multi-toggle).</summary>
        public HashSet<string> EnabledStatuses => _enabled;

        public event Action? Changed;

        private static readonly string[] Ranges = { "This week", "2 weeks", "Month", "All" };

        /// <summary>Chip label -> DB statuses it enables.</summary>
        private static readonly (string Label, string[] Statuses, Func<Color> Fill)[] StatusGroups =
        {
            ("In progress", new[] { "InProgress", "Review" }, () => UiStyle.StatusInProgress),
            ("Todo",        new[] { "Todo" },                () => UiStyle.StatusTodo),
            ("Done",        new[] { "Completed", "Archived" }, () => UiStyle.StatusCompleted),
        };

        private readonly List<ChipButton> _rangeChips = new();
        private readonly Dictionary<string, ChipButton> _statusChips = new();
        private readonly HashSet<string> _enabled = new(StringComparer.OrdinalIgnoreCase)
        {
            "InProgress", "Review", "Todo", "Completed", "Archived"
        };

        public ProjectsFilterPanel()
        {
            Width = 160;
            BackColor = Color.Transparent;

            int y = 0;
            y = AddSectionHeader("RANGE", y);
            y = AddRangeChips(y);
            y += 8;
            y = AddDivider(y);
            y = AddSectionHeader("STATUS", y);
            y = AddStatusChips(y);

            // Footer hint pinned near the rail bottom (spec: margin-top:auto).
            const int panelHeight = 320;
            var hint = new SecondaryLabel
            {
                Text = "bar = start \u2192 due\n\u2502 = today \u00B7 \u25C7 = due date",
                Font = AppFonts.Get(8f),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(2, panelHeight - 40),
                Size = new Size(Width - 4, 38),
                BackColor = Color.Transparent
            };
            Controls.Add(hint);

            Height = panelHeight;

            UiStyle.ThemeChanged += RetintChips;
            Disposed += (s, e) => UiStyle.ThemeChanged -= RetintChips;
        }

        private int AddSectionHeader(string text, int y)
        {
            var label = new SecondaryLabel
            {
                Text = text,
                Font = AppFonts.Get(8f, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(0, y),
                Size = new Size(Width, 12),
                BackColor = Color.Transparent
            };
            Controls.Add(label);
            return y + 16;
        }

        private int AddDivider(int y)
        {
            var line = new FilterPanel.DividerLine
            {
                Location = new Point(0, y),
                Size = new Size(Width, 1)
            };
            Controls.Add(line);
            return y + 14;
        }

        private int AddRangeChips(int y)
        {
            var flow = new TransparentFlowPanel
            {
                Location = new Point(0, y + 5),
                Size = new Size(Width, 44),
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            foreach (var range in Ranges)
            {
                var chip = new ChipButton(range);
                chip.Margin = new Padding(0, 0, 5, 5);
                var captured = range;
                chip.Clicked += _ => SelectRange(captured);
                _rangeChips.Add(chip);
                flow.Controls.Add(chip);
            }

            Controls.Add(flow);
            SyncRangeChips();
            return y + 49;
        }

        private int AddStatusChips(int y)
        {
            var flow = new TransparentFlowPanel
            {
                Location = new Point(0, y + 5),
                Size = new Size(Width, 44),
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            foreach (var (label, _, fill) in StatusGroups)
            {
                var chip = new ChipButton(label)
                {
                    SelectedFill = fill(),
                    SelectedText = UiStyle.TextPrimary
                };
                chip.Margin = new Padding(0, 0, 5, 5);
                chip.IsSelected = true;
                var captured = label;
                chip.Clicked += _ => ToggleStatus(captured);
                _statusChips[label] = chip;
                flow.Controls.Add(chip);
            }

            Controls.Add(flow);
            return y + 49;
        }

        private void SelectRange(string range)
        {
            if (SelectedRange == range) return;
            SelectedRange = range;
            SyncRangeChips();
            Changed?.Invoke();
        }

        private void ToggleStatus(string label)
        {
            var group = StatusGroups.First(g => g.Label == label);
            bool anyEnabled = group.Statuses.Any(s => _enabled.Contains(s));

            if (anyEnabled)
                foreach (var s in group.Statuses) _enabled.Remove(s);
            else
                foreach (var s in group.Statuses) _enabled.Add(s);

            _statusChips[label].IsSelected = !anyEnabled;
            Changed?.Invoke();
        }

        private void SyncRangeChips()
        {
            foreach (var chip in _rangeChips)
                chip.IsSelected = chip.ChipText == SelectedRange;
        }

        private void RetintChips()
        {
            foreach (var (label, _, fill) in StatusGroups)
                _statusChips[label].SelectedFill = fill();
        }

        /// <summary>Same transparency workaround as FilterPanel's flow.</summary>
        private sealed class TransparentFlowPanel : FlowLayoutPanel
        {
            public TransparentFlowPanel()
            {
                SetStyle(ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
            }
        }
    }
}
