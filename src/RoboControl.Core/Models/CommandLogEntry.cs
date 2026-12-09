namespace RoboControl.Core.Models;

/// <summary>
/// Single timestamped entry in the serial command and diagnostic log.
/// </summary>
public sealed record CommandLogEntry(
    DateTimeOffset TimestampUtc,
    string Direction,
    string Text)
{
    public string FormattedLine =>
        $"[{TimestampUtc.ToLocalTime():HH:mm:ss.fff}] {Direction,-4} {Text}";
}
