#nullable enable
using System;
using System.Globalization;
using System.Text.RegularExpressions;
using ActivityTracker.Database;

namespace ActivityTracker.UI
{
    public static class ShortKeyGenerator
    {
        // Used only when a task has no project, no context, and no due date to derive from.
        // 3 letters, matching the length of every other prefix (see Abbreviate below).
        private const string DefaultPrefix = "TSK";

        // No hyphen, so the shape matches the old "TMA999" style — the prefix is letters-only
        // (see Abbreviate below) specifically so this stays unambiguous to parse back.
        private static readonly Regex KeyPattern = new(@"^([A-Za-z]+)(\d+)$", RegexOptions.Compiled);

        /// <summary>
        /// Generates a key like "AUTH003" or "DEC001" — same visual shape as the old "TMA999"
        /// (letters, then a zero-padded number, no separator) — but the prefix comes from the
        /// task's own project, context, or due date, in that priority order, instead of a
        /// fixed "TMA" tag that carried no information. Falls back to "TASKNNN" when none of
        /// those are set. Numbering is independent per prefix (like Jira's per-project
        /// tickets): AUTH and DEC each count up from their own highest existing number. The
        /// number is padded to at least 3 digits and grows beyond that without truncating.
        ///
        /// The key is generated once, at creation time, and never changes afterward even if
        /// the task's project/context/due date is edited later — the same way a Jira ticket
        /// ID doesn't change when the ticket moves to a different project.
        /// </summary>
        public static string GenerateUniqueKey(SQLiteDatabase database, string? project = null, string? context = null, DateTime? dueDate = null)
        {
            string prefix = DeterminePrefix(project, context, dueDate);
            int nextNumber = HighestNumberForPrefix(database, prefix) + 1;

            var candidate = $"{prefix}{nextNumber:D3}";

            // Cheap insurance against an actual collision, rather than trusting the
            // max-based number blindly (e.g. a manually-inserted row, or a race).
            while (database.ShortKeyExists(candidate))
                candidate = $"{prefix}{(++nextNumber):D3}";

            return candidate;
        }

        private static string DeterminePrefix(string? project, string? context, DateTime? dueDate)
        {
            var fromProject = Abbreviate(project);
            if (fromProject.Length > 0) return fromProject;

            var fromContext = Abbreviate(context);
            if (fromContext.Length > 0) return fromContext;

            if (dueDate.HasValue)
                return dueDate.Value.ToString("MMM", CultureInfo.InvariantCulture).ToUpperInvariant();

            return DefaultPrefix;
        }

        /// <summary>Turns a tag like "authentication" into a short, uppercase, letters-only
        /// prefix ("AUTH"). Letters-only (not just non-alphanumeric-stripped) is deliberate:
        /// with no separator before the number, a digit left in the prefix — e.g. a project
        /// named "q4" — would make the prefix/number boundary ambiguous when parsed back.
        /// An empty or all-non-letter tag returns "". Capped at 3 letters so the total key
        /// length matches "TMA999" (3 letters + 3 digits = 6 characters) in the common case.</summary>
        private static string Abbreviate(string? tag, int maxLength = 3)
        {
            if (string.IsNullOrWhiteSpace(tag)) return string.Empty;

            var chars = new char[tag.Length];
            int count = 0;
            foreach (var c in tag)
            {
                if (char.IsLetter(c))
                    chars[count++] = char.ToUpperInvariant(c);
            }

            if (count == 0) return string.Empty;
            return new string(chars, 0, Math.Min(count, maxLength));
        }

        /// <summary>Highest number currently used for the given prefix (e.g. all "AUTH-N" keys),
        /// so each prefix gets its own independent counting series.</summary>
        private static int HighestNumberForPrefix(SQLiteDatabase database, string prefix)
        {
            int max = 0;

            try
            {
                var existing = database.GetTodos(null, null, null, null);
                foreach (var t in existing)
                {
                    var match = KeyPattern.Match(t.ShortKey ?? string.Empty);
                    if (!match.Success) continue;
                    if (!match.Groups[1].Value.Equals(prefix, StringComparison.OrdinalIgnoreCase)) continue;

                    if (int.TryParse(match.Groups[2].Value, out var n) && n > max)
                        max = n;
                }
            }
            catch
            {
                // If the lookup fails for any reason, start from 0 — the ShortKeyExists
                // guard in GenerateUniqueKey still protects against an actual collision.
            }

            return max;
        }
    }
}
