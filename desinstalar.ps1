# Cierra el programa y quita el arranque automatico. Luego puedes borrar esta carpeta.
Get-Process MonitorAutoRotate -ErrorAction SilentlyContinue | Stop-Process -Force
$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'MonitorAutoRotate.lnk'
Remove-Item $lnk -ErrorAction SilentlyContinue
"Desinstalado."
