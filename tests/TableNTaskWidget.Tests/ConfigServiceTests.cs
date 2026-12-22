using TableNTaskWidget.Core.Services;
using Xunit;

namespace TableNTaskWidget.Tests;

public class ConfigServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly ConfigService _service;

    public ConfigServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "table-n-task-cfg-" + Guid.NewGuid().ToString("N"));
        _service = new ConfigService(new AppPaths(_tempDir));
    }

    [Fact]
    public void EnsureDefaults_SeedsAllBuiltInThemesIncludingThrowbackRyb()
    {
        _service.EnsureDefaults();

        Assert.True(File.Exists(_service.Paths.ConfigPath));

        var themes = _service.LoadAvailableThemes();
        Assert.True(themes.Count >= 5);
        Assert.Contains(themes, t => t.Name == "warm-win95");
        Assert.Contains(themes, t => t.Name == "classic-win95");
        Assert.Contains(themes, t => t.Name == "amber-crt");
        Assert.Contains(themes, t => t.Name == "throwback-ryb-aero");
        Assert.Contains(themes, t => t.Name == "throwback-ryb-contrast");

        var aero = _service.LoadTheme("throwback-ryb-aero");
        Assert.Equal("Throwback RYB 85 (Aero Dark)", aero.DisplayName);
        Assert.Equal("#282A30", aero.Chrome);
        Assert.Equal("#1E1F24", aero.Surface);
        Assert.Equal("#C8123B", aero.TitleBarStart);
        Assert.Equal("#FFD447", aero.Accent);
        Assert.Equal("#0031A7", aero.SelectionBg);
        Assert.Equal("#222633", aero.TodayColumnBg);
        Assert.Equal("#1C3268", aero.ActiveSlotBg);
        Assert.Equal("#191A20", aero.BreakRowBg);
        Assert.Equal("#471522", aero.OverdueSurface);
        Assert.Equal("#FF7A96", aero.OverdueText);
        Assert.Equal("#7D8496", aero.CompletedInk);
        Assert.Equal("#0031A7", aero.CellSelectionBg);

        var contrast = _service.LoadTheme("throwback-ryb-contrast");
        Assert.Equal("Throwback RYB 85 (Flat Contrast)", contrast.DisplayName);
        Assert.Equal("#0B1B4D", contrast.Chrome);
        Assert.Equal("#061030", contrast.Surface);
        Assert.Equal("#112566", contrast.SurfaceAlt);
        Assert.Equal("#C8123B", contrast.TitleBarStart);
        Assert.Equal("#C8123B", contrast.TitleBarEnd);
        Assert.Equal("#F5C368", contrast.Accent);
        Assert.Equal("#0031A7", contrast.SelectionBg);
        Assert.Equal("#0C1D54", contrast.TodayColumnBg);
        Assert.Equal("#142F7E", contrast.ActiveSlotBg);
        Assert.Equal("#09153D", contrast.BreakRowBg);
        Assert.Equal("#4A0D20", contrast.OverdueSurface);
        Assert.Equal("#FF7A96", contrast.OverdueText);
        Assert.Equal("#829AD4", contrast.CompletedInk);
        Assert.Equal("#0031A7", contrast.CellSelectionBg);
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
        catch
        {
            // Ignore temp cleanup locks.
        }
    }
}
