using ActivityTracker.Database;
using ActivityTracker.UI;
using System;

namespace ActivityTracker.Commands
{
    [Command("ADD", "Add a new task")]
    [Parameter("title", ParameterType.Required, "Task title")]
    [Parameter("priority", ParameterType.Optional, "Task priority (Critical, High, Medium, Low)", "Medium")]
    [Parameter("project", ParameterType.Optional, "Project tag (+project)")]
    [Parameter("context", ParameterType.Optional, "Context tag (@context)")]
    [Parameter("due", ParameterType.Optional, "Due date (2026-12-31, +1d, +1w, +1m, +1h, +0.5h)")]
    [Parameter("start", ParameterType.Optional, "Planned start date (same formats as due)")]
    [Parameter("description", ParameterType.Optional, "Task description (desc:text — must be the last marker)")]
    [Example("/ADD Fix bug Critical +auth @laptop due:2024-12-31")]
    [Example("/ADD Review documentation")]
    [Example("/ADD Fix login High +auth @laptop due:2026-12-31 desc:Root cause is a stale token")]
    [Example("/ADD Call vendor due:+1d")]

    public class AddCommand : CommandBase
    {
        public override void Execute(CommandContext context)
        {
            if (Database == null)
            {
                context.AddError("Database not available");
                return;
            }

            var title = context.GetParameter<string>("title");
            var priority = context.GetParameter<string>("priority");
            var project = context.GetParameter<string>("project");
            var contextTag = context.GetParameter<string>("context");
            var dueDateStr = context.GetParameter<string>("due");
            var startDateStr = context.GetParameter<string>("start");
            var description = context.HasParameter("description") ? context.GetParameter<string>("description") : null;

            DateTime? dueDate = null;
            if (!string.IsNullOrEmpty(dueDateStr))
            {
                if (!DueDateParser.TryParse(dueDateStr, out var parsedDate))
                {
                    context.AddError($"Invalid date '{dueDateStr}'. Use e.g. 2026-12-31, +1d, +1w, +0.5h");
                    return;
                }
                dueDate = parsedDate;
            }

            DateTime? startDate = null;
            if (!string.IsNullOrEmpty(startDateStr))
            {
                if (!DueDateParser.TryParse(startDateStr, out var parsedStart))
                {
                    context.AddError($"Invalid start date '{startDateStr}'. Use e.g. 2026-12-31, +1d, +1w, +0.5h");
                    return;
                }
                startDate = parsedStart;
            }

            var shortKey = ShortKeyGenerator.GenerateUniqueKey(Database);
            Database.AddTodo(shortKey, title, "Todo", priority, project, contextTag, DateTime.Now, dueDate, null, description, startDate);

            context.Parameters["shortkey"] = shortKey;
            context.Parameters["action"] = "task_added";
            context.Reply = $"Added **{shortKey}**" +
                (dueDate.HasValue ? $" · due {dueDate.Value:MMM d}" : "") +
                " · list updated";
        }
    }
}
