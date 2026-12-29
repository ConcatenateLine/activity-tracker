using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using ActivityTracker.Database;

namespace ActivityTracker.Commands
{
    [Command("EXPORT", "Export a project's tasks to a CSV or Markdown file")]
    [Parameter("project", ParameterType.Required, "Project name (e.g., auth or +auth)")]
    [Parameter("format", ParameterType.Optional, "csv or md (default: md)")]
    [Example("/EXPORT auth")]
    [Example("/EXPORT auth csv")]
    public class ExportCommand : CommandBase
    {
        private static readonly string[] PriorityOrder = { "Critical", "High", "Medium", "Low" };

        public override void Execute(CommandContext context)
        {
            if (Database == null)
            {
                context.AddError("Database not available");
                return;
            }

            var project = context.GetParameter<string>("project").Trim().TrimStart('+');
            if (project.Length == 0)
            {
                context.AddError("EXPORT requires a project name");
                return;
            }

            var format = context.HasParameter("format")
                ? context.GetParameter<string>("format").Trim().ToLowerInvariant()
                : "md";
            if (format == "markdown") format = "md";

            if (format != "md" && format != "csv")
            {
                context.AddError($"Unknown format: {format}. Use: md, csv");
                return;
            }

            var tasks = Database.GetTodos(null, null, project, null);
            if (tasks.Count == 0)
            {
                context.AddError($"Project '{project}' has no tasks");
                return;
            }

            var name = tasks[0].Project ?? project;
            var content = format == "csv" ? ToCsv(tasks) : ToMarkdown(name, tasks);

            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "ActivityTracker", "Exports");
            Directory.CreateDirectory(folder);

            var fileName = $"{SanitizeFileName(name)}-{DateTime.Now:yyyyMMdd-HHmmss}.{format}";
            var fullPath = Path.Combine(folder, fileName);
            File.WriteAllText(fullPath, content, new UTF8Encoding(false));

            context.Parameters["path"] = fullPath;
            context.Parameters["action"] = "export_done";
            context.Reply = $"Exported {tasks.Count} tasks → {fileName}";
        }

        // ── CSV ───────────────────────────────────────────────────────────────────

        private string ToCsv(List<TodoEntry> tasks)
        {
            var sb = new StringBuilder();
            sb.AppendLine("ShortKey,Title,Status,Priority,Project,Context,CreatedDate,DueDate,CompletedDate,Description,Comments");

            foreach (var t in tasks.OrderBy(x => x.CreatedDate))
            {
                var notes = Database?.GetTodoNotes(t.ShortKey) ?? new List<TodoNote>();
                var commentsJson = SerializeNotesToJson(notes);
                sb.AppendLine(string.Join(",",
                    Csv(t.ShortKey), Csv(t.Title), Csv(t.Status), Csv(t.Priority),
                    Csv(t.Project ?? ""), Csv(t.Context ?? ""),
                    Csv(t.CreatedDate.ToString("yyyy-MM-dd HH:mm")),
                    Csv(t.DueDate?.ToString("yyyy-MM-dd") ?? ""),
                    Csv(t.CompletedDate?.ToString("yyyy-MM-dd HH:mm") ?? ""),
                    Csv(t.Description ?? ""),
                    Csv(commentsJson)));
            }

            return sb.ToString();
        }

        private static string Csv(string value)
        {
            if (value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0)
                return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        // ── Markdown ──────────────────────────────────────────────────────────────

        private string ToMarkdown(string project, List<TodoEntry> tasks)
        {
            var now = DateTime.Now;
            var active = tasks.Where(t => !t.Status.Equals("Archived", StringComparison.OrdinalIgnoreCase)).ToList();
            var completed = active.Count(t => t.Status.Equals("Completed", StringComparison.OrdinalIgnoreCase));
            var open = active.Count - completed;
            var overdue = active.Count(t => !t.Status.Equals("Completed", StringComparison.OrdinalIgnoreCase) &&
                                             t.DueDate.HasValue && t.DueDate.Value.Date < now.Date);
            var pct = active.Count == 0 ? 0 : (int)Math.Round(100.0 * completed / active.Count);
            var start = tasks.Min(t => t.CreatedDate);

            var sb = new StringBuilder();
            sb.AppendLine($"# Project: {project}");
            sb.AppendLine();
            sb.AppendLine($"_Exported {now:yyyy-MM-dd HH:mm}_");
            sb.AppendLine();
            sb.AppendLine("## Summary");
            sb.AppendLine();
            sb.AppendLine($"- **Progress:** {completed}/{active.Count} tasks completed ({pct}%)");
            sb.AppendLine($"- **Open:** {open}   **Overdue:** {overdue}   **Archived:** {tasks.Count - active.Count}");
            sb.AppendLine($"- **Started:** {start:yyyy-MM-dd}");
            sb.AppendLine();

            sb.AppendLine("## Open tasks by priority");
            sb.AppendLine();
            foreach (var p in PriorityOrder)
            {
                var count = active.Count(t => t.Priority.Equals(p, StringComparison.OrdinalIgnoreCase) &&
                                               !t.Status.Equals("Completed", StringComparison.OrdinalIgnoreCase));
                sb.AppendLine($"- {p}: {count}");
            }
            sb.AppendLine();

            sb.AppendLine("## Tasks");
            sb.AppendLine();
            sb.AppendLine("| Key | Title | Status | Priority | Context | Due | Completed | Comments | Description |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|");

            foreach (var t in tasks.OrderBy(x => x.CreatedDate))
            {
                var notes = Database?.GetTodoNotes(t.ShortKey) ?? new List<TodoNote>();
                var commentsJson = SerializeNotesToJson(notes);
                sb.AppendLine("| " + string.Join(" | ",
                    t.ShortKey,
                    MdEscape(t.Title),
                    t.Status,
                    t.Priority,
                    t.Context ?? "",
                    t.DueDate?.ToString("yyyy-MM-dd") ?? "",
                    t.CompletedDate?.ToString("yyyy-MM-dd") ?? "",
                    MdEscape(commentsJson),
                    MdEscapeDesc(t.Description ?? "")) + " |");
            }

            return sb.ToString();
        }

        private static string MdEscape(string value) => value.Replace("|", "\\|");

                // Markdown table cells can't contain raw newlines or unescaped pipes
        private static string MdEscapeDesc(string value) =>
            value.Replace("|", "\\|").Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ");


        private static string SerializeNotesToJson(List<TodoNote> notes)
        {
            var serialized = notes.Select(n => new
            {
                text = n.Text,
                date = n.CreatedDate.ToString("yyyy-MM-dd HH:mm")
            });
            return JsonSerializer.Serialize(serialized);
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength) return value;
            return value.Substring(0, Math.Max(0, maxLength - 1)) + "…";
        }

        private static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var clean = new string(name.Select(c => invalid.Contains(c) ? '-' : c).ToArray());
            return clean.Length == 0 ? "project" : clean;
        }
    }
}
