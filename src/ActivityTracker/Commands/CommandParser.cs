using System;
using System.Collections.Generic;
using System.Linq;

namespace ActivityTracker.Commands
{
    public class EnhancedCommandParser
    {
        private static readonly string[] Priorities   = { "Critical", "High", "Medium", "Low" };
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
                if (p.StartsWith("+") && p.Length > 1)                    context.Parameters["project"] = p.Substring(1);
                else if (p.StartsWith("@") && p.Length > 1)               context.Parameters["context"] = p.Substring(1);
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
            p.StartsWith("due:", StringComparison.OrdinalIgnoreCase);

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

        public static string GetHelpText()
        {
            var commands = CommandRegistry.GetAllCommands();
            var helpText = "TODO Commands:\n\n";

            foreach (var cmd in commands)
            {
                helpText += $"/{cmd.Name} - {cmd.Description}\n";
                foreach (var example in cmd.Examples)
                {
                    helpText += $"  Example: {example}\n";
                }

                if (cmd.Parameters.Count > 0)
                {
                    helpText += "  Parameters:\n";
                    foreach (var param in cmd.Parameters)
                    {
                        var typeStr = param.Type switch
                        {
                            ParameterType.Required => "Required",
                            ParameterType.Optional => "Optional",
                            ParameterType.Flag => "Flag",
                            _ => ""
                        };
                        helpText += $"    {param.Name} ({typeStr}): {param.Description}\n";
                    }
                }
                helpText += "\n";
            }

            return helpText;
        }
    }
}