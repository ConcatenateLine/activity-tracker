using System;

namespace ActivityTracker.Commands
#nullable enable
{
    [AttributeUsage(AttributeTargets.Class)]
    public class CommandAttribute : Attribute
    {
        public string Name { get; }
        public string Description { get; }

        public CommandAttribute(string name, string description)
        {
            Name = name.ToUpper();
            Description = description;
        }
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class CommandAliasAttribute : Attribute
    {
        public string Alias { get; }

        public CommandAliasAttribute(string alias)
        {
            Alias = alias.ToUpper();
        }
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class ParameterAttribute : Attribute
    {
        public string Name { get; }
        public ParameterType Type { get; }
        public string Description { get; }
        public object? DefaultValue { get; }

        public ParameterAttribute(string name, ParameterType type, string description, object? defaultValue = null)
        {
            Name = name.ToLower();
            Type = type;
            Description = description;
            DefaultValue = defaultValue;
        }
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class ExampleAttribute : Attribute
    {
        public string Example { get; }

        public ExampleAttribute(string example)
        {
            Example = example;
        }
    }

    public enum ParameterType
    {
        Required,
        Optional,
        Flag
    }
}