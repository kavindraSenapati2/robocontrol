# RoboControl Resume Verification Checklist

**Disclaimer:** Learning project, not for safety-critical or clinical use.

| Resume Claim | Evidence in Repository | Status | What Still Requires Your Action |
|---|---|---|---|
| WPF desktop dashboard in C# (.NET) controlling an Arduino-based arm over serial (COM port): jog controls, position commands, sequence playback | [MainWindow.xaml](src/RoboControl.App/MainWindow.xaml), [MainViewModel.cs](src/RoboControl.App/ViewModels/MainViewModel.cs), [SerialPortService.cs](src/RoboControl.Core/Transport/SerialPortService.cs), [SequencePlayer.cs](src/RoboControl.Core/Services/SequencePlayer.cs), [robo_arm.ino](firmware/robo_arm/robo_arm.ino) | **Done (Demo & Serial code)** | Physical Arduino flashing & testing with a real arm (or keep wording honest as *"simulator-based testing"* if no hardware is connected yet). |
| Live sensor visualisation (temperature, pressure, position) with LiveCharts | [TelemetryChartsViewModel.cs](src/RoboControl.App/ViewModels/TelemetryChartsViewModel.cs) using `LiveChartsCore.SkiaSharpView.WPF` `2.2.0` (`CartesianChart`), bounded 60 s windows, `<= 10 Hz` refresh, [TelemetryTests.cs](tests/RoboControl.Tests/TelemetryTests.cs) | **Done** | Visually observe the live charts in Demo mode for a 5-minute soak and capture screenshots. |
| Responsive WPF UI with XAML data binding, settings persistence, command logging, CSV export | Data-bound XAML (`MainWindow.xaml`, `AutoScrollBehavior`, `InverseBooleanConverter`), [SettingsService.cs](src/RoboControl.Core/Services/SettingsService.cs), [ExportService.cs](src/RoboControl.Core/Services/ExportService.cs), [SettingsAndExportTests.cs](tests/RoboControl.Tests/SettingsAndExportTests.cs) | **Done** | — |
| xUnit tests for the communication protocol | [ProtocolTests.cs](tests/RoboControl.Tests/ProtocolTests.cs), [SimulatorTests.cs](tests/RoboControl.Tests/SimulatorTests.cs), [ProtocolConformanceTests.cs](tests/RoboControl.Tests/ProtocolConformanceTests.cs), [ReliabilityTests.cs](tests/RoboControl.Tests/ReliabilityTests.cs) (**49 xUnit tests passed**) | **Done** | — |
| Structured debugging and hardware integration testing | Simulator reliability tests & [HARDWARE-TEST.md](docs/HARDWARE-TEST.md) checklist created | **Partly (Simulator only)** | `arduino-cli` is not installed (`robo_arm.ino` uncompiled) and no physical arm was attached. Either run [HARDWARE-TEST.md](docs/HARDWARE-TEST.md) on real hardware or state *"simulator-based testing"* on your resume. |
| Technical specification documents | [docs/PROTOCOL.md](docs/PROTOCOL.md), [docs/WIRING.md](docs/WIRING.md), [docs/SPEC.md](docs/SPEC.md), [HOW-IT-WORKS.md](HOW-IT-WORKS.md) | **Done** | Read `HOW-IT-WORKS.md` until you can explain every file and all 15 interview Q&As. |
| Version-controlled with Git | Branch-per-milestone Git history (`b1-protocol` through `b10-docs`) merged cleanly to `main` | **Partly** | Create an empty `robocontrol` repository on GitHub and push local branches + `main`. |

## Screenshots to Capture Manually

Run `dotnet run --project src/RoboControl.App/RoboControl.App.csproj` and save into `docs/screenshots/`:
1. `docs/screenshots/01-demo-live-charts.png` — Connected in Demo mode after moving joints, showing all 3 LiveCharts2 charts and Command Log.
2. `docs/screenshots/02-emergency-stop-banner.png` — Window showing the red `STOPPED` banner and `Clear Stop` button.
3. `docs/screenshots/03-sequence-playback.png` — `Sequences` tab showing recorded steps playing back.
