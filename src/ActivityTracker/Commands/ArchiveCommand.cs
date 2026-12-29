using System;
using ActivityTracker.Database;

namespace ActivityTracker.Commands
{
    [Command("ARCHIVE", "Archive a task")]
    [Parameter("shortkey", ParameterType.Required, "Task short key (e.g., TMA12)")]
    [Example("/ARCHIVE TMA12")]
    public class ArchiveCommand : CommandBase
    {
        public override void Execute(CommandContext context)
        {
            if (Database == null)
            {
                context.AddError("Database not available");
                return;
            }

            var shortKey = context.GetParameter<string>("shortkey").Trim();
            var todo = Database.GetTodoByShortKey(shortKey);

            if (todo == null)
            {
                context.AddError($"Task '{shortKey}' not found");
                return;
            }

            if (todo.Status.Equals("Archived", StringComparison.OrdinalIgnoreCase))
            {
                context.AddError($"Task '{shortKey}' is already archived");
                return;
            }

            Database.UpdateTodo(shortKey, status: "Archived");
            context.Parameters["action"] = "task_updated";
            context.Reply = $"Archived **{shortKey}**";
        }
    }
}
