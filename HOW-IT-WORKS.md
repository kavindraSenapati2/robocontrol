# How RoboControl Works (Plain-Language Guide & Interview Prep)

**Disclaimer:** Learning project, not for safety-critical or clinical use.

---

## 1. Tour of Folders and Files

* **`src/RoboControl.Core/`** — All non-screen logic (protocol, serial port, simulator, sequences, settings, CSV export). Has zero WPF screen code so it can run in fast automated tests.
  * **`Models/`** — Small data containers: `JointConfig` (joint min/max/home limits), `CommandLogEntry`, `TelemetrySample`, `ArmSequence`, `AppSettings`.
  * **`Protocol/ProtocolCodec.cs` & `ProtocolMessages.cs`** — Translates between C# objects and plain text lines (`MOVE,0,90`, `TEL,...`, `ERR,4,...`). `ParseResponse()` returns a typed result (including `InvalidLineResponse`) and never crashes on bad serial data.
  * **`Protocol/LineAssembler.cs`** — Buffers incoming raw bytes until `\n` arrives so half-received lines, multiple lines in one read, `\r\n`, and garbage startup bytes are handled cleanly.
  * **`Transport/ISerialService.cs`, `SerialPortService.cs`, `SimulatedArmDevice.cs`** — `ISerialService` defines a shared plug socket for talking to either a real Arduino over USB (`SerialPortService` via `System.IO.Ports`) or the built-in fake arm (`SimulatedArmDevice` for Demo mode).
  * **`Services/ArmController.cs`** — Coordinates connecting/disconnecting, queuing normal commands one at a time with a `500 ms` timeout check, sending `STOP` immediately ahead of queued commands, counting malformed lines, and notifying the UI on unexpected disconnect.
  * **`Services/MotionLimiter.cs`** — `JogRateLimiter` (caps held jog buttons to <= 20/sec) and `PoseValidator` (clamps out-of-range target angles and generates friendly warnings).
  * **`Services/TelemetryStore.cs`** — Thread-safe bounded ring buffer holding recent telemetry samples and extracting 60-second windows.
  * **`Services/SequencePlayer.cs` & `SequenceStore.cs`** — Plays recorded multi-step sequences (`Play`, `Pause`, `Stop`, `Loop`) using `ITimeProvider` (an abstracted clock so unit tests run instantly), aborts immediately on `STOP` or USB unplug, and saves/loads `.json` files.
  * **`Services/SettingsService.cs` & `ExportService.cs`** — Saves/loads `%AppData%\RoboControl\settings.json` (backing up corrupt files safely) and writes `.txt` logs and invariant-culture `.csv` telemetry files.
* **`src/RoboControl.App/`** — The Windows WPF desktop screens using **MVVM** (Model-View-ViewModel: keeping layout in `.xaml` and screen state/commands in C# ViewModel classes, with zero logic in `.xaml.cs` code-behind).
  * **`ViewModels/MainViewModel.cs`** — Holds port list, connection state, joint controls, command log, sequence steps, settings actions, and export commands.
  * **`ViewModels/TelemetryChartsViewModel.cs`** — Feeds 3 LiveCharts2 (`2.2.0`) charts (Temperature, Pressure, 4-line Joint Positions), batching updates at `<= 10 Hz` and trimming points older than 60 seconds.
  * **`MainWindow.xaml`** — Binds buttons, sliders/boxes, tabs, red `STOPPED` banner, charts, and log list to `MainViewModel`.
* **`firmware/robo_arm/robo_arm.ino`** — C++ sketch for Arduino Uno/Nano implementing the exact same 115200-baud non-blocking line protocol, `millis()` servo stepping (~1°/15ms), limit error codes `1..5`, `STOP`/`CLEAR`, and isolated sensor helpers.
* **`tests/RoboControl.Tests/`** — 49 automated `xUnit` checks covering protocol, framing, simulator, ViewModels, charts, sequences, settings, CSV, firmware conformance, and failure recovery.

---

## 2. Five Key Design Decisions (and Why)

1. **`ISerialService` interface + `SimulatedArmDevice`:**
   * *Why:* Decoupling transport behind `ISerialService` lets the entire dashboard, charts, sequence player, and reliability tests run cleanly without physical hardware (and powers Demo mode).
2. **Non-blocking `LineAssembler` + safe `ParseResponse`:**
   * *Why:* Serial ports frequently deliver half lines, two messages glued together, or garbage bytes at power-up. Framing first and never throwing on parse prevents crashes on noisy USB lines.
3. **Throttling UI chart updates to 10 Hz + trimming a 60-second window:**
   * *Why:* Re-rendering WPF charts on every single incoming serial packet can freeze the UI and grow memory indefinitely. Batching via a `ConcurrentQueue` + `100 ms` timer and pruning old points keeps memory flat and scrolling smooth.
4. **Priority `EmergencyStop` bypassing `_txLock`:**
   * *Why:* Normal commands wait up to `500 ms` for `OK`/`ERR` behind a lock. If a sequence is running or a reply is stuck, `STOP` must still transmit immediately ahead of the queue.
5. **`ITimeProvider` abstraction in `ArmController` and `SequencePlayer`:**
   * *Why:* Real `Task.Delay` waits make unit tests slow and flaky. Injecting `FakeTimeProvider` lets tests verify `500 ms` timeouts, `50 ms` jog throttling, and multi-second sequence loops in milliseconds.

---

## 3. Fifteen Likely Interview Questions (Based on This Code)

1. **How does `LineAssembler` handle partial lines or garbage bytes over serial?**
   * It accumulates incoming bytes into a bounded `StringBuilder`, skips `\r` and non-printable control characters, and emits a trimmed line only when `\n` arrives — handling split chunks and multiple lines in one read seamlessly.
2. **Why does `ProtocolCodec.ParseResponse` return `InvalidLineResponse` instead of throwing?**
   * Because serial connections often drop or emit corrupted bytes when plugging in or changing baud rates. Returning a typed failure object lets `ArmController` log a warning, increment `MalformedLineCount`, and stay running.
3. **What is the difference between `SerialPortService` and `SimulatedArmDevice`?**
   * Both implement `ISerialService`. `SerialPortService` wraps `System.IO.Ports.SerialPort` and reads asynchronously from `BaseStream`; `SimulatedArmDevice` simulates gradual servo motion (~66.7°/s), joint limits, noisy telemetry, `STOP`/`CLEAR`, and simulated unplugs in memory.
4. **How do you prevent `EMERGENCY STOP` from getting stuck behind a queued command?**
   * Normal commands acquire `_txLock` (`SemaphoreSlim`) and wait up to `500 ms` for `OK`/`ERR`. `EmergencyStopAsync()` skips `_txLock`, cancels pending waiters, marks `IsStopped = true`, and writes `STOP` directly to the transport.
5. **What does `TEL` position actually measure on hobby servos?**
   * Standard 3-wire hobby servos have no feedback wire, so telemetry reports the firmware/simulator's last stepped commanded angle rather than an independent encoder measurement (explicitly documented in `docs/PROTOCOL.md`).
6. **How do you keep LiveCharts2 from freezing the UI or leaking memory during long runs?**
   * Incoming samples enter a `ConcurrentQueue` on the background thread. Every `100 ms` (`<= 10 Hz`), `FlushPendingSamples` moves batches to the UI thread, trims points older than `60` seconds (`RemoveAt(0)`), disables animations (`AnimationsSpeed = 0`), and uses `GeometrySize = 0`.
7. **How does holding down a Jog `-`/`+` button avoid flooding the Arduino?**
   * `RepeatButton` uses `Interval="50"` (max 20/sec) in XAML, and `JogRateLimiter` enforces a minimum `50 ms` gap in `MainViewModel` before sending `MOVE`.
8. **How did you test `SequencePlayer` (including Pause, Loop, and `500 ms` timeout) without slow sleeps?**
   * By injecting `ITimeProvider` (`FakeTimeProvider` / `GatedTimeProvider`) into `ArmController` and `SequencePlayer`, letting tests advance simulated time deterministically.
9. **What happens if the USB cable is unplugged mid-sequence?**
   * `SerialPortService`'s background read throws/ends, fires `Disconnected`, `ArmController` sets `IsConnected = false` and logs `"Connection lost"`, `SequencePlayer` aborts immediately (`SequencePlaybackState.Aborted`), and the UI displays a **Reconnect** button.
10. **Why do you use `CultureInfo.InvariantCulture` in `ProtocolCodec` and `ExportService`?**
    * In locales like `de-DE` (verified in `SettingsAndExportTests`), `double.ToString()` outputs commas (`28,45`), which breaks comma-separated `TEL` lines and CSV columns. `InvariantCulture` guarantees decimal dots everywhere.
11. **How does `SettingsService` recover from a corrupted `settings.json`?**
    * On invalid JSON or invalid joint bounds (`Min > Home > Max`), it backs up the broken file to `settings.corrupt.<timestamp>.bak` and returns `AppSettings.CreateDefaults()` without crashing.
12. **How do you handle exporting CSV while the file is open in Excel?**
    * `ExportService` opens the file with `FileShare.None` and catches `IOException`, throwing a clear user-friendly message explaining the file may be open in Excel.
13. **Why does `robo_arm.ino` use `millis()` instead of `delay()`?**
    * Blocking `delay()` would freeze serial command reading (`STOP` would be ignored mid-move!). Non-blocking `millis()` timing polls `Serial.available()` continuously while stepping servos 1° every `15 ms` and emitting telemetry at `STREAM` intervals.
14. **Why must servos NEVER be powered from the Arduino's `5V` pin?**
    * Four servos moving or stalling draw several amps, exceeding the Arduino regulator/USB current limit and causing voltage brown-outs that reset the microcontroller. A separate 5 V (3 A+) supply with a common `GND` and `470–1000 µF` bulk capacitor prevents resets.
15. **Why is `IUiDispatcher` injected into `MainViewModel`?**
    * So ViewModels can marshal background events to WPF `Application.Current.Dispatcher` at runtime while running synchronously via `ImmediateUiDispatcher` inside xUnit tests without spinning up a WPF UI thread.
