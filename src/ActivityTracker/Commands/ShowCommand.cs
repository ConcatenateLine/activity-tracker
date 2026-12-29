using System;
using ActivityTracker.Database;

namespace ActivityTracker.Commands
{
    [Command("SHOW", "Show the details of a task")]
    [Parameter("shortkey", ParameterType.Required, "Task short key (e.g., TMA12)")]
    [Example("/SHOW TMA12")]
    public class ShowCommand : CommandBase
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

            // Hand the canonical key (as stored) to the window
            context.Parameters["shortkey"] = todo.ShortKey;
            context.Parameters["action"] = "show_task";
            context.Reply = $"Showing **{todo.ShortKey}**";
        }
    }
}
