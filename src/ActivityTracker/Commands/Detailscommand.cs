using System;
using ActivityTracker.Database;

namespace ActivityTracker.Commands
{
    [Command("DETAILS", "Show the summary of a project")]
    [Parameter("project", ParameterType.Required, "Project name (e.g., auth or +auth)")]
    [Example("/DETAILS auth")]
    [Example("/DETAILS +auth")]
    public class DetailsCommand : CommandBase
    {
        public override void Execute(CommandContext context)
        {
            if (Database == null)
            {
                context.AddError("Database not available");
                return;
            }

            var project = context.GetParameter<string>("project").Trim().TrimStart('+');
            if (project.Length == 0)
            {
                context.AddError("DETAILS requires a project name");
                return;
            }

            // Project matching is case-insensitive in the database
            var tasks = Database.GetTodos(null, null, project, null);
            if (tasks.Count == 0)
            {
                context.AddError($"Project '{project}' has no tasks");
                return;
            }

            // Hand the project name exactly as stored
            context.Parameters["project"] = tasks[0].Project ?? project;
            context.Parameters["action"] = "show_project";
            context.Reply = $"Showing project **{tasks[0].Project ?? project}** · {tasks.Count} tasks";
        }
    }
}
