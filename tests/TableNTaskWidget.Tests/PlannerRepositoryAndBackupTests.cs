using TableNTaskWidget.Core.Data;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using Xunit;

namespace TableNTaskWidget.Tests;

public class PlannerRepositoryAndBackupTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PlannerRepository _repo;

    public PlannerRepositoryAndBackupTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"TableNTaskTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _repo = new PlannerRepository(Path.Combine(_tempDir, "test.db"));
    }

    [Fact]
    public void SwitchingBetweenUmRegulerAndUmPuasa_PreservesEntries()
    {
        var board = _repo.GetBoards().Single();
        Assert.Equal(SchedulePresets.UmRegulerKey, board.ActivePresetKey);

        _repo.SaveMergedEntries(
            board.Id,
            [new MergedSlotSpan(DayOfWeek.Monday, 1, 3)],
            new ScheduleEntry { Title = "Team Sync", Location = "Room A", CategoryKey = "work" });

        Assert.True(_repo.ApplyPresetToBoard(board.Id, SchedulePresets.UmPuasaKey));

        var updatedBoard = _repo.GetBoard(board.Id)!;
        var slots = _repo.GetBoardTimeSlots(board.Id);
        var entries = _repo.GetEntriesForBoard(board.Id);

        Assert.Equal(SchedulePresets.UmPuasaKey, updatedBoard.ActivePresetKey);
        Assert.Equal(new TimeOnly(7, 30), slots.First(s => !s.IsBreak).StartTime);
        Assert.Single(entries);
        Assert.Equal(1, entries[0].StartSlotIndex);
        Assert.Equal(3, entries[0].EndSlotIndex);
    }

    [Fact]
    public void DeletingScheduleEntry_UnlinksTaskWithoutDeletingIt()
    {
        var board = _repo.GetBoards().Single();
        var created = _repo.SaveMergedEntries(
            board.Id,
            [new MergedSlotSpan(DayOfWeek.Tuesday, 2, 2)],
            new ScheduleEntry { Title = "Session", CategoryKey = "study" }).Single();

        _repo.UpsertTask(new TaskItem
        {
            Id = "task-1",
            Title = "Prepare slides",
            TaskType = "Task",
            BoardId = board.Id,
            ScheduleEntryId = created.Id
        });

        _repo.DeleteEntry(created.Id);

        var remaining = _repo.GetAllTasks().Single();
        Assert.Equal("task-1", remaining.Id);
        Assert.Null(remaining.ScheduleEntryId);
    }

    [Fact]
    public void NotificationDeduplication_TracksEventKeys()
    {
        Assert.False(_repo.HasNotified("sched:abc:2026-12-22:1"));
        _repo.MarkNotified("sched:abc:2026-12-22:1");
        Assert.True(_repo.HasNotified("sched:abc:2026-12-22:1"));
    }

    [Fact]
    public void BackupExportImport_RoundTripsAllData()
    {
        var board = _repo.GetBoards().Single();
        _repo.SaveMergedEntries(
            board.Id,
            [new MergedSlotSpan(DayOfWeek.Friday, 4, 5)],
            new ScheduleEntry { Title = "Review", Location = "Desk", CategoryKey = "work" });
        _repo.UpsertTask(new TaskItem
        {
            Id = "bk-task",
            Title = "Ship widget",
            TaskType = "Project",
            DueDate = new DateOnly(2026, 12, 25),
            Priority = TaskPriority.High
        });

        var json = BackupService.ExportToJson(_repo);

        var targetDb = Path.Combine(_tempDir, "restored.db");
        var targetRepo = new PlannerRepository(targetDb);
        var result = BackupService.ImportFromJson(targetRepo, json, replaceExisting: true);

        Assert.True(result.Success);
        Assert.Single(targetRepo.GetEntriesForBoard(board.Id));
        Assert.Contains(targetRepo.GetAllTasks(), t => t.Id == "bk-task" && t.Priority == TaskPriority.High);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch { }
    }
}
