# RoboControl

Windows WPF desktop dashboard in C# (.NET 9) for controlling and monitoring a 4-DOF Arduino-based robotic arm over serial (COM port), featuring a built-in **Demo mode** simulator so every feature works without physical hardware.

> **Disclaimer:** **Learning project, not for safety-critical, clinical, or industrial control.** Use only with a separate external 5 V servo power supply and proper wiring precautions ([docs/WIRING.md](docs/WIRING.md)).

## Features

- **Connection & Built-in Demo Mode:** Choose a physical COM port or check **Demo mode** (`DEMO-ARM`) at `115200` baud; automatically sends `PING`, verifies `OK`, enables `STREAM,100` telemetry, and supports recovery/Reconnect on unexpected disconnect.
- **Joint Controls (`Base`, `Shoulder`, `Elbow`, `Gripper`):**
  - Hold-throttled jog buttons (`-` / `+`, `1° / 5° / 10°` step size, max 20 commands/sec).
  - Direct 4-angle pose command (`MOVEALL`) with soft-limit validation and clamping, plus **Home**.
  - Always-visible red **EMERGENCY STOP** button sending `STOP` immediately ahead of queued commands, with a red **STOPPED** banner and **Clear Stop** (`CLEAR`).
- **Live Telemetry Charts (`LiveChartsCore.SkiaSharpView.WPF 2.2.0`):**
  - Three rolling 60-second line charts: **Temperature (°C)**, **Gripper Force / Pressure (%)**, and **Joint Positions (commanded °)** alongside numeric readouts.
  - Background serial data is buffered in `TelemetryStore` and flushed to the UI at `<= 10 Hz` to keep rendering smooth.
- **Sequence Recorder & Player:** Record poses with per-step delays (`ms`), reorder/delete steps, play/pause/stop/loop, abort immediately on Emergency Stop or disconnect, and save/load sequences as JSON.
- **Settings & Exports:**
  - Persists last port, baud rate, editable joint limits, step size, and window size in `%AppData%\RoboControl\settings.json` (corrupt files are backed up automatically and reset safely to defaults).
  - Exports timestamped command logs (`.txt`) and telemetry CSV files (`CultureInfo.InvariantCulture` decimal dots and ISO 8601 UTC timestamps, with friendly Excel lock-error handling).
- **Arduino Firmware & Docs:** Ready-to-flash [robo_arm.ino](firmware/robo_arm/robo_arm.ino), [docs/PROTOCOL.md](docs/PROTOCOL.md), [docs/WIRING.md](docs/WIRING.md), and [docs/HARDWARE-TEST.md](docs/HARDWARE-TEST.md).

## Run in Demo Mode (No Hardware Needed)

```powershell
dotnet build RoboControl.sln
dotnet run --project src/RoboControl.App/RoboControl.App.csproj
```

1. Ensure **Demo mode** is checked (`DEMO-ARM`, `115200` baud).
2. Click **Connect** — the Command Log shows `TX PING`, `RX OK`, and `TX STREAM,100`.
3. Jog joints, test **Send Pose**, switch to **Sequences** to record/play a loop, and test **EMERGENCY STOP**.

## Connect Physical Arduino Hardware

1. Wire servos and sensors strictly following [docs/WIRING.md](docs/WIRING.md) (separate 5 V servo power supply, shared `GND`, `470–1000 µF` capacitor).
2. Flash [firmware/robo_arm/robo_arm.ino](firmware/robo_arm/robo_arm.ino) via Arduino IDE (`115200` baud), then close Serial Monitor.
3. Uncheck **Demo mode**, click **Refresh**, select your Arduino COM port, and click **Connect**.
4. Work through the checklist in [docs/HARDWARE-TEST.md](docs/HARDWARE-TEST.md).

## Run Automated Tests

```powershell
dotnet test RoboControl.sln
```

Latest verified test run: **49 xUnit tests passed** (covering protocol codec, line reassembly, simulator behavior, ViewModels, throttled charts, sequence playback, settings/corrupt backup, CSV export, firmware/spec conformance, and disconnect/timeout/malformed-line reliability).

## Screenshots (To Be Captured After Local Desktop Run)

- `docs/screenshots/01-demo-live-charts.png` — Connected Demo mode showing live scrolling Temperature, Pressure, and Joint Position charts.
- `docs/screenshots/02-emergency-stop-banner.png` — Red `STOPPED` banner active after pressing `EMERGENCY STOP`.
- `docs/screenshots/03-sequence-playback.png` — `Sequences` tab running a multi-step pose sequence.

## Packages Used

- `System.IO.Ports` `9.0.10` (serial COM port I/O in `RoboControl.Core`)
- `CommunityToolkit.Mvvm` `8.4.2` (MVVM source generators in `RoboControl.App`)
- `LiveChartsCore.SkiaSharpView.WPF` `2.2.0` (rolling telemetry charts in `RoboControl.App`)
- `xunit` `2.9.2` (unit & ViewModel test suite in `RoboControl.Tests`)
