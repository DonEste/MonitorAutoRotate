# Monitor Auto Rotate

Automatically rotates the Windows display when you physically rotate the monitor. It reads the monitor's own built-in orientation sensor over DDC/CI (MCCS VCP code `0xAA`), so no extra hardware is needed. It also works through DisplayLink docks.

- Tray app, runs as a normal user (no admin), no network access, never writes to the monitor.
- Debounced: nothing rotates while you are still turning the monitor. A manual orientation change in Windows is respected until the monitor is rotated again.
- Download: [Releases](https://github.com/DonEste/MonitorAutoRotate/releases). Code signing by SignPath Foundation (application pending; current releases are unsigned).
- [Code signing policy](CODE_SIGNING_POLICY.md) · License: [MIT](LICENSE)

## Compatibility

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

**Test any monitor:** run `bin\MonitorAutoRotate.exe --read` once with the monitor in landscape and once in portrait, then open `bin\MonitorAutoRotate.log`. If the `VCP 0xAA` value changes (e.g. `1` → `2`), the monitor is compatible. "No reading" means the monitor does not report it or DDC/CI is disabled.

**Picture upside down after rotating?** Some manufacturers report the rotation the other way round. Copy `MonitorAutoRotate.ini.example` to `bin\MonitorAutoRotate.ini` and set `InvertRotation=true`.

## Usage

| Action | Command |
|---|---|
| Build and test from source | `powershell -ExecutionPolicy Bypass -File build.ps1` |
| Install (starts automatically at sign-in) | `powershell -ExecutionPolicy Bypass -File install.ps1` |
| Retry if Smart App Control blocked the exe | `powershell -ExecutionPolicy Bypass -File retry.ps1` |
| Uninstall | `powershell -ExecutionPolicy Bypass -File uninstall.ps1` |
| Only read the sensors (diagnostics) | `bin\MonitorAutoRotate.exe --read` |
| Synchronize once and exit | `bin\MonitorAutoRotate.exe --once` |

Right-click the tray icon for the status of each monitor, Pause, Open log and Exit.
Log file: `bin\MonitorAutoRotate.log`.

Building only needs the .NET Framework 4.x that ships with Windows (no SDK or NuGet).

## Documentation

1. [Requirements](docs/01-requirements.md)
2. [Architecture](docs/02-architecture.md)
3. [Testing](docs/03-testing.md)
4. [Security and quality review](docs/04-review.md)

History: [CHANGELOG.md](CHANGELOG.md)
