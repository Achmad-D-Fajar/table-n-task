using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using Xunit;

namespace TableNTaskWidget.Tests;

public class TaskQueryEngineTests
{
    [Fact]
    public void ClassifyUrgency_CoversAllStates()
    {
        var now = new DateTime(2026, 12, 22, 10, 0, 0);

        Assert.Equal(TaskUrgency.Completed, TaskQueryEngine.ClassifyUrgency(new TaskItem { Status = TaskItemStatus.Completed, DueDate = new DateOnly(2026, 12, 20) }, now));
        Assert.Equal(TaskUrgency.Overdue, TaskQueryEngine.ClassifyUrgency(new TaskItem { DueDate = new DateOnly(2026, 12, 21) }, now));
        Assert.Equal(TaskUrgency.DueToday, TaskQueryEngine.ClassifyUrgency(new TaskItem { DueDate = new DateOnly(2026, 12, 22), DueTime = new TimeOnly(18, 0) }, now));
        Assert.Equal(TaskUrgency.DueSoon, TaskQueryEngine.ClassifyUrgency(new TaskItem { DueDate = new DateOnly(2026, 12, 23), DueTime = new TimeOnly(12, 0) }, now));
        Assert.Equal(TaskUrgency.Upcoming, TaskQueryEngine.ClassifyUrgency(new TaskItem { DueDate = new DateOnly(2026, 12, 30) }, now));
        Assert.Equal(TaskUrgency.NoDeadline, TaskQueryEngine.ClassifyUrgency(new TaskItem { DueDate = null }, now));
    }

    [Fact]
    public void Query_SortsOverdueFirstThenNearestThenUndatedThenCompleted()
    {
        var now = new DateTime(2026, 12, 22, 10, 0, 0);
        var tasks = new List<TaskItem>
        {
            new() { Id = "done", Title = "Done", Status = TaskItemStatus.Completed, DueDate = new DateOnly(2026, 12, 20) },
            new() { Id = "none", Title = "No deadline" },
            new() { Id = "later", Title = "Later", DueDate = new DateOnly(2026, 12, 28) },
            new() { Id = "overdue", Title = "Overdue", DueDate = new DateOnly(2026, 12, 20) },
            new() { Id = "today", Title = "Today", DueDate = new DateOnly(2026, 12, 22), DueTime = new TimeOnly(15, 0) }
        };

        var result = TaskQueryEngine.Query(tasks, new TaskFilterState(), now);

        Assert.Equal(["overdue", "today", "later", "none", "done"], result.Select(t => t.Id).ToArray());
    }

    [Fact]
    public void GetDueTaskReminders_DetectsOneDayOneHourAndAtDue()
    {
        var now = new DateTime(2026, 12, 22, 10, 0, 0);
        var tasks = new List<TaskItem>
        {
            new() { Id = "t1d", Title = "1 day", DueDate = new DateOnly(2026, 12, 23), DueTime = new TimeOnly(8, 0) },
            new() { Id = "t1h", Title = "1 hour", DueDate = new DateOnly(2026, 12, 22), DueTime = new TimeOnly(10, 45) },
            new() { Id = "tdue", Title = "Due now", DueDate = new DateOnly(2026, 12, 22), DueTime = new TimeOnly(9, 55) },
            new() { Id = "tdone", Title = "Done", Status = TaskItemStatus.Completed, DueDate = new DateOnly(2026, 12, 22), DueTime = new TimeOnly(10, 5) }
        };

        var reminders = TaskQueryEngine.GetDueTaskReminders(tasks, now, oneDayBefore: true, oneHourBefore: true, atDueTime: true);

        Assert.Equal(3, reminders.Count);
        Assert.Contains(reminders, r => r.Task.Id == "t1d" && r.TriggerKey.EndsWith(":1d"));
        Assert.Contains(reminders, r => r.Task.Id == "t1h" && r.TriggerKey.EndsWith(":1h"));
        Assert.Contains(reminders, r => r.Task.Id == "tdue" && r.TriggerKey.EndsWith(":due"));
    }
}
