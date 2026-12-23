using System.IO;
using System.Windows;
using System.Windows.Threading;
using TableNTaskWidget.Core.Data;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using TableNTaskWidget.Services;

namespace TableNTaskWidget;

public partial class App : System.Windows.Application
{
    public AppPaths Paths { get; private set; } = null!;
    public ConfigService ConfigService { get; private set; } = null!;
    public AppConfig Config { get; private set; } = null!;
    public ThemeManager ThemeManager { get; private set; } = null!;
    public PlannerRepository Repository { get; private set; } = null!;
    public StartupAndTrayService TrayService { get; private set; } = null!;
    public NotificationService NotificationService { get; private set; } = null!;
    public ReminderSchedulerService ReminderScheduler { get; private set; } = null!;

    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        SessionEnding += (_, _) => ExitCleanly();

        Paths = new AppPaths();
        ConfigService = new ConfigService(Paths);
        ConfigService.EnsureDefaults();
        Config = ConfigService.LoadConfig();

        ThemeManager = new ThemeManager(ConfigService, Config.ThemeName);
        ThemeManager.ApplyTheme(Config.ThemeName);

        Repository = new PlannerRepository(Paths.DatabasePath);
        Repository.PruneOldNotifications();

        StartupAndTrayService.SetAutoStart(Config.AutoStartWithWindows);

        NotificationService = new NotificationService();
        NotificationService.Initialize();

        TrayService = new StartupAndTrayService();
        TrayService.InitializeTray(Config.LockPosition, Config.QuietMode);

        ReminderScheduler = new ReminderSchedulerService(this);

        _mainWindow = new MainWindow(this);
        MainWindow = _mainWindow;

        TrayService.ShowRequested += () => Dispatcher.Invoke(() => _mainWindow.ShowFromTray());
        TrayService.QuickAddTaskRequested += () => Dispatcher.Invoke(() => _mainWindow.FocusQuickAddTask());
        TrayService.PresetRequested += presetKey => Dispatcher.Invoke(() => _mainWindow.ApplyPresetQuick(presetKey));
        TrayService.ToggleQuietRequested += () => Dispatcher.Invoke(() => _mainWindow.ToggleQuietMode());
        TrayService.ToggleLockRequested += () => Dispatcher.Invoke(() => _mainWindow.ToggleLockPosition());
        TrayService.SettingsRequested += () => Dispatcher.Invoke(() => _mainWindow.OpenSettings());
        TrayService.ExitRequested += () => Dispatcher.Invoke(ExitCleanly);

        NotificationService.NotificationActivated += (source, key) =>
            Dispatcher.Invoke(() => _mainWindow.OpenFromNotification(source, key));

        _mainWindow.Show();
        ReminderScheduler.Start();
    }

    public void ExitCleanly()
    {
        ReminderScheduler?.Dispose();
        _mainWindow?.SaveWindowBounds();
        _mainWindow?.AllowCloseForExit();
        TrayService?.Dispose();
        ThemeManager?.Dispose();
        NotificationService?.Dispose();
        Shutdown(0);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogError("DispatcherUnhandledException", e.Exception);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            LogError("UnhandledException", ex);
        }
    }

    public void LogError(string context, Exception ex)
    {
        try
        {
            Paths?.EnsureDirectories();
            var line = $"[{DateTime.Now:O}] {context}: {ex}{Environment.NewLine}{Environment.NewLine}";
            File.AppendAllText(Paths?.ErrorLogPath ?? "error.log", line);
        }
        catch
        {
            // Swallow logging errors so we never crash in an error handler.
        }
    }
}
