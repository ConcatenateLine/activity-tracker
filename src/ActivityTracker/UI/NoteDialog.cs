using System;
using System.Drawing;
using System.Windows.Forms;
using ActivityTracker.Database;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Dark card-style dialog for creating a note.
    /// Follows the same visual language as ResumeNotification and HotkeyOverlay:
    /// black header, dark card surface, subtle borders, rounded corners,
    /// Segoe UI typography and the shared UiStyle palette.
    /// </summary>
    public class NoteDialog : Form
    {
        private const int MaxNoteLength = 50;

        private const int DialogWidth = 420;
        private const int DialogHeight = 210;
        private const int HeaderHeight = 42;
        private const int CardRadius = 14;
        private const int OuterPadding = 10;
        private const int ContentPadding = 12;

        private readonly SQLiteDatabase _database;

        private TextBox? _textBox;
        private Label? _counterLabel;
        private Button? _okButton;

        public string NoteText { get; private set; } = string.Empty;

        // == Singleton pattern for NoteDialog ==
        private static NoteDialog? _currentInstance;

        public static void ShowSingle(
            SQLiteDatabase database,
            IWin32Window? owner = null,
            NotifyIcon? trayIcon = null)
        {
            if (_currentInstance is { IsDisposed: false })
            {
                if (_currentInstance.WindowState == FormWindowState.Minimized)
                    _currentInstance.WindowState = FormWindowState.Normal;

                _currentInstance.Activate();
                _currentInstance.BringToFront();
                return;
            }

            _currentInstance = new NoteDialog(database);

            try
            {
                var result = owner != null
                    ? _currentInstance.ShowDialog(owner)
                    : _currentInstance.ShowDialog();

                if (result == DialogResult.OK)
                {
                    trayIcon?.ShowBalloonTip(
                        1000,
                        "Note",
                        "Note saved successfully",
                        ToolTipIcon.Info);
                }
            }
            finally
            {
                // ShowDialog blocks until closed, so by the time we get here
                // the window is already gone — this is a safety net in case
                // FormClosed didn't already clear it.
                _currentInstance = null;
            }
        }

        public NoteDialog(SQLiteDatabase database)
        {
            _database = database;
            InitializeComponent();

            FormClosed += (s, e) =>   // subscription #1
            {
                Region?.Dispose();
                if (_currentInstance == this)
                    _currentInstance = null;
            };
        }

        private void InitializeComponent()
        {
            SuspendLayout();

            Text = "Add Note";
            Width = DialogWidth;
            Height = DialogHeight;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = UiStyle.Background;
            DoubleBuffered = true;

            // ---------------------------------------------------------
            // Header
            // ---------------------------------------------------------

            var header = new Panel
            {
                Location = new Point(OuterPadding, OuterPadding),
                Size = new Size(DialogWidth - OuterPadding * 2, HeaderHeight),
                BackColor = UiStyle.NotchBar
            };

            UiStyle.ApplyRoundedRegion(header, CardRadius);

            var title = new Label
            {
                Text = "Add Note",
                Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
                ForeColor = UiStyle.TextPrimary,
                Location = new Point(14, 0),
                Size = new Size(150, HeaderHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.NotchBar
            };

            header.Controls.Add(title);

            var closeGlyph = UiStyle.CreateCloseGlyph(CloseDialog);
            closeGlyph.Size = new Size(28, 28);
            closeGlyph.Location = new Point(header.Width - 34, 7);
            closeGlyph.BackColor = UiStyle.NotchBar;
            header.Controls.Add(closeGlyph);

            // ---------------------------------------------------------
            // Main content card
            // ---------------------------------------------------------

            int cardTop = OuterPadding + HeaderHeight + 8;
            int cardHeight = DialogHeight - cardTop - OuterPadding;

            var card = new Panel
            {
                Location = new Point(OuterPadding, cardTop),
                Size = new Size(DialogWidth - OuterPadding * 2, cardHeight),
                BackColor = UiStyle.CardBackground
            };

            UiStyle.ApplyRoundedRegion(card, CardRadius);

            card.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.ContainerBorder, 1f);
                using var path = UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, card.Width - 1, card.Height - 1),
                    CardRadius);

                e.Graphics.SmoothingMode =
                    System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                e.Graphics.DrawPath(pen, path);
            };

            // Prompt
            var prompt = new Label
            {
                Text = "What are you working on?",
                Location = new Point(ContentPadding, 9),
                Size = new Size(card.Width - ContentPadding * 2, 20),
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = UiStyle.TextSecondary,
                BackColor = UiStyle.CardBackground
            };

            card.Controls.Add(prompt);

            // Input
            _textBox = new TextBox
            {
                Location = new Point(ContentPadding, 31),
                Size = new Size(card.Width - ContentPadding * 2, 28),
                Font = new Font("Segoe UI", 10f),
                BackColor = UiStyle.BackgroundAlt,
                ForeColor = UiStyle.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                MaxLength = MaxNoteLength
            };

            card.Controls.Add(_textBox);

            // Character counter
            _counterLabel = new Label
            {
                Text = $"0/{MaxNoteLength}",
                Location = new Point(ContentPadding, 61),
                Size = new Size(card.Width - ContentPadding * 2, 18),
                Font = new Font("Segoe UI", 8f),
                ForeColor = UiStyle.TextSecondary,
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = UiStyle.CardBackground
            };

            card.Controls.Add(_counterLabel);

            // Cancel
            var cancelButton = new Button
            {
                Text = "Cancel",
                Location = new Point(card.Width - 132, card.Height - 39),
                Size = new Size(58, 27),
                Font = new Font("Segoe UI", 8.5f),
                BackColor = UiStyle.CardBackground,
                ForeColor = UiStyle.TextPrimary,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.Cancel,
                Cursor = Cursors.Hand
            };

            cancelButton.FlatAppearance.BorderColor = UiStyle.Border;
            cancelButton.FlatAppearance.BorderSize = 1;
            cancelButton.FlatAppearance.MouseOverBackColor = UiStyle.HoverBackground;

            card.Controls.Add(cancelButton);

            // OK
            _okButton = new Button
            {
                Text = "Save",
                Location = new Point(card.Width - 68, card.Height - 39),
                Size = new Size(56, 27),
                Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
                BackColor = UiStyle.Accent,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.OK,
                Enabled = false,
                Cursor = Cursors.Hand
            };

            _okButton.FlatAppearance.BorderSize = 0;
            _okButton.FlatAppearance.MouseOverBackColor = UiStyle.Accent;

            card.Controls.Add(_okButton);

            Controls.Add(card);
            Controls.Add(header);

            AcceptButton = _okButton;
            CancelButton = cancelButton;

            // ---------------------------------------------------------
            // Behavior
            // ---------------------------------------------------------

            _textBox.TextChanged += (s, e) =>
            {
                if (_textBox == null || _counterLabel == null || _okButton == null)
                    return;

                int len = _textBox.Text.Length;

                _counterLabel.Text = $"{len}/{MaxNoteLength}";
                _counterLabel.ForeColor =
                    len >= MaxNoteLength
                        ? UiStyle.Accent
                        : UiStyle.TextSecondary;

                _okButton.Enabled =
                    !string.IsNullOrWhiteSpace(_textBox.Text);
            };

            Resize += (s, e) => ApplyDialogRegion();

            Shown += (s, e) =>
            {
                ApplyDialogRegion();
                _textBox.Focus();
                _textBox.SelectAll();
            };

            UiStyle.CloseOnEscape(this, CloseDialog);

            ResumeLayout(false);
        }

        private void ApplyDialogRegion()
        {
            UiStyle.ApplyRoundedRegion(this, CardRadius);
        }

        private void CloseDialog()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (DialogResult == DialogResult.OK && _textBox != null)
            {
                var text = _textBox.Text.Trim();

                // Defensive limit even though TextBox.MaxLength already
                // prevents normal typed/pasted input from exceeding it.
                if (text.Length > MaxNoteLength)
                    text = text.Substring(0, MaxNoteLength);

                NoteText = text;

                if (!string.IsNullOrEmpty(NoteText))
                {
                    _database.AddNote(
                        DateTime.Now,
                        Environment.CurrentDirectory,
                        NoteText);
                }
            }

            base.OnFormClosing(e);
        }
    }
}
