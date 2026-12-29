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
        private TrayMenu? _trayMenu;
        private System.Windows.Forms.Timer? _tooltipTimer;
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

            UiStyle.ThemeChanged += OnThemeChanged;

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
                Icon = IconGenerator.CreateCustomIcon(UiStyle.Accent),
                Text = "Activity Tracker",
                Visible = true
            };

            _trayMenu = new TrayMenu(
                ShowResumeWindow,
                ShowNoteDialog,
                ShowTodoWindow,
                ShowSettings,
                () => System.Diagnostics.Process.Start("explorer.exe", _appDataPath),
                ExitThread,
                ShowAbout);

            _trayIcon.ContextMenuStrip = _trayMenu.Menu;
            _trayMenu.Menu.Opening += (s, e) => UpdateTrayTooltip();

            _trayIcon.MouseDoubleClick += (s, e) => ShowResumeWindow();

            UpdateTrayTooltip();
            _tooltipTimer = new System.Windows.Forms.Timer { Interval = 60_000 };
            _tooltipTimer.Tick += (s, e) => UpdateTrayTooltip();
            _tooltipTimer.Start();

            TrayToast.Show(
                TrayToastKind.Info,
                "Activity Tracker",
                "Running in the background.",
                1500);
        }

        private void OnThemeChanged()
        {
            if (_trayIcon == null) return;
            var old = _trayIcon.Icon;
            _trayIcon.Icon = IconGenerator.CreateCustomIcon(UiStyle.Accent);
            old?.Dispose();
        }

        /// <summary>
        /// Live tray tooltip: "on · last activity HH:MM" (NotifyIcon.Text is
        /// capped at 63 chars by Windows). Refreshed on state change, menu open
        /// and a slow 1-minute timer.
        /// </summary>
        private void UpdateTrayTooltip()
        {
            if (_trayIcon == null || _database == null) return;

            string text = "Activity Tracker — on";
            try
            {
                var latest = _database.GetRecentAppActivity(1);
                if (latest.Count > 0)
                    text = $"Activity Tracker — on · last activity {latest[0].Timestamp:HH:mm}";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Tray tooltip error: {ex.Message}");
            }

            _trayIcon.Text = text.Length <= 63 ? text : text.Substring(0, 63);
        }

        private void ShowAbout()
        {
            using var about = new AboutForm();
            about.ShowDialog();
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
                _clipboardTracker.Enabled = _settings.TrackClipboard;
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
                if (_clipboardTracker != null)
                    _clipboardTracker.Enabled = _settings.TrackClipboard;
                TrayToast.Show(TrayToastKind.Info, "Activity Tracker", "Settings saved.", 1500);
            }
        }

        private void ShowResumeWindow()
        {
            if (_database == null) return;
            ResumeWindow.ShowSingle(_database);
        }

        private void ShowNoteDialog() => ShowNoteDialog("tray menu");

        private void ShowNoteDialog(string source)
        {
            if (_database == null || _trayIcon == null) return;
            NoteDialog.ShowSingle(_database, null, _trayIcon, source);
        }

        private void ShowTodoWindow()
        {
            if (_database == null) return;
            TodoWindow.ShowSingle(_database);
        }

        protected override void ExitThreadCore()
        {
            UiStyle.ThemeChanged -= OnThemeChanged;
            _tooltipTimer?.Dispose();
            _trayMenu?.Dispose();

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

            // Leader key: Ctrl+Shift+Space. A conflict (another app owns the
            // chord) must surface — the spec's error balloon — instead of
            // silently leaving the overlay dead.
            bool registered = HotkeyManager.RegisterHotKey(_hotkeyWindow.Handle, 100,
                HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_SHIFT, (uint)Keys.Space);
            if (!registered)
            {
                TrayToast.Show(
                    TrayToastKind.Error,
                    "Hotkey unavailable",
                    "Ctrl+Shift+Space is already used by another app. The command overlay is disabled.",
                    5000);
            }
        }

        private void OnHotkeyPressed(int id)
        {
            if (id == 100) // Leader key pressed
            {
                // Repeat presses reuse the open overlay instead of stacking
                // forms. A closing overlay still counts as "open" — spawning
                // a replacement mid-slide-out would leave a ghost overlay
                // listening for keys (and re-routing actions).
                if (_overlay is { IsDisposed: false })
                {
                    if (!_overlay.IsClosing)
                    {
                        _overlay.Activate();
                        _overlay.BringToFront();
                    }
                    return;
                }

                _overlay = new HotkeyOverlay();
                _overlay.SecondaryKeyPressed += HandleSecondaryKey;
                _overlay.Cancelled += HandleOverlayCancelled;
                _overlay.FormClosed += OnOverlayClosed;
                _overlay.Show();

                // Enter listening mode
                _listeningMode = true;
            }
        }

        private void HandleOverlayCancelled()
        {
            _listeningMode = false;
            _overlay?.CloseWithFade();
        }

        private void OnOverlayClosed(object? sender, FormClosedEventArgs e)
        {
            // Covers every exit path — valid key, Esc, timeout — so
            // _listeningMode never goes stale.
            _listeningMode = false;
            if (sender is HotkeyOverlay closed && ReferenceEquals(_overlay, closed))
                _overlay = null;
        }

        private void HandleSecondaryKey(Keys key)
        {
            if (!_listeningMode) return;
            _listeningMode = false;

            // Keep _overlay referenced until FormClosed: the slide-out takes
            // ~260ms, and clearing it here would let a hotkey repeat spawn a
            // second overlay that steals focus and re-routes keys.
            var overlay = _overlay;

            overlay?.CloseWithFade(() =>
            {
                switch (key)
                {
                    case Keys.N: ShowNoteDialog("hotkey N"); break;
                    case Keys.A: ShowResumeWindow(); break;
                    case Keys.T: ShowTodoWindow(); break;
                    case Keys.L: System.Diagnostics.Process.Start("explorer.exe", _appDataPath); break;
                    case Keys.X: Application.Exit(); break;
                }
            });
        }
    }
}
