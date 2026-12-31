using System;

#nullable enable
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Log tab sidebar per the page-04 spec: a TYPE section (All / Commands /
    /// Replies / Errors chips \u2014 Errors tinted PriorityCritical) and a DATE
    /// section with FROM/TO inputs only (no preset chips), plus the
    /// explanatory footer hint pinned to the rail bottom.
    /// </summary>
    internal sealed class LogFilterPanel : Panel, IResumeFilter
    {
        /// <summary>"All", "Commands", "Replies" or "Errors".</summary>
        public string SelectedType { get; private set; } = "All";

        public DateTime? DateFrom { get; private set; }
        public DateTime? DateTo { get; private set; }

        public event Action? Changed;

        private static readonly string[] Types = { "All", "Commands", "Replies", "Errors" };
        private static readonly string[] DatePresets = { "Today", "Yesterday", "7 days", "All" };
        private readonly List<ChipButton> _chips = new();
        private readonly List<ChipButton> _dateChips = new();
        private ChipButton _errorsChip = null!;
        private TextBox? _dateFromBox;
        private TextBox? _dateToBox;
        private bool _suppressDateSync;

        public LogFilterPanel()
        {
            Width = 160;
            BackColor = Color.Transparent;

            int y = 0;
            y = AddSectionHeader("TYPE", y);
            y = AddTypeChips(y);
            y += 8;
            y = AddDivider(y);
            y = AddSectionHeader("DATE", y);
            y = AddInputRow("FROM", "--/--/----", out _dateFromBox, y);
            y = AddInputRow("TO", "--/--/----", out _dateToBox, y);
            y = AddDateChips(y);

            // Footer hint pinned near the rail bottom (spec: margin-top:auto).
            // The panel must be tall enough or WinForms clips the child.
            const int panelHeight = 320;
            var hint = new SecondaryLabel
            {
                Text = "Every command run in the Tasks window is logged here as a chat exchange \u2014 bubble = your command, row = the reply.",
                Font = AppFonts.Get(8.5f),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(2, panelHeight - 56),
                Size = new Size(Width - 4, 54),
                BackColor = Color.Transparent
            };
            Controls.Add(hint);

            Height = panelHeight;

            _dateFromBox!.TextChanged += (s, e) => OnManualDateEdit();
            _dateToBox!.TextChanged += (s, e) => OnManualDateEdit();

            UiStyle.ThemeChanged += RetintChips;
            Disposed += (s, e) => UiStyle.ThemeChanged -= RetintChips;
        }

        private void RetintChips()
        {
            _errorsChip.AccentText = UiStyle.PriorityCritical;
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
            return y + 14; // 1px line + spec margin (10px top / 2px bottom rhythm)
        }

        private int AddTypeChips(int y)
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

            foreach (var type in Types)
            {
                var chip = new ChipButton(type);
                // Spec: only the Errors chip carries the critical tint.
                if (type == "Errors")
                    chip.AccentText = UiStyle.PriorityCritical;
                chip.Margin = new Padding(0, 0, 5, 5);
                var captured = type;
                chip.Clicked += _ => SelectType(captured);
                _chips.Add(chip);
                if (type == "Errors") _errorsChip = chip;
                flow.Controls.Add(chip);
            }

            Controls.Add(flow);
            SyncChips();
            return y + 49; // chips block height
        }

        private int AddInputRow(string caption, string placeholder, out TextBox box, int y)
        {
            var label = new SecondaryLabel
            {
                Text = caption,
                Font = AppFonts.Get(8f),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(0, y + 5),
                Size = new Size(24, 12),
                BackColor = Color.Transparent
            };
            Controls.Add(label);

            var input = new RoundedInput(
                altBackground: false, radius: 6, fontSize: 9f,
                placeholder: placeholder);
            input.Location = new Point(30, y);
            input.Size = new Size(Width - 30, 24);
            input.Box.Text = placeholder;
            input.Box.GotFocus += (s, e) =>
            {
                if (input.Box.Text == placeholder)
                {
                    input.Box.Text = string.Empty;
                    input.Box.ForeColor = UiStyle.TextPrimary;
                }
            };
            input.Box.LostFocus += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(input.Box.Text))
                {
                    input.Box.Text = placeholder;
                    input.Box.ForeColor = UiStyle.TextSecondary;
                }
            };
            Controls.Add(input);
            box = input.Box;
            return y + 27;
        }

        private int AddDateChips(int y)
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

            foreach (var preset in DatePresets)
            {
                var chip = new ChipButton(preset);
                chip.Margin = new Padding(0, 0, 5, 5);
                var captured = preset;
                chip.Clicked += _ => OnDateChip(captured);
                _dateChips.Add(chip);
                flow.Controls.Add(chip);
            }

            Controls.Add(flow);
            SyncDateChips("All");
            return y + 49;
        }

        private void OnDateChip(string preset)
        {
            var today = DateTime.Today;
            switch (preset)
            {
                case "Today":
                    DateFrom = today;
                    DateTo = today;
                    break;
                case "Yesterday":
                    DateFrom = today.AddDays(-1);
                    DateTo = today.AddDays(-1);
                    break;
                case "7 days":
                    DateFrom = today.AddDays(-6);
                    DateTo = today;
                    break;
                default: // All
                    DateFrom = null;
                    DateTo = null;
                    break;
            }

            SyncDateInputs();
            SyncDateChips(preset);
            Changed?.Invoke();
        }

        private void SyncDateInputs()
        {
            _suppressDateSync = true;
            SetInputDate(_dateFromBox!, DateFrom);
            SetInputDate(_dateToBox!, DateTo);
            _suppressDateSync = false;
        }

        private static void SetInputDate(TextBox box, DateTime? value)
        {
            if (value == null)
            {
                box.Text = "--/--/----";
                box.ForeColor = UiStyle.TextSecondary;
            }
            else
            {
                box.Text = value.Value.ToString("MMM d", CultureInfo.InvariantCulture);
                box.ForeColor = UiStyle.TextPrimary;
            }
        }

        private void SyncDateChips(string? selected)
        {
            foreach (var chip in _dateChips)
                chip.IsSelected = chip.ChipText == selected;
        }

        private void SelectType(string type)
        {
            if (SelectedType == type) return;
            SelectedType = type;
            SyncChips();
            Changed?.Invoke();
        }

        private void SyncChips()
        {
            foreach (var chip in _chips)
                chip.IsSelected = chip.ChipText == SelectedType;
        }

        private void OnManualDateEdit()
        {
            if (_suppressDateSync) return;

            // Manual edits clear the preset selection, like FilterPanel.
            SyncDateChips(null);
            DateFrom = FilterPanel.ParseDateInput(_dateFromBox!.Text);
            DateTo = FilterPanel.ParseDateInput(_dateToBox!.Text);
            Changed?.Invoke();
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
