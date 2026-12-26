namespace C2ZipZip.Core;

public sealed record RunSet(RunType Type, DateTime Started, string Folder, Guid StorageId, bool Current,
    IReadOnlyList<(string Name, long Size)> Zips, int Copies, long CopyBytes);

// ANCHOR RUN_FILES: which ZIPs belong to the backup chain of a run, taken from the catalog.
public static class RunFiles
{
    /// <summary>The full backup and its incrementals, oldest first; empty if the run is not listed any more.</summary>
    public static IReadOnlyList<RunSet> Chain(string catalogFile, DateTime started)
    {
        if (!File.Exists(catalogFile)) return [];
        using var catalog = new Catalog(catalogFile);
        var runs = catalog.Runs();
        if (runs.FirstOrDefault(r => r.Started == started) is not { } run) return [];
        return runs.Where(r => r.Chain == run.Chain)
            .Select(r =>
            {
                var (copies, bytes) = catalog.Copies(r.Id);
                return new RunSet(r.Type, r.Started, r.Folder, r.StorageId, r.Id == run.Id, catalog.Zips(r.Id), copies, bytes);
            }).ToList();
    }
}
