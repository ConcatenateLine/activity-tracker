using System;
using System.Drawing;
using System.Windows.Forms;
using ActivityTracker.Database;

namespace ActivityTracker.UI
{
    public class NoteDialog : Form
    {
        private readonly SQLiteDatabase _database;
        private TextBox? _textBox;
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
            this.Height = 200;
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
                Text = "Add Note",
                Font = new Font("Segoe UI", 12, FontStyle.Bold),
                ForeColor = Color.White,
                Padding = new Padding(15, 15, 0, 0),
                Dock = DockStyle.Fill
            };
            headerPanel.Controls.Add(headerLabel);

            // Input text box
            var label = new Label
            {
                Text = "What are you working on?",
                Location = new Point(15, 65),
                Size = new Size(360, 20),
                Font = new Font("Segoe UI", 10),
                ForeColor = Color.FromArgb(51, 51, 51)
            };

            _textBox = new TextBox
            {
                Location = new Point(15, 90),
                Size = new Size(350, 25),
                Font = new Font("Segoe UI", 10)
            };

            // OK button
            var okButton = new Button
            {
                Text = "OK",
                Location = new Point(220, 125),
                Size = new Size(75, 30),
                Font = new Font("Segoe UI", 10),
                BackColor = Color.FromArgb(0, 120, 212),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.OK
            };

            // Cancel button
            var cancelButton = new Button
            {
                Text = "Cancel",
                Location = new Point(300, 125),
                Size = new Size(75, 30),
                Font = new Font("Segoe UI", 10),
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.Cancel
            };

            this.Controls.Add(label);
            this.Controls.Add(_textBox);
            this.Controls.Add(okButton);
            this.Controls.Add(cancelButton);
            this.Controls.Add(headerPanel);
            this.AcceptButton = okButton;
            this.CancelButton = cancelButton;

            this.ResumeLayout(false);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (this.DialogResult == DialogResult.OK && _textBox != null)
            {
                NoteText = _textBox.Text.Trim();
                if (!string.IsNullOrEmpty(NoteText))
                {
                    _database.AddNote(DateTime.Now, Environment.CurrentDirectory, NoteText);
                }
            }
            base.OnFormClosing(e);
        }
    }
}
