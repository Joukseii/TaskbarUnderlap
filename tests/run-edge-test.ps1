# Builds EdgeTest.exe from the real TaskbarUnderlap.cs and runs it on a folder of full-page screenshots.
#   .\tests\run-edge-test.ps1 -Pages <folder of .png> -Out <folder for result sheets> [-Step 8] [-Keep 8]
param([Parameter(Mandatory)] [string]$Pages, [Parameter(Mandatory)] [string]$Out, [int]$Step = 8, [int]$Keep = 8, [string]$Grain = "")
$root = Split-Path $PSScriptRoot
$exe = Join-Path $env:TEMP 'EdgeTest.exe'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:exe /optimize+ /main:EdgeTest `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    "/out:$exe" "$root\TaskbarUnderlap.cs" "$PSScriptRoot\EdgeTest.cs"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
if ($Grain) { & $exe $Pages $Out $Step $Keep $Grain } else { & $exe $Pages $Out $Step $Keep }
