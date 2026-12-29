using ActivityTracker.Database;

namespace ActivityTracker.Commands
{
    [Command("CLEAR", "Clear all filters")]
    [Example("/CLEAR")]
    public class ClearCommand : CommandBase
    {
        public override void Execute(CommandContext context)
        {
            // This will be handled by the TodoWindow, which will refresh the UI
            context.Parameters["action"] = "clear_filters";
            context.Reply = "Filters cleared";
        }
    }
}