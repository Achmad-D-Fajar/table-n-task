namespace TableNTaskWidget.Core.Services;

public sealed class AppPaths
{
    public string BaseDir { get; }
    public string ConfigPath => Path.Combine(BaseDir, "config.json");
    public string DatabasePath => Path.Combine(BaseDir, "data.db");
    public string ThemesDir => Path.Combine(BaseDir, "themes");
    public string BackupsDir => Path.Combine(BaseDir, "backups");
    public string ErrorLogPath => Path.Combine(BaseDir, "error.log");

    public AppPaths(string? baseDir = null)
    {
        BaseDir = string.IsNullOrWhiteSpace(baseDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TableNTaskWidget")
            : baseDir;
    }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(BaseDir);
        Directory.CreateDirectory(ThemesDir);
        Directory.CreateDirectory(BackupsDir);
    }

    public string GetThemePath(string themeName)
    {
        var safeName = Path.GetFileName(themeName);
        if (!safeName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            safeName += ".json";
        }
        return Path.Combine(ThemesDir, safeName);
    }
}
