# 3. Testing

## How to run
```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```
`build.ps1` builds and runs `bin\Tests.exe`. **If a test fails, the executable is not built.** Compiler warnings are treated as errors (`/warnaserror+`). GitHub Actions runs the same script on every push.

## Unit tests (50, all passing)
| Group | Tests | Covers |
|---|---|---|
| OrientationMapTests | 7 | VCP 1..4 mapping, invalid values (−2, −1, 0, 5, 0xFF, max), portrait/landscape, width/height swap in the 4 cases, names |
| DebouncerTests | 5 | Stable after 2 reads, restart on change, independent displays, forgetting, invalid argument |
| RotationEngineTests | 13 | Debounce, nothing to do when already matching, **manual change respected (QA-1)**, backoff after failure (60 s), error code, minimum interval, invalid reading → "no reading", error isolation between displays, single commit, re-docking (QA-3), forced mode, unknown display, null arguments |
| LogTextTests | 3 | Line breaks removed (log forging), event and status formatting |
| RetryTests | 3 | Success on first attempt, success after failures, exhaustion (no sleep after the last attempt) |
| LogRotationTests | 1 | Rotation only above the limit |
| RegressionTests | 6 | (v1.1.1) Commit failure, change accepted but not applied, transient DDC failure that must not erase a manual change, quick back-and-forth deferred (not lost), null/empty/duplicate devices, starting already correct + manual change |
| SettingsTests | 7 | (v1.2.0) Defaults, comments, case-insensitive keys, word/numeric booleans, invalid values warned per line, interval limits, inverted mapping and its use in the engine |
| NativeLayoutTests | 5 | Size and offsets of `DEVMODEW` (220 B), `MONITORINFOEXW` (104 B), `PHYSICAL_MONITOR`, `dmSize` |

**Checking that the tests catch bugs (mutation):** the manual-change rule was deliberately disabled and `Respects_manual_orientation_until_the_sensor_changes` failed (36/37). It was then restored.

## Integration tests (real hardware, 2026-12-18, v1.1.0)
Setup: 2 × Samsung S24H850QFN through a Targus USB-C DV4K (DisplayLink), Windows 11.

| # | Test | Result |
|---|---|---|
| I-1 | `--read` reads both sensors | ✅ DISPLAY24 = 0°, DISPLAY25 = 90° (matches the physical orientation) |
| I-2 | Display in the wrong orientation before startup → fixed automatically at startup | ✅ fixed in ~2 s |
| I-3 | Manual change in Windows while running → respected | ✅ not reverted |
| I-4 | Physically rotating a monitor → Windows rotates | ✅ confirmed by the user (v1.0; detection logic unchanged in v1.1) |
| I-5 | Installation: autostart, `bin\` path, hash verification | ✅ |

**v1.1.1 and v1.2.0:** not tested on hardware: Smart App Control (enforce mode) blocked those unsigned builds (Code Integrity events 3033/3077). See `docs/04-review.md`, R-1.

**v1.2.1 (2026-12-18):** Smart App Control allowed this build. Retested on the same hardware:

| # | Test | Result |
|---|---|---|
| I-1 | `--read` logs the raw values | ✅ DISPLAY24: VCP 0xAA = 1 → Landscape; DISPLAY25: VCP 0xAA = 2 → Portrait |
| I-2 | Wrong orientation before startup → fixed at startup | ✅ fixed in ~1 s |
| I-3 | Manual change in Windows while running → respected | ✅ not reverted |
| I-5 | `retry.ps1` → read test + installation | ✅ |

## Not covered by automated tests
- The real DDC/CI and `ChangeDisplaySettingsEx` calls: they depend on the hardware and are covered by the integration tests.
- The tray icon and menu (WinForms): checked by hand.
- Several cloned monitors on one logical display (cannot be tested with this setup).
