# Compila el programa y las pruebas, y corre las pruebas.
# Uso:  powershell -ExecutionPolicy Bypass -File build.ps1
# Solo necesita el .NET Framework 4.x que trae Windows (sin SDK ni NuGet).
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "No se encontró el compilador: $csc" }

$bin = Join-Path $root 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null

$src    = @('Core.cs', 'Native.cs') | ForEach-Object { Join-Path $root "src\$_" }
$app    = Join-Path $root 'src\App.cs'
$tests  = Get-ChildItem -LiteralPath (Join-Path $root 'tests') -Filter *.cs | ForEach-Object { $_.FullName }
$common = @('/nologo', '/codepage:65001', '/warnaserror+', '/optimize+')

Write-Host '== Compilando pruebas'
& $csc @common /target:exe "/out:$bin\Tests.exe" @src @tests
if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación de las pruebas' }

Write-Host '== Corriendo pruebas'
& "$bin\Tests.exe"
if ($LASTEXITCODE -ne 0) { throw 'Hay pruebas fallidas: no se genera el ejecutable' }

Write-Host '== Compilando MonitorAutoRotate.exe'
& $csc @common /target:winexe "/win32manifest:$root\src\app.manifest" "/out:$bin\MonitorAutoRotate.exe" @src $app
if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación del programa' }

$hash = (Get-FileHash -LiteralPath "$bin\MonitorAutoRotate.exe" -Algorithm SHA256).Hash
Set-Content -LiteralPath "$bin\MonitorAutoRotate.exe.sha256" -Value $hash -Encoding ascii
Write-Host "== Listo: bin\MonitorAutoRotate.exe  SHA-256 $hash"
