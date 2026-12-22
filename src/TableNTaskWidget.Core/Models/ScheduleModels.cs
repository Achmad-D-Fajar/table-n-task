namespace TableNTaskWidget.Core.Models;

public sealed class ScheduleBoard
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ActivePresetKey { get; set; } = "um-reguler";
    public List<DayOfWeek> ActiveDays { get; set; } =
    [
        DayOfWeek.Monday,
        DayOfWeek.Tuesday,
        DayOfWeek.Wednesday,
        DayOfWeek.Thursday,
        DayOfWeek.Friday
    ];
    public bool HideUnusedEdgeSlots { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class TimeSlotDefinition
{
    public int RowOrder { get; set; }
    public int? SlotIndex { get; set; }
    public string Label { get; set; } = string.Empty;
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public bool IsBreak { get; set; }

    public string TimeRangeText => $"{StartTime:HH\\:mm}–{EndTime:HH\\:mm}";
    public string CompactRangeText => $"{StartTime:HH\\:mm}–{EndTime:HH\\:mm}";

    public TimeSlotDefinition Clone() => new()
    {
        RowOrder = RowOrder,
        SlotIndex = SlotIndex,
        Label = Label,
        StartTime = StartTime,
        EndTime = EndTime,
        IsBreak = IsBreak
    };
}

public sealed class ScheduleEntry
{
    public string Id { get; set; } = string.Empty;
    public string BoardId { get; set; } = string.Empty;
    public DayOfWeek DayOfWeek { get; set; } = DayOfWeek.Monday;
    public int StartSlotIndex { get; set; } = 1;
    public int EndSlotIndex { get; set; } = 1;
    public string Title { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string CategoryKey { get; set; } = "general";
    public string ColorOverride { get; set; } = string.Empty;

    public ScheduleEntry Clone() => new()
    {
        Id = Id,
        BoardId = BoardId,
        DayOfWeek = DayOfWeek,
        StartSlotIndex = StartSlotIndex,
        EndSlotIndex = EndSlotIndex,
        Title = Title,
        Location = Location,
        Subtitle = Subtitle,
        CategoryKey = CategoryKey,
        ColorOverride = ColorOverride
    };
}

public sealed class CategoryDefinition
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#5C5347";
    public string TextColorHex { get; set; } = "#FAF5EB";
    public int SortOrder { get; set; }
}

public sealed class SchedulePresetDefinition
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ShortLabel { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsBuiltIn { get; set; }
    public List<TimeSlotDefinition> Slots { get; set; } = [];
}

public sealed class ScheduledBoardUpdate
{
    public string Id { get; set; } = string.Empty;
    public string BoardId { get; set; } = string.Empty;
    public DateOnly EffectiveDate { get; set; }
    public string Label { get; set; } = string.Empty;
    public string PresetKey { get; set; } = string.Empty;
    public List<DayOfWeek> ActiveDays { get; set; } =
    [
        DayOfWeek.Monday,
        DayOfWeek.Tuesday,
        DayOfWeek.Wednesday,
        DayOfWeek.Thursday,
        DayOfWeek.Friday
    ];
    public List<TimeSlotDefinition> Slots { get; set; } = [];
    public bool ReplaceEntries { get; set; }
    public List<ScheduleEntry> Entries { get; set; } = [];
    public bool IsApplied { get; set; }
    public DateTime? AppliedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
