using System.Linq;
using ActivityTracker.Database;

namespace ActivityTracker.Commands
{
    [Command("REMOVE", "Delete a task")]
    [CommandAlias("DELETE")]
    [CommandAlias("DEL")]
    [Parameter("shortkey", ParameterType.Required, "Task short key (e.g., TMA12)")]
    [Example("/REMOVE TMA12")]
    [Example("/DEL TMA47")]
    public class RemoveCommand : CommandBase
    {
        public override void Execute(CommandContext context)
        {
            if (Database == null)
            {
                context.AddError("Database not available");
                return;
            }

            var shortKey = context.GetParameter<string>("shortkey");

            var existing = Database.GetTodoByShortKey(shortKey);
            if (existing == null)
            {
                // Suggest real keys + a /FIND hint instead of a bare "not found" (spec).
                var sample = Database.GetTodos()
                    .Select(t => t.ShortKey)
                    .Take(3)
                    .ToList();
                context.AddError(sample.Count > 0
                    ? $"Task '{shortKey}' not found — keys look like {string.Join(", ", sample)}. Try /FIND {shortKey} to locate it."
                    : $"Task '{shortKey}' not found — no tasks exist yet. Try /ADD to create one.");
                return;
            }
           
            Database.DeleteTodo(shortKey);

            context.Parameters["action"] = "task_removed";
            context.Reply = $"Removed **{shortKey}** · list updated";
        }
    }
}