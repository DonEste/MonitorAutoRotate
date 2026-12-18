# Empaqueta un release: zip con el exe (firmado o no), su hash, los scripts y la documentación.
# Uso:  powershell -ExecutionPolicy Bypass -File package.ps1 -Version 1.1.1
param([Parameter(Mandatory = $true)][string]$Version)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$exe  = Join-Path $root 'bin\MonitorAutoRotate.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "No existe $exe. Ejecuta primero build.ps1." }

# La versión del tag debe coincidir con la del ejecutable.
$fileVersion = (Get-Item -LiteralPath $exe).VersionInfo.FileVersion
if ($fileVersion -ne "$Version.0") { throw "La versión pedida ($Version) no coincide con la del exe ($fileVersion)." }

# El hash se recalcula aquí porque la firma cambia el archivo.
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
Set-Content -LiteralPath "$exe.sha256" -Value $hash -Encoding ascii

$name  = "MonitorAutoRotate-$Version"
$dist  = Join-Path $root 'dist'
$stage = Join-Path $dist $name
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $stage 'bin') | Out-Null
Copy-Item -LiteralPath $exe, "$exe.sha256" -Destination (Join-Path $stage 'bin')
Copy-Item -LiteralPath (Join-Path $root 'MonitorAutoRotate.ini.example') -Destination $stage
foreach ($f in 'instalar.ps1', 'desinstalar.ps1', 'reintentar.ps1', 'README.md', 'LICENSE', 'CODE_SIGNING_POLICY.md', 'CHANGELOG.md') {
    Copy-Item -LiteralPath (Join-Path $root $f) -Destination $stage
}
$zip = Join-Path $dist "$name.zip"
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
$sig = (Get-AuthenticodeSignature -LiteralPath $exe).Status
"Paquete: $zip  (exe SHA-256 $hash, firma: $sig)"
