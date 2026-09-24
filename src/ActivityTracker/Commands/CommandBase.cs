using System;
using System.Collections.Generic;
using ActivityTracker.Database;

namespace ActivityTracker.Commands
#nullable enable
{
    public abstract class CommandBase
    {
        protected SQLiteDatabase? Database { get; set; }

        public void SetDatabase(SQLiteDatabase database)
        {
            Database = database;
        }

        public abstract void Execute(CommandContext context);

        public virtual IEnumerable<string> GetExamples()
        {
            var examples = new List<string>();
            var commandAttr = GetType().GetCustomAttributes(typeof(ExampleAttribute), true);
            foreach (ExampleAttribute exampleAttr in commandAttr)
            {
                examples.Add(exampleAttr.Example);
            }
            return examples;
        }

        public virtual bool Validate(CommandContext context)
        {
            // Default validation - can be overridden
            return !context.HasErrors;
        }
    }
}