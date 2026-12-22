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
$desktopShortcutPath = Join-Path $desktopPath "Table & Task.lnk"
$desktopShortcut = $shell.CreateShortcut($desktopShortcutPath)
$desktopShortcut.TargetPath = $exePath
$desktopShortcut.WorkingDirectory = $workingDir
$desktopShortcut.IconLocation = "$exePath,0"
$desktopShortcut.Description = "Table & Task (Local Schedule Timetable & Task Reminder)"
$desktopShortcut.Save()
Write-Output "Created Desktop shortcut: $desktopShortcutPath"

if (-not $SkipStartMenu) {
    $programsPath = [Environment]::GetFolderPath("Programs")
    $startShortcutPath = Join-Path $programsPath "Table & Task.lnk"
    $startShortcut = $shell.CreateShortcut($startShortcutPath)
    $startShortcut.TargetPath = $exePath
    $startShortcut.WorkingDirectory = $workingDir
    $startShortcut.IconLocation = "$exePath,0"
    $startShortcut.Description = "Table & Task (Local Schedule Timetable & Task Reminder)"
    $startShortcut.Save()
    Write-Output "Created Start Menu shortcut: $startShortcutPath"
}
