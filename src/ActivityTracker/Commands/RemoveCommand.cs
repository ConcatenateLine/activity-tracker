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

            if (Database.GetTodoByShortKey(shortKey) == null)
            {
                context.AddError($"Task '{shortKey}' not found");
                return;
            }
           
            Database.DeleteTodo(shortKey);

            context.Parameters["action"] = "task_removed";
            context.Reply = $"Removed **{shortKey}** · list updated";
        }
    }
}