using System;

#nullable enable
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace ActivityTracker.UI.Resume
{
    /// <summary>Anything a tab sidebar can show as its filter section.</summary>
    internal interface IResumeFilter
    {
        event Action? Changed;
    }

    /// <summary>
    /// Sidebar filter block shared by the Activities and Copies tabs: a DATE
    /// section (FROM/TO inputs + Today/Yesterday/7 days/All chips) and a TIME
    /// section (FROM/TO inputs + Any time/AM/PM chips). State is exposed as
    /// nullable bounds; surfaces apply them in <see cref="Changed"/> handlers.
    /// </summary>
    internal sealed class FilterPanel : Panel, IResumeFilter
    {
        public DateTime? DateFrom { get; private set; }
        public DateTime? DateTo { get; private set; }
        public TimeSpan? TimeFrom { get; private set; }
        public TimeSpan? TimeTo { get; private set; }

        /// <summary>"All", "Today", "Yesterday", "7 days" or "Custom".</summary>
        public string DatePreset { get; private set; } = "All";

        /// <summary>"Any time", "AM", "PM" or "Custom".</summary>
        public string TimePreset { get; private set; } = "Any time";

        public event Action? Changed;

        private readonly List<ChipButton> _dateChips = new();
        private readonly List<ChipButton> _timeChips = new();
        private TextBox? _dateFromBox;
        private TextBox? _dateToBox;
        private TextBox? _timeFromBox;
        private TextBox? _timeToBox;
        private bool _suppressChipSync;

        private static readonly string[] DatePresets = { "Today", "Yesterday", "7 days", "All" };
        private static readonly string[] TimePresets = { "Any time", "AM", "PM" };

        public FilterPanel()
        {
            Width = 160;
            BackColor = Color.Transparent;

            int y = 0;
            y = AddSectionHeader("DATE", y);
            y = AddInputRow("FROM", "--/--/----", out _dateFromBox, y);
            y = AddInputRow("TO", "--/--/----", out _dateToBox, y);
            y = AddChipRow(DatePresets, _dateChips, OnDateChip, y, 50);
            y += 8;
            y = AddDivider(y);
            y = AddSectionHeader("TIME", y);
            y = AddInputRow("FROM", "--:--", out _timeFromBox, y);
            y = AddInputRow("TO", "--:--", out _timeToBox, y);
            y = AddChipRow(TimePresets, _timeChips, OnTimeChip, y, 50);

            Height = y + 4;

            WireInputs();
            // Show the neutral presets' selected (accent) state on open.
            SyncChips(_dateChips, DatePreset);
            SyncChips(_timeChips, TimePreset);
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
            var line = new DividerLine
            {
                Location = new Point(0, y),
                Size = new Size(Width, 1)
            };
            Controls.Add(line);
            return y + 4; // 1px line + ~3px breathing room (spec mb-2)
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
            input.Location = new Point(30, y); // label 24px + 6px gap (spec)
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
            return y + 27; // 24px input + ~3px gap
        }

        private int AddChipRow(string[] presets, List<ChipButton> chips, Action<string> onSelect, int y, int height)
        {
            // Spec: chips sit 5px below the inputs and wrap inside the rail.
            var flow = new TransparentFlowPanel
            {
                Location = new Point(0, y + 5),
                Size = new Size(Width, height - 5),
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            foreach (var preset in presets)
            {
                var chip = new ChipButton(preset);
                chip.Margin = new Padding(0, 0, 5, 5);
                var captured = preset;
                chip.Clicked += _ => onSelect(captured);
                chips.Add(chip);
                flow.Controls.Add(chip);
            }

            Controls.Add(flow);
            return y + height;
        }

        private void WireInputs()
        {
            _dateFromBox!.TextChanged += (s, e) => OnManualDateEdit();
            _dateToBox!.TextChanged += (s, e) => OnManualDateEdit();
            _timeFromBox!.TextChanged += (s, e) => OnManualTimeEdit();
            _timeToBox!.TextChanged += (s, e) => OnManualTimeEdit();
        }

        private void OnDateChip(string preset)
        {
            DatePreset = preset;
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
            SyncChips(_dateChips, preset);
            RaiseChanged();
        }

        private void OnTimeChip(string preset)
        {
            TimePreset = preset;

            switch (preset)
            {
                case "AM":
                    TimeFrom = TimeSpan.Zero;
                    TimeTo = new TimeSpan(11, 59, 59);
                    break;
                case "PM":
                    TimeFrom = new TimeSpan(12, 0, 0);
                    TimeTo = new TimeSpan(23, 59, 59);
                    break;
                default: // Any time
                    TimeFrom = null;
                    TimeTo = null;
                    break;
            }

            SyncTimeInputs();
            SyncChips(_timeChips, preset);
            RaiseChanged();
        }

        private void OnManualDateEdit()
        {
            if (_suppressChipSync) return;

            DatePreset = "Custom";
            SyncChips(_dateChips, null);

            DateFrom = ParseDateInput(_dateFromBox!.Text);
            DateTo = ParseDateInput(_dateToBox!.Text);
            RaiseChanged();
        }

        private void OnManualTimeEdit()
        {
            if (_suppressChipSync) return;

            TimePreset = "Custom";
            SyncChips(_timeChips, null);

            TimeFrom = ParseTimeInput(_timeFromBox!.Text);
            TimeTo = ParseTimeInput(_timeToBox!.Text);
            RaiseChanged();
        }

        private void SyncDateInputs()
        {
            _suppressChipSync = true;
            SetInputDate(_dateFromBox!, DateFrom);
            SetInputDate(_dateToBox!, DateTo);
            _suppressChipSync = false;
        }

        private void SyncTimeInputs()
        {
            _suppressChipSync = true;
            SetInputTime(_timeFromBox!, TimeFrom);
            SetInputTime(_timeToBox!, TimeTo);
            _suppressChipSync = false;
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

        private static void SetInputTime(TextBox box, TimeSpan? value)
        {
            if (value == null)
            {
                box.Text = "--:--";
                box.ForeColor = UiStyle.TextSecondary;
            }
            else
            {
                box.Text = value.Value.ToString(@"hh\:mm");
                box.ForeColor = UiStyle.TextPrimary;
            }
        }

        private static void SyncChips(List<ChipButton> chips, string? selected)
        {
            foreach (var chip in chips)
                chip.IsSelected = chip.ChipText == selected;
        }

        private void RaiseChanged() => Changed?.Invoke();

        internal static DateTime? ParseDateInput(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text == "--/--/----") return null;

            var formats = new[]
            {
                "MMM d", "MMM d yyyy", "MMMM d", "M/d/yyyy", "M/d", "yyyy-MM-dd", "d MMM"
            };

            if (DateTime.TryParseExact(
                    text.Trim(), formats, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var exact))
            {
                return exact.Date;
            }

            // Lenient fallback: "Dec 26" style without year already covered;
            // try general parse assuming current culture.
            if (DateTime.TryParse(text.Trim(), CultureInfo.CurrentCulture,
                    DateTimeStyles.None, out var parsed))
            {
                return parsed.Date;
            }

            return null;
        }

        private static TimeSpan? ParseTimeInput(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text == "--:--") return null;

            var formats = new[] { @"hh\:mm", @"h\:mm", @"HH\:mm", @"H\:mm" };
            if (TimeSpan.TryParseExact(text.Trim(), formats, CultureInfo.InvariantCulture, out var ts))
                return ts;

            if (TimeSpan.TryParse(text.Trim(), CultureInfo.InvariantCulture, out var loose))
                return loose;

            return null;
        }

        /// <summary>
        /// 1px divider that paints UiStyle.Divider at render time so it tracks
        /// theme changes without a retint pass. Fills its whole bounds, so it
        /// works horizontally (height 1) or vertically (width 1).
        /// </summary>
        internal sealed class DividerLine : Panel
        {
            public DividerLine()
            {
                BackColor = Color.Transparent;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                using var brush = new SolidBrush(UiStyle.Divider);
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
        }

        /// <summary>
        /// FlowLayoutPanel is a ScrollableControl, which lacks
        /// SupportsTransparentBackColor \u2014 opting in lets the chip wrap show
        /// the sidebar's card color through instead of throwing.
        /// </summary>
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
