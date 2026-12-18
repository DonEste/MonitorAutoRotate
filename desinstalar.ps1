# Cierra el programa y quita el arranque automático. Luego puedes borrar esta carpeta.
# Uso:  powershell -ExecutionPolicy Bypass -File desinstalar.ps1
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'bin\MonitorAutoRotate.exe'
$old = Join-Path $PSScriptRoot 'MonitorAutoRotate.exe'

# QA-17: solo los procesos de esta instalación, no cualquiera con el mismo nombre.
Get-Process -Name MonitorAutoRotate -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $exe -or $_.Path -eq $old } |
    Stop-Process -Force

$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'MonitorAutoRotate.lnk'
Remove-Item -LiteralPath $lnk -ErrorAction SilentlyContinue
"Desinstalado."
