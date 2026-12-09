# Hardware Integration Test Checklist

Fill in **only** after running each test on real physical hardware (do not fabricate results).
Until real hardware is tested, describe testing accurately as *simulator-based testing*.

**Tester:** ________________________  
**Date:** __________________________  
**Board / Servos:** ________________________________  

| # | Test Case | Expected Result | Observed Result (Pass / Fail + Notes) |
|---|---|---|---|
| 1 | Power up & open COM port (`115200` baud, Demo mode OFF) | `READY` logged, `PING` -> `OK`, green status indicator | |
| 2 | Wrong baud rate connect test | Clear warning/timeout message, no app crash | |
| 3 | Jog each joint (`Base`, `Shoulder`, `Elbow`, `Gripper`) `-` and `+` | Smooth motion (~1°/15ms), log shows `MOVE` / `OK` | |
| 4 | Send out-of-range pose (e.g. Shoulder `5°`) | UI clamps and warns; sending raw invalid angle returns `ERR,4` | |
| 5 | `Home` command | All 4 joints move smoothly to `[90, 90, 90, 30]` | |
| 6 | **Emergency Stop** during motion/sequence + **Clear Stop** | Servos freeze immediately, red `STOPPED` banner appears, moves return `ERR,5` until `Clear Stop` | |
| 7 | Sequence playback & loop | Recorded steps execute smoothly in order; Stop halts loop | |
| 8 | Unplug USB cable mid-move | UI transitions to `Disconnected` within seconds, stops playback, no unhandled crash | |
| 9 | Send garbage bytes over serial | Malformed line logged as `WARN` and ignored without crashing | |
| 10 | 10-minute continuous telemetry soak (`STREAM,100`) | 3 LiveCharts2 charts scroll smoothly, memory stays stable, CSV exports cleanly | |
