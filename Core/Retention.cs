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

    public static void Apply(JobDefinition job, StorageTarget storage, Catalog catalog, DateTime now, RunContext context)
    {
        foreach (var run in Expired(catalog.Runs(), job, storage.Id, now))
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
            catalog.RemoveRun(run.Id);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.Warn(L.Text("LogRetentionFailed", run.Folder, ex.Message));
            return false;
        }
    }

    private static void RemoveEmpty(string folder)
    {
        foreach (string sub in Directory.GetDirectories(folder)) RemoveEmpty(sub);
        if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
    }
}
