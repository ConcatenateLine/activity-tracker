#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using ActivityTracker.Commands;
using ActivityTracker.Database;

namespace ActivityTracker.UI
{
    public class AutocompleteSuggestion
    {
        public string Text { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public SuggestionType Type { get; set; }
        public int RelevanceScore { get; set; }
    }

    public enum SuggestionType
    {
        Command,
        Parameter,
        Value
    }

    public static class CommandAutocomplete
    {
        private static readonly string[] Priorities = { "Critical", "High", "Medium", "Low" };
        private static readonly string[] Statuses = { "Todo", "InProgress", "Review", "Completed", "Archived" };
        private static SQLiteDatabase? _database;
        /// <summary>Call once, when the database connection is available (e.g. from TodoWindow's constructor).</summary>
        public static void SetDatabase(SQLiteDatabase database) => _database = database;


        public static List<AutocompleteSuggestion> GetSuggestions(string input, int cursorPosition)
        {
            // Initialize command registry
            CommandRegistry.Initialize();

            var context = ParseContext(input, cursorPosition);

            return context.ContextType switch
            {
                AutocompleteContextType.Command => GetCommandSuggestions(context.Partial),
                AutocompleteContextType.Parameter => GetParameterSuggestions(context.CommandName, context.Partial),
                AutocompleteContextType.Value => GetValueSuggestions(context.CommandName, context.ParameterName, context.Partial, context.PrecedingWord),
                _ => new List<AutocompleteSuggestion>()
            };
        }

        private class AutocompleteContext
        {
            public AutocompleteContextType ContextType { get; set; }
            public string Partial { get; set; } = string.Empty;
            public string CommandName { get; set; } = string.Empty;
            public string ParameterName { get; set; } = string.Empty;
            /// <summary>The literal word typed just before the current partial (used to resolve contextual values).</summary>
            public string PrecedingWord { get; set; } = string.Empty;
        }

        private enum AutocompleteContextType
        {
            None,
            Command,
            Parameter,
            Value
        }

        private static AutocompleteContext ParseContext(string input, int cursorPosition)
        {
            var result = new AutocompleteContext { ContextType = AutocompleteContextType.None };

            if (string.IsNullOrWhiteSpace(input))
                return result;

            // Decide whether the user has started a new token (trailing space) or is mid-word
            bool endsWithSpace = cursorPosition > 0 && cursorPosition <= input.Length && input[cursorPosition - 1] == ' ';

            var textBeforeCursor = input.Substring(0, cursorPosition);
            var words = textBeforeCursor.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            if (words.Length == 0)
                return result;

            // Check if we're at the command level (only one token, starts with /)
            if (words.Length == 1 && !endsWithSpace)
            {
                var firstWord = words[0];
                if (firstWord.StartsWith("/"))
                {
                    result.ContextType = AutocompleteContextType.Command;
                    result.Partial = firstWord.Substring(1); // Remove the /
                }
                return result;
            }

            // Look up the command from the first word
            var commandWord = words[0].StartsWith("/") ? words[0].Substring(1).ToUpper() : words[0].ToUpper();
            var commandMetadata = CommandRegistry.GetCommand(commandWord);

            if (commandMetadata == null)
                return result;

            result.CommandName = commandMetadata.Name;

            // How many complete args are already provided (excluding the command word itself)
            // If ends with space the user finished the last word and is starting a new token.
            int completedArgs = endsWithSpace ? words.Length - 1 : words.Length - 2;
            string partial = endsWithSpace ? string.Empty : words[^1];

            // completedArgs is the number of args already filled before the current partial
            if (completedArgs < commandMetadata.Parameters.Count)
            {
                var currentParam = commandMetadata.Parameters[completedArgs];

                // If the parameter has known enumerated/lookup values, go straight to Value mode
                if (HasKnownValues(commandMetadata.Name, currentParam.Name, completedArgs, words))
                {
                    result.ContextType = AutocompleteContextType.Value;
                    result.ParameterName = currentParam.Name;
                    // Also capture the preceding word so GetValueSuggestions can resolve context
                    result.PrecedingWord = completedArgs > 0 ? words[completedArgs] : string.Empty;
                    result.Partial = partial;
                }
                else
                {
                    result.ContextType = AutocompleteContextType.Parameter;
                    result.Partial = partial;
                }
            }
            else if (completedArgs >= commandMetadata.Parameters.Count && commandMetadata.Parameters.Count > 0)
            {
                // Past last defined param — try to give value suggestions for the last param
                var lastParam = commandMetadata.Parameters[^1];
                result.ContextType = AutocompleteContextType.Value;
                result.ParameterName = lastParam.Name;
                result.PrecedingWord = words.Length >= 2 ? words[^(endsWithSpace ? 1 : 2)] : string.Empty;
                result.Partial = partial;
            }

            return result;
        }

        /// Returns true when the parameter at the given position has a known, lookup-able value set
        /// (enumerated fields, or task keys / project names pulled from the database) so we can show
        /// value suggestions instead of name hints.
        private static bool HasKnownValues(string commandName, string paramName, int argIndex, string[] words)
        {
            // Always offer value suggestions for these well-known param names
            if (paramName == "priority" || paramName == "status" || paramName == "field" || paramName == "type")
                return true;

            // Task keys (UPDATE, REMOVE, SHOW, ARCHIVE) and project names (DETAILS, ADD's +project slot)
            if (paramName == "shortkey" || paramName == "project")
                return true;

            // /SORT's mode and /EXPORT's format are small fixed lists, same treatment as priority/status
            if (paramName == "mode" || paramName == "format")
                return true;

            // For FILTER/UPDATE: the last "value" param depends on the preceding arg
            if (paramName == "value")
            {
                // The preceding word tells us what kind of value is expected
                if (argIndex > 0 && words.Length > argIndex)
                {
                    var preceding = words[argIndex].ToLower();
                    if (preceding == "status" || preceding == "priority" || preceding == "field")
                        return true;
                }
            }

            return false;
        }

        private static List<AutocompleteSuggestion> GetCommandSuggestions(string partial)
        {
            var suggestions = new List<AutocompleteSuggestion>();
            var commands = CommandRegistry.GetAllCommands();

            foreach (var cmd in commands)
            {
                if (string.IsNullOrEmpty(partial) || cmd.Name.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                {
                    var score = CalculateRelevanceScore(cmd.Name, partial, SuggestionType.Command);
                    suggestions.Add(new AutocompleteSuggestion
                    {
                        Text = $"/{cmd.Name}",
                        Description = cmd.Description,
                        Type = SuggestionType.Command,
                        RelevanceScore = score
                    });
                }

                // Also check aliases
                foreach (var alias in cmd.Aliases)
                {
                    if (string.IsNullOrEmpty(partial) || alias.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                    {
                        var score = CalculateRelevanceScore(alias, partial, SuggestionType.Command);
                        suggestions.Add(new AutocompleteSuggestion
                        {
                            Text = $"/{alias}",
                            Description = $"Alias for /{cmd.Name}",
                            Type = SuggestionType.Command,
                            RelevanceScore = score - 1 // Slightly lower score for aliases
                        });
                    }
                }
            }

            return suggestions.OrderByDescending(s => s.RelevanceScore).ToList();
        }

        private static List<AutocompleteSuggestion> GetParameterSuggestions(string commandName, string partial)
        {
            var suggestions = new List<AutocompleteSuggestion>();
            var commandMetadata = CommandRegistry.GetCommand(commandName);

            if (commandMetadata == null)
                return suggestions;

            foreach (var param in commandMetadata.Parameters)
            {
                if (string.IsNullOrEmpty(partial) || param.Name.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                {
                    var score = CalculateRelevanceScore(param.Name, partial, SuggestionType.Parameter);
                    suggestions.Add(new AutocompleteSuggestion
                    {
                        Text = param.Name,
                        Description = $"{param.Description} ({param.Type})",
                        Type = SuggestionType.Parameter,
                        RelevanceScore = score
                    });
                }
            }

            return suggestions.OrderByDescending(s => s.RelevanceScore).ToList();
        }

        private static List<AutocompleteSuggestion> GetValueSuggestions(string commandName, string parameterName, string partial, string precedingWord = "")
        {
            var suggestions = new List<AutocompleteSuggestion>();

            // Resolve generic "value" parameter by examining the preceding word
            // e.g. /FILTER status <value>  →  preceding = "status"  →  show Statuses
            var resolvedParam = parameterName;
            if (parameterName == "value" && !string.IsNullOrEmpty(precedingWord))
            {
                resolvedParam = precedingWord.ToLower();
            }

            if (resolvedParam == "priority")
            {
                foreach (var priority in Priorities)
                {
                    if (string.IsNullOrEmpty(partial) || priority.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                    {
                        suggestions.Add(new AutocompleteSuggestion
                        {
                            Text = priority,
                            Description = "Priority level",
                            Type = SuggestionType.Value,
                            RelevanceScore = CalculateRelevanceScore(priority, partial, SuggestionType.Value)
                        });
                    }
                }
            }
            else if (resolvedParam == "status")
            {
                foreach (var status in Statuses)
                {
                    if (string.IsNullOrEmpty(partial) || status.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                    {
                        suggestions.Add(new AutocompleteSuggestion
                        {
                            Text = status,
                            Description = "Task status",
                            Type = SuggestionType.Value,
                            RelevanceScore = CalculateRelevanceScore(status, partial, SuggestionType.Value)
                        });
                    }
                }
            }
            else if (resolvedParam == "field")
            {
                var fields = new[] { "status", "priority", "title", "project", "context", "due", "description" };

                foreach (var field in fields)
                {
                    if (string.IsNullOrEmpty(partial) || field.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                    {
                        suggestions.Add(new AutocompleteSuggestion
                        {
                            Text = field,
                            Description = "Update field",
                            Type = SuggestionType.Value,
                            RelevanceScore = CalculateRelevanceScore(field, partial, SuggestionType.Value)
                        });
                    }
                }
            }
            else if (resolvedParam == "type")
            {
                var filterTypes = new[] { "status", "priority", "project", "context" };
                foreach (var filterType in filterTypes)
                {
                    if (string.IsNullOrEmpty(partial) || filterType.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                    {
                        suggestions.Add(new AutocompleteSuggestion
                        {
                            Text = filterType,
                            Description = "Filter type",
                            Type = SuggestionType.Value,
                            RelevanceScore = CalculateRelevanceScore(filterType, partial, SuggestionType.Value)
                        });
                    }
                }
            } 
            else if (resolvedParam == "mode")
            {
                var modes = new[] { "smart", "due", "priority", "created", "key" };
                foreach (var m in modes)
                {
                    if (string.IsNullOrEmpty(partial) || m.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                    {
                        suggestions.Add(new AutocompleteSuggestion
                        {
                            Text = m,
                            Description = "Sort order",
                            Type = SuggestionType.Value,
                            RelevanceScore = CalculateRelevanceScore(m, partial, SuggestionType.Value)
                        });
                    }
                }
            }
            else if (resolvedParam == "format")
            {
                foreach (var f in new[] { "md", "csv" })
                {
                    if (string.IsNullOrEmpty(partial) || f.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                    {
                        suggestions.Add(new AutocompleteSuggestion
                        {
                            Text = f,
                            Description = "Export format",
                            Type = SuggestionType.Value,
                            RelevanceScore = CalculateRelevanceScore(f, partial, SuggestionType.Value)
                        });
                    }
                }
            }
            else if (resolvedParam == "shortkey")
            {
                suggestions.AddRange(GetShortKeySuggestions(partial));
            }
            else if (resolvedParam == "project")
            {
                suggestions.AddRange(GetProjectSuggestions(partial));
            }


            return suggestions.OrderByDescending(s => s.RelevanceScore).ToList();
        }

         // ── Database-backed suggestions ──────────────────────────────────────────
 
        private static List<AutocompleteSuggestion> GetShortKeySuggestions(string partial)
        {
            var suggestions = new List<AutocompleteSuggestion>();
            if (_database == null) return suggestions;
 
            List<TodoEntry> tasks;
            try
            {
                tasks = _database.GetTodos(null, null, null, null);
            }
            catch
            {
                return suggestions; // never let a lookup failure break typing
            }
 
            var matches = tasks
                .Where(t => string.IsNullOrEmpty(partial) || t.ShortKey.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                .OrderBy(StatusRank)
                .ThenByDescending(t => CalculateRelevanceScore(t.ShortKey, partial, SuggestionType.Value))
                .Take(8);
 
            foreach (var t in matches)
            {
                // Open tasks rank above completed, which rank above archived
                var penalty = StatusRank(t) switch { 1 => 2, 2 => 5, _ => 0 };
 
                suggestions.Add(new AutocompleteSuggestion
                {
                    Text = t.ShortKey,
                    Description = $"{Truncate(t.Title, 28)} · {t.Status}",
                    Type = SuggestionType.Value,
                    RelevanceScore = CalculateRelevanceScore(t.ShortKey, partial, SuggestionType.Value) - penalty
                });
            }
 
            return suggestions;
 
            static int StatusRank(TodoEntry t) =>
                t.Status.Equals("Archived", StringComparison.OrdinalIgnoreCase) ? 2 :
                t.Status.Equals("Completed", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }
 
        private static List<AutocompleteSuggestion> GetProjectSuggestions(string partial)
        {
            var suggestions = new List<AutocompleteSuggestion>();
            if (_database == null) return suggestions;
 
            List<TodoEntry> tasks;
            try
            {
                tasks = _database.GetTodos(null, null, null, null);
            }
            catch
            {
                return suggestions;
            }
 
            var groups = tasks
                .Where(t => !string.IsNullOrWhiteSpace(t.Project))
                .GroupBy(t => t.Project!, StringComparer.OrdinalIgnoreCase)
                .Where(g => string.IsNullOrEmpty(partial) || g.Key.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(g => CalculateRelevanceScore(g.Key, partial, SuggestionType.Value))
                .Take(8);
 
            foreach (var g in groups)
            {
                int open = g.Count(t => !t.Status.Equals("Completed", StringComparison.OrdinalIgnoreCase)
                                      && !t.Status.Equals("Archived", StringComparison.OrdinalIgnoreCase));
 
                suggestions.Add(new AutocompleteSuggestion
                {
                    Text = g.Key,
                    Description = $"{g.Count()} tasks · {open} open",
                    Type = SuggestionType.Value,
                    RelevanceScore = CalculateRelevanceScore(g.Key, partial, SuggestionType.Value)
                });
            }
 
            return suggestions;
        }
 
        private static string Truncate(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLength) return text;
            return text.Substring(0, Math.Max(0, maxLength - 1)) + "…";
        }


        private static int CalculateRelevanceScore(string text, string partial, SuggestionType type)
        {
            var score = 0;

            // Exact match gets highest score
            if (text.Equals(partial, StringComparison.OrdinalIgnoreCase))
                score += 100;
            // Starts with partial gets high score
            else if (text.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                score += 50;
            // Contains partial gets medium score
            else if (text.Contains(partial, StringComparison.OrdinalIgnoreCase))
                score += 25;

            // Boost score for certain types
            if (type == SuggestionType.Command)
                score += 10;

            // Shorter strings get slight boost (easier to type)
            score += Math.Max(0, 10 - text.Length);

            return score;
        }
    }
}