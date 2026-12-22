using TableNTaskWidget.Core.Services;
using Xunit;

namespace TableNTaskWidget.Tests;

public class SchedulePresetsTests
{
    [Fact]
    public void UmReguler_HasExact14SlotsAnd2Breaks()
    {
        var preset = SchedulePresets.GetByKey(SchedulePresets.UmRegulerKey);
        var active = preset.Slots.Where(s => !s.IsBreak).ToList();
        var breaks = preset.Slots.Where(s => s.IsBreak).ToList();

        Assert.Equal(14, active.Count);
        Assert.Equal(2, breaks.Count);

        Assert.Equal(new TimeOnly(7, 0), active[0].StartTime);
        Assert.Equal(new TimeOnly(7, 50), active[0].EndTime);
        Assert.Equal(new TimeOnly(8, 45), active[2].StartTime);
        Assert.Equal(new TimeOnly(11, 20), active[5].StartTime);
        Assert.Equal(new TimeOnly(12, 10), active[5].EndTime);

        Assert.Equal(new TimeOnly(12, 10), breaks[0].StartTime);
        Assert.Equal(new TimeOnly(13, 10), breaks[0].EndTime);
        Assert.Equal(new TimeOnly(16, 35), breaks[1].StartTime);
        Assert.Equal(new TimeOnly(18, 15), breaks[1].EndTime);

        Assert.Equal(new TimeOnly(13, 10), active[6].StartTime);
        Assert.Equal(new TimeOnly(18, 15), active[10].StartTime);
        Assert.Equal(new TimeOnly(20, 50), active[13].StartTime);
        Assert.Equal(new TimeOnly(21, 40), active[13].EndTime);
    }

    [Fact]
    public void UmPuasa_HasExact14SlotsAnd2Breaks()
    {
        var preset = SchedulePresets.GetByKey(SchedulePresets.UmPuasaKey);
        var active = preset.Slots.Where(s => !s.IsBreak).ToList();
        var breaks = preset.Slots.Where(s => s.IsBreak).ToList();

        Assert.Equal(14, active.Count);
        Assert.Equal(2, breaks.Count);

        Assert.Equal(new TimeOnly(7, 30), active[0].StartTime);
        Assert.Equal(new TimeOnly(8, 5), active[0].EndTime);
        Assert.Equal(new TimeOnly(11, 0), active[6].StartTime);
        Assert.Equal(new TimeOnly(11, 35), active[6].EndTime);

        Assert.Equal(new TimeOnly(11, 35), breaks[0].StartTime);
        Assert.Equal(new TimeOnly(13, 0), breaks[0].EndTime);
        Assert.Equal(new TimeOnly(14, 45), breaks[1].StartTime);
        Assert.Equal(new TimeOnly(15, 15), breaks[1].EndTime);

        Assert.Equal(new TimeOnly(13, 0), active[7].StartTime);
        Assert.Equal(new TimeOnly(15, 15), active[10].StartTime);
        Assert.Equal(new TimeOnly(16, 45), active[13].StartTime);
        Assert.Equal(new TimeOnly(17, 15), active[13].EndTime);
    }

    [Theory]
    [InlineData(SchedulePresets.HourlyDayKey)]
    [InlineData(SchedulePresets.Workday9To5Key)]
    [InlineData(SchedulePresets.Blocks90MinKey)]
    [InlineData(SchedulePresets.DayPartsKey)]
    public void GeneralPresets_HaveValidOrderedNonOverlappingTimes(string presetKey)
    {
        var preset = SchedulePresets.GetByKey(presetKey);
        Assert.Equal(presetKey, preset.Key);
        Assert.NotEmpty(preset.Slots);

        for (var i = 0; i < preset.Slots.Count; i++)
        {
            var slot = preset.Slots[i];
            Assert.True(slot.EndTime > slot.StartTime, $"{presetKey} slot {slot.Label} end must be > start");
            if (i > 0)
            {
                Assert.True(slot.StartTime >= preset.Slots[i - 1].EndTime, $"{presetKey} overlaps at row {i + 1}");
            }
        }
    }
}
