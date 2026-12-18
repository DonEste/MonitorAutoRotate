# Crea un acceso directo en la carpeta Inicio del usuario y arranca el programa.
$exe = Join-Path $PSScriptRoot 'MonitorAutoRotate.exe'
$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'MonitorAutoRotate.lnk'
$s = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk)
$s.TargetPath = $exe; $s.WorkingDirectory = $PSScriptRoot; $s.Description = 'Rota las pantallas segun el sensor del monitor'
$s.Save()
Start-Process $exe
"Instalado. Acceso directo: $lnk"
