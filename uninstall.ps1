# Closes the program and removes autostart. Afterwards you can delete this folder.
# Usage:  powershell -ExecutionPolicy Bypass -File uninstall.ps1
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'bin\MonitorAutoRotate.exe'
$old = Join-Path $PSScriptRoot 'MonitorAutoRotate.exe'

# QA-17: only processes of this installation, not anything else with the same name.
Get-Process -Name MonitorAutoRotate -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $exe -or $_.Path -eq $old } |
    Stop-Process -Force

$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'MonitorAutoRotate.lnk'
Remove-Item -LiteralPath $lnk -ErrorAction SilentlyContinue
"Uninstalled."
