param(
    [switch]$SkipStartMenu
)

$repoRoot = Split-Path -Parent $PSScriptRoot
$exePath = Join-Path $repoRoot "src\TableNTaskWidget\bin\Release\net8.0-windows10.0.19041.0\TableNTaskWidget.exe"

if (-not (Test-Path $exePath)) {
    throw "Could not find built executable at $exePath. Run build first using dotnet (or %LocalAppData%\Microsoft\dotnet\dotnet.exe)."
}

$shell = New-Object -ComObject WScript.Shell
$workingDir = Split-Path -Parent $exePath

$desktopPath = [Environment]::GetFolderPath("Desktop")
$oldDesktopShortcut = Join-Path $desktopPath "Table & Task.lnk"
if (Test-Path $oldDesktopShortcut) {
    Remove-Item $oldDesktopShortcut -Force -ErrorAction SilentlyContinue
}
$desktopShortcutPath = Join-Path $desktopPath "Task & Table.lnk"
$desktopShortcut = $shell.CreateShortcut($desktopShortcutPath)
$desktopShortcut.TargetPath = $exePath
$desktopShortcut.WorkingDirectory = $workingDir
$desktopShortcut.IconLocation = "$exePath,0"
$desktopShortcut.Description = "Task & Table (Local Task Reminder & Schedule Timetable)"
$desktopShortcut.Save()
Write-Output "Created Desktop shortcut: $desktopShortcutPath"

if (-not $SkipStartMenu) {
    $programsPath = [Environment]::GetFolderPath("Programs")
    $oldStartShortcut = Join-Path $programsPath "Table & Task.lnk"
    if (Test-Path $oldStartShortcut) {
        Remove-Item $oldStartShortcut -Force -ErrorAction SilentlyContinue
    }
    $startShortcutPath = Join-Path $programsPath "Task & Table.lnk"
    $startShortcut = $shell.CreateShortcut($startShortcutPath)
    $startShortcut.TargetPath = $exePath
    $startShortcut.WorkingDirectory = $workingDir
    $startShortcut.IconLocation = "$exePath,0"
    $startShortcut.Description = "Task & Table (Local Task Reminder & Schedule Timetable)"
    $startShortcut.Save()
    Write-Output "Created Start Menu shortcut: $startShortcutPath"
}
