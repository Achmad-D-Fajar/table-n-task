using System.Text.Json;
using TableNTaskWidget.Core.Models;

namespace TableNTaskWidget.Core.Services;

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public AppPaths Paths { get; }

    public ConfigService(AppPaths paths)
    {
        Paths = paths;
    }

    public void EnsureDefaults()
    {
        Paths.EnsureDirectories();

        if (!File.Exists(Paths.ConfigPath))
        {
            SaveConfig(CreateDefaultConfig());
        }

        SeedThemeIfMissing(CreateWarmWin95Theme());
        SeedThemeIfMissing(CreateClassicWin95Theme());
        SeedThemeIfMissing(CreateAmberCrtTheme());
    }

    public AppConfig LoadConfig()
    {
        EnsureDefaults();
        try
        {
            var json = File.ReadAllText(Paths.ConfigPath);
            var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? CreateDefaultConfig();
            cfg.ScheduleLeadMinutes = Math.Clamp(cfg.ScheduleLeadMinutes, 1, 60);
            cfg.TimetableSplitRatio = Math.Clamp(cfg.TimetableSplitRatio <= 0 ? 0.56 : cfg.TimetableSplitRatio, 0.25, 0.80);
            cfg.WeekModeWidth = Math.Clamp(cfg.WeekModeWidth <= 0 ? 700 : cfg.WeekModeWidth, 520, 1800);
            cfg.TodayModeWidth = Math.Clamp(cfg.TodayModeWidth <= 0 ? 420 : cfg.TodayModeWidth, 360, 900);
            cfg.WindowHeight = Math.Clamp(cfg.WindowHeight <= 0 ? 740 : cfg.WindowHeight, 440, 1600);
            cfg.ViewMode = string.Equals(cfg.ViewMode, "Today", StringComparison.OrdinalIgnoreCase) ? "Today" : "Week";
            cfg.PinMode = string.Equals(cfg.PinMode, "NormalFloating", StringComparison.OrdinalIgnoreCase) ? "NormalFloating" : "DesktopPinned";
            return cfg;
        }
        catch
        {
            return CreateDefaultConfig();
        }
    }

    public void SaveConfig(AppConfig config)
    {
        Paths.EnsureDirectories();
        File.WriteAllText(Paths.ConfigPath, JsonSerializer.Serialize(config, JsonOptions));
    }

    public IReadOnlyList<RetroThemeConfig> LoadAvailableThemes()
    {
        EnsureDefaults();
        var themes = new List<RetroThemeConfig>();
        foreach (var file in Directory.GetFiles(Paths.ThemesDir, "*.json").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var theme = JsonSerializer.Deserialize<RetroThemeConfig>(File.ReadAllText(file), JsonOptions);
                if (theme is not null)
                {
                    if (string.IsNullOrWhiteSpace(theme.Name))
                    {
                        theme.Name = Path.GetFileNameWithoutExtension(file);
                    }
                    themes.Add(theme);
                }
            }
            catch
            {
                // Skip malformed user theme files without disrupting startup.
            }
        }

        if (themes.Count == 0)
        {
            themes.Add(CreateWarmWin95Theme());
        }

        return themes;
    }

    public RetroThemeConfig LoadTheme(string themeName)
    {
        EnsureDefaults();
        var path = Paths.GetThemePath(themeName);
        if (File.Exists(path))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<RetroThemeConfig>(File.ReadAllText(path), JsonOptions);
                if (loaded is not null)
                {
                    return loaded;
                }
            }
            catch
            {
                // Fallback to default warm theme.
            }
        }

        return CreateWarmWin95Theme();
    }

    private void SeedThemeIfMissing(RetroThemeConfig theme)
    {
        var path = Paths.GetThemePath(theme.Name);
        if (!File.Exists(path))
        {
            File.WriteAllText(path, JsonSerializer.Serialize(theme, JsonOptions));
        }
    }

    public static AppConfig CreateDefaultConfig() => new();

    public static RetroThemeConfig CreateWarmWin95Theme() => new()
    {
        Name = "warm-win95",
        DisplayName = "Warm Classic Windows",
        Chrome = "#EFE6D5",
        Surface = "#FAF5EB",
        SurfaceAlt = "#F4ECDC",
        Rule = "#DDD0BA",
        TitleBarStart = "#6E352C",
        TitleBarEnd = "#9C523B",
        TitleBarText = "#FFF8EE",
        InkPrimary = "#2B2118",
        InkMuted = "#6E5E4F",
        BevelLight = "#FFFDF7",
        BevelDark = "#8C7A64",
        BevelOuterDark = "#4A3B2C",
        Accent = "#8B3A2B",
        AccentText = "#FFF8EE",
        SelectionBg = "#E5D4BA",
        HoverBg = "#F1E6D2",
        FocusRing = "#4A3B2C",
        WarningSurface = "#F6E3B4",
        WarningBorder = "#9E7328",
        TodayColumnBg = "#F6EFE0",
        ActiveSlotBg = "#EFE0C6",
        BreakRowBg = "#EDE3D0",
        OverdueSurface = "#F8E0DC",
        OverdueText = "#8F2622",
        CompletedInk = "#8A7C6D",
        CellSelectionBg = "#DFC9A8",
        UiFontFamily = "Segoe UI",
        MonoFontFamily = "Consolas"
    };

    public static RetroThemeConfig CreateClassicWin95Theme() => new()
    {
        Name = "classic-win95",
        DisplayName = "Classic Windows 95",
        Chrome = "#C0C0C0",
        Surface = "#FFFFFF",
        SurfaceAlt = "#ECECEC",
        Rule = "#B8B8B8",
        TitleBarStart = "#000080",
        TitleBarEnd = "#1084D0",
        TitleBarText = "#FFFFFF",
        InkPrimary = "#141414",
        InkMuted = "#545454",
        BevelLight = "#FFFFFF",
        BevelDark = "#808080",
        BevelOuterDark = "#000000",
        Accent = "#000080",
        AccentText = "#FFFFFF",
        SelectionBg = "#D2DEF5",
        HoverBg = "#EFEFEF",
        FocusRing = "#000000",
        WarningSurface = "#FFF4CE",
        WarningBorder = "#8A6D1F",
        TodayColumnBg = "#F4F7FC",
        ActiveSlotBg = "#DCE6F7",
        BreakRowBg = "#E4E4E4",
        OverdueSurface = "#FDE4E4",
        OverdueText = "#9E1B1B",
        CompletedInk = "#767676",
        CellSelectionBg = "#C2D4F2",
        UiFontFamily = "Segoe UI",
        MonoFontFamily = "Consolas"
    };

    public static RetroThemeConfig CreateAmberCrtTheme() => new()
    {
        Name = "amber-crt",
        DisplayName = "Amber CRT Terminal",
        Chrome = "#1F1A14",
        Surface = "#15120E",
        SurfaceAlt = "#1B1712",
        Rule = "#3A2F20",
        TitleBarStart = "#4A2E08",
        TitleBarEnd = "#7A4D10",
        TitleBarText = "#FFE2A6",
        InkPrimary = "#FFC14D",
        InkMuted = "#B88C44",
        BevelLight = "#4B3B24",
        BevelDark = "#0D0B08",
        BevelOuterDark = "#050403",
        Accent = "#FFB000",
        AccentText = "#15120E",
        SelectionBg = "#342716",
        HoverBg = "#251E14",
        FocusRing = "#FFD479",
        WarningSurface = "#3B2B10",
        WarningBorder = "#C48B22",
        TodayColumnBg = "#201A12",
        ActiveSlotBg = "#332614",
        BreakRowBg = "#1A150E",
        OverdueSurface = "#3E1A14",
        OverdueText = "#FF8A65",
        CompletedInk = "#7A5E30",
        CellSelectionBg = "#4A3518",
        UiFontFamily = "Consolas",
        MonoFontFamily = "Consolas"
    };
}
