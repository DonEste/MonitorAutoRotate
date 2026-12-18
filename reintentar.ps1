# Reintenta ejecutar bin\MonitorAutoRotate.exe (bloqueado por Smart App Control mientras no tenga reputación).
# Si Windows ya lo permite: hace una lectura de prueba de los sensores e instala el arranque automático.
# Uso:  powershell -ExecutionPolicy Bypass -File reintentar.ps1
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'bin\MonitorAutoRotate.exe'
$log = Join-Path $PSScriptRoot 'bin\MonitorAutoRotate.log'
if (-not (Test-Path -LiteralPath $exe)) { throw "No existe $exe. Ejecuta primero build.ps1." }

try {
    $p = Start-Process -FilePath $exe -ArgumentList '--read' -PassThru -Wait
} catch {
    Write-Host "Windows sigue bloqueando el programa (Smart App Control). Prueba de nuevo más tarde." -ForegroundColor Yellow
    exit 1
}
if ($p.ExitCode -ne 0) { Write-Host "El programa corrió pero devolvió el código $($p.ExitCode). Revisa $log" -ForegroundColor Yellow; exit 1 }

Write-Host "Windows ya permite el programa. Lectura de sensores:" -ForegroundColor Green
Get-Content -LiteralPath $log -Tail 4
& (Join-Path $PSScriptRoot 'instalar.ps1')
