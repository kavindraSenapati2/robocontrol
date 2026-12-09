# Hardware Wiring Guide (Arduino + 4-DOF Arm)

> **CRITICAL SAFETY & POWER WARNINGS (READ FIRST):**
> 1. **ALWAYS power all servos from a SEPARATE 5 V (3 A+) external power supply** — **NEVER** power servos from the Arduino's `5V` USB regulator pin. Servo stall current will brown out and reset the Arduino or damage your USB port.
> 2. **Connect the external 5 V supply ground (`GND`) directly to an Arduino `GND` pin** (common ground reference; without common ground, servo control pulses will jitter erratically).
> 3. **Place a 470 µF to 1000 µF electrolytic capacitor** across the servo power supply `+5V` and `GND` rails (observing polarity!) to absorb motor current spikes.
> 4. **Keep hands clear** of arm joints before powering on or sending `HOME` / `CLEAR`.

## Pin Mapping (Arduino Uno / Nano)

| Component | Arduino Pin | Notes |
|---|---|---|
| Base Servo (Joint 0) | `D3` (PWM) | Signal wire to D3; power from external 5V rail |
| Shoulder Servo (Joint 1) | `D5` (PWM) | Signal wire to D5; power from external 5V rail |
| Elbow Servo (Joint 2) | `D6` (PWM) | Signal wire to D6; power from external 5V rail |
| Gripper Servo (Joint 3) | `D9` (PWM) | Signal wire to D9; power from external 5V rail |
| Temperature Sensor (LM35) | `A0` | `Vcc -> Arduino 5V`, `GND -> GND`, `Vout -> A0` |
| Force / Pressure Sensor (FSR) | `A1` | Voltage divider with `10 kΩ` pull-down resistor to `GND` |

## Wiring Diagram (Text)

```text
External 5V (3A+) Supply
  ├── (+5V) ──[470-1000 uF +]──► Servo +5V Rail (Servos 0..3 V+)
  └── (GND) ──[470-1000 uF -]──► Servo GND Rail ───► Arduino GND (COMMON GROUND)

Arduino Uno / Nano
  ├── D3  ──► Base Servo Signal
  ├── D5  ──► Shoulder Servo Signal
  ├── D6  ──► Elbow Servo Signal
  ├── D9  ──► Gripper Servo Signal
  ├── A0  ◄── LM35 Output (5V & GND from Arduino)
  └── A1  ◄── FSR + 10 kΩ divider midpoint
```

## Flashing Firmware

`arduino-cli` was not installed on the build PC, so compile and upload [robo_arm.ino](../firmware/robo_arm/robo_arm.ino) using the **Arduino IDE**:
1. Close RoboControl (only one program can hold the COM port at a time).
2. Open `firmware/robo_arm/robo_arm.ino` in Arduino IDE (`Servo` library is built-in).
3. Select **Board -> Arduino Uno** (or Nano) and your **Port (COMx)**, click **Verify**, then **Upload**.
4. Open Serial Monitor at **115200 baud** (`Newline`) and confirm `READY` prints once, then close Serial Monitor before connecting RoboControl.
