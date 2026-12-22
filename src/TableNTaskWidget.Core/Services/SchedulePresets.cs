using TableNTaskWidget.Core.Models;

namespace TableNTaskWidget.Core.Services;

public static class SchedulePresets
{
    public const string UmRegulerKey = "um-reguler";
    public const string UmPuasaKey = "um-puasa";
    public const string HourlyDayKey = "hourly-day";
    public const string Workday9To5Key = "workday-9to5";
    public const string Blocks90MinKey = "blocks-90m";
    public const string DayPartsKey = "day-parts";

    public static IReadOnlyList<SchedulePresetDefinition> BuiltInPresets { get; } =
    [
        CreateUmReguler(),
        CreateUmPuasa(),
        CreateHourlyDay(),
        CreateWorkday9To5(),
        CreateBlocks90Min(),
        CreateDayParts()
    ];

    public static SchedulePresetDefinition GetByKey(string key) =>
        BuiltInPresets.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase))
        ?? BuiltInPresets[0];

    public static List<CategoryDefinition> CreateDefaultCategories() =>
    [
        new CategoryDefinition { Key = "work", Name = "Work", ColorHex = "#2D5A6B", TextColorHex = "#FAF5EB", SortOrder = 1 },
        new CategoryDefinition { Key = "study", Name = "Study", ColorHex = "#4F6D3A", TextColorHex = "#FAF5EB", SortOrder = 2 },
        new CategoryDefinition { Key = "personal", Name = "Personal", ColorHex = "#A65D2E", TextColorHex = "#FAF5EB", SortOrder = 3 },
        new CategoryDefinition { Key = "project", Name = "Project", ColorHex = "#6B3F5E", TextColorHex = "#FAF5EB", SortOrder = 4 },
        new CategoryDefinition { Key = "health", Name = "Health", ColorHex = "#3E6B5C", TextColorHex = "#FAF5EB", SortOrder = 5 },
        new CategoryDefinition { Key = "general", Name = "General", ColorHex = "#5C5347", TextColorHex = "#FAF5EB", SortOrder = 6 }
    ];

    public static List<TaskTypeDefinition> CreateDefaultTaskTypes() =>
    [
        new TaskTypeDefinition { Name = "Task", ColorHex = "#2D5A6B", TextColorHex = "#FAF5EB", SortOrder = 1 },
        new TaskTypeDefinition { Name = "Project", ColorHex = "#6B3F5E", TextColorHex = "#FAF5EB", SortOrder = 2 },
        new TaskTypeDefinition { Name = "Meeting", ColorHex = "#A65D2E", TextColorHex = "#FAF5EB", SortOrder = 3 },
        new TaskTypeDefinition { Name = "Exam", ColorHex = "#8B3A2B", TextColorHex = "#FAF5EB", SortOrder = 4 },
        new TaskTypeDefinition { Name = "Errand", ColorHex = "#4F6D3A", TextColorHex = "#FAF5EB", SortOrder = 5 }
    ];

    private static TimeSlotDefinition Slot(int rowOrder, int slotIndex, string start, string end, string? label = null) => new()
    {
        RowOrder = rowOrder,
        SlotIndex = slotIndex,
        Label = label ?? slotIndex.ToString(),
        StartTime = TimeOnly.Parse(start),
        EndTime = TimeOnly.Parse(end),
        IsBreak = false
    };

    private static TimeSlotDefinition Break(int rowOrder, string label, string start, string end) => new()
    {
        RowOrder = rowOrder,
        SlotIndex = null,
        Label = label,
        StartTime = TimeOnly.Parse(start),
        EndTime = TimeOnly.Parse(end),
        IsBreak = true
    };

    public static SchedulePresetDefinition CreateUmReguler() => new()
    {
        Key = UmRegulerKey,
        Name = "UM Reguler",
        ShortLabel = "Reg",
        Description = "Universitas Negeri Malang regular 50-minute timetable (14 slots, 07:00–21:40).",
        IsBuiltIn = true,
        Slots =
        [
            Slot(1, 1, "07:00", "07:50"),
            Slot(2, 2, "07:50", "08:40"),
            Slot(3, 3, "08:45", "09:35"),
            Slot(4, 4, "09:35", "10:25"),
            Slot(5, 5, "10:30", "11:20"),
            Slot(6, 6, "11:20", "12:10"),
            Break(7, "Istirahat", "12:10", "13:10"),
            Slot(8, 7, "13:10", "14:00"),
            Slot(9, 8, "14:00", "14:50"),
            Slot(10, 9, "14:55", "15:45"),
            Slot(11, 10, "15:45", "16:35"),
            Break(12, "Istirahat", "16:35", "18:15"),
            Slot(13, 11, "18:15", "19:05"),
            Slot(14, 12, "19:05", "19:55"),
            Slot(15, 13, "20:00", "20:50"),
            Slot(16, 14, "20:50", "21:40")
        ]
    };

    public static SchedulePresetDefinition CreateUmPuasa() => new()
    {
        Key = UmPuasaKey,
        Name = "UM Bulan Puasa",
        ShortLabel = "Puasa",
        Description = "Universitas Negeri Malang Ramadan timetable (14 slots, 07:30–17:15).",
        IsBuiltIn = true,
        Slots =
        [
            Slot(1, 1, "07:30", "08:05"),
            Slot(2, 2, "08:05", "08:40"),
            Slot(3, 3, "08:40", "09:15"),
            Slot(4, 4, "09:15", "09:50"),
            Slot(5, 5, "09:50", "10:25"),
            Slot(6, 6, "10:25", "11:00"),
            Slot(7, 7, "11:00", "11:35"),
            Break(8, "Istirahat", "11:35", "13:00"),
            Slot(9, 8, "13:00", "13:35"),
            Slot(10, 9, "13:35", "14:10"),
            Slot(11, 10, "14:10", "14:45"),
            Break(12, "Istirahat", "14:45", "15:15"),
            Slot(13, 11, "15:15", "15:45"),
            Slot(14, 12, "15:45", "16:15"),
            Slot(15, 13, "16:15", "16:45"),
            Slot(16, 14, "16:45", "17:15")
        ]
    };

    public static SchedulePresetDefinition CreateHourlyDay() => new()
    {
        Key = HourlyDayKey,
        Name = "Hourly (07:00–21:00)",
        ShortLabel = "1h",
        Description = "60-minute hourly schedule with a midday break at 12:00–13:00.",
        IsBuiltIn = true,
        Slots =
        [
            Slot(1, 1, "07:00", "08:00"),
            Slot(2, 2, "08:00", "09:00"),
            Slot(3, 3, "09:00", "10:00"),
            Slot(4, 4, "10:00", "11:00"),
            Slot(5, 5, "11:00", "12:00"),
            Break(6, "Break", "12:00", "13:00"),
            Slot(7, 6, "13:00", "14:00"),
            Slot(8, 7, "14:00", "15:00"),
            Slot(9, 8, "15:00", "16:00"),
            Slot(10, 9, "16:00", "17:00"),
            Slot(11, 10, "17:00", "18:00"),
            Slot(12, 11, "18:00", "19:00"),
            Slot(13, 12, "19:00", "20:00"),
            Slot(14, 13, "20:00", "21:00")
        ]
    };

    public static SchedulePresetDefinition CreateWorkday9To5() => new()
    {
        Key = Workday9To5Key,
        Name = "Workday (09:00–17:00)",
        ShortLabel = "9–5",
        Description = "Standard office hours with a 12:00–13:00 lunch break.",
        IsBuiltIn = true,
        Slots =
        [
            Slot(1, 1, "09:00", "10:00"),
            Slot(2, 2, "10:00", "11:00"),
            Slot(3, 3, "11:00", "12:00"),
            Break(4, "Lunch", "12:00", "13:00"),
            Slot(5, 4, "13:00", "14:00"),
            Slot(6, 5, "14:00", "15:00"),
            Slot(7, 6, "15:00", "16:00"),
            Slot(8, 7, "16:00", "17:00")
        ]
    };

    public static SchedulePresetDefinition CreateBlocks90Min() => new()
    {
        Key = Blocks90MinKey,
        Name = "90-Min Deep Work",
        ShortLabel = "90m",
        Description = "Seven 90-minute focus blocks with midday and evening breaks.",
        IsBuiltIn = true,
        Slots =
        [
            Slot(1, 1, "07:30", "09:00", "B1"),
            Slot(2, 2, "09:00", "10:30", "B2"),
            Slot(3, 3, "10:30", "12:00", "B3"),
            Break(4, "Break", "12:00", "13:00"),
            Slot(5, 4, "13:00", "14:30", "B4"),
            Slot(6, 5, "14:30", "16:00", "B5"),
            Slot(7, 6, "16:00", "17:30", "B6"),
            Break(8, "Break", "17:30", "18:30"),
            Slot(9, 7, "18:30", "20:00", "B7")
        ]
    };

    public static SchedulePresetDefinition CreateDayParts() => new()
    {
        Key = DayPartsKey,
        Name = "Morning / Afternoon / Evening",
        ShortLabel = "Parts",
        Description = "Six broad routine windows for flexible daily planning.",
        IsBuiltIn = true,
        Slots =
        [
            Slot(1, 1, "06:00", "09:00", "Early AM"),
            Slot(2, 2, "09:00", "12:00", "Late AM"),
            Slot(3, 3, "12:00", "15:00", "Early PM"),
            Slot(4, 4, "15:00", "18:00", "Late PM"),
            Slot(5, 5, "18:00", "21:00", "Evening"),
            Slot(6, 6, "21:00", "23:30", "Night")
        ]
    };

    public static List<TimeSlotDefinition> NormalizeSlots(IEnumerable<TimeSlotDefinition> slots)
    {
        var result = new List<TimeSlotDefinition>();
        var rowOrder = 1;
        var slotIndex = 1;
        foreach (var raw in slots)
        {
            var copy = raw.Clone();
            copy.RowOrder = rowOrder++;
            if (copy.IsBreak)
            {
                copy.SlotIndex = null;
                if (string.IsNullOrWhiteSpace(copy.Label))
                {
                    copy.Label = "Break";
                }
            }
            else
            {
                copy.SlotIndex = slotIndex;
                if (string.IsNullOrWhiteSpace(copy.Label) || int.TryParse(copy.Label, out _))
                {
                    copy.Label = slotIndex.ToString();
                }
                slotIndex++;
            }
            result.Add(copy);
        }
        return result;
    }
}
