using System;
using System.Drawing;
using ActivityTracker.UI;
using System.Windows.Forms;
using ActivityTracker.Database;
using ActivityTracker.Tracking;
using ActivityTracker.Win32;

namespace ActivityTracker
{
    public class TrayApplicationContext : ApplicationContext
    {
        private NotifyIcon _trayIcon;
        private SQLiteDatabase _database;
        private WindowTracker _windowTracker;
        private ClipboardTracker _clipboardTracker;
        private IdleDetector _idleDetector;
        private HotkeyWindow _hotkeyWindow;
        private HotkeyOverlay? _overlay;
        private bool _listeningMode = false;

        private readonly string _appDataPath;
        private readonly string _dbPath;

        public TrayApplicationContext()
        {
            _appDataPath = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ActivityTracker"
            );

            if (!System.IO.Directory.Exists(_appDataPath))
                System.IO.Directory.CreateDirectory(_appDataPath);

            _dbPath = System.IO.Path.Combine(_appDataPath, "activity.db");
            _database = new SQLiteDatabase(_dbPath);

            RunMigration();
            SetupTrayIcon();
            SetupWindowTracking();
            SetupClipboardTracking();
            SetupIdleDetection();
            RegisterHotkeys();
        }

        private void RunMigration()
        {
            var historyJsonl = System.IO.Path.Combine(_appDataPath, "history.jsonl");
            var appsJsonl = System.IO.Path.Combine(_appDataPath, "recent_apps.jsonl");

            if (System.IO.File.Exists(historyJsonl))
            {
                var migration = new Migration(historyJsonl, _database);
                migration.MigrateFromJsonl();
            }

            if (System.IO.File.Exists(appsJsonl))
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

            var contextMenu = new ContextMenuStrip();
            contextMenu.Items.Add("Show Last Activity").Click += (s, e) => ShowResumeWindow();
            contextMenu.Items.Add("Add Note...").Click += (s, e) => ShowNoteDialog();
            contextMenu.Items.Add("-");
            contextMenu.Items.Add("Open Log Folder").Click += (s, e) => System.Diagnostics.Process.Start("explorer.exe", _appDataPath);
            contextMenu.Items.Add("Exit").Click += (s, e) => ExitThread();

            _trayIcon.ContextMenuStrip = contextMenu;

            _trayIcon.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                    ShowEnhancedMenu();
            };

            _trayIcon.MouseDoubleClick += (s, e) => ShowResumeWindow();

            _trayIcon.ShowBalloonTip(1500, "Activity Tracker", "Running in the background.", ToolTipIcon.Info);
        }

        private void SetupWindowTracking()
        {
            _windowTracker = new WindowTracker(_database);
            _windowTracker.Start();
        }

        private void SetupClipboardTracking()
        {
            try
            {
                _clipboardTracker = new ClipboardTracker(_database);
            }
            catch (Exception ex)
            {
                throw;
            }
        }

        private void SetupIdleDetection()
        {
            _idleDetector = new IdleDetector(_database, _trayIcon);
            _idleDetector.Start();
        }

        private void ShowEnhancedMenu()
        {
            var menu = new EnhancedMenu(_database, _appDataPath);
            var mousePos = Cursor.Position;
            menu.Show(mousePos);
        }

        private void ShowResumeWindow()
        {
            var resumeWindow = new ResumeWindow(_database);
            resumeWindow.ShowDialog();
        }

        private void ShowNoteDialog()
        {
            var noteDialog = new NoteDialog(_database);
            if (noteDialog.ShowDialog() == DialogResult.OK)
            {
                _trayIcon?.ShowBalloonTip(2000, "Noted", noteDialog.NoteText, ToolTipIcon.Info);
            }
        }

        protected override void ExitThreadCore()
        {
            HotkeyManager.UnregisterHotKey(_hotkeyWindow.Handle, 1);
            HotkeyManager.UnregisterHotKey(_hotkeyWindow.Handle, 2);
            _hotkeyWindow.Dispose();

            _trayIcon?.Dispose();
            _windowTracker?.Stop();
            _clipboardTracker?.Dispose();
            _idleDetector?.Stop();
            base.ExitThreadCore();
        }

        private void RegisterHotkeys()
        {
            _hotkeyWindow = new HotkeyWindow(OnHotkeyPressed);

            // Leader key: Ctrl+Shift+Space
            HotkeyManager.RegisterHotKey(_hotkeyWindow.Handle, 100,
                HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_SHIFT, (uint)Keys.Space);
        }

        private void OnHotkeyPressed(int id)
        {
            if (id == 100) // Leader key pressed
            {
                _overlay = new HotkeyOverlay();
                _overlay.SecondaryKeyPressed += HandleSecondaryKey;
                _overlay.Show();

                // Enter listening mode
                _listeningMode = true;
            }
        }

        private void HandleSecondaryKey(Keys key)
        {
            if (!_listeningMode) return;
            _listeningMode = false;

            var overlay = _overlay;
            _overlay = null;

            overlay?.CloseWithFade(() =>
            {
                switch (key)
                {
                    case Keys.N: ShowNoteDialog(); break;
                    case Keys.A: ShowResumeWindow(); break;
                    case Keys.L: System.Diagnostics.Process.Start("explorer.exe", _appDataPath); break;
                    case Keys.X: Application.Exit(); break;
                }
            });
        }
    }
}
