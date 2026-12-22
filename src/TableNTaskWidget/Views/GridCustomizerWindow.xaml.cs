using System.Collections.ObjectModel;
using System.Windows;
using TableNTaskWidget.Core.Data;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using TableNTaskWidget.ViewModels;

namespace TableNTaskWidget.Views;

public partial class GridCustomizerWindow : Window
{
    public sealed class EditableSlotRow
    {
        public string Label { get; set; } = string.Empty;
        public string StartText { get; set; } = "08:00";
        public string EndText { get; set; } = "09:00";
        public bool IsBreak { get; set; }
    }

    private readonly PlannerRepository _repo;
    private readonly ObservableCollection<EditableSlotRow> _rows = [];
    private ScheduleBoard? _currentBoard;
    private bool _suppressBoardChange;

    public string ActiveBoardId { get; private set; }
    public bool ChangesSaved { get; private set; }

    public GridCustomizerWindow(PlannerRepository repo, string activeBoardId)
    {
        InitializeComponent();
        _repo = repo;
        ActiveBoardId = activeBoardId;
        SlotsDataGrid.ItemsSource = _rows;

        LoadBoardsDropdown(activeBoardId);
        LoadPresetsDropdown();
    }

    private void LoadBoardsDropdown(string selectBoardId)
    {
        _suppressBoardChange = true;
        var boards = _repo.GetBoards();
        var options = boards.Select(b => new ComboOption { Key = b.Id, Label = b.Name }).ToList();
        BoardCombo.ItemsSource = options;
        BoardCombo.SelectedItem = options.FirstOrDefault(o => o.Key == selectBoardId) ?? options.FirstOrDefault();
        DeleteBoardButton.IsEnabled = boards.Count > 1;
        _suppressBoardChange = false;

        if (BoardCombo.SelectedItem is ComboOption opt)
        {
            LoadBoard(opt.Key);
        }
    }

    private void LoadPresetsDropdown()
    {
        var presets = _repo.GetAllPresets();
        var options = presets.Select(p => new ComboOption
        {
            Key = p.Key,
            Label = p.IsBuiltIn ? p.Name : $"{p.Name} (custom)"
        }).ToList();
        PresetCombo.ItemsSource = options;
        if (_currentBoard is not null)
        {
            PresetCombo.SelectedItem = options.FirstOrDefault(o => o.Key == _currentBoard.ActivePresetKey) ?? options.FirstOrDefault();
        }
        else if (options.Count > 0)
        {
            PresetCombo.SelectedIndex = 0;
        }
    }

    private void LoadBoard(string boardId)
    {
        _currentBoard = _repo.GetBoard(boardId);
        if (_currentBoard is null) return;
        ActiveBoardId = _currentBoard.Id;

        DayMon.IsChecked = _currentBoard.ActiveDays.Contains(DayOfWeek.Monday);
        DayTue.IsChecked = _currentBoard.ActiveDays.Contains(DayOfWeek.Tuesday);
        DayWed.IsChecked = _currentBoard.ActiveDays.Contains(DayOfWeek.Wednesday);
        DayThu.IsChecked = _currentBoard.ActiveDays.Contains(DayOfWeek.Thursday);
        DayFri.IsChecked = _currentBoard.ActiveDays.Contains(DayOfWeek.Friday);
        DaySat.IsChecked = _currentBoard.ActiveDays.Contains(DayOfWeek.Saturday);
        DaySun.IsChecked = _currentBoard.ActiveDays.Contains(DayOfWeek.Sunday);

        _rows.Clear();
        foreach (var s in _repo.GetBoardTimeSlots(_currentBoard.Id).OrderBy(x => x.RowOrder))
        {
            _rows.Add(new EditableSlotRow
            {
                Label = s.Label,
                StartText = s.StartTime.ToString("HH:mm"),
                EndText = s.EndTime.ToString("HH:mm"),
                IsBreak = s.IsBreak
            });
        }
        StatusText.Text = string.Empty;
    }

    private void BoardCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_suppressBoardChange) return;
        if (BoardCombo.SelectedItem is ComboOption opt)
        {
            LoadBoard(opt.Key);
            LoadPresetsDropdown();
        }
    }

    private void NewBoard_Click(object sender, RoutedEventArgs e)
    {
        var name = PromptSimpleText("New Schedule Board", "Board name:", $"Schedule {_repo.GetBoards().Count + 1}");
        if (string.IsNullOrWhiteSpace(name)) return;

        var board = new ScheduleBoard
        {
            Id = Guid.NewGuid().ToString("N")[..10],
            Name = name.Trim(),
            ActivePresetKey = SchedulePresets.UmRegulerKey,
            SortOrder = _repo.GetBoards().Count + 1,
            CreatedAtUtc = DateTime.UtcNow
        };
        _repo.UpsertBoard(board);
        _repo.SaveBoardTimeSlots(board.Id, SchedulePresets.CreateUmReguler().Slots);
        ChangesSaved = true;
        LoadBoardsDropdown(board.Id);
        LoadPresetsDropdown();
    }

    private void RenameBoard_Click(object sender, RoutedEventArgs e)
    {
        if (_currentBoard is null) return;
        var name = PromptSimpleText("Rename Schedule Board", "New name:", _currentBoard.Name);
        if (string.IsNullOrWhiteSpace(name)) return;

        _currentBoard.Name = name.Trim();
        _repo.UpsertBoard(_currentBoard);
        ChangesSaved = true;
        LoadBoardsDropdown(_currentBoard.Id);
    }

    private void DeleteBoard_Click(object sender, RoutedEventArgs e)
    {
        if (_currentBoard is null || _repo.GetBoards().Count <= 1) return;
        var confirm = System.Windows.MessageBox.Show(
            this,
            $"Delete board \"{_currentBoard.Name}\" and its schedule blocks? Linked tasks will remain as standalone tasks.",
            "Delete Board",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        _repo.DeleteBoard(_currentBoard.Id);
        ChangesSaved = true;
        var next = _repo.GetBoards().First();
        LoadBoardsDropdown(next.Id);
        LoadPresetsDropdown();
    }

    private void LoadPreset_Click(object sender, RoutedEventArgs e)
    {
        if (PresetCombo.SelectedItem is not ComboOption opt) return;
        var preset = _repo.GetAllPresets().FirstOrDefault(p => p.Key == opt.Key);
        if (preset is null) return;

        _rows.Clear();
        foreach (var s in preset.Slots)
        {
            _rows.Add(new EditableSlotRow
            {
                Label = s.Label,
                StartText = s.StartTime.ToString("HH:mm"),
                EndText = s.EndTime.ToString("HH:mm"),
                IsBreak = s.IsBreak
            });
        }
        if (_currentBoard is not null) _currentBoard.ActivePresetKey = preset.Key;
        StatusText.Text = $"Loaded preset \"{preset.Name}\". Click Save changes to apply.";
    }

    private void SavePreset_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBuildSlots(out var slots, out var err))
        {
            StatusText.Text = err;
            return;
        }

        var name = PromptSimpleText("Save Custom Preset", "Preset name:", "My Custom Grid");
        if (string.IsNullOrWhiteSpace(name)) return;

        var preset = new SchedulePresetDefinition
        {
            Key = $"custom-{Guid.NewGuid():N}"[..16],
            Name = name.Trim(),
            ShortLabel = name.Trim().Length > 6 ? name.Trim()[..6] : name.Trim(),
            Description = "Custom user preset",
            IsBuiltIn = false,
            Slots = slots
        };
        _repo.UpsertCustomPreset(preset);
        LoadPresetsDropdown();
        StatusText.Text = $"Saved custom preset \"{preset.Name}\".";
    }

    private void AddSlot_Click(object sender, RoutedEventArgs e)
    {
        var lastEnd = _rows.LastOrDefault()?.EndText ?? "07:00";
        var start = TimeOnly.TryParse(lastEnd, out var parsed) ? parsed : new TimeOnly(7, 0);
        var end = start.AddMinutes(50);
        var nextNum = _rows.Count(r => !r.IsBreak) + 1;
        _rows.Add(new EditableSlotRow
        {
            Label = nextNum.ToString(),
            StartText = start.ToString("HH:mm"),
            EndText = end.ToString("HH:mm"),
            IsBreak = false
        });
    }

    private void AddBreak_Click(object sender, RoutedEventArgs e)
    {
        var lastEnd = _rows.LastOrDefault()?.EndText ?? "12:00";
        var start = TimeOnly.TryParse(lastEnd, out var parsed) ? parsed : new TimeOnly(12, 0);
        var end = start.AddMinutes(30);
        _rows.Add(new EditableSlotRow
        {
            Label = "Break",
            StartText = start.ToString("HH:mm"),
            EndText = end.ToString("HH:mm"),
            IsBreak = true
        });
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
        var idx = SlotsDataGrid.SelectedIndex;
        if (idx <= 0) return;
        _rows.Move(idx, idx - 1);
        SlotsDataGrid.SelectedIndex = idx - 1;
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
        var idx = SlotsDataGrid.SelectedIndex;
        if (idx < 0 || idx >= _rows.Count - 1) return;
        _rows.Move(idx, idx + 1);
        SlotsDataGrid.SelectedIndex = idx + 1;
    }

    private void RemoveSlot_Click(object sender, RoutedEventArgs e)
    {
        var idx = SlotsDataGrid.SelectedIndex;
        if (idx < 0) return;
        _rows.RemoveAt(idx);
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentBoard is null) return;

        var days = new List<DayOfWeek>();
        if (DayMon.IsChecked == true) days.Add(DayOfWeek.Monday);
        if (DayTue.IsChecked == true) days.Add(DayOfWeek.Tuesday);
        if (DayWed.IsChecked == true) days.Add(DayOfWeek.Wednesday);
        if (DayThu.IsChecked == true) days.Add(DayOfWeek.Thursday);
        if (DayFri.IsChecked == true) days.Add(DayOfWeek.Friday);
        if (DaySat.IsChecked == true) days.Add(DayOfWeek.Saturday);
        if (DaySun.IsChecked == true) days.Add(DayOfWeek.Sunday);

        if (days.Count == 0)
        {
            StatusText.Text = "Select at least one active day.";
            return;
        }

        if (!TryBuildSlots(out var slots, out var err))
        {
            StatusText.Text = err;
            return;
        }

        _currentBoard.ActiveDays = days;
        _repo.UpsertBoard(_currentBoard);
        _repo.SaveBoardTimeSlots(_currentBoard.Id, slots);
        ChangesSaved = true;
        DialogResult = true;
    }

    private bool TryBuildSlots(out List<TimeSlotDefinition> slots, out string error)
    {
        slots = [];
        error = string.Empty;

        if (_rows.Count == 0 || !_rows.Any(r => !r.IsBreak))
        {
            error = "Add at least one regular time slot.";
            return false;
        }

        for (var i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            if (!TimeOnly.TryParse(r.StartText.Trim(), out var start))
            {
                error = $"Row {i + 1}: invalid start time \"{r.StartText}\". Use HH:mm.";
                return false;
            }
            if (!TimeOnly.TryParse(r.EndText.Trim(), out var end))
            {
                error = $"Row {i + 1}: invalid end time \"{r.EndText}\". Use HH:mm.";
                return false;
            }
            if (end <= start)
            {
                error = $"Row {i + 1}: end time must be after start time.";
                return false;
            }

            slots.Add(new TimeSlotDefinition
            {
                RowOrder = i + 1,
                Label = r.Label.Trim(),
                StartTime = start,
                EndTime = end,
                IsBreak = r.IsBreak
            });
        }

        slots = SchedulePresets.NormalizeSlots(slots);
        return true;
    }

    private string? PromptSimpleText(string title, string prompt, string defaultValue)
    {
        var win = new Window
        {
            Title = title,
            Width = 340,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = (System.Windows.Media.Brush)FindResource("ChromeBrush")
        };

        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = prompt,
            FontSize = 11.5,
            Margin = new Thickness(0, 0, 0, 4)
        });
        var box = new System.Windows.Controls.TextBox
        {
            Text = defaultValue,
            Style = (Style)FindResource("RetroTextBox"),
            Margin = new Thickness(0, 0, 0, 10)
        };
        panel.Children.Add(box);

        var buttons = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        };
        var cancel = new System.Windows.Controls.Button
        {
            Content = "Cancel",
            IsCancel = true,
            Style = (Style)FindResource("RetroButton"),
            Margin = new Thickness(0, 0, 6, 0)
        };
        var ok = new System.Windows.Controls.Button
        {
            Content = "OK",
            IsDefault = true,
            Style = (Style)FindResource("RetroPrimaryButton"),
            Padding = new Thickness(16, 3, 16, 3)
        };
        ok.Click += (_, _) => win.DialogResult = true;
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        panel.Children.Add(buttons);
        win.Content = panel;
        win.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };

        return win.ShowDialog() == true ? box.Text.Trim() : null;
    }
}
