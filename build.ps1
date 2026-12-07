<#
  Builds DDC Monitor Tray with the C# compiler that ships with Windows (.NET Framework 4.x).
  No Visual Studio or .NET SDK needed.

    .\build.ps1            # -> dist\LGMonitorTray.exe
#>
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe not found. .NET Framework 4.x is required (included with Windows 10/11).' }

$root = $PSScriptRoot
$out  = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $out | Out-Null

& $csc /nologo /target:winexe /optimize /out:"$out\LGMonitorTray.exe" "$root\src\LGMonitorTray.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)" }
Write-Host "Built $out\LGMonitorTray.exe"
