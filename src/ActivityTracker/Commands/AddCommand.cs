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
    [Parameter("due", ParameterType.Optional, "Due date")]
    [Parameter("description", ParameterType.Optional, "Task description (desc:text — must be the last marker)")]
    [Example("/ADD Fix bug Critical +auth @laptop due:2024-12-31")]
    [Example("/ADD Review documentation")]
    [Example("/ADD Fix login High +auth @laptop due:2026-12-31 desc:Root cause is a stale token")]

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
            var description = context.HasParameter("description") ? context.GetParameter<string>("description") : null;

            DateTime? dueDate = null;
            if (!string.IsNullOrEmpty(dueDateStr) && DateTime.TryParse(dueDateStr, out var parsedDate))
            {
                dueDate = parsedDate;
            }

            var shortKey = ShortKeyGenerator.GenerateUniqueKey(Database);
            Database.AddTodo(shortKey, title, "Todo", priority, project, contextTag, DateTime.Now, dueDate, null, description);

            context.Parameters["shortkey"] = shortKey;
            context.Parameters["action"] = "task_added";
        }
    }
}