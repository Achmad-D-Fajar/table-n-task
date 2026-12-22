using System.Text.Json;
using TableNTaskWidget.Core.Data;
using TableNTaskWidget.Core.Models;

namespace TableNTaskWidget.Core.Services;

public sealed class BackupSnapshot
{
    public int Version { get; set; } = 1;
    public DateTime ExportedAtUtc { get; set; } = DateTime.UtcNow;
    public List<CategoryDefinition> Categories { get; set; } = [];
    public List<TaskTypeDefinition> TaskTypes { get; set; } = [];
    public List<SchedulePresetDefinition> CustomPresets { get; set; } = [];
    public List<ScheduleBoardBackup> Boards { get; set; } = [];
    public List<ScheduleEntry> Entries { get; set; } = [];
    public List<TaskItem> Tasks { get; set; } = [];
    public List<ScheduledBoardUpdate> ScheduledUpdates { get; set; } = [];
}

public sealed class ScheduleBoardBackup
{
    public ScheduleBoard Board { get; set; } = new();
    public List<TimeSlotDefinition> Slots { get; set; } = [];
}

public sealed record BackupImportResult(bool Success, string Message, int BoardsCount, int EntriesCount, int TasksCount);

public static class BackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string ExportToJson(PlannerRepository repo)
    {
        var boards = repo.GetBoards()
            .Select(b => new ScheduleBoardBackup
            {
                Board = b,
                Slots = repo.GetBoardTimeSlots(b.Id)
            })
            .ToList();

        var snapshot = new BackupSnapshot
        {
            Version = 1,
            ExportedAtUtc = DateTime.UtcNow,
            Categories = repo.GetCategories(),
            TaskTypes = repo.GetTaskTypes(),
            CustomPresets = repo.GetCustomPresets(),
            Boards = boards,
            Entries = repo.GetAllEntries(),
            Tasks = repo.GetAllTasks(),
            ScheduledUpdates = repo.GetScheduledUpdates(includeApplied: true)
        };

        return JsonSerializer.Serialize(snapshot, JsonOptions);
    }

    public static BackupImportResult ImportFromJson(PlannerRepository repo, string json, bool replaceExisting)
    {
        BackupSnapshot? snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize<BackupSnapshot>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            return new BackupImportResult(false, $"Invalid backup JSON: {ex.Message}", 0, 0, 0);
        }

        if (snapshot is null || snapshot.Version < 1)
        {
            return new BackupImportResult(false, "Backup file format is missing or unsupported.", 0, 0, 0);
        }

        if (replaceExisting)
        {
            repo.ClearAllData();
        }

        foreach (var cat in snapshot.Categories)
        {
            repo.UpsertCategory(cat);
        }

        foreach (var tt in snapshot.TaskTypes)
        {
            repo.UpsertTaskType(tt);
        }

        foreach (var preset in snapshot.CustomPresets)
        {
            repo.UpsertCustomPreset(preset);
        }

        foreach (var b in snapshot.Boards)
        {
            repo.UpsertBoard(b.Board);
            if (b.Slots.Count > 0)
            {
                repo.SaveBoardTimeSlots(b.Board.Id, b.Slots);
            }
        }

        foreach (var entry in snapshot.Entries)
        {
            if (repo.GetBoard(entry.BoardId) is not null)
            {
                repo.UpsertEntry(entry);
            }
        }

        foreach (var task in snapshot.Tasks)
        {
            repo.UpsertTask(task);
        }

        foreach (var update in snapshot.ScheduledUpdates)
        {
            if (repo.GetBoard(update.BoardId) is not null)
            {
                repo.UpsertScheduledUpdate(update);
            }
        }

        repo.EnsureSeeded();

        return new BackupImportResult(
            true,
            $"Imported {snapshot.Boards.Count} board(s), {snapshot.Entries.Count} block(s), and {snapshot.Tasks.Count} task(s).",
            snapshot.Boards.Count,
            snapshot.Entries.Count,
            snapshot.Tasks.Count);
    }
}
