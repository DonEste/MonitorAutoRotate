# Builds the program and the tests, and runs the tests.
# Usage:  powershell -ExecutionPolicy Bypass -File build.ps1
# Only needs the .NET Framework 4.x that ships with Windows (no SDK, no NuGet).
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "C# compiler not found: $csc" }

$bin = Join-Path $root 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null

$src    = @('Core.cs', 'Native.cs') | ForEach-Object { Join-Path $root "src\$_" }
$app    = Join-Path $root 'src\App.cs'
$tests  = Get-ChildItem -LiteralPath (Join-Path $root 'tests') -Filter *.cs | ForEach-Object { $_.FullName }
$common = @('/nologo', '/codepage:65001', '/warnaserror+', '/optimize+')

Write-Host '== Building tests'
& $csc @common /target:exe "/out:$bin\Tests.exe" @src @tests
if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }

Write-Host '== Running tests'
& "$bin\Tests.exe"
if ($LASTEXITCODE -ne 0) { throw 'Some tests failed: the executable is not built' }

Write-Host '== Building MonitorAutoRotate.exe'
& $csc @common /target:winexe "/win32manifest:$root\src\app.manifest" "/out:$bin\MonitorAutoRotate.exe" @src $app
if ($LASTEXITCODE -ne 0) { throw 'Program build failed' }

$hash = (Get-FileHash -LiteralPath "$bin\MonitorAutoRotate.exe" -Algorithm SHA256).Hash
Set-Content -LiteralPath "$bin\MonitorAutoRotate.exe.sha256" -Value $hash -Encoding ascii
Write-Host "== Done: bin\MonitorAutoRotate.exe  SHA-256 $hash"
