using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using Xunit;

namespace TableNTaskWidget.Tests;

public class ScheduleClockEngineTests
{
    [Fact]
    public void Evaluate_ReturnsCurrentAndNextEntryWithCountdown()
    {
        var slots = SchedulePresets.CreateUmReguler().Slots;
        var entries = new List<ScheduleEntry>
        {
            new() { Id = "e1", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 1, EndSlotIndex = 2, Title = "Morning Block" },
            new() { Id = "e2", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 4, EndSlotIndex = 4, Title = "Mid Block" }
        };

        var now = new DateTime(2026, 12, 21, 7, 30, 0); // Monday 07:30
        var snap = ScheduleClockEngine.Evaluate(now, slots, entries);

        Assert.NotNull(snap.CurrentSlot);
        Assert.Equal(1, snap.CurrentSlot!.SlotIndex);
        Assert.Equal("e1", snap.CurrentEntry?.Id);
        Assert.Equal(TimeSpan.FromMinutes(20), snap.TimeRemainingInCurrent);
        Assert.Equal("e2", snap.NextEntry?.Id);
        Assert.Equal(TimeSpan.FromMinutes(125), snap.TimeUntilNext); // 09:35 - 07:30
    }

    [Fact]
    public void GetUpcomingEntriesToNotify_MatchesInsideLeadWindow()
    {
        var slots = SchedulePresets.CreateUmReguler().Slots;
        var entries = new List<ScheduleEntry>
        {
            new() { Id = "soon", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 3, EndSlotIndex = 4, Title = "Soon" }, // 08:45
            new() { Id = "later", DayOfWeek = DayOfWeek.Monday, StartSlotIndex = 7, EndSlotIndex = 8, Title = "Later" } // 13:10
        };

        var now = new DateTime(2026, 12, 21, 8, 37, 0);
        var reminders = ScheduleClockEngine.GetUpcomingEntriesToNotify(now, slots, entries, leadMinutes: 10);

        Assert.Single(reminders);
        Assert.Equal("soon", reminders[0].Entry.Id);
    }

    [Fact]
    public void GetVisibleSlots_TrimsUnusedEdgesWithPadding()
    {
        var slots = SchedulePresets.CreateUmReguler().Slots;
        var entries = new List<ScheduleEntry>
        {
            new() { Id = "mid", DayOfWeek = DayOfWeek.Wednesday, StartSlotIndex = 4, EndSlotIndex = 6, Title = "Mid" }
        };

        var visible = ScheduleClockEngine.GetVisibleSlots(slots, entries, currentSlotIndex: null, hideUnusedEdgeSlots: true);
        var indices = visible.Where(s => !s.IsBreak && s.SlotIndex.HasValue).Select(s => s.SlotIndex!.Value).ToList();

        Assert.Equal(3, indices.First());
        Assert.Equal(7, indices.Last());
    }
}
