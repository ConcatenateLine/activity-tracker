using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ActivityTracker.Database;

namespace ActivityTracker.UI
{
    public class ResumeWindow : Form
    {
        private readonly SQLiteDatabase _database;

        public ResumeWindow(SQLiteDatabase database)
        {
            _database = database;
            InitializeComponent();
            LoadResumeData();
        }

        private void InitializeComponent()
        {
            this.SuspendLayout();

            this.Text = "Activity Tracker - Last Activity";
            this.Width = 700;
            this.Height = 550;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.None;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.BackColor = UiStyle.Background;

            // Header (draggable, since we have no OS title bar anymore)
            var headerPanel = new Panel
            {
                Height = 44,
                Dock = DockStyle.Top,
                BackColor = UiStyle.BackgroundAlt
            };

            var headerLabel = new Label
            {
                Text = "Activity Tracker",
                Font = new Font("Segoe UI", 11, FontStyle.Bold),
                ForeColor = Color.White,
                Padding = new Padding(15, 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                Dock = DockStyle.Fill
            };
            headerPanel.Controls.Add(headerLabel);

            var closeGlyph = UiStyle.CreateCloseGlyph(() => this.Close());
            closeGlyph.Dock = DockStyle.Right;
            headerPanel.Controls.Add(closeGlyph);

            UiStyle.MakeDraggable(this, headerPanel);
            UiStyle.MakeDraggable(this, headerLabel);

            // Content text box - monospace reads better for commands/paths/logs
            var box = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                ReadOnly = true,
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 9.5f),
                BackColor = UiStyle.BackgroundAlt,
                ForeColor = UiStyle.TextPrimary,
                BorderStyle = BorderStyle.None
            };

            // A slim content wrapper gives the textbox breathing room from
            // the rounded edges instead of butting right up against them.
            var contentPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 10, 12, 12),
                BackColor = UiStyle.Background
            };
            contentPanel.Controls.Add(box);

            this.Controls.Add(contentPanel);
            this.Controls.Add(headerPanel);

            this.Resize += (s, e) => UiStyle.ApplyRoundedRegion(this);
            this.Shown += (s, e) =>
            {
                UiStyle.ApplyRoundedRegion(this);
                UiStyle.ApplyDropShadow(this);
                this.Activate();
            };

            // ResumeWindow has no CancelButton (it's not really a
            // confirm/cancel dialog), so Escape needs explicit wiring here.
            UiStyle.CloseOnEscape(this);

            this.FormClosed += (s, e) => this.Region?.Dispose();

            this.ResumeLayout(false);
        }

        private void LoadResumeData()
        {
            var sb = new System.Text.StringBuilder();

            var recentCommands = _database.GetRecentCommands(200);
            var recentApps = _database.GetRecentAppActivity(5);
            var recentCopies = _database.GetRecentCopyActions(5);

            if (recentCommands.Count > 0)
            {
                var lastEntry = recentCommands[0];
                var lastDir = lastEntry.Directory;
                var ago = DateTime.Now - lastEntry.Timestamp;

                sb.AppendLine($"Resuming from {ago.ToString(@"hh\:mm\:ss")} ago");
                sb.AppendLine($"Last directory: {lastDir}");
                sb.AppendLine();

                var lastNote = _database.GetRecentNotes(1);
                if (lastNote.Count > 0)
                {
                    sb.AppendLine($"Last note: \"{lastNote[0].Text}\"  ({lastNote[0].Timestamp})");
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
                    var plainTitle = Migration.UnprotectTitle(app.TitleEncrypted);
                    sb.AppendLine($"  [{app.Timestamp.ToString("HH:mm:ss")}] {app.AppName} - {plainTitle}");
                }
                sb.AppendLine();
            }

            if (recentCommands.Count > 0)
            {
                sb.AppendLine("Last 8 commands:");
                var commands = _database.GetRecentCommands(8);
                foreach (var cmd in commands)
                {
                    sb.AppendLine($"  [{cmd.Timestamp.ToString("HH:mm:ss")}] {cmd.Command}");
                }
                sb.AppendLine();

                var lastDir = recentCommands[0].Directory;
                if (Directory.Exists(lastDir))
                {
                    sb.AppendLine($"Recently modified files in {lastDir}:");
                    try
                    {
                        var files = Directory.GetFiles(lastDir, "*", SearchOption.AllDirectories)
                            .OrderByDescending(f => File.GetLastWriteTime(f))
                            .Take(8);

                        foreach (var file in files)
                        {
                            sb.AppendLine($"  {File.GetLastWriteTime(file)}  {file}");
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
                            using var process = System.Diagnostics.Process.Start(psi);
                            var output = process.StandardOutput.ReadToEnd();
                            process.WaitForExit();
                            sb.AppendLine(output);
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
                sb.AppendLine($"Last {recentCopies.Count} clipboard copies:");
                foreach (var copy in recentCopies)
                {
                    sb.AppendLine($"  [{copy.Timestamp.ToString("HH:mm:ss")}] {copy.Text}");
                }
                sb.AppendLine();
            }

            // Content is now nested one level deeper (contentPanel -> box)
            // compared to the old flat Controls[0] lookup.
            var box = ((Panel)this.Controls[0]).Controls.OfType<TextBox>().FirstOrDefault();
            if (box != null)
            {
                box.Text = sb.ToString();
            }
        }
    }
}
