using System;
using ActivityTracker.Database;

namespace ActivityTracker.Commands
{
    [Command("GANTT", "Open a Gantt timeline for a project")]
    [Parameter("project", ParameterType.Optional, "Project name (e.g., auth or +auth)")]
    [Example("/GANTT auth")]
    [Example("/GANTT +auth")]
    public class GanttCommand : CommandBase
    {
        public override void Execute(CommandContext context)
        {
            if (Database == null)
            {
                context.AddError("Database not available");
                return;
            }

            var project = context.GetParameter<string>("project")?.Trim().TrimStart('+') ?? string.Empty;
            if (project.Length == 0)
            {
                // Spec: /GANTT with no project shows a usage hint, not an error
                context.Parameters["action"] = "gantt_usage";
                context.Reply = "Usage: /GANTT <project> — picks a project like /DETAILS";
                return;
            }

            var tasks = Database.GetTodos(null, null, project, null);
            if (tasks.Count == 0)
            {
                context.AddError($"Project '{project}' has no tasks");
                return;
            }

            context.Parameters["project"] = tasks[0].Project ?? project;
            context.Parameters["action"] = "show_gantt";
            context.Reply = $"Gantt for **{tasks[0].Project ?? project}** · {tasks.Count} tasks";
        }
    }
}
