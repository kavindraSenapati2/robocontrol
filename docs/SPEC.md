# RoboControl Technical Specification

**Disclaimer:** Learning project, not for safety-critical or clinical use.

## 1. Architecture & Layering

RoboControl follows strict MVVM separation across three projects:

- **`RoboControl.Core` (`net9.0`, zero WPF dependencies):**
  - `Models/`: `JointConfig`, `CommandLogEntry`, `TelemetrySample`, `ArmSequence` (`SequenceStep`), `AppSettings`.
  - `Protocol/`: `ProtocolCodec` (builds commands, parses responses without throwing), `LineAssembler` (byte-stream line framing).
  - `Transport/`: `ISerialService`, `SerialPortService` (`System.IO.Ports`), `SimulatedArmDevice` (`DEMO-ARM`).
  - `Services/`: `ArmController`, `JogRateLimiter`, `PoseValidator`, `TelemetryStore`, `SequencePlayer`, `SequenceStore`, `SettingsService`, `ExportService`, `ITimeProvider`.
- **`RoboControl.App` (`net9.0-windows`, WPF + CommunityToolkit.Mvvm + LiveCharts2):**
  - `ViewModels/`: `MainViewModel`, `JointControlViewModel`, `TelemetryChartsViewModel`.
  - `Services/`: `IUiDispatcher` (`WpfUiDispatcher`, `ImmediateUiDispatcher`), `IFileDialogService`.
  - `Behaviors/` & `Converters/`: `AutoScrollBehavior`, `InverseBooleanConverter`.
  - `MainWindow.xaml` & minimal `MainWindow.xaml.cs` (sets `DataContext`, calls `Dispose()` on close).
- **`RoboControl.Tests` (`net9.0-windows`, xUnit):** Tests all Core services and ViewModels without opening a window.

## 2. Threading & Concurrency Model

1. **Serial Read Loop (`SerialPortService`):** Dedicated background `Task` reads raw chunks from `SerialPort.BaseStream.ReadAsync`, feeds `LineAssembler`, and raises `LineReceived` on complete `\n` lines. Unexpected stream errors trigger `Disconnected`.
2. **Command Serialization (`ArmController`):** Normal commands acquire `_txLock` (`SemaphoreSlim(1,1)`) and await a `TaskCompletionSource` resolved on `OK`/`ERR` or canceled after `CommandAckTimeoutMs` (`500 ms`, logged as `WARN timeout`).
3. **Emergency Stop Priority:** `EmergencyStopAsync()` sets `IsStopped`, clears pending ACK waiters, and writes `STOP\n` directly without waiting behind `_txLock`.
4. **UI Thread Marshaling & Chart Throttling:** Incoming `TelemetryResponse` frames enter thread-safe `TelemetryStore` and a `ConcurrentQueue<TelemetrySample>` inside `TelemetryChartsViewModel`. A `100 ms` (`10 Hz`) timer flushes batches onto the WPF `Dispatcher`, trims points older than `60` seconds, and updates rolling axes so memory remains flat during extended sessions.

## 3. Protocol & Joint Limits

Full command/response table and error codes (`1`..`5`) are specified in [PROTOCOL.md](PROTOCOL.md).

- **Default joint limits (`JointConfig`):**
  - `0` Base: `0..180°`, home `90°`
  - `1` Shoulder: `15..165°`, home `90°`
  - `2` Elbow: `0..180°`, home `90°`
  - `3` Gripper: `10..90°`, home `30°`
- **Feedback honesty:** Hobby servos provide no encoder readout; telemetry joint angles reflect commanded/stepped positions.

## 4. Persistence & Export Formats

- **Settings (`%AppData%\RoboControl\settings.json`):** JSON (`camelCase`) containing `schemaVersion`, `lastPort`, `baudRate`, `demoMode`, `stepSize`, `windowWidth`, `windowHeight`, and `jointLimits`. Missing files yield defaults; corrupt files are copied to `settings.corrupt.<timestamp>.bak` before loading defaults.
- **Sequences (`.json`):** `schemaVersion`, `name`, ordered `steps` (`joint0Deg..joint3Deg`, `delayMs`).
- **Telemetry CSV (`.csv`):** Header `timestamp_utc,elapsed_ms,temperature_c,pressure,joint0_deg,joint1_deg,joint2_deg,joint3_deg`, ISO 8601 UTC (`"O"`), `CultureInfo.InvariantCulture` decimals, exclusive file handle (`FileShare.None`) with friendly Excel-lock error message.
