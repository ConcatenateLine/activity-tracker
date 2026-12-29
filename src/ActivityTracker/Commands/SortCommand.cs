using System;

namespace ActivityTracker.Commands
{
    [Command("SORT", "Change how the task list is ordered")]
    [Parameter("mode", ParameterType.Required, "smart (default), due, priority, created, or key")]
    [Example("/SORT due")]
    [Example("/SORT priority")]
    public class SortCommand : CommandBase
    {
        private static readonly string[] ValidModes = { "smart", "due", "priority", "created", "key" };

        public override void Execute(CommandContext context)
        {
            var mode = context.GetParameter<string>("mode").Trim().ToLowerInvariant();
            var match = Array.Find(ValidModes, m => m == mode);

            if (match == null)
            {
                context.AddError($"Unknown sort mode: {mode}. Use: {string.Join(", ", ValidModes)}");
                return;
            }

            context.Parameters["mode"] = match;
            context.Parameters["action"] = "apply_sort";
            context.Reply = $"Sort → {match}";
        }
    }
}
