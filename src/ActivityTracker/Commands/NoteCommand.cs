using ActivityTracker.Database;

namespace ActivityTracker.Commands
{
    [Command("NOTE", "Add a note to a task")]
    [Parameter("shortkey", ParameterType.Required, "Task short key (e.g., TMA12)")]
    [Parameter("text", ParameterType.Required, "Note text")]
    [Example("/NOTE TMA12 Waiting on design review")]
    public class NoteCommand : CommandBase
    {
        public override void Execute(CommandContext context)
        {
            if (Database == null)
            {
                context.AddError("Database not available");
                return;
            }

            var shortKey = context.GetParameter<string>("shortkey").Trim();
            var text = context.GetParameter<string>("text").Trim();

            if (text.Length == 0)
            {
                context.AddError("NOTE requires text");
                return;
            }

            var todo = Database.GetTodoByShortKey(shortKey);
            if (todo == null)
            {
                context.AddError($"Task '{shortKey}' not found");
                return;
            }

            Database.AddTodoNote(todo.ShortKey, text);

            context.Parameters["shortkey"] = todo.ShortKey;
            context.Parameters["action"] = "note_added";
            context.Reply = $"Note added to **{todo.ShortKey}**";
        }
    }
}
