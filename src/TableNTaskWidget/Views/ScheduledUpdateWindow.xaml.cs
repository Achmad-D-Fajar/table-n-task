using System.Windows;
using TableNTaskWidget.Core.Data;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using TableNTaskWidget.ViewModels;

namespace TableNTaskWidget.Views;

public partial class ScheduledUpdateWindow : Window
{
    private readonly PlannerRepository _repo;
    private readonly ScheduleBoard _targetBoard;
    private readonly List<CategoryDefinition> _categories;
    private readonly List<SchedulePresetDefinition> _presets;

    private ScheduledBoardUpdate? _editingUpdate;
    private List<TimeSlotDefinition> _stagedSlots = [];
    private List<ScheduleEntry> _stagedEntries = [];
    private bool _suppressUiEvents;

    public bool ChangesSaved { get; private set; }

    public ScheduledUpdateWindow(PlannerRepository repo, ScheduleBoard targetBoard)
    {
        InitializeComponent();
        _repo = repo;
        _targetBoard = targetBoard;
        _categories = _repo.GetCategories();
        _presets = _repo.GetAllPresets();

        Title = $"Scheduled Table Update — {targetBoard.Name}";

        StagedGrid.ShowClockHighlight = false;
        StagedGrid.CellsSelectedForFill += OnStagedCellsSelected;
        StagedGrid.EntryClicked += OnStagedEntryClicked;
        StagedGrid.DuplicateEntryRequested += OnStagedDuplicateEntry;
        StagedGrid.DeleteEntryRequested += OnStagedDeleteEntry;

        PopulateStartDays();
        PopulatePresets();
        ReloadQueuedUpdates(selectId: null);
    }

    private void PopulateStartDays()
    {
        _suppressUiEvents = true;
        var items = new List<ComboOption>
        {
            new() { Key = "Mon", Label = "Mon next week" },
            new() { Key = "Tue", Label = "Tue next week" },
            new() { Key = "Wed", Label = "Wed next week" },
            new() { Key = "Thu", Label = "Thu next week" },
            new() { Key = "Fri", Label = "Fri next week" },
            new() { Key = "Sat", Label = "Sat next week" },
            new() { Key = "Sun", Label = "Sun next week" },
            new() { Key = "Custom", Label = "Custom date" }
        };
        StartDayCombo.ItemsSource = items;
        StartDayCombo.SelectedIndex = 0;
        _suppressUiEvents = false;
    }

    private void PopulatePresets()
    {
        _suppressUiEvents = true;
        var options = _presets.Select(p => new ComboOption
        {
            Key = p.Key,
            Label = p.IsBuiltIn ? p.Name : $"{p.Name} (custom)"
        }).ToList();
        PresetCombo.ItemsSource = options;
        PresetCombo.SelectedItem = options.FirstOrDefault(o => o.Key == _targetBoard.ActivePresetKey) ?? options.FirstOrDefault();
        _suppressUiEvents = false;
    }

    private void ReloadQueuedUpdates(string? selectId)
    {
        _suppressUiEvents = true;
        var updates = _repo.GetScheduledUpdates(_targetBoard.Id, includeApplied: false);
        var options = new List<ComboOption> { new() { Key = "", Label = "(Create new scheduled update)" } };
        options.AddRange(updates.Select(u =>
        {
            var presetName = _presets.FirstOrDefault(p => p.Key == u.PresetKey)?.ShortLabel ?? u.PresetKey;
            var scope = u.ReplaceEntries ? $"{u.Entries.Count} block(s)" : "times only";
            var title = string.IsNullOrWhiteSpace(u.Label) ? presetName : u.Label;
            return new ComboOption
            {
                Key = u.Id,
                Label = $"{u.EffectiveDate:ddd dd MMM yyyy} · {title} ({scope})"
            };
        }));
        QueuedUpdatesCombo.ItemsSource = options;
        var target = !string.IsNullOrWhiteSpace(selectId)
            ? options.FirstOrDefault(o => o.Key == selectId)
            : options[0];
        QueuedUpdatesCombo.SelectedItem = target ?? options[0];
        _suppressUiEvents = false;

        if (!string.IsNullOrWhiteSpace(selectId))
        {
            var match = updates.FirstOrDefault(u => u.Id == selectId);
            if (match is not null)
            {
                LoadUpdateIntoEditor(match);
                return;
            }
        }
        ResetToNewDraft();
    }

    private void ResetToNewDraft()
    {
        _suppressUiEvents = true;
        _editingUpdate = null;

        var defaultNextMon = ScheduledUpdateEngine.GetNextWeekDate(DateOnly.FromDateTime(DateTime.Now), DayOfWeek.Monday);
        StartDayCombo.SelectedIndex = 0;
        EffectiveDatePicker.SelectedDate = defaultNextMon.ToDateTime(TimeOnly.MinValue);
        LabelBox.Text = string.Empty;

        PresetCombo.SelectedItem = (PresetCombo.ItemsSource as List<ComboOption>)?
            .FirstOrDefault(o => o.Key == _targetBoard.ActivePresetKey)
            ?? (PresetCombo.ItemsSource as List<ComboOption>)?.FirstOrDefault();

        SetDayChecks(_targetBoard.ActiveDays);
        _stagedSlots = _repo.GetBoardTimeSlots(_targetBoard.Id).Select(s => s.Clone()).ToList();
        _stagedEntries = _repo.GetEntriesForBoard(_targetBoard.Id).Select(e => e.Clone()).ToList();
        ReplaceEntriesRadio.IsChecked = true;
        ApplyNowButton.IsEnabled = false;
        DeleteUpdateButton.IsEnabled = false;
        StatusText.Text = $"Defaults to Monday next week ({defaultNextMon:dd MMM yyyy}). Click or drag cells below to plan the new table.";
        _suppressUiEvents = false;

        UpdateModeButtons();
        RenderStagedGrid();
    }

    private void LoadUpdateIntoEditor(ScheduledBoardUpdate update)
    {
        _suppressUiEvents = true;
        _editingUpdate = update;

        EffectiveDatePicker.SelectedDate = update.EffectiveDate.ToDateTime(TimeOnly.MinValue);
        StartDayCombo.SelectedItem = (StartDayCombo.ItemsSource as List<ComboOption>)?
            .FirstOrDefault(o => o.Key == "Custom");
        LabelBox.Text = update.Label;

        PresetCombo.SelectedItem = (PresetCombo.ItemsSource as List<ComboOption>)?
            .FirstOrDefault(o => o.Key == update.PresetKey)
            ?? (PresetCombo.ItemsSource as List<ComboOption>)?.FirstOrDefault();

        SetDayChecks(update.ActiveDays);
        _stagedSlots = update.Slots.Select(s => s.Clone()).ToList();
        _stagedEntries = update.Entries.Select(e => e.Clone()).ToList();
        ReplaceEntriesRadio.IsChecked = update.ReplaceEntries;
        PresetOnlyRadio.IsChecked = !update.ReplaceEntries;
        ApplyNowButton.IsEnabled = true;
        DeleteUpdateButton.IsEnabled = true;
        StatusText.Text = $"Editing update scheduled for {update.EffectiveDate:ddd dd MMM yyyy}.";
        _suppressUiEvents = false;

        UpdateModeButtons();
        RenderStagedGrid();
    }

    private void SetDayChecks(List<DayOfWeek> days)
    {
        DayMon.IsChecked = days.Contains(DayOfWeek.Monday);
        DayTue.IsChecked = days.Contains(DayOfWeek.Tuesday);
        DayWed.IsChecked = days.Contains(DayOfWeek.Wednesday);
        DayThu.IsChecked = days.Contains(DayOfWeek.Thursday);
        DayFri.IsChecked = days.Contains(DayOfWeek.Friday);
        DaySat.IsChecked = days.Contains(DayOfWeek.Saturday);
        DaySun.IsChecked = days.Contains(DayOfWeek.Sunday);
    }

    private List<DayOfWeek> GetCheckedDays()
    {
        var list = new List<DayOfWeek>();
        if (DayMon.IsChecked == true) list.Add(DayOfWeek.Monday);
        if (DayTue.IsChecked == true) list.Add(DayOfWeek.Tuesday);
        if (DayWed.IsChecked == true) list.Add(DayOfWeek.Wednesday);
        if (DayThu.IsChecked == true) list.Add(DayOfWeek.Thursday);
        if (DayFri.IsChecked == true) list.Add(DayOfWeek.Friday);
        if (DaySat.IsChecked == true) list.Add(DayOfWeek.Saturday);
        if (DaySun.IsChecked == true) list.Add(DayOfWeek.Sunday);
        return list.Count > 0 ? list : [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
    }

    private void RenderStagedGrid()
    {
        var previewBoard = new ScheduleBoard
        {
            Id = _targetBoard.Id,
            Name = _targetBoard.Name,
            ActivePresetKey = (PresetCombo.SelectedItem as ComboOption)?.Key ?? _targetBoard.ActivePresetKey,
            ActiveDays = GetCheckedDays(),
            HideUnusedEdgeSlots = false
        };

        var displayedEntries = ReplaceEntriesRadio.IsChecked == true
            ? _stagedEntries
            : _repo.GetEntriesForBoard(_targetBoard.Id);

        StagedGrid.Render(
            previewBoard,
            _stagedSlots,
            displayedEntries,
            _categories,
            new Dictionary<string, int>(),
            isTodayMode: false,
            DateTime.Now);
    }

    private void UpdateModeButtons()
    {
        var replace = ReplaceEntriesRadio.IsChecked == true;
        CopyCurrentBlocksButton.IsEnabled = replace;
        ClearBlocksButton.IsEnabled = replace;
    }

    // ---- Staged Grid Editing ----

    private void OnStagedCellsSelected(IReadOnlyList<MergedSlotSpan> spans)
    {
        if (ReplaceEntriesRadio.IsChecked != true || spans.Count == 0)
        {
            StagedGrid.ClearSelection();
            return;
        }

        var neighbors = StagedGrid.GetNeighborColorsForSpans(spans);
        var dlg = new BlockEditorWindow(
            _categories,
            _stagedSlots,
            GetCheckedDays(),
            existingEntry: null,
            selectedSpans: spans,
            neighborColors: neighbors,
            allowLinkedTaskButton: false)
        {
            Owner = this
        };

        if (dlg.ShowDialog() == true && dlg.ResultEntry is not null)
        {
            foreach (var span in spans)
            {
                var overlaps = SlotSelectionMerger.FindOverlaps(span, _stagedEntries);
                foreach (var ov in overlaps) _stagedEntries.Remove(ov);

                _stagedEntries.Add(new ScheduleEntry
                {
                    Id = Guid.NewGuid().ToString("N")[..12],
                    BoardId = _targetBoard.Id,
                    DayOfWeek = span.Day,
                    StartSlotIndex = span.StartSlotIndex,
                    EndSlotIndex = span.EndSlotIndex,
                    Title = dlg.ResultEntry.Title,
                    Location = dlg.ResultEntry.Location,
                    Subtitle = dlg.ResultEntry.Subtitle,
                    CategoryKey = dlg.ResultEntry.CategoryKey,
                    ColorOverride = dlg.ResultEntry.ColorOverride
                });
            }
            StagedGrid.ClearSelection();
            RenderStagedGrid();
        }
        else
        {
            StagedGrid.ClearSelection();
        }
    }

    private void OnStagedEntryClicked(ScheduleEntry entry)
    {
        if (ReplaceEntriesRadio.IsChecked != true)
        {
            StatusText.Text = "Switch to \"Replace table blocks on that date\" to edit staged blocks.";
            return;
        }

        var neighbors = StagedGrid.GetNeighborColorsForEntry(entry);
        var dlg = new BlockEditorWindow(
            _categories,
            _stagedSlots,
            GetCheckedDays(),
            existingEntry: entry,
            neighborColors: neighbors,
            allowLinkedTaskButton: false)
        {
            Owner = this
        };

        if (dlg.ShowDialog() != true) return;

        if (dlg.DeleteRequested)
        {
            _stagedEntries.RemoveAll(e => e.Id == entry.Id);
        }
        else if (dlg.ResultEntry is not null)
        {
            _stagedEntries.RemoveAll(e => e.Id == entry.Id);
            _stagedEntries.Add(dlg.ResultEntry);
        }
        RenderStagedGrid();
    }

    private void OnStagedDuplicateEntry(ScheduleEntry entry)
    {
        if (ReplaceEntriesRadio.IsChecked != true) return;
        var clone = entry.Clone();
        clone.Id = Guid.NewGuid().ToString("N")[..12];
        clone.Title = $"{entry.Title} (copy)";
        _stagedEntries.Add(clone);
        RenderStagedGrid();
    }

    private void OnStagedDeleteEntry(ScheduleEntry entry)
    {
        if (ReplaceEntriesRadio.IsChecked != true) return;
        _stagedEntries.RemoveAll(e => e.Id == entry.Id);
        RenderStagedGrid();
    }

    // ---- Form Events ----

    private void QueuedUpdatesCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (QueuedUpdatesCombo.SelectedItem is not ComboOption opt || string.IsNullOrWhiteSpace(opt.Key))
        {
            ResetToNewDraft();
            return;
        }
        var found = _repo.GetScheduledUpdates(_targetBoard.Id, includeApplied: false)
            .FirstOrDefault(u => u.Id == opt.Key);
        if (found is not null) LoadUpdateIntoEditor(found);
    }

    private void StartDayCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || StartDayCombo.SelectedItem is not ComboOption opt || opt.Key == "Custom") return;
        if (!Enum.TryParse<DayOfWeek>(opt.Key, out var day)) return;

        _suppressUiEvents = true;
        var date = ScheduledUpdateEngine.GetNextWeekDate(DateOnly.FromDateTime(DateTime.Now), day);
        EffectiveDatePicker.SelectedDate = date.ToDateTime(TimeOnly.MinValue);
        _suppressUiEvents = false;
    }

    private void EffectiveDatePicker_SelectedDateChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        _suppressUiEvents = true;
        StartDayCombo.SelectedItem = (StartDayCombo.ItemsSource as List<ComboOption>)?
            .FirstOrDefault(o => o.Key == "Custom");
        _suppressUiEvents = false;
    }

    private void PresetCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || PresetCombo.SelectedItem is not ComboOption opt) return;
        var preset = _presets.FirstOrDefault(p => p.Key == opt.Key);
        if (preset is null) return;
        _stagedSlots = preset.Slots.Select(s => s.Clone()).ToList();
        RenderStagedGrid();
    }

    private void DayCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents) return;
        RenderStagedGrid();
    }

    private void UpdateMode_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents || CopyCurrentBlocksButton is null) return;
        UpdateModeButtons();
        RenderStagedGrid();
    }

    private void CopyCurrentBlocks_Click(object sender, RoutedEventArgs e)
    {
        _stagedEntries = _repo.GetEntriesForBoard(_targetBoard.Id).Select(x => x.Clone()).ToList();
        RenderStagedGrid();
        StatusText.Text = $"Copied {_stagedEntries.Count} block(s) from the active timetable.";
    }

    private void ClearBlocks_Click(object sender, RoutedEventArgs e)
    {
        _stagedEntries.Clear();
        RenderStagedGrid();
        StatusText.Text = "Cleared staged blocks. Empty cells can be filled by clicking or dragging.";
    }

    private void NewUpdate_Click(object sender, RoutedEventArgs e)
    {
        _suppressUiEvents = true;
        QueuedUpdatesCombo.SelectedIndex = 0;
        _suppressUiEvents = false;
        ResetToNewDraft();
    }

    private void DeleteUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_editingUpdate is null) return;
        _repo.DeleteScheduledUpdate(_editingUpdate.Id);
        ChangesSaved = true;
        ReloadQueuedUpdates(selectId: null);
        StatusText.Text = "Scheduled update removed.";
    }

    private void ApplyNow_Click(object sender, RoutedEventArgs e)
    {
        if (_editingUpdate is null) return;
        _editingUpdate.EffectiveDate = DateOnly.FromDateTime(DateTime.Now);
        _repo.UpsertScheduledUpdate(_editingUpdate);
        ScheduledUpdateEngine.ApplyDueUpdates(_repo, DateOnly.FromDateTime(DateTime.Now));
        ChangesSaved = true;
        DialogResult = true;
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (!EffectiveDatePicker.SelectedDate.HasValue)
        {
            StatusText.Text = "Choose an effective date for the scheduled update.";
            return;
        }

        var effectiveDate = DateOnly.FromDateTime(EffectiveDatePicker.SelectedDate.Value);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var presetKey = (PresetCombo.SelectedItem as ComboOption)?.Key ?? _targetBoard.ActivePresetKey;

        var update = _editingUpdate ?? new ScheduledBoardUpdate
        {
            Id = Guid.NewGuid().ToString("N")[..12],
            BoardId = _targetBoard.Id,
            CreatedAtUtc = DateTime.UtcNow
        };

        update.EffectiveDate = effectiveDate;
        update.Label = LabelBox.Text.Trim();
        update.PresetKey = presetKey;
        update.ActiveDays = GetCheckedDays();
        update.Slots = SchedulePresets.NormalizeSlots(_stagedSlots);
        update.ReplaceEntries = ReplaceEntriesRadio.IsChecked == true;
        update.Entries = update.ReplaceEntries
            ? _stagedEntries.Select(x => x.Clone()).ToList()
            : [];
        update.IsApplied = false;
        update.AppliedAtUtc = null;

        _repo.UpsertScheduledUpdate(update);
        ChangesSaved = true;

        if (effectiveDate <= today)
        {
            var confirm = System.Windows.MessageBox.Show(
                this,
                $"The date {effectiveDate:dd MMM yyyy} is today or earlier. Apply this update now?",
                "Apply Scheduled Update",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm == MessageBoxResult.Yes)
            {
                ScheduledUpdateEngine.ApplyDueUpdates(_repo, today);
                DialogResult = true;
                return;
            }
        }

        ReloadQueuedUpdates(selectId: update.Id);
        StatusText.Text = $"Scheduled update saved for {effectiveDate:ddd dd MMM yyyy}.";
    }
}
