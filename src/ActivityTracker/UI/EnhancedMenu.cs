using System;
using System.Drawing;
using System.Windows.Forms;
using ActivityTracker.Database;
using ActivityTracker.Win32;
using Timer = System.Windows.Forms.Timer;

namespace ActivityTracker.UI
{
    public class EnhancedMenu : Form
    {
        private readonly SQLiteDatabase _database;
        private readonly string _appDataPath;
        private Timer? _closeTimer;
        private Timer? _outsideTimer;
        private Timer? _fadeTimer;
        private float _opacity = 0f;
        private bool _isClosing = false;

        public EnhancedMenu(SQLiteDatabase database, string appDataPath)
        {
            _database = database;
            _appDataPath = appDataPath;
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            this.SuspendLayout();

            this.Text = "";
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.StartPosition = FormStartPosition.Manual;
            this.BackColor = Color.White;
            this.Width = 300;

            // Add shadow effect using DWM
            this.Shown += (s, e) =>
            {
                var margins = new Win32Interop.MARGINS
                {
                    cxLeftWidth = -1,
                    cxRightWidth = -1,
                    cyTopHeight = -1,
                    cyBottomHeight = -1
                };
                Win32Interop.DwmExtendFrameIntoClientArea(this.Handle, ref margins);
            };

            // Add border
            this.Paint += (s, e) =>
            {
                var pen = new Pen(Color.FromArgb(208, 208, 208), 1);
                e.Graphics.DrawRectangle(pen, 0, 0, this.Width - 1, this.Height - 1);
                pen.Dispose();
            };

            // Main panel for content
            var mainPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Padding = new Padding(10)
            };
            this.Controls.Add(mainPanel);

            int yPos = 0;

            // Section 1: Recent Activity (Last 5 commands)
            var recentCommands = _database.GetRecentCommands(5);
            if (recentCommands.Count > 0)
            {
                var header = CreateSectionHeader("RECENT ACTIVITY");
                header.Location = new Point(0, yPos);
                mainPanel.Controls.Add(header);
                yPos += header.Height;

                foreach (var cmd in recentCommands)
                {
                    var icon = IconGenerator.CreateCmdIcon();
                    var timestamp = cmd.Timestamp.ToString("HH:mm:ss");
                    var text = cmd.Command.Length > 50 ? cmd.Command.Substring(0, 50) + "..." : cmd.Command;
                    var displayText = $"{timestamp} CMD: {text}";

                    var item = CreateMenuItem(icon, displayText, false, false);
                    item.Location = new Point(0, yPos);
                    mainPanel.Controls.Add(item);
                    yPos += item.Height;
                }

                var separator = CreateSeparator();
                separator.Location = new Point(0, yPos);
                mainPanel.Controls.Add(separator);
                yPos += separator.Height + 5;
            }

            // Section 2: Last 2 Notes (highlighted)
            var recentNotes = _database.GetRecentNotes(2);
            if (recentNotes.Count > 0)
            {
                var header = CreateSectionHeader("RECENT NOTES");
                header.Location = new Point(0, yPos);
                mainPanel.Controls.Add(header);
                yPos += header.Height;

                foreach (var note in recentNotes)
                {
                    var icon = IconGenerator.CreateNoteIcon();
                    var timestamp = note.Timestamp.ToString("HH:mm:ss");
                    var text = note.Text.Length > 50 ? note.Text.Substring(0, 50) + "..." : note.Text;
                    var displayText = $"{timestamp} {text}";

                    var item = CreateMenuItem(icon, displayText, true, true);
                    item.Location = new Point(0, yPos);
                    mainPanel.Controls.Add(item);
                    yPos += item.Height;
                }

                var separator = CreateSeparator();
                separator.Location = new Point(0, yPos);
                mainPanel.Controls.Add(separator);
                yPos += separator.Height + 5;
            }

            // Section 3: Standard Actions
            var itemResume = CreateMenuItem(IconGenerator.CreateActivityIcon(), "Show Last Activity", true, false);
            itemResume.Location = new Point(0, yPos);
            itemResume.Click += (s, e) =>
            {
                _outsideTimer?.Stop();
                _closeTimer?.Stop();
                this.Close();
                new ResumeWindow(_database).ShowDialog();
            };
            mainPanel.Controls.Add(itemResume);
            yPos += itemResume.Height;

            var itemNote = CreateMenuItem(IconGenerator.CreateAddIcon(), "Add Note...", true, false);
            itemNote.Location = new Point(0, yPos);
            itemNote.Click += (s, e) =>
            {
                _outsideTimer?.Stop();
                _closeTimer?.Stop();
                this.Close();
                var noteDialog = new NoteDialog(_database);
                if (noteDialog.ShowDialog() == DialogResult.OK)
                {
                    // Show balloon notification
                }
            };
            mainPanel.Controls.Add(itemNote);
            yPos += itemNote.Height;

            var separator2 = CreateSeparator();
            separator2.Location = new Point(0, yPos);
            mainPanel.Controls.Add(separator2);
            yPos += separator2.Height + 5;

            var itemLog = CreateMenuItem(IconGenerator.CreateFolderIcon(), "Open Log Folder", true, false);
            itemLog.Location = new Point(0, yPos);
            itemLog.Click += (s, e) =>
            {
                _outsideTimer?.Stop();
                _closeTimer?.Stop();
                this.Close();
                System.Diagnostics.Process.Start("explorer.exe", _appDataPath);
            };
            mainPanel.Controls.Add(itemLog);
            yPos += itemLog.Height;

            var itemExit = CreateMenuItem(IconGenerator.CreateExitIcon(), "Exit", true, false);
            itemExit.Location = new Point(0, yPos);
            itemExit.Click += (s, e) =>
            {
                _outsideTimer?.Stop();
                _closeTimer?.Stop();
                this.Close();
                Application.Exit();
            };
            mainPanel.Controls.Add(itemExit);
            yPos += itemExit.Height;

            // Set form height based on content
            this.Height = yPos + 15;

            // KeyDown for Escape
            this.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    CloseWithAnimation();
                }
            };

            this.FormClosed += (s, e) =>
            {
                _closeTimer?.Stop();
                _outsideTimer?.Stop();
                _fadeTimer?.Stop();
            };

            this.ResumeLayout(false);
        }

        public void Show(Point mousePos)
        {
            // Position form above cursor, centered horizontally
            int xPos = mousePos.X - (this.Width / 2);
            int yPos = mousePos.Y - this.Height - 5;
            this.Location = new Point(xPos, yPos);

            // Ensure form doesn't go off-screen
            var screen = Screen.PrimaryScreen.WorkingArea;
            if (this.Right > screen.Right)
            {
                this.Location = new Point(screen.Right - this.Width, this.Location.Y);
            }
            if (this.Bottom > screen.Bottom)
            {
                this.Location = new Point(this.Location.X, screen.Bottom - this.Height);
            }
            if (this.Top < screen.Top)
            {
                this.Location = new Point(this.Location.X, mousePos.Y + 20);
            }
            if (this.Left < screen.Left)
            {
                this.Location = new Point(screen.Left, this.Location.Y);
            }

            // Show with fade-in animation
            this.Opacity = 0;
            this.Show();
            FadeIn();

            // Auto-close timeout (30 seconds)
            _closeTimer = new Timer { Interval = 30000 };
            _closeTimer.Tick += (s, e) => CloseWithAnimation();
            _closeTimer.Start();

            // Reset timer on mouse move
            this.MouseMove += (s, e) =>
            {
                _closeTimer?.Stop();
                _closeTimer?.Start();
            };

            // Click outside detection
            _outsideTimer = new Timer { Interval = 100 };
            _outsideTimer.Tick += (s, e) =>
            {
                var mousePos = Cursor.Position;
                var formRect = this.RectangleToScreen(this.ClientRectangle);

                if (!formRect.Contains(mousePos))
                {
                    if (Control.MouseButtons != MouseButtons.None)
                    {
                        CloseWithAnimation();
                    }
                }
            };
            _outsideTimer.Start();
        }

        private void FadeIn()
        {
            _opacity = 0f;
            _fadeTimer = new Timer { Interval = 15 };
            _fadeTimer.Tick += (s, e) =>
            {
                if (_opacity < 1f)
                {
                    _opacity = Math.Min(1f, _opacity + 0.1f);
                    this.Opacity = _opacity;
                }
                else
                {
                    _fadeTimer?.Stop();
                }
            };
            _fadeTimer.Start();
        }

        private void CloseWithAnimation()
        {
            if (_isClosing) return;
            _isClosing = true;

            _closeTimer?.Stop();
            _outsideTimer?.Stop();

            _opacity = 1f;
            _fadeTimer = new Timer { Interval = 15 };
            _fadeTimer.Tick += (s, e) =>
            {
                if (_opacity > 0f)
                {
                    _opacity = Math.Max(0f, _opacity - 0.15f);
                    this.Opacity = _opacity;
                }
                else
                {
                    _fadeTimer?.Stop();
                    this.Close();
                }
            };
            _fadeTimer.Start();
        }

        private Panel CreateSectionHeader(string text)
        {
            var panel = new Panel
            {
                Height = 28,
                Width = 280,
                BackColor = Color.FromArgb(245, 245, 245)
            };

            var label = new Label
            {
                Text = text,
                Location = new Point(10, 5),
                Size = new Size(260, 18),
                Font = new Font("Segoe UI", 8, FontStyle.Bold),
                ForeColor = Color.FromArgb(102, 102, 102),
                TextAlign = ContentAlignment.MiddleLeft
            };
            panel.Controls.Add(label);

            return panel;
        }

        private Panel CreateMenuItem(Bitmap icon, string text, bool enabled, bool highlighted)
        {
            var panel = new Panel
            {
                Height = 36,
                Width = 280,
                BackColor = highlighted ? Color.FromArgb(230, 245, 255) : Color.White
            };

            var pictureBox = new PictureBox
            {
                Image = icon,
                Size = new Size(20, 20),
                Location = new Point(10, 8),
                SizeMode = PictureBoxSizeMode.Zoom
            };
            panel.Controls.Add(pictureBox);

            var label = new Label
            {
                Text = text,
                Location = new Point(40, 8),
                Size = new Size(230, 20),
                Font = new Font("Segoe UI", 9),
                ForeColor = enabled ? Color.FromArgb(51, 51, 51) : Color.Gray,
                TextAlign = ContentAlignment.MiddleLeft
            };
            panel.Controls.Add(label);

            if (enabled && !highlighted)
            {
                panel.MouseEnter += (s, e) => panel.BackColor = Color.FromArgb(229, 243, 255);
                panel.MouseLeave += (s, e) => panel.BackColor = Color.White;
                panel.Cursor = Cursors.Hand;
            }

            return panel;
        }

        private Panel CreateSeparator()
        {
            var panel = new Panel
            {
                Height = 1,
                Width = 280,
                BackColor = Color.FromArgb(208, 208, 208)
            };
            return panel;
        }
    }
}
