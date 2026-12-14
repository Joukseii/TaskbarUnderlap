# Installs TaskbarUnderlap for the current user and starts it.
# It also turns on "start with Windows" for TaskbarUnderlap, and for TranslucentTB if that is installed.
# Run it from the folder that holds TaskbarUnderlap.exe:
#   powershell -ExecutionPolicy Bypass -File .\install.ps1
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'TaskbarUnderlap.exe'
if (-not (Test-Path $source)) { throw "TaskbarUnderlap.exe was not found next to this script. Build it first with build.ps1." }

$target = Join-Path $env:LOCALAPPDATA 'Programs\TaskbarUnderlap'
$exe = Join-Path $target 'TaskbarUnderlap.exe'

# Close any running copy so the file can be replaced.
& $source --exit
Start-Sleep -Seconds 2
Get-Process TaskbarUnderlap -ErrorAction SilentlyContinue | Stop-Process -Force

New-Item -ItemType Directory -Force $target | Out-Null
Copy-Item $source $target -Force
# Files downloaded from the internet are marked as such, which makes Windows ask before every start.
Unblock-File $exe

# Start TaskbarUnderlap with Windows: the same entry as its own "Start with Windows" menu item.
Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name TaskbarUnderlap -Value "`"$exe`""
"TaskbarUnderlap installed to $exe and set to start with Windows."

# Shortcuts in the Start menu (so searching for "Taskbar Underlap" finds it) and on the desktop. They open
# its Settings window, starting it first if it isn't running.
$shell = New-Object -ComObject WScript.Shell
foreach ($folder in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) {
    $link = $shell.CreateShortcut((Join-Path $folder 'Taskbar Underlap.lnk'))
    $link.TargetPath = $exe
    $link.Arguments = '--settings'
    $link.WorkingDirectory = $target
    $link.Description = 'Continues apps under a see-through taskbar'
    $link.Save()
}
"Shortcuts added to the Start menu and the desktop."

# Start TranslucentTB (Microsoft Store version) with Windows: the switch in Settings > Apps > Startup.
$task = 'HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\28017CharlesMilette.TranslucentTB_v826wp6bftszj\TranslucentTB'
if (Test-Path $task) {
    Set-ItemProperty $task -Name State -Value 2 -Type DWord
    Set-ItemProperty $task -Name UserEnabledStartupOnce -Value 1 -Type DWord
    "TranslucentTB set to start with Windows."
} else {
    "TranslucentTB (Microsoft Store version) was not found. Install it and set its taskbar to Clear: see the README."
}

Start-Process $exe -ArgumentList '--settings'
"TaskbarUnderlap is running, with its Settings window open. Its blue icon is next to the clock."
