using System.IO;
using System.Windows;
using System.Windows.Media;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;

namespace TableNTaskWidget.Services;

public sealed class ThemeManager : IDisposable
{
    private readonly ConfigService _configService;
    private readonly FileSystemWatcher? _themesWatcher;
    private readonly object _debounceLock = new();
    private System.Threading.Timer? _themeDebounce;

    public RetroThemeConfig CurrentTheme { get; private set; }
    public event Action<RetroThemeConfig>? ThemeChanged;

    public ThemeManager(ConfigService configService, string initialThemeName)
    {
        _configService = configService;
        CurrentTheme = _configService.LoadTheme(initialThemeName);

        try
        {
            _configService.Paths.EnsureDirectories();
            _themesWatcher = new FileSystemWatcher(_configService.Paths.ThemesDir, "*.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                EnableRaisingEvents = true
            };
            _themesWatcher.Changed += OnThemeFileEvent;
            _themesWatcher.Created += OnThemeFileEvent;
        }
        catch
        {
            // File watching is optional; manual theme switching always works.
        }
    }

    public void ApplyTheme(string themeName) => ApplyTheme(_configService.LoadTheme(themeName));

    public void ApplyTheme(RetroThemeConfig theme)
    {
        CurrentTheme = theme;
        var res = System.Windows.Application.Current?.Resources;
        if (res is null) return;

        SetBrush(res, "ChromeBrush", theme.Chrome);
        SetBrush(res, "SurfaceBrush", theme.Surface);
        SetBrush(res, "SurfaceAltBrush", theme.SurfaceAlt);
        SetBrush(res, "RuleBrush", theme.Rule);
        SetColor(res, "TitleBarStartColor", theme.TitleBarStart);
        SetColor(res, "TitleBarEndColor", theme.TitleBarEnd);
        SetBrush(res, "TitleBarTextBrush", theme.TitleBarText);
        SetBrush(res, "InkPrimaryBrush", theme.InkPrimary);
        SetBrush(res, "InkMutedBrush", theme.InkMuted);
        SetBrush(res, "BevelLightBrush", theme.BevelLight);
        SetBrush(res, "BevelDarkBrush", theme.BevelDark);
        SetBrush(res, "BevelOuterDarkBrush", theme.BevelOuterDark);
        SetBrush(res, "AccentBrush", theme.Accent);
        SetBrush(res, "AccentTextBrush", theme.AccentText);
        SetBrush(res, "SelectionBrush", theme.SelectionBg);
        SetBrush(res, "HoverBrush", theme.HoverBg);
        SetBrush(res, "FocusRingBrush", theme.FocusRing);
        SetBrush(res, "WarningSurfaceBrush", theme.WarningSurface);
        SetBrush(res, "WarningBorderBrush", theme.WarningBorder);
        SetBrush(res, "TodayColumnBrush", theme.TodayColumnBg);
        SetBrush(res, "ActiveSlotBrush", theme.ActiveSlotBg);
        SetBrush(res, "BreakRowBrush", theme.BreakRowBg);
        SetBrush(res, "OverdueSurfaceBrush", theme.OverdueSurface);
        SetBrush(res, "OverdueTextBrush", theme.OverdueText);
        SetBrush(res, "CompletedInkBrush", theme.CompletedInk);
        SetBrush(res, "CellSelectionBrush", theme.CellSelectionBg);

        if (!string.IsNullOrWhiteSpace(theme.UiFontFamily))
        {
            res["UiFontFamily"] = new System.Windows.Media.FontFamily(theme.UiFontFamily);
        }

        if (!string.IsNullOrWhiteSpace(theme.MonoFontFamily))
        {
            res["MonoFontFamily"] = new System.Windows.Media.FontFamily(theme.MonoFontFamily);
        }

        ThemeChanged?.Invoke(theme);
    }

    public static SolidColorBrush CreateBrushFromHex(string hex, string fallbackHex = "#5C5347")
    {
        var color = ParseColor(hex, fallbackHex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private void OnThemeFileEvent(object sender, FileSystemEventArgs e)
    {
        lock (_debounceLock)
        {
            _themeDebounce?.Dispose();
            _themeDebounce = new System.Threading.Timer(_ =>
            {
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    var changedName = Path.GetFileNameWithoutExtension(e.Name ?? string.Empty);
                    if (string.Equals(changedName, CurrentTheme.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        ApplyTheme(CurrentTheme.Name);
                    }
                });
            }, null, 250, Timeout.Infinite);
        }
    }

    private static void SetBrush(ResourceDictionary res, string key, string hex)
    {
        var brush = new SolidColorBrush(ParseColor(hex, "#808080"));
        brush.Freeze();
        res[key] = brush;
    }

    private static void SetColor(ResourceDictionary res, string key, string hex) =>
        res[key] = ParseColor(hex, "#808080");

    public static System.Windows.Media.Color ParseColor(string hex, string fallbackHex = "#808080")
    {
        try
        {
            return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        }
        catch
        {
            return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(fallbackHex);
        }
    }

    public void Dispose()
    {
        _themesWatcher?.Dispose();
        _themeDebounce?.Dispose();
    }
}
