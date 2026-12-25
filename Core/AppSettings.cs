using System.Text.Json;

namespace C2ZipZip.Core;

public sealed class AppSettings
{
    public const string Dark = "dark";
    public const string Light = "light";
    public string Language { get; set; } = L.Automatic;
    public string Design { get; set; } = Dark;
}

// ANCHOR SETTINGS_STORE: portable settings next to the application; writes are atomic.
public sealed class SettingsStore(string? root = null)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public string File { get; } = Path.Combine(root ?? AppContext.BaseDirectory, "Settings", "settings.json");

    /// <summary>Returns defaults if there is no file. A damaged file is kept aside, never overwritten.</summary>
    public AppSettings Load(out string? damagedCopy)
    {
        damagedCopy = null;
        if (!System.IO.File.Exists(File)) return new AppSettings();
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(System.IO.File.ReadAllBytes(File), Options) ?? new AppSettings();
        }
        catch (JsonException)
        {
            damagedCopy = $"{File}.damaged-{DateTime.Now:yyyyMMdd-HHmmss}";
            System.IO.File.Copy(File, damagedCopy, overwrite: true);
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        string temporary = File + ".tmp";
        System.IO.File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(settings, Options));
        System.IO.File.Move(temporary, File, overwrite: true);
    }
}
