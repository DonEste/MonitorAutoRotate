# 2. Architecture

## Overview

```
 Samsung monitor ──DDC/CI (I²C over the cable)──► Targus dock (DisplayLink) ──USB──► DisplayLink driver
                                                                                        │
                                                                                        ▼
┌──────────────────────────── MonitorAutoRotate.exe (normal user) ────────────────────────────────┐
│                                                                                                 │
│  App.cs  (UI and startup)                                                                       │
│   ├─ Program.Main ── modes: tray | --read | --once; single-instance mutex; settings file          │
│   ├─ TrayApp ─────── icon, menu, poll timer, pause while the session is locked                  │
│   └─ FileLogger ──── log with rotation to .1                                                    │
│            │ calls                                                                              │
│            ▼                                                                                    │
│  Core.cs  (pure logic, no Windows calls, fully unit-tested)                                     │
│   ├─ RotationEngine ─ decides what to rotate (debounce, manual override, backoff, isolation)    │
│   ├─ Debouncer ────── N equal readings in a row                                                 │
│   ├─ OrientationMap ─ VCP → orientation (optionally inverted), width/height swap                │
│   ├─ Settings, Retry, LogText, LogRotation                                                      │
│   └─ interfaces ISensorSource / IDisplaySettings  ◄── ports                                     │
│            ▲ implemented by                                                                     │
│  Native.cs  (Windows adapters)                                                                  │
│   ├─ DdcSensorSource ─────── dxva2.dll: GetPhysicalMonitors… + GetVCPFeature…(0xAA)             │
│   └─ Win32DisplaySettings ── user32.dll: EnumDisplaySettings + ChangeDisplaySettingsEx          │
└─────────────────────────────────────────────────────────────────────────────────────────────────┘
```

This is a small **ports and adapters** (hexagonal) architecture: the decision logic (`Core.cs`) knows nothing about Windows. It talks to two interfaces. In production they are implemented by the adapters in `Native.cs`; in tests, by in-memory fakes (`tests/Fakes.cs`).

## One pass (every 1.5 s by default)
1. **Read.** `DdcSensorSource.ReadAll()` enumerates the displays (`EnumDisplayMonitors`), gets each one's name (`\\.\DISPLAY24`) and physical monitor, reads VCP 0xAA with up to 3 attempts 60 ms apart, and frees the handles.
2. **Validate.** A value outside 1..4 means "no reading": that display is left alone.
3. **Debounce.** 2 equal readings in a row are required (about 1.5 to 3 s), so nothing rotates halfway through a turn.
4. **Decide.** It only acts if the stable value differs from the last one applied to that display, which is why a manual change is respected until the monitor is rotated.
5. **Safeguards.** At least 3 s between rotations of one display. If Windows rejects a change, that target is not retried for 60 s.
6. **Apply.** `ChangeDisplaySettingsEx` with `CDS_UPDATEREGISTRY | CDS_NORESET` per display, swapping width and height between landscape and portrait, then a single commit: one flicker even if both displays rotate. Afterwards it checks that Windows really applied the orientation; if not, the rotation counts as failed.
7. **Clean up.** State of displays that no longer appear (disconnected or renamed after re-docking) is forgotten.
8. **Log** every rotation. The status is published for the menu under a lock.

## Threads
- **UI thread (WinForms):** icon, menu, session events.
- **Timer thread (.NET thread pool):** `RotationEngine.Tick`. An `Interlocked` flag prevents two passes from overlapping. The menu reads a copy of the status taken under a lock (`StatusSnapshot`).
- On exit it waits for the running pass to finish (`Timer.Dispose(WaitHandle)`).

## Design decisions
| Decision | Rejected alternative | Reason |
|---|---|---|
| C# with the .NET Framework 4.x `csc` | .NET 8 with the SDK | Builds on any Windows machine without downloading anything. |
| Polling every 1.5 s | Notification from the monitor | DDC/CI has no events: it can only be queried. |
| Read DDC/CI | External sensor (Arduino + accelerometer) | The monitor already has the sensor and reports it. |
| Shortcut in the Startup folder | Scheduled task or service | No admin needed. A service cannot change the display of the user's session. |
| Own mini test framework | xUnit/NUnit | No NuGet or network needed. |
| Respect manual changes | Always enforce the sensor | Finding QA-1: enforcing it fights the user. |
| Optional `InvertRotation` setting | Hard-coded mapping | Some manufacturers may use the opposite convention. |

## Security (summary)
- Runs `asInvoker` (manifest), never elevated. No network or IPC, apart from a local mutex.
- Native DLLs only from System32 (`DefaultDllImportSearchPaths`). Notepad opened by absolute path.
- The monitor's value can only select one of 4 orientations. Nothing is ever written to the monitor.
- Log lines are stripped of control characters and the log is capped (512 KB plus a `.1` backup).
- `build.ps1` publishes the SHA-256 of the exe and `install.ps1` verifies it before installing.

## Repository layout
```
src/Core.cs          pure logic
src/Native.cs        P/Invoke and adapters
src/App.cs           tray, logging, Main
src/app.manifest     asInvoker + PerMonitorV2 DPI
tests/*.cs           unit tests + mini framework
build.ps1            builds, runs the tests (no exe if they fail) and computes the hash
package.ps1          builds the release zip
install.ps1 / uninstall.ps1 / retry.ps1
.github/workflows/   CI: build, test, sign with SignPath on tags, publish the release
docs/                requirements, architecture, testing, review
```
