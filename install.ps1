# Installs autostart: a shortcut in the current user's Startup folder, then starts the program.
# Usage:  powershell -ExecutionPolicy Bypass -File install.ps1   (run build.ps1 first when building from source)
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'bin\MonitorAutoRotate.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "$exe not found. Run build.ps1 first." }

# SEC-3: check that the executable is the one produced by the build.
$hashFile = "$exe.sha256"
if (Test-Path -LiteralPath $hashFile) {
    $expected = (Get-Content -LiteralPath $hashFile -Raw).Trim()
    $actual = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    if ($expected -ne $actual) { throw "The hash of $exe does not match the build hash. Not installing." }
}

# Close a previous instance from this same path (or from the old v1.0 location in the root folder).
$old = Join-Path $PSScriptRoot 'MonitorAutoRotate.exe'
Get-Process -Name MonitorAutoRotate -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $exe -or $_.Path -eq $old } |
    ForEach-Object { $_.CloseMainWindow() | Out-Null; if (-not $_.WaitForExit(2000)) { $_.Kill() } }

$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'MonitorAutoRotate.lnk'
$s = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk)
$s.TargetPath = $exe
$s.WorkingDirectory = Split-Path -Parent $exe
$s.Description = "Rotates the display using the monitor's orientation sensor"
$s.Save()
if (-not (Test-Path -LiteralPath $lnk)) { throw "Could not create $lnk" }

Start-Process -FilePath $exe
"Installed. Shortcut: $lnk"
