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

        /// <summary>
        /// Optional one-line reply shown in the Log tab transcript
        /// ("Added **B9F** · due Dec 28 · list updated"). **bold** markers
        /// are rendered bold by the transcript view.
        /// </summary>
        public string? Reply { get; set; }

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