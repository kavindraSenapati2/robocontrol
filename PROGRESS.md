# RoboControl Progress

**Disclaimer:** Learning project, not for diagnosis or safety-critical use.

## Quick Commands

- **Build solution:** `dotnet build RoboControl.sln`
- **Run all tests:** `dotnet test RoboControl.sln`
- **Run the app:** `dotnet run --project src/RoboControl.App/RoboControl.App.csproj`

## Milestones

| ID | Milestone | Branch | Status | Notes |
|---|---|---|---|---|
| B1 | Project setup and protocol (Core) | `b1-protocol` | done | 17 xUnit tests passing (ProtocolCodec, LineAssembler, JointConfig) |
| B2 | Serial abstraction and simulator (Core) | `b2-serial-simulator` | done | 21 total xUnit tests passing (SerialPortService + SimulatedArmDevice) |
| B3 | WPF shell and connection (MVVM) | `b3-wpf-shell` | done | 22 total xUnit tests passing (MVVM Demo connect sends PING/OK) |
| B4 | Control panels (jog, pose, home, E-stop) | `b4-controls` | done | 23 total xUnit tests passing (jog rate limit, clamp, E-stop, clear) |
| B5 | Live charts (LiveCharts2) | `b5-live-charts` | done | 25 total xUnit tests passing; LiveChartsCore.SkiaSharpView.WPF 2.2.0 verified |
| B6 | Sequence recorder and player | `b6-sequences` | done | 29 total xUnit tests passing (play/pause/stop/loop/abort/JSON) |
| B7 | Settings, log export, CSV export | `b7-settings-export` | done | 32 total xUnit tests passing (settings round-trip, corrupt backup, invariant CSV) |
| B8 | Arduino firmware and hardware docs | `b8-firmware-hardware` | done | Sketch, WIRING.md, HARDWARE-TEST.md, 46 total tests passing |
| B9 | Reliability pass (disconnect, timeout, malformed lines) | `b9-reliability` | done | 49 total xUnit tests passing (disconnect/reconnect, 500ms timeout, corrupt lines) |
| B10 + Part 5 | Docs, spec, CI, HOW-IT-WORKS, RESUME-CHECK | `b10-docs` | done | README, SPEC, PR-CHECKLIST, CI, HOW-IT-WORKS, RESUME-CHECK complete |

## Known Issues

- `arduino-cli` is not installed on this PC, so `firmware/robo_arm/robo_arm.ino` has not been compiled yet (compile & upload via Arduino IDE when testing real hardware).
- Physical hardware tests in `docs/HARDWARE-TEST.md` remain blank until run on a real robotic arm.
- GitHub CLI (`gh`) is not installed, so remote creation on GitHub must be done by the owner before pushing.
