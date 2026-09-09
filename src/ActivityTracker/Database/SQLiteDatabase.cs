using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;

namespace ActivityTracker.Database
{
    public class SQLiteDatabase
    {
        private readonly string _dbPath;

        public SQLiteDatabase(string dbPath)
        {
            _dbPath = dbPath;
            InitializeDatabase();
        }

        private void InitializeDatabase()
        {
            if (!File.Exists(_dbPath))
            {
                using var connection = new SqliteConnection($"Data Source={_dbPath}");
                connection.Open();

                using var command = connection.CreateCommand();
                command.CommandText = @"
                    CREATE TABLE Commands (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Timestamp DATETIME NOT NULL,
                        Directory TEXT NOT NULL,
                        Command TEXT NOT NULL
                    );

                    CREATE TABLE Notes (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Timestamp DATETIME NOT NULL,
                        Directory TEXT NOT NULL,
                        Text TEXT NOT NULL
                    );

                    CREATE TABLE AppActivity (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Timestamp DATETIME NOT NULL,
                        AppName TEXT NOT NULL,
                        TitleEncrypted TEXT NOT NULL
                    );

                   CREATE TABLE CopyActions (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Timestamp DATETIME NOT NULL,
                        Text TEXT NOT NULL,
                        SourceApp TEXT NOT NULL
                    );

                    CREATE INDEX idx_commands_timestamp ON Commands(Timestamp DESC);
                    CREATE INDEX idx_notes_timestamp ON Notes(Timestamp DESC);
                    CREATE INDEX idx_apps_timestamp ON AppActivity(Timestamp DESC);
                    CREATE INDEX idx_copy_timestamp ON CopyActions(Timestamp DESC);
                ";
                command.ExecuteNonQuery();
            }
            else
            {
                // Migration: Add CopyActions table if it doesn't exist (for existing databases)
                EnsureCopyActionsTableExists();
            }
        }
        
        private void EnsureCopyActionsTableExists()
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            // Check if CopyActions table exists
            using var checkCommand = connection.CreateCommand();
            checkCommand.CommandText = @"
                SELECT name FROM sqlite_master 
                WHERE type='table' AND name='CopyActions'
            ";
            
            var tableName = checkCommand.ExecuteScalar();
            if (tableName != null)
            {
                // Table already exists
                return;
            }
            
            // Create the missing table
            using var createCommand = connection.CreateCommand();
            createCommand.CommandText = @"
                CREATE TABLE CopyActions (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Timestamp DATETIME NOT NULL,
                    Text TEXT NOT NULL,
                    SourceApp TEXT NOT NULL
                );
                
                CREATE INDEX idx_copy_timestamp ON CopyActions(Timestamp DESC);
            ";
            createCommand.ExecuteNonQuery();
        }

        public void AddCommand(DateTime timestamp, string directory, string command)
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO Commands (Timestamp, Directory, Command)
                VALUES (@timestamp, @directory, @command)
            ";
            cmd.Parameters.AddWithValue("@timestamp", timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
            cmd.Parameters.AddWithValue("@directory", directory);
            cmd.Parameters.AddWithValue("@command", command);
            cmd.ExecuteNonQuery();
        }

        public void AddNote(DateTime timestamp, string directory, string text)
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO Notes (Timestamp, Directory, Text)
                VALUES (@timestamp, @directory, @text)
            ";
            command.Parameters.AddWithValue("@timestamp", timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
            command.Parameters.AddWithValue("@directory", directory);
            command.Parameters.AddWithValue("@text", text);
            command.ExecuteNonQuery();
        }

        public void AddAppActivity(DateTime timestamp, string appName, string titleEncrypted)
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO AppActivity (Timestamp, AppName, TitleEncrypted)
                VALUES (@timestamp, @appName, @titleEncrypted)
            ";
            command.Parameters.AddWithValue("@timestamp", timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
            command.Parameters.AddWithValue("@appName", appName);
            command.Parameters.AddWithValue("@titleEncrypted", titleEncrypted);
            command.ExecuteNonQuery();
        }

        public List<CommandEntry> GetRecentCommands(int count)
        {
            var commands = new List<CommandEntry>();
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT Timestamp, Directory, Command
                FROM Commands
                ORDER BY Timestamp DESC
                LIMIT @count
            ";
            command.Parameters.AddWithValue("@count", count);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                commands.Add(new CommandEntry
                {
                    Timestamp = DateTime.Parse(reader.GetString(0)),
                    Directory = reader.GetString(1),
                    Command = reader.GetString(2)
                });
            }

            return commands;
        }

        public List<NoteEntry> GetRecentNotes(int count)
        {
            var notes = new List<NoteEntry>();
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT Timestamp, Directory, Text
                FROM Notes
                ORDER BY Timestamp DESC
                LIMIT @count
            ";
            command.Parameters.AddWithValue("@count", count);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                notes.Add(new NoteEntry
                {
                    Timestamp = DateTime.Parse(reader.GetString(0)),
                    Directory = reader.GetString(1),
                    Text = reader.GetString(2)
                });
            }

            return notes;
        }

        public List<AppActivityEntry> GetRecentAppActivity(int count)
        {
            var activities = new List<AppActivityEntry>();
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT Timestamp, AppName, TitleEncrypted
                FROM AppActivity
                ORDER BY Timestamp DESC
                LIMIT @count
            ";
            command.Parameters.AddWithValue("@count", count);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                activities.Add(new AppActivityEntry
                {
                    Timestamp = DateTime.Parse(reader.GetString(0)),
                    AppName = reader.GetString(1),
                    TitleEncrypted = reader.GetString(2)
                });
            }

            return activities;
        }

        public DateTime? GetLastCommandTimestamp()
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT Timestamp
                FROM Commands
                ORDER BY Timestamp DESC
                LIMIT 1
            ";

            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                return DateTime.Parse(reader.GetString(0));
            }

            return null;
        }

        public void AddCopyAction(DateTime timestamp, string text, string sourceApp)
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO CopyActions (Timestamp, Text, SourceApp)
                VALUES (@timestamp, @text, @sourceApp)
            ";
            command.Parameters.AddWithValue("@timestamp", timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
            command.Parameters.AddWithValue("@text", text);
            command.Parameters.AddWithValue("@sourceApp", sourceApp);
            command.ExecuteNonQuery();
        }

        public List<CopyEntry> GetRecentCopyActions(int count)
        {
            var copies = new List<CopyEntry>();
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT Timestamp, Text, SourceApp
                FROM CopyActions
                ORDER BY Timestamp DESC
                LIMIT @count
            ";
            command.Parameters.AddWithValue("@count", count);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                copies.Add(new CopyEntry
                {
                    Timestamp = DateTime.Parse(reader.GetString(0)),
                    Text = reader.GetString(1),
                    SourceApp = reader.GetString(2)
                });
            }

            return copies;
        }
    }

    public class CommandEntry
    {
        public DateTime Timestamp { get; set; }
        public string Directory { get; set; } = string.Empty;
        public string Command { get; set; } = string.Empty;
    }

    public class NoteEntry
    {
        public DateTime Timestamp { get; set; }
        public string Directory { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
    }

    public class AppActivityEntry
    {
        public DateTime Timestamp { get; set; }
        public string AppName { get; set; } = string.Empty;
        public string TitleEncrypted { get; set; } = string.Empty;
    }

    public class CopyEntry
    {
        public DateTime Timestamp { get; set; }
        public string Text { get; set; } = string.Empty;
        public string SourceApp { get; set; } = string.Empty;
    }
}

