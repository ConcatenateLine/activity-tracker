namespace ActivityTracker.Commands
{
    [Command("FIND", "Search tasks by title or description")]
    [Parameter("text", ParameterType.Required, "Text to search for")]
    [Example("/FIND login bug")]
    public class FindCommand : CommandBase
    {
        public override void Execute(CommandContext context)
        {
            var text = context.GetParameter<string>("text").Trim();
            if (text.Length == 0)
            {
                context.AddError("FIND requires search text");
                return;
            }

            // No database work here; the window applies the search when it rebuilds the list
            context.Parameters["text"] = text;
            context.Parameters["action"] = "apply_search";
            context.Reply = $"Search set · \"{text}\"";
        }
    }
}
