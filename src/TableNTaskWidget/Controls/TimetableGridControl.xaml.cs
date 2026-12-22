using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using TableNTaskWidget.Services;

namespace TableNTaskWidget.Controls;

public partial class TimetableGridControl : System.Windows.Controls.UserControl
{
    private ScheduleBoard? _board;
    private List<TimeSlotDefinition> _allSlots = [];
    private List<TimeSlotDefinition> _visibleSlots = [];
    private List<ScheduleEntry> _entries = [];
    private Dictionary<string, CategoryDefinition> _categories = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, int> _linkedTaskCounts = new(StringComparer.OrdinalIgnoreCase);

    private bool _isTodayMode;
    private DayOfWeek _focusedDay = DateTime.Now.DayOfWeek;
    private string? _highlightedEntryId;

    private readonly HashSet<CellCoord> _selectedCells = [];
    private readonly Dictionary<CellCoord, Border> _cellBorders = [];
    private bool _isDraggingSelection;
    private CellCoord? _dragAnchor;
    private bool _ctrlDragActive;

    public event Action<IReadOnlyList<MergedSlotSpan>>? CellsSelectedForFill;
    public event Action<ScheduleEntry>? EntryClicked;
    public event Action<ScheduleEntry>? AddLinkedTaskRequested;
    public event Action<ScheduleEntry>? DuplicateEntryRequested;
    public event Action<ScheduleEntry>? DeleteEntryRequested;

    public TimetableGridControl()
    {
        InitializeComponent();
    }

    public DayOfWeek FocusedDay => _focusedDay;

    public void Render(
        ScheduleBoard board,
        IReadOnlyList<TimeSlotDefinition> slots,
        IReadOnlyList<ScheduleEntry> entries,
        IReadOnlyList<CategoryDefinition> categories,
        IReadOnlyDictionary<string, int> linkedTaskCounts,
        bool isTodayMode,
        DateTime localNow)
    {
        _board = board;
        _allSlots = slots.OrderBy(s => s.RowOrder).ToList();
        _entries = entries.ToList();
        _categories = categories.ToDictionary(c => c.Key, StringComparer.OrdinalIgnoreCase);
        _linkedTaskCounts = new Dictionary<string, int>(linkedTaskCounts, StringComparer.OrdinalIgnoreCase);
        _isTodayMode = isTodayMode;

        var clock = ScheduleClockEngine.Evaluate(localNow, _allSlots,
            _entries.Where(e => e.DayOfWeek == localNow.DayOfWeek).ToList());

        _visibleSlots = ScheduleClockEngine.GetVisibleSlots(
            _allSlots,
            _entries,
            clock.CurrentSlot?.SlotIndex,
            board.HideUnusedEdgeSlots).ToList();

        // Prune selection to valid visible slots
        var validVisible = _visibleSlots
            .Where(s => !s.IsBreak && s.SlotIndex.HasValue)
            .Select(s => s.SlotIndex!.Value)
            .ToHashSet();
        _selectedCells.RemoveWhere(c => !validVisible.Contains(c.SlotIndex));

        _cellBorders.Clear();
        TimetableHostGrid.Children.Clear();
        TimetableHostGrid.RowDefinitions.Clear();
        TimetableHostGrid.ColumnDefinitions.Clear();

        if (_isTodayMode)
        {
            TodayNavBar.Visibility = Visibility.Visible;
            var isActualToday = _focusedDay == localNow.DayOfWeek;
            TodayDayTitle.Text = isActualToday
                ? $"{_focusedDay} (Today) · {board.Name}"
                : $"{_focusedDay} · {board.Name}";
            BuildTodayAgenda(localNow, clock.CurrentSlot);
        }
        else
        {
            TodayNavBar.Visibility = Visibility.Collapsed;
            BuildWeeklyGrid(board, localNow, clock.CurrentSlot);
        }

        UpdateSelectionVisuals();
        UpdateFooterHints();
    }

    public void HighlightEntry(string? entryId)
    {
        _highlightedEntryId = entryId;
    }

    public void ClearSelection()
    {
        _selectedCells.Clear();
        _isDraggingSelection = false;
        _dragAnchor = null;
        UpdateSelectionVisuals();
        UpdateFooterHints();
    }

    private void BuildWeeklyGrid(ScheduleBoard board, DateTime localNow, TimeSlotDefinition? currentSlot)
    {
        var days = board.ActiveDays
            .Distinct()
            .OrderBy(SlotSelectionMerger.DaySortOrder)
            .ToList();

        if (days.Count == 0)
        {
            days = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
        }

        // Column 0: Time rail
        TimetableHostGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
        foreach (var _ in days)
        {
            TimetableHostGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star),
                MinWidth = 76
            });
        }

        // Row 0: Sticky-style header row
        TimetableHostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });

        var cornerHeader = CreateHeaderCell("Time", isToday: false, isFirstCol: true);
        Grid.SetRow(cornerHeader, 0);
        Grid.SetColumn(cornerHeader, 0);
        TimetableHostGrid.Children.Add(cornerHeader);

        var dayColumnMap = new Dictionary<DayOfWeek, int>();
        for (var i = 0; i < days.Count; i++)
        {
            var day = days[i];
            var col = i + 1;
            dayColumnMap[day] = col;
            var isToday = day == localNow.DayOfWeek;
            var header = CreateHeaderCell(SlotSelectionMerger.ShortDayName(day), isToday, isFirstCol: false);
            Grid.SetRow(header, 0);
            Grid.SetColumn(header, col);
            TimetableHostGrid.Children.Add(header);
        }

        // Map slot index to visual row index in TimetableHostGrid
        var slotIndexToVisualRow = new Dictionary<int, int>();

        for (var r = 0; r < _visibleSlots.Count; r++)
        {
            var slot = _visibleSlots[r];
            var gridRow = r + 1;

            if (slot.IsBreak)
            {
                TimetableHostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
                var breakBorder = new Border
                {
                    BorderBrush = ResBrush("RuleBrush"),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Background = ResBrush("BreakRowBrush"),
                    Padding = new Thickness(8, 2, 8, 2)
                };
                var breakText = new TextBlock
                {
                    Text = $"{slot.Label}  ·  {slot.TimeRangeText}",
                    FontSize = 10.5,
                    Foreground = ResBrush("InkMutedBrush"),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Typography.SetNumeralAlignment(breakText, FontNumeralAlignment.Tabular);
                breakBorder.Child = breakText;
                Grid.SetRow(breakBorder, gridRow);
                Grid.SetColumn(breakBorder, 0);
                Grid.SetColumnSpan(breakBorder, days.Count + 1);
                TimetableHostGrid.Children.Add(breakBorder);
                continue;
            }

            TimetableHostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            var slotIdx = slot.SlotIndex!.Value;
            slotIndexToVisualRow[slotIdx] = gridRow;
            var isCurrentSlot = currentSlot is not null && !currentSlot.IsBreak && currentSlot.SlotIndex == slotIdx;

            // Left time cell
            var timeBorder = new Border
            {
                Background = isCurrentSlot ? ResBrush("ActiveSlotBrush") : ResBrush("SurfaceAltBrush"),
                BorderBrush = ResBrush("RuleBrush"),
                BorderThickness = new Thickness(0, 0, 1, 1),
                Padding = new Thickness(isCurrentSlot ? 3 : 6, 2, 5, 2)
            };

            var timeGrid = new Grid();
            if (isCurrentSlot)
            {
                timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
                timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var rail = new Border { Background = ResBrush("AccentBrush"), Margin = new Thickness(0, 1, 0, 1) };
                Grid.SetColumn(rail, 0);
                timeGrid.Children.Add(rail);
            }
            else
            {
                timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            var timeStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(isCurrentSlot ? 4 : 0, 0, 0, 0) };
            var labelTb = new TextBlock
            {
                Text = slot.Label,
                FontSize = 11,
                FontWeight = isCurrentSlot ? FontWeights.Bold : FontWeights.SemiBold,
                Foreground = ResBrush("InkPrimaryBrush")
            };
            Typography.SetNumeralAlignment(labelTb, FontNumeralAlignment.Tabular);
            var rangeTb = new TextBlock
            {
                Text = slot.CompactRangeText,
                FontSize = 9.5,
                Foreground = ResBrush("InkMutedBrush")
            };
            Typography.SetNumeralAlignment(rangeTb, FontNumeralAlignment.Tabular);
            timeStack.Children.Add(labelTb);
            timeStack.Children.Add(rangeTb);
            Grid.SetColumn(timeStack, isCurrentSlot ? 1 : 0);
            timeGrid.Children.Add(timeStack);
            timeBorder.Child = timeGrid;

            Grid.SetRow(timeBorder, gridRow);
            Grid.SetColumn(timeBorder, 0);
            TimetableHostGrid.Children.Add(timeBorder);

            // Empty selectable cells per day
            foreach (var day in days)
            {
                var col = dayColumnMap[day];
                var coord = new CellCoord(day, slotIdx);
                var isToday = day == localNow.DayOfWeek;

                var cellBg = isCurrentSlot && isToday
                    ? ResBrush("ActiveSlotBrush")
                    : isToday
                        ? ResBrush("TodayColumnBrush")
                        : ResBrush("SurfaceBrush");

                var cellBorder = new Border
                {
                    Background = cellBg,
                    Tag = coord,
                    BorderBrush = ResBrush("RuleBrush"),
                    BorderThickness = new Thickness(0, 0, 1, 1),
                    Cursor = System.Windows.Input.Cursors.Cross,
                    SnapsToDevicePixels = true
                };

                cellBorder.MouseLeftButtonDown += EmptyCell_MouseLeftButtonDown;
                cellBorder.MouseEnter += EmptyCell_MouseEnter;
                cellBorder.MouseLeftButtonUp += EmptyCell_MouseLeftButtonUp;
                cellBorder.MouseLeave += EmptyCell_MouseLeave;

                _cellBorders[coord] = cellBorder;
                Grid.SetRow(cellBorder, gridRow);
                Grid.SetColumn(cellBorder, col);
                TimetableHostGrid.Children.Add(cellBorder);
            }
        }

        // Place schedule entries spanning contiguous visible rows
        foreach (var entry in _entries)
        {
            if (!dayColumnMap.TryGetValue(entry.DayOfWeek, out var col)) continue;

            var spannedRows = Enumerable.Range(entry.StartSlotIndex, Math.Max(1, entry.EndSlotIndex - entry.StartSlotIndex + 1))
                .Where(idx => slotIndexToVisualRow.ContainsKey(idx))
                .Select(idx => slotIndexToVisualRow[idx])
                .OrderBy(r => r)
                .ToList();

            if (spannedRows.Count == 0) continue;

            // Split cleanly if a break row sits in between
            var rowGroups = SplitContiguousRows(spannedRows);
            foreach (var group in rowGroups)
            {
                var block = CreateEntryBlock(entry, group.Count, isCompactAgenda: false, isHighlighted: entry.Id == _highlightedEntryId);
                Grid.SetRow(block, group[0]);
                Grid.SetRowSpan(block, group.Count);
                Grid.SetColumn(block, col);
                System.Windows.Controls.Panel.SetZIndex(block, 5);
                TimetableHostGrid.Children.Add(block);
            }
        }
    }

    private void BuildTodayAgenda(DateTime localNow, TimeSlotDefinition? currentSlot)
    {
        TimetableHostGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
        TimetableHostGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 180 });

        var dayEntries = _entries.Where(e => e.DayOfWeek == _focusedDay).ToList();
        var isActualToday = _focusedDay == localNow.DayOfWeek;
        var slotIndexToVisualRow = new Dictionary<int, int>();

        for (var r = 0; r < _visibleSlots.Count; r++)
        {
            var slot = _visibleSlots[r];
            if (slot.IsBreak)
            {
                TimetableHostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
                var breakBorder = new Border
                {
                    Background = ResBrush("BreakRowBrush"),
                    BorderBrush = ResBrush("RuleBrush"),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(8, 2, 8, 2)
                };
                var bt = new TextBlock
                {
                    Text = $"{slot.Label}  ·  {slot.TimeRangeText}",
                    FontSize = 11,
                    Foreground = ResBrush("InkMutedBrush"),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Typography.SetNumeralAlignment(bt, FontNumeralAlignment.Tabular);
                breakBorder.Child = bt;
                Grid.SetRow(breakBorder, r);
                Grid.SetColumn(breakBorder, 0);
                Grid.SetColumnSpan(breakBorder, 2);
                TimetableHostGrid.Children.Add(breakBorder);
                continue;
            }

            TimetableHostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
            var slotIdx = slot.SlotIndex!.Value;
            slotIndexToVisualRow[slotIdx] = r;
            var isCurrentSlot = isActualToday && currentSlot is not null && !currentSlot.IsBreak && currentSlot.SlotIndex == slotIdx;

            var timeBorder = new Border
            {
                Background = isCurrentSlot ? ResBrush("ActiveSlotBrush") : ResBrush("SurfaceAltBrush"),
                BorderBrush = ResBrush("RuleBrush"),
                BorderThickness = new Thickness(0, 0, 1, 1),
                Padding = new Thickness(isCurrentSlot ? 3 : 7, 3, 6, 3)
            };

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var ltb = new TextBlock
            {
                Text = $"Slot {slot.Label}",
                FontSize = 11,
                FontWeight = isCurrentSlot ? FontWeights.Bold : FontWeights.SemiBold,
                Foreground = ResBrush("InkPrimaryBrush")
            };
            Typography.SetNumeralAlignment(ltb, FontNumeralAlignment.Tabular);
            var rtb = new TextBlock
            {
                Text = slot.TimeRangeText,
                FontSize = 10,
                Foreground = ResBrush("InkMutedBrush")
            };
            Typography.SetNumeralAlignment(rtb, FontNumeralAlignment.Tabular);
            stack.Children.Add(ltb);
            stack.Children.Add(rtb);
            timeBorder.Child = stack;

            Grid.SetRow(timeBorder, r);
            Grid.SetColumn(timeBorder, 0);
            TimetableHostGrid.Children.Add(timeBorder);

            var coord = new CellCoord(_focusedDay, slotIdx);
            var cellBorder = new Border
            {
                Background = isCurrentSlot ? ResBrush("ActiveSlotBrush") : ResBrush("SurfaceBrush"),
                Tag = coord,
                BorderBrush = ResBrush("RuleBrush"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Cursor = System.Windows.Input.Cursors.Cross
            };
            cellBorder.MouseLeftButtonDown += EmptyCell_MouseLeftButtonDown;
            cellBorder.MouseEnter += EmptyCell_MouseEnter;
            cellBorder.MouseLeftButtonUp += EmptyCell_MouseLeftButtonUp;
            cellBorder.MouseLeave += EmptyCell_MouseLeave;
            _cellBorders[coord] = cellBorder;

            Grid.SetRow(cellBorder, r);
            Grid.SetColumn(cellBorder, 1);
            TimetableHostGrid.Children.Add(cellBorder);
        }

        foreach (var entry in dayEntries)
        {
            var spannedRows = Enumerable.Range(entry.StartSlotIndex, Math.Max(1, entry.EndSlotIndex - entry.StartSlotIndex + 1))
                .Where(idx => slotIndexToVisualRow.ContainsKey(idx))
                .Select(idx => slotIndexToVisualRow[idx])
                .OrderBy(r => r)
                .ToList();

            if (spannedRows.Count == 0) continue;

            foreach (var group in SplitContiguousRows(spannedRows))
            {
                var block = CreateEntryBlock(entry, group.Count, isCompactAgenda: true, isHighlighted: entry.Id == _highlightedEntryId);
                Grid.SetRow(block, group[0]);
                Grid.SetRowSpan(block, group.Count);
                Grid.SetColumn(block, 1);
                System.Windows.Controls.Panel.SetZIndex(block, 5);
                TimetableHostGrid.Children.Add(block);
            }
        }
    }

    private Border CreateHeaderCell(string text, bool isToday, bool isFirstCol)
    {
        var border = new Border
        {
            Background = isToday ? ResBrush("SelectionBrush") : ResBrush("ChromeBrush"),
            BorderBrush = isToday ? ResBrush("AccentBrush") : ResBrush("BevelDarkBrush"),
            BorderThickness = isToday
                ? new Thickness(0, 0, isFirstCol ? 1 : 1, 2)
                : new Thickness(0, 0, 1, 1),
            Padding = new Thickness(6, 3, 6, 3)
        };
        border.Child = new TextBlock
        {
            Text = text,
            FontSize = 11.5,
            FontWeight = isToday ? FontWeights.Bold : FontWeights.SemiBold,
            Foreground = ResBrush("InkPrimaryBrush"),
            HorizontalAlignment = isFirstCol ? System.Windows.HorizontalAlignment.Left : System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        return border;
    }

    private Border CreateEntryBlock(ScheduleEntry entry, int rowSpan, bool isCompactAgenda, bool isHighlighted)
    {
        var colorHex = !string.IsNullOrWhiteSpace(entry.ColorOverride)
            ? entry.ColorOverride
            : _categories.TryGetValue(entry.CategoryKey, out var cat)
                ? cat.ColorHex
                : "#5C5347";

        var railColor = ThemeManager.ParseColor(colorHex, "#5C5347");
        var tintColor = System.Windows.Media.Color.FromArgb(isHighlighted ? (byte)54 : (byte)32, railColor.R, railColor.G, railColor.B);
        var tintBrush = new SolidColorBrush(tintColor);
        tintBrush.Freeze();
        var railBrush = new SolidColorBrush(railColor);
        railBrush.Freeze();

        var outer = new Border
        {
            Margin = new Thickness(2, 1, 3, 2),
            Background = tintBrush,
            BorderBrush = isHighlighted ? ResBrush("AccentBrush") : ResBrush("RuleBrush"),
            BorderThickness = new Thickness(isHighlighted ? 2 : 1),
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = BuildEntryTooltip(entry)
        };

        var inner = new Grid();
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var rail = new Border { Background = railBrush };
        Grid.SetColumn(rail, 0);
        inner.Children.Add(rail);

        var content = new StackPanel
        {
            Margin = new Thickness(6, rowSpan > 1 || isCompactAgenda ? 4 : 2, 5, 2),
            VerticalAlignment = VerticalAlignment.Top
        };

        var titleRow = new DockPanel();
        if (_linkedTaskCounts.TryGetValue(entry.Id, out var taskCount) && taskCount > 0)
        {
            var badge = new Border
            {
                Background = railBrush,
                Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var bText = new TextBlock
            {
                Text = taskCount.ToString(),
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ResBrush("AccentTextBrush")
            };
            Typography.SetNumeralAlignment(bText, FontNumeralAlignment.Tabular);
            badge.Child = bText;
            DockPanel.SetDock(badge, Dock.Right);
            titleRow.Children.Add(badge);
        }

        titleRow.Children.Add(new TextBlock
        {
            Text = entry.Title,
            FontSize = isCompactAgenda ? 12 : 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = ResBrush("InkPrimaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        content.Children.Add(titleRow);

        var metaParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(entry.Location)) metaParts.Add(entry.Location);
        if ((rowSpan > 1 || isCompactAgenda) && !string.IsNullOrWhiteSpace(entry.Subtitle)) metaParts.Add(entry.Subtitle);

        if (metaParts.Count > 0)
        {
            content.Children.Add(new TextBlock
            {
                Text = string.Join(" · ", metaParts),
                FontSize = 10,
                Foreground = ResBrush("InkMutedBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0)
            });
        }

        Grid.SetColumn(content, 1);
        inner.Children.Add(content);
        outer.Child = inner;

        outer.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            EntryClicked?.Invoke(entry);
        };

        var menu = new ContextMenu();
        var editItem = new MenuItem { Header = "Edit block" };
        editItem.Click += (_, _) => EntryClicked?.Invoke(entry);
        var addTaskItem = new MenuItem { Header = "Add linked task" };
        addTaskItem.Click += (_, _) => AddLinkedTaskRequested?.Invoke(entry);
        var dupItem = new MenuItem { Header = "Duplicate block" };
        dupItem.Click += (_, _) => DuplicateEntryRequested?.Invoke(entry);
        var delItem = new MenuItem { Header = "Delete block" };
        delItem.Click += (_, _) => DeleteEntryRequested?.Invoke(entry);
        menu.Items.Add(editItem);
        menu.Items.Add(addTaskItem);
        menu.Items.Add(dupItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(delItem);
        outer.ContextMenu = menu;

        return outer;
    }

    private string BuildEntryTooltip(ScheduleEntry entry)
    {
        var span = new MergedSlotSpan(entry.DayOfWeek, entry.StartSlotIndex, entry.EndSlotIndex);
        var lines = new List<string>
        {
            entry.Title,
            SlotSelectionMerger.FormatSpanLabel(span, _allSlots)
        };
        if (!string.IsNullOrWhiteSpace(entry.Location)) lines.Add($"Location: {entry.Location}");
        if (!string.IsNullOrWhiteSpace(entry.Subtitle)) lines.Add(entry.Subtitle);
        if (_categories.TryGetValue(entry.CategoryKey, out var cat)) lines.Add($"Category: {cat.Name}");
        return string.Join(Environment.NewLine, lines);
    }

    // ---- Multi-Cell Selection & Auto-Merge ----

    private void EmptyCell_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { Tag: CellCoord coord }) return;
        Focus();

        var isCtrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        var isShift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

        if (isShift && _dragAnchor is not null)
        {
            SelectRectRange(_dragAnchor, coord);
            _isDraggingSelection = false;
            _ctrlDragActive = true;
        }
        else if (isCtrl)
        {
            if (!_selectedCells.Add(coord))
            {
                _selectedCells.Remove(coord);
            }
            _dragAnchor = coord;
            _ctrlDragActive = true;
            _isDraggingSelection = false;
        }
        else
        {
            _selectedCells.Clear();
            _selectedCells.Add(coord);
            _dragAnchor = coord;
            _isDraggingSelection = true;
            _ctrlDragActive = false;
        }

        UpdateSelectionVisuals();
        UpdateFooterHints();
        e.Handled = true;
    }

    private void EmptyCell_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is not Border { Tag: CellCoord coord } border) return;

        if (_isDraggingSelection && _dragAnchor is not null && e.LeftButton == MouseButtonState.Pressed)
        {
            SelectRectRange(_dragAnchor, coord);
            UpdateSelectionVisuals();
            UpdateFooterHints();
            return;
        }

        if (!_selectedCells.Contains(coord))
        {
            border.Background = ResBrush("HoverBrush");
        }
    }

    private void EmptyCell_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is not Border { Tag: CellCoord coord }) return;
        if (!_selectedCells.Contains(coord))
        {
            RestoreCellBackground(coord);
        }
    }

    private void EmptyCell_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDraggingSelection) return;
        _isDraggingSelection = false;

        if (!_ctrlDragActive && _selectedCells.Count > 0)
        {
            TriggerFillFromSelection();
        }
        e.Handled = true;
    }

    private void TimetableHostGrid_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_isDraggingSelection && e.LeftButton == MouseButtonState.Released)
        {
            _isDraggingSelection = false;
        }
    }

    private void Control_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_selectedCells.Count == 0) return;

        if (e.Key == Key.Escape)
        {
            ClearSelection();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            TriggerFillFromSelection();
            e.Handled = true;
        }
    }

    private void SelectRectRange(CellCoord a, CellCoord b)
    {
        var days = _board?.ActiveDays.Distinct().OrderBy(SlotSelectionMerger.DaySortOrder).ToList() ?? [a.Day];
        var d1 = days.IndexOf(a.Day);
        var d2 = days.IndexOf(b.Day);
        if (d1 < 0) d1 = 0;
        if (d2 < 0) d2 = d1;

        var minD = Math.Min(d1, d2);
        var maxD = Math.Max(d1, d2);
        var minS = Math.Min(a.SlotIndex, b.SlotIndex);
        var maxS = Math.Max(a.SlotIndex, b.SlotIndex);

        var validSlots = _visibleSlots
            .Where(s => !s.IsBreak && s.SlotIndex.HasValue && s.SlotIndex.Value >= minS && s.SlotIndex.Value <= maxS)
            .Select(s => s.SlotIndex!.Value)
            .ToList();

        _selectedCells.Clear();
        for (var i = minD; i <= maxD; i++)
        {
            foreach (var s in validSlots)
            {
                _selectedCells.Add(new CellCoord(days[i], s));
            }
        }
    }

    private void TriggerFillFromSelection()
    {
        var spans = SlotSelectionMerger.MergeSelection(_selectedCells, _allSlots);
        if (spans.Count == 0) return;
        CellsSelectedForFill?.Invoke(spans);
    }

    private void FillSelected_Click(object sender, RoutedEventArgs e) => TriggerFillFromSelection();
    private void ClearSelection_Click(object sender, RoutedEventArgs e) => ClearSelection();

    private void UpdateSelectionVisuals()
    {
        foreach (var (coord, border) in _cellBorders)
        {
            if (_selectedCells.Contains(coord))
            {
                border.Background = ResBrush("CellSelectionBrush");
                border.BorderBrush = ResBrush("AccentBrush");
            }
            else
            {
                RestoreCellBackground(coord);
                border.BorderBrush = ResBrush("RuleBrush");
            }
        }
    }

    private void RestoreCellBackground(CellCoord coord)
    {
        if (!_cellBorders.TryGetValue(coord, out var border)) return;
        var isToday = coord.Day == DateTime.Now.DayOfWeek;
        border.Background = isToday && !_isTodayMode
            ? ResBrush("TodayColumnBrush")
            : ResBrush("SurfaceBrush");
    }

    private void UpdateFooterHints()
    {
        if (_selectedCells.Count > 0)
        {
            var spans = SlotSelectionMerger.MergeSelection(_selectedCells, _allSlots);
            SelectionSummaryText.Text = spans.Count == 1
                ? $"{_selectedCells.Count} cell(s) selected → {SlotSelectionMerger.FormatSpanLabel(spans[0], _allSlots)}"
                : $"{_selectedCells.Count} cell(s) selected → {spans.Count} merged block(s)";
            SelectionBar.Visibility = Visibility.Visible;
            EmptyHintText.Visibility = Visibility.Collapsed;
        }
        else
        {
            SelectionBar.Visibility = Visibility.Collapsed;
            EmptyHintText.Visibility = _entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void PrevDay_Click(object sender, RoutedEventArgs e)
    {
        _focusedDay = (DayOfWeek)(((int)_focusedDay + 6) % 7);
        RefreshTodayOnly();
    }

    private void NextDay_Click(object sender, RoutedEventArgs e)
    {
        _focusedDay = (DayOfWeek)(((int)_focusedDay + 1) % 7);
        RefreshTodayOnly();
    }

    private void GoToday_Click(object sender, RoutedEventArgs e)
    {
        _focusedDay = DateTime.Now.DayOfWeek;
        RefreshTodayOnly();
    }

    private void RefreshTodayOnly()
    {
        if (_board is null) return;
        Render(_board, _allSlots, _entries, _categories.Values.ToList(), _linkedTaskCounts, _isTodayMode, DateTime.Now);
    }

    private static List<List<int>> SplitContiguousRows(List<int> sortedRows)
    {
        var result = new List<List<int>>();
        if (sortedRows.Count == 0) return result;
        var current = new List<int> { sortedRows[0] };
        for (var i = 1; i < sortedRows.Count; i++)
        {
            if (sortedRows[i] == sortedRows[i - 1] + 1)
            {
                current.Add(sortedRows[i]);
            }
            else
            {
                result.Add(current);
                current = [sortedRows[i]];
            }
        }
        result.Add(current);
        return result;
    }

    private static System.Windows.Media.Brush ResBrush(string key) =>
        (System.Windows.Media.Brush)System.Windows.Application.Current.FindResource(key);
}
