using System;
#nullable enable
using System.Collections.Generic;
using System.Text;
using System.Drawing;
using System.Windows.Forms;

namespace ActivityTracker.UI.Resume
{
    /// <summary>
    /// Minimal markdown renderer for the Notes detail pane: ATX headings,
    /// paragraphs, ordered/unordered lists and fenced code blocks, with
    /// inline **bold** and `code` (rendered as a spec-style chip). Lays out
    /// once per SetMarkdown call into positioned lines and paints them with
    /// the AutoScroll offset applied.
    /// </summary>
    internal sealed class MarkdownView : Panel
    {
        private enum BlockKind { Paragraph, Heading, Bullet, Numbered, Code }

        private sealed class Block
        {
            public BlockKind Kind;
            public string Text = string.Empty;
            public int Level;
            public int Number;
        }

        private sealed class Run
        {
            public string Text = string.Empty;
            public Font Font = null!;
            public Color Color;
            public bool Code;
        }

        private sealed class Line
        {
            public readonly List<Run> Runs = new();
            public int Indent;
            public int Height;
            public int Y;
        }

        private readonly List<Line> _lines = new();
        private int _contentHeight;
        private int _layoutWidth = 200;

        private Font _bodyFont = null!;
        private Font _boldFont = null!;
        private Font _codeFont = null!;
        private Font _headingFont = null!;
        private Font _bulletFont = null!;

        private const int BodyLineHeight = 19;
        private const int HeadingLineHeight = 24;
        private const int ListLineHeight = 20;
        private const int CodeLineHeight = 17;
        private const int BlockGap = 9;

        public MarkdownView()
        {
            BackColor = Color.Transparent;
            AutoScroll = true;
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            SetStyle(ControlStyles.Selectable, true);

            _bodyFont = AppFonts.Get(10.5f);
            _boldFont = AppFonts.Get(10.5f, FontStyle.Bold);
            _codeFont = AppFonts.Get(9.5f);
            _headingFont = AppFonts.Get(12f, FontStyle.Bold);
            _bulletFont = AppFonts.Get(10.5f, FontStyle.Bold);

            MouseWheel += (s, e) =>
            {
                // AutoScrollPosition is negative-offset; wheel down (Delta<0)
                // scrolls content up => position becomes more negative.
                var pos = AutoScrollPosition;
                AutoScrollPosition = new Point(pos.X, pos.Y + e.Delta / 2);
            };
        }

        private string _source = string.Empty;

        public void SetMarkdown(string markdown)
        {
            _source = markdown ?? string.Empty;
            Render();
        }

        private void Render()
        {
            EnsureFonts();
            var blocks = Parse(_source);
            LayoutContent(blocks, Math.Max(60, ClientSize.Width - 8));
            AutoScrollMinSize = new Size(0, _contentHeight + 8);
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int layoutWidth = Math.Max(60, ClientSize.Width - 8);
            if (layoutWidth == _layoutWidth) return;
            Render(); // re-wrap only when width changes
        }

        private void EnsureFonts()
        {
            if (_bodyFont == null)
            {
                _bodyFont = AppFonts.Get(10.5f);
                _boldFont = AppFonts.Get(10.5f, FontStyle.Bold);
                _codeFont = AppFonts.Get(9.5f);
                _headingFont = AppFonts.Get(12f, FontStyle.Bold);
                _bulletFont = AppFonts.Get(10.5f, FontStyle.Bold);
            }
        }

        // ---------------------------------------------------------------
        // Block parsing
        // ---------------------------------------------------------------

        private static List<Block> Parse(string markdown)
        {
            var blocks = new List<Block>();
            var lines = markdown.Replace("\r\n", "\n").Split('\n');
            var paragraph = new StringBuilder();
            var code = new StringBuilder();
            bool inCode = false;

            void FlushParagraph()
            {
                if (paragraph.Length == 0) return;
                blocks.Add(new Block { Kind = BlockKind.Paragraph, Text = paragraph.ToString().Trim() });
                paragraph.Clear();
            }

            foreach (var raw in lines)
            {
                var line = raw.TrimEnd();

                if (inCode)
                {
                    if (line.TrimStart().StartsWith("```"))
                    {
                        blocks.Add(new Block { Kind = BlockKind.Code, Text = code.ToString().TrimEnd('\n') });
                        code.Clear();
                        inCode = false;
                    }
                    else
                    {
                        code.AppendLine(line);
                    }
                    continue;
                }

                var trimmed = line.Trim();
                if (trimmed.StartsWith("```"))
                {
                    FlushParagraph();
                    inCode = true;
                    continue;
                }

                if (trimmed.Length == 0)
                {
                    FlushParagraph();
                    continue;
                }

                // ATX heading
                int hashes = 0;
                while (hashes < trimmed.Length && trimmed[hashes] == '#') hashes++;
                if (hashes > 0 && hashes <= 6 && hashes < trimmed.Length && trimmed[hashes] == ' ')
                {
                    FlushParagraph();
                    blocks.Add(new Block
                    {
                        Kind = BlockKind.Heading,
                        Level = hashes,
                        Text = trimmed.Substring(hashes + 1).Trim()
                    });
                    continue;
                }

                // Ordered list: "1. " / "2) "
                int dot = trimmed.IndexOfAny(new[] { '.', ')' });
                if (dot > 0 && dot <= 3 && char.IsDigit(trimmed[0]) && trimmed.Length > dot + 1 && trimmed[dot + 1] == ' ')
                {
                    FlushParagraph();
                    int.TryParse(trimmed.Substring(0, dot), out int num);
                    blocks.Add(new Block { Kind = BlockKind.Numbered, Number = num, Text = trimmed.Substring(dot + 2).Trim() });
                    continue;
                }

                // Unordered list: "- " / "* " / "+ "
                if ((trimmed.StartsWith("- ") || trimmed.StartsWith("* ") || trimmed.StartsWith("+ "))
                    && trimmed.Length > 2)
                {
                    FlushParagraph();
                    blocks.Add(new Block { Kind = BlockKind.Bullet, Text = trimmed.Substring(2).Trim() });
                    continue;
                }

                // Blockquote marker stripped; plain paragraph otherwise.
                var paraText = trimmed.StartsWith("> ") ? trimmed.Substring(2) : trimmed;
                if (paragraph.Length > 0) paragraph.Append(' ');
                paragraph.Append(paraText);
            }

            if (inCode && code.Length > 0)
                blocks.Add(new Block { Kind = BlockKind.Code, Text = code.ToString().TrimEnd('\n') });
            FlushParagraph();
            return blocks;
        }

        // ---------------------------------------------------------------
        // Inline parsing: **bold** and `code`
        // ---------------------------------------------------------------

        private List<Run> ParseInline(string text)
        {
            var runs = new List<Run>();
            var sb = new StringBuilder();
            Font currentFont = _bodyFont;
            Color currentColor = UiStyle.TextPrimary;
            bool inCode = false;

            void Flush()
            {
                if (sb.Length == 0) return;
                runs.Add(new Run
                {
                    Text = sb.ToString(),
                    Font = inCode ? _codeFont : currentFont,
                    Color = currentColor,
                    Code = inCode
                });
                sb.Clear();
            }

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];

                if (c == '`')
                {
                    int end = text.IndexOf('`', i + 1);
                    if (end > i + 1)
                    {
                        Flush();
                        runs.Add(new Run
                        {
                            Text = text.Substring(i + 1, end - i - 1),
                            Font = _codeFont,
                            Color = UiStyle.TextPrimary,
                            Code = true
                        });
                        i = end;
                        continue;
                    }
                }
                else if (c == '*' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    int end = text.IndexOf("**", i + 2);
                    if (end > i + 2)
                    {
                        Flush();
                        runs.Add(new Run
                        {
                            Text = text.Substring(i + 2, end - i - 2),
                            Font = _boldFont,
                            Color = UiStyle.TextPrimary,
                            Code = false
                        });
                        i = end + 1;
                        continue;
                    }
                }

                sb.Append(c);
            }
            Flush();
            return runs;
        }

        // ---------------------------------------------------------------
        // Layout: wrap runs into positioned lines
        // ---------------------------------------------------------------

        private void LayoutContent(List<Block> blocks, int width)
        {
            _lines.Clear();
            _layoutWidth = width;
            int y = 4;
            bool first = true;

            foreach (var block in blocks)
            {
                if (!first) y += BlockGap;
                first = false;

                switch (block.Kind)
                {
                    case BlockKind.Code:
                        y = LayoutCode(block.Text, y, width);
                        break;
                    case BlockKind.Heading:
                        y = WrapBlock(block.Text, _headingFont, UiStyle.TextPrimary,
                            width, HeadingLineHeight, y, 0, null);
                        break;
                    case BlockKind.Paragraph:
                        y = WrapStyled(block.Text, width, BodyLineHeight, y, 0, null);
                        break;
                    case BlockKind.Bullet:
                        y = WrapStyled(block.Text, width, ListLineHeight, y, 16,
                            new Run { Text = "\u2022 ", Font = _bulletFont, Color = UiStyle.Accent });
                        break;
                    case BlockKind.Numbered:
                        y = WrapStyled(block.Text, width, ListLineHeight, y, 18,
                            new Run { Text = block.Number + ".  ", Font = _bulletFont, Color = UiStyle.Accent });
                        break;
                }
            }

            _contentHeight = y + 4;
        }

        private int LayoutCode(string code, int y, int width)
        {
            var pad = 8;
            int lineH = CodeLineHeight;
            var codeLines = code.Split('\n');
            int blockTop = y;
            int innerH = codeLines.Length * lineH + pad * 2;

            // Reserve a background/border strip as a synthetic "line" isn't
            // practical \u2014 draw it during paint via a marker line.
            var marker = new Line { Height = innerH, Y = blockTop };
            marker.Runs.Add(new Run { Text = "\0CODEBLOCK", Font = _codeFont, Color = Color.Transparent });
            _lines.Add(marker);

            int cy = blockTop + pad + 4;
            foreach (var codeLine in codeLines)
            {
                var line = new Line { Height = lineH, Y = cy, Indent = pad + 2 };
                line.Runs.Add(new Run { Text = codeLine, Font = _codeFont, Color = UiStyle.TextPrimary });
                _lines.Add(line);
                cy += lineH;
            }

            return cy + pad - 4;
        }

        /// <summary>Wraps a plain single-style text block into lines.</summary>
        private int WrapBlock(string text, Font font, Color color, int width,
            int lineHeight, int y, int indent, Run? prefix)
        {
            var tokens = Tokenize(text, font, color);
            return WrapTokens(tokens, width, lineHeight, y, indent, prefix);
        }

        /// <summary>Wraps markdown inline runs (**bold**, `code`) into lines.</summary>
        private int WrapStyled(string text, int width, int lineHeight, int y,
            int indent, Run? prefix)
        {
            var runs = ParseInline(text);
            var tokens = new List<Run>();
            foreach (var run in runs)
                tokens.AddRange(SplitWords(run));
            return WrapTokens(tokens, width, lineHeight, y, indent, prefix);
        }

        private List<Run> Tokenize(string text, Font font, Color color)
        {
            var run = new Run { Text = text, Font = font, Color = color };
            return SplitWords(run);
        }

        /// <summary>
        /// Splits runs into word tokens; each token keeps its trailing space
        /// so widths measure naturally. Code runs are never split mid-word
        /// unless the word itself exceeds the line.
        /// </summary>
        private static List<Run> SplitWords(Run source)
        {
            var tokens = new List<Run>();
            var words = source.Text.Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                var word = words[i];
                if (word.Length == 0 && i == words.Length - 1) break;
                tokens.Add(new Run
                {
                    Text = i < words.Length - 1 ? word + " " : word,
                    Font = source.Font,
                    Color = source.Color,
                    Code = source.Code
                });
            }
            return tokens;
        }

        private int WrapTokens(List<Run> tokens, int width, int lineHeight,
            int y, int indent, Run? prefix)
        {
            // The prefix (bullet/number) only appears on the first line;
            // continuation lines are indented by its width instead. Either
            // way the text capacity is width - indent - prefixWidth.
            int prefixWidth = prefix != null ? MeasureRun(prefix) : 0;
            int usable = Math.Max(40, width - indent - prefixWidth);
            bool prefixPending = prefix != null;

            var line = NewLine(y, lineHeight, indent);
            int curW = 0;

            foreach (var token in tokens)
            {
                int tokenW = MeasureRun(token);

                if (curW > 0 && curW + tokenW > usable)
                {
                    FlushLine(ref line, ref y, lineHeight);
                    line = NewLine(y, lineHeight, indent + prefixWidth);
                    curW = 0;
                }

                if (prefixPending)
                {
                    line.Runs.Add(CloneRun(prefix!));
                    prefixPending = false;
                }
                line.Runs.Add(token);
                curW += tokenW;
            }

            if (prefixPending)
                line.Runs.Add(CloneRun(prefix!));
            FlushLine(ref line, ref y, lineHeight);

            return y;
        }

        private Line NewLine(int y, int height, int indent) =>
            new() { Y = y, Height = height, Indent = indent };

        private void FlushLine(ref Line line, ref int y, int lineHeight)
        {
            if (line.Runs.Count == 0) return;
            _lines.Add(line);
            y += lineHeight;
            line = NewLine(y, lineHeight, 0);
        }

        private static Run CloneRun(Run run) => new()
        {
            Text = run.Text, Font = run.Font, Color = run.Color, Code = run.Code
        };

        private static int MeasureRun(Run run)
        {
            int w = TextRenderer.MeasureText(run.Text, run.Font).Width;
            return run.Code ? w + 10 : w; // chip horizontal padding
        }

        // ---------------------------------------------------------------
        // Paint
        // ---------------------------------------------------------------

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            var offset = AutoScrollPosition;
            e.Graphics.TranslateTransform(offset.X, offset.Y);

            int pad = 6;
            foreach (var line in _lines)
            {
                if (line.Runs.Count == 0) continue;

                // Fenced code block marker: background + border strip.
                if (line.Runs[0].Text == "\0CODEBLOCK")
                {
                    var rect = new Rectangle(pad, line.Y, _layoutWidth, line.Height);
                    using var path = UiStyle.RoundedRectPath(rect, 6);
                    using (var brush = new SolidBrush(UiStyle.Background))
                        e.Graphics.FillPath(brush, path);
                    using (var pen = new Pen(UiStyle.Border, 1f))
                        e.Graphics.DrawPath(pen, path);
                    continue;
                }

                int x = pad + line.Indent;
                int midY = line.Y + (line.Height - 14) / 2;

                foreach (var run in line.Runs)
                {
                    int w = TextRenderer.MeasureText(run.Text, run.Font).Width;

                    if (run.Code)
                    {
                        var chip = new Rectangle(x, midY, w + 8, 15);
                        using var chipPath = UiStyle.RoundedRectPath(chip, 4);
                        using (var brush = new SolidBrush(UiStyle.Background))
                            e.Graphics.FillPath(brush, chipPath);
                        using (var pen = new Pen(UiStyle.Border, 1f))
                            e.Graphics.DrawPath(pen, chipPath);
                        TextRenderer.DrawText(e.Graphics, run.Text, run.Font,
                            new Rectangle(x + 4, midY - 1, w + 4, 17), run.Color,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        x += w + 10;
                    }
                    else
                    {
                        TextRenderer.DrawText(e.Graphics, run.Text, run.Font,
                            new Rectangle(x, line.Y, w + 4, line.Height), run.Color,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        x += w;
                    }
                }
            }
        }
    }
}
