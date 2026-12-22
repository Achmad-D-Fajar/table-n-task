using Microsoft.Toolkit.Uwp.Notifications;

namespace TableNTaskWidget.Services;

public sealed class NotificationService : IDisposable
{
    private bool _initialized;

    public event Action<string, string>? NotificationActivated;

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        try
        {
            ToastNotificationManagerCompat.OnActivated += args =>
            {
                var parsed = ToastArguments.Parse(args.Argument);
                if (parsed.TryGetValue("source", out var source) &&
                    parsed.TryGetValue("key", out var key))
                {
                    NotificationActivated?.Invoke(source, key);
                }
            };
        }
        catch
        {
            // Non-packaged toast registration can fail in rare sandboxed sessions.
        }
    }

    public void ShowScheduleReminderToast(string title, string timeLabel, string location, string entryId)
    {
        try
        {
            var detail = string.IsNullOrWhiteSpace(location) ? timeLabel : $"{timeLabel} · {location}";
            new ToastContentBuilder()
                .AddArgument("source", "schedule")
                .AddArgument("key", entryId)
                .AddText($"Upcoming: {Truncate(title, 56)}")
                .AddText(Truncate(detail, 90))
                .Show();
        }
        catch
        {
            // Toast failures must never interrupt the widget.
        }
    }

    public void ShowTaskReminderToast(string taskTitle, string timingLabel, string meta, string taskId)
    {
        try
        {
            var detail = string.IsNullOrWhiteSpace(meta) ? timingLabel : $"{timingLabel} · {meta}";
            new ToastContentBuilder()
                .AddArgument("source", "task")
                .AddArgument("key", taskId)
                .AddText($"Task: {Truncate(taskTitle, 56)}")
                .AddText(Truncate(detail, 90))
                .Show();
        }
        catch
        {
            // Toast failures must never interrupt the widget.
        }
    }

    public void ShowScheduleUpdateAppliedToast(string boardName, string label)
    {
        try
        {
            var body = string.IsNullOrWhiteSpace(label)
                ? $"Scheduled update applied to {boardName}."
                : $"{label} applied to {boardName}.";
            new ToastContentBuilder()
                .AddArgument("source", "schedule-update")
                .AddArgument("key", boardName)
                .AddText("Table Updated")
                .AddText(Truncate(body, 96))
                .Show();
        }
        catch
        {
            // Ignore in headless/non-interactive sessions.
        }
    }

    public void ShowTestToast()
    {
        try
        {
            new ToastContentBuilder()
                .AddArgument("source", "test")
                .AddArgument("key", "test")
                .AddText("Table & Task")
                .AddText("Local schedule and task notifications are working.")
                .Show();
        }
        catch
        {
            // Ignore in headless/non-interactive sessions.
        }
    }

    private static string Truncate(string text, int maxLen) =>
        string.IsNullOrEmpty(text) ? string.Empty : (text.Length <= maxLen ? text : text[..(maxLen - 3)] + "...");

    public void Dispose()
    {
        try
        {
            ToastNotificationManagerCompat.Uninstall();
        }
        catch
        {
            // Safe cleanup.
        }
    }
}
