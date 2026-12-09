using System.Globalization;
using System.Text;
using RoboControl.Core.Models;

namespace RoboControl.Core.Services;

public static class ExportService
{
    public const string TelemetryCsvHeader =
        "timestamp_utc,elapsed_ms,temperature_c,pressure,joint0_deg,joint1_deg,joint2_deg,joint3_deg";

    public static async Task ExportTelemetryCsvAsync(
        string filePath,
        IReadOnlyList<TelemetrySample> samples,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("File path is required.", nameof(filePath));

        var sb = new StringBuilder();
        sb.AppendLine(TelemetryCsvHeader);
        foreach (var s in samples)
        {
            sb.AppendLine(string.Format(
                CultureInfo.InvariantCulture,
                "{0},{1},{2:0.##},{3:0.##},{4:0.##},{5:0.##},{6:0.##},{7:0.##}",
                s.TimestampUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                s.ElapsedMs,
                s.TemperatureC,
                s.PressurePercent,
                s.Joint0Deg,
                s.Joint1Deg,
                s.Joint2Deg,
                s.Joint3Deg));
        }

        await WriteTextSafelyAsync(filePath, sb.ToString(), ct).ConfigureAwait(false);
    }

    public static async Task ExportCommandLogAsync(
        string filePath,
        IReadOnlyList<CommandLogEntry> entries,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("File path is required.", nameof(filePath));

        var sb = new StringBuilder();
        foreach (var entry in entries)
            sb.AppendLine(entry.FormattedLine);

        await WriteTextSafelyAsync(filePath, sb.ToString(), ct).ConfigureAwait(false);
    }

    private static async Task WriteTextSafelyAsync(string filePath, string content, CancellationToken ct)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        try
        {
            await using var stream = new FileStream(
                filePath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None);
            await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            await writer.WriteAsync(content.AsMemory(), ct).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            throw new IOException(
                $"Could not save '{Path.GetFileName(filePath)}' because it may be open in Excel or another program. Close the file and try again.",
                ex);
        }
    }
}
