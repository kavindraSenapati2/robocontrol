using System.Globalization;

namespace RoboControl.Core.Protocol;

/// <summary>
/// Builds outgoing ASCII protocol lines and safely parses incoming lines without throwing.
/// </summary>
public static class ProtocolCodec
{
    public const int JointCount = 4;

    public static string BuildPing() => "PING";

    public static string BuildHome() => "HOME";

    public static string BuildStop() => "STOP";

    public static string BuildClear() => "CLEAR";

    public static string BuildStream(int intervalMs)
    {
        if (intervalMs < 0)
            throw new ArgumentOutOfRangeException(nameof(intervalMs), "Stream interval cannot be negative.");
        return $"STREAM,{intervalMs.ToString(CultureInfo.InvariantCulture)}";
    }

    public static string BuildMove(int joint, double angle)
    {
        if (joint is < 0 or >= JointCount)
            throw new ArgumentOutOfRangeException(nameof(joint), $"Joint index must be 0..{JointCount - 1}.");
        if (!double.IsFinite(angle))
            throw new ArgumentOutOfRangeException(nameof(angle), "Angle must be finite.");
        return $"MOVE,{joint.ToString(CultureInfo.InvariantCulture)},{FormatAngle(angle)}";
    }

    public static string BuildMoveAll(double a0, double a1, double a2, double a3)
    {
        double[] angles = [a0, a1, a2, a3];
        for (int i = 0; i < angles.Length; i++)
        {
            if (!double.IsFinite(angles[i]))
                throw new ArgumentOutOfRangeException($"a{i}", "Angle must be finite.");
        }
        return $"MOVEALL,{FormatAngle(a0)},{FormatAngle(a1)},{FormatAngle(a2)},{FormatAngle(a3)}";
    }

    public static string BuildOk() => "OK";

    public static string BuildReady() => "READY";

    public static string BuildError(int code, string message)
    {
        string safeMessage = (message ?? "error").Replace('\r', ' ').Replace('\n', ' ').Replace(',', ';');
        return $"ERR,{code.ToString(CultureInfo.InvariantCulture)},{safeMessage}";
    }

    public static string BuildTelemetry(
        long elapsedMs,
        double tempC,
        double pressurePercent,
        double a0,
        double a1,
        double a2,
        double a3)
    {
        return string.Format(
            CultureInfo.InvariantCulture,
            "TEL,{0},{1:0.##},{2:0.##},{3:0.##},{4:0.##},{5:0.##},{6:0.##}",
            elapsedMs,
            tempC,
            pressurePercent,
            a0,
            a1,
            a2,
            a3);
    }

    /// <summary>
    /// Parse one line received from the Arduino/simulator into a typed ArmResponse.
    /// Never throws on malformed input.
    /// </summary>
    public static ArmResponse ParseResponse(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return new InvalidLineResponse(line ?? string.Empty, "Empty line.");

        string trimmed = line.Trim();
        string[] parts = trimmed.Split(',');
        string tag = parts[0].Trim().ToUpperInvariant();

        switch (tag)
        {
            case "READY":
                return parts.Length == 1
                    ? new ReadyResponse()
                    : new InvalidLineResponse(trimmed, "Unexpected arguments on READY.");

            case "OK":
                return parts.Length == 1
                    ? new OkResponse()
                    : new InvalidLineResponse(trimmed, "Unexpected arguments on OK.");

            case "ERR":
                if (parts.Length < 3)
                    return new InvalidLineResponse(trimmed, "ERR requires code and message.");
                if (!int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int code))
                    return new InvalidLineResponse(trimmed, "Invalid ERR numeric code.");
                string msg = string.Join(",", parts.Skip(2)).Trim();
                return new ErrorResponse(code, msg);

            case "TEL":
                if (parts.Length != 8)
                    return new InvalidLineResponse(trimmed, $"TEL requires 8 fields, got {parts.Length}.");
                if (!long.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long ms) || ms < 0)
                    return new InvalidLineResponse(trimmed, "Invalid TEL elapsed_ms field.");
                if (!TryParseFiniteDouble(parts[2], out double temp) ||
                    !TryParseFiniteDouble(parts[3], out double pressure) ||
                    !TryParseFiniteDouble(parts[4], out double a0) ||
                    !TryParseFiniteDouble(parts[5], out double a1) ||
                    !TryParseFiniteDouble(parts[6], out double a2) ||
                    !TryParseFiniteDouble(parts[7], out double a3))
                {
                    return new InvalidLineResponse(trimmed, "Invalid numeric value in TEL fields.");
                }
                return new TelemetryResponse(ms, temp, pressure, a0, a1, a2, a3);

            default:
                return new InvalidLineResponse(trimmed, $"Unknown response tag '{tag}'.");
        }
    }

    /// <summary>
    /// Parse a PC-to-Arduino command line into an ArmCommand or InvalidCommand with protocol error code.
    /// </summary>
    public static ArmCommand ParseCommand(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return new InvalidCommand(ProtocolErrorCodes.UnknownCommand, "Empty command");

        string trimmed = line.Trim();
        string[] parts = trimmed.Split(',');
        string cmd = parts[0].Trim().ToUpperInvariant();

        switch (cmd)
        {
            case "PING":
                return parts.Length == 1
                    ? new PingCommand()
                    : new InvalidCommand(ProtocolErrorCodes.BadArguments, "PING takes no arguments");

            case "HOME":
                return parts.Length == 1
                    ? new HomeCommand()
                    : new InvalidCommand(ProtocolErrorCodes.BadArguments, "HOME takes no arguments");

            case "STOP":
                return parts.Length == 1
                    ? new StopCommand()
                    : new InvalidCommand(ProtocolErrorCodes.BadArguments, "STOP takes no arguments");

            case "CLEAR":
                return parts.Length == 1
                    ? new ClearCommand()
                    : new InvalidCommand(ProtocolErrorCodes.BadArguments, "CLEAR takes no arguments");

            case "STREAM":
                if (parts.Length != 2 ||
                    !int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int interval) ||
                    interval < 0)
                {
                    return new InvalidCommand(ProtocolErrorCodes.BadArguments, "STREAM requires non-negative ms");
                }
                return new StreamCommand(interval);

            case "MOVE":
                if (parts.Length != 3 ||
                    !int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int joint) ||
                    !TryParseFiniteDouble(parts[2], out double angle))
                {
                    return new InvalidCommand(ProtocolErrorCodes.BadArguments, "MOVE requires joint and angle");
                }
                if (joint is < 0 or >= JointCount)
                    return new InvalidCommand(ProtocolErrorCodes.JointOutOfRange, "Joint out of range");
                return new MoveCommand(joint, angle);

            case "MOVEALL":
                if (parts.Length != 5 ||
                    !TryParseFiniteDouble(parts[1], out double a0) ||
                    !TryParseFiniteDouble(parts[2], out double a1) ||
                    !TryParseFiniteDouble(parts[3], out double a2) ||
                    !TryParseFiniteDouble(parts[4], out double a3))
                {
                    return new InvalidCommand(ProtocolErrorCodes.BadArguments, "MOVEALL requires 4 angles");
                }
                return new MoveAllCommand(a0, a1, a2, a3);

            default:
                return new InvalidCommand(ProtocolErrorCodes.UnknownCommand, "Unknown command");
        }
    }

    private static string FormatAngle(double angle) =>
        Math.Round(angle, 2).ToString("0.##", CultureInfo.InvariantCulture);

    private static bool TryParseFiniteDouble(string raw, out double value)
    {
        bool parsed = double.TryParse(
            raw.Trim(),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out value);
        return parsed && double.IsFinite(value);
    }
}
