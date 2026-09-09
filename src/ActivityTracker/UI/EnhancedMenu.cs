using System;
using System.Drawing;
using System.Windows.Forms;
using ActivityTracker.Database;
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
            this.BackColor = UiStyle.Background;
            this.Width = 300;

            // Shadow effect
            this.Shown += (s, e) =>
            {
                UiStyle.ApplyDropShadow(this);
                UiStyle.ApplyRoundedRegion(this);
            };
            this.Resize += (s, e) => UiStyle.ApplyRoundedRegion(this);

            // Border
            this.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.Border, 1);
                e.Graphics.DrawRectangle(pen, 0, 0, this.Width - 1, this.Height - 1);
            };

            // Flow panel for stacking items
            var flowPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(0),
                BackColor = UiStyle.Background
            };
            this.Controls.Add(flowPanel);

            // Section 1: Recent Activity
            var recentCommands = _database.GetRecentCommands(5);
            if (recentCommands.Count > 0)
            {
                flowPanel.Controls.Add(CreateSectionHeader("RECENT ACTIVITY"));
                foreach (var cmd in recentCommands)
                {
                    var icon = IconGenerator.CreateCmdIcon();
                    var timestamp = cmd.Timestamp.ToString("HH:mm:ss");
                    var text = cmd.Command.Length > 50 ? cmd.Command.Substring(0, 50) + "..." : cmd.Command;
                    var displayText = $"{timestamp} CMD: {text}";
                    flowPanel.Controls.Add(CreateMenuItem(icon, displayText, () => { }, false));
                }
                flowPanel.Controls.Add(CreateSeparator());
            }

            // Section 2: Recent Notes
            var recentNotes = _database.GetRecentNotes(2);
            if (recentNotes.Count > 0)
            {
                flowPanel.Controls.Add(CreateSectionHeader("RECENT NOTES"));
                foreach (var note in recentNotes)
                {
                    var icon = IconGenerator.CreateNoteIcon();
                    var timestamp = note.Timestamp.ToString("HH:mm:ss");
                    var text = note.Text.Length > 50 ? note.Text.Substring(0, 50) + "..." : note.Text;
                    var displayText = $"{timestamp} {text}";
                    flowPanel.Controls.Add(CreateMenuItem(icon, displayText, () => { }, true));
                }
                flowPanel.Controls.Add(CreateSeparator());
            }

            // Section 3: Actions
            flowPanel.Controls.Add(CreateMenuItem(
                IconGenerator.CreateActivityIcon(),
                "&Show Last Activity", // Alt+S
                () => { CloseWithAnimation(() => new ResumeWindow(_database).ShowDialog()); }
            ));

            flowPanel.Controls.Add(CreateMenuItem(
                IconGenerator.CreateAddIcon(),
                "&Add Note...", // Alt+A
                () => { CloseWithAnimation(() =>
                {
                    var dlg = new NoteDialog(_database);
                    if (dlg.ShowDialog() == DialogResult.OK) { }
                }); }
            ));

            flowPanel.Controls.Add(CreateSeparator());

            flowPanel.Controls.Add(CreateMenuItem(
                IconGenerator.CreateFolderIcon(),
                "&Open Log Folder", // Alt+O
                () => { CloseWithAnimation(() => System.Diagnostics.Process.Start("explorer.exe", _appDataPath)); }
            ));

            flowPanel.Controls.Add(CreateMenuItem(
                IconGenerator.CreateExitIcon(),
                "E&xit", // Alt+X
                () => { CloseWithAnimation(() => Application.Exit()); }
            ));

            this.Height = flowPanel.PreferredSize.Height + 15;

            // Guaranteed cleanup no matter how/why the form closes
            this.FormClosed += (s, e) =>
            {
                _closeTimer?.Stop();
                _closeTimer?.Dispose();
                _closeTimer = null;

                _outsideTimer?.Stop();
                _outsideTimer?.Dispose();
                _outsideTimer = null;

                _fadeTimer?.Stop();
                _fadeTimer?.Dispose();
                _fadeTimer = null;

                this.Region?.Dispose();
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
                if (this.IsDisposed || !this.IsHandleCreated) return;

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
                if (this.IsDisposed) { _fadeTimer?.Stop(); return; }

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

        /// <summary>
        /// Fades the menu out, then closes it. If <paramref name="onClosed"/>
        /// is provided, it runs only after the form has actually closed -
        /// same completion-callback pattern used by HotkeyOverlay.
        /// </summary>
        private void CloseWithAnimation(Action? onClosed = null)
        {
            if (_isClosing)
            {
                onClosed?.Invoke();
                return;
            }
            _isClosing = true;

            _closeTimer?.Stop();
            _outsideTimer?.Stop();

            _opacity = 1f;
            _fadeTimer = new Timer { Interval = 15 };
            _fadeTimer.Tick += (s, e) =>
            {
                if (this.IsDisposed) { _fadeTimer?.Stop(); return; }

                if (_opacity > 0f)
                {
                    _opacity = Math.Max(0f, _opacity - 0.15f);
                    this.Opacity = _opacity;
                }
                else
                {
                    _fadeTimer?.Stop();
                    this.Close();        // triggers FormClosed cleanup above
                    onClosed?.Invoke();  // now safe: menu is fully gone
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
                BackColor = UiStyle.BackgroundAlt
            };

            var label = new Label
            {
                Text = text,
                Location = new Point(10, 5),
                Size = new Size(260, 18),
                Font = new Font("Segoe UI", 8, FontStyle.Bold),
                ForeColor = UiStyle.TextSecondary,
                TextAlign = ContentAlignment.MiddleLeft
            };
            panel.Controls.Add(label);

            return panel;
        }

        private Panel CreateMenuItem(Bitmap icon, string text, Action onClick, bool highlighted = false)
        {
            var baseColor = highlighted ? UiStyle.BackgroundAlt : UiStyle.Background;

            var panel = new Panel
            {
                Height = 36,
                Width = 280,
                BackColor = baseColor,
                Cursor = Cursors.Hand,
                Margin = new Padding(0)
            };

            var pictureBox = new PictureBox
            {
                Image = icon,
                Size = new Size(20, 20),
                Location = new Point(10, 8),
                SizeMode = PictureBoxSizeMode.Zoom,
                Cursor = Cursors.Hand
            };

            var label = new Label
            {
                Text = text,
                Location = new Point(40, 8),
                Size = new Size(230, 20),
                Font = new Font("Segoe UI", 9),
                ForeColor = UiStyle.TextPrimary,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = true, // enables Alt+Key shortcuts
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };

            // Unified click handling
            panel.Click += (s, e) => onClick();
            label.Click += (s, e) => onClick();
            pictureBox.Click += (s, e) => onClick();

            // Hover effect on panel
            panel.MouseEnter += (s, e) => panel.BackColor = UiStyle.HoverBackground;
            panel.MouseLeave += (s, e) => panel.BackColor = baseColor;

            // Hover effect on label (for when hovering over text)
            label.MouseEnter += (s, e) => panel.BackColor = UiStyle.HoverBackground;
            label.MouseLeave += (s, e) => panel.BackColor = baseColor;

            // Hover effect on pictureBox (for when hovering over icon)
            pictureBox.MouseEnter += (s, e) => panel.BackColor = UiStyle.HoverBackground;
            pictureBox.MouseLeave += (s, e) => panel.BackColor = baseColor;

            panel.Controls.Add(pictureBox);
            panel.Controls.Add(label);

            return panel;
        }

        private Panel CreateSeparator()
        {
            var panel = new Panel
            {
                Height = 1,
                Width = 280,
                BackColor = UiStyle.Divider
            };
            return panel;
        }
    }
}
