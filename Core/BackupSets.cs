namespace C2ZipZip.Core;

/// <summary>One run as it lies on a storage.</summary>
public sealed record BackupSet(Guid JobId, string JobName, long RunId, long Chain, RunType Type, RunStatus Status,
    DateTime Started, DateTime? Expires, long Size, string Folder, Guid StorageId, long Original,
    bool Kept = false, bool Protected = false, string Comment = "")
{
    public bool IsComplete => Status is RunStatus.Success or RunStatus.Warnings;
    public bool IsExpired(DateTime now) => Expires < now;
    /// <summary>Original size to stored size; null if nothing was stored.</summary>
    public double? Factor => Size > 0 && Original > 0 ? (double)Original / Size : null;
}

// ANCHOR BACKUP_SETS: what the catalogs know about a storage, and expiring sets by hand.
public static class BackupSets
{
    /// <summary>All sets on a storage, newest first. A run that is still working is left out, or with skipRunning its whole job.</summary>
    public static List<BackupSet> List(string catalogFolder, Guid storage, IReadOnlyList<JobDefinition> jobs, IReadOnlySet<Guid> running, bool skipRunning = false, bool keepNewest = true)
    {
        var sets = new List<BackupSet>();
        if (!Directory.Exists(catalogFolder)) return sets;
        foreach (string file in Directory.EnumerateFiles(catalogFolder, "*.db"))
        {
            if (!Guid.TryParse(Path.GetFileNameWithoutExtension(file), out var jobId)) continue;
            // The catalog of a working backup can be locked for a long time.
            if (skipRunning && running.Contains(jobId)) continue;
            using var catalog = new Catalog(file);
            var job = jobs.FirstOrDefault(j => j.Id == jobId);
            // A deleted job has no retention any more; its folder name stands for it.
            string name = job?.Name ?? catalog.Meta("folder") ?? catalog.Runs().LastOrDefault()?.Folder ?? jobId.ToString();
            var runs = catalog.Runs();
            var notes = catalog.Notes();
            var held = SetProtection.Protected(runs, notes, storage, keepNewest);
            foreach (var run in runs.Where(r => r.StorageId == storage))
            {
                if (run.Status == RunStatus.Running && running.Contains(jobId)) continue;
                DateTime? expires = job is null || run.Type == RunType.Mirror || held.Contains(run.Id) ? null : Retention.Expiry(run.Ended ?? run.Started, run.Type == RunType.Full ? job.Full : job.Incremental);
                sets.Add(new(jobId, name, run.Id, run.Chain, run.Type, run.Status, run.Started, expires, catalog.Size(run.Id), run.Folder, run.StorageId, catalog.OriginalSize(run.Id),
                    SetProtection.IsKept(run, notes), held.Contains(run.Id), notes.GetValueOrDefault(run.Id)?.Comment ?? ""));
            }
        }
        return sets.OrderByDescending(s => s.Started).ToList();
    }

    /// <summary>Sets that become useless or incomplete without the selected ones: everything
    /// after a full backup in its chain, and later incrementals of an incremental.</summary>
    public static List<BackupSet> Dependents(IReadOnlyList<BackupSet> selected, IReadOnlyList<BackupSet> all) =>
        all.Where(other => !selected.Contains(other) && selected.Any(s => s.JobId == other.JobId && s.Chain == other.Chain &&
            other.Type == RunType.Incremental && other.RunId > s.RunId)).ToList();

    /// <summary>Jobs that would be left without any complete full backup on this storage.</summary>
    public static List<string> LosingLastFull(IReadOnlyList<BackupSet> remove, IReadOnlyList<BackupSet> all) =>
        all.GroupBy(s => s.JobId)
            .Where(job => job.Any(s => s.Type != RunType.Incremental && s.IsComplete))
            .Where(job => job.Where(s => s.Type != RunType.Incremental && s.IsComplete).All(remove.Contains))
            .Select(job => job.First().JobName).ToList();

    /// <summary>Keeps a set or changes its comment; the catalog copy at the target follows if it is there.</summary>
    public static IReadOnlyList<RunMessage> Note(string catalogFolder, StorageTarget storage, BackupSet set, bool? kept = null, string? comment = null)
    {
        var context = new RunContext(default);
        string file = Path.Combine(catalogFolder, set.JobId + ".db");
        string? folder;
        using (var catalog = new Catalog(file))
        {
            if (kept is { } keep) catalog.SetKept(set.RunId, keep);
            if (comment is not null) catalog.SetComment(set.RunId, comment);
            folder = catalog.Meta("folder") ?? set.Folder;
        }
        if (StorageProbe.Check(storage).State == StorageState.Online && Directory.Exists(Path.Combine(storage.Path, folder)))
            BackupEngine.CopyCatalog(file, Path.Combine(storage.Path, folder, Catalog.TargetName), context, new RunRecord());
        return context.Messages;
    }

    /// <summary>Deletes the sets now. Nothing happens unless the target is the right one.</summary>
    public static IReadOnlyList<RunMessage> Delete(string catalogFolder, StorageTarget storage, IReadOnlyList<BackupSet> remove, bool keepNewest = true)
    {
        var context = new RunContext(default);
        var state = StorageProbe.Check(storage).State;
        if (state != StorageState.Online)
        {
            context.Error(L.Text(state == StorageState.Offline ? "LogStorageOffline" : "LogStorageWrong", storage.Path));
            return context.Messages;
        }
        foreach (var job in remove.GroupBy(s => s.JobId))
        {
            string file = Path.Combine(catalogFolder, job.Key + ".db");
            string? folder;
            using (var catalog = new Catalog(file))
            {
                var runs = catalog.Runs();
                var held = SetProtection.Protected(runs, catalog.Notes(), storage.Id, keepNewest);
                // Newest first, so a broken-off deletion never leaves an incremental without its base.
                foreach (var set in job.OrderByDescending(s => s.RunId))
                    if (runs.FirstOrDefault(r => r.Id == set.RunId && r.StorageId == storage.Id) is { } run)
                    {
                        if (held.Contains(run.Id)) context.Error(L.Text("LogSetKept", run.Folder));
                        else Retention.Remove(storage, catalog, run, context);
                    }
                folder = catalog.Meta("folder") ?? catalog.Runs().LastOrDefault(r => r.Type == RunType.Mirror && r.StorageId == storage.Id)?.Folder;
            }
            if (folder is not null)
                BackupEngine.CopyCatalog(file, Path.Combine(storage.Path, folder, Catalog.TargetName), context, new RunRecord());
        }
        return context.Messages;
    }
}
