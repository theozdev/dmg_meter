using System.IO;
using System.Text.Json;

namespace DamageMeter.App;

internal sealed record MeterPreferences
{
    public double? Left { get; init; }
    public double? Top { get; init; }
    public bool IsLocked { get; init; } = true;
}

internal sealed class MeterPreferencesStore(string path)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public MeterPreferences Load()
    {
        if (!File.Exists(path)) return new MeterPreferences();
        return JsonSerializer.Deserialize<MeterPreferences>(File.ReadAllText(path), JsonOptions)
               ?? throw new JsonException("Settings must contain an object.");
    }

    public void Save(MeterPreferences preferences)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(preferences, JsonOptions));
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }
}
