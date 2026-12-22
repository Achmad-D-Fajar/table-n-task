using TableNTaskWidget.Core.Data;
using TableNTaskWidget.Core.Models;

namespace TableNTaskWidget.Core.Services;

public static class ScheduledUpdateEngine
{
    public static DateOnly GetNextWeekDate(DateOnly today, DayOfWeek targetDay = DayOfWeek.Monday)
    {
        var daysUntilNextMonday = ((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7;
        if (daysUntilNextMonday == 0)
        {
            daysUntilNextMonday = 7;
        }

        var nextMonday = today.AddDays(daysUntilNextMonday);
        var offset = SlotSelectionMerger.DaySortOrder(targetDay) - 1;
        return nextMonday.AddDays(offset);
    }

    public static IReadOnlyList<ScheduledBoardUpdate> ApplyDueUpdates(PlannerRepository repo, DateOnly today)
    {
        var pending = repo.GetScheduledUpdates(includeApplied: false)
            .Where(u => u.EffectiveDate <= today)
            .OrderBy(u => u.EffectiveDate)
            .ThenBy(u => u.CreatedAtUtc)
            .ToList();

        var applied = new List<ScheduledBoardUpdate>();

        foreach (var update in pending)
        {
            var board = repo.GetBoard(update.BoardId);
            if (board is null)
            {
                repo.MarkScheduledUpdateApplied(update.Id, DateTime.UtcNow);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(update.PresetKey))
            {
                board.ActivePresetKey = update.PresetKey;
            }

            if (update.ActiveDays.Count > 0)
            {
                board.ActiveDays = update.ActiveDays.Distinct().OrderBy(SlotSelectionMerger.DaySortOrder).ToList();
            }

            repo.UpsertBoard(board);

            if (update.Slots.Count > 0)
            {
                repo.SaveBoardTimeSlots(board.Id, update.Slots);
            }

            if (update.ReplaceEntries)
            {
                repo.ReplaceAllEntriesForBoard(board.Id, update.Entries);
            }

            var appliedAt = DateTime.UtcNow;
            repo.MarkScheduledUpdateApplied(update.Id, appliedAt);
            update.IsApplied = true;
            update.AppliedAtUtc = appliedAt;
            applied.Add(update);
        }

        return applied;
    }
}
