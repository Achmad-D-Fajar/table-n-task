using System.Drawing;
using System.Drawing.Drawing2D;
using Microsoft.Win32;
using TableNTaskWidget.Core.Services;
using WinForms = System.Windows.Forms;

namespace TableNTaskWidget.Services;

public sealed class StartupAndTrayService : IDisposable
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "TableNTaskWidget";

    private WinForms.NotifyIcon? _notifyIcon;
    private Icon? _generatedIcon;
    private WinForms.ToolStripMenuItem? _lockMenuItem;
    private WinForms.ToolStripMenuItem? _quietMenuItem;
    private bool _disposed;

    public event Action? ShowRequested;
    public event Action? QuickAddTaskRequested;
    public event Action<string>? PresetRequested;
    public event Action? ToggleQuietRequested;
    public event Action? ToggleLockRequested;
    public event Action? SettingsRequested;
    public event Action? ExitRequested;

    public void InitializeTray(bool isLocked, bool isQuiet)
    {
        if (_notifyIcon is not null) return;

        try
        {
            var streamInfo = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/table-n-task.ico"));
            if (streamInfo is not null)
            {
                using var s = streamInfo.Stream;
                _generatedIcon = new Icon(s);
            }
        }
        catch { }
        _generatedIcon ??= CreateWarmGridIcon();

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Show Widget", null, (_, _) => ShowRequested?.Invoke());
        menu.Items.Add("Quick Add Task", null, (_, _) => QuickAddTaskRequested?.Invoke());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Preset: UM Reguler", null, (_, _) => PresetRequested?.Invoke(SchedulePresets.UmRegulerKey));
        menu.Items.Add("Preset: UM Bulan Puasa", null, (_, _) => PresetRequested?.Invoke(SchedulePresets.UmPuasaKey));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        _quietMenuItem = new WinForms.ToolStripMenuItem("Quiet Mode (Mute Toasts)", null, (_, _) => ToggleQuietRequested?.Invoke())
        {
            Checked = isQuiet
        };
        _lockMenuItem = new WinForms.ToolStripMenuItem("Lock Position", null, (_, _) => ToggleLockRequested?.Invoke())
        {
            Checked = isLocked
        };
        menu.Items.Add(_quietMenuItem);
        menu.Items.Add(_lockMenuItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Settings", null, (_, _) => SettingsRequested?.Invoke());
        menu.Items.Add("Exit", null, (_, _) => ExitRequested?.Invoke());

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _generatedIcon,
            Text = "Task & Table",
            Visible = true,
            ContextMenuStrip = menu
        };
        _notifyIcon.DoubleClick += (_, _) => ShowRequested?.Invoke();
    }

    public void UpdateStates(bool isLocked, bool isQuiet)
    {
        if (_lockMenuItem is not null) _lockMenuItem.Checked = isLocked;
        if (_quietMenuItem is not null) _quietMenuItem.Checked = isQuiet;
    }

    public void UpdateTooltip(int openTasks, int overdueTasks)
    {
        if (_notifyIcon is null) return;
        _notifyIcon.Text = overdueTasks > 0
            ? $"Task & Table ({openTasks} open, {overdueTasks} overdue)"
            : openTasks > 0
                ? $"Task & Table ({openTasks} open tasks)"
                : "Task & Table";
    }

    public static void SetAutoStart(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null) return;

            if (enabled)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue(AppName, $"\"{exePath}\"");
                }
            }
            else
            {
                key.DeleteValue(AppName, throwOnMissingValue: false);
            }

            using var approved = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
            if (approved is not null)
            {
                if (enabled)
                    approved.SetValue(AppName, new byte[] { 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
                else
                    approved.DeleteValue(AppName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Ignore registry write failures in restricted environments.
        }
    }

    public static bool CreateDesktopShortcut(out string shortcutPath, out string error)
    {
        shortcutPath = string.Empty;
        error = string.Empty;
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
            {
                error = "Could not determine executable path.";
                return false;
            }

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                error = "Windows Script Host is unavailable.";
                return false;
            }

            dynamic shell = Activator.CreateInstance(shellType)!;
            var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var oldShortcutPath = System.IO.Path.Combine(desktopDir, "Table & Task.lnk");
            try
            {
                if (System.IO.File.Exists(oldShortcutPath))
                    System.IO.File.Delete(oldShortcutPath);
            }
            catch { }

            shortcutPath = System.IO.Path.Combine(desktopDir, "Task & Table.lnk");
            var shortcut = shell.CreateShortcut(shortcutPath);
            shortcut.TargetPath = exePath;
            shortcut.WorkingDirectory = System.IO.Path.GetDirectoryName(exePath) ?? string.Empty;
            shortcut.IconLocation = $"{exePath},0";
            shortcut.Description = "Task & Table (Local Task Reminder & Schedule Timetable)";
            shortcut.Save();
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static Icon CreateWarmGridIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.None;
            g.Clear(Color.Transparent);

            using var outer = new SolidBrush(Color.FromArgb(74, 59, 44));
            g.FillRectangle(outer, 2, 2, 28, 28);

            using var body = new SolidBrush(Color.FromArgb(250, 245, 235));
            g.FillRectangle(body, 4, 4, 24, 24);

            using var bar = new SolidBrush(Color.FromArgb(110, 53, 44));
            g.FillRectangle(bar, 4, 4, 24, 6);

            using var grid = new SolidBrush(Color.FromArgb(221, 208, 186));
            g.FillRectangle(grid, 4, 17, 24, 2);
            g.FillRectangle(grid, 14, 10, 2, 18);

            using var blk = new SolidBrush(Color.FromArgb(156, 82, 59));
            g.FillRectangle(blk, 6, 12, 6, 4);

            using var ok = new SolidBrush(Color.FromArgb(79, 109, 58));
            g.FillRectangle(ok, 18, 21, 8, 5);
        }

        var hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
        _generatedIcon?.Dispose();
        _generatedIcon = null;
    }
}
