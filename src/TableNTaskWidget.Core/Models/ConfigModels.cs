namespace TableNTaskWidget.Core.Models;

public sealed class AppConfig
{
    public string ThemeName { get; set; } = "warm-win95";
    public string PinMode { get; set; } = "DesktopPinned";
    public bool LockPosition { get; set; }
    public bool AutoStartWithWindows { get; set; } = true;
    public string ViewMode { get; set; } = "Week";
    public string ActiveBoardId { get; set; } = string.Empty;
    public double WindowLeft { get; set; } = 560;
    public double WindowTop { get; set; } = 60;
    public double WindowWidth { get; set; } = 700;
    public double WindowHeight { get; set; } = 740;
    public double WeekModeWidth { get; set; } = 700;
    public double TodayModeWidth { get; set; } = 420;
    public double TimetableSplitRatio { get; set; } = 0.56;
    public bool QuietMode { get; set; }
    public bool NotificationsEnabled { get; set; } = true;
    public bool NotifyUpcomingSchedule { get; set; } = true;
    public int ScheduleLeadMinutes { get; set; } = 10;
    public bool NotifyTaskOneDayBefore { get; set; } = true;
    public bool NotifyTaskOneHourBefore { get; set; } = true;
    public bool NotifyTaskAtDueTime { get; set; } = true;
    public bool HideCompletedTasks { get; set; }
}

public sealed class RetroThemeConfig
{
    public string Name { get; set; } = "warm-win95";
    public string DisplayName { get; set; } = "Warm Classic Windows";
    public string Chrome { get; set; } = "#EFE6D5";
    public string Surface { get; set; } = "#FAF5EB";
    public string SurfaceAlt { get; set; } = "#F4ECDC";
    public string Rule { get; set; } = "#DDD0BA";
    public string TitleBarStart { get; set; } = "#6E352C";
    public string TitleBarEnd { get; set; } = "#9C523B";
    public string TitleBarText { get; set; } = "#FFF8EE";
    public string InkPrimary { get; set; } = "#2B2118";
    public string InkMuted { get; set; } = "#6E5E4F";
    public string BevelLight { get; set; } = "#FFFDF7";
    public string BevelDark { get; set; } = "#8C7A64";
    public string BevelOuterDark { get; set; } = "#4A3B2C";
    public string Accent { get; set; } = "#8B3A2B";
    public string AccentText { get; set; } = "#FFF8EE";
    public string SelectionBg { get; set; } = "#E5D4BA";
    public string HoverBg { get; set; } = "#F1E6D2";
    public string FocusRing { get; set; } = "#4A3B2C";
    public string WarningSurface { get; set; } = "#F6E3B4";
    public string WarningBorder { get; set; } = "#9E7328";
    public string TodayColumnBg { get; set; } = "#F6EFE0";
    public string ActiveSlotBg { get; set; } = "#EFE0C6";
    public string BreakRowBg { get; set; } = "#EDE3D0";
    public string OverdueSurface { get; set; } = "#F8E0DC";
    public string OverdueText { get; set; } = "#8F2622";
    public string CompletedInk { get; set; } = "#8A7C6D";
    public string CellSelectionBg { get; set; } = "#DFC9A8";
    public string UiFontFamily { get; set; } = "Segoe UI";
    public string MonoFontFamily { get; set; } = "Consolas";
}
