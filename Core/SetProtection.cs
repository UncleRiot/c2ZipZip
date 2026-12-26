namespace C2ZipZip.Core;

/// <summary>What the user noted about a backup set. Kept null: the default of the set.</summary>
public sealed record SetNote(bool? Kept, string Comment);

// ANCHOR KEPT_SETS: what is never deleted, neither by retention nor by hand. One rule for both.
public static class SetProtection
{
    /// <summary>A mirror is kept unless the user lifted that.</summary>
    public static bool IsKept(CatalogRun run, IReadOnlyDictionary<long, SetNote> notes) =>
        notes.GetValueOrDefault(run.Id)?.Kept ?? run.Type == RunType.Mirror;

    /// <summary>Kept sets, on request also the newest complete backup, both with everything they build on.</summary>
    public static HashSet<long> Protected(IReadOnlyList<CatalogRun> runs, IReadOnlyDictionary<long, SetNote> notes, Guid storage, bool keepNewest)
    {
        var here = runs.Where(r => r.StorageId == storage).ToList();
        var result = new HashSet<long>();
        var held = here.Where(r => IsKept(r, notes)).ToList();
        if (keepNewest && here.Where(r => r.Type != RunType.Mirror && r.IsComplete).MaxBy(r => r.Started) is { } newest) held.Add(newest);
        foreach (var run in held)
            result.UnionWith(here.Where(r => r.Id == run.Id || run.Type == RunType.Incremental && r.Chain == run.Chain && r.Id < run.Id).Select(r => r.Id));
        return result;
    }
}
