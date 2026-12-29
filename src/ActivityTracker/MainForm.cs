using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using ActivityTracker.Database;
using ActivityTracker.UI;
using ActivityTracker.Tracking;
using ActivityTracker.Win32;

namespace ActivityTracker
{
    public partial class MainForm : Form
    {
        #nullable enable

        private NotifyIcon? _trayIcon;
        private SQLiteDatabase? _database;
        private WindowTracker? _windowTracker;
        private IdleDetector? _idleDetector;
        private readonly string _appDataPath;
        private readonly string _dbPath;

        private AppSettings? _settings;

        public MainForm()
        {
            _appDataPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ActivityTracker"
            );

            if (!Directory.Exists(_appDataPath))
            {
                Directory.CreateDirectory(_appDataPath);
            }

            _dbPath = Path.Combine(_appDataPath, "activity.db");
            _database = new SQLiteDatabase(_dbPath);

            // Run migration if JSONL files exist
            RunMigration();

            _settings = AppSettings.Load();

            InitializeComponent();
            SetupTrayIcon();
            SetupWindowTracking();
            SetupIdleDetection();
        }

        private void InitializeComponent()
        {
            this.SuspendLayout();
            
            // Form is hidden, only tray icon is visible
            this.ShowInTaskbar = false;
            this.WindowState = FormWindowState.Minimized;
            this.FormBorderStyle = FormBorderStyle.None;
            this.ClientSize = new Size(0, 0);
            this.Text = "Activity Tracker";
            
            this.ResumeLayout(false);
        }

        protected override void SetVisibleCore(bool value)
        {
            // Prevent the form from ever becoming visible
            if (!IsHandleCreated)
                base.SetVisibleCore(false);
            else
                base.SetVisibleCore(value);
        }


        private void RunMigration()
        {
            var historyJsonl = Path.Combine(_appDataPath, "history.jsonl");
            var appsJsonl = Path.Combine(_appDataPath, "recent_apps.jsonl");

            if (File.Exists(historyJsonl))
            {
                var migration = new Migration(historyJsonl, _database);
                migration.MigrateFromJsonl();
            }

            if (File.Exists(appsJsonl))
            {
                var migration = new Migration(appsJsonl, _database);
                migration.MigrateAppActivityFromJsonl(appsJsonl);
            }
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new NotifyIcon
            {
                Icon = IconGenerator.CreateCustomIcon(),
                Text = "Activity Tracker",
                Visible = true
            };

            // Context menu for right-click
            var contextMenu = new ContextMenuStrip();
            var showResumeItem = contextMenu.Items.Add("Show Last Activity");
            var addNoteItem = contextMenu.Items.Add("Add Note...");
            contextMenu.Items.Add("-");
            var openLogItem = contextMenu.Items.Add("Open Log Folder");
            var exitItem = contextMenu.Items.Add("Exit");

            showResumeItem.Click += (s, e) => ShowResumeWindow();
            addNoteItem.Click += (s, e) => ShowNoteDialog();
            openLogItem.Click += (s, e) => System.Diagnostics.Process.Start("explorer.exe", _appDataPath);
            exitItem.Click += (s, e) => ExitApplication();

            _trayIcon.ContextMenuStrip = contextMenu;

            // Double-click shows resume window
            _trayIcon.MouseDoubleClick += (s, e) => ShowResumeWindow();

            _trayIcon.ShowBalloonTip(1500, "Activity Tracker", "Running in the background.", ToolTipIcon.Info);
        }

        private void SetupWindowTracking()
        {
            if (_database == null) return;
            _windowTracker = new WindowTracker(_database);
            _windowTracker.Start();
        }

        private void SetupIdleDetection()
        {
            if (_database == null || _trayIcon == null || _settings == null) return;
            _idleDetector = new IdleDetector(_database, _trayIcon, _settings);
            _idleDetector.Start();
        }

        private void ShowResumeWindow()
        {
            if (_database == null) return;
            ResumeWindow.ShowSingle(_database);
        }

        private void ShowNoteDialog()
        {
            if (_database == null || _trayIcon == null) return;
            NoteDialog.ShowSingle(_database, this, _trayIcon, "tray menu");
        }

        private void ExitApplication()
        {
            _trayIcon?.Dispose();
            _windowTracker?.Stop();
            _idleDetector?.Stop();
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Prevent closing from taskbar, only allow ExitApplication
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                this.Hide();
            }
            base.OnFormClosing(e);
        }
    }
}
