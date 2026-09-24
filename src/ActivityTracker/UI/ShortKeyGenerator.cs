using System;
using ActivityTracker.Database;

namespace ActivityTracker.UI
{
    public static class ShortKeyGenerator
    {
        private static readonly Random _random = new Random();
        private const string Prefix = "TMA";

        /// <summary>
        /// Generates a unique short key in the format TMA + 2-3 digit number
        /// </summary>
        /// <param name="database">Database instance to check for uniqueness</param>
        /// <returns>A unique short key</returns>
        public static string GenerateUniqueKey(SQLiteDatabase database)
        {
            const int maxAttempts = 100;
            int attempts = 0;

            while (attempts < maxAttempts)
            {
                // Generate a 2-3 digit number (10-999)
                int number = _random.Next(10, 1000);
                string shortKey = $"{Prefix}{number}";

                // Check if this key already exists
                if (!database.ShortKeyExists(shortKey))
                {
                    return shortKey;
                }

                attempts++;
            }

            // Fallback: use timestamp-based generation if random fails
            return $"{Prefix}{DateTime.Now.Ticks % 1000}";
        }
    }
}