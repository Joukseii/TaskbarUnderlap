# Builds ScrollTest.exe from the real TaskbarUnderlap.cs and scrolls a folder of full-page screenshots
# past the taskbar, measuring flicker.
#   .\tests\run-scroll-test.ps1 -Pages <folder of .png> -Out <folder for pictures> [-Step 4]
param([Parameter(Mandatory)] [string]$Pages, [Parameter(Mandatory)] [string]$Out, [int]$Step = 4, [int]$Hold = 100)
$root = Split-Path $PSScriptRoot
$exe = Join-Path $env:TEMP 'ScrollTest.exe'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:exe /optimize+ /main:ScrollTest `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    "/out:$exe" "$root\TaskbarUnderlap.cs" "$PSScriptRoot\ScrollTest.cs"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& $exe $Pages $Out $Step $Hold
