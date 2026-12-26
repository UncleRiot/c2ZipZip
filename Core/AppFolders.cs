using System.Text.Json;

namespace C2ZipZip.Core;

// ANCHOR APP_FOLDERS: where the app keeps its files. Portable: relative to the program folder by
// default. This one small file stays next to the program, because it says where everything else is.
public sealed class AppFolders
{
    public const string FileName = "c2zipzip-folders.json";

    public string Settings { get; set; } = "Settings";
    public string Catalog { get; set; } = "Catalog";
    public string Logs { get; set; } = "Logs";
    public string SettingsBackup { get; set; } = "Settings-Backup";
    public string Backups { get; set; } = "Backups";
    public string Staging { get; set; } = "Staging";

    public static string Root { get; } = AppContext.BaseDirectory.TrimEnd('\\', '/');

    public static string Resolve(string folder, string? root = null) => Path.GetFullPath(Path.Combine(root ?? Root, folder));

    /// <summary>Folders inside the program folder are stored relative, so the app stays movable.</summary>
    public static string Shorten(string folder, string? root = null)
    {
        string prefix = (root ?? Root) + Path.DirectorySeparatorChar;
        string full = Resolve(folder, root);
        return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? full[prefix.Length..] : full;
    }

    public static AppFolders Load(string? root = null)
    {
        string file = Path.Combine(root ?? Root, FileName);
        if (!File.Exists(file)) return new();
        var folders = JsonSerializer.Deserialize<AppFolders>(File.ReadAllText(file)) ?? new();
        var defaults = new AppFolders();
        if (string.IsNullOrWhiteSpace(folders.Settings)) folders.Settings = defaults.Settings;
        if (string.IsNullOrWhiteSpace(folders.Catalog)) folders.Catalog = defaults.Catalog;
        if (string.IsNullOrWhiteSpace(folders.Logs)) folders.Logs = defaults.Logs;
        if (string.IsNullOrWhiteSpace(folders.SettingsBackup)) folders.SettingsBackup = defaults.SettingsBackup;
        if (string.IsNullOrWhiteSpace(folders.Backups)) folders.Backups = defaults.Backups;
        if (string.IsNullOrWhiteSpace(folders.Staging)) folders.Staging = defaults.Staging;
        return folders;
    }

    public void Save(string? root = null) =>
        File.WriteAllText(Path.Combine(root ?? Root, FileName), JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));

    /// <summary>Up to 0.4.1 catalogs and logs were inside the settings folder.</summary>
    public void MoveOldFolders(string? root = null)
    {
        foreach (var (name, now) in new[] { ("Catalog", Catalog), ("Logs", Logs) })
        {
            string old = Path.Combine(Resolve(Settings, root), name), target = Resolve(now, root);
            if (Directory.Exists(old) && !Directory.Exists(target) && !old.Equals(target, StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                Directory.Move(old, target);
            }
        }
    }

    /// <summary>Takes settings, catalogs and logs along to new folders. Nothing is overwritten or deleted.</summary>
    public void CopyTo(AppFolders next, string? root = null)
    {
        foreach (var (from, to, pattern) in new[] { (Settings, next.Settings, "*.json"), (Catalog, next.Catalog, "*.db"), (Logs, next.Logs, "*.html") })
        {
            string source = Resolve(from, root), target = Resolve(to, root);
            Directory.CreateDirectory(target);
            if (!Directory.Exists(source) || source.Equals(target, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (string file in Directory.EnumerateFiles(source, pattern))
            {
                string copy = Path.Combine(target, Path.GetFileName(file));
                if (!File.Exists(copy)) File.Copy(file, copy);
            }
        }
    }
}
