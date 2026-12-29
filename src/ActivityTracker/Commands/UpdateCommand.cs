using System;
using System.Linq;
using ActivityTracker.Database;

namespace ActivityTracker.Commands
{
    [Command("UPDATE", "Update a task field")]
    [CommandAlias("EDIT")]
    [CommandAlias("MODIFY")]
    [Parameter("shortkey", ParameterType.Required, "Task short key (e.g., TMA12)")]
    [Parameter("field", ParameterType.Required, "Field to update (status, priority, title, project, context, due, start, description)")]
    [Parameter("value", ParameterType.Required, "New value")]
    [Example("/UPDATE TMA12 status Completed")]
    [Example("/UPDATE TMA12 priority High")]
    [Example("/EDIT TMA47 title New title")]
    [Example("/EDIT TMA47 description Waiting on API access from platform team")]
    public class UpdateCommand : CommandBase
    {
        private static readonly string[] Statuses   = { "Todo", "InProgress", "Review", "Completed", "Archived" };
        private static readonly string[] Priorities = { "Critical", "High", "Medium", "Low" };

        public override void Execute(CommandContext context)
        {
            if (Database == null) { context.AddError("Database not available"); return; }

            var shortKey = context.GetParameter<string>("shortkey").Trim();
            var field    = context.GetParameter<string>("field").Trim().ToLowerInvariant();
            var value    = context.GetParameter<string>("value").Trim();

            if (Database.GetTodoByShortKey(shortKey) == null)
            {
                context.AddError($"Task '{shortKey}' not found");
                return;
            }

            switch (field)
            {
                case "status":
                {
                    var status = Statuses.FirstOrDefault(s => s.Equals(value, StringComparison.OrdinalIgnoreCase));
                    if (status == null) { context.AddError($"Invalid status '{value}'. Use: {string.Join(", ", Statuses)}"); return; }
                    Database.UpdateTodo(shortKey, status: status);
                    break;
                }
                case "priority":
                {
                    var priority = Priorities.FirstOrDefault(p => p.Equals(value, StringComparison.OrdinalIgnoreCase));
                    if (priority == null) { context.AddError($"Invalid priority '{value}'. Use: {string.Join(", ", Priorities)}"); return; }
                    Database.UpdateTodo(shortKey, priority: priority);
                    break;
                }
                case "title":       Database.UpdateTodo(shortKey, title: value);       break;
                case "project":     Database.UpdateTodo(shortKey, project: value);     break;
                case "context":     Database.UpdateTodo(shortKey, context: value);     break;
                case "description": Database.UpdateTodo(shortKey, description: value); break;
                case "due":
                {
                    if (!DueDateParser.TryParse(value, out var dueDate))
                    { context.AddError($"Invalid date '{value}'. Use e.g. 2026-12-31, +1d, +1w, +0.5h"); return; }
                    Database.UpdateTodo(shortKey, dueDate: dueDate);
                    break;
                }
                case "start":
                {
                    if (!DueDateParser.TryParse(value, out var startDate))
                    { context.AddError($"Invalid date '{value}'. Use e.g. 2026-12-31, +1d, +1w, +0.5h"); return; }
                    Database.UpdateTodo(shortKey, startDate: startDate);
                    break;
                }
                default:
                    context.AddError($"Unknown field: {field}. Valid fields: status, priority, title, project, context, due, start, description");
                    return;
            }

            context.Parameters["action"] = "task_updated";
            context.Reply = $"Updated **{shortKey}** · {field} → {value}";
        }
    }
}
