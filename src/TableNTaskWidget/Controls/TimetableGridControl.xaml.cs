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
    private Dictionary<string, BlockSwatch> _resolvedColors = new(StringComparer.OrdinalIgnoreCase);

    private bool _userTodayMode;
    private bool _effectiveTodayMode;
    private bool _showClockHighlight = true;
    private DayOfWeek _focusedDay = DateTime.Now.DayOfWeek;
    private string? _highlightedEntryId;
    private int? _currentSlotIndex;
    private DateTime _lastLocalNow = DateTime.Now;
    private double _lastViewportWidth;
    private double _lastViewportHeight;
    private TimetableLayoutPlan? _lastLayoutPlan;
    private bool _isRebuilding;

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
    public bool ShowClockHighlight { get => _showClockHighlight; set => _showClockHighlight = value; }
    public IReadOnlyDictionary<string, BlockSwatch> ResolvedColors => _resolvedColors;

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
        _userTodayMode = isTodayMode;
        _lastLocalNow = localNow;

        RebuildLayout();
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

    public IReadOnlyList<string> GetNeighborColorsForEntry(ScheduleEntry entry)
    {
        if (_board is null) return [];
        var orderedDays = GetOrderedActiveDays(_board);
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var other in _entries)
        {
            if (!BlockColorPalette.AreTouching(entry, other, orderedDays)) continue;
            if (!string.IsNullOrWhiteSpace(other.Id) && _resolvedColors.TryGetValue(other.Id, out var swatch))
            {
                result.Add(swatch.FillHex);
            }
        }
        return result.ToList();
    }

    public IReadOnlyList<string> GetNeighborColorsForSpans(IReadOnlyList<MergedSlotSpan> spans)
    {
        if (_board is null) return [];
        var orderedDays = GetOrderedActiveDays(_board);
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var span in spans)
        {
            var probe = new ScheduleEntry
            {
                Id = "__probe__",
                DayOfWeek = span.Day,
                StartSlotIndex = span.StartSlotIndex,
                EndSlotIndex = span.EndSlotIndex
            };
            foreach (var other in _entries)
            {
                if (!BlockColorPalette.AreTouching(probe, other, orderedDays)) continue;
                if (!string.IsNullOrWhiteSpace(other.Id) && _resolvedColors.TryGetValue(other.Id, out var swatch))
                {
                    result.Add(swatch.FillHex);
                }
            }
        }
        return result.ToList();
    }

    private void GridScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_board is null || _isRebuilding) return;
        var w = GridScrollViewer.ActualWidth;
        var h = GridScrollViewer.ActualHeight;
        if (Math.Abs(w - _lastViewportWidth) < 2 && Math.Abs(h - _lastViewportHeight) < 2) return;
        RebuildLayout();
    }

    private void RebuildLayout()
    {
        if (_board is null || _isRebuilding) return;
        _isRebuilding = true;
        try
        {
            _lastViewportWidth = GridScrollViewer.ActualWidth;
            _lastViewportHeight = GridScrollViewer.ActualHeight;

            var days = GetOrderedActiveDays(_board);
            var clock = _showClockHighlight
                ? ScheduleClockEngine.Evaluate(_lastLocalNow, _allSlots, _entries.Where(e => e.DayOfWeek == _lastLocalNow.DayOfWeek).ToList())
                : new ScheduleClockSnapshot(null, null, null, null, null, null);

            _currentSlotIndex = clock.CurrentSlot is not null && !clock.CurrentSlot.IsBreak
                ? clock.CurrentSlot.SlotIndex
                : null;

            var plan = TimetableLayoutEngine.ComputeLayout(
                _lastViewportWidth,
                _lastViewportHeight,
                _allSlots,
                _entries,
                days,
                _currentSlotIndex,
                _board.HideUnusedEdgeSlots,
                _userTodayMode);

            _lastLayoutPlan = plan;
            _visibleSlots = plan.VisibleSlots.ToList();
            _effectiveTodayMode = plan.UseTodayCompactMode;
            _resolvedColors = BlockColorPalette.ResolveBoardColors(_entries, days);

            GridScrollViewer.VerticalScrollBarVisibility = plan.NeedsVerticalScroll
                ? ScrollBarVisibility.Auto
                : ScrollBarVisibility.Hidden;

            var validVisible = _visibleSlots
                .Where(s => !s.IsBreak && s.SlotIndex.HasValue)
                .Select(s => s.SlotIndex!.Value)
                .ToHashSet();
            _selectedCells.RemoveWhere(c => !validVisible.Contains(c.SlotIndex));

            _cellBorders.Clear();
            TimetableHostGrid.Children.Clear();
            TimetableHostGrid.RowDefinitions.Clear();
            TimetableHostGrid.ColumnDefinitions.Clear();

            if (_effectiveTodayMode)
            {
                TodayNavBar.Visibility = Visibility.Visible;
                var isActualToday = _focusedDay == _lastLocalNow.DayOfWeek;
                TodayDayTitle.Text = isActualToday
                    ? $"{_focusedDay} (Today) · {_board.Name}"
                    : $"{_focusedDay} · {_board.Name}";
                BuildTodayAgenda(plan, _lastLocalNow, clock.CurrentSlot);
            }
            else
            {
                TodayNavBar.Visibility = Visibility.Collapsed;
                BuildWeeklyGrid(days, plan, _lastLocalNow, clock.CurrentSlot);
            }

            UpdateSelectionVisuals();
            UpdateFooterHints();
        }
        finally
        {
            _isRebuilding = false;
        }
    }

    private void BuildWeeklyGrid(
        List<DayOfWeek> days,
        TimetableLayoutPlan plan,
        DateTime localNow,
        TimeSlotDefinition? currentSlot)
    {
        TimetableHostGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(plan.TimeColWidth) });
        foreach (var _ in days)
        {
            TimetableHostGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star),
                MinWidth = TimetableLayoutEngine.MinDayColWidth
            });
        }

        TimetableHostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(plan.HeaderHeight) });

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
            var isToday = _showClockHighlight && day == localNow.DayOfWeek;
            var header = CreateHeaderCell(SlotSelectionMerger.ShortDayName(day), isToday, isFirstCol: false);
            Grid.SetRow(header, 0);
            Grid.SetColumn(header, col);
            TimetableHostGrid.Children.Add(header);
        }

        var slotIndexToVisualRow = new Dictionary<int, int>();

        for (var r = 0; r < _visibleSlots.Count; r++)
        {
            var slot = _visibleSlots[r];
            var gridRow = r + 1;

            if (slot.IsBreak)
            {
                var isCurrentBreak = _showClockHighlight && currentSlot is not null && currentSlot.IsBreak && currentSlot.RowOrder == slot.RowOrder;
                TimetableHostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(plan.BreakHeight) });

                var breakBorder = new Border
                {
                    BorderBrush = isCurrentBreak ? ResBrush("AccentBrush") : ResBrush("RuleBrush"),
                    BorderThickness = isCurrentBreak ? new Thickness(3, 1, 0, 1) : new Thickness(0, 0, 0, 1),
                    Background = isCurrentBreak ? ResBrush("ActiveSlotBrush") : ResBrush("BreakRowBrush"),
                    Padding = new Thickness(6, 0, 6, 0)
                };
                var breakText = new TextBlock
                {
                    Text = isCurrentBreak
                        ? $"Now · {slot.Label}  ·  {slot.TimeRangeText}"
                        : $"{slot.Label}  ·  {slot.TimeRangeText}",
                    FontSize = Math.Max(9.5, plan.TitleFontSize - 0.5),
                    FontWeight = isCurrentBreak ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = isCurrentBreak ? ResBrush("InkPrimaryBrush") : ResBrush("InkMutedBrush"),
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

            TimetableHostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(plan.SlotHeight) });
            var slotIdx = slot.SlotIndex!.Value;
            slotIndexToVisualRow[slotIdx] = gridRow;
            var isCurrentSlot = _showClockHighlight && currentSlot is not null && !currentSlot.IsBreak && currentSlot.SlotIndex == slotIdx;

            var timeBorder = BuildTimeRailCell(slot, isCurrentSlot, plan, isCompactAgenda: false);
            Grid.SetRow(timeBorder, gridRow);
            Grid.SetColumn(timeBorder, 0);
            TimetableHostGrid.Children.Add(timeBorder);

            foreach (var day in days)
            {
                var col = dayColumnMap[day];
                var coord = new CellCoord(day, slotIdx);
                var isToday = _showClockHighlight && day == localNow.DayOfWeek;

                var cellBorder = new Border
                {
                    Background = GetEmptyCellBackground(isCurrentSlot, isToday),
                    Tag = coord,
                    BorderBrush = isCurrentSlot ? ResBrush("AccentBrush") : ResBrush("RuleBrush"),
                    BorderThickness = isCurrentSlot ? new Thickness(0, 1, 1, 1) : new Thickness(0, 0, 1, 1),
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

        // Filled blocks spanning contiguous visible rows
        foreach (var entry in _entries)
        {
            if (!dayColumnMap.TryGetValue(entry.DayOfWeek, out var col)) continue;

            var spannedSlotIndices = Enumerable.Range(entry.StartSlotIndex, Math.Max(1, entry.EndSlotIndex - entry.StartSlotIndex + 1))
                .Where(idx => slotIndexToVisualRow.ContainsKey(idx))
                .ToList();

            var spannedRows = spannedSlotIndices
                .Select(idx => slotIndexToVisualRow[idx])
                .OrderBy(r => r)
                .ToList();

            if (spannedRows.Count == 0) continue;

            var coversCurrentRow = _showClockHighlight && _currentSlotIndex.HasValue &&
                                   _currentSlotIndex.Value >= entry.StartSlotIndex &&
                                   _currentSlotIndex.Value <= entry.EndSlotIndex;

            foreach (var group in SplitContiguousRows(spannedRows))
            {
                var block = CreateEntryBlock(
                    entry,
                    group.Count,
                    plan,
                    isCompactAgenda: false,
                    isHighlighted: entry.Id == _highlightedEntryId,
                    coversCurrentHourRow: coversCurrentRow);
                Grid.SetRow(block, group[0]);
                Grid.SetRowSpan(block, group.Count);
                Grid.SetColumn(block, col);
                System.Windows.Controls.Panel.SetZIndex(block, 5);
                TimetableHostGrid.Children.Add(block);
            }
        }
    }

    private void BuildTodayAgenda(TimetableLayoutPlan plan, DateTime localNow, TimeSlotDefinition? currentSlot)
    {
        TimetableHostGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
        TimetableHostGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 140 });

        var dayEntries = _entries.Where(e => e.DayOfWeek == _focusedDay).ToList();
        var isActualToday = _showClockHighlight && _focusedDay == localNow.DayOfWeek;
        var slotIndexToVisualRow = new Dictionary<int, int>();

        for (var r = 0; r < _visibleSlots.Count; r++)
        {
            var slot = _visibleSlots[r];
            if (slot.IsBreak)
            {
                var isCurrentBreak = isActualToday && currentSlot is not null && currentSlot.IsBreak && currentSlot.RowOrder == slot.RowOrder;
                TimetableHostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(plan.BreakHeight) });
                var breakBorder = new Border
                {
                    Background = isCurrentBreak ? ResBrush("ActiveSlotBrush") : ResBrush("BreakRowBrush"),
                    BorderBrush = isCurrentBreak ? ResBrush("AccentBrush") : ResBrush("RuleBrush"),
                    BorderThickness = isCurrentBreak ? new Thickness(3, 1, 0, 1) : new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(8, 1, 8, 1)
                };
                var bt = new TextBlock
                {
                    Text = isCurrentBreak
                        ? $"Now · {slot.Label}  ·  {slot.TimeRangeText}"
                        : $"{slot.Label}  ·  {slot.TimeRangeText}",
                    FontSize = 10.5,
                    FontWeight = isCurrentBreak ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = isCurrentBreak ? ResBrush("InkPrimaryBrush") : ResBrush("InkMutedBrush"),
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

            TimetableHostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Max(26, plan.SlotHeight)) });
            var slotIdx = slot.SlotIndex!.Value;
            slotIndexToVisualRow[slotIdx] = r;
            var isCurrentSlot = _showClockHighlight && currentSlot is not null && !currentSlot.IsBreak && currentSlot.SlotIndex == slotIdx;

            var timeBorder = BuildTimeRailCell(slot, isCurrentSlot, plan, isCompactAgenda: true);
            Grid.SetRow(timeBorder, r);
            Grid.SetColumn(timeBorder, 0);
            TimetableHostGrid.Children.Add(timeBorder);

            var coord = new CellCoord(_focusedDay, slotIdx);
            var cellBorder = new Border
            {
                Background = GetEmptyCellBackground(isCurrentSlot, isToday: false),
                Tag = coord,
                BorderBrush = isCurrentSlot ? ResBrush("AccentBrush") : ResBrush("RuleBrush"),
                BorderThickness = isCurrentSlot ? new Thickness(0, 1, 0, 1) : new Thickness(0, 0, 0, 1),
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

            var coversCurrentRow = _showClockHighlight && _currentSlotIndex.HasValue &&
                                   _currentSlotIndex.Value >= entry.StartSlotIndex &&
                                   _currentSlotIndex.Value <= entry.EndSlotIndex;

            foreach (var group in SplitContiguousRows(spannedRows))
            {
                var block = CreateEntryBlock(
                    entry,
                    group.Count,
                    plan,
                    isCompactAgenda: true,
                    isHighlighted: entry.Id == _highlightedEntryId,
                    coversCurrentHourRow: coversCurrentRow);
                Grid.SetRow(block, group[0]);
                Grid.SetRowSpan(block, group.Count);
                Grid.SetColumn(block, 1);
                System.Windows.Controls.Panel.SetZIndex(block, 5);
                TimetableHostGrid.Children.Add(block);
            }
        }
    }

    private Border BuildTimeRailCell(TimeSlotDefinition slot, bool isCurrentSlot, TimetableLayoutPlan plan, bool isCompactAgenda)
    {
        var timeBorder = new Border
        {
            Background = isCurrentSlot ? ResBrush("ActiveSlotBrush") : ResBrush("SurfaceAltBrush"),
            BorderBrush = isCurrentSlot ? ResBrush("AccentBrush") : ResBrush("RuleBrush"),
            BorderThickness = isCurrentSlot ? new Thickness(3, 1, 1, 1) : new Thickness(0, 0, 1, 1),
            Padding = new Thickness(isCurrentSlot ? 3 : 5, 1, 4, 1)
        };

        if (plan.ShowSingleLineTimeLabel && !isCompactAgenda)
        {
            var single = new TextBlock
            {
                Text = $"{slot.Label} {slot.StartTime:HH\\:mm}",
                FontSize = 9.5,
                FontWeight = isCurrentSlot ? FontWeights.Bold : FontWeights.SemiBold,
                Foreground = ResBrush("InkPrimaryBrush"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Typography.SetNumeralAlignment(single, FontNumeralAlignment.Tabular);
            timeBorder.Child = single;
            timeBorder.ToolTip = $"Slot {slot.Label}: {slot.TimeRangeText}";
            return timeBorder;
        }

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var labelTb = new TextBlock
        {
            Text = isCompactAgenda ? $"Slot {slot.Label}" : slot.Label,
            FontSize = isCompactAgenda ? 10.5 : 10,
            FontWeight = isCurrentSlot ? FontWeights.Bold : FontWeights.SemiBold,
            Foreground = ResBrush("InkPrimaryBrush")
        };
        Typography.SetNumeralAlignment(labelTb, FontNumeralAlignment.Tabular);
        var rangeTb = new TextBlock
        {
            Text = slot.CompactRangeText,
            FontSize = isCompactAgenda ? 9.5 : 9,
            Foreground = ResBrush("InkMutedBrush")
        };
        Typography.SetNumeralAlignment(rangeTb, FontNumeralAlignment.Tabular);
        stack.Children.Add(labelTb);
        stack.Children.Add(rangeTb);
        timeBorder.Child = stack;
        return timeBorder;
    }

    private Border CreateHeaderCell(string text, bool isToday, bool isFirstCol)
    {
        var border = new Border
        {
            Background = isToday ? ResBrush("SelectionBrush") : ResBrush("ChromeBrush"),
            BorderBrush = isToday ? ResBrush("AccentBrush") : ResBrush("BevelDarkBrush"),
            BorderThickness = isToday
                ? new Thickness(0, 0, 1, 2)
                : new Thickness(0, 0, 1, 1),
            Padding = new Thickness(5, 2, 5, 2)
        };
        border.Child = new TextBlock
        {
            Text = text,
            FontSize = 11,
            FontWeight = isToday ? FontWeights.Bold : FontWeights.SemiBold,
            Foreground = ResBrush("InkPrimaryBrush"),
            HorizontalAlignment = isFirstCol ? System.Windows.HorizontalAlignment.Left : System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        return border;
    }

    private Border CreateEntryBlock(
        ScheduleEntry entry,
        int rowSpan,
        TimetableLayoutPlan plan,
        bool isCompactAgenda,
        bool isHighlighted,
        bool coversCurrentHourRow)
    {
        var swatch = _resolvedColors.TryGetValue(entry.Id, out var resolved)
            ? resolved
            : BlockColorPalette.Swatches[0];

        var fillBrush = ThemeManager.CreateBrushFromHex(swatch.FillHex);
        var fgBrush = ThemeManager.CreateBrushFromHex(swatch.TextHex, BlockColorPalette.DefaultTextOnDark);
        var subFgBrush = new SolidColorBrush(ThemeManager.ParseColor(swatch.TextHex, BlockColorPalette.DefaultTextOnDark))
        {
            Opacity = 0.88
        };
        subFgBrush.Freeze();

        var isMerged = rowSpan > 1;
        var hasBorderHighlight = isHighlighted || coversCurrentHourRow;

        var outer = new Border
        {
            Margin = new Thickness(0, 0, 1, 1),
            Background = fillBrush,
            BorderBrush = hasBorderHighlight ? ResBrush("BevelLightBrush") : fillBrush,
            BorderThickness = new Thickness(hasBorderHighlight ? 2 : 0),
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = BuildEntryTooltip(entry, swatch)
        };

        var root = new Grid();

        // Optional linked-task badge pinned cleanly to top-right so merged titles stay dead-center
        if (_linkedTaskCounts.TryGetValue(entry.Id, out var taskCount) && taskCount > 0)
        {
            var badge = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(65, 0, 0, 0)),
                Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(0, 2, 3, 0),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top
            };
            var bText = new TextBlock
            {
                Text = taskCount.ToString(),
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = fgBrush
            };
            Typography.SetNumeralAlignment(bText, FontNumeralAlignment.Tabular);
            badge.Child = bText;
            System.Windows.Controls.Panel.SetZIndex(badge, 2);
            root.Children.Add(badge);
        }

        var content = new StackPanel
        {
            Margin = isMerged
                ? new Thickness(6, 3, 6, 3)
                : new Thickness(5, 1, 5, 1),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = isMerged
                ? System.Windows.HorizontalAlignment.Center
                : System.Windows.HorizontalAlignment.Stretch
        };

        var titleTb = new TextBlock
        {
            Text = entry.Title,
            FontSize = isCompactAgenda ? Math.Max(11, plan.TitleFontSize + 0.5) : plan.TitleFontSize,
            FontWeight = FontWeights.SemiBold,
            Foreground = fgBrush,
            TextAlignment = isMerged ? TextAlignment.Center : TextAlignment.Left,
            TextWrapping = isMerged ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        content.Children.Add(titleTb);

        var showMeta = isMerged || isCompactAgenda || plan.ShowSingleRowMeta;
        if (showMeta)
        {
            var metaParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(entry.Location)) metaParts.Add(entry.Location);
            if ((isMerged || isCompactAgenda) && !string.IsNullOrWhiteSpace(entry.Subtitle)) metaParts.Add(entry.Subtitle);

            if (metaParts.Count > 0)
            {
                content.Children.Add(new TextBlock
                {
                    Text = string.Join(" · ", metaParts),
                    FontSize = Math.Max(8.8, plan.TitleFontSize - 1.4),
                    Foreground = subFgBrush,
                    TextAlignment = isMerged ? TextAlignment.Center : TextAlignment.Left,
                    TextWrapping = isMerged ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 1, 0, 0)
                });
            }
        }

        root.Children.Add(content);
        outer.Child = root;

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

    private string BuildEntryTooltip(ScheduleEntry entry, BlockSwatch swatch)
    {
        var span = new MergedSlotSpan(entry.DayOfWeek, entry.StartSlotIndex, entry.EndSlotIndex);
        var lines = new List<string>
        {
            entry.Title,
            SlotSelectionMerger.FormatSpanLabel(span, _allSlots)
        };
        if (!string.IsNullOrWhiteSpace(entry.Location)) lines.Add($"Location: {entry.Location}");
        if (!string.IsNullOrWhiteSpace(entry.Subtitle)) lines.Add(entry.Subtitle);
        if (_categories.TryGetValue(entry.CategoryKey, out var cat)) lines.Add($"Group: {cat.Name}");
        lines.Add($"Color: {swatch.Name}");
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
        var days = _board is not null ? GetOrderedActiveDays(_board) : [a.Day];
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
                border.BorderThickness = new Thickness(1);
            }
            else
            {
                var isCurrentSlot = _showClockHighlight && _currentSlotIndex.HasValue && coord.SlotIndex == _currentSlotIndex.Value;
                RestoreCellBackground(coord);
                border.BorderBrush = isCurrentSlot ? ResBrush("AccentBrush") : ResBrush("RuleBrush");
                border.BorderThickness = isCurrentSlot
                    ? (_effectiveTodayMode ? new Thickness(0, 1, 0, 1) : new Thickness(0, 1, 1, 1))
                    : (_effectiveTodayMode ? new Thickness(0, 0, 0, 1) : new Thickness(0, 0, 1, 1));
            }
        }
    }

    private void RestoreCellBackground(CellCoord coord)
    {
        if (!_cellBorders.TryGetValue(coord, out var border)) return;
        var isCurrentSlot = _showClockHighlight && _currentSlotIndex.HasValue && coord.SlotIndex == _currentSlotIndex.Value;
        var isToday = _showClockHighlight && !_effectiveTodayMode && coord.Day == _lastLocalNow.DayOfWeek;
        border.Background = GetEmptyCellBackground(isCurrentSlot, isToday);
    }

    private static System.Windows.Media.Brush GetEmptyCellBackground(bool isCurrentSlot, bool isToday)
    {
        if (isCurrentSlot && isToday) return ResBrush("SelectionBrush");
        if (isCurrentSlot) return ResBrush("ActiveSlotBrush");
        if (isToday) return ResBrush("TodayColumnBrush");
        return ResBrush("SurfaceBrush");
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
            return;
        }

        SelectionBar.Visibility = Visibility.Collapsed;

        if (_entries.Count == 0)
        {
            EmptyHintText.Text = "Click or drag across empty cells to add a block. Ctrl+click picks multiple cells to fill together.";
            EmptyHintText.Visibility = Visibility.Visible;
        }
        else if (_lastLayoutPlan is not null && !_userTodayMode && _lastLayoutPlan.UseTodayCompactMode)
        {
            EmptyHintText.Text = "Compact Today view to keep text readable · widen window for full week.";
            EmptyHintText.Visibility = Visibility.Visible;
        }
        else if (_lastLayoutPlan is not null && _lastLayoutPlan.AutoTrimmedToFilled)
        {
            EmptyHintText.Text = "Showing filled slots to keep text readable · expand window height for full timetable.";
            EmptyHintText.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyHintText.Visibility = Visibility.Collapsed;
        }
    }

    private void PrevDay_Click(object sender, RoutedEventArgs e)
    {
        _focusedDay = (DayOfWeek)(((int)_focusedDay + 6) % 7);
        RebuildLayout();
    }

    private void NextDay_Click(object sender, RoutedEventArgs e)
    {
        _focusedDay = (DayOfWeek)(((int)_focusedDay + 1) % 7);
        RebuildLayout();
    }

    private void GoToday_Click(object sender, RoutedEventArgs e)
    {
        _focusedDay = DateTime.Now.DayOfWeek;
        RebuildLayout();
    }

    private static List<DayOfWeek> GetOrderedActiveDays(ScheduleBoard board)
    {
        var days = board.ActiveDays.Distinct().OrderBy(SlotSelectionMerger.DaySortOrder).ToList();
        return days.Count > 0
            ? days
            : [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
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
