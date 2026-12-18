# Monitor Auto Rotate

**English** · [Español](#español)

Automatically rotates the Windows display when you physically rotate the monitor. It reads the monitor's own built-in orientation sensor over DDC/CI (MCCS VCP code `0xAA`), so no extra hardware is needed. It also works through DisplayLink docks.

Tested with 2 × Samsung S24H850QFN on a Targus USB-C DV4K dock (DisplayLink), Windows 11. Any monitor whose firmware reports VCP `0xAA` should work.

- Tray app, runs as a normal user (no admin), no network access, never writes to the monitor.
- Debounced (no rotation while you are still turning the monitor). A manual orientation change in Windows is respected until the monitor is rotated again.
- Build: `powershell -ExecutionPolicy Bypass -File build.ps1` (only needs the .NET Framework 4.x that ships with Windows). Install: `instalar.ps1`. Uninstall: `desinstalar.ps1`.
- [Code signing policy](CODE_SIGNING_POLICY.md) · License: [MIT](LICENSE)

---

## Español

Rota automáticamente las pantallas de Windows cuando giras el monitor físicamente. Usa el sensor de orientación que ya trae el monitor y lo lee por DDC/CI (código VCP 0xAA). Funciona a través de docks DisplayLink.

Probado con 2 × Samsung S24H850QFN y un dock Targus USB-C DV4K en Windows 11.

## Uso
| Acción | Comando |
|---|---|
| Compilar y probar | `powershell -ExecutionPolicy Bypass -File build.ps1` |
| Instalar (arranca solo al iniciar sesión) | `powershell -ExecutionPolicy Bypass -File instalar.ps1` |
| Reintentar si Smart App Control bloqueó el exe |  `powershell -ExecutionPolicy Bypass -File reintentar.ps1` |
| Desinstalar | `powershell -ExecutionPolicy Bypass -File desinstalar.ps1` |
| Solo leer los sensores (diagnóstico) | `bin\MonitorAutoRotate.exe --read` |
| Sincronizar una vez y salir | `bin\MonitorAutoRotate.exe --once` |

Clic derecho en el icono de la bandeja: estado de cada monitor, Pausar, Abrir registro, Salir.
Registro: `bin\MonitorAutoRotate.log`.

## Documentación
1. [Requisitos](docs/01-requisitos.md)
2. [Arquitectura](docs/02-arquitectura.md)
3. [Pruebas](docs/03-pruebas.md)
4. [Revisión de seguridad y calidad](docs/04-revision.md)

Historial: [CHANGELOG.md](CHANGELOG.md) · [Política de firma de código (Code signing policy)](CODE_SIGNING_POLICY.md) · Licencia: [MIT](LICENSE)
