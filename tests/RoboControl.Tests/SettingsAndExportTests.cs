using System.Globalization;
using RoboControl.Core.Models;
using RoboControl.Core.Services;

namespace RoboControl.Tests;

public class SettingsAndExportTests
{
    [Fact]
    public void SettingsService_SaveAndLoadRoundTrip_AndHandlesMissingOrCorruptFile()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"rc_settings_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string settingsPath = Path.Combine(dir, "settings.json");

        try
        {
            var svc = new SettingsService(settingsPath);

            // Missing file returns clean defaults
            AppSettings missing = svc.Load();
            Assert.Equal(115200, missing.BaudRate);
            Assert.Equal(4, missing.JointLimits.Count);

            // Round-trip custom settings
            var custom = AppSettings.CreateDefaults();
            custom.LastPort = "COM5";
            custom.BaudRate = 57600;
            custom.DemoMode = false;
            custom.StepSize = 10.0;
            custom.WindowWidth = 1440;
            custom.WindowHeight = 900;
            svc.Save(custom);

            AppSettings reloaded = svc.Load();
            Assert.Equal("COM5", reloaded.LastPort);
            Assert.Equal(57600, reloaded.BaudRate);
            Assert.False(reloaded.DemoMode);
            Assert.Equal(10.0, reloaded.StepSize);
            Assert.Equal(1440, reloaded.WindowWidth);

            // Corrupt JSON triggers backup and falls back to defaults without crashing
            File.WriteAllText(settingsPath, "{ this is corrupt json !!!");
            AppSettings recovered = svc.Load();
            Assert.Equal(115200, recovered.BaudRate);
            Assert.NotNull(svc.LastCorruptBackupPath);
            Assert.True(File.Exists(svc.LastCorruptBackupPath));
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task ExportTelemetryCsv_UsesIso8601AndInvariantCultureDots_AndFriendlyLockError()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"rc_export_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string csvPath = Path.Combine(dir, "telemetry.csv");

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            // Force comma-decimal culture (de-DE) to prove CSV always uses decimal dots
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            var ts = new DateTimeOffset(2026, 12, 9, 10, 15, 30, TimeSpan.Zero);
            var samples = new[]
            {
                new TelemetrySample(ts, 250, 28.45, 42.5, 90.25, 45.5, 120.75, 30.1),
            };

            await ExportService.ExportTelemetryCsvAsync(csvPath, samples);
            string[] lines = await File.ReadAllLinesAsync(csvPath);
            Assert.Equal(2, lines.Length);
            Assert.Equal(ExportService.TelemetryCsvHeader, lines[0]);
            Assert.Contains("2026-12-09T10:15:30.0000000Z,250,28.45,42.5,90.25,45.5,120.75,30.1", lines[1]);

            // Simulate Excel holding an exclusive lock on the CSV file
            await using var locker = new FileStream(csvPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var ioEx = await Assert.ThrowsAsync<IOException>(
                () => ExportService.ExportTelemetryCsvAsync(csvPath, samples));
            Assert.Contains("Excel", ioEx.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task ExportCommandLog_WritesFormattedEntries()
    {
        string logPath = Path.Combine(Path.GetTempPath(), $"rc_log_{Guid.NewGuid():N}.txt");
        try
        {
            var entries = new[]
            {
                new CommandLogEntry(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero), "TX", "PING"),
                new CommandLogEntry(new DateTimeOffset(2026, 12, 9, 12, 0, 1, TimeSpan.Zero), "RX", "OK"),
            };

            await ExportService.ExportCommandLogAsync(logPath, entries);
            string text = await File.ReadAllTextAsync(logPath);
            Assert.Contains("TX   PING", text);
            Assert.Contains("RX   OK", text);
        }
        finally
        {
            if (File.Exists(logPath))
                File.Delete(logPath);
        }
    }
}
