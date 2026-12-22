using TableNTaskWidget.Core.Data;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using Xunit;

namespace TableNTaskWidget.Tests;

public class ScheduledUpdateEngineTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PlannerRepository _repo;

    public ScheduledUpdateEngineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"TableNTaskSchedTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _repo = new PlannerRepository(Path.Combine(_tempDir, "test.db"));
    }

    [Theory]
    [InlineData(2026, 12, 21, 2026, 12, 28)] // Monday -> next Monday (+7)
    [InlineData(2026, 12, 22, 2026, 12, 28)] // Tuesday -> next Monday (+6)
    [InlineData(2026, 12, 23, 2026, 12, 28)] // Wednesday -> next Monday (+5)
    [InlineData(2026, 12, 27, 2026, 12, 28)] // Sunday -> next Monday (+1)
    public void GetNextWeekDate_DefaultsToMondayNextWeek(int y, int m, int d, int ey, int em, int ed)
    {
        var result = ScheduledUpdateEngine.GetNextWeekDate(new DateOnly(y, m, d), DayOfWeek.Monday);
        Assert.Equal(new DateOnly(ey, em, ed), result);
    }

    [Fact]
    public void GetNextWeekDate_SupportsOptionalStartDayOffset()
    {
        var today = new DateOnly(2026, 12, 23); // Wednesday
        Assert.Equal(new DateOnly(2026, 12, 30), ScheduledUpdateEngine.GetNextWeekDate(today, DayOfWeek.Wednesday));
        Assert.Equal(new DateOnly(2027, 1, 3), ScheduledUpdateEngine.GetNextWeekDate(today, DayOfWeek.Sunday));
    }

    [Fact]
    public void ApplyDueUpdates_AppliesDueAndLeavesFuturePending_UnlinkingTasksOnReplace()
    {
        var board = _repo.GetBoards().Single();
        var oldEntry = _repo.SaveMergedEntries(
            board.Id,
            [new MergedSlotSpan(DayOfWeek.Monday, 1, 2)],
            new ScheduleEntry { Title = "Old Block", CategoryKey = "study" }).Single();

        _repo.UpsertTask(new TaskItem
        {
            Id = "linked-1",
            Title = "Homework",
            TaskType = "Task",
            BoardId = board.Id,
            ScheduleEntryId = oldEntry.Id
        });

        var dueUpdate = new ScheduledBoardUpdate
        {
            Id = "upd-due",
            BoardId = board.Id,
            EffectiveDate = new DateOnly(2026, 12, 23),
            Label = "Puasa Switch",
            PresetKey = SchedulePresets.UmPuasaKey,
            ActiveDays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday],
            Slots = SchedulePresets.CreateUmPuasa().Slots,
            ReplaceEntries = true,
            Entries =
            [
                new ScheduleEntry { Id = "new-1", BoardId = board.Id, DayOfWeek = DayOfWeek.Tuesday, StartSlotIndex = 2, EndSlotIndex = 3, Title = "New Block", CategoryKey = "work" }
            ]
        };

        var futureUpdate = new ScheduledBoardUpdate
        {
            Id = "upd-future",
            BoardId = board.Id,
            EffectiveDate = new DateOnly(2027, 1, 4),
            Label = "Future Switch",
            PresetKey = SchedulePresets.HourlyDayKey,
            Slots = SchedulePresets.CreateHourlyDay().Slots,
            ReplaceEntries = false
        };

        _repo.UpsertScheduledUpdate(dueUpdate);
        _repo.UpsertScheduledUpdate(futureUpdate);

        var applied = ScheduledUpdateEngine.ApplyDueUpdates(_repo, new DateOnly(2026, 12, 23));

        Assert.Single(applied);
        Assert.Equal("upd-due", applied[0].Id);

        var updatedBoard = _repo.GetBoard(board.Id)!;
        Assert.Equal(SchedulePresets.UmPuasaKey, updatedBoard.ActivePresetKey);
        Assert.Equal(4, updatedBoard.ActiveDays.Count);

        var entries = _repo.GetEntriesForBoard(board.Id);
        Assert.Single(entries);
        Assert.Equal("New Block", entries[0].Title);

        // Task survives, unlinked cleanly
        var task = _repo.GetAllTasks().Single();
        Assert.Equal("linked-1", task.Id);
        Assert.Null(task.ScheduleEntryId);

        // Future update stays pending
        var remaining = _repo.GetScheduledUpdates(board.Id, includeApplied: false);
        Assert.Single(remaining);
        Assert.Equal("upd-future", remaining[0].Id);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true);
        }
        catch { }
    }
}
