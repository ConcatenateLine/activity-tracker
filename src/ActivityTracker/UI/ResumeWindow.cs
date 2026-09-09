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
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.FromArgb(245, 245, 245);

            // Header panel
            var headerPanel = new Panel
            {
                Height = 50,
                Dock = DockStyle.Top,
                BackColor = Color.FromArgb(0, 120, 212)
            };

            var headerLabel = new Label
            {
                Text = "Activity Tracker",
                Font = new Font("Segoe UI", 12, FontStyle.Bold),
                ForeColor = Color.White,
                Padding = new Padding(15, 15, 0, 0),
                Dock = DockStyle.Fill
            };
            headerPanel.Controls.Add(headerLabel);

            // Content text box
            var box = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                ReadOnly = true,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 10),
                BackColor = Color.White,
                ForeColor = Color.FromArgb(51, 51, 51),
                Padding = new Padding(15),
                BorderStyle = BorderStyle.None
            };

            this.Controls.Add(box);
            this.Controls.Add(headerPanel);
            this.Shown += (s, e) => this.Activate();

            this.ResumeLayout(false);
        }

        private void LoadResumeData()
        {
            var sb = new System.Text.StringBuilder();

            var recentCommands = _database.GetRecentCommands(200);
            var recentApps = _database.GetRecentAppActivity(5);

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

            var box = this.Controls[0] as TextBox;
            if (box != null)
            {
                box.Text = sb.ToString();
            }
        }
    }
}
