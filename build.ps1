# Builds bin\RemoteComputerID.exe using the C# compiler built into Windows (.NET Framework 4.x).
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$out = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $out | Out-Null

& $csc /nologo /target:winexe /optimize+ /platform:anycpu `
    "/out:$out\RemoteComputerID.exe" `
    "/win32manifest:$PSScriptRoot\src\app.manifest" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    "$PSScriptRoot\src\RemoteComputerID.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Get-Item "$out\RemoteComputerID.exe" | Select-Object FullName, Length
