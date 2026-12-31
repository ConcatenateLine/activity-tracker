using System;

#nullable enable
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Notes tab sidebar: a TOPICS section with one chip per auto-classified
    /// topic (spec colors per topic) plus "All", and the explanatory footer
    /// hint pinned to the bottom of the rail. Selecting a chip raises
    /// <see cref="Changed"/>; <see cref="SelectedTopic"/> is null for "All".
    /// </summary>
    internal sealed class TopicFilterPanel : Panel, IResumeFilter
    {
        /// <summary>Canonical topic keys in spec chip order.</summary>
        public static readonly (string Key, string Label, Func<Color> Color)[] Topics =
        {
            ("deploy",  "#deploy",  () => UiStyle.ContextTag),
            ("review",  "#review",  () => UiStyle.ProjectTag),
            ("bug",     "#bug",     () => UiStyle.PriorityCritical),
            ("idea",    "#idea",    () => UiStyle.PriorityMedium),
            ("meeting", "#meeting", () => UiStyle.StatusInProgress),
        };

        /// <summary>Null = "All" (no topic filter).</summary>
        public string? SelectedTopic { get; private set; }

        public event Action? Changed;

        private readonly List<ChipButton> _chips = new();
        private readonly Dictionary<string, ChipButton> _chipByTopic = new();

        public TopicFilterPanel()
        {
            Width = 160;
            Height = 292;
            BackColor = Color.Transparent;

            var header = new SecondaryLabel
            {
                Text = "TOPICS",
                Font = AppFonts.Get(8f, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(0, 0),
                Size = new Size(Width, 12),
                BackColor = Color.Transparent
            };
            Controls.Add(header);

            // "All" chip first, then one chip per known topic.
            var allChip = new ChipButton("All");
            allChip.Margin = new Padding(0, 0, 5, 5);
            allChip.Clicked += _ => Select(null);
            _chips.Add(allChip);

            var wrap = new TopicFlowPanel
            {
                Location = new Point(0, 21), // header 12 + ~5px gap + margin-top:5
                Size = new Size(Width, 90),
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            wrap.Controls.Add(allChip);

            foreach (var (key, label, color) in Topics)
            {
                var chip = new ChipButton(label) { AccentText = color() };
                chip.Margin = new Padding(0, 0, 5, 5);
                var captured = key;
                chip.Clicked += _ => Select(captured);
                _chipByTopic[key] = chip;
                _chips.Add(chip);
                wrap.Controls.Add(chip);
            }
            Controls.Add(wrap);

            // Footer hint pinned to the rail bottom (spec: margin-top:auto).
            var hint = new SecondaryLabel
            {
                Text = "Topics classify notes automatically \u2014 click a chip to filter the list.",
                Font = AppFonts.Get(8.5f),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(2, Height - 46),
                Size = new Size(Width - 4, 44),
                BackColor = Color.Transparent
            };
            Controls.Add(hint);

            UiStyle.ThemeChanged += RetintChips;
            Disposed += (s, e) => UiStyle.ThemeChanged -= RetintChips;

            SyncChips();
        }

        private void RetintChips()
        {
            // Re-resolve topic colors so chips track the new theme.
            for (int i = 0; i < Topics.Length; i++)
                _chipByTopic[Topics[i].Key].AccentText = Topics[i].Color();
        }

        private void Select(string? topic)
        {
            if (SelectedTopic == topic) return;
            SelectedTopic = topic;
            SyncChips();
            Changed?.Invoke();
        }

        private void SyncChips()
        {
            // First chip is "All"; the rest map to Topics order.
            _chips[0].IsSelected = SelectedTopic == null;
            for (int i = 0; i < Topics.Length; i++)
                _chipByTopic[Topics[i].Key].IsSelected = SelectedTopic == Topics[i].Key;
        }

        /// <summary>Same transparency workaround as FilterPanel's flow.</summary>
        private sealed class TopicFlowPanel : FlowLayoutPanel
        {
            public TopicFlowPanel()
            {
                SetStyle(ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
            }
        }
    }
}
