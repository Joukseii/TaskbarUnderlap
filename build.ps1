# Builds TaskbarUnderlap.exe with the C# compiler that ships with Windows.
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /optimize+ "/win32manifest:$PSScriptRoot\app.manifest" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    "/out:$PSScriptRoot\TaskbarUnderlap.exe" "$PSScriptRoot\TaskbarUnderlap.cs"
exit $LASTEXITCODE
