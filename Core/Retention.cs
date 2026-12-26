namespace C2ZipZip.Core;

// ANCHOR RETENTION: only whole chains, never the newest complete one. Only files listed in the
// catalog are deleted, so anything else in the folders stays.
public static class Retention
{
    public static DateTime Expiry(DateTime ended, Stage stage) => stage.Unit switch
    {
        KeepUnit.Days => ended.AddDays(stage.KeepFor),
        KeepUnit.Weeks => ended.AddDays(7.0 * stage.KeepFor),
        _ => ended.AddMonths(stage.KeepFor),
    };

    public static IReadOnlyList<CatalogRun> Expired(IReadOnlyList<CatalogRun> runs, JobDefinition job, Guid storage, DateTime now)
    {
        // A mirror is the current state and never expires.
        runs = runs.Where(r => r.Type != RunType.Mirror).ToList();
        bool Old(CatalogRun r) => Expiry(r.Ended ?? r.Started, r.Type == RunType.Full ? job.Full : job.Incremental) < now;
        long? newest = runs.LastOrDefault(r => r.Type == RunType.Full && r.IsComplete)?.Chain;
        return runs.Where(r => r.StorageId == storage).GroupBy(r => r.Chain)
            // A chain whose full backup failed is only a leftover.
            .Where(chain => chain.Key != newest && chain.All(Old))
            .SelectMany(chain => chain)
            // Broken-off incrementals of the newest chain are leftovers too.
            .Concat(runs.Where(r => r.StorageId == storage && r.Chain == newest && !r.IsComplete && Old(r)))
            .ToList();
    }

    public static void Apply(JobDefinition job, StorageTarget storage, Catalog catalog, DateTime now, RunContext context, bool keepNewest = true)
    {
        var runs = catalog.Runs();
        var keep = SetProtection.Protected(runs, catalog.Notes(), storage.Id, keepNewest);
        foreach (var run in Expired(runs, job, storage.Id, now).Where(r => !keep.Contains(r.Id)))
            if (Remove(storage, catalog, run, context)) context.Note(L.Text("LogRetention", run.Folder), "LogGroupRemoved");
    }

    /// <summary>Deletes what a run wrote and takes it out of the catalog.</summary>
    internal static bool Remove(StorageTarget storage, Catalog catalog, CatalogRun run, RunContext context)
    {
        string root = Path.GetFullPath(storage.Path).TrimEnd('\\') + '\\';
        string folder = Path.GetFullPath(Path.Combine(root, run.Folder));
        if (!folder.StartsWith(root, StringComparison.OrdinalIgnoreCase) || folder.Length <= root.Length) return false;
        try
        {
            if (Directory.Exists(folder))
            {
                foreach (string name in catalog.Written(run.Id))
                {
                    string file = Path.GetFullPath(Path.Combine(folder, name));
                    if (file.StartsWith(folder + '\\', StringComparison.OrdinalIgnoreCase) && File.Exists(file)) File.Delete(file);
                }
                RemoveEmpty(folder);
            }
            if (run.Type == RunType.Mirror && catalog.Meta("versions") is { } versions)
                RemoveVersions(catalog, Path.Combine(storage.Path, versions), catalog.Versions(), context);
            catalog.RemoveRun(run.Id);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.Warn(L.Text("LogRetentionFailed", run.Folder, ex.Message));
            return false;
        }
    }

    /// <summary>Old versions of a mirror; only the files the catalog lists.</summary>
    internal static void RemoveVersions(Catalog catalog, string root, IReadOnlyList<(long Row, string Path, string Stored, DateTime Created)> versions, RunContext context)
    {
        root = Path.GetFullPath(root).TrimEnd('\\') + '\\';
        try
        {
            foreach (var version in versions)
            {
                string file = Path.GetFullPath(Path.Combine(root, version.Stored));
                if (file.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(file)) File.Delete(file);
                catalog.RemoveVersion(version.Row);
            }
            if (Directory.Exists(root)) RemoveEmpty(root.TrimEnd('\\'));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.Warn(L.Text("LogRetentionFailed", root, ex.Message));
        }
    }

    private static void RemoveEmpty(string folder)
    {
        foreach (string sub in Directory.GetDirectories(folder)) RemoveEmpty(sub);
        if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
    }
}
