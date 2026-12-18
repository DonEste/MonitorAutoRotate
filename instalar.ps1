# Instala el arranque automático: acceso directo en la carpeta Inicio del usuario, y arranca el programa.
# Uso:  powershell -ExecutionPolicy Bypass -File instalar.ps1   (antes: build.ps1)
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'bin\MonitorAutoRotate.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "No existe $exe. Ejecuta primero build.ps1." }

# SEC-3: verificar que el ejecutable es el que generó build.ps1.
$hashFile = "$exe.sha256"
if (Test-Path -LiteralPath $hashFile) {
    $expected = (Get-Content -LiteralPath $hashFile -Raw).Trim()
    $actual = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    if ($expected -ne $actual) { throw "El hash de $exe no coincide con el del build. No se instala." }
}

# Cerrar una instancia anterior de esta misma ruta (o de la versión vieja en la carpeta raíz).
$old = Join-Path $PSScriptRoot 'MonitorAutoRotate.exe'
Get-Process -Name MonitorAutoRotate -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $exe -or $_.Path -eq $old } |
    ForEach-Object { $_.CloseMainWindow() | Out-Null; if (-not $_.WaitForExit(2000)) { $_.Kill() } }

$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'MonitorAutoRotate.lnk'
$s = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk)
$s.TargetPath = $exe
$s.WorkingDirectory = Split-Path -Parent $exe
$s.Description = 'Rota las pantallas según el sensor del monitor'
$s.Save()
if (-not (Test-Path -LiteralPath $lnk)) { throw "No se pudo crear $lnk" }

Start-Process -FilePath $exe
"Instalado. Acceso directo: $lnk"
