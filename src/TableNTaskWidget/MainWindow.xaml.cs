using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using TableNTaskWidget.Services;
using TableNTaskWidget.ViewModels;
using TableNTaskWidget.Views;

namespace TableNTaskWidget;

public partial class MainWindow : Window
{
    private readonly App _app;
    private readonly DesktopPinService _pinService;
    private readonly DispatcherTimer _clockTimer;
    private bool _suppressBoardEvents;
    private bool _isTodayMode;
    private bool _allowClose;
    private ScheduleBoard? _activeBoard;

    public void AllowCloseForExit() => _allowClose = true;

    public MainWindow(App app)
    {
        InitializeComponent();
        _app = app;
        _pinService = new DesktopPinService(this);

        _clockTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(1)
        };
        _clockTimer.Tick += (_, _) =>
        {
            ApplyDueScheduledUpdates();
            RefreshAll();
        };

        // Restore window state
        var cfg = _app.Config;
        _isTodayMode = string.Equals(cfg.ViewMode, "Today", StringComparison.OrdinalIgnoreCase);
        Left = cfg.WindowLeft;
        Top = cfg.WindowTop;
        Width = _isTodayMode ? cfg.TodayModeWidth : cfg.WeekModeWidth;
        Height = cfg.WindowHeight;
        ApplySplitRatio(cfg.TimetableSplitRatio);

        // Wire child controls
        TimetableControl.CellsSelectedForFill += OnCellsSelectedForFill;
        TimetableControl.EntryClicked += OnEntryClicked;
        TimetableControl.AddLinkedTaskRequested += OnAddLinkedTaskRequested;
        TimetableControl.DuplicateEntryRequested += OnDuplicateEntryRequested;
        TimetableControl.DeleteEntryRequested += OnDeleteEntryRequested;

        TaskPanel.QuickTaskAdded += OnQuickTaskAdded;
        TaskPanel.TaskCompletionToggled += OnTaskCompletionToggled;
        TaskPanel.EditTaskRequested += OnEditTaskRequested;
        TaskPanel.DeleteTaskRequested += OnDeleteTaskRequested;
        TaskPanel.HideCompletedChangedRequested += OnHideCompletedChanged;
        TaskPanel.SetHideCompleted(cfg.HideCompletedTasks);

        _app.ThemeManager.ThemeChanged += _ => RefreshAll();

        SourceInitialized += (_, _) =>
        {
            _pinService.Initialize(!string.Equals(_app.Config.PinMode, "NormalFloating", StringComparison.OrdinalIgnoreCase));
            _pinService.ClampToVirtualScreen();
        };

        Loaded += (_, _) =>
        {
            ApplyDueScheduledUpdates();
            UpdateChromeToggles();
            LoadBoardsAndSelectActive();
            RefreshAll();
            _clockTimer.Start();
        };

        Closing += (_, e) =>
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                SaveWindowBounds();
                Hide();
            }
        };
    }

    public void ShowFromTray() => _pinService.BringTemporarilyToFront();

    public void FocusQuickAddTask()
    {
        ShowFromTray();
        TaskPanel.FocusQuickAdd();
    }

    public void ApplyPresetQuick(string presetKey)
    {
        if (_activeBoard is null) return;
        if (_app.Repository.ApplyPresetToBoard(_activeBoard.Id, presetKey))
        {
            _activeBoard = _app.Repository.GetBoard(_activeBoard.Id);
            RefreshAll();
        }
    }

    public void ToggleQuietMode()
    {
        _app.Config.QuietMode = !_app.Config.QuietMode;
        _app.ConfigService.SaveConfig(_app.Config);
        UpdateChromeToggles();
        RefreshStatusBar(DateTime.Now);
    }

    public void ToggleLockPosition()
    {
        _app.Config.LockPosition = !_app.Config.LockPosition;
        _app.ConfigService.SaveConfig(_app.Config);
        UpdateChromeToggles();
    }

    public void TogglePinMode()
    {
        var currentlyPinned = !string.Equals(_app.Config.PinMode, "NormalFloating", StringComparison.OrdinalIgnoreCase);
        _app.Config.PinMode = currentlyPinned ? "NormalFloating" : "DesktopPinned";
        _app.ConfigService.SaveConfig(_app.Config);
        _pinService.ApplyPinMode(!currentlyPinned);
        UpdateChromeToggles();
    }

    public void OpenSettings()
    {
        ShowFromTray();
        var win = new SettingsWindow(_app) { Owner = this };
        win.ShowDialog();
        if (win.ExitRequested)
        {
            _app.ExitCleanly();
            return;
        }
        if (win.SettingsChanged)
        {
            _pinService.ApplyPinMode(!string.Equals(_app.Config.PinMode, "NormalFloating", StringComparison.OrdinalIgnoreCase));
            UpdateChromeToggles();
            LoadBoardsAndSelectActive();
            RefreshAll();
        }
    }

    public void OpenFromNotification(string source, string key)
    {
        ShowFromTray();
        if (string.Equals(source, "schedule", StringComparison.OrdinalIgnoreCase))
        {
            TimetableControl.HighlightEntry(key);
            RefreshAll();
        }
        else if (string.Equals(source, "task", StringComparison.OrdinalIgnoreCase))
        {
            TaskPanel.SelectTaskById(key);
        }
    }

    public void SaveWindowBounds()
    {
        var cfg = _app.Config;
        cfg.WindowLeft = Left;
        cfg.WindowTop = Top;
        cfg.WindowHeight = Height;
        cfg.WindowWidth = Width;
        if (_isTodayMode) cfg.TodayModeWidth = Width;
        else cfg.WeekModeWidth = Width;
        cfg.ViewMode = _isTodayMode ? "Today" : "Week";
        cfg.TimetableSplitRatio = ComputeCurrentSplitRatio();
        _app.ConfigService.SaveConfig(cfg);
    }

    private void ApplySplitRatio(double ratio)
    {
        var r = Math.Clamp(ratio, 0.25, 0.80);
        TimetableRow.Height = new GridLength(r * 100, GridUnitType.Star);
        TasksRow.Height = new GridLength((1 - r) * 100, GridUnitType.Star);
    }

    private double ComputeCurrentSplitRatio()
    {
        var top = TimetableRow.ActualHeight;
        var bottom = TasksRow.ActualHeight;
        var total = top + bottom;
        return total > 20 ? Math.Clamp(top / total, 0.25, 0.80) : _app.Config.TimetableSplitRatio;
    }

    private void LoadBoardsAndSelectActive()
    {
        _suppressBoardEvents = true;
        var boards = _app.Repository.GetBoards();
        var options = boards.Select(b => new ComboOption { Key = b.Id, Label = b.Name }).ToList();
        BoardCombo.ItemsSource = options;

        var target = boards.FirstOrDefault(b => string.Equals(b.Id, _app.Config.ActiveBoardId, StringComparison.OrdinalIgnoreCase))
                     ?? boards.FirstOrDefault();

        _activeBoard = target;
        if (target is not null)
        {
            _app.Config.ActiveBoardId = target.Id;
            BoardCombo.SelectedItem = options.FirstOrDefault(o => o.Key == target.Id);
        }
        _suppressBoardEvents = false;
    }

    private void RefreshAll()
    {
        if (_activeBoard is null)
        {
            LoadBoardsAndSelectActive();
            if (_activeBoard is null) return;
        }

        _activeBoard = _app.Repository.GetBoard(_activeBoard.Id) ?? _app.Repository.GetBoards().First();
        var slots = _app.Repository.GetBoardTimeSlots(_activeBoard.Id);
        var entries = _app.Repository.GetEntriesForBoard(_activeBoard.Id);
        var allEntries = _app.Repository.GetAllEntries();
        var categories = _app.Repository.GetCategories();
        var taskTypes = _app.Repository.GetTaskTypes();
        var tasks = _app.Repository.GetAllTasks();
        var now = DateTime.Now;

        // Linked pending task counts per schedule entry
        var linkedCounts = tasks
            .Where(t => t.Status == TaskItemStatus.Pending && !string.IsNullOrWhiteSpace(t.ScheduleEntryId))
            .GroupBy(t => t.ScheduleEntryId!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        TimetableControl.Render(_activeBoard, slots, entries, categories, linkedCounts, _isTodayMode, now);
        TaskPanel.Render(tasks, categories, taskTypes, allEntries, now);

        var activePreset = _app.Repository.GetAllPresets()
            .FirstOrDefault(p => string.Equals(p.Key, _activeBoard.ActivePresetKey, StringComparison.OrdinalIgnoreCase));
        PresetButtonText.Text = activePreset?.Name ?? "Presets";
        TrimToggleButton.IsChecked = _activeBoard.HideUnusedEdgeSlots;

        var pendingUpdates = _app.Repository.GetScheduledUpdates(_activeBoard.Id, includeApplied: false).Count;
        ScheduleUpdateButtonText.Text = pendingUpdates > 0 ? $"Schedule ({pendingUpdates})" : "Schedule";

        RefreshStatusBar(now, slots, entries, tasks);
    }

    private void RefreshStatusBar(DateTime now)
    {
        if (_activeBoard is null) return;
        RefreshStatusBar(
            now,
            _app.Repository.GetBoardTimeSlots(_activeBoard.Id),
            _app.Repository.GetEntriesForBoard(_activeBoard.Id),
            _app.Repository.GetAllTasks());
    }

    private void RefreshStatusBar(
        DateTime now,
        IReadOnlyList<TimeSlotDefinition> slots,
        IReadOnlyList<ScheduleEntry> boardEntries,
        IReadOnlyList<TaskItem> tasks)
    {
        var todayEntries = boardEntries.Where(e => e.DayOfWeek == now.DayOfWeek).ToList();
        var clock = ScheduleClockEngine.Evaluate(now, slots, todayEntries);

        if (clock.CurrentEntry is not null && clock.TimeRemainingInCurrent.HasValue)
        {
            StatusLeftText.Text = $"Now: {clock.CurrentEntry.Title} ({ScheduleClockEngine.FormatCountdown(clock.TimeRemainingInCurrent.Value)} left)";
        }
        else if (clock.CurrentSlot is not null && clock.TimeRemainingInCurrent.HasValue)
        {
            var slotName = clock.CurrentSlot.IsBreak ? clock.CurrentSlot.Label : $"Slot {clock.CurrentSlot.Label}";
            StatusLeftText.Text = $"Now: {slotName} ({clock.CurrentSlot.TimeRangeText}) · {ScheduleClockEngine.FormatCountdown(clock.TimeRemainingInCurrent.Value)} left";
        }
        else if (clock.NextEntry is not null && clock.NextSlot is not null && clock.TimeUntilNext.HasValue)
        {
            StatusLeftText.Text = $"Next: {clock.NextEntry.Title} at {clock.NextSlot.StartTime:HH\\:mm} (in {ScheduleClockEngine.FormatCountdown(clock.TimeUntilNext.Value)})";
        }
        else
        {
            StatusLeftText.Text = "No active or upcoming blocks today";
        }

        var openCount = tasks.Count(t => t.Status == TaskItemStatus.Pending);
        var overdueCount = tasks.Count(t => TaskQueryEngine.ClassifyUrgency(t, now) == TaskUrgency.Overdue);

        TitleMetaText.Text = clock.NextEntry is not null && clock.NextSlot is not null && clock.TimeUntilNext.HasValue
            ? $"Next: {clock.NextSlot.StartTime:HH\\:mm} ({ScheduleClockEngine.FormatCountdown(clock.TimeUntilNext.Value)})"
            : overdueCount > 0
                ? $"{overdueCount} overdue"
                : string.Empty;

        var rightParts = new List<string>();
        if (_app.Config.QuietMode) rightParts.Add("Muted");
        rightParts.Add($"{openCount} open");
        if (overdueCount > 0) rightParts.Add($"{overdueCount} overdue");
        StatusRightText.Text = string.Join(" · ", rightParts);

        _app.TrayService.UpdateTooltip(openCount, overdueCount);
    }

    private void UpdateChromeToggles()
    {
        var locked = _app.Config.LockPosition;
        var quiet = _app.Config.QuietMode;
        var pinned = !string.Equals(_app.Config.PinMode, "NormalFloating", StringComparison.OrdinalIgnoreCase);

        TodayModeToggle.IsChecked = _isTodayMode;
        QuietModeToggle.IsChecked = quiet;
        PinToggle.IsChecked = pinned;
        LockToggle.IsChecked = locked;
        LockToggle.ToolTip = locked ? "Unlock position and size" : "Lock position and size";
        LockIconPath.Data = (Geometry)FindResource(locked ? "IconLockGeo" : "IconUnlockGeo");
        QuietIconPath.Data = (Geometry)FindResource(quiet ? "IconBellOffGeo" : "IconBellGeo");
        ResizeMode = locked ? ResizeMode.NoResize : ResizeMode.CanResizeWithGrip;
        if (System.Windows.Shell.WindowChrome.GetWindowChrome(this) is { } chrome)
        {
            chrome.ResizeBorderThickness = locked ? new Thickness(0) : new Thickness(5);
        }
        _app.TrayService.UpdateStates(locked, quiet);
    }

    // ---- Timetable Events ----

    private void OnCellsSelectedForFill(IReadOnlyList<MergedSlotSpan> spans)
    {
        if (_activeBoard is null || spans.Count == 0) return;

        var categories = _app.Repository.GetCategories();
        var slots = _app.Repository.GetBoardTimeSlots(_activeBoard.Id);
        var neighbors = TimetableControl.GetNeighborColorsForSpans(spans);
        var dlg = new BlockEditorWindow(categories, slots, _activeBoard.ActiveDays, existingEntry: null, selectedSpans: spans, neighborColors: neighbors)
        {
            Owner = this
        };

        if (dlg.ShowDialog() == true && dlg.ResultEntry is not null)
        {
            _app.Repository.SaveMergedEntries(_activeBoard.Id, spans, dlg.ResultEntry, replaceOverlaps: true);
            TimetableControl.ClearSelection();
            RefreshAll();
        }
        else
        {
            TimetableControl.ClearSelection();
        }
    }

    private void OnEntryClicked(ScheduleEntry entry)
    {
        if (_activeBoard is null) return;
        var categories = _app.Repository.GetCategories();
        var slots = _app.Repository.GetBoardTimeSlots(_activeBoard.Id);
        var neighbors = TimetableControl.GetNeighborColorsForEntry(entry);
        var dlg = new BlockEditorWindow(categories, slots, _activeBoard.ActiveDays, existingEntry: entry, neighborColors: neighbors)
        {
            Owner = this
        };

        if (dlg.ShowDialog() != true) return;

        if (dlg.DeleteRequested)
        {
            _app.Repository.DeleteEntry(entry.Id);
            RefreshAll();
        }
        else if (dlg.AddLinkedTaskRequested)
        {
            OnAddLinkedTaskRequested(entry);
        }
        else if (dlg.ResultEntry is not null)
        {
            _app.Repository.UpsertEntry(dlg.ResultEntry);
            RefreshAll();
        }
    }

    private void OnAddLinkedTaskRequested(ScheduleEntry entry)
    {
        var task = new TaskItem
        {
            TaskType = _app.Repository.GetTaskTypes().FirstOrDefault()?.Name ?? "Task",
            CategoryKey = entry.CategoryKey,
            BoardId = entry.BoardId,
            ScheduleEntryId = entry.Id,
            Priority = TaskPriority.Normal,
            Status = TaskItemStatus.Pending,
            CreatedAtUtc = DateTime.UtcNow
        };
        var dlg = new TaskEditorWindow(
            task,
            _app.Repository.GetCategories(),
            _app.Repository.GetTaskTypes(),
            _app.Repository.GetAllEntries(),
            _app.Repository.GetBoards(),
            isNew: true)
        {
            Owner = this
        };

        if (dlg.ShowDialog() == true && dlg.ResultTask is not null)
        {
            _app.Repository.UpsertTask(dlg.ResultTask);
            RefreshAll();
        }
    }

    private void OnDuplicateEntryRequested(ScheduleEntry entry)
    {
        var clone = entry.Clone();
        clone.Id = string.Empty;
        clone.Title = $"{entry.Title} (copy)";
        _app.Repository.UpsertEntry(clone);
        RefreshAll();
    }

    private void OnDeleteEntryRequested(ScheduleEntry entry)
    {
        _app.Repository.DeleteEntry(entry.Id);
        RefreshAll();
    }

    // ---- Task Events ----

    private void OnQuickTaskAdded(TaskItem task)
    {
        _app.Repository.UpsertTask(task);
        RefreshAll();
    }

    private void OnTaskCompletionToggled(string taskId, bool completed)
    {
        _app.Repository.SetTaskCompleted(taskId, completed);
        RefreshAll();
    }

    private void OnEditTaskRequested(TaskItem task)
    {
        var dlg = new TaskEditorWindow(
            task,
            _app.Repository.GetCategories(),
            _app.Repository.GetTaskTypes(),
            _app.Repository.GetAllEntries(),
            _app.Repository.GetBoards(),
            isNew: false)
        {
            Owner = this
        };

        if (dlg.ShowDialog() != true) return;
        if (dlg.DeleteRequested)
        {
            _app.Repository.DeleteTask(task.Id);
        }
        else if (dlg.ResultTask is not null)
        {
            _app.Repository.UpsertTask(dlg.ResultTask);
        }
        RefreshAll();
    }

    private void OnDeleteTaskRequested(TaskItem task)
    {
        _app.Repository.DeleteTask(task.Id);
        RefreshAll();
    }

    private void OnHideCompletedChanged(bool hide)
    {
        _app.Config.HideCompletedTasks = hide;
        _app.ConfigService.SaveConfig(_app.Config);
    }

    // ---- Toolbar & Title Bar Actions ----

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        if (_app.Config.LockPosition) return;
        try
        {
            DragMove();
            SaveWindowBounds();
        }
        catch { }
    }

    private void BoardCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressBoardEvents) return;
        if (BoardCombo.SelectedItem is not ComboOption opt) return;
        _activeBoard = _app.Repository.GetBoard(opt.Key);
        _app.Config.ActiveBoardId = opt.Key;
        _app.ConfigService.SaveConfig(_app.Config);
        RefreshAll();
    }

    private void ApplyDueScheduledUpdates()
    {
        try
        {
            var applied = ScheduledUpdateEngine.ApplyDueUpdates(_app.Repository, DateOnly.FromDateTime(DateTime.Now));
            if (applied.Count == 0) return;

            if (_app.Config.NotificationsEnabled && !_app.Config.QuietMode)
            {
                foreach (var u in applied)
                {
                    var boardName = _app.Repository.GetBoard(u.BoardId)?.Name ?? "Schedule";
                    _app.NotificationService.ShowScheduleUpdateAppliedToast(boardName, u.Label);
                }
            }
        }
        catch (Exception ex)
        {
            _app.LogError("MainWindow.ApplyDueScheduledUpdates", ex);
        }
    }

    private void ScheduleUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeBoard is null) return;
        var dlg = new ScheduledUpdateWindow(_app.Repository, _activeBoard)
        {
            Owner = this
        };
        dlg.ShowDialog();
        if (dlg.ChangesSaved)
        {
            RefreshAll();
        }
    }

    private void PresetsMenuButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        var presets = _app.Repository.GetAllPresets();
        foreach (var preset in presets)
        {
            var item = new MenuItem
            {
                Header = preset.IsBuiltIn ? preset.Name : $"{preset.Name} (custom)",
                IsChecked = _activeBoard is not null && string.Equals(_activeBoard.ActivePresetKey, preset.Key, StringComparison.OrdinalIgnoreCase),
                ToolTip = preset.Description
            };
            var key = preset.Key;
            item.Click += (_, _) => ApplyPresetQuick(key);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var editItem = new MenuItem { Header = "Customize grid & boards..." };
        editItem.Click += (_, _) => EditGridButton_Click(sender, e);
        menu.Items.Add(editItem);

        PresetsMenuButton.ContextMenu = menu;
        menu.PlacementTarget = PresetsMenuButton;
        menu.IsOpen = true;
    }

    private void TrimToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeBoard is null) return;
        _activeBoard.HideUnusedEdgeSlots = TrimToggleButton.IsChecked == true;
        _app.Repository.UpsertBoard(_activeBoard);
        RefreshAll();
    }

    private void EditGridButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new GridCustomizerWindow(_app.Repository, _activeBoard?.Id ?? string.Empty)
        {
            Owner = this
        };
        dlg.ShowDialog();
        if (dlg.ChangesSaved)
        {
            _app.Config.ActiveBoardId = dlg.ActiveBoardId;
            _app.ConfigService.SaveConfig(_app.Config);
            LoadBoardsAndSelectActive();
            RefreshAll();
        }
    }

    private void TodayModeToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_isTodayMode)
        {
            _app.Config.TodayModeWidth = Width;
            _isTodayMode = false;
            Width = Math.Max(520, _app.Config.WeekModeWidth);
        }
        else
        {
            _app.Config.WeekModeWidth = Width;
            _isTodayMode = true;
            Width = Math.Clamp(_app.Config.TodayModeWidth, 380, 760);
        }
        SaveWindowBounds();
        UpdateChromeToggles();
        RefreshAll();
    }

    private void Splitter_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e) =>
        SaveWindowBounds();

    private void QuietModeToggle_Click(object sender, RoutedEventArgs e) => ToggleQuietMode();
    private void PinToggle_Click(object sender, RoutedEventArgs e) => TogglePinMode();
    private void LockButton_Click(object sender, RoutedEventArgs e) => ToggleLockPosition();
    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettings();
    private void HideButton_Click(object sender, RoutedEventArgs e) { SaveWindowBounds(); Hide(); }
    private void ExitButton_Click(object sender, RoutedEventArgs e) => _app.ExitCleanly();
}
