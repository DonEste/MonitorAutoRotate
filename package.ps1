# Packages a release: a zip with the exe (signed or not), its hash, the scripts and the documentation.
# Usage:  powershell -ExecutionPolicy Bypass -File package.ps1 -Version 1.2.1
param([Parameter(Mandatory = $true)][string]$Version)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$exe  = Join-Path $root 'bin\MonitorAutoRotate.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "$exe not found. Run build.ps1 first." }

# The tag version must match the executable's version.
$fileVersion = (Get-Item -LiteralPath $exe).VersionInfo.FileVersion
if ($fileVersion -ne "$Version.0") { throw "Requested version ($Version) does not match the exe version ($fileVersion)." }

# The hash is recomputed here because signing changes the file.
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
Set-Content -LiteralPath "$exe.sha256" -Value $hash -Encoding ascii

$name  = "MonitorAutoRotate-$Version"
$dist  = Join-Path $root 'dist'
$stage = Join-Path $dist $name
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $stage 'bin') | Out-Null
Copy-Item -LiteralPath $exe, "$exe.sha256" -Destination (Join-Path $stage 'bin')
foreach ($f in 'MonitorAutoRotate.ini.example', 'install.ps1', 'uninstall.ps1', 'retry.ps1', 'README.md', 'LICENSE', 'CODE_SIGNING_POLICY.md', 'CHANGELOG.md') {
    Copy-Item -LiteralPath (Join-Path $root $f) -Destination $stage
}
$zip = Join-Path $dist "$name.zip"
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
$sig = (Get-AuthenticodeSignature -LiteralPath $exe).Status
"Package: $zip  (exe SHA-256 $hash, signature: $sig)"
