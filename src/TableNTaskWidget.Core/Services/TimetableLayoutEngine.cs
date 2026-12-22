using TableNTaskWidget.Core.Models;

namespace TableNTaskWidget.Core.Services;

public sealed record TimetableLayoutPlan(
    IReadOnlyList<TimeSlotDefinition> VisibleSlots,
    bool UseTodayCompactMode,
    bool AutoTrimmedToFilled,
    double HeaderHeight,
    double SlotHeight,
    double BreakHeight,
    double TimeColWidth,
    double TitleFontSize,
    bool ShowSingleLineTimeLabel,
    bool ShowSingleRowMeta,
    bool NeedsVerticalScroll);

public static class TimetableLayoutEngine
{
    public const double MinReadableSlotHeight = 22.0;
    public const double MaxSlotHeight = 42.0;
    public const double MinBreakHeight = 15.0;
    public const double MaxBreakHeight = 22.0;
    public const double MinDayColWidth = 64.0;

    public static TimetableLayoutPlan ComputeLayout(
        double viewportWidth,
        double viewportHeight,
        IReadOnlyList<TimeSlotDefinition> allSlots,
        IReadOnlyList<ScheduleEntry> entries,
        IReadOnlyList<DayOfWeek> activeDays,
        int? currentSlotIndex,
        bool userTrimEnabled,
        bool userTodayMode)
    {
        var ordered = allSlots.OrderBy(s => s.RowOrder).ToList();
        var dayCount = Math.Max(1, activeDays.Count);

        var timeColWidth = viewportWidth > 0 && viewportWidth < 540 ? 68.0 : 82.0;
        var minWeekWidth = timeColWidth + dayCount * MinDayColWidth;
        var useTodayMode = userTodayMode || (viewportWidth > 40 && viewportWidth < minWeekWidth);

        var headerHeight = viewportHeight > 0 && viewportHeight < 360 ? 22.0 : 26.0;
        if (useTodayMode) headerHeight = 0;

        var candidateSlots = userTrimEnabled
            ? ScheduleClockEngine.GetVisibleSlots(ordered, entries, currentSlotIndex, hideUnusedEdgeSlots: true).ToList()
            : ordered;

        var autoTrimmed = false;

        if (!userTrimEnabled && viewportHeight > 80 && entries.Count > 0)
        {
            var fullMinHeight = CalculateMinHeight(candidateSlots, headerHeight);
            if (fullMinHeight > viewportHeight)
            {
                var filledSlots = SliceExactlyToFilled(ordered, entries, currentSlotIndex);
                if (filledSlots.Count < candidateSlots.Count)
                {
                    candidateSlots = filledSlots;
                    autoTrimmed = true;
                }
            }
        }

        var regularCount = Math.Max(1, candidateSlots.Count(s => !s.IsBreak));
        var breakCount = candidateSlots.Count(s => s.IsBreak);

        double slotHeight;
        double breakHeight;
        bool needsScroll;

        if (viewportHeight > 80)
        {
            var targetBreakHeight = Math.Clamp(viewportHeight * 0.045, MinBreakHeight, MaxBreakHeight);
            var remaining = viewportHeight - headerHeight - breakCount * targetBreakHeight - 2;
            var idealSlot = remaining / regularCount;

            if (idealSlot < MinReadableSlotHeight)
            {
                targetBreakHeight = MinBreakHeight;
                remaining = viewportHeight - headerHeight - breakCount * targetBreakHeight - 2;
                idealSlot = remaining / regularCount;
            }

            if (idealSlot >= MinReadableSlotHeight)
            {
                breakHeight = targetBreakHeight;
                slotHeight = Math.Clamp(idealSlot, MinReadableSlotHeight, MaxSlotHeight);
                needsScroll = false;
            }
            else
            {
                breakHeight = MinBreakHeight;
                slotHeight = MinReadableSlotHeight;
                needsScroll = true;
            }
        }
        else
        {
            breakHeight = 20.0;
            slotHeight = 32.0;
            needsScroll = true;
        }

        var titleFontSize = slotHeight < 26 ? 9.5 : slotHeight < 32 ? 10.5 : 11.2;
        var showSingleLineTime = slotHeight < 27;
        var showSingleRowMeta = slotHeight >= 31;

        return new TimetableLayoutPlan(
            VisibleSlots: candidateSlots,
            UseTodayCompactMode: useTodayMode,
            AutoTrimmedToFilled: autoTrimmed,
            HeaderHeight: headerHeight,
            SlotHeight: Math.Round(slotHeight, 1),
            BreakHeight: Math.Round(breakHeight, 1),
            TimeColWidth: timeColWidth,
            TitleFontSize: titleFontSize,
            ShowSingleLineTimeLabel: showSingleLineTime,
            ShowSingleRowMeta: showSingleRowMeta,
            NeedsVerticalScroll: needsScroll);
    }

    private static double CalculateMinHeight(IReadOnlyList<TimeSlotDefinition> slots, double headerHeight)
    {
        var regular = slots.Count(s => !s.IsBreak);
        var breaks = slots.Count(s => s.IsBreak);
        return headerHeight + regular * MinReadableSlotHeight + breaks * MinBreakHeight + 2;
    }

    private static List<TimeSlotDefinition> SliceExactlyToFilled(
        List<TimeSlotDefinition> ordered,
        IReadOnlyList<ScheduleEntry> entries,
        int? currentSlotIndex)
    {
        var activeSlots = ordered.Where(s => !s.IsBreak && s.SlotIndex.HasValue).ToList();
        if (activeSlots.Count == 0 || entries.Count == 0)
        {
            return ordered;
        }

        var minIdx = entries.Min(e => e.StartSlotIndex);
        var maxIdx = entries.Max(e => e.EndSlotIndex);

        if (currentSlotIndex.HasValue)
        {
            minIdx = Math.Min(minIdx, currentSlotIndex.Value);
            maxIdx = Math.Max(maxIdx, currentSlotIndex.Value);
        }

        var minRow = activeSlots.FirstOrDefault(s => s.SlotIndex == minIdx)?.RowOrder ?? ordered[0].RowOrder;
        var maxRow = activeSlots.FirstOrDefault(s => s.SlotIndex == maxIdx)?.RowOrder ?? ordered[^1].RowOrder;

        var sliced = ordered.Where(s => s.RowOrder >= minRow && s.RowOrder <= maxRow).ToList();
        while (sliced.Count > 0 && sliced[0].IsBreak) sliced.RemoveAt(0);
        while (sliced.Count > 0 && sliced[^1].IsBreak) sliced.RemoveAt(sliced.Count - 1);
        return sliced.Count > 0 ? sliced : ordered;
    }
}
