using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using TableNTaskWidget.Services;
using TableNTaskWidget.ViewModels;

namespace TableNTaskWidget.Controls;

public partial class TaskReminderPanel : System.Windows.Controls.UserControl
{
    private List<TaskItem> _allTasks = [];
    private List<CategoryDefinition> _categories = [];
    private List<TaskTypeDefinition> _taskTypes = [];
    private List<ScheduleEntry> _allEntries = [];
    private Dictionary<string, ScheduleEntry> _entriesById = new(StringComparer.OrdinalIgnoreCase);
    private bool _suppressEvents;

    public event Action<TaskItem>? QuickTaskAdded;
    public event Action<string, bool>? TaskCompletionToggled;
    public event Action<TaskItem>? EditTaskRequested;
    public event Action<TaskItem>? DeleteTaskRequested;
    public event Action<bool>? HideCompletedChangedRequested;

    public TaskReminderPanel()
    {
        InitializeComponent();
    }

    public void FocusQuickAdd()
    {
        QuickTitleBox.Focus();
        Keyboard.Focus(QuickTitleBox);
    }

    public void SetHideCompleted(bool hide)
    {
        _suppressEvents = true;
        HideCompletedCheck.IsChecked = hide;
        _suppressEvents = false;
    }

    public void Render(
        IReadOnlyList<TaskItem> allTasks,
        IReadOnlyList<CategoryDefinition> categories,
        IReadOnlyList<TaskTypeDefinition> taskTypes,
        IReadOnlyList<ScheduleEntry> allEntries,
        DateTime localNow)
    {
        _allTasks = allTasks.ToList();
        _categories = categories.ToList();
        _taskTypes = taskTypes.ToList();
        _allEntries = allEntries.ToList();
        _entriesById = allEntries.ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);

        PopulateDropdowns();
        UpdateQuickLinkedBlockSelector();
        ApplyFiltersAndBind(localNow);
    }

    public void SelectTaskById(string taskId)
    {
        foreach (var item in TasksListBox.Items)
        {
            if (item is TaskRowViewModel vm && vm.Task.Id == taskId)
            {
                TasksListBox.SelectedItem = vm;
                TasksListBox.ScrollIntoView(vm);
                break;
            }
        }
    }

    private void PopulateDropdowns()
    {
        _suppressEvents = true;

        var selectedQuickCat = (QuickCategoryCombo.SelectedItem as ComboOption)?.Key ?? string.Empty;
        var quickCats = new List<ComboOption> { new() { Key = "", Label = "No group" } };
        quickCats.AddRange(_categories.Select(c => new ComboOption { Key = c.Key, Label = c.Name }));
        QuickCategoryCombo.ItemsSource = quickCats;
        QuickCategoryCombo.SelectedItem = quickCats.FirstOrDefault(o => o.Key == selectedQuickCat) ?? quickCats[0];

        var selectedType = (QuickTypeCombo.SelectedItem as ComboOption)?.Key ?? (_taskTypes.FirstOrDefault()?.Name ?? "Task");
        var types = _taskTypes.Select(t => new ComboOption { Key = t.Name, Label = t.Name }).ToList();
        if (types.Count == 0) types.Add(new ComboOption { Key = "Task", Label = "Task" });
        QuickTypeCombo.ItemsSource = types;
        QuickTypeCombo.SelectedItem = types.FirstOrDefault(o => o.Key == selectedType) ?? types[0];

        var selectedFilterCat = (FilterCategoryCombo.SelectedItem as ComboOption)?.Key ?? string.Empty;
        var filterCats = new List<ComboOption> { new() { Key = "", Label = "All groups" } };
        filterCats.AddRange(_categories.Select(c => new ComboOption { Key = c.Key, Label = c.Name }));
        FilterCategoryCombo.ItemsSource = filterCats;
        FilterCategoryCombo.SelectedItem = filterCats.FirstOrDefault(o => o.Key == selectedFilterCat) ?? filterCats[0];

        _suppressEvents = false;
    }

    private void UpdateQuickLinkedBlockSelector()
    {
        if (QuickLinkedBlockBar is null || QuickLinkedBlockCombo is null || QuickCategoryCombo is null)
            return;

        var selectedCatKey = (QuickCategoryCombo.SelectedItem as ComboOption)?.Key ?? string.Empty;
        if (string.IsNullOrWhiteSpace(selectedCatKey))
        {
            QuickLinkedBlockBar.Visibility = Visibility.Collapsed;
            QuickLinkedBlockCombo.ItemsSource = null;
            return;
        }

        var matchingEntries = _allEntries
            .Where(e => string.Equals(e.CategoryKey, selectedCatKey, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => SlotSelectionMerger.DaySortOrder(e.DayOfWeek))
            .ThenBy(e => e.StartSlotIndex)
            .ToList();

        if (matchingEntries.Count == 0)
        {
            QuickLinkedBlockBar.Visibility = Visibility.Collapsed;
            QuickLinkedBlockCombo.ItemsSource = null;
            return;
        }

        var catName = _categories.FirstOrDefault(c => string.Equals(c.Key, selectedCatKey, StringComparison.OrdinalIgnoreCase))?.Name ?? selectedCatKey;
        QuickLinkedBlockLabel.Text = $"{catName} block:";

        var prevSelected = (QuickLinkedBlockCombo.SelectedItem as ComboOption)?.Key ?? string.Empty;
        var options = new List<ComboOption> { new() { Key = "", Label = "None (general)" } };
        foreach (var e in matchingEntries)
        {
            var slotRange = e.EndSlotIndex > e.StartSlotIndex ? $"{e.StartSlotIndex}–{e.EndSlotIndex}" : $"{e.StartSlotIndex}";
            options.Add(new ComboOption
            {
                Key = e.Id,
                Label = $"{e.Title} ({SlotSelectionMerger.ShortDayName(e.DayOfWeek)} · {slotRange})"
            });
        }

        QuickLinkedBlockCombo.ItemsSource = options;
        QuickLinkedBlockCombo.SelectedItem = options.FirstOrDefault(o => o.Key == prevSelected) ?? options[0];
        QuickLinkedBlockBar.Visibility = Visibility.Visible;
    }

    private void ApplyFiltersAndBind(DateTime localNow)
    {
        if (CountAll is null || CountOverdue is null || CountDueSoon is null || TasksListBox is null || FilterCategoryCombo is null || HideCompletedCheck is null)
            return;

        var overdueCount = _allTasks.Count(t => TaskQueryEngine.ClassifyUrgency(t, localNow) == TaskUrgency.Overdue);
        var dueSoonCount = _allTasks.Count(t =>
        {
            var u = TaskQueryEngine.ClassifyUrgency(t, localNow);
            return u is TaskUrgency.DueToday or TaskUrgency.DueSoon;
        });

        CountAll.Text = _allTasks.Count > 0 ? _allTasks.Count.ToString() : string.Empty;
        CountOverdue.Text = overdueCount > 0 ? overdueCount.ToString() : string.Empty;
        CountDueSoon.Text = dueSoonCount > 0 ? dueSoonCount.ToString() : string.Empty;

        var filter = new TaskFilterState
        {
            UrgencyFilter = GetSelectedUrgency(),
            CategoryKey = (FilterCategoryCombo.SelectedItem as ComboOption)?.Key,
            HideCompleted = HideCompletedCheck.IsChecked == true
        };

        if (string.IsNullOrWhiteSpace(filter.CategoryKey)) filter.CategoryKey = null;

        var filtered = TaskQueryEngine.Query(_allTasks, filter, localNow);
        var catMap = _categories.ToDictionary(c => c.Key, StringComparer.OrdinalIgnoreCase);
        var typeMap = _taskTypes.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);

        var rows = filtered.Select(t =>
        {
            var urgency = TaskQueryEngine.ClassifyUrgency(t, localNow);
            var isDone = t.Status == TaskItemStatus.Completed;
            var hasCat = !string.IsNullOrWhiteSpace(t.CategoryKey) && catMap.TryGetValue(t.CategoryKey!, out _);
            var cat = hasCat ? catMap[t.CategoryKey!] : null;
            var typeDef = typeMap.TryGetValue(t.TaskType, out var td) ? td : null;
            var hasEntry = !string.IsNullOrWhiteSpace(t.ScheduleEntryId) && _entriesById.TryGetValue(t.ScheduleEntryId!, out _);
            var entry = hasEntry ? _entriesById[t.ScheduleEntryId!] : null;

            return new TaskRowViewModel
            {
                Task = t,
                Title = t.Title,
                TaskType = t.TaskType,
                TaskTypeBrush = ThemeManager.CreateBrushFromHex(typeDef?.ColorHex ?? "#2D5A6B"),
                TaskTypeTextBrush = ThemeManager.CreateBrushFromHex(typeDef?.TextColorHex ?? "#FAF5EB"),
                HasCategory = cat is not null,
                CategoryName = cat?.Name ?? string.Empty,
                CategoryBrush = ThemeManager.CreateBrushFromHex(cat?.ColorHex ?? "#5C5347"),
                CategoryTextBrush = ThemeManager.CreateBrushFromHex(cat?.TextColorHex ?? "#FAF5EB"),
                HasLinkedEntry = entry is not null,
                LinkedEntryLabel = entry?.Title ?? string.Empty,
                IsHighPriority = t.Priority == TaskPriority.High && !isDone,
                IsCompleted = isDone,
                IsOverdue = urgency == TaskUrgency.Overdue,
                IsDueTodayOrSoon = urgency is TaskUrgency.DueToday or TaskUrgency.DueSoon,
                DeadlineText = TaskQueryEngine.FormatRelativeDeadline(t, localNow),
                TitleDecorations = isDone ? TextDecorations.Strikethrough : null,
                StatusBrushKey = urgency == TaskUrgency.Overdue ? "OverdueTextBrush" : "InkMutedBrush"
            };
        }).ToList();

        TasksListBox.ItemsSource = rows;

        if (rows.Count == 0)
        {
            EmptyStatePanel.Visibility = Visibility.Visible;
            if (_allTasks.Count == 0)
            {
                EmptyTitleText.Text = "No tasks yet";
                EmptyDescText.Text = "Type a task in the bar above and press Enter to track its deadline.";
                ResetFilterButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                EmptyTitleText.Text = "No tasks match the current filter";
                EmptyDescText.Text = "Try switching filter chips or showing completed tasks.";
                ResetFilterButton.Visibility = Visibility.Visible;
            }
        }
        else
        {
            EmptyStatePanel.Visibility = Visibility.Collapsed;
        }
    }

    private TaskUrgencyFilter GetSelectedUrgency()
    {
        if (ChipOverdue.IsChecked == true) return TaskUrgencyFilter.Overdue;
        if (ChipDueSoon.IsChecked == true) return TaskUrgencyFilter.DueSoon;
        if (ChipPending.IsChecked == true) return TaskUrgencyFilter.Pending;
        if (ChipCompleted.IsChecked == true) return TaskUrgencyFilter.Completed;
        return TaskUrgencyFilter.All;
    }

    private void QuickAddSubmit()
    {
        var title = QuickTitleBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            QuickTitleBox.Focus();
            return;
        }

        if (!TimeInputParser.TryParseFlexibleTime(QuickDueTimeBox.Text, out var dueTime, out var formattedTime))
        {
            QuickErrorText.Text = "Invalid time. Use HHmm (e.g. 1430) or HH:mm, or leave empty.";
            QuickErrorText.Visibility = Visibility.Visible;
            QuickDueTimeBox.Focus();
            return;
        }

        QuickErrorText.Visibility = Visibility.Collapsed;
        if (dueTime.HasValue)
        {
            QuickDueTimeBox.Text = formattedTime;
        }

        var catKey = (QuickCategoryCombo.SelectedItem as ComboOption)?.Key;
        var typeName = (QuickTypeCombo.SelectedItem as ComboOption)?.Key ?? "Task";
        DateOnly? dueDate = QuickDueDatePicker.SelectedDate.HasValue
            ? DateOnly.FromDateTime(QuickDueDatePicker.SelectedDate.Value)
            : (dueTime.HasValue ? DateOnly.FromDateTime(DateTime.Now) : null);

        string? entryId = null;
        string? boardId = null;
        if (QuickLinkedBlockBar.Visibility == Visibility.Visible)
        {
            var selectedEntryKey = (QuickLinkedBlockCombo.SelectedItem as ComboOption)?.Key;
            if (!string.IsNullOrWhiteSpace(selectedEntryKey) && _entriesById.TryGetValue(selectedEntryKey, out var linked))
            {
                entryId = linked.Id;
                boardId = linked.BoardId;
            }
        }

        var task = new TaskItem
        {
            Title = title,
            CategoryKey = string.IsNullOrWhiteSpace(catKey) ? null : catKey,
            BoardId = boardId,
            ScheduleEntryId = entryId,
            TaskType = typeName,
            DueDate = dueDate,
            DueTime = dueTime,
            Priority = TaskPriority.Normal,
            Status = TaskItemStatus.Pending,
            CreatedAtUtc = DateTime.UtcNow
        };

        QuickTitleBox.Text = string.Empty;
        QuickDueDatePicker.SelectedDate = null;
        QuickDueTimeBox.Text = string.Empty;
        if (QuickLinkedBlockCombo.Items.Count > 0) QuickLinkedBlockCombo.SelectedIndex = 0;
        QuickTaskAdded?.Invoke(task);
    }

    private void QuickAddButton_Click(object sender, RoutedEventArgs e) => QuickAddSubmit();

    private void QuickTitleBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            QuickAddSubmit();
            e.Handled = true;
        }
    }

    private void QuickDueTimeBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            QuickAddSubmit();
            e.Handled = true;
        }
    }

    private void QuickDueTimeBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(QuickDueTimeBox.Text))
        {
            QuickErrorText.Visibility = Visibility.Collapsed;
            return;
        }

        if (TimeInputParser.TryParseFlexibleTime(QuickDueTimeBox.Text, out var parsed, out var formatted))
        {
            if (parsed.HasValue) QuickDueTimeBox.Text = formatted;
            QuickErrorText.Visibility = Visibility.Collapsed;
        }
        else
        {
            QuickErrorText.Text = "Invalid time. Use HHmm (e.g. 1430) or HH:mm.";
            QuickErrorText.Visibility = Visibility.Visible;
        }
    }

    private void QuickTitleBox_TextChanged(object sender, TextChangedEventArgs e) =>
        QuickTitlePlaceholder.Visibility = string.IsNullOrEmpty(QuickTitleBox.Text) ? Visibility.Visible : Visibility.Collapsed;

    private void QuickDueTimeBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        QuickDueTimePlaceholder.Visibility = string.IsNullOrEmpty(QuickDueTimeBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (QuickErrorText.Visibility == Visibility.Visible) QuickErrorText.Visibility = Visibility.Collapsed;
    }

    private void QuickCategoryCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        UpdateQuickLinkedBlockSelector();
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents || CountAll is null || TasksListBox is null) return;
        ApplyFiltersAndBind(DateTime.Now);
    }

    private void HideCompletedChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents || CountAll is null || TasksListBox is null) return;
        HideCompletedChangedRequested?.Invoke(HideCompletedCheck.IsChecked == true);
        ApplyFiltersAndBind(DateTime.Now);
    }

    private void ResetFilters_Click(object sender, RoutedEventArgs e)
    {
        _suppressEvents = true;
        ChipAll.IsChecked = true;
        FilterCategoryCombo.SelectedIndex = 0;
        HideCompletedCheck.IsChecked = false;
        _suppressEvents = false;
        HideCompletedChangedRequested?.Invoke(false);
        ApplyFiltersAndBind(DateTime.Now);
    }

    private void TaskCheckbox_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.CheckBox { DataContext: TaskRowViewModel vm })
        {
            TaskCompletionToggled?.Invoke(vm.Task.Id, !vm.IsCompleted);
        }
    }

    private void EditTaskButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TaskRowViewModel vm })
        {
            EditTaskRequested?.Invoke(vm.Task);
        }
    }

    private void DeleteTaskButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TaskRowViewModel vm })
        {
            DeleteTaskRequested?.Invoke(vm.Task);
        }
    }

    private void TasksListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (TasksListBox.SelectedItem is TaskRowViewModel vm)
        {
            EditTaskRequested?.Invoke(vm.Task);
        }
    }
}
