using System.Text.Json;
using RoboControl.Core.Models;

namespace RoboControl.Core.Services;

/// <summary>
/// Persists RoboControl settings under %AppData%\RoboControl\settings.json.
/// Missing or corrupt files safely fall back to defaults (backing up any corrupt file).
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public string SettingsFilePath { get; }

    public string? LastCorruptBackupPath { get; private set; }

    public SettingsService(string? settingsFilePath = null)
    {
        if (!string.IsNullOrWhiteSpace(settingsFilePath))
        {
            SettingsFilePath = settingsFilePath;
        }
        else
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            SettingsFilePath = Path.Combine(appData, "RoboControl", "settings.json");
        }
    }

    public AppSettings Load()
    {
        LastCorruptBackupPath = null;
        if (!File.Exists(SettingsFilePath))
            return AppSettings.CreateDefaults();

        try
        {
            string json = File.ReadAllText(SettingsFilePath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded is null || !IsValid(loaded))
                return BackupCorruptAndReturnDefaults();
            return loaded;
        }
        catch (Exception)
        {
            return BackupCorruptAndReturnDefaults();
        }
    }

    public void Save(AppSettings settings)
    {
        string? dir = Path.GetDirectoryName(SettingsFilePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(SettingsFilePath, json);
    }

    private AppSettings BackupCorruptAndReturnDefaults()
    {
        try
        {
            string dir = Path.GetDirectoryName(SettingsFilePath) ?? ".";
            string stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
            string backupPath = Path.Combine(dir, $"settings.corrupt.{stamp}.bak");
            File.Copy(SettingsFilePath, backupPath, overwrite: true);
            LastCorruptBackupPath = backupPath;
        }
        catch
        {
            // Never crash while backing up a corrupt settings file.
        }
        return AppSettings.CreateDefaults();
    }

    private static bool IsValid(AppSettings settings)
    {
        if (settings.BaudRate <= 0 || settings.StepSize <= 0)
            return false;
        if (settings.JointLimits is null || settings.JointLimits.Count != 4)
            return false;
        foreach (var joint in settings.JointLimits)
        {
            if (joint.MinAngle > joint.MaxAngle ||
                joint.HomeAngle < joint.MinAngle ||
                joint.HomeAngle > joint.MaxAngle)
            {
                return false;
            }
        }
        return true;
    }
}
