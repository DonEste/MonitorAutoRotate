# 4. Security and quality review report

**Date:** 2026-12-18 · **Versions reviewed:** v1.0.0 (first round) and v1.1.0 (re-review) · **Final fixes:** v1.1.1

## Process
Two independent reviewer agents, in read-only mode (they neither ran nor modified anything):

| Reviewer | Focus |
|---|---|
| **Security** | Threat model, trust in DDC/CI data, P/Invoke, DLL loading, install location, logging, mutex, scripts, build integrity |
| **Quality** | Correctness, threading, resources, error handling, testability, maintainability, performance, scripts |

Cycle: **review of v1.0 → fixes + refactor + tests (v1.1.0) → re-review of v1.1.0 by the same reviewers → fixes from the re-review (v1.1.1)**.

## Result

| | v1.0.0 | v1.1.0 | v1.1.1 |
|---|---|---|---|
| **Security** (10 = most secure) | 8/10, low risk | **9/10, very low risk** | The 2 informational robustness items (NEW-1, NEW-2) fixed; not re-scored |
| **Quality** | 6/10 | **8/10** | N-1 to N-4, the 2 security robustness items and 5 of the 7 test gaps fixed; not re-scored |
| Unit tests | 0 | 37 | 43 (50 in v1.2.0) |
| Open critical or high findings | 1 (QA-1) | 0 | 0 |

**Verdict:** a safe personal tool. It is not a privilege boundary: it runs as a normal user, has no network surface and only reads from the monitor (never writes). What remains open is acceptable for personal use and in no case allows privilege escalation or remote attack.

## Security findings
| ID | Sev. | Finding | Final status |
|---|---|---|---|
| SEC-1 | Low | `dxva2.dll` could be loaded from the exe folder, which the user can write to (DLL planting) | ✅ Fixed: loaded from System32 only |
| SEC-2 | Low | `notepad.exe` was looked up by relative path | ✅ Fixed: absolute path, no ShellExecute |
| SEC-3 | Low | Unsigned binary in a user folder | 🟡 Partial: the installer verifies the SHA-256, but the `.sha256` sits in the same folder (detects corruption, not tampering). Still unsigned; SignPath signing in progress |
| SEC-4 | Low | Endless retries and rotation loops with an oscillating sensor | 🟡 Partial: 60 s backoff and 3 s interval. No automatic pause after N rotations per minute yet |
| SEC-5 | Low | Out-of-range index; `--once` could crash | ✅ Fixed |
| SEC-6 | Info | Another process can squat the mutex and block startup | ⚪ Accepted; now logged |
| SEC-7 | Info | Log handling | 🟡 Partial: rotation to `.1` and sanitizing. Still next to the exe, not in `%LOCALAPPDATA%` |
| SEC-8 | Info | `SetLastError` never read | ✅ Fixed: the code is logged without flooding |
| SEC-9 | Info | Script robustness | ✅ Fixed |
| SEC-10 | Info | No manifest | ✅ Fixed (`asInvoker`); signing pending |
| SEC-11 | Info | Data from the monitor | ✅ Already safe; a cap of 8 physical monitors was added |
| NEW-1 | Info | `Commit` ignored its result | ✅ Fixed in v1.1.1 |
| NEW-2 | Info | A logging exception could crash the process | ✅ Fixed in v1.1.1 |
| NEW-3 | Info | The log stores full stack traces (local paths) | ⚪ Accepted: the log is local |
| NEW-4 | Info | Minor race between reading and writing the mode | ⚪ Accepted: worst case is BADMODE, which triggers the backoff |

## Quality findings
| ID | Sev. | Finding | Final status |
|---|---|---|---|
| QA-1 | **High** | Fought the user: reverted manual changes every 1.5 s | ✅ Fixed: only acts when the sensor changes (with tests) |
| QA-2 | Medium | No backoff after a failure | ✅ Fixed |
| QA-3 | Medium | Ghost displays after re-docking | ✅ Fixed |
| QA-4 | Medium | No DPI awareness declared | ✅ Fixed (PerMonitorV2) |
| QA-5 | Medium | Two flickers when rotating two displays; positions | 🟡 Partial: single commit; Windows still decides the layout |
| QA-6 | Medium | `dmDriverExtra` not zeroed | ✅ Fixed |
| QA-7 | Low | An error on one display stopped the others | ✅ Fixed |
| QA-8 | Low | Status showed a stale value when the monitor did not respond | ✅ Fixed ("no reading") |
| QA-9 | Low | Only the first physical monitor is read (clone mode) | ⚪ Accepted and documented |
| QA-10 | Low | Exit did not wait for the timer | ✅ Fixed |
| QA-11 | Low | The log was deleted entirely | 🟡 Partial: rotates to `.1`; still next to the exe |
| QA-12 | Low | Public mutable status | ✅ Fixed |
| QA-13 | Low | Hard-coded interval and mapping | ✅ Fixed in v1.2.0 (`MonitorAutoRotate.ini`) |
| QA-14 | Low | Constant DDC traffic | 🟡 Partial: paused while the session is locked; not on power events |
| QA-15 | Low | `--once` rotated although presented as diagnostics | ✅ Fixed (separate `--read`) |
| QA-16 | Low | Installer without checks | ✅ Fixed |
| QA-17 | Low | Uninstaller killed by name | 🟡 Partial: filters by path; still a forced close (brief ghost tray icon) |
| QA-18 | Nit | Source encoding | ✅ Fixed (`/codepage:65001`) |
| QA-19 | Nit | Uncaught UI exceptions | ✅ Fixed |
| N-1 | Medium | If the commit failed, it was never retried | ✅ Fixed in v1.1.1 (with test) |
| N-2 | Low-Medium | No check that the display actually changed | ✅ Fixed in v1.1.1 (with test) |
| N-3 | Low | The lock pause depended on one event and was invisible | ✅ Fixed in v1.1.1 |
| N-4 | Nit | `lastError` never pruned | ✅ Fixed in v1.1.1 |
| N-5 | Nit | Stray v1.0 copy in the root folder | ✅ Removed (identical to the `v1.0.0` tag) |
| N-6 | Nit | Exit can take up to 5 s | ⚪ Accepted |

Test gaps raised in the re-review: 6 tests were added that cover 5 of the 7. `FileLogger` and the DDC error de-duplication remain untested: they would need a file-based integration test or a seam over the native calls.

## Open risks
| ID | Risk | Impact | Options |
|---|---|---|---|
| **R-1** | **Smart App Control** (enforce mode) decides per build: it blocked the unsigned v1.1.1 and v1.2.0 builds (Code Integrity events 3033/3077) and allowed v1.0.0, v1.1.0 and v1.2.1. | Any new unsigned build may be blocked on machines with Smart App Control. | Free signing through SignPath Foundation (application in progress). Alternatives: a paid code-signing certificate, or turning Smart App Control off (it can only be turned back on by resetting Windows). |
| R-2 | A DisplayLink driver update could stop passing DDC/CI | It would stop rotating (no damage) | `--read` works as a diagnostic |
| R-3 | Remaining partial items: log in `%LOCALAPPDATA%`, pause on oscillation, power events | Low | Future version |
