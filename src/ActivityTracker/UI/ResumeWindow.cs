using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using ActivityTracker.Database;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Centered activity resume window using the same visual language as
    /// ResumeNotification, NoteDialog and HotkeyOverlay:
    /// black header, dark card surfaces, subtle borders, rounded corners,
    /// shared UiStyle colors and Segoe UI typography.
    /// </summary>
    public class ResumeWindow : Form
    {
        private const int WindowWidth = 700;
        private const int WindowHeight = 550;

        private const int OuterPadding = 10;
        private const int HeaderHeight = 42;
        private const int CardRadius = 14;
        private const int ContentPadding = 12;
        private const int HeaderGap = 8;

        private readonly SQLiteDatabase _database;
        private TextBox? _box;

        public ResumeWindow(SQLiteDatabase database)
        {
            _database = database;
            InitializeComponent();
            LoadResumeData();
        }

        private void InitializeComponent()
        {
            SuspendLayout();

            Text = "Activity Tracker - Last Activity";
            Width = WindowWidth;
            Height = WindowHeight;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = UiStyle.Background;
            DoubleBuffered = true;

            // ---------------------------------------------------------
            // Header
            // ---------------------------------------------------------

            var headerPanel = new Panel
            {
                Location = new Point(OuterPadding, OuterPadding),
                Size = new Size(WindowWidth - OuterPadding * 2, HeaderHeight),
                BackColor = UiStyle.NotchBar
            };

            UiStyle.ApplyRoundedRegion(headerPanel, CardRadius);

            var headerLabel = new Label
            {
                Text = "Resume",
                Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(14, 0),
                Size = new Size(180, HeaderHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.NotchBar
            };

            headerPanel.Controls.Add(headerLabel);

            var subtitleLabel = new Label
            {
                Text = "Last activity",
                Font = new Font("Segoe UI", 8f),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(88, 0),
                Size = new Size(150, HeaderHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.NotchBar
            };

            headerPanel.Controls.Add(subtitleLabel);

            var closeGlyph = UiStyle.CreateCloseGlyph(() => Close());
            closeGlyph.Size = new Size(28, 28);
            closeGlyph.Location = new Point(headerPanel.Width - 34, 7);
            closeGlyph.BackColor = UiStyle.NotchBar;
            headerPanel.Controls.Add(closeGlyph);

            UiStyle.MakeDraggable(this, headerPanel);
            UiStyle.MakeDraggable(this, headerLabel);
            UiStyle.MakeDraggable(this, subtitleLabel);

            // ---------------------------------------------------------
            // Content card
            // ---------------------------------------------------------

            int cardTop = OuterPadding + HeaderHeight + HeaderGap;
            int cardHeight = WindowHeight - cardTop - OuterPadding;

            var contentCard = new Panel
            {
                Location = new Point(OuterPadding, cardTop),
                Size = new Size(WindowWidth - OuterPadding * 2, cardHeight),
                BackColor = UiStyle.CardBackground
            };

            UiStyle.ApplyRoundedRegion(contentCard, CardRadius);

            contentCard.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.ContainerBorder, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, contentCard.Width - 1, contentCard.Height - 1),
                    CardRadius);

                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawPath(pen, path);
            };

            // Small section label keeps the hierarchy consistent with
            // the "Last activity", "Latest notes", etc. cards.
            var sectionLabel = new Label
            {
                Text = "Activity details",
                Font = new Font("Segoe UI Semibold", 8f, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(ContentPadding, 8),
                Size = new Size(contentCard.Width - ContentPadding * 2, 20),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.CardBackground
            };

            contentCard.Controls.Add(sectionLabel);

            // Inner text surface. It remains monospace because commands,
            // paths and Git output benefit from fixed-width alignment.
            _box = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                ReadOnly = true,
                Font = new Font("Consolas", 9.5f),
                BackColor = UiStyle.BackgroundAlt,
                ForeColor = UiStyle.TextPrimary,
                BorderStyle = BorderStyle.None,
                Location = new Point(ContentPadding, 31),
                Size = new Size(
                    contentCard.Width - ContentPadding * 2,
                    contentCard.Height - 43),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                         AnchorStyles.Left | AnchorStyles.Right,
            };

            contentCard.Controls.Add(_box);

            // Subtle inner border around the text surface.
            _box.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.Border, 1f);
                e.Graphics.DrawRectangle(
                    pen,
                    0,
                    0,
                    _box.Width - 1,
                    _box.Height - 1);
            };

            Controls.Add(contentCard);
            Controls.Add(headerPanel);

            Resize += (s, e) => ApplyWindowRegion();

            Shown += (s, e) =>
            {
                ApplyWindowRegion();
                _box?.Select(0, 0);
                ActiveControl = null;
                Activate();
            };

            UiStyle.CloseOnEscape(this);

            FormClosed += (s, e) =>
            {
                Region?.Dispose();
            };

            ResumeLayout(false);
        }

        private void ApplyWindowRegion()
        {
            UiStyle.ApplyRoundedRegion(this, CardRadius);
        }

        private void LoadResumeData()
        {
            var sb = new StringBuilder();

            var recentCommands = _database.GetRecentCommands(200);
            var recentApps = _database.GetRecentAppActivity(5);
            var recentCopies = _database.GetRecentCopyActions(5);

            if (recentCommands.Count > 0)
            {
                var lastEntry = recentCommands[0];
                var lastDir = lastEntry.Directory;
                var ago = DateTime.Now - lastEntry.Timestamp;

                sb.AppendLine(
                    $"Resuming from {ago.ToString(@"hh\:mm\:ss")} ago");
                sb.AppendLine($"Last directory: {lastDir}");
                sb.AppendLine();

                var lastNote = _database.GetRecentNotes(1);

                if (lastNote.Count > 0)
                {
                    sb.AppendLine(
                        $"Last note: \"{lastNote[0].Text}\"  ({lastNote[0].Timestamp})");
                    sb.AppendLine();
                }
            }
            else
            {
                sb.AppendLine("No terminal activity logged yet.");
                sb.AppendLine();
            }

            if (recentApps.Count > 0)
            {
                sb.AppendLine($"Last {recentApps.Count} app/window switches:");

                foreach (var app in recentApps)
                {
                    var plainTitle =
                        Migration.UnprotectTitle(app.TitleEncrypted);

                    sb.AppendLine(
                        $"  [{app.Timestamp.ToString("HH\\:mm\\:ss")}] " +
                        $"{app.AppName} - {plainTitle}");
                }

                sb.AppendLine();
            }

            if (recentCommands.Count > 0)
            {
                sb.AppendLine("Last 8 commands:");

                var commands = _database.GetRecentCommands(8);

                foreach (var cmd in commands)
                {
                    sb.AppendLine(
                        $"  [{cmd.Timestamp.ToString("HH\\:mm\\:ss")}] {cmd.Command}");
                }

                sb.AppendLine();

                var lastDir = recentCommands[0].Directory;

                if (Directory.Exists(lastDir))
                {
                    sb.AppendLine(
                        $"Recently modified files in {lastDir}:");

                    try
                    {
                        var files = Directory.GetFiles(
                                lastDir,
                                "*",
                                SearchOption.AllDirectories)
                            .OrderByDescending(f => File.GetLastWriteTime(f))
                            .Take(8);

                        foreach (var file in files)
                        {
                            sb.AppendLine(
                                $"  {File.GetLastWriteTime(file)}  {file}");
                        }
                    }
                    catch
                    {
                        sb.AppendLine("  (couldn't scan directory)");
                    }

                    sb.AppendLine();

                    var gitDir = Path.Combine(lastDir, ".git");

                    if (Directory.Exists(gitDir))
                    {
                        sb.AppendLine($"Git status ({lastDir}):");

                        try
                        {
                            var psi = new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = "git",
                                Arguments = "status --short",
                                WorkingDirectory = lastDir,
                                RedirectStandardOutput = true,
                                UseShellExecute = false,
                                CreateNoWindow = true
                            };

                            using var process =
                                System.Diagnostics.Process.Start(psi);

                            if (process != null)
                            {
                                var output =
                                    process.StandardOutput.ReadToEnd();

                                process.WaitForExit();
                                sb.AppendLine(output);
                            }
                        }
                        catch
                        {
                            sb.AppendLine("  (git not available)");
                        }
                    }
                }
            }

            if (recentCopies.Count > 0)
            {
                sb.AppendLine(
                    $"Last {recentCopies.Count} clipboard copies:");

                foreach (var copy in recentCopies)
                {
                    sb.AppendLine(
                        $"  [{copy.Timestamp.ToString("HH\\:mm\\:ss")}] {copy.Text}");
                }

                sb.AppendLine();
            }

            if (_box != null)
                _box.Text = sb.ToString();
        }
    }
}
