using System;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using System.Windows.Forms;

namespace ActivityTracker
{
    public class AppSettings
    {
        public int IdleThresholdMinutes { get; set; } = 3;
        public bool StartWithWindows { get; set; } = false;

        private static string SettingsDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ActivityTracker");

        private static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "ActivityTracker";

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    var json = File.ReadAllText(SettingsFilePath);
                    var settings = JsonSerializer.Deserialize<AppSettings>(json);
                    if (settings != null)
                    {
                        settings.IdleThresholdMinutes = Math.Clamp(settings.IdleThresholdMinutes, 1, 120);
                        settings.StartWithWindows = IsRegisteredForStartup();
                        return settings;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Settings load error: {ex.Message}");
            }

            return new AppSettings
            {
                IdleThresholdMinutes = 3,
                StartWithWindows = IsRegisteredForStartup()
            };
        }

        public bool Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);

                IdleThresholdMinutes = Math.Clamp(IdleThresholdMinutes, 1, 120);

                var json = JsonSerializer.Serialize(this, new JsonSerializerOptions
                {
                    WriteIndented = true
                });

                File.WriteAllText(SettingsFilePath, json);
                SetStartup(StartWithWindows);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Could not save Activity Tracker settings.\n\n{ex.Message}",
                    "Activity Tracker",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return false;
            }
        }

        private static bool IsRegisteredForStartup()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false);
                return key?.GetValue(RunValueName) != null;
            }
            catch
            {
                return false;
            }
        }

        private static void SetStartup(bool enabled)
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);

            if (key == null)
                throw new InvalidOperationException("Could not access the Windows startup registry key.");

            if (enabled)
            {
                // Application.ExecutablePath points to the published ActivityTracker.exe.
                // Quote it because the installation path may contain spaces.
                var executablePath = Application.ExecutablePath;
                key.SetValue(RunValueName, $"\"{executablePath}\"");
            }
            else
            {
                key.DeleteValue(RunValueName, false);
            }
        }
    }
}
