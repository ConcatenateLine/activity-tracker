using ActivityTracker.Database;

namespace ActivityTracker.Commands
{
    [Command("HELP", "Show help text")]
    [CommandAlias("?")]
    [Example("/HELP")]
    public class HelpCommand : CommandBase
    {
        public override void Execute(CommandContext context)
        {
            context.Parameters["action"] = "show_help";
            context.Reply = "Help opened";
        }
    }
}