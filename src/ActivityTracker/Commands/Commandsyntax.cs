#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using ActivityTracker.Commands;


namespace ActivityTracker.UI
{
    public enum SyntaxKind
    {
        Default,   // plain text (task titles, free text)
        Command,   // /ADD, /UPDATE ...
        Key,       // task short key (TMA12)
        Status,    // status field / value
        Priority,  // Critical, High, priority:High
        Project,   // +project
        Context,   // @context
        Due,       // due:2026-12-31
        
        Description, // desc:... (ADD) / description value (UPDATE) — spans multiple words

        Error      // unknown command / invalid value
    }

    public sealed class SyntaxToken
    {
        public int Start { get; }
        public int Length { get; }
        public SyntaxKind Kind { get; }

        public SyntaxToken(int start, int length, SyntaxKind kind)
        {
            Start = start;
            Length = length;
            Kind = kind;
        }
    }

    /// <summary>
    /// Splits the text typed in the command box into colored sections.
    /// Mirrors the rules of EnhancedCommandParser so the colors match how the
    /// command will actually be understood.
    /// </summary>
    public static class CommandSyntax
    {
        private static readonly string[] Priorities   = { "Critical", "High", "Medium", "Low" };
        private static readonly string[] Statuses     = { "Todo", "InProgress", "Review", "Completed", "Archived" };        
        private static readonly string[] UpdateFields = { "status", "priority", "title", "project", "context", "due", "description" };
        private static readonly string[] FilterTypes  = { "status", "priority", "project", "context" };

        private sealed class Word
        {
            public int Start;
            public string Text = string.Empty;
            /// <summary>True when the word is still being typed (nothing after it yet).</summary>
            public bool IsOpen;
            public int Length => Text.Length;
        }

        public static List<SyntaxToken> Tokenize(string text)
        {
            var tokens = new List<SyntaxToken>();
            var words = Split(text);
            if (words.Count == 0) return tokens;

            var first = words[0];
            if (first.Text[0] != '/')
            {
                Add(tokens, first, SyntaxKind.Error);   // commands must start with /
                return tokens;
            }

            CommandRegistry.Initialize();
            var name = first.Text.Substring(1).ToUpperInvariant();
            var meta = name.Length > 0 ? CommandRegistry.GetCommand(name) : null;

            if (meta == null)
            {
                // "/AD" while typing is fine, "/XYZ" is not
                bool plausible = name.Length == 0 || (first.IsOpen && IsCommandPrefix(name));
                Add(tokens, first, plausible ? SyntaxKind.Command : SyntaxKind.Error);
                return tokens;
            }

            Add(tokens, first, SyntaxKind.Command);

            switch (meta.Name.ToUpperInvariant())
            {
                case "ADD":
                    TokenizeAdd(words, tokens);
                    break;
                case "UPDATE":
                    if (words.Count > 1) Add(tokens, words[1], SyntaxKind.Key);
                    if (words.Count > 2) TokenizeFieldAndValue(words, 2, UpdateFields, tokens);
                    break;
                case "FILTER":
                    if (words.Count > 1) TokenizeFieldAndValue(words, 1, FilterTypes, tokens);
                    break;
                case "REMOVE":
                    // if (words.Count > 1) Add(tokens, words[1], SyntaxKind.Key);
                    break;
                case "SHOW":
                    if (words.Count > 1) Add(tokens, words[1], SyntaxKind.Key);
                    break;
                case "ARCHIVE":
                case "NOTE":
                    // Task key colored; free-text after it (e.g. the note itself) stays default
                    if (words.Count > 1) Add(tokens, words[1], SyntaxKind.Project);
                    break;
                case "DETAILS":
                case "EXPORT":
                    if (words.Count > 1) Add(tokens, words[1], SyntaxKind.Project);
                    break;


                // Any other command keeps the default color after the command word
            }

            return tokens;
        }

        // ── ADD <title> [priority] [+project] [@context] [priority:x] [due:x] ──────

        private static void TokenizeAdd(List<Word> words, List<SyntaxToken> tokens)
        {
            // Title = everything before the first marker (same as the parser)
            int markerIndex = words.Count;
            for (int k = 1; k < words.Count; k++)
            {
                if (IsMarker(words[k].Text)) { markerIndex = k; break; }
            }

            // A priority word ending the title is the priority, not part of the title
            int titleCount = markerIndex - 1;
            if (titleCount > 1 && IsPriorityWord(words[markerIndex - 1].Text))
                Add(tokens, words[markerIndex - 1], SyntaxKind.Priority);

            for (int k = markerIndex; k < words.Count; k++)
            {
                var w = words[k];
                var t = w.Text;

                if (t.StartsWith("desc:", StringComparison.OrdinalIgnoreCase))
                {
                    // Free text: color the marker and every word after it, then stop —
                    // matches the parser, which treats desc: as swallowing the rest of the line
                    Add(tokens, w, SyntaxKind.Description);
                    for (int m = k + 1; m < words.Count; m++)
                        Add(tokens, words[m], SyntaxKind.Description);
                    break;
                }
                else if (t[0] == '+')
                {
                    Add(tokens, w, SyntaxKind.Project);
                }
                else if (t[0] == '@')
                {
                    Add(tokens, w, SyntaxKind.Context);
                }
                else if (t.StartsWith("priority:", StringComparison.OrdinalIgnoreCase))
                {
                    var v = t.Substring(9);
                    bool ok = v.Length == 0 || IsValidOrPrefix(v, Priorities);
                    Add(tokens, w, ok ? SyntaxKind.Priority : SyntaxKind.Error);
                }
                else if (t.StartsWith("due:", StringComparison.OrdinalIgnoreCase))
                {
                    var v = t.Substring(4);
                    bool ok = v.Length == 0 || w.IsOpen || DateTime.TryParse(v, out _);
                    Add(tokens, w, ok ? SyntaxKind.Due : SyntaxKind.Error);
                }
                else if (IsPriorityWord(t))
                {
                    Add(tokens, w, SyntaxKind.Priority);
                }
            }
        }

        // ── UPDATE <key> <field> <value>  /  FILTER <type> <value> ─────────────────

        private static void TokenizeFieldAndValue(List<Word> words, int fieldIndex, string[] allowed, List<SyntaxToken> tokens)
        {
            var fieldWord = words[fieldIndex];
            var kind = FieldKind(fieldWord.Text);
            bool exact = kind != null && allowed.Contains(fieldWord.Text, StringComparer.OrdinalIgnoreCase);

            if (exact)
                Add(tokens, fieldWord, kind!.Value);
            else if (!(fieldWord.IsOpen && IsValidOrPrefix(fieldWord.Text, allowed)))
                Add(tokens, fieldWord, SyntaxKind.Error);   // not a field and not being typed

            if (exact && fieldIndex + 1 < words.Count)
            {
                if (kind == SyntaxKind.Description)
                {
                    // Free text: color the whole rest of the line, not just the first word
                    for (int m = fieldIndex + 1; m < words.Count; m++)
                        Add(tokens, words[m], SyntaxKind.Description);
                }
                else
                {
                    var valueWord = words[fieldIndex + 1];
                    Add(tokens, valueWord, ValueKind(valueWord, kind!.Value));
                }
            }
        }

        private static SyntaxKind ValueKind(Word w, SyntaxKind kind)
        {
            switch (kind)
            {
                case SyntaxKind.Priority:
                    return IsValidOrPrefix(w.Text, Priorities) ? kind : SyntaxKind.Error;
                case SyntaxKind.Status:
                    return IsValidOrPrefix(w.Text, Statuses) ? kind : SyntaxKind.Error;
                case SyntaxKind.Due:
                    return w.IsOpen || DateTime.TryParse(w.Text, out _) ? kind : SyntaxKind.Error;
                default:
                    return kind;   // project / context / title: anything goes
            }
        }

        private static SyntaxKind? FieldKind(string field)
        {
            switch (field.ToLowerInvariant())
            {
                case "status":   return SyntaxKind.Status;
                case "priority": return SyntaxKind.Priority;
                case "project":  return SyntaxKind.Project;
                case "context":  return SyntaxKind.Context;
                case "due":         return SyntaxKind.Due;
                case "description": return SyntaxKind.Description;
                case "title":       return SyntaxKind.Default;

                default:         return null;
            }
        }

        // ── Helpers ────────────────────────────────────────────────────────────────

        private static List<Word> Split(string text)
        {
            var words = new List<Word>();
            int i = 0;
            while (i < text.Length)
            {
                while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
                int start = i;
                while (i < text.Length && !char.IsWhiteSpace(text[i])) i++;

                if (i > start)
                {
                    words.Add(new Word
                    {
                        Start = start,
                        Text = text.Substring(start, i - start),
                        IsOpen = i == text.Length
                    });
                }
            }
            return words;
        }

        private static void Add(List<SyntaxToken> tokens, Word w, SyntaxKind kind)
        {
            if (kind != SyntaxKind.Default)
                tokens.Add(new SyntaxToken(w.Start, w.Length, kind));
        }

        private static bool IsMarker(string p) =>
            p[0] == '+' || p[0] == '@' ||
            p.StartsWith("priority:", StringComparison.OrdinalIgnoreCase) ||
            p.StartsWith("due:", StringComparison.OrdinalIgnoreCase);

        private static bool IsPriorityWord(string p) =>
            Priorities.Any(x => x.Equals(p, StringComparison.OrdinalIgnoreCase));

        private static bool IsValidOrPrefix(string value, string[] options) =>
            options.Any(o => o.StartsWith(value, StringComparison.OrdinalIgnoreCase));

        private static bool IsCommandPrefix(string name) =>
            CommandRegistry.GetAllCommands().Any(c =>
                c.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase) ||
                c.Aliases.Any(a => a.StartsWith(name, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Single source of truth for section colors (input box and detail views).</summary>
    public static class SyntaxPalette
    {
        public static Color Get(SyntaxKind kind, Color background, Color fallback)
        {
            bool dark = background.GetBrightness() < 0.5f;
 
            switch (kind)
            {
                case SyntaxKind.Command:  return dark ? Color.FromArgb(96, 165, 250)  : Color.FromArgb(0, 102, 204);   // blue
                case SyntaxKind.Priority: return dark ? Color.FromArgb(251, 146, 60)  : Color.FromArgb(217, 119, 6);   // orange
                case SyntaxKind.Project:  return dark ? Color.FromArgb(167, 139, 250) : Color.FromArgb(124, 58, 237);  // purple
                case SyntaxKind.Context:  return dark ? Color.FromArgb(196, 148, 98)  : Color.FromArgb(139, 90, 43);   // brown
                case SyntaxKind.Due:      return dark ? Color.FromArgb(74, 222, 128)  : Color.FromArgb(22, 163, 74);   // green
                case SyntaxKind.Description: return dark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(100, 116, 139); // slate
                case SyntaxKind.Key:      return dark ? Color.FromArgb(45, 212, 191)  : Color.FromArgb(13, 148, 136);  // teal
                case SyntaxKind.Status:   return dark ? Color.FromArgb(244, 114, 182) : Color.FromArgb(219, 39, 119);  // pink
                case SyntaxKind.Error:    return dark ? Color.FromArgb(248, 113, 113) : Color.FromArgb(220, 38, 38);   // red
                default:                  return fallback;
            }
        }
    }

}