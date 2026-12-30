using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;

namespace ActivityTracker.Database
{
#nullable enable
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
                        Text TEXT NOT NULL,
                        Source TEXT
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

                    CREATE TABLE Todos (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        ShortKey TEXT UNIQUE NOT NULL,
                        Title TEXT NOT NULL,
                        Status TEXT NOT NULL,
                        Priority TEXT NOT NULL,
                        Project TEXT,
                        Context TEXT,
                        CreatedDate DATETIME NOT NULL,
                        DueDate DATETIME,
                        CompletedDate DATETIME,
                        Description TEXT,
                        StartDate DATETIME
                    );

                    CREATE TABLE TodoNotes (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        ShortKey TEXT NOT NULL,
                        Text TEXT NOT NULL,
                        CreatedDate DATETIME NOT NULL
                    );

                    CREATE TABLE CommandLog (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Timestamp DATETIME NOT NULL,
                        ExchangeId INTEGER NOT NULL,
                        IsCommand INTEGER NOT NULL,
                        Text TEXT NOT NULL,
                        Outcome TEXT NOT NULL DEFAULT 'ok'
                    );

                    CREATE INDEX idx_commands_timestamp ON Commands(Timestamp DESC);
                    CREATE INDEX idx_notes_timestamp ON Notes(Timestamp DESC);
                    CREATE INDEX idx_apps_timestamp ON AppActivity(Timestamp DESC);
                    CREATE INDEX idx_copy_timestamp ON CopyActions(Timestamp DESC);
                    CREATE INDEX idx_todos_status ON Todos(Status);
                    CREATE INDEX idx_todos_priority ON Todos(Priority);
                    CREATE INDEX idx_todos_shortkey ON Todos(ShortKey);
                    CREATE INDEX idx_todonotes_shortkey ON TodoNotes(ShortKey);
                    CREATE INDEX idx_commandlog_timestamp ON CommandLog(Timestamp DESC);
                ";
                command.ExecuteNonQuery();
            }
            else
            {
                // Migration: Add CopyActions table if it doesn't exist (for existing databases)
                EnsureCopyActionsTableExists();
                // Migration: Add Todos table if it doesn't exist (for existing databases)
                EnsureTodosTableExists();
                EnsureTodoNotesTableExists();
            }

            // Migration: Notes.Source column (how the note was captured).
            EnsureNotesSourceColumn();
            // Migration: CommandLog table (Tasks-window command transcript).
            EnsureCommandLogTableExists();
            // Migration: Todos.StartDate column (Gantt start→due bars).
            EnsureTodosStartDateColumn();
        }

        private void EnsureTodosStartDateColumn()
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var check = connection.CreateCommand();
            check.CommandText = "PRAGMA table_info(Todos)";
            using var reader = check.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), "StartDate", StringComparison.OrdinalIgnoreCase))
                    return;
            }
            reader.Close();

            using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE Todos ADD COLUMN StartDate DATETIME";
            alter.ExecuteNonQuery();
        }

        private void EnsureCommandLogTableExists()
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var check = connection.CreateCommand();
            check.CommandText = @"
                SELECT name FROM sqlite_master
                WHERE type='table' AND name='CommandLog'
            ";
            if (check.ExecuteScalar() != null) return;

            using var create = connection.CreateCommand();
            create.CommandText = @"
                CREATE TABLE CommandLog (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Timestamp DATETIME NOT NULL,
                    ExchangeId INTEGER NOT NULL,
                    IsCommand INTEGER NOT NULL,
                    Text TEXT NOT NULL,
                    Outcome TEXT NOT NULL DEFAULT 'ok'
                );
                CREATE INDEX idx_commandlog_timestamp ON CommandLog(Timestamp DESC);
            ";
            create.ExecuteNonQuery();
        }

        private void EnsureNotesSourceColumn()
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var check = connection.CreateCommand();
            check.CommandText = "PRAGMA table_info(Notes)";
            using var reader = check.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), "Source", StringComparison.OrdinalIgnoreCase))
                    return;
            }
            reader.Close();

            using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE Notes ADD COLUMN Source TEXT";
            alter.ExecuteNonQuery();
        }

        private void EnsureTodoNotesTableExists()
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var checkCommand = connection.CreateCommand();
            checkCommand.CommandText = @"
                SELECT name FROM sqlite_master 
                WHERE type='table' AND name='TodoNotes'
            ";

            var tableName = checkCommand.ExecuteScalar();
            if (tableName != null) return;

            using var createCommand = connection.CreateCommand();
            createCommand.CommandText = @"
                CREATE TABLE TodoNotes (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    ShortKey TEXT NOT NULL,
                    Text TEXT NOT NULL,
                    CreatedDate DATETIME NOT NULL
                );

                CREATE INDEX idx_todonotes_shortkey ON TodoNotes(ShortKey);
            ";
            createCommand.ExecuteNonQuery();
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

        private void EnsureTodosTableExists()
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            // Check if Todos table exists
            using var checkCommand = connection.CreateCommand();
            checkCommand.CommandText = @"
                SELECT name FROM sqlite_master 
                WHERE type='table' AND name='Todos'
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
                CREATE TABLE Todos (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    ShortKey TEXT UNIQUE NOT NULL,
                    Title TEXT NOT NULL,
                    Status TEXT NOT NULL,
                    Priority TEXT NOT NULL,
                    Project TEXT,
                    Context TEXT,
                    CreatedDate DATETIME NOT NULL,
                    DueDate DATETIME,
                    CompletedDate DATETIME,
                    Description TEXT
                );

                CREATE INDEX idx_todos_status ON Todos(Status);
                CREATE INDEX idx_todos_priority ON Todos(Priority);
                CREATE INDEX idx_todos_shortkey ON Todos(ShortKey);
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

        public void AddNote(DateTime timestamp, string directory, string text, string source = "")
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO Notes (Timestamp, Directory, Text, Source)
                VALUES (@timestamp, @directory, @text, @source)
            ";
            command.Parameters.AddWithValue("@timestamp", timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
            command.Parameters.AddWithValue("@directory", directory);
            command.Parameters.AddWithValue("@text", text);
            command.Parameters.AddWithValue("@source", source);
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
                SELECT Timestamp, Directory, Text, Source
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
                    Text = reader.GetString(2),
                    Source = reader.IsDBNull(3) ? string.Empty : reader.GetString(3)
                });
            }

            return notes;
        }

        /// <summary>
        /// Logs one row of a Tasks-window command exchange. Each exchange
        /// writes two rows sharing <paramref name="exchangeId"/>: the command
        /// bubble (isCommand=true) and the reply (isCommand=false). Outcome is
        /// 'ok' | 'info' | 'error' and is stored on both rows.
        /// </summary>
        public void AddCommandLogEntry(DateTime timestamp, long exchangeId, bool isCommand, string text, string outcome)
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO CommandLog (Timestamp, ExchangeId, IsCommand, Text, Outcome)
                VALUES (@timestamp, @exchangeId, @isCommand, @text, @outcome)
            ";
            command.Parameters.AddWithValue("@timestamp", timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
            command.Parameters.AddWithValue("@exchangeId", exchangeId);
            command.Parameters.AddWithValue("@isCommand", isCommand ? 1 : 0);
            command.Parameters.AddWithValue("@text", text);
            command.Parameters.AddWithValue("@outcome", outcome);
            command.ExecuteNonQuery();
        }

        /// <summary>Most recent log rows, newest first (Id DESC).</summary>
        public List<CommandLogEntry> GetRecentCommandLog(int count)
        {
            var entries = new List<CommandLogEntry>();
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT Id, Timestamp, ExchangeId, IsCommand, Text, Outcome
                FROM CommandLog
                ORDER BY Id DESC
                LIMIT @count
            ";
            command.Parameters.AddWithValue("@count", count);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                entries.Add(new CommandLogEntry
                {
                    Id = reader.GetInt64(0),
                    Timestamp = DateTime.Parse(reader.GetString(1)),
                    ExchangeId = reader.GetInt64(2),
                    IsCommand = reader.GetInt32(3) != 0,
                    Text = reader.GetString(4),
                    Outcome = reader.GetString(5)
                });
            }

            return entries;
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

        public void AddTodo(string shortKey, string title, string status, string priority,
            string? project, string? context, DateTime createdDate, DateTime? dueDate,
            DateTime? completedDate, string? description, DateTime? startDate = null)
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO Todos (ShortKey, Title, Status, Priority, Project, Context, CreatedDate, DueDate, CompletedDate, Description, StartDate)
                VALUES (@shortKey, @title, @status, @priority, @project, @context, @createdDate, @dueDate, @completedDate, @description, @startDate)
            ";
            command.Parameters.AddWithValue("@shortKey", shortKey);
            command.Parameters.AddWithValue("@title", title);
            command.Parameters.AddWithValue("@status", status);
            command.Parameters.AddWithValue("@priority", priority);
            command.Parameters.AddWithValue("@project", project ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("@context", context ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("@createdDate", createdDate.ToString("yyyy-MM-dd HH:mm:ss"));
            command.Parameters.AddWithValue("@dueDate", dueDate?.ToString("yyyy-MM-dd HH:mm:ss") ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("@completedDate", completedDate?.ToString("yyyy-MM-dd HH:mm:ss") ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("@description", description ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("@startDate", startDate?.ToString("yyyy-MM-dd HH:mm:ss") ?? (object)DBNull.Value);
            command.ExecuteNonQuery();
        }

        public List<TodoEntry> GetTodos(string? statusFilter = null, string? priorityFilter = null, 
            string? projectFilter = null, string? contextFilter = null)
        {
            var todos = new List<TodoEntry>();
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            var whereClause = "WHERE 1=1";
            if (!string.IsNullOrEmpty(statusFilter))
                whereClause += " AND Status = @status COLLATE NOCASE";
            if (!string.IsNullOrEmpty(priorityFilter))
                whereClause += " AND Priority = @priority COLLATE NOCASE";
            if (!string.IsNullOrEmpty(projectFilter))
                whereClause += " AND Project = @project COLLATE NOCASE";
            if (!string.IsNullOrEmpty(contextFilter))
                whereClause += " AND Context = @context COLLATE NOCASE";

            using var command = connection.CreateCommand();
            command.CommandText = $@"
                SELECT Id, ShortKey, Title, Status, Priority, Project, Context, CreatedDate, DueDate, CompletedDate, Description, StartDate
                FROM Todos
                {whereClause}
                ORDER BY CreatedDate DESC
            ";

            if (!string.IsNullOrEmpty(statusFilter))
                command.Parameters.AddWithValue("@status", statusFilter);
            if (!string.IsNullOrEmpty(priorityFilter))
                command.Parameters.AddWithValue("@priority", priorityFilter);
            if (!string.IsNullOrEmpty(projectFilter))
                command.Parameters.AddWithValue("@project", projectFilter);
            if (!string.IsNullOrEmpty(contextFilter))
                command.Parameters.AddWithValue("@context", contextFilter);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                todos.Add(new TodoEntry
                {
                    Id = reader.GetInt32(0),
                    ShortKey = reader.GetString(1),
                    Title = reader.GetString(2),
                    Status = reader.GetString(3),
                    Priority = reader.GetString(4),
                    Project = reader.IsDBNull(5) ? null : reader.GetString(5),
                    Context = reader.IsDBNull(6) ? null : reader.GetString(6),
                    CreatedDate = DateTime.Parse(reader.GetString(7)),
                    DueDate = reader.IsDBNull(8) ? null : DateTime.Parse(reader.GetString(8)),
                    CompletedDate = reader.IsDBNull(9) ? null : DateTime.Parse(reader.GetString(9)),
                    Description = reader.IsDBNull(10) ? null : reader.GetString(10),
                    StartDate = reader.IsDBNull(11) ? null : DateTime.Parse(reader.GetString(11))
                });
            }

            return todos;
        }

        public TodoEntry? GetTodoByShortKey(string shortKey)
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT Id, ShortKey, Title, Status, Priority, Project, Context, CreatedDate, DueDate, CompletedDate, Description, StartDate
                FROM Todos
                WHERE ShortKey = @shortKey COLLATE NOCASE
            ";
            command.Parameters.AddWithValue("@shortKey", shortKey);

            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                return new TodoEntry
                {
                    Id = reader.GetInt32(0),
                    ShortKey = reader.GetString(1),
                    Title = reader.GetString(2),
                    Status = reader.GetString(3),
                    Priority = reader.GetString(4),
                    Project = reader.IsDBNull(5) ? null : reader.GetString(5),
                    Context = reader.IsDBNull(6) ? null : reader.GetString(6),
                    CreatedDate = DateTime.Parse(reader.GetString(7)),
                    DueDate = reader.IsDBNull(8) ? null : DateTime.Parse(reader.GetString(8)),
                    CompletedDate = reader.IsDBNull(9) ? null : DateTime.Parse(reader.GetString(9)),
                    Description = reader.IsDBNull(10) ? null : reader.GetString(10),
                    StartDate = reader.IsDBNull(11) ? null : DateTime.Parse(reader.GetString(11))
                };
            }

            return null;
        }

        public void UpdateTodo(string shortKey, string? title = null, string? status = null, 
            string? priority = null, string? project = null, string? context = null, 
            DateTime? dueDate = null, DateTime? completedDate = null, string? description = null,
            DateTime? startDate = null)
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            var updates = new List<string>();
            var parameters = new List<SqliteParameter>();

            if (title != null)
            {
                updates.Add("Title = @title");
                parameters.Add(new SqliteParameter("@title", title));
            }
            if (status != null)
            {
                updates.Add("Status = @status");
                parameters.Add(new SqliteParameter("@status", status));

                // Keep CompletedDate in sync unless the caller passed one explicitly
                if (completedDate == null)
                {
                    if (status.Equals("Completed", StringComparison.OrdinalIgnoreCase))
                    {
                        updates.Add("CompletedDate = @autoCompleted");
                        parameters.Add(new SqliteParameter("@autoCompleted", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
                    }
                    else
                    {
                        updates.Add("CompletedDate = NULL");
                    }
                }

                // Derive StartDate when work begins (preserve existing/manual start date).
                if (startDate == null && status.Equals("InProgress", StringComparison.OrdinalIgnoreCase))
                {
                    updates.Add("StartDate = COALESCE(StartDate, @autoStartDate)");
                    parameters.Add(new SqliteParameter("@autoStartDate", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
                }
            }
            if (priority != null)
            {
                updates.Add("Priority = @priority");
                parameters.Add(new SqliteParameter("@priority", priority));
            }
            if (project != null)
            {
                updates.Add("Project = @project");
                parameters.Add(new SqliteParameter("@project", project ?? (object)DBNull.Value));
            }
            if (context != null)
            {
                updates.Add("Context = @context");
                parameters.Add(new SqliteParameter("@context", context ?? (object)DBNull.Value));
            }
            if (dueDate != null)
            {
                updates.Add("DueDate = @dueDate");
                parameters.Add(new SqliteParameter("@dueDate", dueDate?.ToString("yyyy-MM-dd HH:mm:ss") ?? (object)DBNull.Value));
            }
            if (completedDate != null)
            {
                updates.Add("CompletedDate = @completedDate");
                parameters.Add(new SqliteParameter("@completedDate", completedDate?.ToString("yyyy-MM-dd HH:mm:ss") ?? (object)DBNull.Value));
            }
            if (description != null)
            {
                updates.Add("Description = @description");
                parameters.Add(new SqliteParameter("@description", description ?? (object)DBNull.Value));
            }
            if (startDate != null)
            {
                updates.Add("StartDate = @startDate");
                parameters.Add(new SqliteParameter("@startDate", startDate?.ToString("yyyy-MM-dd HH:mm:ss") ?? (object)DBNull.Value));
            }

            if (updates.Count == 0) return;

            using var command = connection.CreateCommand();
            command.CommandText = $@"
                UPDATE Todos
                SET {string.Join(", ", updates)}
                WHERE ShortKey = @shortKey COLLATE NOCASE
            ";
            command.Parameters.AddRange(parameters.ToArray());
            command.Parameters.AddWithValue("@shortKey", shortKey);
            command.ExecuteNonQuery();
        }

        public void DeleteTodo(string shortKey)
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var noteCommand = connection.CreateCommand();
            noteCommand.CommandText = "DELETE FROM TodoNotes WHERE ShortKey = @shortKey COLLATE NOCASE";
            noteCommand.Parameters.AddWithValue("@shortKey", shortKey);
            noteCommand.ExecuteNonQuery();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                DELETE FROM Todos
                WHERE ShortKey = @shortKey COLLATE NOCASE
            ";
            command.Parameters.AddWithValue("@shortKey", shortKey);
            command.ExecuteNonQuery();
        }

        public bool ShortKeyExists(string shortKey)
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT COUNT(*)
                FROM Todos
                WHERE ShortKey = @shortKey COLLATE NOCASE
            ";
            command.Parameters.AddWithValue("@shortKey", shortKey);

            var count = Convert.ToInt32(command.ExecuteScalar());
            return count > 0;
        }

        public void AddTodoNote(string shortKey, string text)
        {
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO TodoNotes (ShortKey, Text, CreatedDate)
                VALUES (@shortKey, @text, @createdDate)
            ";
            command.Parameters.AddWithValue("@shortKey", shortKey);
            command.Parameters.AddWithValue("@text", text);
            command.Parameters.AddWithValue("@createdDate", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            command.ExecuteNonQuery();
        }

        public List<TodoNote> GetTodoNotes(string shortKey)
        {
            var notes = new List<TodoNote>();
            using var connection = new SqliteConnection($"Data Source={_dbPath}");
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT Id, ShortKey, Text, CreatedDate
                FROM TodoNotes
                WHERE ShortKey = @shortKey COLLATE NOCASE
                ORDER BY CreatedDate ASC
            ";
            command.Parameters.AddWithValue("@shortKey", shortKey);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                notes.Add(new TodoNote
                {
                    Id = reader.GetInt32(0),
                    ShortKey = reader.GetString(1),
                    Text = reader.GetString(2),
                    CreatedDate = DateTime.Parse(reader.GetString(3))
                });
            }

            return notes;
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
        public string Source { get; set; } = string.Empty;
    }

    public class CommandLogEntry
    {
        public long Id { get; set; }
        public DateTime Timestamp { get; set; }
        public long ExchangeId { get; set; }
        /// <summary>True = the user's command bubble; false = the reply row.</summary>
        public bool IsCommand { get; set; }
        public string Text { get; set; } = string.Empty;
        /// <summary>'ok' | 'info' | 'error'.</summary>
        public string Outcome { get; set; } = "ok";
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

    public class TodoEntry
    {
        public int Id { get; set; }
        public string ShortKey { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Priority { get; set; } = string.Empty;
        public string? Project { get; set; }
        public string? Context { get; set; }
        public DateTime CreatedDate { get; set; }
        public DateTime? DueDate { get; set; }
        public DateTime? CompletedDate { get; set; }
        public string? Description { get; set; }
        /// <summary>Planned start for Gantt bars; null falls back to CreatedDate.</summary>
        public DateTime? StartDate { get; set; }
    }

    public class TodoNote
    {
        public int Id { get; set; }
        public string ShortKey { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public DateTime CreatedDate { get; set; }
    }
}

