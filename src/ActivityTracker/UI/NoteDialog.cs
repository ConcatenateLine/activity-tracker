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
        private const string PlaceholderText =
            "Type your thoughts… markdown works — **bold**, `code`, lists, #topics auto-classified.";
        private const string FooterHintText = "supports markdown · auto topic";
        private const string KeyHintsText =
            "Enter ↵ send\r\n" +
            "Shift+Enter ⏎ newline\r\n" +
            "Esc cancel";

        private const int DialogWidth = 560;
        private const int DialogHeight = 360;
        private const int HeaderHeight = 42;
        private const int CardRadius = 14;
        private const int OuterPadding = 10;
        private const int ContentPadding = 14;

        private const int IconButtonSize = 34;
        private const int IconButtonGap = 8;
        private const int SendButtonWidth = 60;
        private const int SendButtonHeight = 38;

        private readonly SQLiteDatabase _database;
        private readonly string _source;
        private TextBox? _textBox;
        private bool _placeholderActive = true;

        public string NoteText { get; private set; } = string.Empty;

        private Label? _counterCircle;
        private Label? _footerHint;
        private Label? _keyHints;
        private SendPillButton? _sendButton;

        // == Singleton pattern for NoteDialog ==
        private static NoteDialog? _currentInstance;

        public static void ShowSingle(
            SQLiteDatabase database,
            IWin32Window? owner = null,
            NotifyIcon? trayIcon = null,
            string source = "")
        {
            if (_currentInstance is { IsDisposed: false })
            {
                if (_currentInstance.WindowState == FormWindowState.Minimized)
                    _currentInstance.WindowState = FormWindowState.Normal;

                _currentInstance.Activate();
                _currentInstance.BringToFront();
                return;
            }

            _currentInstance = new NoteDialog(database, source);

            try
            {
                var result = owner != null
                    ? _currentInstance.ShowDialog(owner)
                    : _currentInstance.ShowDialog();

                if (result == DialogResult.OK)
                {
                    TrayToast.ShowNoteSaved();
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

        public NoteDialog(SQLiteDatabase database, string source = "")
        {
            UiStyle.ThemeChanged += OnThemeChanged;

            _database = database;
            _source = source;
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
            // RetintTree defaults every Label to TextPrimary — restore the
            // secondary-text roles this dialog uses.
            if (_footerHint != null) _footerHint.ForeColor = UiStyle.TextSecondary;
            if (_keyHints != null) _keyHints.ForeColor = UiStyle.TextSecondary;
            if (_counterCircle != null) _counterCircle.ForeColor = UiStyle.TextSecondary;
            _sendButton?.Invalidate();
            UpdateSendButtonState();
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
                Font = AppFonts.Title,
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
                Font = AppFonts.Body,
                BackColor = UiStyle.CardBackground,
                ForeColor = UiStyle.TextSecondary,
                BorderStyle = BorderStyle.None,
                Multiline = true,
                AcceptsReturn = false, // Enter submits; use Shift+Enter for a literal newline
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

            // Centered footer hint ("supports markdown · auto topic") plus a
            // right-aligned key-hint block that only appears once there's
            // content to send — matching the page-03 spec footer.
            int iconsEndX = iconX;

            _footerHint = new Label
            {
                Text = FooterHintText,
                Font = AppFonts.Get(8f),
                ForeColor = UiStyle.TextSecondary,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = UiStyle.CardBackground,
                Location = new Point(iconsEndX, rowY),
                Size = new Size(0, IconButtonSize)
            };
            card.Controls.Add(_footerHint);
            _footerHint.BringToFront();

            _keyHints = new Label
            {
                Text = KeyHintsText,
                Font = AppFonts.Get(8f),
                ForeColor = UiStyle.TextSecondary,
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = UiStyle.CardBackground,
                AutoSize = false,
                Visible = false
            };
            card.Controls.Add(_keyHints);
            _keyHints.BringToFront();

            _sendButton = new SendPillButton
            {
                Location = new Point(
                    card.Width - ContentPadding - SendButtonWidth,
                    rowY - (SendButtonHeight - IconButtonSize) / 2),
                Size = new Size(SendButtonWidth, SendButtonHeight)
            };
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
                Font = AppFonts.Body,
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

            if (_sendButton != null)
                _sendButton.Active = hasContent;

            LayoutFooterHints(hasContent);
        }

        /// <summary>
        /// Positions the centered footer hint and the right-aligned key-hint
        /// block. The key hints only appear once the note has content; the
        /// centered hint shrinks to make room so it never collides.
        /// </summary>
        private void LayoutFooterHints(bool hasContent)
        {
            if (_footerHint == null || _keyHints == null) return;

            const int iconsEndX = ContentPadding + IconButtonSize + IconButtonGap
                + IconButtonSize + IconButtonGap;
            const int keyHintsGap = 8;

            int cardHeight = DialogHeight - (OuterPadding + HeaderHeight + 8) - OuterPadding;
            int textAreaHeight = cardHeight - IconButtonSize - ContentPadding * 3;
            int rowY = ContentPadding + textAreaHeight + ContentPadding;
            int sendLeftX = DialogWidth - OuterPadding * 2 - ContentPadding - SendButtonWidth;

            _keyHints.Visible = hasContent;

            // Size the key-hint block from the measured text — the widest
            // line ("Shift+Enter ⏎ newline") must not wrap, and three lines
            // need ~40px, more than the 34px footer row, so center it on the
            // row and let it spill slightly into the padding.
            int keyHintsWidth = 0;
            int keyHintsHeight = 0;
            int keyHintsY = rowY;
            if (hasContent && _keyHints.Font != null)
            {
                int textWidth = 0;
                foreach (var line in KeyHintsText.Split('\n'))
                {
                    var lineSize = TextRenderer.MeasureText(
                        line.TrimEnd('\r'), _keyHints.Font);
                    textWidth = Math.Max(textWidth, lineSize.Width);
                    keyHintsHeight += lineSize.Height;
                }

                keyHintsWidth = textWidth + 8;
                keyHintsHeight = Math.Max(IconButtonSize, keyHintsHeight);
                keyHintsY = rowY + (IconButtonSize - keyHintsHeight) / 2;

                _keyHints.SetBounds(
                    sendLeftX - keyHintsGap - keyHintsWidth,
                    keyHintsY,
                    keyHintsWidth,
                    keyHintsHeight);
            }

            int hintRight = sendLeftX - (hasContent ? keyHintsWidth + keyHintsGap : 0);
            _footerHint.SetBounds(
                iconsEndX, rowY, Math.Max(0, hintRight - iconsEndX), IconButtonSize);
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
                NoteText = text;

                if (!string.IsNullOrEmpty(NoteText))
                {
                    _database.AddNote(
                        DateTime.Now,
                        Environment.CurrentDirectory,
                        NoteText,
                        _source);
                }
            }

            base.OnFormClosing(e);
        }
    
        /// <summary>
        /// Creates the leftmost circle as a live character counter instead of
        /// an action icon. There's no input limit — the count is informational.
        /// </summary>
        private Label AddCounterCircle(Panel card, int x, int rowCenterY)
        {
            var circle = new Label
            {
                Text = "0",
                Font = AppFonts.Body,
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
        /// Updates the counter circle's text and font based on current input
        /// length. There's no character limit — the count is informational
        /// only — but the font switches to bold at 3 digits per the spec.
        /// </summary>
        private void UpdateCounterCircle()
        {
            if (_counterCircle == null || _textBox == null) return;

            int len = _placeholderActive ? 0 : _textBox.Text.Length;

            _counterCircle.Text = len.ToString();
            _counterCircle.Font = len >= 1000
                ? AppFonts.Get(8.5f, FontStyle.Bold)
                : len >= 100
                    ? AppFonts.Get(10.5f, FontStyle.Bold)
                    : AppFonts.Body;
            _counterCircle.ForeColor = UiStyle.TextSecondary;
        }
    }

    /// <summary>
    /// Owner-drawn pill send button. A Region clip can't anti-alias, so the
    /// rounded fill is painted directly with smoothing — same approach as
    /// TrayToast's badge. Reads UiStyle colors at paint time, so it follows
    /// theme changes without any retint plumbing. Disabled state matches the
    /// spec's empty frame: hover-background fill, secondary glyph.
    /// </summary>
    internal sealed class SendPillButton : Label
    {
        private bool _active;
        private bool _hover;
        private bool _pressed;

        public bool Active
        {
            get => _active;
            set
            {
                if (_active == value) return;
                _active = value;
                Cursor = value ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        public SendPillButton()
        {
            AutoSize = false;
            Font = AppFonts.Get(13f);
            Text = "➤";
            BackColor = UiStyle.CardBackground;

            MouseEnter += (s, e) => { _hover = true; Invalidate(); };
            MouseLeave += (s, e) => { _hover = false; _pressed = false; Invalidate(); };
            MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } };
            MouseUp += (s, e) => { _pressed = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(UiStyle.CardBackground);

            Color fill = !_active
                ? UiStyle.HoverBackground
                : _pressed
                    ? Shade(UiStyle.HoverText, 0.85f)
                    : _hover
                        ? UiStyle.HoverText
                        : UiStyle.Accent;

            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = UiStyle.RoundedRectPath(bounds, Height / 2))
            using (var brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
            }

            TextRenderer.DrawText(
                g,
                Text,
                Font,
                ClientRectangle,
                _active ? UiStyle.Background : UiStyle.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private static Color Shade(Color color, float factor) => Color.FromArgb(
            color.A,
            Math.Min(255, (int)(color.R * factor)),
            Math.Min(255, (int)(color.G * factor)),
            Math.Min(255, (int)(color.B * factor)));
    }
}
