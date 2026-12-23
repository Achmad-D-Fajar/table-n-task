using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using TableNTaskWidget.Core.Models;
using TableNTaskWidget.Core.Services;
using TableNTaskWidget.Services;
using TableNTaskWidget.ViewModels;

namespace TableNTaskWidget.Views;

public partial class SettingsWindow : Window
{
    private readonly App _app;
    private bool _loading;
    public bool SettingsChanged { get; private set; }
    public bool ExitRequested { get; private set; }

    public SettingsWindow(App app)
    {
        InitializeComponent();
        _app = app;
        SourceInitialized += (_, _) => DesktopPinService.ApplyDwmRetroFrame(this);
        _loading = true;

        var cfg = _app.Config;
        PinDesktopRadio.IsChecked = !string.Equals(cfg.PinMode, "NormalFloating", StringComparison.OrdinalIgnoreCase);
        NormalFloatingRadio.IsChecked = !PinDesktopRadio.IsChecked;
        AutoStartCheck.IsChecked = cfg.AutoStartWithWindows;

        EnableNotifCheck.IsChecked = cfg.NotificationsEnabled;
        QuietModeCheck.IsChecked = cfg.QuietMode;
        NotifyScheduleCheck.IsChecked = cfg.NotifyUpcomingSchedule;
        LeadMinutesBox.Text = cfg.ScheduleLeadMinutes.ToString();
        NotifyTask1dCheck.IsChecked = cfg.NotifyTaskOneDayBefore;
        NotifyTask1hCheck.IsChecked = cfg.NotifyTaskOneHourBefore;
        NotifyTaskDueCheck.IsChecked = cfg.NotifyTaskAtDueTime;

        DataPathText.Text = $"Data directory: {_app.Paths.BaseDir}";

        LoadThemes();
        LoadCategoriesAndTypes();
        _loading = false;
    }

    private void LoadThemes()
    {
        var themes = _app.ConfigService.LoadAvailableThemes();
        var options = themes.Select(t => new ComboOption { Key = t.Name, Label = $"{t.DisplayName} ({t.Name})" }).ToList();
        ThemeCombo.ItemsSource = options;
        ThemeCombo.SelectedItem = options.FirstOrDefault(o => string.Equals(o.Key, _app.Config.ThemeName, StringComparison.OrdinalIgnoreCase)) ?? options.FirstOrDefault();
    }

    private void LoadCategoriesAndTypes()
    {
        CategoriesListBox.ItemsSource = _app.Repository.GetCategories()
            .Select(c => new ComboOption { Key = c.Key, Label = $"{c.Name}  ({c.ColorHex})" })
            .ToList();

        TaskTypesListBox.ItemsSource = _app.Repository.GetTaskTypes()
            .Select(t => new ComboOption { Key = t.Name, Label = $"{t.Name}  ({t.ColorHex})" })
            .ToList();
    }

    private void ThemeCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading || ThemeCombo.SelectedItem is not ComboOption opt) return;
        _app.Config.ThemeName = opt.Key;
        _app.ConfigService.SaveConfig(_app.Config);
        _app.ThemeManager.ApplyTheme(opt.Key);
        SettingsChanged = true;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void OpenThemesFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(_app.Paths.ThemesDir);
    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(_app.Paths.BaseDir);

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch { }
    }

    private void CreateShortcut_Click(object sender, RoutedEventArgs e)
    {
        if (StartupAndTrayService.CreateDesktopShortcut(out var path, out var error))
        {
            GeneralStatusText.Text = $"Desktop shortcut created: {path}";
        }
        else
        {
            GeneralStatusText.Text = $"Could not create shortcut: {error}";
        }
    }

    private void ExitWidget_Click(object sender, RoutedEventArgs e)
    {
        ExitRequested = true;
        DialogResult = true;
    }

    private void AddCategory_Click(object sender, RoutedEventArgs e)
    {
        var name = NewCategoryNameBox.Text.Trim();
        var hex = NewCategoryHexBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name)) return;
        if (!hex.StartsWith('#')) hex = "#" + hex;

        _app.Repository.UpsertCategory(new CategoryDefinition
        {
            Name = name,
            ColorHex = hex,
            TextColorHex = "#FAF5EB",
            SortOrder = _app.Repository.GetCategories().Count + 1
        });
        NewCategoryNameBox.Text = string.Empty;
        LoadCategoriesAndTypes();
        SettingsChanged = true;
    }

    private void RemoveCategory_Click(object sender, RoutedEventArgs e)
    {
        if (CategoriesListBox.SelectedItem is not ComboOption opt) return;
        _app.Repository.DeleteCategory(opt.Key);
        LoadCategoriesAndTypes();
        SettingsChanged = true;
    }

    private void AddTaskType_Click(object sender, RoutedEventArgs e)
    {
        var name = NewTypeNameBox.Text.Trim();
        var hex = NewTypeHexBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name)) return;
        if (!hex.StartsWith('#')) hex = "#" + hex;

        _app.Repository.UpsertTaskType(new TaskTypeDefinition
        {
            Name = name,
            ColorHex = hex,
            TextColorHex = "#FAF5EB",
            SortOrder = _app.Repository.GetTaskTypes().Count + 1
        });
        NewTypeNameBox.Text = string.Empty;
        LoadCategoriesAndTypes();
        SettingsChanged = true;
    }

    private void RemoveTaskType_Click(object sender, RoutedEventArgs e)
    {
        if (TaskTypesListBox.SelectedItem is not ComboOption opt) return;
        _app.Repository.DeleteTaskType(opt.Key);
        LoadCategoriesAndTypes();
        SettingsChanged = true;
    }

    private void TestToast_Click(object sender, RoutedEventArgs e) =>
        _app.NotificationService.ShowTestToast();

    private void ExportBackup_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "JSON backup (*.json)|*.json",
            FileName = $"table-n-task-backup-{DateTime.Now:yyyy-MM-dd}.json",
            InitialDirectory = _app.Paths.BackupsDir
        };
        if (dlg.ShowDialog(this) != true) return;

        var json = BackupService.ExportToJson(_app.Repository);
        File.WriteAllText(dlg.FileName, json);
        BackupStatusText.Text = $"Saved backup to {dlg.FileName}";
    }

    private void ImportMerge_Click(object sender, RoutedEventArgs e) => RunImport(replaceExisting: false);
    private void ImportReplace_Click(object sender, RoutedEventArgs e)
    {
        var confirm = System.Windows.MessageBox.Show(
            this,
            "Replace all current boards, schedule blocks, and tasks with the backup file?",
            "Replace Data",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;
        RunImport(replaceExisting: true);
    }

    private void RunImport(bool replaceExisting)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "JSON backup (*.json)|*.json",
            InitialDirectory = _app.Paths.BackupsDir
        };
        if (dlg.ShowDialog(this) != true) return;

        var json = File.ReadAllText(dlg.FileName);
        var result = BackupService.ImportFromJson(_app.Repository, json, replaceExisting);
        BackupStatusText.Text = result.Message;
        if (result.Success)
        {
            LoadCategoriesAndTypes();
            SettingsChanged = true;
        }
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        var cfg = _app.Config;
        cfg.PinMode = NormalFloatingRadio.IsChecked == true ? "NormalFloating" : "DesktopPinned";
        cfg.AutoStartWithWindows = AutoStartCheck.IsChecked == true;
        cfg.NotificationsEnabled = EnableNotifCheck.IsChecked == true;
        cfg.QuietMode = QuietModeCheck.IsChecked == true;
        cfg.NotifyUpcomingSchedule = NotifyScheduleCheck.IsChecked == true;
        if (int.TryParse(LeadMinutesBox.Text.Trim(), out var mins))
        {
            cfg.ScheduleLeadMinutes = Math.Clamp(mins, 1, 60);
        }
        cfg.NotifyTaskOneDayBefore = NotifyTask1dCheck.IsChecked == true;
        cfg.NotifyTaskOneHourBefore = NotifyTask1hCheck.IsChecked == true;
        cfg.NotifyTaskAtDueTime = NotifyTaskDueCheck.IsChecked == true;

        _app.ConfigService.SaveConfig(cfg);
        StartupAndTrayService.SetAutoStart(cfg.AutoStartWithWindows);
        SettingsChanged = true;
        DialogResult = true;
    }
}
