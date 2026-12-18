# 1. Requirements

## Problem
Two Samsung S24H850QFN monitors, connected through a Targus USB-C DV4K dock (DisplayLink), detect their orientation with a built-in sensor (the on-screen menu rotates), but Windows does not rotate the picture. The orientation has to be changed by hand in Display settings.

## Finding that makes the solution possible
The monitor exposes the sensor reading over **DDC/CI**, VCP code **0xAA** (MCCS "Screen Orientation"): 1 = 0°, 2 = 90°, 3 = 180°, 4 = 270°. The DisplayLink driver passes DDC/CI through. Verified on the target machine: landscape monitor → 1, portrait monitor → 2, with about 97 % success per read.

## Functional requirements
| ID | Requirement |
|---|---|
| FR-1 | Detect the physical orientation of each monitor by reading VCP 0xAA. |
| FR-2 | When the monitor is rotated, rotate the matching Windows display in under 5 s. |
| FR-3 | Do not rotate while the monitor is still being turned (unstable readings). |
| FR-4 | Respect a manual orientation change made in Windows until the monitor is rotated again. |
| FR-5 | Ignore monitors without a sensor and failed readings, without touching their orientation. |
| FR-6 | Synchronize at startup and after re-docking. |
| FR-7 | Start automatically at sign-in. |
| FR-8 | Allow pausing, viewing the status and exiting from the system tray. |
| FR-9 | Log every rotation and every error to a log file. |
| FR-10 | Work with any monitor that reports VCP 0xAA, including the inverted rotation convention (configurable). |

## Non-functional requirements
| ID | Requirement |
|---|---|
| NFR-1 | Run as a normal user, without administrator rights. |
| NFR-2 | No external dependencies: only the .NET Framework 4.x that ships with Windows. |
| NFR-3 | No loops: if Windows rejects a change, do not retry it without a pause. |
| NFR-4 | Low overhead: one DDC/CI query per monitor every 1.5 s, none while the session is locked. |
| NFR-5 | Never write to the monitor (read only). |
| NFR-6 | Decision logic covered by unit tests. |

## Out of scope
- Monitors without a rotation sensor, or whose firmware does not report VCP 0xAA.
- Rearranging the relative position of the displays after a rotation (Windows does that).
