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
    ///
    /// Inner content styled as a chat-style composer: a placeholder-driven
    /// text field, a row of small utility icon buttons, and a pill-shaped
    /// accent "send" button.
    /// </summary>
    public class NoteDialog : Form
    {
        #nullable enable
        private const int MaxNoteLength = 150;
        private const string PlaceholderText = "Type your thoughts...";

        private const int DialogWidth = 460;
        private const int DialogHeight = 232;
        private const int HeaderHeight = 42;
        private const int CardRadius = 14;
        private const int OuterPadding = 10;
        private const int ContentPadding = 14;

        private const int IconButtonSize = 34;
        private const int IconButtonGap = 8;
        private const int SendButtonWidth = 60;
        private const int SendButtonHeight = 38;

        private readonly SQLiteDatabase _database;
        private TextBox? _textBox;
        private Label? _sendButton;
        private bool _placeholderActive = true;

        public string NoteText { get; private set; } = string.Empty;

        private Label? _counterCircle;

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
            UiStyle.ThemeChanged += OnThemeChanged;

            _database = database;
            InitializeComponent();

            FormClosed += (s, e) =>
            {
                UiStyle.ThemeChanged -= OnThemeChanged; // avoid a static event leak

                Region?.Dispose();
                if (_currentInstance == this)
                    _currentInstance = null;
            };
        }

        private void OnThemeChanged()
        {
            if (InvokeRequired) { BeginInvoke(OnThemeChanged); return; }
            UiStyle.RetintTree(this);
            // plus any window-specific re-tinting: selected tab button colors,
            // the Paint-based border colors on cards/textboxes, etc.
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
            // Main content card (composer-style)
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

            // -------------------------------------------------------
            // Text field (placeholder simulated - WinForms TextBox has
            // no native placeholder support)
            // -------------------------------------------------------

            int textAreaHeight = cardHeight - IconButtonSize - ContentPadding * 3;

            _textBox = new TextBox
            {
                Location = new Point(ContentPadding, ContentPadding),
                Size = new Size(card.Width - ContentPadding * 2, textAreaHeight),
                Font = new Font("Segoe UI", 10.5f),
                BackColor = UiStyle.CardBackground,
                ForeColor = UiStyle.TextSecondary,
                BorderStyle = BorderStyle.None,
                Multiline = true,
                AcceptsReturn = false, // Enter submits; use Shift+Enter for a literal newline
                MaxLength = MaxNoteLength,
                Text = PlaceholderText
            };

            card.Controls.Add(_textBox);

            _textBox.Enter += (s, e) =>
            {
                if (_placeholderActive)
                {
                    _placeholderActive = false;
                    _textBox.Text = string.Empty;
                    _textBox.ForeColor = UiStyle.TextPrimary;
                }
            };

            _textBox.Leave += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(_textBox.Text))
                {
                    _placeholderActive = true;
                    _textBox.Text = PlaceholderText;
                    _textBox.ForeColor = UiStyle.TextSecondary;
                    UpdateCounterCircle(); // back to "0" once placeholder is showing
                }
            };

            _textBox.TextChanged += (s, e) =>
            {
                if (_placeholderActive) return; // ignore programmatic placeholder assignment
                UpdateSendButtonState();
                UpdateCounterCircle();
            };

            _textBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && !e.Shift)
                {
                    e.SuppressKeyPress = true;
                    TrySend();
                }
                else if (e.KeyCode == Keys.Enter && e.Shift)
                {
                    // allow a literal newline: TextBox with AcceptsReturn=false
                    // normally swallows Enter entirely, so insert manually.
                    e.SuppressKeyPress = true;
                    int pos = _textBox.SelectionStart;
                    _textBox.Text = _textBox.Text.Insert(pos, Environment.NewLine);
                    _textBox.SelectionStart = pos + Environment.NewLine.Length;
                }
            };

            // -------------------------------------------------------
            // Bottom row: character counter + cancel (left) + send pill (right)
            // -------------------------------------------------------

            int rowY = ContentPadding + textAreaHeight + ContentPadding;

            var toolTip = new ToolTip();

            int iconX = ContentPadding;

            _counterCircle = AddCounterCircle(card, iconX, rowY);
            iconX += IconButtonSize + IconButtonGap;

            iconX = AddIconButton(card, "✕", iconX, rowY, toolTip, "Cancel", CloseDialog);

            _sendButton = new Label
            {
                Text = "➤",
                Font = new Font("Segoe UI", 12f),
                Location = new Point(
                    card.Width - ContentPadding - SendButtonWidth,
                    rowY - (SendButtonHeight - IconButtonSize) / 2),
                Size = new Size(SendButtonWidth, SendButtonHeight),
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                BackColor = UiStyle.HoverBackground,
                ForeColor = UiStyle.TextSecondary
            };

            UiStyle.ApplyRoundedRegion(_sendButton, SendButtonHeight / 2);
            _sendButton.Click += (s, e) => TrySend();

            card.Controls.Add(_sendButton);
            _sendButton.BringToFront();

            Controls.Add(card);
            Controls.Add(header);

            // ---------------------------------------------------------
            // Behavior
            // ---------------------------------------------------------

            UpdateSendButtonState();

            Resize += (s, e) => ApplyDialogRegion();

            Shown += (s, e) =>
            {
                ApplyDialogRegion();
                _textBox!.Focus();
                // Enter/placeholder-clear behavior fires from the Enter
                // event above once focus lands, so no manual SelectAll needed.
            };

            UiStyle.CloseOnEscape(this, CloseDialog);

            ResumeLayout(false);
        }


        /// <summary>
        /// Creates one small circular utility icon button at the given
        /// position, wires hover/tooltip behavior and an optional click
        /// handler, and returns the x position for the next button.
        /// A null action leaves the button as a visual placeholder for a
        /// feature that isn't wired up yet.
        /// </summary>
        private int AddIconButton(
            Panel card, string glyph, int x, int rowCenterY,
            ToolTip toolTip, string tip, Action? onClick)
        {
            var button = new Label
            {
                Text = glyph,
                Font = new Font("Segoe UI Emoji", 10f),
                Location = new Point(x, rowCenterY),
                Size = new Size(IconButtonSize, IconButtonSize),
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                BackColor = UiStyle.CopyBackground,
                ForeColor = UiStyle.TextSecondary
            };

            UiStyle.ApplyRoundedRegion(button, IconButtonSize / 2);

            button.MouseEnter += (s, e) => button.BackColor = UiStyle.HoverBackground;
            button.MouseLeave += (s, e) => button.BackColor = UiStyle.CopyBackground;

            if (onClick != null)
                button.Click += (s, e) => onClick();

            toolTip.SetToolTip(button, tip);

            card.Controls.Add(button);
            button.BringToFront();

            return x + IconButtonSize + IconButtonGap;
        }

        /// <summary>
        /// Enables/dims the send button based on whether there's real
        /// (non-placeholder, non-whitespace) content to submit.
        /// </summary>
        private void UpdateSendButtonState()
        {
            if (_sendButton == null || _textBox == null) return;

            bool hasContent = !_placeholderActive && !string.IsNullOrWhiteSpace(_textBox.Text);

            _sendButton.BackColor = hasContent ? UiStyle.Accent : UiStyle.HoverBackground;
            _sendButton.ForeColor = hasContent ? Color.White : UiStyle.TextSecondary;
            _sendButton.Cursor = hasContent ? Cursors.Hand : Cursors.Default;
        }

        private void TrySend()
        {
            if (_placeholderActive || string.IsNullOrWhiteSpace(_textBox?.Text))
                return;

            DialogResult = DialogResult.OK;
            Close();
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
            if (DialogResult == DialogResult.OK && _textBox != null && !_placeholderActive)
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
    
        /// <summary>
        /// Creates the leftmost circle as a live character counter instead of
        /// an action icon. Font shrinks automatically as digit count grows
        /// (e.g. "0" vs "300") so it stays centered and legible at any length.
        /// </summary>
        private Label AddCounterCircle(Panel card, int x, int rowCenterY)
        {
            var circle = new Label
            {
                Text = "0",
                Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
                Location = new Point(x, rowCenterY),
                Size = new Size(IconButtonSize, IconButtonSize),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = UiStyle.CopyBackground,
                ForeColor = UiStyle.TextSecondary
            };

            UiStyle.ApplyRoundedRegion(circle, IconButtonSize / 2);

            card.Controls.Add(circle);
            circle.BringToFront();

            return circle;
        }

        /// <summary>
        /// Updates the counter circle's text and color based on current input
        /// length. Shrinks the font once the count reaches 3 digits so it still
        /// fits inside the fixed-size circle, and shifts to the accent color
        /// when the limit is reached.
        /// </summary>
        private void UpdateCounterCircle()
        {
            if (_counterCircle == null || _textBox == null) return;

            int len = _placeholderActive ? 0 : _textBox.Text.Length;

            _counterCircle.Text = len.ToString();
            _counterCircle.Font = new Font(
                "Segoe UI Semibold",
                len >= 100 ? 7.5f : 9f,
                FontStyle.Bold);

            _counterCircle.ForeColor = len >= MaxNoteLength
                ? UiStyle.Accent
                : UiStyle.TextSecondary;
        }
    }
}
