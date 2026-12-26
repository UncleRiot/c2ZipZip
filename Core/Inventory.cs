using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace C2ZipZip.Core;

// ANCHOR INVENTORY: brings back the index of a storage after the catalogs were lost. First the
// catalog copy at the target, then every run folder the catalog does not know. The target is only read.
public static class Inventory
{
    /// <summary>Runs up to this id came from the files; the next backup after one of them is a full one.</summary>
    public const string RebuiltKey = "rebuilt";

    private static readonly EnumerationOptions Plain = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };

    public static List<string> Run(string catalogFolder, StorageTarget storage, IReadOnlyList<StorageTarget> storages,
        IReadOnlyList<JobDefinition> jobs, string separator)
    {
        var state = StorageProbe.Check(storage).State;
        if (state != StorageState.Online)
            throw new IOException(L.Text(state == StorageState.Offline ? "LogStorageOffline" : "LogStorageWrong", storage.Path));
        Directory.CreateDirectory(catalogFolder);
        var report = new List<string>();
        foreach (string folder in Directory.EnumerateDirectories(storage.Path).Order(StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(folder);
            try { JobFolder(catalogFolder, storage, storages, jobs, separator, folder, name, report); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
            {
                report.Add(L.Text("InventoryFailed", name, ex.Message));
            }
        }
        if (report.Count == 0) report.Add(L.Text("InventoryNothing"));
        return report;
    }

    private static void JobFolder(string catalogFolder, StorageTarget storage, IReadOnlyList<StorageTarget> storages,
        IReadOnlyList<JobDefinition> jobs, string separator, string folder, string name, List<string> report)
    {
        string copy = Path.Combine(folder, Catalog.TargetName);
        var runFolders = Directory.EnumerateDirectories(folder).Where(IsRun).ToList();
        if (runFolders.Count == 0 && !File.Exists(copy)) return;

        // A storage that was set up again has a new id; runs of a removed one belong here if their folder does.
        bool Here(CatalogRun run) => (run.StorageId == storage.Id || storages.All(s => s.Id != run.StorageId))
            && Directory.Exists(run.Type == RunType.Mirror ? folder : Path.Combine(folder, Path.GetFileName(run.Folder)));

        string? file = null;
        foreach (string local in Directory.EnumerateFiles(catalogFolder, "*.db"))
        {
            using var known = new Catalog(local);
            if (string.Equals(known.Meta("folder"), name, StringComparison.OrdinalIgnoreCase) && known.Runs().Any(Here)) { file = local; break; }
        }

        bool fromCopy = false;
        if (file is null && File.Exists(copy))
        {
            string temporary = Path.Combine(catalogFolder, Guid.NewGuid() + ".tmp");
            try
            {
                File.Copy(copy, temporary);
                Guid id;
                using (var catalog = new Catalog(temporary))
                    id = Guid.TryParse(catalog.Meta("job"), out var saved) ? saved : Guid.NewGuid();
                // A job that was set up again takes over the old catalog.
                if (jobs.All(j => j.Id != id) && Match(jobs, storage, separator, name) is { } job && IsFree(catalogFolder, job.Id)) id = job.Id;
                if (IsFree(catalogFolder, id))
                {
                    file = Path.Combine(catalogFolder, id + ".db");
                    File.Move(temporary, file, overwrite: true);
                    using var catalog = new Catalog(file);
                    catalog.SetMeta("job", id.ToString());
                    fromCopy = true;
                }
            }
            catch (Microsoft.Data.Sqlite.SqliteException) { } // damaged copy: rebuild from the files
            finally { File.Delete(temporary); }
        }
        if (file is null)
        {
            var job = Match(jobs, storage, separator, name);
            var id = job is not null && IsFree(catalogFolder, job.Id) ? job.Id : Guid.NewGuid();
            file = Path.Combine(catalogFolder, id + ".db");
        }

        using var index = new Catalog(file);
        using var transaction = index.Begin();
        index.SetMeta("folder", name);
        if (index.Meta("job") is null) index.SetMeta("job", Path.GetFileNameWithoutExtension(file));
        foreach (var run in index.Runs().Where(Here))
        {
            index.SetStorage(run.Id, storage.Id);
            index.SetFolder(run.Id, run.Type == RunType.Mirror ? name : Path.Combine(name, Path.GetFileName(run.Folder)));
        }

        var listed = index.Runs().Select(r => Path.GetFileName(r.Folder)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int added = 0, damaged = 0;
        foreach (var found in runFolders.Where(r => !listed.Contains(Path.GetFileName(r))).Select(r => (Folder: r, Started: Started(r))).OrderBy(r => r.Started))
        {
            string leaf = Path.GetFileName(found.Folder);
            var full = index.Runs().Where(r => r.Type == RunType.Full && r.Started <= found.Started).OrderBy(r => r.Started).LastOrDefault();
            var type = TypeOf(leaf) ?? (full is null ? RunType.Full : RunType.Incremental);
            long id = index.AddRun(type, type == RunType.Full || full is null ? 0 : full.Chain, found.Started, Path.Combine(name, leaf), storage.Id);
            bool complete = Read(index, id, found.Folder);
            index.EndRun(id, found.Started, complete ? RunStatus.Warnings : RunStatus.Failed);
            index.SetMeta(RebuiltKey, id.ToString(CultureInfo.InvariantCulture));
            added++;
            if (!complete) damaged++;
        }
        transaction.Commit();

        int total = index.Runs().Count;
        report.Add(fromCopy ? L.Text("InventoryCopy", name, total - added) : added == 0 ? L.Text("InventoryKnown", name) : "");
        if (added > 0) report.Add(L.Text("InventoryRebuilt", name, added));
        if (damaged > 0) report.Add(L.Text("InventoryDamaged", name, damaged));
        report.RemoveAll(line => line.Length == 0);
    }

    private static JobDefinition? Match(IReadOnlyList<JobDefinition> jobs, StorageTarget storage, string separator, string folder) =>
        jobs.FirstOrDefault(j => j.StorageId == storage.Id && BackupEngine.JobFolderName(j.Name, separator).Equals(folder, StringComparison.OrdinalIgnoreCase));

    private static bool IsFree(string catalogFolder, Guid id)
    {
        string file = Path.Combine(catalogFolder, id + ".db");
        if (!File.Exists(file)) return true;
        using var catalog = new Catalog(file);
        return catalog.Runs().Count == 0;
    }

    // ZIP files of this app, or the drive letters of a copy without compression.
    private static bool IsRun(string folder) =>
        Directory.EnumerateFiles(folder).Any(f => Regex.IsMatch(Path.GetFileName(f), @"_\d{3,}\.zip(\.part)?$", RegexOptions.IgnoreCase))
        || Directory.EnumerateDirectories(folder).Any(d => IsRoot(Path.GetFileName(d)))
            && !Directory.EnumerateFiles(folder).Any() && Directory.EnumerateDirectories(folder).All(d => IsRoot(Path.GetFileName(d)));

    private static bool IsRoot(string name) => name.Length == 1 && char.IsAsciiLetter(name[0]) || name == "UNC";

    /// <summary>C\Data\a.txt becomes C:\Data\a.txt again.</summary>
    private static string? SourcePath(string relative)
    {
        string path = relative.Replace('/', '\\');
        int slash = path.IndexOf('\\');
        if (slash < 0 || !IsRoot(path[..slash])) return null;
        return path[..slash] == "UNC" ? @"\\" + path[(slash + 1)..] : path[..slash] + ":" + path[slash..];
    }

    private static DateTime Started(string folder)
    {
        var match = Regex.Match(Path.GetFileName(folder), @"(\d{4}-\d{2}-\d{2})(?:[_ T-](\d{2}-\d{2}))?");
        if (match.Success && DateTime.TryParseExact(match.Groups[1].Value + " " + (match.Groups[2].Success ? match.Groups[2].Value : "00-00"),
                "yyyy-MM-dd HH-mm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var named)) return named;
        string? zip = Directory.EnumerateFiles(folder, "*.zip").Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        return zip is null ? Directory.GetCreationTime(folder) : File.GetLastWriteTime(zip);
    }

    private static RunType? TypeOf(string name) =>
        Regex.IsMatch(name, "Inkrementell|Incremental", RegexOptions.IgnoreCase) ? RunType.Incremental
        : Regex.IsMatch(name, "Voll|Full", RegexOptions.IgnoreCase) ? RunType.Full : null;

    /// <summary>Lists one run folder into the catalog. False if something is unfinished or unreadable.</summary>
    private static bool Read(Catalog catalog, long run, string folder)
    {
        bool complete = !Directory.EnumerateFiles(folder, "*.part").Any();
        var zips = Directory.EnumerateFiles(folder, "*.zip").Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (zips.Count == 0)
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*", Plain))
            {
                string relative = Path.GetRelativePath(folder, file);
                if (SourcePath(relative) is not { } path) continue;
                var info = new FileInfo(file);
                catalog.AddFile(run, path, new(info.Length, info.LastWriteTimeUtc.Ticks), "", relative, "", 0);
            }
            return complete;
        }

        var entries = new List<(string Entry, string Zip, long Size, long Ticks)>();
        foreach (string zip in zips)
        {
            string name = Path.GetFileName(zip);
            catalog.AddZip(run, name, new FileInfo(zip).Length, "");
            try
            {
                using var archive = ZipFile.OpenRead(zip);
                entries.AddRange(archive.Entries.Select(e => (e.FullName, name, e.Length, e.LastWriteTime.UtcDateTime.Ticks)));
            }
            catch (InvalidDataException) { complete = false; }
        }

        // A file that was too big for one ZIP lies as name.001, name.002, … in several of them.
        var parts = entries.Select(e => (Item: e, Match: Regex.Match(e.Entry, @"^(.*)\.(\d{3,})$")))
            .Where(e => e.Match.Success).GroupBy(e => e.Match.Groups[1].Value, StringComparer.Ordinal)
            .Where(g => g.Count() > 1 && g.Select(e => int.Parse(e.Match.Groups[2].Value)).Order().SequenceEqual(Enumerable.Range(1, g.Count())))
            .ToDictionary(g => g.Key, g => g.OrderBy(e => int.Parse(e.Match.Groups[2].Value)).Select(e => e.Item).ToList());
        var split = parts.Values.SelectMany(p => p).ToHashSet();
        foreach (var entry in entries.Where(e => !split.Contains(e)))
            if (SourcePath(entry.Entry) is { } path)
                catalog.AddFile(run, path, new(entry.Size, entry.Ticks), "", entry.Zip, entry.Entry, 1);
        foreach (var (name, list) in parts)
            if (SourcePath(name) is { } path)
                catalog.AddFile(run, path, new(list.Sum(p => p.Size), list[0].Ticks), "", string.Join('|', list.Select(p => p.Zip)), name, list.Count);
        return complete;
    }
}
