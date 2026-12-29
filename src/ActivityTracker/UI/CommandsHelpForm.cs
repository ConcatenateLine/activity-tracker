#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Commands reference window — ResumeWindow-style container (header bar +
    /// rounded content card) with the page-05 two-column command/legend layout.
    /// Replaces the old plain TextBox dialog.
    /// </summary>
    public class CommandsHelpForm : Form
    {
        private const int FormWidth = 880;    // matches ResumeWindow
        private const int FormHeight = 640;
        private const int ContentWidth = FormWidth - OuterPadding * 2;
        private const int OuterPadding = 10;
        private const int HeaderHeight = 42;
        private const int HeaderGap = 8;
        private const int CardRadius = 14;
        private const int CardPad = 14;
        private const int GroupGap = 16;
        private const int ItemGap = 9;

        private sealed record CommandItem(string Syntax, string Description,
            bool Danger = false, bool HasAlias = false);
        private sealed record CommandGroup(string Title, List<CommandItem> Items);

        private static readonly List<CommandGroup> LeftGroups = new()
        {
            new("TASKS", new()
            {
                new("/ADD <title> [priority] [+project] [@context] [due:…] [desc:…]",
                    "Create a task — desc: must be last"),
                new("/UPDATE <key> <field> <value>",
                    "Edit status · priority · title · project · context · due · description"),
                new("/NOTE <key> <text>", "Append a note to a task"),
                new("/ARCHIVE <key>", "Hide a task from active lists"),
                new("/REMOVE <key>", "Permanently delete — asks to confirm", Danger: true),
            }),
            new("SESSION", new()
            {
                new("/EXPORT <project> [csv|md]", "Export tasks to a file"),
                new("/HELP", "Toggle this window", HasAlias: true),
            }),
        };

        private static readonly List<CommandGroup> RightGroups = new()
        {
            new("VIEW", new()
            {
                new("/SHOW <key>", "Open a task's detail view"),
                new("/DETAILS <project>", "Open a project summary — +project or plain name"),
                new("/GANTT <project>", "Open a Gantt timeline for a project"),
                new("/FILTER <type> <value>", "Narrow by status · priority · project · context"),
                new("/FIND <query>", "Search titles and descriptions"),
                new("/SORT <mode>", "smart · due · priority · created · key"),
                new("/CLEAR", "Clear all filters"),
            }),
        };

        private static readonly (string Letter, Color Color, string Name)[] PriorityLegend =
        {
            ("C", UiStyle.PriorityCritical, "Critical"),
            ("H", UiStyle.PriorityHigh, "High"),
            ("M", UiStyle.PriorityMedium, "Medium"),
            ("L", UiStyle.PriorityLow, "Low"),
        };

        private static readonly (string Text, Color Color)[] StatusLegend =
        {
            ("TODO", UiStyle.StatusTodo),
            ("INP", UiStyle.StatusInProgress),
            ("REV", UiStyle.StatusReview),
            ("DONE", UiStyle.StatusCompleted),
            ("ARC", UiStyle.StatusArchived),
        };

        private static Font FontCommandSyntax => AppFonts.Get(10f);
        private static Font FontCommandDesc => AppFonts.Caption;      // 8.5
        private static Font FontGroupTitle => AppFonts.Get(8.5f, FontStyle.Bold);
        private static Font FontHeaderCount => AppFonts.Get(9.5f);
        private static Font FontFooter => AppFonts.Get(9f);
        private static Font FontLegend => AppFonts.Get(9.5f);

        public CommandsHelpForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = UiStyle.Background;
            Width = FormWidth;
            Height = FormHeight;
            KeyPreview = true;

            BuildContent();

            // Rounded root container (unlike the Tasks notch silhouette)
            UiStyle.ApplyRoundedRegion(this, CardRadius);

            var workingArea = Screen.PrimaryScreen.WorkingArea;
            Left = workingArea.Left + (workingArea.Width - Width) / 2;
            Top = workingArea.Bottom - Height - 24;

            UiStyle.ThemeChanged += OnThemeChanged;
            FormClosed += (s, e) => UiStyle.ThemeChanged -= OnThemeChanged;

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.Handled = true;
                    Close();
                }
            };
        }

        private void OnThemeChanged()
        {
            BackColor = UiStyle.Background;
            Refresh();
        }

        /// <summary>Lays out header bar + content card (fills the 880×640 form).</summary>
        private void BuildContent()
        {
            BuildHeader();

            int innerW = ContentWidth - CardPad * 2;
            int colW = (innerW - 16) / 2;
            int rightX = CardPad + colW + 16;

            // Measure both columns for the footer position; the card itself
            // always fills the window like the Resume container.
            int leftBottom = MeasureGroups(LeftGroups, colW);
            int viewBottom = MeasureGroups(RightGroups, colW);
            int legendH = MeasureLegend(colW);
            int rightBottom = viewBottom + GroupGap + legendH;
            int colsY = CardPad + 18 + 14;
            int cardHeight = FormHeight - OuterPadding * 2 - HeaderHeight - HeaderGap;
            int naturalFooter = colsY + Math.Max(leftBottom, rightBottom) + GroupGap;
            int footerLineY = Math.Max(naturalFooter, cardHeight - CardPad - 25);

            var card = new Panel
            {
                Location = new Point(OuterPadding, OuterPadding + HeaderHeight + HeaderGap),
                Size = new Size(ContentWidth, cardHeight),
                BackColor = UiStyle.CardBackground
            };
            UiStyle.ApplyRoundedRegion(card, CardRadius);
            card.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.ContainerBorder, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, card.Width - 1, card.Height - 1), CardRadius);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, path);
            };
            Controls.Add(card);

            // Header row inside the card
            card.Controls.Add(MakeLabel("Slash commands", AppFonts.Get(13f, FontStyle.Bold),
                UiStyle.TextPrimary, new Rectangle(CardPad, CardPad, 200, 18)));
            int commandCount = LeftGroups.Sum(g => g.Items.Count) + RightGroups.Sum(g => g.Items.Count);
            card.Controls.Add(MakeLabel($"{commandCount} commands · replies → Resume Log",
                FontHeaderCount, UiStyle.TextSecondary,
                new Rectangle(ContentWidth - CardPad - 220, CardPad, 220, 18), ContentAlignment.MiddleRight));

            // Columns
            RenderGroups(card, LeftGroups, CardPad, colsY, colW);
            RenderGroups(card, RightGroups, rightX, colsY, colW);
            RenderLegend(card, rightX, colsY + viewBottom + GroupGap, colW);

            // Footer
            var line = new Panel
            {
                Location = new Point(CardPad, footerLineY),
                Size = new Size(innerW, 1),
                BackColor = UiStyle.Divider
            };
            card.Controls.Add(line);

            string[] hints = { "↑/↓ history", "Tab accepts", "Enter runs", "Esc closes" };
            int hx = CardPad;
            foreach (var hint in hints)
            {
                int hw = TextRenderer.MeasureText(hint, FontFooter).Width + 12;
                card.Controls.Add(MakeLabel(hint, FontFooter, UiStyle.TextSecondary,
                    new Rectangle(hx, footerLineY + 10, hw, 14)));
                hx += hw;
            }
            card.Controls.Add(MakeLabel("Command replies appear in Resume → Log", FontFooter,
                UiStyle.TextSecondary,
                new Rectangle(ContentWidth - CardPad - 210, footerLineY + 10, 210, 14), ContentAlignment.MiddleRight));
        }

        /// <summary>ResumeWindow-style header: rounded NotchBar panel with the
        /// AT badge, title and close glyph; draggable.</summary>
        private void BuildHeader()
        {
            var headerPanel = new Panel
            {
                Location = new Point(OuterPadding, OuterPadding),
                Size = new Size(ContentWidth, HeaderHeight),
                BackColor = UiStyle.NotchBar
            };
            UiStyle.ApplyRoundedRegion(headerPanel, CardRadius);
            Controls.Add(headerPanel);

            var badge = new AccentBadge
            {
                Text = "AT",
                Font = AppFonts.MicroBold,
                ForeColor = UiStyle.Background,
                Location = new Point(14, 12),
                Size = new Size(18, 18)
            };
            headerPanel.Controls.Add(badge);

            var title = new Label
            {
                Text = "Commands",
                Font = AppFonts.Title,
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(40, 0),
                Size = new Size(180, HeaderHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.NotchBar
            };
            headerPanel.Controls.Add(title);

            var closeGlyph = UiStyle.CreateCloseGlyph(Close);
            closeGlyph.Size = new Size(28, 28);
            closeGlyph.Location = new Point(headerPanel.Width - 34, 7);
            closeGlyph.BackColor = UiStyle.NotchBar;
            headerPanel.Controls.Add(closeGlyph);

            UiStyle.MakeDraggable(this, headerPanel);
            UiStyle.MakeDraggable(this, title);
            UiStyle.MakeDraggable(this, badge);
        }

        /// <summary>Stacked command groups; returns the bottom Y (card coords).</summary>
        private static int RenderGroups(Panel card, List<CommandGroup> groups,
            int x, int y, int w)
        {
            int bottom = y;
            foreach (var group in groups)
            {
                if (bottom > y) bottom += GroupGap;
                bottom = RenderGroup(card, x, bottom, w, group) + GroupGap;
            }
            return bottom - GroupGap;
        }

        private static int MeasureGroups(List<CommandGroup> groups, int w)
        {
            int h = 0;
            foreach (var g in groups)
                h += (h > 0 ? GroupGap : 0) + MeasureGroup(g, w);
            return h;
        }

        private static int RenderGroup(Panel card, int x, int y, int w, CommandGroup group)
        {
            card.Controls.Add(MakeLabel(group.Title, FontGroupTitle, UiStyle.TextSecondary,
                new Rectangle(x, y, w, 12)));
            int iy = y + 12 + 8;
            foreach (var item in group.Items)
            {
                iy = RenderCommandItem(card, x, iy, w, item);
            }
            return iy - ItemGap;
        }

        private static int MeasureGroup(CommandGroup group, int w)
        {
            int h = 12 + 8;
            foreach (var item in group.Items)
            {
                int descH = TextRenderer.MeasureText(item.Description, FontCommandDesc,
                    new Size(w, 0), TextFormatFlags.WordBreak).Height;
                h += 16 + descH + 2 + ItemGap;
            }
            return h - ItemGap;
        }

        private static int RenderCommandItem(Panel card, int x, int y, int w, CommandItem item)
        {
            var syntaxColor = item.Danger ? UiStyle.PriorityCritical : UiStyle.Accent;
            card.Controls.Add(MakeLabel(item.Syntax, FontCommandSyntax, syntaxColor,
                new Rectangle(x, y, w, 14), ContentAlignment.MiddleLeft, null, false));

            // Optional secondary alias suffix, e.g. "/HELP  (or ?)" per spec
            if (item.HasAlias)
            {
                const string alias = "(or ?)";
                int sw = TextRenderer.MeasureText(item.Syntax, FontCommandSyntax).Width;
                int aw = TextRenderer.MeasureText(alias, FontCommandSyntax).Width;
                card.Controls.Add(MakeLabel(alias, FontCommandSyntax, UiStyle.TextSecondary,
                    new Rectangle(x + sw + 6, y, aw + 4, 14), ContentAlignment.MiddleLeft, null, false));
            }

            int descH = TextRenderer.MeasureText(item.Description, FontCommandDesc,
                new Size(w, 0), TextFormatFlags.WordBreak).Height;
            card.Controls.Add(MakeLabel(item.Description, FontCommandDesc, UiStyle.TextSecondary,
                new Rectangle(x, y + 16, w, descH + 2), ContentAlignment.TopLeft));

            return y + 16 + descH + 2 + ItemGap;
        }

        private static int MeasureLegend(int w)
        {
            // header 12 + 8 + priority row ~18 + gap 7 + status row ~16
            return 12 + 8 + 18 + 7 + 16;
        }

        private static void RenderLegend(Panel card, int x, int y, int w)
        {
            card.Controls.Add(MakeLabel("LEGEND", FontGroupTitle, UiStyle.TextSecondary,
                new Rectangle(x, y, w, 12)));
            int ly = y + 12 + 8;

            // Priority chips: 14px rounded square + letter + name
            int px = x;
            var chipFont = AppFonts.Get(8f, FontStyle.Bold);
            foreach (var (letter, color, name) in PriorityLegend)
            {
                var chip = new Panel
                {
                    Location = new Point(px, ly),
                    Size = new Size(14, 14),
                    BackColor = color
                };
                UiStyle.ApplyRoundedRegion(chip, 3);
                chip.Controls.Add(new Label
                {
                    Text = letter,
                    Font = chipFont,
                    ForeColor = UiStyle.TextPrimary,
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    BackColor = color
                });
                card.Controls.Add(chip);

                int nw = TextRenderer.MeasureText(name, FontLegend).Width;
                card.Controls.Add(MakeLabel(name, FontLegend, UiStyle.TextSecondary,
                    new Rectangle(px + 18, ly - 1, nw, 16)));
                px += 18 + nw + 8;
            }

            // Status badges
            ly += 18 + 7;
            int sx = x;
            var badgeFont = AppFonts.Get(8f, FontStyle.Bold);
            foreach (var (text, color) in StatusLegend)
            {
                int bw = TextRenderer.MeasureText(text, badgeFont).Width + 12;
                var badge = new Label
                {
                    Text = text,
                    Font = badgeFont,
                    ForeColor = UiStyle.TextPrimary,
                    BackColor = color,
                    Location = new Point(sx, ly),
                    Size = new Size(bw, 15),
                    TextAlign = ContentAlignment.MiddleCenter
                };
                UiStyle.ApplyRoundedRegion(badge, 3);
                card.Controls.Add(badge);
                sx += bw + 6;
            }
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
                UseMnemonic = false
            };
        }

        /// <summary>Self-painting rounded accent badge (same trick as
        /// ResumeWindow) — child labels would not be clipped by a parent region.</summary>
        private sealed class AccentBadge : Label
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(UiStyle.NotchBar);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

                var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
                using var path = UiStyle.RoundedRectPath(bounds, 4);
                using var brush = new SolidBrush(UiStyle.Accent);
                e.Graphics.FillPath(brush, path);

                TextRenderer.DrawText(
                    e.Graphics, Text, Font, ClientRectangle, ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }
}
