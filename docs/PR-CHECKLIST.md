# Pull Request & Code Review Checklist

- [ ] **Layer Separation:** Core logic lives in `RoboControl.Core` with zero WPF dependencies; code-behind (`MainWindow.xaml.cs`) contains no business logic.
- [ ] **Protocol Safety:** Parser never throws on malformed or partial serial input; `EmergencyStop` bypasses normal command queue locks.
- [ ] **Threading & UI Responsiveness:** Background serial/simulator events marshal safely via `IUiDispatcher` and chart updates stay throttled (`<= 10 Hz`) with bounded 60 s collections.
- [ ] **Localization & File I/O:** CSV and protocol numbers format with `CultureInfo.InvariantCulture`; locked/corrupt files produce friendly recovery messages.
- [ ] **Honesty:** Telemetry position feedback is documented as last commanded angle; simulator-based tests are never presented as physical hardware tests.
- [ ] **Verification:** `dotnet test RoboControl.sln` passes completely with no skipped tests.
