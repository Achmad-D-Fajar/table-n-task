using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using Xunit;

namespace TableNTaskWidget.Tests;

public class TimetableLayoutEngineTests
{
    private static readonly DayOfWeek[] Week =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday
    ];

    [Fact]
    public void ComputeLayout_ShowsWholeTableWithoutScrollWhenTallEnough()
    {
        var slots = SchedulePresets.CreateUmReguler().Slots;
        var entries = new List<ScheduleEntry>
        {
            new() { Id = "e1", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 3, EndSlotIndex = 5, Title = "Class" }
        };

        var plan = TimetableLayoutEngine.ComputeLayout(
            viewportWidth: 700,
            viewportHeight: 520,
            slots, entries, Week,
            currentSlotIndex: null,
            userTrimEnabled: false,
            userTodayMode: false);

        Assert.False(plan.UseTodayCompactMode);
        Assert.False(plan.AutoTrimmedToFilled);
        Assert.False(plan.NeedsVerticalScroll);
        Assert.Equal(slots.Count, plan.VisibleSlots.Count);
    }

    [Fact]
    public void ComputeLayout_AutoTrimsToFilledBeforeScrollingWhenHeightTight()
    {
        var slots = SchedulePresets.CreateUmReguler().Slots; // 14 slots + 2 breaks
        var entries = new List<ScheduleEntry>
        {
            new() { Id = "e1", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 3, EndSlotIndex = 5, Title = "A" },
            new() { Id = "e2", DayOfWeek = DayOfWeek.Wednesday, StartSlotIndex = 7, EndSlotIndex = 8, Title = "B" }
        };

        // 260px height cannot fit all 14 slots at >=22px, so it should auto-trim to slots 3..8
        var plan = TimetableLayoutEngine.ComputeLayout(
            viewportWidth: 700,
            viewportHeight: 260,
            slots, entries, Week,
            currentSlotIndex: null,
            userTrimEnabled: false,
            userTodayMode: false);

        Assert.True(plan.AutoTrimmedToFilled);
        Assert.False(plan.NeedsVerticalScroll);
        var active = plan.VisibleSlots.Where(s => !s.IsBreak && s.SlotIndex.HasValue).Select(s => s.SlotIndex!.Value).ToList();
        Assert.Equal(3, active.First());
        Assert.Equal(8, active.Last());
    }

    [Fact]
    public void ComputeLayout_EnablesScrollAtMinReadableHeightWhenEvenFilledExceedsSpace()
    {
        var slots = SchedulePresets.CreateUmReguler().Slots;
        var entries = new List<ScheduleEntry>
        {
            new() { Id = "e1", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 1, EndSlotIndex = 14, Title = "All day" }
        };

        var plan = TimetableLayoutEngine.ComputeLayout(
            viewportWidth: 700,
            viewportHeight: 160,
            slots, entries, Week,
            currentSlotIndex: null,
            userTrimEnabled: false,
            userTodayMode: false);

        Assert.Equal(TimetableLayoutEngine.MinReadableSlotHeight, plan.SlotHeight);
        Assert.True(plan.NeedsVerticalScroll);
    }

    [Fact]
    public void ComputeLayout_AutoSwitchesToTodayWhenTooNarrowForWeeklyColumns()
    {
        var slots = SchedulePresets.CreateUmReguler().Slots;
        var plan = TimetableLayoutEngine.ComputeLayout(
            viewportWidth: 360,
            viewportHeight: 450,
            slots, [], Week,
            currentSlotIndex: null,
            userTrimEnabled: false,
            userTodayMode: false);

        Assert.True(plan.UseTodayCompactMode);
    }
}
