using ActivityTracker.Database;

namespace ActivityTracker.Commands
{
    [Command("FILTER", "Filter tasks")]
    [Parameter("type", ParameterType.Required, "Filter type (status, priority, project, context)")]
    [Parameter("value", ParameterType.Required, "Filter value")]
    [Example("/FILTER status Todo")]
    [Example("/FILTER priority High")]
    [Example("/FILTER project +work")]
    public class FilterCommand : CommandBase
    {
        public override void Execute(CommandContext context)
        {
            var filterType = context.GetParameter<string>("type");
            var filterValue = context.GetParameter<string>("value");

            context.Parameters["filter_type"] = filterType;
            context.Parameters["filter_value"] = filterValue;
            context.Parameters["action"] = "apply_filter";
            context.Reply = $"Filter set · {filterType} {filterValue}";
        }
    }
}