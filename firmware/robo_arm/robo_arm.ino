/*
 * RoboControl Arduino Firmware (4-DOF Robotic Arm Controller)
 * Learning project — not for safety-critical or clinical use.
 *
 * Protocol: 115200 baud, newline-terminated ASCII lines ('\n').
 * Commands: PING | HOME | MOVE,j,a | MOVEALL,a0,a1,a2,a3 | STREAM,ms | STOP | CLEAR
 * Responses: READY | OK | ERR,code,text | TEL,ms,tempC,pressure,a0,a1,a2,a3
 *
 * Note: Hobby servos lack internal position encoders, so TEL reports the
 * last commanded servo angles rather than measured physical shaft angles.
 */

#include <Servo.h>
#include <stdlib.h>
#include <string.h>

const int JOINT_COUNT = 4;
const int SERVO_PINS[JOINT_COUNT] = {3, 5, 6, 9};
const int PIN_TEMP_SENSOR = A0;
const int PIN_FORCE_SENSOR = A1;

const int MIN_ANGLES[JOINT_COUNT]  = {0, 15, 0, 10};
const int MAX_ANGLES[JOINT_COUNT]  = {180, 165, 180, 90};
const int HOME_ANGLES[JOINT_COUNT] = {90, 90, 90, 30};

const unsigned long SERVO_STEP_INTERVAL_MS = 15; // ~1 degree per 15 ms smooth motion
const int MAX_LINE_LEN = 96;

Servo servos[JOINT_COUNT];
int currentAngles[JOINT_COUNT] = {90, 90, 90, 30};
int targetAngles[JOINT_COUNT]  = {90, 90, 90, 30};

bool emergencyStopped = false;
unsigned long streamIntervalMs = 0;
unsigned long lastStepMs = 0;
unsigned long lastTelemetryMs = 0;

char rxBuffer[MAX_LINE_LEN + 1];
int rxLen = 0;

// --- Sensor helpers (isolated for easy sensor swaps) ---

float readTemperatureC() {
  // LM35 outputs 10 mV per degree C on a 5.0 V ADC reference.
  int raw = analogRead(PIN_TEMP_SENSOR);
  float millivolts = (raw / 1023.0f) * 5000.0f;
  return millivolts / 10.0f;
}

float readPressurePercent() {
  // Force-sensitive resistor voltage divider scaled 0..100%.
  int raw = analogRead(PIN_FORCE_SENSOR);
  float pct = (raw / 1023.0f) * 100.0f;
  if (pct < 0.0f) pct = 0.0f;
  if (pct > 100.0f) pct = 100.0f;
  return pct;
}

// --- Protocol helpers ---

void sendOk() {
  Serial.println("OK");
}

void sendError(int code, const char* text) {
  Serial.print("ERR,");
  Serial.print(code);
  Serial.print(",");
  Serial.println(text);
}

void sendTelemetry(unsigned long nowMs) {
  float tempC = readTemperatureC();
  float pressure = readPressurePercent();
  Serial.print("TEL,");
  Serial.print(nowMs);
  Serial.print(",");
  Serial.print(tempC, 2);
  Serial.print(",");
  Serial.print(pressure, 2);
  for (int i = 0; i < JOINT_COUNT; i++) {
    Serial.print(",");
    Serial.print(currentAngles[i]);
  }
  Serial.println();
}

bool parseStrictInt(const char* token, int* outVal) {
  if (token == NULL || *token == '\0') return false;
  char* endPtr = NULL;
  long parsed = strtol(token, &endPtr, 10);
  if (endPtr == token || *endPtr != '\0') return false;
  *outVal = (int)parsed;
  return true;
}

void handleCommand(char* line) {
  // Trim trailing whitespace
  int len = strlen(line);
  while (len > 0 && (line[len - 1] == ' ' || line[len - 1] == '\t')) {
    line[--len] = '\0';
  }
  if (len == 0) return;

  char* cmd = strtok(line, ",");
  if (cmd == NULL) {
    sendError(1, "unknown command");
    return;
  }

  if (strcmp(cmd, "PING") == 0) {
    if (strtok(NULL, ",") != NULL) { sendError(2, "bad arguments"); return; }
    sendOk();
    return;
  }

  if (strcmp(cmd, "STOP") == 0) {
    if (strtok(NULL, ",") != NULL) { sendError(2, "bad arguments"); return; }
    emergencyStopped = true;
    for (int i = 0; i < JOINT_COUNT; i++) {
      targetAngles[i] = currentAngles[i];
    }
    sendOk();
    return;
  }

  if (strcmp(cmd, "CLEAR") == 0) {
    if (strtok(NULL, ",") != NULL) { sendError(2, "bad arguments"); return; }
    emergencyStopped = false;
    sendOk();
    return;
  }

  if (strcmp(cmd, "STREAM") == 0) {
    char* arg = strtok(NULL, ",");
    int ms = 0;
    if (arg == NULL || strtok(NULL, ",") != NULL || !parseStrictInt(arg, &ms) || ms < 0) {
      sendError(2, "bad arguments");
      return;
    }
    streamIntervalMs = (unsigned long)ms;
    lastTelemetryMs = millis();
    sendOk();
    return;
  }

  if (strcmp(cmd, "HOME") == 0) {
    if (strtok(NULL, ",") != NULL) { sendError(2, "bad arguments"); return; }
    if (emergencyStopped) { sendError(5, "stopped"); return; }
    for (int i = 0; i < JOINT_COUNT; i++) {
      targetAngles[i] = HOME_ANGLES[i];
    }
    sendOk();
    return;
  }

  if (strcmp(cmd, "MOVE") == 0) {
    char* jointTok = strtok(NULL, ",");
    char* angleTok = strtok(NULL, ",");
    int joint = -1;
    int angle = 0;
    if (jointTok == NULL || angleTok == NULL || strtok(NULL, ",") != NULL ||
        !parseStrictInt(jointTok, &joint) || !parseStrictInt(angleTok, &angle)) {
      sendError(2, "bad arguments");
      return;
    }
    if (joint < 0 || joint >= JOINT_COUNT) {
      sendError(3, "joint out of range");
      return;
    }
    if (emergencyStopped) {
      sendError(5, "stopped");
      return;
    }
    if (angle < MIN_ANGLES[joint] || angle > MAX_ANGLES[joint]) {
      sendError(4, "angle outside limits");
      return;
    }
    targetAngles[joint] = angle;
    sendOk();
    return;
  }

  if (strcmp(cmd, "MOVEALL") == 0) {
    int parsed[JOINT_COUNT];
    for (int i = 0; i < JOINT_COUNT; i++) {
      char* tok = strtok(NULL, ",");
      if (tok == NULL || !parseStrictInt(tok, &parsed[i])) {
        sendError(2, "bad arguments");
        return;
      }
    }
    if (strtok(NULL, ",") != NULL) {
      sendError(2, "bad arguments");
      return;
    }
    if (emergencyStopped) {
      sendError(5, "stopped");
      return;
    }
    for (int i = 0; i < JOINT_COUNT; i++) {
      if (parsed[i] < MIN_ANGLES[i] || parsed[i] > MAX_ANGLES[i]) {
        sendError(4, "angle outside limits");
        return;
      }
    }
    for (int i = 0; i < JOINT_COUNT; i++) {
      targetAngles[i] = parsed[i];
    }
    sendOk();
    return;
  }

  sendError(1, "unknown command");
}

void pollSerialNonBlocking() {
  while (Serial.available() > 0) {
    char ch = (char)Serial.read();
    if (ch == '\r') continue;
    if (ch == '\n') {
      rxBuffer[rxLen] = '\0';
      handleCommand(rxBuffer);
      rxLen = 0;
      continue;
    }
    if (ch >= 32 && ch <= 126 && rxLen < MAX_LINE_LEN) {
      rxBuffer[rxLen++] = ch;
    }
  }
}

void stepServosSmoothly(unsigned long nowMs) {
  if (emergencyStopped) return;
  if (nowMs - lastStepMs < SERVO_STEP_INTERVAL_MS) return;
  lastStepMs = nowMs;

  for (int i = 0; i < JOINT_COUNT; i++) {
    if (currentAngles[i] < targetAngles[i]) {
      currentAngles[i]++;
      servos[i].write(currentAngles[i]);
    } else if (currentAngles[i] > targetAngles[i]) {
      currentAngles[i]--;
      servos[i].write(currentAngles[i]);
    }
  }
}

void setup() {
  Serial.begin(115200);
  for (int i = 0; i < JOINT_COUNT; i++) {
    currentAngles[i] = HOME_ANGLES[i];
    targetAngles[i] = HOME_ANGLES[i];
    servos[i].attach(SERVO_PINS[i]);
    servos[i].write(currentAngles[i]);
  }
  Serial.println("READY");
}

void loop() {
  unsigned long nowMs = millis();
  pollSerialNonBlocking();
  stepServosSmoothly(nowMs);

  if (streamIntervalMs > 0 && (nowMs - lastTelemetryMs >= streamIntervalMs)) {
    lastTelemetryMs = nowMs;
    sendTelemetry(nowMs);
  }
}
