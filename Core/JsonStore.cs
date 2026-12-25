using System.Text.Json;
using System.Text.Json.Serialization;

namespace C2ZipZip.Core;

// ANCHOR JSON_STORE: portable files next to the application; writes are atomic.
public class JsonStore<T>(string name, string? folder = null) where T : class, new()
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    public string File { get; } = Path.Combine(folder ?? AppFolders.Resolve("Settings"), name);

    /// <summary>Returns defaults if there is no file. A damaged file is kept aside, never overwritten.</summary>
    public virtual T Load(out string? damagedCopy)
    {
        damagedCopy = null;
        if (!System.IO.File.Exists(File)) return new T();
        try
        {
            // ReadAllText also accepts files saved with a byte order mark.
            return JsonSerializer.Deserialize<T>(System.IO.File.ReadAllText(File), Options) ?? new T();
        }
        catch (JsonException)
        {
            damagedCopy = $"{File}.damaged-{DateTime.Now:yyyyMMdd-HHmmss}";
            System.IO.File.Copy(File, damagedCopy, overwrite: true);
            return new T();
        }
    }

    public virtual void Save(T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        string temporary = File + ".tmp";
        System.IO.File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(value, Options));
        System.IO.File.Move(temporary, File, overwrite: true);
    }

    /// <summary>Deep copy, used by dialogs so that Cancel leaves the original untouched.</summary>
    public static T Clone(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(value, Options), Options)!;
}
