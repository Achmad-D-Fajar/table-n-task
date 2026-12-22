using System.Windows.Threading;
using TableNTaskWidget.Core.Services;

namespace TableNTaskWidget.Services;

public sealed class ReminderSchedulerService : IDisposable
{
    private readonly App _app;
    private readonly DispatcherTimer _timer;

    public ReminderSchedulerService(App app)
    {
        _app = app;
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(30)
        };
        _timer.Tick += (_, _) => CheckReminders();
    }

    public void Start()
    {
        CheckReminders();
        _timer.Start();
    }

    public void CheckReminders()
    {
        var cfg = _app.Config;
        if (!cfg.NotificationsEnabled || cfg.QuietMode)
        {
            return;
        }

        try
        {
            var now = DateTime.Now;
            var repo = _app.Repository;

            if (cfg.NotifyUpcomingSchedule)
            {
                var activeBoard = repo.GetBoard(cfg.ActiveBoardId) ?? repo.GetBoards().FirstOrDefault();
                if (activeBoard is not null && activeBoard.ActiveDays.Contains(now.DayOfWeek))
                {
                    var slots = repo.GetBoardTimeSlots(activeBoard.Id);
                    var todayEntries = repo.GetEntriesForBoard(activeBoard.Id)
                        .Where(e => e.DayOfWeek == now.DayOfWeek)
                        .ToList();

                    var upcoming = ScheduleClockEngine.GetUpcomingEntriesToNotify(
                        now, slots, todayEntries, cfg.ScheduleLeadMinutes);

                    foreach (var rem in upcoming)
                    {
                        if (repo.HasNotified(rem.EventKey)) continue;
                        repo.MarkNotified(rem.EventKey);
                        var mins = Math.Max(1, (int)Math.Ceiling(rem.StartsIn.TotalMinutes));
                        _app.NotificationService.ShowScheduleReminderToast(
                            rem.Entry.Title,
                            $"Starts in {mins}m ({rem.StartSlot.StartTime:HH\\:mm})",
                            rem.Entry.Location,
                            rem.Entry.Id);
                    }
                }
            }

            if (cfg.NotifyTaskOneDayBefore || cfg.NotifyTaskOneHourBefore || cfg.NotifyTaskAtDueTime)
            {
                var tasks = repo.GetAllTasks();
                var categories = repo.GetCategories().ToDictionary(c => c.Key, c => c.Name, StringComparer.OrdinalIgnoreCase);

                var triggers = TaskQueryEngine.GetDueTaskReminders(
                    tasks,
                    now,
                    cfg.NotifyTaskOneDayBefore,
                    cfg.NotifyTaskOneHourBefore,
                    cfg.NotifyTaskAtDueTime);

                foreach (var trig in triggers)
                {
                    if (repo.HasNotified(trig.TriggerKey)) continue;
                    repo.MarkNotified(trig.TriggerKey);

                    var meta = trig.Task.TaskType;
                    if (!string.IsNullOrWhiteSpace(trig.Task.CategoryKey) &&
                        categories.TryGetValue(trig.Task.CategoryKey, out var catName))
                    {
                        meta = $"{catName} · {meta}";
                    }

                    _app.NotificationService.ShowTaskReminderToast(
                        trig.Task.Title,
                        trig.Label,
                        meta,
                        trig.Task.Id);
                }
            }
        }
        catch (Exception ex)
        {
            _app.LogError("ReminderSchedulerService.CheckReminders", ex);
        }
    }

    public void Dispose() => _timer.Stop();
}
