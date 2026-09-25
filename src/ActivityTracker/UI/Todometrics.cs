#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using ActivityTracker.Database;

namespace ActivityTracker.UI
{
    public sealed class TaskTiming
    {
        /// <summary>Created -> now (open tasks only).</summary>
        public TimeSpan? Age { get; set; }
        /// <summary>Created -> completed (completed tasks with a completion date).</summary>
        public TimeSpan? Duration { get; set; }
        /// <summary>Created -> end of the due day.</summary>
        public TimeSpan? Planned { get; set; }
        /// <summary>Days until the due date for open tasks. Negative = overdue.</summary>
        public int? DaysToDue { get; set; }
        /// <summary>Completed tasks: positive = finished early, negative = late.</summary>
        public int? DaysEarlyLate { get; set; }
        /// <summary>Share of the planned time already used (can exceed 1 when overdue).</summary>
        public double? ElapsedFraction { get; set; }
    }

    public enum ProjectSchedule { Empty, Completed, OnTrack, Behind, NoDeadline }

    public sealed class ProjectSummary
    {
        public string Name { get; set; } = string.Empty;

        public int Total { get; set; }
        public int Todo { get; set; }
        public int InProgress { get; set; }
        public int Review { get; set; }
        public int Completed { get; set; }
        public int Archived { get; set; }

        /// <summary>Tasks that count for progress (everything except archived).</summary>
        public int Active => Total - Archived;
        public int Open => Active - Completed;
        public double Progress => Active == 0 ? 0 : (double)Completed / Active;

        public int Overdue { get; set; }
        public int DueSoon { get; set; }

        public Dictionary<string, int> OpenByPriority { get; } = new(StringComparer.OrdinalIgnoreCase);

        public DateTime? Start { get; set; }
        public DateTime? PlannedEnd { get; set; }
        public DateTime? FinishedOn { get; set; }
        public bool Finished { get; set; }
        public TimeSpan? AvgCompletion { get; set; }
        public double? TimeElapsed { get; set; }
        public int? DaysLeft { get; set; }

        public ProjectSchedule Schedule { get; set; }
        public List<TodoEntry> Upcoming { get; set; } = new();
    }

    public static class TodoMetrics
    {
        public static readonly string[] PriorityOrder = { "Critical", "High", "Medium", "Low" };

        public static bool IsCompleted(TodoEntry t) => t.Status.Equals("Completed", StringComparison.OrdinalIgnoreCase);
        public static bool IsArchived(TodoEntry t) => t.Status.Equals("Archived", StringComparison.OrdinalIgnoreCase);
        public static bool IsOpen(TodoEntry t) => !IsCompleted(t) && !IsArchived(t);

        /// <summary>Due dates are stored without a time, so a task is due at the END of that day.</summary>
        public static DateTime DueEnd(DateTime due) =>
            due.TimeOfDay == TimeSpan.Zero ? due.Date.AddDays(1) : due;

        // ── Single task ───────────────────────────────────────────────────────────

        public static TaskTiming ForTask(TodoEntry t, DateTime now)
        {
            var timing = new TaskTiming();
            bool completed = IsCompleted(t);
            bool open = IsOpen(t);

            if (open)
                timing.Age = Positive(now - t.CreatedDate);

            if (completed && t.CompletedDate.HasValue)
                timing.Duration = Positive(t.CompletedDate.Value - t.CreatedDate);

            if (t.DueDate.HasValue)
            {
                var planned = DueEnd(t.DueDate.Value) - t.CreatedDate;
                if (planned > TimeSpan.Zero)
                    timing.Planned = planned;

                if (open)
                    timing.DaysToDue = (t.DueDate.Value.Date - now.Date).Days;
                else if (completed && t.CompletedDate.HasValue)
                    timing.DaysEarlyLate = (t.DueDate.Value.Date - t.CompletedDate.Value.Date).Days;
            }

            if (timing.Planned.HasValue)
            {
                var end = completed && t.CompletedDate.HasValue ? t.CompletedDate.Value : now;
                timing.ElapsedFraction = Math.Max(0, (end - t.CreatedDate).TotalSeconds / timing.Planned.Value.TotalSeconds);
            }

            return timing;
        }

        // ── Project ───────────────────────────────────────────────────────────────

        public static ProjectSummary ForProject(string name, IReadOnlyList<TodoEntry> tasks, DateTime now)
        {
            var s = new ProjectSummary { Name = name, Total = tasks.Count };

            foreach (var t in tasks)
            {
                switch (t.Status.ToLowerInvariant())
                {
                    case "todo":       s.Todo++; break;
                    case "inprogress": s.InProgress++; break;
                    case "review":     s.Review++; break;
                    case "completed":  s.Completed++; break;
                    case "archived":   s.Archived++; break;
                }
            }

            var open = tasks.Where(IsOpen).ToList();

            s.Overdue = open.Count(t => t.DueDate.HasValue && t.DueDate.Value.Date < now.Date);
            s.DueSoon = open.Count(t => t.DueDate.HasValue &&
                                        t.DueDate.Value.Date >= now.Date &&
                                        t.DueDate.Value.Date <= now.Date.AddDays(7));

            foreach (var p in PriorityOrder)
                s.OpenByPriority[p] = open.Count(t => t.Priority.Equals(p, StringComparison.OrdinalIgnoreCase));

            // Timeline
            if (tasks.Count > 0)
                s.Start = tasks.Min(t => t.CreatedDate);

            var dues = tasks.Where(t => !IsArchived(t) && t.DueDate.HasValue).Select(t => t.DueDate!.Value).ToList();
            if (dues.Count > 0)
                s.PlannedEnd = dues.Max();

            var completedDates = tasks.Where(t => IsCompleted(t) && t.CompletedDate.HasValue)
                                      .Select(t => t.CompletedDate!.Value).ToList();

            if (completedDates.Count > 0)
            {
                var spans = tasks.Where(t => IsCompleted(t) && t.CompletedDate.HasValue)
                                 .Select(t => Positive(t.CompletedDate!.Value - t.CreatedDate).Ticks);
                s.AvgCompletion = TimeSpan.FromTicks((long)spans.Average());
            }

            s.Finished = s.Active > 0 && open.Count == 0;
            if (s.Finished && completedDates.Count > 0)
                s.FinishedOn = completedDates.Max();

            if (!s.Finished && s.PlannedEnd.HasValue && s.Start.HasValue)
            {
                var end = DueEnd(s.PlannedEnd.Value);
                var total = (end - s.Start.Value).TotalSeconds;
                if (total > 0)
                    s.TimeElapsed = Math.Max(0, (now - s.Start.Value).TotalSeconds / total);

                s.DaysLeft = (s.PlannedEnd.Value.Date - now.Date).Days;
            }

            // Schedule heuristic: overdue work, or clearly less done than time used
            if (s.Active == 0)
                s.Schedule = ProjectSchedule.Empty;
            else if (s.Finished)
                s.Schedule = ProjectSchedule.Completed;
            else if (s.Overdue > 0)
                s.Schedule = ProjectSchedule.Behind;
            else if (!s.PlannedEnd.HasValue)
                s.Schedule = ProjectSchedule.NoDeadline;
            else if (s.TimeElapsed.HasValue && s.Progress + 0.15 < s.TimeElapsed.Value)
                s.Schedule = ProjectSchedule.Behind;
            else
                s.Schedule = ProjectSchedule.OnTrack;

            s.Upcoming = open
                .OrderBy(t => t.DueDate.HasValue ? 0 : 1)
                .ThenBy(t => t.DueDate ?? DateTime.MaxValue)
                .ThenBy(t => PriorityRank(t.Priority))
                .Take(3)
                .ToList();

            return s;
        }

        // ── Formatting ────────────────────────────────────────────────────────────

        public static string Human(TimeSpan span)
        {
            if (span.TotalDays >= 1) return $"{(int)Math.Round(span.TotalDays)} d";
            if (span.TotalHours >= 1) return $"{(int)Math.Round(span.TotalHours)} h";
            return "<1 h";
        }

        public static string FormatDate(DateTime date) =>
            date.Year == DateTime.Today.Year ? date.ToString("MMM d") : date.ToString("MMM d yyyy");

        private static int PriorityRank(string priority)
        {
            var i = Array.FindIndex(PriorityOrder, p => p.Equals(priority, StringComparison.OrdinalIgnoreCase));
            return i < 0 ? PriorityOrder.Length : i;
        }

        private static TimeSpan Positive(TimeSpan span) => span < TimeSpan.Zero ? TimeSpan.Zero : span;
    }
}
