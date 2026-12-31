using System;

#nullable enable
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using ActivityTracker.Database;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Notes tab: master-detail layout per the page-04 spec. Left = 238px
    /// card list (rounded note previews + "Today 14:32 \u00B7 #topic" meta),
    /// right = detail pane with NOTE DETAIL header, derived title, meta line
    /// and a rendered-markdown body. Sidebar TOPICS chips filter by the
    /// auto-classified topic; search matches title + body; the pager slices
    /// the filtered list; double-click copies the raw markdown.
    ///
    /// The Notes table has no title/topic columns, so the title is derived
    /// from the first content line; tags come from #hashtags in the text
    /// (falling back to the keyword classifier) and the source column
    /// records how the note was captured ("hotkey N", "tray menu").
    /// </summary>
    internal sealed class NotesSurface : ResumeSurface
    {
        private sealed class NoteItem
        {
            public DateTime Timestamp;
            public string Raw = string.Empty;
            public string Title = string.Empty;
            public string Preview = string.Empty;
            /// <summary>Display tags: #hashtags found in the text, else the classified topic.</summary>
            public List<string> Tags = new();
            /// <summary>Every topic the note matches for sidebar filtering.</summary>
            public HashSet<string> FilterTopics = new(StringComparer.OrdinalIgnoreCase);
            public string Source = string.Empty;
        }

        private const int FetchLimit = 400;
        private const int PageSize = 15;
        private const int ListWidth = 238;
        private const int SplitGap = 10;
        private const int CardPadX = 9;
        private const int CardPadY = 7;
        private const int CardGap = 6;
        private const int MaxPreviewLines = 2;
        private const int MetaGap = 3;

        // Line advance for the 10px preview font (measured with NoPadding to
        // match draw flags, so item height and rendered text stay in sync).
        private static int PreviewFontHeight =>
            TextRenderer.MeasureText("Ag", AppFonts.Get(10f), new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding).Height;

        // Meta line uses 8px font; measure with same NoPadding flags as draw.
        private static int MetaFontHeight =>
            TextRenderer.MeasureText("Ag", AppFonts.Get(8f), new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding).Height;

        private readonly List<NoteItem> _all = new();
        private readonly List<NoteItem> _filtered = new();
        private readonly BufferedListBox _list;
        private readonly Panel _listPanel;
        private readonly Panel _detailPanel;
        private readonly MarkdownView _markdown;
        private readonly Label _detailTitle;
        private readonly SecondaryLabel _detailMeta;
        private readonly Panel _detailTags;
        private readonly AccentLabel _copyAction;
        private readonly ToolTip _rawTip;
        private readonly Label _collapseBtn;
        private readonly Label _expandBtn;
        private bool _detailCollapsed;
        private List<Control> _detailChrome = new();
        private System.Windows.Forms.Timer? _flashTimer;
        private System.Windows.Forms.Timer? _paneAnimTimer;
        private double _paneSplit = 1.0; // 1 = expanded, 0 = collapsed
        private double _paneSplitFrom;
        private double _paneSplitTo;
        private DateTime _paneAnimStarted;
        private bool _suppressSelectionChanged;

        public NotesSurface(SQLiteDatabase database)
            : base(chrome: true, searchPlaceholder: "\u2315 Search notes\u2026")
        {
            // Split-pane tabs draw their own surfaces - the shared card
            // chrome stays off.
            Surface.BackColor = Color.Transparent;
            _drawSurfaceChrome = false;

            foreach (var note in database.GetRecentNotes(FetchLimit))
            {
                var raw = note.Text ?? string.Empty;
                var classified = NoteTopics.Classify(raw);
                var tags = ExtractTags(raw);
                if (tags.Count == 0 && classified.Length > 0)
                    tags.Add(classified);

                var filterTopics = new HashSet<string>(tags, StringComparer.OrdinalIgnoreCase);
                if (classified.Length > 0)
                    filterTopics.Add(classified);

                _all.Add(new NoteItem
                {
                    Timestamp = note.Timestamp,
                    Raw = raw,
                    Title = DeriveTitle(raw),
                    Preview = CollapsePreview(raw),
                    Tags = tags,
                    FilterTopics = filterTopics,
                    Source = note.Source ?? string.Empty
                });
            }
            _all.Sort((a, b) => b.Timestamp.CompareTo(a.Timestamp));

            // ---- left: note card list ----
            _listPanel = new Panel
            {
                BackColor = UiStyle.BackgroundAlt
            };
            EnableDoubleBuffer(_listPanel);
            UiStyle.ApplyRoundedRegion(_listPanel, 8);
            _listPanel.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var pen = new Pen(UiStyle.Border, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, _listPanel.Width - 1, _listPanel.Height - 1), 8);
                e.Graphics.DrawPath(pen, path);
            };

            _list = new BufferedListBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = UiStyle.BackgroundAlt,
                ForeColor = UiStyle.TextPrimary,
                Font = AppFonts.Get(10f),
                IntegralHeight = false,
                DrawMode = DrawMode.OwnerDrawVariable,
                SelectionMode = SelectionMode.One,
                HorizontalScrollbar = false
            };
            EnableDoubleBuffer(_list);
            _list.MeasureItem += OnMeasureItem;
            _list.DrawItem += OnDrawItem;
            _list.DoubleClick += (s, e) => CopySelected();
            _list.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressSelectionChanged) return;
                // Picking a note while the detail pane is collapsed reopens it.
                if (_detailCollapsed) SetDetailCollapsed(false);
                ShowSelectedNote();
            };

            void LayoutList()
            {
                _list.SetBounds(6, 6,
                    Math.Max(10, _listPanel.Width - 12),
                    Math.Max(10, _listPanel.Height - 12));
            }
            _listPanel.Resize += (s, e) => LayoutList();
            LayoutList();
            _listPanel.Controls.Add(_list);

            // ---- right: detail pane ----
            _detailPanel = new Panel
            {
                BackColor = UiStyle.BackgroundAlt
            };
            EnableDoubleBuffer(_detailPanel);
            UiStyle.ApplyRoundedRegion(_detailPanel, 8);
            _detailPanel.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var pen = new Pen(UiStyle.Border, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, _detailPanel.Width - 1, _detailPanel.Height - 1), 8);
                e.Graphics.DrawPath(pen, path);
            };

            var detailHeader = new SecondaryLabel
            {
                Text = "NOTE DETAIL",
                Font = AppFonts.Get(9f, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(14, 12),
                Size = new Size(200, 14),
                BackColor = Color.Transparent
            };
            _detailPanel.Controls.Add(detailHeader);

            _copyAction = new AccentLabel
            {
                Text = "Copy",
                Font = AppFonts.Get(10f),
                ForeColor = UiStyle.Accent,
                TextAlign = ContentAlignment.MiddleRight,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _copyAction.Click += (s, e) => CopySelected();
            _detailPanel.Controls.Add(_copyAction);

            _detailTitle = new Label
            {
                Font = AppFonts.Get(12f, FontStyle.Bold),
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(14, 32),
                Size = new Size(10, 18),
                AutoSize = false,
                BackColor = Color.Transparent
            };
            _detailPanel.Controls.Add(_detailTitle);

            _detailMeta = new SecondaryLabel
            {
                Font = AppFonts.Get(9f),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(14, 52),
                Size = new Size(10, 14),
                AutoSize = false,
                BackColor = Color.Transparent
            };
            _detailPanel.Controls.Add(_detailMeta);

            _detailTags = new Panel
            {
                BackColor = Color.Transparent,
                Location = new Point(14, 56),
                Size = new Size(10, 14)
            };
            _detailPanel.Controls.Add(_detailTags);

            _markdown = new MarkdownView
            {
                Location = new Point(10, 74)
            };
            _detailPanel.Controls.Add(_markdown);

            // Footer hint pinned to the detail pane bottom with a top border.
            var footer = new Panel
            {
                Height = 26,
                BackColor = Color.Transparent,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            var footerLine = new FilterPanel.DividerLine
            {
                Dock = DockStyle.Top,
                Height = 1
            };
            var footerText = new SecondaryLabel
            {
                Text = "Rendered markdown \u00B7 raw source on hover \u00B7 Copy copies raw text",
                Font = AppFonts.Get(8.5f),
                ForeColor = UiStyle.TextSecondary,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            footer.Controls.Add(footerText);
            footer.Controls.Add(footerLine);
            _detailPanel.Controls.Add(footer);

            // Collapse/expand rail: \u00C2\u00AB collapses the detail pane to a slim
            // strip so the card list can use the full width.
            _collapseBtn = new SecondaryLabel
            {
                Text = "\u2039",
                Font = AppFonts.Get(11f, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _collapseBtn.Click += (s, e) => SetDetailCollapsed(true);
            _detailPanel.Controls.Add(_collapseBtn);

            _expandBtn = new SecondaryLabel
            {
                Text = "\u203A",
                Font = AppFonts.Get(11f, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent,
                Visible = false
            };
            _expandBtn.Click += (s, e) => SetDetailCollapsed(false);
            _detailPanel.Controls.Add(_expandBtn);

            // Everything except the rail buttons hides when collapsed.
            _detailChrome = new List<Control>
            {
                detailHeader, _copyAction, _detailTitle, _detailMeta,
                _detailTags, _markdown, footer
            };

            _rawTip = new ToolTip();

            // Spec header row shows the search box + item count.
            CountLabel.Visible = true;
            ActionLabel.Visible = false;

            Pager.SetHint("filter by topic \u00B7 select a note to read it in full \u00B7 double-click copies");

            Surface.Controls.Add(_listPanel);
            Surface.Controls.Add(_detailPanel);
            Surface.Resize += (s, e) => LayoutPanes();
            LayoutPanes();

            // Pane BackColors aren't covered by RetintTree's Panel case.
            UiStyle.ThemeChanged += RetintPanes;
            Disposed += (s, e) =>
            {
                UiStyle.ThemeChanged -= RetintPanes;
                _paneAnimTimer?.Stop();
                _paneAnimTimer?.Dispose();
                _paneAnimTimer = null;
            };

            RefreshContent();
        }

        private void RetintPanes()
        {
            _listPanel.BackColor = UiStyle.BackgroundAlt;
            _detailPanel.BackColor = UiStyle.BackgroundAlt;
        }

        private bool _drawSurfaceChrome = true;

        protected override bool DrawSurfaceChrome => _drawSurfaceChrome;

        // ---------------------------------------------------------------
        // Topic classification + title derivation (no DB columns exist)
        // ---------------------------------------------------------------

        private static class NoteTopics
        {
            private static readonly (string Key, string[] Words)[] Rules =
            {
                ("deploy",  new[] { "deploy", "release", "prod", "production", "pipeline", "k8s", "kubernetes", "server", "host", "dns", "ssl", "certificate", "ssh", "credential", "secret", "rotate", "key" }),
                ("review",  new[] { "review", "pull request", "feedback", "approve", "merge", "code review" } ),
                ("bug",     new[] { "bug", "fix", "broken", "crash", "error", "fail", "flaky", "regression", "hotfix", "issue", "defect", "exception" }),
                ("idea",    new[] { "idea", "maybe", "consider", "what if", "brainstorm", "someday", "wonder", "could we", "proposal", "suggestion" }),
                ("meeting", new[] { "meeting", "standup", "sync", "call", "discuss", "agenda", "retro", "weekly", "attendees" }),
            };

            public static string Classify(string raw)
            {
                var text = " " + (raw ?? string.Empty).ToLowerInvariant() + " ";
                string best = string.Empty;
                int bestScore = 0;

                foreach (var (key, words) in Rules)
                {
                    int score = 0;
                    foreach (var word in words)
                    {
                        // Word-ish match: bounded by non-letters.
                        if (Regex.IsMatch(text, $@"(?<![a-z]){Regex.Escape(word)}(?![a-z])"))
                            score++;
                    }
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = key;
                    }
                }

                return best;
            }

            public static Color ColorFor(string topic)
            {
                foreach (var (key, _, color) in TopicFilterPanel.Topics)
                    if (key == topic) return color();
                // Unknown #hashtags still render as context tags (spec meta).
                return UiStyle.ContextTag;
            }
        }

        private static readonly Regex HashTagRegex =
            new(@"#([A-Za-z][\w-]*)", RegexOptions.Compiled);

        /// <summary>#hashtags written in the note (spec meta shows several tags).</summary>
        private static List<string> ExtractTags(string raw)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var tags = new List<string>();
            foreach (Match m in HashTagRegex.Matches(raw ?? string.Empty))
            {
                var tag = m.Groups[1].Value.ToLowerInvariant();
                if (seen.Add(tag))
                    tags.Add(tag);
                if (tags.Count >= 4) break;
            }
            return tags;
        }

        private static string DeriveTitle(string raw)
        {
            foreach (var rawLine in (raw ?? string.Empty).Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0) continue;

                // Strip leading markdown block markers.
                line = Regex.Replace(line, @"^\s*[#>\-\*\+]+\s*", string.Empty);
                line = Regex.Replace(line, @"^\d+[.)]\s+", string.Empty);
                // Strip inline markers for a clean title.
                line = line.Replace("**", "").Replace("__", "").Replace("`", "");
                line = line.Trim();
                if (line.Length == 0) continue;

                const int max = 60;
                return line.Length > max ? line.Substring(0, max).TrimEnd() + "\u00E2\u20AC\u00A6" : line;
            }
            return "(empty note)";
        }

        private static string CollapsePreview(string raw)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var rawLine in (raw ?? string.Empty).Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0) continue;

                // Strip block markers so cards read like prose.
                line = Regex.Replace(line, @"^\s*[#>\-\*\+]+\s*", string.Empty);
                line = Regex.Replace(line, @"^\d+[.)]\s+", string.Empty);
                // Strip inline markers: **bold**, `code`, *em*, ~~strike~~.
                line = Regex.Replace(line, @"(\*\*|__|~~|`+|\*|_)", string.Empty);
                line = line.Trim();
                if (line.Length == 0) continue;

                if (sb.Length > 0) sb.Append(' ');
                sb.Append(line);
            }

            string collapsed = sb.ToString();
            const int max = 160;
            return collapsed.Length > max ? collapsed.Substring(0, max) + "\u00E2\u20AC\u00A6" : collapsed;
        }

        private static string FormatStamp(DateTime t)
        {
            string day = t.Date == DateTime.Today ? "Today"
                : t.Date == DateTime.Today.AddDays(-1) ? "Yesterday"
                : t.ToString("ddd, MMM d");
            return $"{day} {t:HH:mm}";
        }

        private static string FormatStampFull(DateTime t)
        {
            string day = t.Date == DateTime.Today ? "Today"
                : t.Date == DateTime.Today.AddDays(-1) ? "Yesterday"
                : t.ToString("ddd, MMM d");
            return $"{day} {t:HH:mm:ss}";
        }

        // ---------------------------------------------------------------
        // Layout
        // ---------------------------------------------------------------

        private const int RailWidth = 44;

        private void SetDetailCollapsed(bool collapsed)
        {
            if (_detailCollapsed == collapsed) return;
            _detailCollapsed = collapsed;

            if (collapsed)
            {
                foreach (var c in _detailChrome) c.Visible = false;
                _collapseBtn.Visible = false;
                _expandBtn.Visible = true;
            }
            else
            {
                // Show content as the panel slides open.
                foreach (var c in _detailChrome) c.Visible = true;
                _collapseBtn.Visible = true;
                _expandBtn.Visible = false;
            }

            StartPaneAnimation(collapsed ? 0.0 : 1.0);
        }

        private void StartPaneAnimation(double target)
        {
            _paneAnimTimer?.Stop();
            _paneAnimTimer?.Dispose();
            _paneSplitFrom = _paneSplit;
            _paneSplitTo = target;
            _paneAnimStarted = DateTime.UtcNow;

            _paneAnimTimer = new System.Windows.Forms.Timer { Interval = 15 };
            _paneAnimTimer.Tick += (s, e) =>
            {
                if (IsDisposed) { _paneAnimTimer?.Stop(); return; }
                double t = (DateTime.UtcNow - _paneAnimStarted).TotalMilliseconds / 180.0;
                if (t >= 1.0)
                {
                    _paneSplit = _paneSplitTo;
                    _paneAnimTimer?.Stop();
                    _paneAnimTimer?.Dispose();
                    _paneAnimTimer = null;
                    LayoutPanes();
                    RemeasureList();
                    return;
                }

                // Ease out cubic
                double ease = 1 - Math.Pow(1 - t, 3);
                _paneSplit = _paneSplitFrom + (_paneSplitTo - _paneSplitFrom) * ease;
                LayoutPanes();
            };
            _paneAnimTimer.Start();
        }

        private void LayoutPanes()
        {
            if (Surface.Width <= 0 || Surface.Height <= 0) return;

            Surface.SuspendLayout();
            _listPanel.SuspendLayout();
            _detailPanel.SuspendLayout();
            try
            {
                // _paneSplit: 1 = expanded, 0 = collapsed (rail only).
                int collapsedListWidth = Surface.Width;
                int expandedListWidth = ListWidth;
                int listWidth = (int)Math.Round(collapsedListWidth + (expandedListWidth - collapsedListWidth) * _paneSplit);

                int collapsedDetailX = Surface.Width - RailWidth;
                int collapsedDetailW = RailWidth;
                int expandedDetailX = ListWidth + SplitGap;
                int expandedDetailW = Math.Max(60, Surface.Width - ListWidth - SplitGap);

                int detailX = (int)Math.Round(collapsedDetailX + (expandedDetailX - collapsedDetailX) * _paneSplit);
                int detailW = (int)Math.Round(collapsedDetailW + (expandedDetailW - collapsedDetailW) * _paneSplit);
                // Keep the detail panel flush to the right edge during animation.
                detailW = Math.Max(RailWidth, Surface.Width - detailX);

                _listPanel.SetBounds(0, 0, Math.Max(60, listWidth), Surface.Height);
                _detailPanel.SetBounds(detailX, 0, detailW, Surface.Height);

                _expandBtn.SetBounds(0, 14, RailWidth, 26);

                // Detail chrome (fixed offsets; markdown/footer are anchored).
                _collapseBtn.SetBounds(_detailPanel.Width - 20, 10, 16, 16);
                _copyAction.SetBounds(_detailPanel.Width - 92, 8, 60, 18);
                _detailTitle.SetBounds(14, 34, Math.Max(10, _detailPanel.Width - 28), 18);
                _detailMeta.SetBounds(14, 56, Math.Max(10, _detailPanel.Width - 28), 14);
                // _detailTags is positioned in ShowSelectedNote once the meta
                // text width is known.
                _markdown.SetBounds(10, 78, Math.Max(20, _detailPanel.Width - 20),
                    Math.Max(40, _detailPanel.Height - 78 - 34));
            }
            finally
            {
                _detailPanel.ResumeLayout(false);
                _listPanel.ResumeLayout(false);
                Surface.ResumeLayout(true);
            }
        }

        private void RemeasureList()
        {
            if (_list.IsDisposed || _list.Items.Count == 0) return;
            int sel = _list.SelectedIndex;
            int top = _list.TopIndex;
            var items = new object[_list.Items.Count];
            _list.Items.CopyTo(items, 0);
            _suppressSelectionChanged = true;
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                for (int i = 0; i < items.Length; i++)
                    _list.Items.Add(items[i]);
                if (sel >= 0 && sel < _list.Items.Count) _list.SelectedIndex = sel;
                if (top >= 0 && top < _list.Items.Count) _list.TopIndex = top;
            }
            finally
            {
                _list.EndUpdate();
                _suppressSelectionChanged = false;
            }
        }

        // ---------------------------------------------------------------
        // Data / filtering
        // ---------------------------------------------------------------

        protected override void RefreshContent()
        {
            string? topic = (BoundFilters as TopicFilterPanel)?.SelectedTopic;

            _filtered.Clear();
            _filtered.AddRange(_all.Where(i =>
                (topic == null || i.FilterTopics.Contains(topic)) &&
                SearchMatches(i.Title + " " + i.Raw)));

            CountLabel.Text = $"{_filtered.Count} item{(_filtered.Count == 1 ? "" : "s")}";
            int pages = Math.Max(1, (int)Math.Ceiling(_filtered.Count / (double)PageSize));
            ReportCount(_filtered.Count);
            Pager.SetPages(pages, Math.Min(Pager.CurrentPage, pages - 1));

            if (_filtered.Count == 0)
            {
                _list.Items.Clear();
                ShowEmpty(
                    "No notes match the current filters.",
                    "No notes yet \u2014 press N or use the tray menu to add one.");
                ClearDetail();
                return;
            }

            HideEmpty();
            ShowPage(Pager.CurrentPage);
        }

        private void ShowPage(int page)
        {
            _list.BeginUpdate();
            _suppressSelectionChanged = true;
            try
            {
                _list.Items.Clear();

                int start = page * PageSize;
                int take = Math.Min(PageSize, _filtered.Count - start);
                if (take <= 0) { ClearDetail(); return; }

                for (int i = 0; i < take; i++)
                    _list.Items.Add(start + i);

                _list.SelectedIndex = 0;
            }
            finally
            {
                _list.EndUpdate();
                _suppressSelectionChanged = false;
            }

            ShowSelectedNote();
        }

        private NoteItem? SelectedItem()
        {
            int index = _list.SelectedIndex;
            if (index < 0) return null;
            int itemIndex = Pager.CurrentPage * PageSize + index;
            return itemIndex >= 0 && itemIndex < _filtered.Count
                ? _filtered[itemIndex]
                : null;
        }

        private void ShowSelectedNote()
        {
            var item = SelectedItem();
            if (item == null) { ClearDetail(); return; }

            _detailTitle.Text = item.Title;

            // Meta: "Today 14:32:08 \u00B7 via hotkey N \u00B7" followed by one
            // colored label per tag ("#deploy #security" in the spec).
            string meta = FormatStampFull(item.Timestamp);
            if (item.Source.Length > 0)
                meta += " \u00B7 via " + item.Source;
            if (item.Tags.Count > 0)
                meta += " \u00B7";
            _detailMeta.Text = meta + "  ";

            int metaW = TextRenderer.MeasureText(_detailMeta.Text, AppFonts.Get(9f)).Width;
            _detailTags.SetBounds(14 + metaW + 2, 56,
                Math.Max(10, _detailPanel.Width - metaW - 32), 14);
            RenderDetailTags(item.Tags);
            _markdown.SetMarkdown(item.Raw);
            _rawTip.SetToolTip(_detailPanel, item.Raw);
        }

        private void RenderDetailTags(List<string> tags)
        {
            foreach (Control c in _detailTags.Controls)
                c.Dispose();
            _detailTags.Controls.Clear();

            var font = AppFonts.Get(9f);
            int x = 0;
            foreach (var tag in tags)
            {
                string text = "#" + tag;
                int w = TextRenderer.MeasureText(text, font).Width;
                var label = new Label
                {
                    Text = text,
                    Font = font,
                    ForeColor = NoteTopics.ColorFor(tag),
                    Location = new Point(x, 0),
                    Size = new Size(w + 2, 14),
                    TextAlign = ContentAlignment.MiddleLeft,
                    BackColor = Color.Transparent
                };
                _detailTags.Controls.Add(label);
                x += w + 8; // tag + gap
            }
        }

        private void ClearDetail()
        {
            _detailTitle.Text = string.Empty;
            _detailMeta.Text = string.Empty;
            RenderDetailTags(new List<string>());
            _markdown.SetMarkdown(string.Empty);
            _rawTip.SetToolTip(_detailPanel, string.Empty);
        }

        /// <summary>Copies the selected note's raw markdown (detail Copy or double-click).</summary>
        public void CopySelected()
        {
            var item = SelectedItem();
            if (item == null || string.IsNullOrEmpty(item.Raw)) return;

            try
            {
                Clipboard.SetText(item.Raw);
                FlashCopied();
            }
            catch
            {
                // Clipboard can be briefly locked by another process.
            }
        }

        private void FlashCopied()
        {
            _copyAction.Text = "Copied";
            _flashTimer?.Stop();
            _flashTimer?.Dispose();
            _flashTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _flashTimer.Tick += (s, e) =>
            {
                _copyAction.Text = " Copy";
                _flashTimer?.Stop();
            };
            _flashTimer.Start();
        }

        // ---------------------------------------------------------------
        // Card list owner-draw
        // ---------------------------------------------------------------

        /// <summary>
        /// Wrapped line count for a card preview. Measure and draw MUST share
        /// this - if they disagree the ListBox clips whatever overflows the
        /// measured item height (that was cutting the meta row).
        /// </summary>
        private static int PreviewLines(NoteItem item, int width)
        {
            if (width <= 0) return 1;
            var size = TextRenderer.MeasureText(
                item.Preview, AppFonts.Get(10f),
                new Size(width, 0),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            return Math.Min(MaxPreviewLines,
                Math.Max(1, (int)Math.Ceiling(size.Height / (double)PreviewFontHeight)));
        }

        private void OnMeasureItem(object? sender, MeasureItemEventArgs e)
        {
            int index = Pager.CurrentPage * PageSize + e.Index;
            if (index < 0 || index >= _filtered.Count) { e.ItemHeight = 8; return; }

            var item = _filtered[index];
            // Match OnDrawItem exactly: item spans the list width, the card
            // insets 4px per side, text insets CardPadX inside the card.
            int previewW = _list.Width - 8 - CardPadX * 2;
            int lines = PreviewLines(item, previewW);
            e.ItemHeight = CardPadY + lines * PreviewFontHeight + MetaGap + MetaFontHeight + CardPadY + CardGap;
        }

        private void OnDrawItem(object? sender, DrawItemEventArgs e)
        {
            int index = Pager.CurrentPage * PageSize + e.Index;
            if (index < 0 || index >= _filtered.Count) return;

            var item = _filtered[index];
            var bounds = e.Bounds;
            bool selected = (_list.SelectedIndex == e.Index);

            // Card: 4px side margins, 1px top, 6px bottom gap (spec).
            var card = new Rectangle(bounds.X + 4, bounds.Y + 1, bounds.Width - 8, bounds.Height - 7);

            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            using (var path = UiStyle.RoundedRectPath(card, 8))
            {
                if (selected)
                {
                    using var brush = new SolidBrush(UiStyle.HoverBackground);
                    e.Graphics.FillPath(brush, path);
                }
                using var pen = new Pen(UiStyle.Border, 1f);
                e.Graphics.DrawPath(pen, path);
            }

            int textX = card.X + CardPadX;
            int textW = card.Width - CardPadX * 2;
            int y = card.Y + CardPadY;

            // Preview: up to 2 wrapped lines, ellipsized. Same PreviewLines
            // helper as OnMeasureItem so the rect can never outgrow the
            // measured item height.
            var previewFont = AppFonts.Get(10f);
            int lines = PreviewLines(item, textW);
            var previewRect = new Rectangle(textX, y, textW, lines * PreviewFontHeight);
            TextRenderer.DrawText(e.Graphics, item.Preview, previewFont, previewRect,
                UiStyle.TextPrimary,
                TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.Top | TextFormatFlags.NoPadding);

            // Meta line flows directly under the preview (spec margin-top:3):
            // "Today 14:32 \u00B7 #deploy" (first tag only).
            int metaY = y + lines * PreviewFontHeight + MetaGap;
            string stamp = FormatStamp(item.Timestamp);
            string stampMeta = item.Tags.Count > 0 ? stamp + " \u00B7" : stamp;
            var metaFont = AppFonts.Get(8f);
            var stampSize = TextRenderer.MeasureText(stampMeta + " ", metaFont, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding);
            TextRenderer.DrawText(e.Graphics, stampMeta + " ", metaFont,
                new Rectangle(textX, metaY, stampSize.Width + 4, MetaFontHeight), UiStyle.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            if (item.Tags.Count > 0)
            {
                string tag = "#" + item.Tags[0];
                TextRenderer.DrawText(e.Graphics, tag, metaFont,
                    new Rectangle(textX + stampSize.Width + 4, metaY, Math.Max(10, textW - stampSize.Width - 4), MetaFontHeight),
                    NoteTopics.ColorFor(item.Tags[0]),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }
    }
}


