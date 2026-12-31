using System.IO.Compression;
using System.Text.RegularExpressions;

namespace C2ZipZip.Core;

// ANCHOR SETTINGS_ARCHIVE: one ZIP with settings, jobs, history, upload state, catalogs and logs.
public static class SettingsArchive
{
    private static readonly (string Name, Func<AppFolders, string> Folder, string Pattern, Regex Allowed)[] Parts =
    [
        ("settings", f => f.Settings, "*.json", new Regex(@"^(settings|jobs|history|uploads|verify)\.json$")),
        ("catalog", f => f.Catalog, "*.db", new Regex(@"^[0-9a-fA-F-]{36}\.db$")),
        ("logs", f => f.Logs, "*.html", new Regex(@"^[\w-]+\.html$")),
    ];

    public static void Export(string file, AppFolders folders, string? root = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        string temporary = file + ".part";
        File.Delete(temporary);
        using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
            foreach (var part in Parts)
            {
                string folder = AppFolders.Resolve(part.Folder(folders), root);
                if (!Directory.Exists(folder)) continue;
                foreach (string source in Directory.EnumerateFiles(folder, part.Pattern).Where(f => part.Allowed.IsMatch(Path.GetFileName(f))))
                    zip.CreateEntryFromFile(source, part.Name + "/" + Path.GetFileName(source));
            }
        File.Move(temporary, file, overwrite: true);
    }

    public const string AutoPrefix = "c2ZipZip-Auto_";
    private const int AutoKept = 3;

    // ANCHOR AUTO_BACKUP: a copy at the start of the app, at most one a day and only after changes; the last
    // three are kept. Only before anything runs, so the catalogs are closed. Copies made by hand stay.
    /// <returns>True if a copy was made.</returns>
    public static bool AutoExport(AppFolders folders, DateTime now, string? root = null)
    {
        string settings = AppFolders.Resolve(folders.Settings, root), catalog = AppFolders.Resolve(folders.Catalog, root);
        string target = AppFolders.Resolve(folders.SettingsBackup, root);
        if (!File.Exists(Path.Combine(settings, "jobs.json"))) return false;
        List<string> Copies() => Directory.Exists(target) ? Directory.GetFiles(target, AutoPrefix + "*.zip").Order(StringComparer.OrdinalIgnoreCase).ToList() : [];
        if (Copies() is [.., var last])
        {
            if (Path.GetFileName(last).StartsWith($"{AutoPrefix}{now:yyyy-MM-dd}", StringComparison.OrdinalIgnoreCase)) return false;
            // The window layout alone (settings.json) is no reason for a new copy.
            var data = Directory.GetFiles(settings, "*.json").Where(f => !Path.GetFileName(f).Equals("settings.json", StringComparison.OrdinalIgnoreCase))
                .Concat(Directory.Exists(catalog) ? Directory.GetFiles(catalog, "*.db") : []);
            var made = File.GetLastWriteTimeUtc(last);
            if (!data.Any(f => File.GetLastWriteTimeUtc(f) > made)) return false;
        }
        // A damaged file must not push a good copy out.
        foreach (string file in Directory.GetFiles(settings, "*.json"))
        {
            try
            {
                using var stream = File.OpenRead(file);
                System.Text.Json.JsonDocument.Parse(stream).Dispose();
            }
            catch (System.Text.Json.JsonException) { return false; }
        }
        Export(Path.Combine(target, $"{AutoPrefix}{now:yyyy-MM-dd_HH-mm-ss}.zip"), folders, root);
        foreach (string old in Copies().SkipLast(AutoKept)) File.Delete(old);
        return true;
    }

    /// <summary>Only known names are taken from the archive.</summary>
    /// <exception cref="InvalidDataException">The file is not a settings backup of this app.</exception>
    public static void Import(string file, AppFolders folders, string? root = null)
    {
        using var zip = ZipFile.OpenRead(file);
        var found = (from entry in zip.Entries
                     from part in Parts
                     where entry.FullName == part.Name + "/" + entry.Name && part.Allowed.IsMatch(entry.Name)
                     select (entry, Folder: AppFolders.Resolve(part.Folder(folders), root))).ToList();
        var jobs = found.FirstOrDefault(f => f.entry.FullName == "settings/jobs.json").entry
            ?? throw new InvalidDataException(L.Text("ErrorNotABackup"));
        // Check before anything is replaced.
        using (var stream = jobs.Open())
        {
            try { System.Text.Json.JsonDocument.Parse(stream).Dispose(); }
            catch (System.Text.Json.JsonException) { throw new InvalidDataException(L.Text("ErrorNotABackup")); }
        }
        foreach (var (entry, folder) in found)
        {
            Directory.CreateDirectory(folder);
            entry.ExtractToFile(Path.Combine(folder, entry.Name), overwrite: true);
        }
    }
}
