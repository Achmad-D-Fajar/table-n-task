namespace TableNTaskWidget.Core.Models;

public enum TaskItemStatus
{
    Pending = 0,
    Completed = 1
}

public enum TaskPriority
{
    Low = 0,
    Normal = 1,
    High = 2
}

public enum TaskUrgency
{
    Completed = 0,
    Overdue = 1,
    DueToday = 2,
    DueSoon = 3,
    Upcoming = 4,
    NoDeadline = 5
}

public enum TaskUrgencyFilter
{
    All = 0,
    Overdue = 1,
    DueSoon = 2,
    Pending = 3,
    Completed = 4
}

public sealed class TaskTypeDefinition
{
    public string Name { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#2D5A6B";
    public string TextColorHex { get; set; } = "#FAF5EB";
    public int SortOrder { get; set; }
}

public sealed class TaskItem
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string TaskType { get; set; } = "Task";
    public string? CategoryKey { get; set; }
    public string? BoardId { get; set; }
    public string? ScheduleEntryId { get; set; }
    public DateOnly? DueDate { get; set; }
    public TimeOnly? DueTime { get; set; }
    public TaskPriority Priority { get; set; } = TaskPriority.Normal;
    public TaskItemStatus Status { get; set; } = TaskItemStatus.Pending;
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }
}

public sealed class TaskFilterState
{
    public TaskUrgencyFilter UrgencyFilter { get; set; } = TaskUrgencyFilter.All;
    public string? CategoryKey { get; set; }
    public string? BoardId { get; set; }
    public string? TaskType { get; set; }
    public bool HideCompleted { get; set; }
    public string SearchText { get; set; } = string.Empty;
}

public sealed record TaskReminderTrigger(TaskItem Task, string TriggerKey, string Label);
