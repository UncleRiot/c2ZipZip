namespace C2ZipZip.Core;

/// <summary>One run as it lies on a storage.</summary>
public sealed record BackupSet(Guid JobId, string JobName, long RunId, long Chain, RunType Type, RunStatus Status,
    DateTime Started, DateTime? Expires, long Size, string Folder, Guid StorageId, long Original)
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
    public static List<BackupSet> List(string catalogFolder, Guid storage, IReadOnlyList<JobDefinition> jobs, IReadOnlySet<Guid> running, bool skipRunning = false)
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
            string name = job?.Name ?? catalog.Meta("folder") ?? jobId.ToString();
            foreach (var run in catalog.Runs().Where(r => r.StorageId == storage))
            {
                if (run.Status == RunStatus.Running && running.Contains(jobId)) continue;
                DateTime? expires = job is null ? null : Retention.Expiry(run.Ended ?? run.Started, run.Type == RunType.Full ? job.Full : job.Incremental);
                sets.Add(new(jobId, name, run.Id, run.Chain, run.Type, run.Status, run.Started, expires, catalog.Size(run.Id), run.Folder, run.StorageId, catalog.OriginalSize(run.Id)));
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
            .Where(job => job.Any(s => s.Type == RunType.Full && s.IsComplete))
            .Where(job => job.Where(s => s.Type == RunType.Full && s.IsComplete).All(remove.Contains))
            .Select(job => job.First().JobName).ToList();

    /// <summary>Deletes the sets now. Nothing happens unless the target is the right one.</summary>
    public static IReadOnlyList<RunMessage> Delete(string catalogFolder, StorageTarget storage, IReadOnlyList<BackupSet> remove)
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
                // Newest first, so a broken-off deletion never leaves an incremental without its base.
                foreach (var set in job.OrderByDescending(s => s.RunId))
                    if (runs.FirstOrDefault(r => r.Id == set.RunId && r.StorageId == storage.Id) is { } run)
                        Retention.Remove(storage, catalog, run, context);
                folder = catalog.Meta("folder");
            }
            if (folder is not null)
                BackupEngine.CopyCatalog(file, Path.Combine(storage.Path, folder, Catalog.TargetName), context, new RunRecord());
        }
        return context.Messages;
    }
}
