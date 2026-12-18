# Changelog

## 1.2.1 — 2026-12-18
- The whole repository is now in English: code comments, tray menu, log messages, scripts, documentation and CI.
- Scripts renamed: `instalar.ps1` → `install.ps1`, `desinstalar.ps1` → `uninstall.ps1`, `reintentar.ps1` → `retry.ps1`.
- Docs renamed to English file names.
- `InvertRotation` accepts `true/false`, `yes/no`, `on/off` and `1/0`.

## 1.2.0 — 2026-12-18
More monitor-agnostic.
- Optional settings file `bin\MonitorAutoRotate.ini` (example: `MonitorAutoRotate.ini.example`):
  - `InvertRotation`, for monitors that report the rotation the other way round (2 = 270°);
  - `PollIntervalMs` (500 to 60000). Resolves QA-13.
- `--read` logs the raw VCP 0xAA value, to check whether a monitor is compatible.
- README: compatibility section (requirements, known monitors and how to test one).
- 7 new tests (50 in total).

## 1.1.1 — 2026-12-18
Fixes from the re-review (see `docs/04-review.md`).
- `Commit` returns its result. If it fails, or if Windows accepts the change but the display does not change, the rotation is marked as failed and retried after the backoff (N-1, N-2, NEW-1).
- Logging never crashes the program (NEW-2).
- The pause while the session is locked is shown in the menu and does not depend on a single unlock event (N-3).
- DDC errors of displays that no longer exist are forgotten (N-4).
- 6 new tests (43 in total): commit failure, change not applied, transient DDC failure with a manual change, quick back-and-forth, degenerate input and starting already correct.
- Scripts saved as UTF-8 with BOM (PowerShell 5 garbled non-ASCII characters).
- **Pending:** hardware integration tests of 1.1.1. Smart App Control blocks the new unsigned executable (see review, R-1).

## 1.1.0 — 2026-12-18
Release after the security and quality review (see `docs/04-review.md`).

**Behavior**
- A manual orientation change is respected until the monitor is rotated again (QA-1).
- If Windows rejects a change, that target is not retried for 60 s, and at least 3 s pass between rotations of one display (QA-2, SEC-4).
- After re-docking, displays that disappeared are forgotten and resynchronized when they come back (QA-3).
- An error on one display does not stop the others (QA-7). The status shows "no reading" when a monitor does not respond (QA-8).
- If both displays rotate, everything is applied at once: a single flicker (QA-5).
- Automatic pause while the session is locked (QA-14).
- `--read` only reads and `--once` synchronizes (QA-15).

**Security**
- Native DLLs only from System32 (SEC-1). Notepad by absolute path (SEC-2).
- `asInvoker` manifest and PerMonitorV2 DPI awareness (SEC-10, QA-4).
- Range check of the Windows orientation; `--read`/`--once` log their errors (SEC-5).
- DDC/CI error codes are logged without flooding the log (SEC-8). Notice when another instance is already running (SEC-6).
- Control characters sanitized and log rotation to `.1` (SEC-7, QA-11).
- The installer verifies the build's SHA-256. Scripts only affect processes of this installation (SEC-3, SEC-9, QA-16, QA-17).

**Engineering**
- Code split into pure logic, Windows adapters and UI. 37 unit tests.
- `build.ps1`: builds, runs the tests, blocks the build if they fail and computes the hash.
- `dmDriverExtra = 0` before changing the mode (QA-6). Orderly timer shutdown (QA-10). UI exceptions caught (QA-19). Compiled with `/codepage:65001` (QA-18).

## 1.0.0 — 2026-12-18
- First working version: reads VCP 0xAA every 1.5 s and rotates the display. Tested on the real hardware.
