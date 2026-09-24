using System;
using System.Collections.Generic;

namespace ActivityTracker.Commands
#nullable enable
{
    public class CommandContext
    {
        public string CommandName { get; set; } = string.Empty;
        public Dictionary<string, object> Parameters { get; set; } = new Dictionary<string, object>();
        public string OriginalInput { get; set; } = string.Empty;
        public List<string> Errors { get; set; } = new List<string>();

        public T GetParameter<T>(string name)
        {
            if (Parameters.TryGetValue(name.ToLower(), out var value))
            {
                return (T)value;
            }
            return default!;
        }

        public bool HasParameter(string name)
        {
            return Parameters.ContainsKey(name.ToLower());
        }

        public void AddError(string error)
        {
            Errors.Add(error);
        }

        public bool HasErrors => Errors.Count > 0;
    }
}