using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ActivityTracker.Commands
{
    public class CommandMetadata
    {
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string[] Aliases { get; set; } = Array.Empty<string>();
        public List<ParameterMetadata> Parameters { get; set; } = new List<ParameterMetadata>();
        public List<string> Examples { get; set; } = new List<string>();
        public Type CommandType { get; set; } = null!;
    }

    public class ParameterMetadata
    {
        #nullable enable
        public string Name { get; set; } = string.Empty;
        public ParameterType Type { get; set; }
        public string Description { get; set; } = string.Empty;
        public object? DefaultValue { get; set; } = null;
    }

    public static class CommandRegistry
    {
        private static readonly Dictionary<string, CommandMetadata> _commands = new Dictionary<string, CommandMetadata>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _aliasToCommand = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static bool _initialized = false;

        public static void Initialize()
        {
            if (_initialized) return;

            var assembly = Assembly.GetExecutingAssembly();
            var commandTypes = assembly.GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && t.IsSubclassOf(typeof(CommandBase)));

            foreach (var commandType in commandTypes)
            {
                var commandAttr = commandType.GetCustomAttribute<CommandAttribute>();
                if (commandAttr == null) continue;

                var metadata = new CommandMetadata
                {
                    Name = commandAttr.Name,
                    Description = commandAttr.Description,
                    CommandType = commandType
                };

                // Extract aliases
                var aliasAttrs = commandType.GetCustomAttributes<CommandAliasAttribute>();
                foreach (var aliasAttr in aliasAttrs)
                {
                    metadata.Aliases = metadata.Aliases.Append(aliasAttr.Alias).ToArray();
                }

                // Extract parameters
                var paramAttrs = commandType.GetCustomAttributes<ParameterAttribute>();
                foreach (var paramAttr in paramAttrs)
                {
                    metadata.Parameters.Add(new ParameterMetadata
                    {
                        Name = paramAttr.Name,
                        Type = paramAttr.Type,
                        Description = paramAttr.Description,
                        DefaultValue = paramAttr.DefaultValue
                    });
                }

                // Extract examples
                var exampleAttrs = commandType.GetCustomAttributes<ExampleAttribute>();
                foreach (var exampleAttr in exampleAttrs)
                {
                    metadata.Examples.Add(exampleAttr.Example);
                }

                _commands[metadata.Name] = metadata;

                // Register aliases
                foreach (var alias in metadata.Aliases)
                {
                    _aliasToCommand[alias] = metadata.Name;
                }
            }

            _initialized = true;
        }

        public static CommandMetadata? GetCommand(string name)
        {
            Initialize();

            // Check if it's an alias
            if (_aliasToCommand.TryGetValue(name, out var commandName))
            {
                name = commandName;
            }

            return _commands.TryGetValue(name, out var metadata) ? metadata : null;
        }

        public static IEnumerable<CommandMetadata> GetAllCommands()
        {
            Initialize();
            return _commands.Values;
        }

        public static CommandBase? CreateCommand(string name)
        {
            var metadata = GetCommand(name);
            if (metadata == null) return null;

            var command = (CommandBase)Activator.CreateInstance(metadata.CommandType)!;
            return command;
        }

        public static bool CommandExists(string name)
        {
            return GetCommand(name) != null;
        }

        public static List<string> GetCommandNames()
        {
            Initialize();
            return _commands.Keys.ToList();
        }

        public static List<string> GetParameterNames(string commandName)
        {
            var metadata = GetCommand(commandName);
            return metadata?.Parameters.Select(p => p.Name).ToList() ?? new List<string>();
        }
    }
}