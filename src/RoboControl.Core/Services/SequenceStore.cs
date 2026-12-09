using System.Text.Json;
using RoboControl.Core.Models;

namespace RoboControl.Core.Services;

public static class SequenceStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task SaveAsync(string filePath, ArmSequence sequence, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("File path is required.", nameof(filePath));

        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string json = JsonSerializer.Serialize(sequence, JsonOptions);
        await File.WriteAllTextAsync(filePath, json, ct).ConfigureAwait(false);
    }

    public static async Task<ArmSequence> LoadAsync(string filePath, CancellationToken ct = default)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Sequence file '{Path.GetFileName(filePath)}' was not found.", filePath);

        string json = await File.ReadAllTextAsync(filePath, ct).ConfigureAwait(false);
        var loaded = JsonSerializer.Deserialize<ArmSequence>(json, JsonOptions);
        if (loaded is null)
            throw new InvalidDataException("Sequence file was empty or invalid.");

        foreach (var step in loaded.Steps)
        {
            if (step.DelayMs < 0)
                throw new InvalidDataException($"Step delay cannot be negative (found {step.DelayMs} ms).");
        }

        return loaded;
    }
}
