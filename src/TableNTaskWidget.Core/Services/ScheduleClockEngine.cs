using TableNTaskWidget.Core.Models;

namespace TableNTaskWidget.Core.Services;

public sealed record ScheduleClockSnapshot(
    TimeSlotDefinition? CurrentSlot,
    ScheduleEntry? CurrentEntry,
    TimeSlotDefinition? NextSlot,
    ScheduleEntry? NextEntry,
    TimeSpan? TimeRemainingInCurrent,
    TimeSpan? TimeUntilNext);

public sealed record UpcomingScheduleReminder(
    ScheduleEntry Entry,
    TimeSlotDefinition StartSlot,
    string EventKey,
    TimeSpan StartsIn);

public static class ScheduleClockEngine
{
    public static ScheduleClockSnapshot Evaluate(
        DateTime localNow,
        IReadOnlyList<TimeSlotDefinition> slots,
        IReadOnlyList<ScheduleEntry> todayEntries)
    {
        var nowTime = TimeOnly.FromDateTime(localNow);
        var ordered = slots.OrderBy(s => s.RowOrder).ToList();

        var currentSlot = ordered.FirstOrDefault(s =>
            nowTime >= s.StartTime && nowTime < s.EndTime);

        ScheduleEntry? currentEntry = null;
        TimeSpan? remaining = null;

        if (currentSlot is not null)
        {
            remaining = currentSlot.EndTime - nowTime;
            if (!currentSlot.IsBreak && currentSlot.SlotIndex.HasValue)
            {
                var idx = currentSlot.SlotIndex.Value;
                currentEntry = todayEntries.FirstOrDefault(e => idx >= e.StartSlotIndex && idx <= e.EndSlotIndex);
            }
        }

        // Find next scheduled entry starting after now
        var activeSlotsByIndex = ordered
            .Where(s => !s.IsBreak && s.SlotIndex.HasValue)
            .ToDictionary(s => s.SlotIndex!.Value);

        ScheduleEntry? nextEntry = null;
        TimeSlotDefinition? nextEntrySlot = null;
        TimeSpan? timeUntilNext = null;

        foreach (var entry in todayEntries.OrderBy(e => e.StartSlotIndex))
        {
            if (!activeSlotsByIndex.TryGetValue(entry.StartSlotIndex, out var startSlot))
            {
                continue;
            }

            if (startSlot.StartTime > nowTime)
            {
                nextEntry = entry;
                nextEntrySlot = startSlot;
                timeUntilNext = startSlot.StartTime - nowTime;
                break;
            }
        }

        // If no upcoming entry, find next non-break slot
        var nextSlot = nextEntrySlot ?? ordered.FirstOrDefault(s => !s.IsBreak && s.StartTime > nowTime);
        if (timeUntilNext is null && nextSlot is not null)
        {
            timeUntilNext = nextSlot.StartTime - nowTime;
        }

        return new ScheduleClockSnapshot(
            CurrentSlot: currentSlot,
            CurrentEntry: currentEntry,
            NextSlot: nextSlot,
            NextEntry: nextEntry,
            TimeRemainingInCurrent: remaining,
            TimeUntilNext: timeUntilNext);
    }

    public static IReadOnlyList<TimeSlotDefinition> GetVisibleSlots(
        IReadOnlyList<TimeSlotDefinition> slots,
        IReadOnlyList<ScheduleEntry> boardEntries,
        int? currentSlotIndex,
        bool hideUnusedEdgeSlots)
    {
        var ordered = slots.OrderBy(s => s.RowOrder).ToList();
        if (!hideUnusedEdgeSlots || ordered.Count <= 4)
        {
            return ordered;
        }

        var activeSlots = ordered.Where(s => !s.IsBreak && s.SlotIndex.HasValue).ToList();
        if (activeSlots.Count == 0)
        {
            return ordered;
        }

        int minIdx;
        int maxIdx;

        if (boardEntries.Count == 0)
        {
            minIdx = activeSlots[0].SlotIndex!.Value;
            maxIdx = activeSlots[Math.Min(activeSlots.Count - 1, 9)].SlotIndex!.Value;
        }
        else
        {
            minIdx = boardEntries.Min(e => e.StartSlotIndex);
            maxIdx = boardEntries.Max(e => e.EndSlotIndex);

            if (currentSlotIndex.HasValue)
            {
                minIdx = Math.Min(minIdx, currentSlotIndex.Value);
                maxIdx = Math.Max(maxIdx, currentSlotIndex.Value);
            }

            minIdx = Math.Max(activeSlots[0].SlotIndex!.Value, minIdx - 1);
            maxIdx = Math.Min(activeSlots[^1].SlotIndex!.Value, maxIdx + 1);
        }

        var minRow = activeSlots.FirstOrDefault(s => s.SlotIndex == minIdx)?.RowOrder ?? ordered[0].RowOrder;
        var maxRow = activeSlots.FirstOrDefault(s => s.SlotIndex == maxIdx)?.RowOrder ?? ordered[^1].RowOrder;

        var sliced = ordered.Where(s => s.RowOrder >= minRow && s.RowOrder <= maxRow).ToList();

        // Trim leading or trailing break rows so edges stay clean.
        while (sliced.Count > 0 && sliced[0].IsBreak)
        {
            sliced.RemoveAt(0);
        }
        while (sliced.Count > 0 && sliced[^1].IsBreak)
        {
            sliced.RemoveAt(sliced.Count - 1);
        }

        return sliced.Count > 0 ? sliced : ordered;
    }

    public static IReadOnlyList<UpcomingScheduleReminder> GetUpcomingEntriesToNotify(
        DateTime localNow,
        IReadOnlyList<TimeSlotDefinition> slots,
        IReadOnlyList<ScheduleEntry> todayEntries,
        int leadMinutes)
    {
        if (leadMinutes <= 0 || todayEntries.Count == 0)
        {
            return [];
        }

        var nowTime = TimeOnly.FromDateTime(localNow);
        var dateStamp = localNow.ToString("yyyy-MM-dd");
        var slotMap = slots
            .Where(s => !s.IsBreak && s.SlotIndex.HasValue)
            .ToDictionary(s => s.SlotIndex!.Value);

        var reminders = new List<UpcomingScheduleReminder>();

        foreach (var entry in todayEntries)
        {
            if (!slotMap.TryGetValue(entry.StartSlotIndex, out var startSlot))
            {
                continue;
            }

            var diff = startSlot.StartTime - nowTime;
            if (diff > TimeSpan.Zero && diff <= TimeSpan.FromMinutes(leadMinutes))
            {
                var key = $"sched:{entry.Id}:{dateStamp}:{entry.StartSlotIndex}";
                reminders.Add(new UpcomingScheduleReminder(entry, startSlot, key, diff));
            }
        }

        return reminders;
    }

    public static string FormatCountdown(TimeSpan span)
    {
        var totalMinutes = (int)Math.Ceiling(span.TotalMinutes);
        if (totalMinutes <= 0) return "now";
        if (totalMinutes < 60) return $"{totalMinutes}m";
        var hours = totalMinutes / 60;
        var mins = totalMinutes % 60;
        return mins == 0 ? $"{hours}h" : $"{hours}h {mins}m";
    }
}
