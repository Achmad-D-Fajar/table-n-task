using TableNTaskWidget.Core.Models;

namespace TableNTaskWidget.Core.Services;

public sealed record CellCoord(DayOfWeek Day, int SlotIndex);

public sealed record MergedSlotSpan(DayOfWeek Day, int StartSlotIndex, int EndSlotIndex)
{
    public int SlotCount => Math.Max(1, EndSlotIndex - StartSlotIndex + 1);
}

public static class SlotSelectionMerger
{
    public static IReadOnlyList<MergedSlotSpan> MergeSelection(
        IEnumerable<CellCoord> selectedCells,
        IReadOnlyList<TimeSlotDefinition> slots)
    {
        var orderedNonBreak = slots
            .Where(s => !s.IsBreak && s.SlotIndex.HasValue)
            .OrderBy(s => s.RowOrder)
            .ToList();

        var validSlotIndices = orderedNonBreak
            .Select(s => s.SlotIndex!.Value)
            .ToHashSet();

        var rowOrderBySlot = orderedNonBreak
            .ToDictionary(s => s.SlotIndex!.Value, s => s.RowOrder);

        var breakRowOrders = slots
            .Where(s => s.IsBreak)
            .Select(s => s.RowOrder)
            .ToList();

        var spans = new List<MergedSlotSpan>();

        foreach (var group in selectedCells
                     .Where(c => validSlotIndices.Contains(c.SlotIndex))
                     .GroupBy(c => c.Day)
                     .OrderBy(g => DaySortOrder(g.Key)))
        {
            var indices = group
                .Select(c => c.SlotIndex)
                .Distinct()
                .OrderBy(i => rowOrderBySlot[i])
                .ToList();

            if (indices.Count == 0) continue;

            var start = indices[0];
            var prev = indices[0];

            for (var i = 1; i < indices.Count; i++)
            {
                var current = indices[i];
                var prevRow = rowOrderBySlot[prev];
                var currRow = rowOrderBySlot[current];
                var hasBreakBetween = breakRowOrders.Any(b => b > prevRow && b < currRow);
                var isContiguous = current == prev + 1 && !hasBreakBetween;

                if (isContiguous)
                {
                    prev = current;
                }
                else
                {
                    spans.Add(new MergedSlotSpan(group.Key, start, prev));
                    start = current;
                    prev = current;
                }
            }

            spans.Add(new MergedSlotSpan(group.Key, start, prev));
        }

        return spans;
    }

    public static IReadOnlyList<ScheduleEntry> FindOverlaps(
        MergedSlotSpan span,
        IEnumerable<ScheduleEntry> existingOnSameBoard) =>
        existingOnSameBoard
            .Where(e => e.DayOfWeek == span.Day &&
                        e.StartSlotIndex <= span.EndSlotIndex &&
                        e.EndSlotIndex >= span.StartSlotIndex)
            .ToList();

    public static int DaySortOrder(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => 1,
        DayOfWeek.Tuesday => 2,
        DayOfWeek.Wednesday => 3,
        DayOfWeek.Thursday => 4,
        DayOfWeek.Friday => 5,
        DayOfWeek.Saturday => 6,
        DayOfWeek.Sunday => 7,
        _ => 8
    };

    public static string ShortDayName(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "Mon",
        DayOfWeek.Tuesday => "Tue",
        DayOfWeek.Wednesday => "Wed",
        DayOfWeek.Thursday => "Thu",
        DayOfWeek.Friday => "Fri",
        DayOfWeek.Saturday => "Sat",
        DayOfWeek.Sunday => "Sun",
        _ => day.ToString()[..3]
    };

    public static string FormatSpanLabel(MergedSlotSpan span, IReadOnlyList<TimeSlotDefinition> slots)
    {
        var startSlot = slots.FirstOrDefault(s => !s.IsBreak && s.SlotIndex == span.StartSlotIndex);
        var endSlot = slots.FirstOrDefault(s => !s.IsBreak && s.SlotIndex == span.EndSlotIndex);
        var dayName = ShortDayName(span.Day);
        var slotPart = span.StartSlotIndex == span.EndSlotIndex
            ? $"Slot {span.StartSlotIndex}"
            : $"Slot {span.StartSlotIndex}–{span.EndSlotIndex}";

        if (startSlot is not null && endSlot is not null)
        {
            return $"{dayName} · {slotPart} ({startSlot.StartTime:HH\\:mm}–{endSlot.EndTime:HH\\:mm})";
        }

        return $"{dayName} · {slotPart}";
    }
}
