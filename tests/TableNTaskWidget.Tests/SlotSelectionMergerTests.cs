using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using Xunit;

namespace TableNTaskWidget.Tests;

public class SlotSelectionMergerTests
{
    [Fact]
    public void MergeSelection_MergesContiguousVerticalCells()
    {
        var slots = SchedulePresets.CreateUmReguler().Slots;
        var selected = new[]
        {
            new CellCoord(DayOfWeek.Monday, 3),
            new CellCoord(DayOfWeek.Monday, 1),
            new CellCoord(DayOfWeek.Monday, 2)
        };

        var spans = SlotSelectionMerger.MergeSelection(selected, slots);

        Assert.Single(spans);
        Assert.Equal(DayOfWeek.Monday, spans[0].Day);
        Assert.Equal(1, spans[0].StartSlotIndex);
        Assert.Equal(3, spans[0].EndSlotIndex);
    }

    [Fact]
    public void MergeSelection_SplitsAcrossBreakRow()
    {
        var slots = SchedulePresets.CreateUmReguler().Slots;
        // Break sits between Slot 6 and Slot 7 in UM Reguler
        var selected = new[]
        {
            new CellCoord(DayOfWeek.Tuesday, 5),
            new CellCoord(DayOfWeek.Tuesday, 6),
            new CellCoord(DayOfWeek.Tuesday, 7),
            new CellCoord(DayOfWeek.Tuesday, 8)
        };

        var spans = SlotSelectionMerger.MergeSelection(selected, slots);

        Assert.Equal(2, spans.Count);
        Assert.Equal(new MergedSlotSpan(DayOfWeek.Tuesday, 5, 6), spans[0]);
        Assert.Equal(new MergedSlotSpan(DayOfWeek.Tuesday, 7, 8), spans[1]);
    }

    [Fact]
    public void MergeSelection_HandlesMultipleDaysAndGaps()
    {
        var slots = SchedulePresets.CreateHourlyDay().Slots;
        var selected = new[]
        {
            new CellCoord(DayOfWeek.Wednesday, 1),
            new CellCoord(DayOfWeek.Wednesday, 2),
            new CellCoord(DayOfWeek.Wednesday, 4),
            new CellCoord(DayOfWeek.Monday, 2),
            new CellCoord(DayOfWeek.Monday, 3)
        };

        var spans = SlotSelectionMerger.MergeSelection(selected, slots);

        Assert.Equal(3, spans.Count);
        Assert.Equal(new MergedSlotSpan(DayOfWeek.Monday, 2, 3), spans[0]);
        Assert.Equal(new MergedSlotSpan(DayOfWeek.Wednesday, 1, 2), spans[1]);
        Assert.Equal(new MergedSlotSpan(DayOfWeek.Wednesday, 4, 4), spans[2]);
    }

    [Fact]
    public void FindOverlaps_DetectsIntersectingRanges()
    {
        var existing = new[]
        {
            new ScheduleEntry { Id = "a", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 1, EndSlotIndex = 2, Title = "A" },
            new ScheduleEntry { Id = "b", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 4, EndSlotIndex = 5, Title = "B" },
            new ScheduleEntry { Id = "c", DayOfWeek = DayOfWeek.Tuesday, StartSlotIndex = 2, EndSlotIndex = 4, Title = "C" }
        };

        var overlaps = SlotSelectionMerger.FindOverlaps(new MergedSlotSpan(DayOfWeek.Monday, 2, 4), existing);

        Assert.Equal(2, overlaps.Count);
        Assert.Contains(overlaps, o => o.Id == "a");
        Assert.Contains(overlaps, o => o.Id == "b");
    }
}
