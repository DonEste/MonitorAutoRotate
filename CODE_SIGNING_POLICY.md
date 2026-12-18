# Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org)

## What is signed
Only `MonitorAutoRotate.exe`, built from the source code in this repository by the GitHub Actions workflow
[`.github/workflows/build.yml`](.github/workflows/build.yml) on GitHub-hosted runners. No third-party binaries are included or signed.
Every signing request is approved manually before a release is published.

## Team roles
| Role | Members |
|---|---|
| Committers and reviewers | [DonEste](https://github.com/DonEste) |
| Approvers | [DonEste](https://github.com/DonEste) |

Changes from anyone outside the team (pull requests) are reviewed by a team member before merging.

## Privacy policy
This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

It reads the orientation sensor of the connected monitors (DDC/CI, VCP code 0xAA) and changes the Windows display orientation. Its only output is a local log file next to the executable.

## System changes
- **Display orientation:** the program changes the Windows display orientation of a monitor when that monitor is physically rotated. It can be paused or closed at any time from its tray icon.
- **Autostart:** `instalar.ps1` adds a shortcut to the current user's Startup folder. `desinstalar.ps1` removes it.
- It requires no administrator rights, installs no services or drivers, and writes nothing to the monitor.
