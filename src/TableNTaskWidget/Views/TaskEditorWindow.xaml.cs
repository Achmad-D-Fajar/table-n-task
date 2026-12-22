using System.Windows;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using TableNTaskWidget.ViewModels;

namespace TableNTaskWidget.Views;

public partial class TaskEditorWindow : Window
{
    private readonly TaskItem _original;
    private readonly Dictionary<string, ScheduleEntry> _entryMap;

    public TaskItem? ResultTask { get; private set; }
    public bool DeleteRequested { get; private set; }

    public TaskEditorWindow(
        TaskItem task,
        IReadOnlyList<CategoryDefinition> categories,
        IReadOnlyList<TaskTypeDefinition> taskTypes,
        IReadOnlyList<ScheduleEntry> allEntries,
        IReadOnlyList<ScheduleBoard> boards,
        bool isNew = false)
    {
        InitializeComponent();

        _original = task;
        _entryMap = allEntries.ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);

        Title = isNew ? "New Task" : "Edit Task";
        HeaderText.Text = isNew ? "New task" : "Edit task";
        DeleteButton.Visibility = isNew ? Visibility.Collapsed : Visibility.Visible;

        TitleBox.Text = task.Title;
        NotesBox.Text = task.Notes;
        CompletedCheck.IsChecked = task.Status == TaskItemStatus.Completed;

        var catOpts = new List<ComboOption> { new() { Key = "", Label = "None" } };
        catOpts.AddRange(categories.Select(c => new ComboOption { Key = c.Key, Label = c.Name }));
        CategoryCombo.ItemsSource = catOpts;
        CategoryCombo.SelectedItem = catOpts.FirstOrDefault(o => string.Equals(o.Key, task.CategoryKey ?? "", StringComparison.OrdinalIgnoreCase)) ?? catOpts[0];

        var typeOpts = taskTypes.Select(t => new ComboOption { Key = t.Name, Label = t.Name }).ToList();
        if (typeOpts.Count == 0) typeOpts.Add(new ComboOption { Key = "Task", Label = "Task" });
        if (!typeOpts.Any(o => string.Equals(o.Key, task.TaskType, StringComparison.OrdinalIgnoreCase)))
        {
            typeOpts.Add(new ComboOption { Key = task.TaskType, Label = task.TaskType });
        }
        TypeCombo.ItemsSource = typeOpts;
        TypeCombo.SelectedItem = typeOpts.FirstOrDefault(o => string.Equals(o.Key, task.TaskType, StringComparison.OrdinalIgnoreCase)) ?? typeOpts[0];

        var boardMap = boards.ToDictionary(b => b.Id, b => b.Name, StringComparer.OrdinalIgnoreCase);
        var entryOpts = new List<ComboOption> { new() { Key = "", Label = "None (standalone task)" } };
        foreach (var e in allEntries.OrderBy(x => x.BoardId).ThenBy(x => SlotSelectionMerger.DaySortOrder(x.DayOfWeek)).ThenBy(x => x.StartSlotIndex))
        {
            var bName = boardMap.TryGetValue(e.BoardId, out var bn) ? bn : "";
            var label = $"{e.Title} ({SlotSelectionMerger.ShortDayName(e.DayOfWeek)} · Slot {e.StartSlotIndex}{(e.EndSlotIndex > e.StartSlotIndex ? $"–{e.EndSlotIndex}" : "")})";
            if (boards.Count > 1 && !string.IsNullOrWhiteSpace(bName))
            {
                label = $"{bName} / {label}";
            }
            entryOpts.Add(new ComboOption { Key = e.Id, Label = label });
        }
        LinkedEntryCombo.ItemsSource = entryOpts;
        LinkedEntryCombo.SelectedItem = entryOpts.FirstOrDefault(o => o.Key == (task.ScheduleEntryId ?? "")) ?? entryOpts[0];

        if (task.DueDate.HasValue)
        {
            DueDatePicker.SelectedDate = task.DueDate.Value.ToDateTime(TimeOnly.MinValue);
        }
        DueTimeBox.Text = task.DueTime.HasValue ? task.DueTime.Value.ToString("HH:mm") : string.Empty;

        var priorityOpts = new List<ComboOption>
        {
            new() { Key = "0", Label = "Low" },
            new() { Key = "1", Label = "Normal" },
            new() { Key = "2", Label = "High" }
        };
        PriorityCombo.ItemsSource = priorityOpts;
        PriorityCombo.SelectedItem = priorityOpts.FirstOrDefault(o => o.Key == ((int)task.Priority).ToString()) ?? priorityOpts[1];

        Loaded += (_, _) => TitleBox.Focus();
    }

    private void ClearDate_Click(object sender, RoutedEventArgs e)
    {
        DueDatePicker.SelectedDate = null;
        DueTimeBox.Text = string.Empty;
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var title = TitleBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            ValidationText.Text = "Please enter a task title.";
            ValidationText.Visibility = Visibility.Visible;
            TitleBox.Focus();
            return;
        }

        TimeOnly? dueTime = null;
        var timeRaw = DueTimeBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(timeRaw))
        {
            if (TimeOnly.TryParse(timeRaw, out var parsed))
            {
                dueTime = parsed;
            }
            else
            {
                ValidationText.Text = "Invalid time format. Use HH:mm (for example, 14:30).";
                ValidationText.Visibility = Visibility.Visible;
                DueTimeBox.Focus();
                return;
            }
        }

        var catKey = (CategoryCombo.SelectedItem as ComboOption)?.Key;
        var entryId = (LinkedEntryCombo.SelectedItem as ComboOption)?.Key;
        string? boardId = null;
        if (!string.IsNullOrWhiteSpace(entryId) && _entryMap.TryGetValue(entryId, out var linked))
        {
            boardId = linked.BoardId;
        }

        var isDone = CompletedCheck.IsChecked == true;
        var priority = (TaskPriority)int.Parse((PriorityCombo.SelectedItem as ComboOption)?.Key ?? "1");

        ResultTask = new TaskItem
        {
            Id = _original.Id,
            Title = title,
            TaskType = (TypeCombo.SelectedItem as ComboOption)?.Key ?? "Task",
            CategoryKey = string.IsNullOrWhiteSpace(catKey) ? null : catKey,
            BoardId = boardId,
            ScheduleEntryId = string.IsNullOrWhiteSpace(entryId) ? null : entryId,
            DueDate = DueDatePicker.SelectedDate.HasValue ? DateOnly.FromDateTime(DueDatePicker.SelectedDate.Value) : null,
            DueTime = dueTime,
            Priority = priority,
            Status = isDone ? TaskItemStatus.Completed : TaskItemStatus.Pending,
            Notes = NotesBox.Text.Trim(),
            CreatedAtUtc = _original.CreatedAtUtc,
            CompletedAtUtc = isDone ? (_original.CompletedAtUtc ?? DateTime.UtcNow) : null
        };

        DialogResult = true;
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        DeleteRequested = true;
        DialogResult = true;
    }
}
