namespace RoboControl.Core.Protocol;

public static class ProtocolErrorCodes
{
    public const int UnknownCommand = 1;
    public const int BadArguments = 2;
    public const int JointOutOfRange = 3;
    public const int AngleOutsideLimits = 4;
    public const int Stopped = 5;
}

public abstract record ArmResponse;

public sealed record ReadyResponse : ArmResponse;

public sealed record OkResponse : ArmResponse;

public sealed record ErrorResponse(int Code, string Message) : ArmResponse;

public sealed record TelemetryResponse(
    long ElapsedMs,
    double TemperatureC,
    double PressurePercent,
    double Joint0Deg,
    double Joint1Deg,
    double Joint2Deg,
    double Joint3Deg) : ArmResponse
{
    public double[] Angles => [Joint0Deg, Joint1Deg, Joint2Deg, Joint3Deg];
}

public sealed record InvalidLineResponse(string RawLine, string Reason) : ArmResponse;

public abstract record ArmCommand;

public sealed record PingCommand : ArmCommand;

public sealed record HomeCommand : ArmCommand;

public sealed record MoveCommand(int Joint, double Angle) : ArmCommand;

public sealed record MoveAllCommand(double A0, double A1, double A2, double A3) : ArmCommand;

public sealed record StreamCommand(int IntervalMs) : ArmCommand;

public sealed record StopCommand : ArmCommand;

public sealed record ClearCommand : ArmCommand;

public sealed record InvalidCommand(int ErrorCode, string Reason) : ArmCommand;
