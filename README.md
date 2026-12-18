# Monitor Auto Rotate

**English** · [Español](#español)

Automatically rotates the Windows display when you physically rotate the monitor. It reads the monitor's own built-in orientation sensor over DDC/CI (MCCS VCP code `0xAA`), so no extra hardware is needed. It also works through DisplayLink docks.

Tested with 2 × Samsung S24H850QFN on a Targus USB-C DV4K dock (DisplayLink), Windows 11. Any monitor whose firmware reports VCP `0xAA` should work.

- Tray app, runs as a normal user (no admin), no network access, never writes to the monitor.
- Debounced (no rotation while you are still turning the monitor). A manual orientation change in Windows is respected until the monitor is rotated again.
- Build: `powershell -ExecutionPolicy Bypass -File build.ps1` (only needs the .NET Framework 4.x that ships with Windows). Install: `instalar.ps1`. Uninstall: `desinstalar.ps1`.
- Download: [Releases](https://github.com/DonEste/MonitorAutoRotate/releases). Code signing by SignPath Foundation (application pending; current releases are unsigned).
- [Code signing policy](CODE_SIGNING_POLICY.md) · License: [MIT](LICENSE)

### Compatibility

It is **not** tied to Samsung or to one model. It uses the standard VESA MCCS code `0xAA` ("Screen Orientation"). Any monitor works if **all** of these are true:

1. The monitor has a **rotation sensor**. Most pivoting monitors do not: they turn physically but do not know it.
2. Its firmware **reports the sensor over DDC/CI** with code `0xAA`.
3. **DDC/CI is enabled** in the monitor's on-screen menu.
4. The GPU, dock or adapter **passes DDC/CI through**. DisplayLink docks do since driver 8.1. Some KVM switches, cheap adapters and HDMI splitters do not.

| Monitor | Status |
|---|---|
| Samsung S24H850QFN (through a Targus DisplayLink dock) | ✅ Verified |
| HP Z24n G2 | Reported working with the same technique by a [third party](https://gist.github.com/ireun/fc24cb66ec7b06a0be6f0fb50ce1a84f) |
| Other Samsung monitors advertised with "MagicRotation Auto" (e.g. S24E850R, S28E850R, S32E850R) | Likely: Samsung's own tool reads the same sensor over DDC/CI. Not verified |

**Test any monitor:** run `bin\MonitorAutoRotate.exe --read` once with the monitor in landscape and once in portrait, then open `bin\MonitorAutoRotate.log`. If the `VCP 0xAA` value changes (e.g. `1` → `2`), the monitor is compatible. "No reading" means the monitor does not report it or DDC/CI is off.

**Picture upside down after rotating?** Some manufacturers report the turn the other way round. Copy `MonitorAutoRotate.ini.example` to `bin\MonitorAutoRotate.ini` and set `InvertRotation=true`.

---

## Español

Rota automáticamente las pantallas de Windows cuando giras el monitor físicamente. Usa el sensor de orientación que ya trae el monitor y lo lee por DDC/CI (código VCP 0xAA). Funciona a través de docks DisplayLink.

Probado con 2 × Samsung S24H850QFN y un dock Targus USB-C DV4K en Windows 11. Debería funcionar con otros monitores (ver Compatibilidad).

### Compatibilidad

**No** depende de Samsung ni de un modelo en particular. Usa el código estándar VESA MCCS `0xAA` ("Screen Orientation"). Funciona con cualquier monitor que cumpla **todo** esto:

1. Tiene **sensor de giro**. La mayoría de los monitores que pivotan no lo tienen: giran físicamente, pero no lo saben.
2. Su firmware **informa el sensor por DDC/CI** con el código `0xAA`.
3. **DDC/CI está activado** en el menú del monitor.
4. La tarjeta de video, el dock o el adaptador **dejan pasar DDC/CI**. Los docks DisplayLink lo hacen desde el driver 8.1. Algunos KVM, adaptadores baratos y divisores HDMI no.

| Monitor | Estado |
|---|---|
| Samsung S24H850QFN (por dock Targus DisplayLink) | ✅ Verificado |
| HP Z24n G2 | Un [tercero](https://gist.github.com/ireun/fc24cb66ec7b06a0be6f0fb50ce1a84f) informa que funciona con la misma técnica |
| Otros Samsung que anuncian "MagicRotation Auto" (p. ej. S24E850R, S28E850R, S32E850R) | Probable: la herramienta de Samsung lee el mismo sensor por DDC/CI. No verificado |

**Para probar cualquier monitor:** ejecuta `bin\MonitorAutoRotate.exe --read` una vez con el monitor horizontal y otra con el monitor vertical, y abre `bin\MonitorAutoRotate.log`. Si el valor `VCP 0xAA` cambia (por ejemplo, de `1` a `2`), el monitor es compatible. "Sin lectura" significa que el monitor no lo informa o que DDC/CI está desactivado.

**¿La imagen queda de cabeza al girar?** Algunos fabricantes informan el giro en sentido contrario. Copia `MonitorAutoRotate.ini.example` como `bin\MonitorAutoRotate.ini` y pon `InvertRotation=true`.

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
