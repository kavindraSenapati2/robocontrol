# RoboControl Progress

**Disclaimer:** Learning project, not for diagnosis or safety-critical use.

## Quick Commands

- **Build solution:** `dotnet build RoboControl.sln`
- **Run all tests:** `dotnet test RoboControl.sln`
- **Run the app:** `dotnet run --project src/RoboControl.App/RoboControl.App.csproj`

## Milestones

| ID | Milestone | Branch | Status | Notes |
|---|---|---|---|---|
| B1 | Project setup and protocol (Core) | `b1-protocol` | blocked | Compiles (0 warnings, 0 errors); `dotnet test` blocked by Windows Application Control (`0x800711C7`) on `RoboControl.Tests.dll` |
| B2 | Serial abstraction and simulator (Core) | `b2-serial-simulator` | not started | |
| B3 | WPF shell and connection (MVVM) | `b3-wpf-shell` | not started | |
| B4 | Control panels (jog, pose, home, E-stop) | `b4-controls` | not started | |
| B5 | Live charts (LiveCharts2) | `b5-live-charts` | not started | |
| B6 | Sequence recorder and player | `b6-sequences` | not started | |
| B7 | Settings, log export, CSV export | `b7-settings-export` | not started | |
| B8 | Arduino firmware and hardware docs | `b8-firmware-hardware` | not started | |
| B9 | Reliability pass (disconnect, timeout, malformed lines) | `b9-reliability` | not started | |
| B10 + Part 5 | Docs, spec, CI, HOW-IT-WORKS, RESUME-CHECK | `b10-docs` / `part5-finish` | not started | |

## Known Issues

- **BLOCKED:** Windows Application Control policy on this PC blocks execution of locally compiled unsigned `.NET` assemblies (`RoboControl.Tests.dll`, error `0x800711C7`), preventing `dotnet test` and running WPF `.exe` binaries locally.
