using System;
using System.Drawing;
using ActivityTracker.UI;
using System.Windows.Forms;
using ActivityTracker.Database;
using ActivityTracker.Tracking;
using ActivityTracker.Win32;

using Microsoft.Win32;

namespace ActivityTracker
{
    public class TrayApplicationContext : ApplicationContext
    {
        #nullable enable
        private NotifyIcon? _trayIcon;
        private SQLiteDatabase? _database;
        private WindowTracker? _windowTracker;
        private ClipboardTracker? _clipboardTracker;
        private IdleDetector? _idleDetector;
        private HotkeyWindow? _hotkeyWindow;
        private HotkeyOverlay? _overlay;
        private bool _listeningMode = false;

        private readonly string _appDataPath;
        private readonly string _dbPath;
        private readonly AppSettings _settings;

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
            _settings = AppSettings.Load();

            // Call this once, e.g. in your app's startup (Program.cs / tray app init):
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (e.Category == UserPreferenceCategory.General)
                    UiStyle.RefreshFromSystem();
            };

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
            contextMenu.Items.Add("Tasks...").Click += (s, e) => ShowTodoWindow();
            contextMenu.Items.Add("-");
            contextMenu.Items.Add("Settings...").Click += (s, e) => ShowSettings();
            contextMenu.Items.Add("Open Log Folder").Click += (s, e) => System.Diagnostics.Process.Start("explorer.exe", _appDataPath);
            contextMenu.Items.Add("Exit").Click += (s, e) => ExitThread();

            _trayIcon.ContextMenuStrip = contextMenu;

            _trayIcon.MouseDoubleClick += (s, e) => ShowResumeWindow();

            _trayIcon.ShowBalloonTip(1500, "Activity Tracker", "Running in the background.", ToolTipIcon.Info);
        }

        private void SetupWindowTracking()
        {
            if (_database == null) return;
            _windowTracker = new WindowTracker(_database);
            _windowTracker.Start();
        }

        private void SetupClipboardTracking()
        {
            if (_database == null) return;
            try
            {
                _clipboardTracker = new ClipboardTracker(_database);
            }
            catch (Exception)
            {
                throw;
            }
        }

        private void SetupIdleDetection()
        {
            if (_database == null || _trayIcon == null || _settings == null) return;
            _idleDetector = new IdleDetector(_database, _trayIcon, _settings);
            _idleDetector.Start();
        }


        private void ShowSettings()
        {
            if (_settings == null || _trayIcon == null) return;
            using var settingsForm = new SettingsForm(_settings);

            if (settingsForm.ShowDialog() == DialogResult.OK)
            {
                // IdleDetector reads the shared settings object on every poll, so the
                // new threshold takes effect without restarting the application.
                _trayIcon.ShowBalloonTip(1500, "Activity Tracker", "Settings saved.", ToolTipIcon.Info);
            }
        }

        private void ShowResumeWindow()
        {
            if (_database == null) return;
            ResumeWindow.ShowSingle(_database);
        }

        private void ShowNoteDialog()
        {
            if (_database == null || _trayIcon == null) return;
            NoteDialog.ShowSingle(_database, null, _trayIcon);
        }

        private void ShowTodoWindow()
        {
            if (_database == null) return;
            TodoWindow.ShowSingle(_database);
        }

        protected override void ExitThreadCore()
        {
            if (_hotkeyWindow != null)
            {
                HotkeyManager.UnregisterHotKey(_hotkeyWindow.Handle, 1);
                HotkeyManager.UnregisterHotKey(_hotkeyWindow.Handle, 2);
                _hotkeyWindow.Dispose();
            }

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
                    case Keys.T: ShowTodoWindow(); break;
                    case Keys.L: System.Diagnostics.Process.Start("explorer.exe", _appDataPath); break;
                    case Keys.X: Application.Exit(); break;
                }
            });
        }
    }
}
