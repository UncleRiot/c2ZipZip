using System.Collections.Concurrent;
namespace C2ZipZip.Core;

// ANCHOR MIRROR: one folder below the storage, chosen in the job, shows the current state of the sources as plain
// files. Nothing at the target is deleted: a file that changed moves into the versions folder first, and a file
// that is gone from the sources stays and is only marked (the "deleted" rows of the one mirror run). Only versions
// listed in the catalog expire.
public sealed partial class BackupEngine
{
    /// <summary>Below the storage root: Versions\&lt;mirror folder&gt;\&lt;date&gt;.</summary>
    public const string VersionsRoot = "Versions";
    private const string PartSuffix = ".c2part";
    // ANCHOR MIRROR_PARALLEL: in a cloud the wait for each file counts, not the amount. Small files go side by side,
    // each worker with one buffer that holds such a file; big ones go alone with the read-ahead buffers.
    private const int CloudWorkers = 8, SmallFile = 8 << 20;
    private const string VersionsKey = "versions", BaseKey = "mirrorBase";

    /// <summary>Where a mirror into this folder keeps old versions, and whether something else already lies there.</summary>
    public static (bool Taken, string Versions) MirrorTarget(string catalogFile, StorageTarget storage, string folder)
    {
        if (File.Exists(catalogFile))
        {
            using var catalog = new Catalog(catalogFile);
            if (catalog.Runs().Any(r => IsMirrorOf(r, storage, folder))) return (false, catalog.Meta(VersionsKey) ?? Path.Combine(VersionsRoot, folder));
        }
        string path = Path.Combine(storage.Path, folder);
        bool taken = File.Exists(path) || Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any();
        return (taken, Path.Combine(VersionsRoot, folder));
    }

    /// <summary>One folder below the storage root.</summary>
    public static bool IsFolderName(string name) => name.Length > 0 && SafeName(name) == name
        && !name.Equals(VersionsRoot, StringComparison.OrdinalIgnoreCase);

    private static bool IsMirrorOf(CatalogRun run, StorageTarget storage, string folder) =>
        run.Type == RunType.Mirror && run.StorageId == storage.Id && run.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase);

    // With exactly one source folder its content lies directly in the mirror, else the full paths do.
    private static string MirrorBase(JobDefinition job)
    {
        var included = job.Rules.Where(r => r.Kind == RuleKind.Include).Select(r => r.Path).ToList();
        var top = included.Where(p => !included.Any(other => Selection.IsBelow(p, other))).ToList();
        return top is [var only] && Directory.Exists(only) ? only : "";
    }

    private void Mirror(JobDefinition job, StorageTarget storage, RunRecord record, RunContext context, Catalog catalog, string catalogFile)
    {
        record.Type = RunType.Mirror;
        record.Compression = Compression.Off;

        // One mirror per storage; every run brings it up to date.
        var earlier = catalog.Runs().Where(r => r.Type == RunType.Mirror && r.StorageId == storage.Id).ToList();
        string folder = job.MirrorFolder.Length > 0 ? job.MirrorFolder : earlier.LastOrDefault()?.Folder ?? SafeName(job.Name);
        if (!IsFolderName(folder)) throw new IOException(L.Text("ErrorMirrorFolder", folder));
        var known = earlier.LastOrDefault(r => IsMirrorOf(r, storage, folder));
        if (known is null && MirrorTarget(catalogFile, storage, folder).Taken)
            throw new IOException(L.Text("ErrorMirrorTaken", Path.Combine(storage.Path, folder)));

        // Another folder starts a new mirror; the files of the old one stay where they are.
        if (known is null && earlier.Count > 0)
        {
            foreach (var old in earlier) catalog.RemoveRun(old.Id);
            foreach (var version in catalog.Versions()) catalog.RemoveVersion(version.Row);
        }

        string root = Path.Combine(storage.Path, folder);
        string versions = (known is null ? null : catalog.Meta(VersionsKey)) ?? Path.Combine(VersionsRoot, folder);
        catalog.SetMeta(VersionsKey, versions);
        // A mirror from before this setting keeps the full paths.
        string sourceBase = known is not null && catalog.Meta(BaseKey) is null ? "" : MirrorBase(job);
        catalog.SetMeta(BaseKey, sourceBase);
        string versionsRoot = Path.Combine(storage.Path, versions);
        Directory.CreateDirectory(root);
        context.Progress.Target = root;
        context.Progress.Written ??= new();

        long id = known?.Id ?? catalog.AddRun(RunType.Mirror, 0, record.Started, folder, storage.Id);
        if (known is not null) catalog.Reopen(id, record.Started);

        var status = RunStatus.Failed;
        bool sourceMissing = false;
        int attempts = 0;
        try
        {
            while (true)
            {
                try
                {
                    Write();
                    break;
                }
                // See BACKUP_RETRY; what is already copied is not copied again.
                catch (IOException ex) when (Recovery.WaitMinutes > 0 && BackupResume.IsLost(ex, storage))
                {
                    var lost = DateTime.Now;
                    if (++attempts > 3 || !BackupResume.WaitFor(storage, TimeSpan.FromMinutes(Recovery.WaitMinutes), Settle, context)) throw;
                    context.Warn(L.Text("LogReconnected", lost.ToString("T"), Format.Duration(DateTime.Now - lost), ex.Message));
                }
            }
        }
        catch (OperationCanceledException)
        {
            status = RunStatus.Canceled;
            throw;
        }
        finally { catalog.EndRun(id, DateTime.Now, status); }

        record.Status = status;
        context.Progress.Operation = L.Text("OperationFinish");
        context.Progress.File = context.Progress.TargetFile = "";
        if (sourceMissing) context.Note(L.Text("LogRetentionPaused"));
        else if (status is RunStatus.Success or RunStatus.Warnings) ExpireVersions(job, catalog, versionsRoot, record.Started, context);
        if (record.Status == RunStatus.Success && context.HasWarnings) record.Status = RunStatus.Warnings;
        catalog.Dispose();
        string copy = Path.Combine(root, Catalog.TargetName);
        CopyCatalog(catalogFile, copy, context, record);
        if (File.Exists(copy)) context.Progress.Written.Enqueue((copy, new FileInfo(copy).Length));

        // The place of a source file below the mirror folder.
        string Place(string path) => sourceBase.Length > 0 && IsSameOrBelow(path, sourceBase) && !path.Equals(sourceBase, StringComparison.OrdinalIgnoreCase)
            ? Path.GetRelativePath(sourceBase, path) : RelativeName(path);

        void Write()
        {
            var progress = context.Progress;
            var rows = new Dictionary<string, (FileState State, long Row, string Stored)>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in catalog.FileRows(id)) rows[row.Path] = (row.State, row.Row, row.Stored);
            var marked = catalog.Deleted(id);
            var transaction = catalog.Begin();
            var saved = System.Diagnostics.Stopwatch.StartNew();
            void Save()
            {
                transaction.Commit();
                transaction.Dispose();
                transaction = catalog.Begin();
                saved.Restart();
            }
            try
            {
                var scanner = new SourceScanner(job.EffectiveRules, Path.GetFullPath(storage.Path).TrimEnd('\\'), context);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool Needed(SourceFile file)
                {
                    seen.Add(file.Path);
                    string place = Place(file.Path);
                    // In a cloud the catalog is believed: asking for every folder there takes hours.
                    return !rows.TryGetValue(file.Path, out var old) || old.State != file.State
                        || !old.Stored.Equals(place, StringComparison.OrdinalIgnoreCase)
                        || !Cloud && !BackupResume.HasSize(Path.Combine(root, place), file.Size);
                }

                IEnumerable<SourceFile> files = scanner.Files().Where(Needed);
                if (job.PreScan)
                {
                    progress.Operation = L.Text("OperationCount");
                    var list = files.ToList();
                    progress.TotalFiles = progress.Files + list.Count;
                    progress.TotalBytes = progress.Bytes + list.Sum(f => f.Size);
                    files = list;
                }

                progress.Operation = L.Text("OperationWrite");
                var buffers = Enumerable.Range(0, 8).Select(_ => new byte[1 << 20]).ToArray();
                var folders = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                var spare = new ConcurrentBag<byte[]>();
                var running = new List<Task>();
                using (var source = files.GetEnumerator())
                    try
                    {
                        while (true)
                        {
                            context.Token.ThrowIfCancellationRequested();
                            // The scan reports into the same messages as the workers.
                            lock (catalog)
                            {
                                if (saved.Elapsed.TotalSeconds > 30) Save();
                                if (!source.MoveNext()) break;
                            }
                            var file = source.Current;
                            progress.File = file.Path;
                            progress.Directory = Path.GetDirectoryName(file.Path) ?? "";
                            if (!Cloud || file.Size > SmallFile)
                            {
                                Drain(0);
                                Copy(file, buffers);
                                continue;
                            }
                            Drain(CloudWorkers - 1);
                            running.Add(Task.Run(() =>
                            {
                                if (!spare.TryTake(out var buffer)) buffer = new byte[SmallFile];
                                try { Copy(file, [buffer]); }
                                finally { spare.Add(buffer); }
                            }));
                        }
                        Drain(0);
                    }
                    // Nothing may still write when the run ends; the first error is the one that counts.
                    finally { ((IAsyncResult)Task.WhenAll(running)).AsyncWaitHandle.WaitOne(); }

                // Waits until no more than this many are under way, and passes an error on.
                void Drain(int most)
                {
                    while (true)
                    {
                        foreach (var done in running.Where(t => t.IsCompleted).ToList())
                        {
                            running.Remove(done);
                            done.GetAwaiter().GetResult();
                        }
                        if (running.Count <= most) return;
                        Task.WaitAny([.. running]);
                    }
                }

                void Copy(SourceFile file, byte[][] blocks)
                {
                    string place = Place(file.Path), destination = Path.Combine(root, place);
                    // ANCHOR MIRROR_ACCESS: on a cloud drive every look at the target can cost a round trip. A new file
                    // is written directly, only an existing one beside it first; each folder is checked once.
                    bool exists = File.Exists(destination);
                    // The name of the catalog copy is taken as well.
                    if (place.Equals(Catalog.TargetName, StringComparison.OrdinalIgnoreCase)
                        || !exists && Directory.Exists(destination) || IsBlocked(root, destination, folders))
                    {
                        lock (catalog) context.Warn(L.Text("LogMirrorBlocked", file.Path));
                        return;
                    }
                    // Not copied: what was there before stays listed.
                    if (!CopyFile(file, root, null, catalog, id, blocks, context, record, exists ? () => Replace(file.Path, place, destination) : null, place)) return;
                    progress.Written!.Enqueue((destination, file.Size));
                    if (rows.TryGetValue(file.Path, out var old)) lock (catalog) catalog.RemoveFileRow(old.Row);
                }

                catalog.ClearDeleted(id);
                int only = 0;
                foreach (var path in rows.Keys.Where(p => !seen.Contains(p)))
                {
                    // What cannot be read now keeps its mark.
                    bool gone = scanner.Unreadable.Any(u => IsSameOrBelow(path, u)) ? marked.Contains(path) : !File.Exists(path);
                    if (!gone) continue;
                    catalog.AddDeleted(id, path);
                    only++;
                }
                if (only > 0) context.Note(L.Text("LogMirrorOnly", only));

                sourceMissing = scanner.SourceMissing;
                bool nothing = seen.Count == 0 && rows.Count == 0;
                status = nothing ? RunStatus.Failed : context.HasWarnings ? RunStatus.Warnings : RunStatus.Success;
                if (nothing) context.Error(L.Text("LogNothing"));
                else if (seen.Count == 0)
                {
                    context.Warn(L.Text("LogNoneFound"));
                    status = RunStatus.Warnings;
                }
            }
            finally
            {
                transaction.Commit();
                transaction.Dispose();
            }
        }

        // The new content is complete beside the old one before anything is moved.
        void Replace(string path, string relative, string destination)
        {
            if (File.Exists(destination))
            {
                string stamp = record.Started.ToString("yyyy-MM-dd_HH-mm-ss");
                string stored = Path.Combine(stamp, relative);
                for (int i = 2; File.Exists(Path.Combine(versionsRoot, stored)); i++) stored = Path.Combine($"{stamp}_{i}", relative);
                string version = Path.Combine(versionsRoot, stored);
                Directory.CreateDirectory(Path.GetDirectoryName(version)!);
                long size = new FileInfo(destination).Length;
                File.Move(destination, version);
                lock (catalog) catalog.AddVersion(path, stored, size, record.Started);
            }
            File.Move(destination + PartSuffix, destination);
        }
    }

    // A file where a folder is needed, or the other way round: nothing is deleted to make room.
    private static bool IsBlocked(string root, string destination, ConcurrentDictionary<string, bool> free)
    {
        for (string? parent = Path.GetDirectoryName(destination); parent is not null && parent.Length > root.Length && !free.ContainsKey(parent); parent = Path.GetDirectoryName(parent))
        {
            if (File.Exists(parent)) return true;
            free[parent] = true;
        }
        return false;
    }

    private static void ExpireVersions(JobDefinition job, Catalog catalog, string versionsRoot, DateTime now, RunContext context)
    {
        var all = catalog.Versions();
        var tooOld = job.VersionDays > 0 ? all.Where(v => v.Created < now.AddDays(-job.VersionDays)) : [];
        // Oldest first, so all but the last ones of a file are too many.
        var tooMany = job.VersionCount > 0 ? all.GroupBy(v => v.Path, StringComparer.OrdinalIgnoreCase).SelectMany(g => g.SkipLast(job.VersionCount)) : [];
        var old = tooOld.Union(tooMany).ToList();
        if (old.Count > 0) Retention.RemoveVersions(catalog, versionsRoot, old, context);
    }
}
