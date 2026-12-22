using TableNTaskWidget.Core.Models;

namespace TableNTaskWidget.Core.Services;

public static class TaskQueryEngine
{
    public static DateTime? GetEffectiveDueDateTime(TaskItem task)
    {
        if (!task.DueDate.HasValue)
        {
            return null;
        }

        var time = task.DueTime ?? new TimeOnly(23, 59, 0);
        return task.DueDate.Value.ToDateTime(time);
    }

    public static TaskUrgency ClassifyUrgency(TaskItem task, DateTime localNow)
    {
        if (task.Status == TaskItemStatus.Completed)
        {
            return TaskUrgency.Completed;
        }

        var due = GetEffectiveDueDateTime(task);
        if (!due.HasValue)
        {
            return TaskUrgency.NoDeadline;
        }

        if (due.Value < localNow)
        {
            return TaskUrgency.Overdue;
        }

        if (task.DueDate!.Value == DateOnly.FromDateTime(localNow))
        {
            return TaskUrgency.DueToday;
        }

        if (due.Value <= localNow.AddHours(48))
        {
            return TaskUrgency.DueSoon;
        }

        return TaskUrgency.Upcoming;
    }

    public static IReadOnlyList<TaskItem> Query(
        IEnumerable<TaskItem> tasks,
        TaskFilterState filter,
        DateTime localNow)
    {
        var query = tasks;

        if (filter.HideCompleted && filter.UrgencyFilter != TaskUrgencyFilter.Completed)
        {
            query = query.Where(t => t.Status != TaskItemStatus.Completed);
        }

        if (!string.IsNullOrWhiteSpace(filter.CategoryKey))
        {
            query = query.Where(t => string.Equals(t.CategoryKey, filter.CategoryKey, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(filter.BoardId))
        {
            query = query.Where(t => string.Equals(t.BoardId, filter.BoardId, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(filter.TaskType))
        {
            query = query.Where(t => string.Equals(t.TaskType, filter.TaskType, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = filter.SearchText.Trim();
            query = query.Where(t =>
                t.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                t.Notes.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                t.TaskType.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        query = filter.UrgencyFilter switch
        {
            TaskUrgencyFilter.Overdue => query.Where(t => ClassifyUrgency(t, localNow) == TaskUrgency.Overdue),
            TaskUrgencyFilter.DueSoon => query.Where(t =>
            {
                var u = ClassifyUrgency(t, localNow);
                return u is TaskUrgency.DueToday or TaskUrgency.DueSoon;
            }),
            TaskUrgencyFilter.Pending => query.Where(t => t.Status == TaskItemStatus.Pending),
            TaskUrgencyFilter.Completed => query.Where(t => t.Status == TaskItemStatus.Completed),
            _ => query
        };

        return query
            .OrderBy(t => t.Status == TaskItemStatus.Completed ? 1 : 0)
            .ThenBy(t => GetEffectiveDueDateTime(t).HasValue ? 0 : 1)
            .ThenBy(t => GetEffectiveDueDateTime(t) ?? DateTime.MaxValue)
            .ThenByDescending(t => (int)t.Priority)
            .ThenBy(t => t.CreatedAtUtc)
            .ToList();
    }

    public static IReadOnlyList<TaskReminderTrigger> GetDueTaskReminders(
        IEnumerable<TaskItem> tasks,
        DateTime localNow,
        bool oneDayBefore,
        bool oneHourBefore,
        bool atDueTime)
    {
        var triggers = new List<TaskReminderTrigger>();

        foreach (var task in tasks)
        {
            if (task.Status == TaskItemStatus.Completed) continue;

            var due = GetEffectiveDueDateTime(task);
            if (!due.HasValue) continue;

            var diff = due.Value - localNow;
            var dueStamp = due.Value.ToString("yyyy-MM-ddTHH:mm");

            if (atDueTime && diff <= TimeSpan.Zero && diff >= TimeSpan.FromMinutes(-15))
            {
                triggers.Add(new TaskReminderTrigger(
                    task,
                    $"task:{task.Id}:{dueStamp}:due",
                    "Due now"));
            }
            else if (oneHourBefore && diff > TimeSpan.Zero && diff <= TimeSpan.FromHours(1))
            {
                var mins = Math.Max(1, (int)Math.Ceiling(diff.TotalMinutes));
                triggers.Add(new TaskReminderTrigger(
                    task,
                    $"task:{task.Id}:{dueStamp}:1h",
                    $"Due in {mins}m"));
            }
            else if (oneDayBefore && diff > TimeSpan.FromHours(1) && diff <= TimeSpan.FromHours(24))
            {
                var hours = Math.Max(1, (int)Math.Ceiling(diff.TotalHours));
                triggers.Add(new TaskReminderTrigger(
                    task,
                    $"task:{task.Id}:{dueStamp}:1d",
                    $"Due in {hours}h"));
            }
        }

        return triggers;
    }

    public static string FormatRelativeDeadline(TaskItem task, DateTime localNow)
    {
        if (task.Status == TaskItemStatus.Completed)
        {
            return "Done";
        }

        if (!task.DueDate.HasValue)
        {
            return "No deadline";
        }

        var today = DateOnly.FromDateTime(localNow);
        var dueDate = task.DueDate.Value;
        var dueDateTime = GetEffectiveDueDateTime(task)!.Value;

        if (dueDateTime < localNow)
        {
            var overdueSpan = localNow - dueDateTime;
            if (overdueSpan.TotalHours < 24 && dueDate == today)
            {
                var hrs = Math.Max(1, (int)Math.Floor(overdueSpan.TotalHours));
                return overdueSpan.TotalMinutes < 60
                    ? $"Overdue {Math.Max(1, (int)Math.Floor(overdueSpan.TotalMinutes))}m"
                    : $"Overdue {hrs}h";
            }

            var days = Math.Max(1, today.DayNumber - dueDate.DayNumber);
            return $"Overdue {days}d";
        }

        if (dueDate == today)
        {
            return task.DueTime.HasValue ? $"Today {task.DueTime.Value:HH\\:mm}" : "Today";
        }

        if (dueDate == today.AddDays(1))
        {
            return task.DueTime.HasValue ? $"Tomorrow {task.DueTime.Value:HH\\:mm}" : "Tomorrow";
        }

        return task.DueTime.HasValue
            ? $"{dueDate:dd MMM} {task.DueTime.Value:HH\\:mm}"
            : $"{dueDate:dd MMM}";
    }
}
