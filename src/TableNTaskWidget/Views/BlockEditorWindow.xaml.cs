using System.Windows;
using System.Windows.Controls;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using TableNTaskWidget.Services;
using TableNTaskWidget.ViewModels;

namespace TableNTaskWidget.Views;

public partial class BlockEditorWindow : Window
{
    private readonly ScheduleEntry? _existingEntry;
    private readonly IReadOnlyList<MergedSlotSpan>? _spans;
    private readonly IReadOnlyList<TimeSlotDefinition> _slots;
    private readonly IReadOnlyList<DayOfWeek> _activeDays;
    private readonly HashSet<string> _neighborColors;
    private readonly List<Border> _swatchBorders = [];
    private string _selectedColorHex = string.Empty; // empty = Auto

    public ScheduleEntry? ResultEntry { get; private set; }
    public bool DeleteRequested { get; private set; }
    public bool AddLinkedTaskRequested { get; private set; }

    public BlockEditorWindow(
        IReadOnlyList<CategoryDefinition> categories,
        IReadOnlyList<TimeSlotDefinition> slots,
        IReadOnlyList<DayOfWeek> activeDays,
        ScheduleEntry? existingEntry = null,
        IReadOnlyList<MergedSlotSpan>? selectedSpans = null,
        IEnumerable<string>? neighborColors = null,
        bool allowLinkedTaskButton = true)
    {
        InitializeComponent();

        _existingEntry = existingEntry;
        _spans = selectedSpans;
        _slots = slots;
        _neighborColors = new HashSet<string>(neighborColors ?? [], StringComparer.OrdinalIgnoreCase);
        _activeDays = activeDays.Count > 0
            ? activeDays.Distinct().OrderBy(SlotSelectionMerger.DaySortOrder).ToList()
            : [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

        var catOptions = categories.Select(c => new ComboOption { Key = c.Key, Label = c.Name }).ToList();
        if (catOptions.Count == 0) catOptions.Add(new ComboOption { Key = "general", Label = "General" });
        CategoryCombo.ItemsSource = catOptions;

        if (existingEntry is not null)
        {
            Title = "Edit Schedule Block";
            HeaderText.Text = "Edit schedule block";
            SingleSpanPanel.Visibility = Visibility.Visible;
            DeleteButton.Visibility = Visibility.Visible;
            AddLinkedTaskButton.Visibility = allowLinkedTaskButton ? Visibility.Visible : Visibility.Collapsed;

            var dayOpts = _activeDays.Select(d => new ComboOption { Key = ((int)d).ToString(), Label = d.ToString() }).ToList();
            if (!dayOpts.Any(o => o.Key == ((int)existingEntry.DayOfWeek).ToString()))
            {
                dayOpts.Add(new ComboOption { Key = ((int)existingEntry.DayOfWeek).ToString(), Label = existingEntry.DayOfWeek.ToString() });
            }
            DayCombo.ItemsSource = dayOpts;
            DayCombo.SelectedItem = dayOpts.FirstOrDefault(o => o.Key == ((int)existingEntry.DayOfWeek).ToString()) ?? dayOpts[0];

            var slotOpts = _slots
                .Where(s => !s.IsBreak && s.SlotIndex.HasValue)
                .OrderBy(s => s.RowOrder)
                .Select(s => new ComboOption { Key = s.SlotIndex!.Value.ToString(), Label = $"{s.Label} ({s.StartTime:HH\\:mm})" })
                .ToList();
            StartSlotCombo.ItemsSource = slotOpts;
            EndSlotCombo.ItemsSource = slotOpts;
            StartSlotCombo.SelectedItem = slotOpts.FirstOrDefault(o => o.Key == existingEntry.StartSlotIndex.ToString()) ?? slotOpts.FirstOrDefault();
            EndSlotCombo.SelectedItem = slotOpts.FirstOrDefault(o => o.Key == existingEntry.EndSlotIndex.ToString()) ?? slotOpts.FirstOrDefault();

            TitleBox.Text = existingEntry.Title;
            LocationBox.Text = existingEntry.Location;
            SubtitleBox.Text = existingEntry.Subtitle;
            _selectedColorHex = existingEntry.ColorOverride;
            CategoryCombo.SelectedItem = catOptions.FirstOrDefault(o => string.Equals(o.Key, existingEntry.CategoryKey, StringComparison.OrdinalIgnoreCase)) ?? catOptions[0];

            var currentSpan = new MergedSlotSpan(existingEntry.DayOfWeek, existingEntry.StartSlotIndex, existingEntry.EndSlotIndex);
            SpanSummaryText.Text = SlotSelectionMerger.FormatSpanLabel(currentSpan, _slots);
        }
        else
        {
            Title = "Add Schedule Block";
            HeaderText.Text = selectedSpans is { Count: > 1 }
                ? $"Fill {selectedSpans.Count} merged schedule blocks"
                : "Add schedule block";

            if (selectedSpans is { Count: > 0 })
            {
                SpanSummaryText.Text = string.Join(Environment.NewLine,
                    selectedSpans.Select(s => SlotSelectionMerger.FormatSpanLabel(s, _slots)));
            }
            CategoryCombo.SelectedIndex = 0;
        }

        BuildColorSwatches();
        Loaded += (_, _) => TitleBox.Focus();
    }

    private void BuildColorSwatches()
    {
        ColorSwatchesPanel.Children.Clear();
        _swatchBorders.Clear();

        // "Auto" chip
        var autoBorder = new Border
        {
            Tag = string.Empty,
            Background = (System.Windows.Media.Brush)FindResource("SurfaceAltBrush"),
            Padding = new Thickness(7, 2, 7, 2),
            Margin = new Thickness(0, 0, 5, 4),
            Height = 22,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Auto-pick a color that does not match any touching block",
            Child = new TextBlock
            {
                Text = "Auto",
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (System.Windows.Media.Brush)FindResource("InkPrimaryBrush")
            }
        };
        autoBorder.MouseLeftButtonUp += Swatch_Click;
        _swatchBorders.Add(autoBorder);
        ColorSwatchesPanel.Children.Add(autoBorder);

        foreach (var swatch in BlockColorPalette.Swatches)
        {
            var usedByNeighbor = _neighborColors.Contains(swatch.FillHex);
            var tip = usedByNeighbor
                ? $"{swatch.Name} (used by an adjacent block — will auto-adjust to prevent touching)"
                : swatch.Name;

            var tile = new Border
            {
                Tag = swatch.FillHex,
                Width = 22,
                Height = 22,
                Margin = new Thickness(0, 0, 5, 4),
                Background = ThemeManager.CreateBrushFromHex(swatch.FillHex),
                Cursor = System.Windows.Input.Cursors.Hand,
                Opacity = usedByNeighbor ? 0.52 : 1.0,
                ToolTip = tip
            };
            tile.MouseLeftButtonUp += Swatch_Click;
            _swatchBorders.Add(tile);
            ColorSwatchesPanel.Children.Add(tile);
        }

        UpdateSwatchSelectionVisuals();
    }

    private void Swatch_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not Border { Tag: string hex }) return;
        _selectedColorHex = hex;
        UpdateSwatchSelectionVisuals();
    }

    private void UpdateSwatchSelectionVisuals()
    {
        var accent = (System.Windows.Media.Brush)FindResource("InkPrimaryBrush");
        var rule = (System.Windows.Media.Brush)FindResource("BevelDarkBrush");

        foreach (var b in _swatchBorders)
        {
            var hex = (b.Tag as string) ?? string.Empty;
            var isSelected = string.Equals(hex, _selectedColorHex, StringComparison.OrdinalIgnoreCase);
            b.BorderBrush = isSelected ? accent : rule;
            b.BorderThickness = new Thickness(isSelected ? 2 : 1);
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var title = TitleBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            ValidationText.Text = "Please enter a title for this block.";
            ValidationText.Visibility = Visibility.Visible;
            TitleBox.Focus();
            return;
        }

        var catKey = (CategoryCombo.SelectedItem as ComboOption)?.Key ?? "general";

        if (_existingEntry is not null)
        {
            var day = (DayOfWeek)int.Parse((DayCombo.SelectedItem as ComboOption)?.Key ?? ((int)_existingEntry.DayOfWeek).ToString());
            var startSlot = int.Parse((StartSlotCombo.SelectedItem as ComboOption)?.Key ?? _existingEntry.StartSlotIndex.ToString());
            var endSlot = int.Parse((EndSlotCombo.SelectedItem as ComboOption)?.Key ?? _existingEntry.EndSlotIndex.ToString());
            if (endSlot < startSlot) (startSlot, endSlot) = (endSlot, startSlot);

            ResultEntry = new ScheduleEntry
            {
                Id = _existingEntry.Id,
                BoardId = _existingEntry.BoardId,
                DayOfWeek = day,
                StartSlotIndex = startSlot,
                EndSlotIndex = endSlot,
                Title = title,
                Location = LocationBox.Text.Trim(),
                Subtitle = SubtitleBox.Text.Trim(),
                CategoryKey = catKey,
                ColorOverride = _selectedColorHex
            };
        }
        else
        {
            var firstSpan = _spans?.FirstOrDefault() ?? new MergedSlotSpan(DayOfWeek.Monday, 1, 1);
            ResultEntry = new ScheduleEntry
            {
                DayOfWeek = firstSpan.Day,
                StartSlotIndex = firstSpan.StartSlotIndex,
                EndSlotIndex = firstSpan.EndSlotIndex,
                Title = title,
                Location = LocationBox.Text.Trim(),
                Subtitle = SubtitleBox.Text.Trim(),
                CategoryKey = catKey,
                ColorOverride = _selectedColorHex
            };
        }

        DialogResult = true;
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        DeleteRequested = true;
        DialogResult = true;
    }

    private void AddLinkedTaskButton_Click(object sender, RoutedEventArgs e)
    {
        AddLinkedTaskRequested = true;
        DialogResult = true;
    }
}
