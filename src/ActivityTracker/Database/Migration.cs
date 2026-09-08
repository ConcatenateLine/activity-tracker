using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ActivityTracker.Database
{
    public class Migration
    {
        private readonly string _jsonlPath;
        private readonly SQLiteDatabase _database;

        public Migration(string jsonlPath, SQLiteDatabase database)
        {
            _jsonlPath = jsonlPath;
            _database = database;
        }

        public void MigrateFromJsonl()
        {
            if (!File.Exists(_jsonlPath))
            {
                Console.WriteLine($"JSONL file not found: {_jsonlPath}");
                return;
            }

            // Backup the original file
            string backupPath = _jsonlPath + ".backup";
            File.Copy(_jsonlPath, backupPath, true);
            Console.WriteLine($"Backup created at: {backupPath}");

            var lines = File.ReadAllLines(_jsonlPath);
            int commandCount = 0;
            int noteCount = 0;

            foreach (var line in lines)
            {
                try
                {
                    using var document = JsonDocument.Parse(line);
                    var root = document.RootElement;

                    if (root.TryGetProperty("type", out var typeProperty))
                    {
                        string type = typeProperty.GetString();
                        DateTime timestamp = DateTime.Parse(root.GetProperty("time").GetString());
                        string directory = root.GetProperty("dir").GetString();

                        if (type == "cmd" && root.TryGetProperty("cmd", out var cmdProperty))
                        {
                            _database.AddCommand(timestamp, directory, cmdProperty.GetString());
                            commandCount++;
                        }
                        else if (type == "note" && root.TryGetProperty("text", out var textProperty))
                        {
                            _database.AddNote(timestamp, directory, textProperty.GetString());
                            noteCount++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error parsing line: {ex.Message}");
                }
            }

            Console.WriteLine($"Migration complete. Commands: {commandCount}, Notes: {noteCount}");
        }

        public void MigrateAppActivityFromJsonl(string jsonlPath)
        {
            if (!File.Exists(jsonlPath))
            {
                Console.WriteLine($"App activity JSONL file not found: {jsonlPath}");
                return;
            }

            string backupPath = jsonlPath + ".backup";
            File.Copy(jsonlPath, backupPath, true);
            Console.WriteLine($"App activity backup created at: {backupPath}");

            var lines = File.ReadAllLines(jsonlPath);
            int activityCount = 0;

            foreach (var line in lines)
            {
                try
                {
                    using var document = JsonDocument.Parse(line);
                    var root = document.RootElement;

                    DateTime timestamp = DateTime.Parse(root.GetProperty("time").GetString());
                    string app = root.GetProperty("app").GetString();
                    string titleEncrypted = root.GetProperty("title").GetString();

                    _database.AddAppActivity(timestamp, app, titleEncrypted);
                    activityCount++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error parsing app activity line: {ex.Message}");
                }
            }

            Console.WriteLine($"App activity migration complete. Entries: {activityCount}");
        }

        public static string ProtectTitle(string text)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                byte[] encrypted = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
                return Convert.ToBase64String(encrypted);
            }
            catch
            {
                return string.Empty;
            }
        }

        public static string UnprotectTitle(string encoded)
        {
            try
            {
                byte[] bytes = Convert.FromBase64String(encoded);
                byte[] decrypted = ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(decrypted);
            }
            catch
            {
                return "(unreadable)";
            }
        }
    }
}
