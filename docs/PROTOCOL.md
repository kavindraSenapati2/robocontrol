# RoboControl Serial Protocol Specification

**Transport:** Serial COM port (USB-UART), **115200 baud**, 8N1, plain ASCII lines ending in `\n` (newline). Incoming `\r\n` is tolerated.

## Default Joint Limits (Editable in Settings)

| Joint ID | Name | Min (deg) | Max (deg) | Home (deg) | Arduino Pin |
|---|---|---|---|---|---|
| 0 | Base | 0 | 180 | 90 | 3 |
| 1 | Shoulder | 15 | 165 | 90 | 5 |
| 2 | Elbow | 0 | 180 | 90 | 6 |
| 3 | Gripper | 10 | 90 | 30 | 9 |

## PC to Arduino Commands

| Command | Meaning |
|---|---|
| `PING` | Connectivity check; firmware replies `OK` |
| `HOME` | Move all 4 joints to their configured home angles |
| `MOVE,<joint>,<angle>` | Move one joint (`0..3`) to `<angle>` |
| `MOVEALL,<a0>,<a1>,<a2>,<a3>` | Move all four joints simultaneously |
| `STREAM,<ms>` | Send `TEL` telemetry every `<ms>` milliseconds (`0` disables streaming) |
| `STOP` | Emergency stop: freeze motion immediately and reject moves until `CLEAR` |
| `CLEAR` | Exit the emergency-stopped state |

## Arduino to PC Responses

| Response | Meaning |
|---|---|
| `READY` | Sent once on boot/reset |
| `OK` | Command accepted |
| `ERR,<code>,<text>` | Command rejected (`1` unknown command, `2` bad arguments, `3` joint out of range, `4` angle outside limits, `5` stopped) |
| `TEL,<ms>,<tempC>,<pressure>,<a0>,<a1>,<a2>,<a3>` | Periodic telemetry: controller uptime in ms, temperature in °C, gripper pressure `0..100`%, and the 4 joint positions |

> **Honesty Note on Position Feedback:** Hobby servos do not have internal angle encoders, so `<a0>..<a3>` in `TEL` report the **last commanded/stepped servo angles**, not independently measured physical shaft positions.
