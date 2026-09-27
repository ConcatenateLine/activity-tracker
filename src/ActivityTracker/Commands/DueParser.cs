using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ActivityTracker.Commands
{
    /// <summary>
    /// Parses due-date input for ADD/UPDATE: either a plain date ("2026-12-31") or a
    /// relative shorthand measured from now — "+1d", "+2w", "+1m", "+1h", "+0.5h".
    /// Day/week/month shorthand resolves to a clean midnight date, matching how a
    /// plain typed date behaves; hour shorthand keeps the exact time, since that's
    /// the point of asking for hour precision.
    /// </summary>
    public static class DueDateParser
    {
        private static readonly Regex RelativePattern =
            new(@"^\+(\d+(?:\.\d+)?)(d|w|m|h)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool TryParse(string input, out DateTime result)
        {
            result = default;
            if (string.IsNullOrWhiteSpace(input)) return false;

            var match = RelativePattern.Match(input.Trim());
            if (match.Success)
            {
                var amount = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                var unit = match.Groups[2].Value.ToLowerInvariant();

                result = unit switch
                {
                    "d" => DateTime.Now.AddDays(amount).Date,
                    "w" => DateTime.Now.AddDays(amount * 7).Date,
                    "m" => DateTime.Now.AddMonths((int)Math.Round(amount)).Date,
                    "h" => DateTime.Now.AddHours(amount),
                    _ => DateTime.Now
                };
                return true;
            }

            return DateTime.TryParse(input, out result);
        }
    }
}
