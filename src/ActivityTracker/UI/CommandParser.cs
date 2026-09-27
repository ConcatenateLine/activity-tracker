using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ActivityTracker.UI
{
#nullable enable
    public enum CommandType
    {
        Add,
        Remove,
        Update,
        Filter,
        Clear,
        Help,
        Unknown
    }

    public class ParsedCommand
    {
        public CommandType Type { get; set; }
        public Dictionary<string, string> Parameters { get; set; } = new Dictionary<string, string>();
        public string? Error { get; set; }
        public string? OriginalInput { get; set; }
    }

    public static class CommandParser
    {
        public static ParsedCommand Parse(string input)
        {
            var result = new ParsedCommand { OriginalInput = input };

            if (string.IsNullOrWhiteSpace(input))
            {
                result.Error = "Empty command";
                return result;
            }

            // Trim and normalize
            input = input.Trim();

            // Check if it starts with /
            if (!input.StartsWith("/"))
            {
                result.Error = "Commands must start with /";
                return result;
            }

            // Extract command part
            var spaceIndex = input.IndexOf(' ');
            var commandPart = spaceIndex > 0 ? input.Substring(1, spaceIndex - 1).ToUpper() : input.Substring(1).ToUpper();
            var argsPart = spaceIndex > 0 ? input.Substring(spaceIndex + 1).Trim() : "";

            // Parse command type
            result.Type = commandPart switch
            {
                "ADD" => CommandType.Add,
                "REMOVE" or "DELETE" or "DEL" => CommandType.Remove,
                "UPDATE" or "EDIT" => CommandType.Update,
                "FILTER" => CommandType.Filter,
                "CLEAR" => CommandType.Clear,
                "HELP" or "?" => CommandType.Help,
                _ => CommandType.Unknown
            };

            if (result.Type == CommandType.Unknown)
            {
                result.Error = $"Unknown command: {commandPart}";
                return result;
            }

            // Parse arguments based on command type
            switch (result.Type)
            {
                case CommandType.Add:
                    ParseAddCommand(argsPart, result);
                    break;
                case CommandType.Remove:
                    ParseRemoveCommand(argsPart, result);
                    break;
                case CommandType.Update:
                    ParseUpdateCommand(argsPart, result);
                    break;
                case CommandType.Filter:
                    ParseFilterCommand(argsPart, result);
                    break;
                case CommandType.Clear:
                    // No arguments needed
                    break;
                case CommandType.Help:
                    // No arguments needed
                    break;
            }

            return result;
        }

        private static void ParseAddCommand(string args, ParsedCommand result)
        {
            if (string.IsNullOrWhiteSpace(args))
            {
                result.Error = "ADD command requires a title";
                return;
            }

            // Parse natural language format
            // Expected: title [priority] [project] [context] [due]
            // Example: "Fix bug in auth module Critical +auth @laptop due:2024-12-31"

            var parts = args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                result.Error = "ADD command requires a title";
                return;
            }

            // Extract title (everything before the first special marker)
            var titleParts = new List<string>();
            var i = 0;
            while (i < parts.Length && !parts[i].StartsWith("+") && !parts[i].StartsWith("@") && 
                   !parts[i].StartsWith("priority:", StringComparison.OrdinalIgnoreCase) &&
                   !parts[i].StartsWith("due:", StringComparison.OrdinalIgnoreCase))
            {
                titleParts.Add(parts[i]);
                i++;
            }

            if (titleParts.Count == 0)
            {
                result.Error = "ADD command requires a title";
                return;
            }

            result.Parameters["title"] = string.Join(" ", titleParts);

            // Parse remaining parts for priority, project, context, due date
            while (i < parts.Length)
            {
                var part = parts[i];

                if (part.StartsWith("+"))
                {
                    result.Parameters["project"] = part.Substring(1);
                }
                else if (part.StartsWith("@"))
                {
                    result.Parameters["context"] = part.Substring(1);
                }
                else if (part.StartsWith("priority:", StringComparison.OrdinalIgnoreCase))
                {
                    result.Parameters["priority"] = part.Substring(part.IndexOf(':') + 1);
                }
                else if (part.StartsWith("due:", StringComparison.OrdinalIgnoreCase))
                {
                    result.Parameters["due"] = part.Substring(part.IndexOf(':') + 1);
                }
                else if (part.Equals("Critical", StringComparison.OrdinalIgnoreCase) ||
                         part.Equals("High", StringComparison.OrdinalIgnoreCase) ||
                         part.Equals("Medium", StringComparison.OrdinalIgnoreCase) ||
                         part.Equals("Low", StringComparison.OrdinalIgnoreCase))
                {
                    result.Parameters["priority"] = part;
                }

                i++;
            }

            // Set default priority if not specified
            if (!result.Parameters.ContainsKey("priority"))
            {
                result.Parameters["priority"] = "Medium";
            }
        }

        private static void ParseRemoveCommand(string args, ParsedCommand result)
        {
            if (string.IsNullOrWhiteSpace(args))
            {
                result.Error = "REMOVE command requires a short key";
                return;
            }

            var parts = args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                result.Error = "REMOVE command requires a short key";
                return;
            }

            result.Parameters["shortkey"] = parts[0];
        }

        private static void ParseUpdateCommand(string args, ParsedCommand result)
        {
            if (string.IsNullOrWhiteSpace(args))
            {
                result.Error = "UPDATE command requires a short key and field";
                return;
            }

            var parts = args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                result.Error = "UPDATE command requires a short key and field";
                return;
            }

            result.Parameters["shortkey"] = parts[0];
            var field = parts[1].ToLower();

            // Parse field and value
            switch (field)
            {
                case "status":
                    if (parts.Length < 3)
                    {
                        result.Error = "STATUS requires a value (Todo, InProgress, Review, Completed, Archived)";
                        return;
                    }
                    result.Parameters["field"] = "status";
                    result.Parameters["value"] = parts[2];
                    break;
                case "priority":
                    if (parts.Length < 3)
                    {
                        result.Error = "PRIORITY requires a value (Critical, High, Medium, Low)";
                        return;
                    }
                    result.Parameters["field"] = "priority";
                    result.Parameters["value"] = parts[2];
                    break;
                case "title":
                    if (parts.Length < 3)
                    {
                        result.Error = "TITLE requires a value";
                        return;
                    }
                    result.Parameters["field"] = "title";
                    result.Parameters["value"] = string.Join(" ", parts[2..]);
                    break;
                case "project":
                    if (parts.Length < 3)
                    {
                        result.Error = "PROJECT requires a value";
                        return;
                    }
                    result.Parameters["field"] = "project";
                    result.Parameters["value"] = parts[2];
                    break;
                case "context":
                    if (parts.Length < 3)
                    {
                        result.Error = "CONTEXT requires a value";
                        return;
                    }
                    result.Parameters["field"] = "context";
                    result.Parameters["value"] = parts[2];
                    break;
                case "due":
                    if (parts.Length < 3)
                    {
                        result.Error = "DUE requires a date value";
                        return;
                    }
                    result.Parameters["field"] = "due";
                    result.Parameters["value"] = parts[2];
                    break;
                default:
                    result.Error = $"Unknown field: {field}. Valid fields: status, priority, title, project, context, due";
                    break;
            }
        }

        private static void ParseFilterCommand(string args, ParsedCommand result)
        {
            if (string.IsNullOrWhiteSpace(args))
            {
                result.Error = "FILTER command requires a filter type and value";
                return;
            }

            var parts = args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                result.Error = "FILTER command requires a filter type and value";
                return;
            }

            var filterType = parts[0].ToLower();
            var filterValue = parts[1];

            switch (filterType)
            {
                case "status":
                    result.Parameters["status"] = filterValue;
                    break;
                case "priority":
                    result.Parameters["priority"] = filterValue;
                    break;
                case "project":
                    result.Parameters["project"] = filterValue;
                    break;
                case "context":
                    result.Parameters["context"] = filterValue;
                    break;
                default:
                    result.Error = $"Unknown filter type: {filterType}. Valid types: status, priority, project, context";
                    break;
            }
        }

        public static string GetHelpText()
        {
            return @"
TODO Commands:
  /ADD <title> [priority] [project] [context] [due] [description]
    Add a new task
    Example: /ADD Fix bug Critical +auth @laptop due:2024-12-31 desc:Fix the authentication bug

  /REMOVE <shortkey>
    Delete a task
    Example: /REMOVE TMA12

  /UPDATE <shortkey> <field> <value>
    Update a task field
    Fields: status, priority, title, project, context, due, description
    Example: /UPDATE TMA12 status Completed
    Example: /UPDATE TMA12 priority High

  /FILTER <type> <value>
    Filter tasks by type
    Types: status, priority, project, context
    Example: /FILTER status Todo
    Example: /FILTER project +work
  
  /FIND <query>
    Find tasks by title or description
    Example: /FIND bug

  /CLEAR
    Clear all filters

  /HELP
    Show this help text

Priority levels: Critical, High, Medium, Low
Status values: Todo, InProgress, Review, Completed, Archived
";
        }
    }
}