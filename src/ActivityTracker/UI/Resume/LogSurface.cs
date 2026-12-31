using System;

#nullable enable
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using ActivityTracker.Database;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Log tab per the page-04 spec: a read-only chat transcript of every
    /// Tasks-window command exchange. Each exchange renders as a right-aligned
    /// accent bubble (the command) followed by a reply row - a colored status
    /// icon (ok / info / error) plus the reply text with **bold** runs
    /// and a trailing "\u00B7 HH:mm" timestamp.
    ///
    /// TYPE chips filter rows (All / Commands / Replies / Errors - Errors
    /// keeps whole error exchanges), DATE inputs bound the exchange
    /// timestamp, search matches command + reply text, and the pager packs
    /// whole exchanges into height-budgeted pages.
    /// </summary>
    internal sealed class LogSurface : ResumeSurface
    {
        private sealed class Exchange
        {
            public long Id;
            public DateTime Timestamp;
            public string Outcome = "ok";
            public CommandLogEntry? Command;
            public CommandLogEntry? Reply;
        }

        private sealed class Word
        {
            public string Text = string.Empty;
            public bool Bold;
        }

        private sealed class Line
        {
            public readonly List<Word> Words = new();
            public int Width;
        }

        private const int FetchLimit = 800;
        private const int SurfacePadding = 10;
        private const int BubbleGap = 3;    // bubble -> reply
        private const int ExchangeGap = 10; // reply -> next exchange
        private const int IconSize = 14;
        private const int IconGap = 7;
        private const float BubbleMaxWidthRatio = 0.72f;

        private readonly List<Exchange> _all = new();
        private readonly List<Exchange> _filtered = new();
        private readonly List<List<Exchange>> _pages = new();
        private readonly List<Exchange> _page = new();
        private readonly BufferedListBox _list;
        private readonly Font _bubbleFont;
        private readonly Font _replyFont;
        private readonly Font _replyBoldFont;

        public LogSurface(SQLiteDatabase database)
            : base(chrome: true, searchPlaceholder: "\u2315 Search commands\u2026")
        {
            _bubbleFont = AppFonts.Get(9f, FontStyle.Bold);
            _replyFont = AppFonts.Get(9f);
            _replyBoldFont = AppFonts.Get(9f, FontStyle.Bold);

            LoadExchanges(database);

            _list = new BufferedListBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = UiStyle.BackgroundAlt,
                ForeColor = UiStyle.TextPrimary,
                Font = AppFonts.Get(10f),
                IntegralHeight = false,
                DrawMode = DrawMode.OwnerDrawVariable,
                SelectionMode = SelectionMode.None,
                HorizontalScrollbar = false
            };
            EnableDoubleBuffer(_list);
            _list.MeasureItem += OnMeasureItem;
            _list.DrawItem += OnDrawItem;

            void LayoutList()
            {
                _list.SetBounds(
                    SurfacePadding, SurfacePadding,
                    Math.Max(10, Surface.Width - SurfacePadding * 2),
                    Math.Max(10, Surface.Height - SurfacePadding * 2));
            }
            Surface.Resize += (s, e) => { LayoutList(); RefreshContent(); };
            LayoutList();

            Surface.Controls.Add(_list);
            _list.BringToFront();
            foreach (Control c in Surface.Controls)
                if (c is Panel) c.BringToFront();

            CountLabel.Visible = true;
            Pager.SetHint("read-only log \u00B7 replies keep their type colors");

            RefreshContent();
        }

        // ---------------------------------------------------------------
        // Data
        // ---------------------------------------------------------------

        private void LoadExchanges(SQLiteDatabase database)
        {
            // Rows arrive newest-first; an exchange's reply row has the higher
            // Id, so the first row seen for an ExchangeId belongs to the
            // newest exchange - that ordering is what we want for the log.
            var byExchange = new Dictionary<long, Exchange>();
            var order = new List<Exchange>();

            foreach (var row in database.GetRecentCommandLog(FetchLimit))
            {
                if (!byExchange.TryGetValue(row.ExchangeId, out var ex))
                {
                    ex = new Exchange
                    {
                        Id = row.ExchangeId,
                        Timestamp = row.Timestamp,
                        Outcome = row.Outcome
                    };
                    byExchange[row.ExchangeId] = ex;
                    order.Add(ex);
                }

                if (row.IsCommand) ex.Command = row;
                else ex.Reply = row;
            }

            foreach (var ex in order)
            {
                if (ex.Command == null) continue; // orphan reply - skip
                _all.Add(ex);
            }
        }

        // ---------------------------------------------------------------
        // Filtering / paging
        // ---------------------------------------------------------------

        protected override void RefreshContent()
        {
            var filters = BoundFilters as LogFilterPanel;
            string type = filters?.SelectedType ?? "All";

            _filtered.Clear();
            foreach (var ex in _all)
            {
                if (!PassesLogFilters(ex, filters)) continue;

                // TYPE chip decides which rows of the exchange are visible.
                bool showCommand = type is "All" or "Commands" or "Errors";
                bool showReply = type is "All" or "Replies" or "Errors";
                if (type == "Errors" && ex.Outcome != "error") continue;

                var clone = new Exchange
                {
                    Id = ex.Id,
                    Timestamp = ex.Timestamp,
                    Outcome = ex.Outcome,
                    Command = showCommand ? ex.Command : null,
                    Reply = showReply ? ex.Reply : null
                };
                if (clone.Command == null && clone.Reply == null) continue;
                _filtered.Add(clone);
            }

            _filtered.RemoveAll(ex => !SearchMatches(
                (ex.Command?.Text ?? "") + " " + (ex.Reply?.Text ?? "")));

            CountLabel.Text = $"{_filtered.Count} exchange{(_filtered.Count == 1 ? "" : "s")}";

            // Pack whole exchanges into height-budgeted pages.
            _pages.Clear();
            int availH = Math.Max(40, _list.Height);
            var current = new List<Exchange>();
            int used = 0;
            foreach (var ex in _filtered)
            {
                int h = MeasureExchange(ex, TextWidth());
                if (current.Count > 0 && used + h > availH)
                {
                    _pages.Add(current);
                    current = new List<Exchange>();
                    used = 0;
                }
                current.Add(ex);
                used += h;
            }
            if (current.Count > 0) _pages.Add(current);

            if (_pages.Count == 0)
            {
                _page.Clear();
                _list.Items.Clear();
                Pager.SetPages(1, 0);
                ShowEmpty(
                    "No commands match the current filters.",
                    "No commands logged yet \u2014 run one in the Tasks window and the exchange appears here.");
                return;
            }

            HideEmpty();
            Pager.SetPages(_pages.Count, Math.Min(Pager.CurrentPage, _pages.Count - 1));
            ShowPage(Pager.CurrentPage);
        }

        private bool PassesLogFilters(Exchange ex, LogFilterPanel? filters)
        {
            if (filters == null) return true;
            var day = ex.Timestamp.Date;
            if (filters.DateFrom.HasValue && day < filters.DateFrom.Value.Date) return false;
            if (filters.DateTo.HasValue && day > filters.DateTo.Value.Date) return false;
            return true;
        }

        private int TextWidth() => Math.Max(80, _list.Width);

        private void ShowPage(int page)
        {
            _page.Clear();
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                if (page < 0 || page >= _pages.Count) return;

                _page.AddRange(_pages[page]);
                foreach (var ex in _page)
                    _list.Items.Add(ex);
            }
            finally
            {
                _list.EndUpdate();
            }
        }

        // ---------------------------------------------------------------
        // Text layout (shared by measure + draw so heights always match)
        // ---------------------------------------------------------------

        /// <summary>Wraps text into visual lines, honoring **bold** runs.</summary>
        private List<Line> LayoutRuns(string text, int maxWidth)
        {
            var lines = new List<Line>();
            var words = Tokenize(text);
            var line = new Line();

            foreach (var word in words)
            {
                var font = word.Bold ? _replyBoldFont : _replyFont;
                int wordW = TextRenderer.MeasureText(word.Text, font).Width;
                int spaceW = line.Words.Count > 0
                    ? TextRenderer.MeasureText(" ", font).Width
                    : 0;

                if (line.Words.Count > 0 && line.Width + spaceW + wordW > maxWidth)
                {
                    lines.Add(line);
                    line = new Line();
                    spaceW = 0;
                }

                line.Words.Add(word);
                line.Width += spaceW + wordW;
            }

            if (line.Words.Count > 0 || lines.Count == 0)
                lines.Add(line);
            return lines;
        }

        private static List<Word> Tokenize(string text)
        {
            var words = new List<Word>();
            bool bold = false;
            foreach (var raw in (text ?? string.Empty)
                         .Replace("\r", " ").Replace("\n", " ")
                         .Split(' '))
            {
                if (raw.Length == 0) continue;
                // "**word**" or "wor**d**" - toggle bold on each ** marker.
                var segments = raw.Split(new[] { "**" }, StringSplitOptions.None);
                for (int i = 0; i < segments.Length; i++)
                {
                    var seg = segments[i];
                    if (seg.Length == 0) { if (i < segments.Length - 1) bold = !bold; continue; }
                    words.Add(new Word { Text = seg, Bold = bold });
                    if (i < segments.Length - 1) bold = !bold;
                }
                // Re-attach the space as part of the last word so wrapping
                // keeps natural gaps (width measured per word incl. space).
                if (words.Count > 0) words[^1].Text += " ";
            }
            // Trim trailing space added above.
            if (words.Count > 0) words[^1].Text = words[^1].Text.TrimEnd();
            return words;
        }

        private int BubbleHeight(string commandText, int listWidth)
        {
            int maxBubble = (int)(listWidth * BubbleMaxWidthRatio);
            int textW = Math.Max(40, maxBubble - 18); // 9px padding each side
            // Same WrapPlain the draw path uses so heights always match.
            int lines = WrapPlain(commandText, _bubbleFont, textW).Count;
            return lines * _bubbleFont.Height + 8; // 4px vertical padding
        }

        private int ReplyHeight(Exchange ex, int listWidth)
        {
            string reply = ex.Reply?.Text ?? "\u00E2\u20AC\u00A6";
            int textW = Math.Max(40, listWidth - IconSize - IconGap);
            int lines = LayoutRuns(reply, textW).Count;
            return lines * _replyFont.Height;
        }

        private int MeasureExchange(Exchange ex, int listWidth)
        {
            int bubble = ex.Command != null ? BubbleHeight(ex.Command.Text, listWidth) : 0;
            int reply = ex.Reply != null ? ReplyHeight(ex, listWidth) : 0;
            int gap = ex.Command != null && ex.Reply != null ? BubbleGap : 0;
            return bubble + gap + reply + ExchangeGap;
        }

        // ---------------------------------------------------------------
        // Owner-draw
        // ---------------------------------------------------------------

        private void OnMeasureItem(object? sender, MeasureItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _page.Count) { e.ItemHeight = 8; return; }
            e.ItemHeight = MeasureExchange(_page[e.Index], TextWidth());
        }

        private void OnDrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _page.Count) return;
            var ex = _page[e.Index];
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            int y = e.Bounds.Y;
            int listW = e.Bounds.Width;

            // ---- command bubble (right-aligned accent pill) ----
            if (ex.Command != null)
            {
                int bubbleH = BubbleHeight(ex.Command.Text, listW);
                int maxBubble = (int)(listW * BubbleMaxWidthRatio);
                int textW = Math.Max(40, maxBubble - 18);

                int bubbleW = BubbleTextWidth(ex.Command.Text, textW) + 18;
                bubbleW = Math.Min(bubbleW, maxBubble);

                var bubbleRect = new Rectangle(e.Bounds.Right - bubbleW, y, bubbleW, bubbleH);
                using (var path = UiStyle.RoundedRectPath(
                    new Rectangle(bubbleRect.X, bubbleRect.Y, bubbleRect.Width - 1, bubbleRect.Height - 1), 9))
                using (var brush = new SolidBrush(UiStyle.Accent))
                {
                    g.FillPath(brush, path);
                }

                // Draw wrapped lines, right-aligned block.
                var cmdLines = WrapPlain(ex.Command.Text, _bubbleFont, textW);
                int tx = bubbleRect.X + 9;
                for (int i = 0; i < cmdLines.Count; i++)
                {
                    TextRenderer.DrawText(g, cmdLines[i], _bubbleFont,
                        new Point(tx, bubbleRect.Y + 4 + i * _bubbleFont.Height),
                        UiStyle.Background,
                        TextFormatFlags.NoPadding);
                }

                y += bubbleH + BubbleGap;
            }

            // ---- reply row (only when the TYPE filter keeps it) ----
            if (ex.Reply != null)
            {
                DrawReplyIcon(g, ex.Outcome, e.Bounds.X, y + 1);

                string reply = ex.Reply?.Text ?? "\u00E2\u20AC\u00A6";
                int textX = e.Bounds.X + IconSize + IconGap;
                int textW = Math.Max(40, listW - IconSize - IconGap);
                var lines = LayoutRuns(reply, textW);

                int lastLineY = y;
                int lastLineW = 0;
                for (int i = 0; i < lines.Count; i++)
                {
                    int lineY = y + i * _replyFont.Height;
                    int x = textX;
                    foreach (var word in lines[i].Words)
                    {
                        var font = word.Bold ? _replyBoldFont : _replyFont;
                        TextRenderer.DrawText(g, word.Text, font, new Point(x, lineY),
                            UiStyle.TextPrimary, TextFormatFlags.NoPadding);
                        x += TextRenderer.MeasureText(word.Text, font).Width;
                    }
                    lastLineY = lineY;
                    lastLineW = lines[i].Width;
                }

                // Trailing "\u00B7 HH:mm" in secondary, right after the reply text.
                string stamp = "\u00B7 " + ex.Timestamp.ToString("HH:mm");
                int stampX = textX + lastLineW + 4;
                if (stampX + 60 < e.Bounds.Right)
                {
                    TextRenderer.DrawText(g, stamp, _replyFont, new Point(stampX, lastLineY),
                        UiStyle.TextSecondary, TextFormatFlags.NoPadding);
                }
            }
        }

        /// <summary>Plain (no **) word wrap for the bold bubble font.</summary>
        private List<string> WrapPlain(string text, Font font, int maxWidth)
        {
            var lines = new List<string>();
            var words = (text ?? string.Empty).Split(' ');
            var sb = new System.Text.StringBuilder();
            foreach (var word in words)
            {
                if (word.Length == 0) continue;
                string candidate = sb.Length == 0 ? word : sb + " " + word;
                if (sb.Length > 0 && TextRenderer.MeasureText(candidate, font).Width > maxWidth)
                {
                    lines.Add(sb.ToString());
                    sb.Clear().Append(word);
                }
                else sb.Clear().Append(candidate);
            }
            if (sb.Length > 0) lines.Add(sb.ToString());
            if (lines.Count == 0) lines.Add(string.Empty);
            return lines;
        }

        /// <summary>Widest wrapped line width for the command bubble.</summary>
        private int BubbleTextWidth(string text, int maxWidth)
        {
            int widest = 0;
            foreach (var line in WrapPlain(text, _bubbleFont, maxWidth))
                widest = Math.Max(widest, TextRenderer.MeasureText(line, _bubbleFont).Width);
            return widest;
        }

        private void DrawReplyIcon(Graphics g, string outcome, int x, int y)
        {
            Color bg; string glyph; Color glyphColor;
            switch (outcome)
            {
                case "error":
                    bg = UiStyle.PriorityCritical; glyph = "!"; glyphColor = UiStyle.TextPrimary; break;
                case "info":
                    bg = UiStyle.StatusInProgress; glyph = "i"; glyphColor = UiStyle.Background; break;
                default:
                    bg = UiStyle.StatusCompleted; glyph = "\u2713"; glyphColor = UiStyle.Background; break;
            }

            var rect = new Rectangle(x, y, IconSize, IconSize);
            using (var brush = new SolidBrush(bg))
                g.FillEllipse(brush, rect);
            using var pen = new Pen(UiStyle.Border, 1f);
            g.DrawEllipse(pen, rect);

            TextRenderer.DrawText(g, glyph, _replyBoldFont,
                rect, glyphColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}


