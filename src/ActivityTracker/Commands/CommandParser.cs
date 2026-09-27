using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ActivityTracker.Commands
{
    public class EnhancedCommandParser
    {
        private static readonly string[] Priorities = { "Critical", "High", "Medium", "Low" };
        private static readonly string[] GreedyParams = { "value", "title", "text", "description" };

        public static CommandContext Parse(string input)
        {
            var context = new CommandContext { OriginalInput = input };

            if (string.IsNullOrWhiteSpace(input))
            {
                context.AddError("Empty command");
                return context;
            }

            input = input.Trim();

            // Check if it starts with /
            if (!input.StartsWith("/"))
            {
                context.AddError("Commands must start with /");
                return context;
            }

            // Extract command part
            var spaceIndex = input.IndexOf(' ');
            var commandPart = spaceIndex > 0 ? input.Substring(1, spaceIndex - 1).ToUpper() : input.Substring(1).ToUpper();
            var argsPart = spaceIndex > 0 ? input.Substring(spaceIndex + 1).Trim() : "";

            // Get command metadata
            var commandMetadata = CommandRegistry.GetCommand(commandPart);
            if (commandMetadata == null)
            {
                context.AddError($"Unknown command: {commandPart}");
                return context;
            }

            context.CommandName = commandMetadata.Name;

            // Parse arguments based on command structure
            ParseArguments(argsPart, commandMetadata, context);

            return context;
        }

        // ── Argument parsing ──────────────────────────────────────────────────────

        private static void ParseArguments(string args, CommandMetadata metadata, CommandContext context)
        {
            var parts = args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var parameters = metadata.Parameters;

            if (parts.Length > 0)
            {
                // /ADD-style: free-text title followed by +project @context priority:x due:x
                if (parameters.Count > 1 && parameters[0].Name == "title")
                    ParseTitleWithMarkers(parts, context);
                else
                    ParsePositional(parts, parameters, context);
            }

            // Always check required params, even when no arguments were typed
            foreach (var param in parameters)
            {
                if (param.Type == ParameterType.Required && !context.HasParameter(param.Name))
                    context.AddError($"Missing required parameter: {param.Name}");
            }
        }

        private static void ParsePositional(string[] parts, IList<ParameterMetadata> parameters, CommandContext context)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                if (i >= parameters.Count)
                {
                    context.Parameters[$"extra_{i}"] = parts[i];
                    continue;
                }

                var param = parameters[i];
                bool greedy = i == parameters.Count - 1 &&
                            GreedyParams.Contains(param.Name, StringComparer.OrdinalIgnoreCase);

                // The last free-text parameter takes the rest of the line ("New title")
                string raw = greedy ? string.Join(" ", parts.Skip(i)) : parts[i];
                context.Parameters[param.Name] = NormalizeValue(raw, param.Name, context);

                if (greedy) break;
            }
        }
        private static void ParseTitleWithMarkers(string[] parts, CommandContext context)
        {
            var title = new List<string>();
            int i = 0;
            while (i < parts.Length && !IsMarker(parts[i]))
                title.Add(parts[i++]);

            string priority = "";
            // "Fix bug Critical" -> trailing priority word is the priority, not the title
            if (title.Count > 1 && IsPriorityWord(title[title.Count - 1]))
            {
                priority = title[title.Count - 1];
                title.RemoveAt(title.Count - 1);
            }

            if (title.Count > 0)
                context.Parameters["title"] = string.Join(" ", title);

            for (; i < parts.Length; i++)
            {
                var p = parts[i];

                if (p.StartsWith("desc:", StringComparison.OrdinalIgnoreCase))
                {
                    // Free text: everything from here to the end of the line is the description.
                    // Because of that, desc: must be the last marker on the line.
                    var rest = string.Join(" ", parts.Skip(i));
                    context.Parameters["description"] = rest.Substring(5);
                    break;
                }
                else if (p.StartsWith("+") && p.Length > 1)                    context.Parameters["project"] = p.Substring(1);
                else if (p.StartsWith("@") && p.Length > 1)                    context.Parameters["context"] = p.Substring(1);
                else if (p.StartsWith("priority:", StringComparison.OrdinalIgnoreCase)) priority = p.Substring(9);
                else if (p.StartsWith("due:", StringComparison.OrdinalIgnoreCase))      context.Parameters["due"] = p.Substring(4);
                else if (IsPriorityWord(p))                               priority = p;
            }

            if (title.Count == 0) return; // required-param check reports the missing title

            priority = string.IsNullOrEmpty(priority) ? "Medium" : priority;
            context.Parameters["priority"] =
                Priorities.FirstOrDefault(x => x.Equals(priority, StringComparison.OrdinalIgnoreCase)) ?? priority;
        }

        private static bool IsMarker(string p) =>
            p.StartsWith("+") || p.StartsWith("@") ||
            p.StartsWith("priority:", StringComparison.OrdinalIgnoreCase) ||
            p.StartsWith("due:", StringComparison.OrdinalIgnoreCase) ||
            p.StartsWith("desc:", StringComparison.OrdinalIgnoreCase);

        private static bool IsPriorityWord(string p) =>
            Priorities.Any(x => x.Equals(p, StringComparison.OrdinalIgnoreCase));

        /// Only strips prefixes where they mean something, never from titles or keys.
        private static string NormalizeValue(string raw, string paramName, CommandContext context)
        {
            var target = paramName.ToLowerInvariant();

            // Generic "value": the meaning comes from the field/type typed just before it
            if (target == "value")
            {
                foreach (var key in new[] { "field", "type" })
                {
                    if (context.HasParameter(key))
                    {
                        target = context.GetParameter<string>(key).ToLowerInvariant();
                        break;
                    }
                }
            }

            if (target == "project" || target == "context")
                return raw.TrimStart('+', '@');

            if (target == "priority" || target == "status" || target == "due")
            {
                var idx = raw.IndexOf(':');
                if (idx > 0 && raw.Substring(0, idx).Equals(target, StringComparison.OrdinalIgnoreCase))
                    return raw.Substring(idx + 1);   // "priority:High" -> "High"
            }

            return raw;
        }

        // ── Help text ─────────────────────────────────────────────────────────────

        // Grouping is cosmetic only: any command not listed here still shows up,
        // under "Other", so a forgotten command is never silently missing from /HELP.
        private static readonly (string Category, string[] Commands)[] Categories =
        {
            ("Manage tasks",  new[] { "ADD", "UPDATE", "ARCHIVE", "REMOVE" }),
            ("Notes",         new[] { "NOTE" }),
            ("Find & filter", new[] { "FILTER", "FIND", "SORT", "CLEAR" }),
            ("View details",  new[] { "SHOW", "DETAILS", "EXPORT" }),
        };

         public static string GetHelpText()
        {
            var all = CommandRegistry.GetAllCommands();
            var byName = all.ToDictionary(c => c.Name.ToUpperInvariant());
            var shown = new HashSet<string>();
            var sb = new StringBuilder();

            sb.AppendLine("TODO Commands");
            sb.AppendLine();

            foreach (var (category, names) in Categories)
            {
                var inCategory = names.Where(n => byName.ContainsKey(n)).Select(n => byName[n]).ToList();
                if (inCategory.Count == 0) continue;

                sb.AppendLine(category.ToUpperInvariant());
                foreach (var cmd in inCategory)
                {
                    shown.Add(cmd.Name.ToUpperInvariant());
                    AppendCommand(sb, cmd);
                }
                sb.AppendLine();
            }

            var uncategorized = all.Where(c => !shown.Contains(c.Name.ToUpperInvariant())).ToList();
            if (uncategorized.Count > 0)
            {
                sb.AppendLine("OTHER");
                foreach (var cmd in uncategorized)
                    AppendCommand(sb, cmd);
                sb.AppendLine();
            }

            sb.AppendLine("SYNTAX");
            sb.AppendLine("  +project           assign a project        @context   assign a context");
            sb.AppendLine("  priority:X         set priority inline     due:YYYY-MM-DD   set a due date");
            sb.AppendLine("  description:Text   add description");
            sb.AppendLine();
            sb.AppendLine("Priority levels: Critical, High, Medium, Low");
            sb.AppendLine("Status values:   Todo, InProgress, Review, Completed, Archived");

            return sb.ToString();
        }

        private static void AppendCommand(StringBuilder sb, CommandMetadata cmd)
        {
            sb.Append("  /").Append(cmd.Name);
            if (cmd.Aliases.Any())
                sb.Append("  (or /").Append(string.Join(", /", cmd.Aliases)).Append(')');
            sb.AppendLine(" - " + cmd.Description);

            foreach (var example in cmd.Examples)
                sb.AppendLine("      " + example);
        }
    }
}