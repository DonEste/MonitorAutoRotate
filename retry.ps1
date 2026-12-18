# Retries running bin\MonitorAutoRotate.exe (Smart App Control blocks unsigned builds without reputation).
# If Windows allows it now: does a test read of the sensors and installs autostart.
# Usage:  powershell -ExecutionPolicy Bypass -File retry.ps1
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'bin\MonitorAutoRotate.exe'
$log = Join-Path $PSScriptRoot 'bin\MonitorAutoRotate.log'
if (-not (Test-Path -LiteralPath $exe)) { throw "$exe not found. Run build.ps1 first." }

try {
    $p = Start-Process -FilePath $exe -ArgumentList '--read' -PassThru -Wait
} catch {
    Write-Host "Windows still blocks the program (Smart App Control). Try again later." -ForegroundColor Yellow
    exit 1
}
if ($p.ExitCode -ne 0) { Write-Host "The program ran but returned exit code $($p.ExitCode). Check $log" -ForegroundColor Yellow; exit 1 }

Write-Host "Windows now allows the program. Sensor readings:" -ForegroundColor Green
Get-Content -LiteralPath $log -Tail 4 -Encoding UTF8
& (Join-Path $PSScriptRoot 'install.ps1')
