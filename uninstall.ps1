# Removes TaskbarUnderlap for the current user. TranslucentTB is left as it is.
#   powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
$target = Join-Path $env:LOCALAPPDATA 'Programs\TaskbarUnderlap'
$exe = Join-Path $target 'TaskbarUnderlap.exe'

if (Test-Path $exe) { & $exe --exit; Start-Sleep -Seconds 2 }
Get-Process TaskbarUnderlap -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name TaskbarUnderlap -ErrorAction SilentlyContinue
if (Test-Path $target) { Remove-Item $target -Recurse -Force }
"TaskbarUnderlap removed."
