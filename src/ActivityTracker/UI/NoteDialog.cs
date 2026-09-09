using System;
using System.Drawing;
using System.Windows.Forms;
using ActivityTracker.Database;

namespace ActivityTracker.UI
{
    public class NoteDialog : Form
    {
        private const int MaxNoteLength = 40;

        private readonly SQLiteDatabase _database;
        private TextBox? _textBox;
        private Label? _counterLabel;
        private Button? _okButton;

        public string NoteText { get; private set; } = string.Empty;

        public NoteDialog(SQLiteDatabase database)
        {
            _database = database;
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            this.SuspendLayout();

            this.Text = "Add Note";
            this.Width = 400;
            this.Height = 230;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.None;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.BackColor = UiStyle.Background;

            // Header (draggable, since we have no OS title bar anymore)
            var headerPanel = new Panel
            {
                Height = 40,
                Dock = DockStyle.Top,
                BackColor = UiStyle.BackgroundAlt
            };

            var headerLabel = new Label
            {
                Text = "Add Note",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                ForeColor = Color.White,
                Padding = new Padding(15, 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                Dock = DockStyle.Fill
            };
            headerPanel.Controls.Add(headerLabel);

            var closeGlyph = UiStyle.CreateCloseGlyph(() =>
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            });
            closeGlyph.Dock = DockStyle.Right;
            headerPanel.Controls.Add(closeGlyph);

            UiStyle.MakeDraggable(this, headerPanel);
            UiStyle.MakeDraggable(this, headerLabel);

            // Prompt
            var label = new Label
            {
                Text = "What are you working on?",
                Location = new Point(20, 55),
                Size = new Size(360, 20),
                Font = new Font("Segoe UI", 9),
                ForeColor = UiStyle.TextSecondary
            };

            _textBox = new TextBox
            {
                Location = new Point(20, 80),
                Size = new Size(340, 26),
                Font = new Font("Segoe UI", 10),
                BackColor = UiStyle.BackgroundAlt,
                ForeColor = UiStyle.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                MaxLength = MaxNoteLength
            };

            _counterLabel = new Label
            {
                Text = $"0/{MaxNoteLength}",
                Location = new Point(20, 110),
                Size = new Size(340, 16),
                Font = new Font("Segoe UI", 8),
                ForeColor = UiStyle.TextSecondary,
                TextAlign = ContentAlignment.MiddleRight
            };

            _textBox.TextChanged += (s, e) =>
            {
                var len = _textBox.Text.Length;
                _counterLabel.Text = $"{len}/{MaxNoteLength}";
                _counterLabel.ForeColor = len >= MaxNoteLength ? UiStyle.Accent : UiStyle.TextSecondary;

                // Don't let a note that's only whitespace be saved.
                _okButton!.Enabled = !string.IsNullOrWhiteSpace(_textBox.Text);
            };

            // OK button - filled accent
            _okButton = new Button
            {
                Text = "OK",
                Location = new Point(205, 155),
                Size = new Size(75, 30),
                Font = new Font("Segoe UI", 9),
                BackColor = UiStyle.Accent,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.OK,
                Enabled = false // nothing typed yet
            };
            _okButton.FlatAppearance.BorderSize = 0;

            // Cancel button - outline
            var cancelButton = new Button
            {
                Text = "Cancel",
                Location = new Point(285, 155),
                Size = new Size(75, 30),
                Font = new Font("Segoe UI", 9),
                BackColor = UiStyle.Background,
                ForeColor = UiStyle.TextPrimary,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.Cancel
            };
            cancelButton.FlatAppearance.BorderColor = UiStyle.TextSecondary;
            cancelButton.FlatAppearance.BorderSize = 1;

            this.Controls.Add(label);
            this.Controls.Add(_textBox);
            this.Controls.Add(_counterLabel);
            this.Controls.Add(_okButton);
            this.Controls.Add(cancelButton);
            this.Controls.Add(headerPanel);

            this.AcceptButton = _okButton;
            this.CancelButton = cancelButton;

            this.Resize += (s, e) => UiStyle.ApplyRoundedRegion(this);
            this.Shown += (s, e) =>
            {
                UiStyle.ApplyRoundedRegion(this);
                UiStyle.ApplyDropShadow(this);
                _textBox.Focus(); // land the cursor straight in the field
            };

            // CancelButton already closes on Escape, but this guarantees it
            // even if focus ends up somewhere unexpected.
            UiStyle.CloseOnEscape(this, () =>
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            });

            this.FormClosed += (s, e) => this.Region?.Dispose();

            this.ResumeLayout(false);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (this.DialogResult == DialogResult.OK && _textBox != null)
            {
                var text = _textBox.Text.Trim();

                // Defensive: MaxLength already caps typed/pasted input, but
                // this guarantees the invariant even if that changes later.
                if (text.Length > MaxNoteLength)
                    text = text.Substring(0, MaxNoteLength);

                NoteText = text;

                if (!string.IsNullOrEmpty(NoteText))
                {
                    _database.AddNote(DateTime.Now, Environment.CurrentDirectory, NoteText);
                }
            }
            base.OnFormClosing(e);
        }
    }
}
