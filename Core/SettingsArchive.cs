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
