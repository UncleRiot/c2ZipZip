using System.Collections.Concurrent;
using System.Text.Json;
using System.IO.Compression;
using System.Security.Cryptography;

namespace C2ZipZip.Core;

// ANCHOR BACKUP_ENGINE: one run. Existing backups are never changed; only new files are written. A mirror: see MIRROR.
public sealed partial class BackupEngine(string catalogFolder, string nameScheme, string separator = BackupEngine.DefaultSeparator)
{
    public const string DefaultScheme = "{Datum}_{Zeit}_{Typ}";

    public BackupRecovery Recovery { get; init; } = BackupRecovery.Default;
    /// <summary>The storage is a cloud: a mirror does not look up there what it already copied, see MIRROR_ACCESS.</summary>
    public bool Cloud { get; init; }
    /// <summary>The newest backup of a job stays, see KEPT_SETS.</summary>
    public bool KeepNewest { get; init; } = true;
    /// <summary>For the checks: a target that fails, and a short pause.</summary>
    internal Func<string, Stream>? CreateZip { get; init; }
    internal TimeSpan Settle { get; init; } = TimeSpan.FromSeconds(2);

    public string CatalogFile(Guid jobId) => Path.Combine(catalogFolder, jobId + ".db");

    /// <summary>Runs the job and fills the record. Does not throw for problems of the run itself.</summary>
    public void Run(JobDefinition job, StorageTarget storage, RunRecord record, RunContext context)
    {
        try
        {
            Backup(job, storage, record, context);
        }
        catch (OperationCanceledException)
        {
            record.Status = RunStatus.Canceled;
            context.Warn(L.Text("LogCanceled"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or InvalidDataException)
        {
            record.Status = RunStatus.Failed;
            context.Error(IsDisconnected(ex) ? L.Text("LogDisconnected", storage.Path, ex.Message) : L.Text("LogFailed", ex.Message));
        }
        record.Ended = DateTime.Now;
        record.Files = context.Progress.Files;
        record.Bytes = context.Progress.Bytes;
        record.TotalBytes = context.Progress.TotalBytes;
        record.KeptBytes = context.Progress.KeptBytes;
    }

    // Not ready, no longer available, no such device, not connected. Unreadable sources only skip a file, so this is the target.
    private static bool IsDisconnected(Exception ex) => ex is IOException && (ex.HResult & 0xFFFF) is 21 or 55 or 433 or 1167;

    private void Backup(JobDefinition job, StorageTarget storage, RunRecord record, RunContext context)
    {
        var state = StorageProbe.Check(storage).State;
        if (state != StorageState.Online)
            throw new IOException(L.Text(state == StorageState.Offline ? "LogStorageOffline" : "LogStorageWrong", storage.Path));

        context.Progress.Operation = L.Text("OperationPrepare");
        string catalogFile = CatalogFile(job.Id);
        if (!File.Exists(catalogFile)) RestoreCatalog(job.Id, storage.Path, catalogFile);
        using var catalog = new Catalog(catalogFile);

        catalog.SetMeta("job", job.Id.ToString());
        // A mirror has its own folder and leaves the job folder alone.
        if (job.Mirror)
        {
            Mirror(job, storage, record, context, catalog, catalogFile);
            return;
        }
        if (record.Type == RunType.Mirror) record.Type = RunType.Incremental;
        string jobFolder = catalog.Meta("folder") ?? NewJobFolder(storage.Path, job, separator);
        catalog.SetMeta("folder", jobFolder);

        // An incremental needs a complete full backup on the same target that is still there.
        var runs = catalog.Runs();
        var full = runs.LastOrDefault(r => r.Type == RunType.Full && r.IsComplete);
        if (record.Type == RunType.Incremental && (full is null || full.StorageId != storage.Id || !Directory.Exists(Path.Combine(storage.Path, full.Folder))))
        {
            record.Type = RunType.Full;
            context.Note(L.Text("LogNoFull"));
        }
        // A rebuilt catalog is good for listing, not for comparing times and sizes.
        if (record.Type == RunType.Incremental && long.TryParse(catalog.Meta(Inventory.RebuiltKey), out long rebuilt) && full!.Id <= rebuilt)
        {
            record.Type = RunType.Full;
            context.Note(L.Text("LogRebuilt"));
        }
        // What was newly selected belongs into a full backup, not onto the old one.
        if (record.Type == RunType.Incremental && SelectedMore(catalog, full!.Id, job))
        {
            if (context.KeepIncremental) context.Note(L.Text("LogKeptIncremental"));
            else
            {
                record.Type = RunType.Full;
                context.Note(L.Text("LogSelectionWidened"));
            }
        }
        if (record.Type == RunType.Incremental && FullDue(job, runs, full!, record.Started) is { } due)
        {
            if (context.KeepIncremental) context.Note(L.Text("LogKeptDue", due));
            else
            {
                record.Type = RunType.Full;
                context.Note(L.Text("LogFullDue", due));
            }
        }
        bool incremental = record.Type == RunType.Incremental;
        var stage = incremental ? job.Incremental : job.Full;
        record.Compression = stage.Compression;
        var previous = incremental ? catalog.State(full!.Chain) : [];

        var broken = Recovery.Continue ? BackupResume.Unfinished(catalog, runs, record.Type, full?.Chain ?? 0, storage) : null;
        var kept = KeptRun.None;
        if (broken is not null)
        {
            using var cleaning = catalog.Begin();
            kept = BackupResume.Keep(catalog, broken.Id, storage, Path.Combine(storage.Path, broken.Folder), null, context);
            cleaning.Commit();
            if (kept.Files.Count == 0) broken = null;
        }

        string name = RunName(nameScheme, job.Name, record.Type, record.Started, runs.Count + 1);
        string folder = Path.Combine(jobFolder, name);
        for (int i = 2; Directory.Exists(Path.Combine(storage.Path, folder)) || File.Exists(Path.Combine(storage.Path, folder)); i++)
            folder = Path.Combine(jobFolder, $"{name}_{i}");
        if (broken is not null) folder = broken.Folder;
        string target = Path.Combine(storage.Path, folder);
        Directory.CreateDirectory(target);
        context.Progress.Target = target;

        long id = broken?.Id ?? catalog.AddRun(record.Type, incremental ? full!.Chain : 0, record.Started, folder, storage.Id);
        if (broken is not null)
        {
            catalog.Reopen(id, record.Started);
            name = kept.ZipBase ?? name;
            context.Note(L.Text("LogContinued", broken.Started.ToString("g"), kept.Files.Count.ToString("N0"), Format.Size(kept.Files.Values.Sum(f => f.State.Size))));
        }
        if (!incremental) catalog.SetMeta(SelectionKey(id), JsonSerializer.Serialize(job.EffectiveRules));
        var status = RunStatus.Failed;
        bool sourceMissing = false;
        // What earlier runs wrote is not counted as the work of this one.
        var (earlierFiles, earlierBytes, earlierStored) = (kept.Files.Count, kept.Files.Values.Sum(f => f.State.Size), kept.StoredBytes);
        var mark = context.Mark();
        int attempts = 0, before = -1;
        bool again = false;
        try
        {
            // ANCHOR BACKUP_RETRY: a short interruption of the storage costs the current ZIP, not the run.
            while (true)
            {
                try
                {
                    if (again)
                    {
                        using var cleaning = catalog.Begin();
                        kept = BackupResume.Keep(catalog, id, storage, target, name, context);
                        cleaning.Commit();
                        if (kept.Files.Count > before) attempts = 1;
                    }
                    before = kept.Files.Count;
                    Write();
                    break;
                }
                catch (IOException ex) when (Recovery.WaitMinutes > 0 && BackupResume.IsLost(ex, storage))
                {
                    var lost = DateTime.Now;
                    // Three times without getting any further: this is no short interruption.
                    if (++attempts > 3 || !BackupResume.WaitFor(storage, TimeSpan.FromMinutes(Recovery.WaitMinutes), Settle, context)) throw;
                    context.Rewind(mark);
                    context.Warn(L.Text("LogReconnected", lost.ToString("T"), Format.Duration(DateTime.Now - lost), ex.Message));
                    mark = context.Mark();
                    again = true;
                }
            }
        }
        catch (OperationCanceledException)
        {
            status = RunStatus.Canceled;
            throw;
        }
        finally { catalog.EndRun(id, DateTime.Now, status); }

        void Write()
        {
            var written = kept.Files;
            var progress = context.Progress;
            progress.Files = Math.Max(0, written.Count - earlierFiles);
            progress.Bytes = Math.Max(0, written.Values.Sum(f => f.State.Size) - earlierBytes);
            record.WrittenBytes = Math.Max(0, kept.StoredBytes - earlierStored);
            progress.KeptBytes = earlierBytes;
            var transaction = catalog.Begin();
            var saved = System.Diagnostics.Stopwatch.StartNew();
            // So that even a crash of the program leaves something to continue with.
            void Save()
            {
                transaction.Commit();
                transaction.Dispose();
                transaction = catalog.Begin();
                saved.Restart();
            }
            try
            {
                catalog.ClearDeleted(id);
                var scanner = new SourceScanner(job.EffectiveRules, Path.GetFullPath(storage.Path).TrimEnd('\\'), context);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long valid = 0;
                bool Needed(SourceFile file)
                {
                    seen.Add(file.Path);
                    if (written.TryGetValue(file.Path, out var done))
                    {
                        if (done.State == file.State) valid += file.Size;
                        return done.State != file.State;
                    }
                    return !previous.TryGetValue(file.Path, out var old) || old != file.State;
                }

                IEnumerable<SourceFile> files = scanner.Files().Where(Needed);
                if (job.PreScan)
                {
                    context.Progress.Operation = L.Text("OperationCount");
                    var list = files.ToList();
                    context.Progress.TotalFiles = progress.Files + list.Count;
                    // Changed or deleted files were taken over in vain.
                    progress.KeptBytes = Math.Max(0, valid - progress.Bytes);
                    context.Progress.TotalBytes = progress.KeptBytes + progress.Bytes + list.Sum(f => f.Size);
                    files = list;
                }

                context.Progress.Operation = L.Text("OperationWrite");
                long maxZip = (long)(storage.MaxZipGb * (1L << 30));
                context.Progress.TargetMaxBytes = stage.Compression == Compression.Off ? null : maxZip;
                using var zips = stage.Compression == Compression.Off ? null : new ZipSet(target, name, maxZip,
                    stage.Compression switch { Compression.Fast => CompressionLevel.Fastest, Compression.Maximum => CompressionLevel.SmallestSize, _ => CompressionLevel.Optimal },
                    (zip, size, hash) => { catalog.AddZip(id, zip, size, hash); record.WrittenBytes += size; Save(); }, kept.Number, CreateZip);
                var buffers = Enumerable.Range(0, 8).Select(_ => new byte[1 << 20]).ToArray();
                foreach (var file in files)
                {
                    context.Token.ThrowIfCancellationRequested();
                    context.Progress.File = file.Path;
                    context.Progress.Directory = Path.GetDirectoryName(file.Path) ?? "";
                    long skipped = progress.Skipped;
                    CopyFile(file, target, zips, catalog, id, buffers, context, record);
                    // Changed since the run broke off. If it cannot be read now, the older version stays.
                    if (written.TryGetValue(file.Path, out var old)
                        && (progress.Skipped == skipped || zips is null && !BackupResume.HasSize(Path.Combine(target, RelativeName(file.Path)), old.State.Size)))
                        catalog.RemoveFileRow(old.Row);
                    if (zips is null && saved.Elapsed.TotalSeconds > 30) Save();
                }
                zips?.Close();

                // Deleted or no longer selected since the run broke off.
                foreach (var (path, file) in written)
                    if (!seen.Contains(path) && !scanner.Unreadable.Any(u => IsSameOrBelow(path, u))) catalog.RemoveFileRow(file.Row);

                foreach (string path in previous.Keys.Where(p => !seen.Contains(p) && !scanner.Unreadable.Any(u => IsSameOrBelow(p, u))))
                    catalog.AddDeleted(id, path);

                sourceMissing = scanner.SourceMissing;
                bool nothing = incremental ? sourceMissing && seen.Count == 0 : context.Progress.Files == 0 && written.Count == 0;
                status = nothing ? RunStatus.Failed : context.HasWarnings ? RunStatus.Warnings : RunStatus.Success;
                if (nothing) context.Error(L.Text(incremental ? "LogNoneFound" : "LogNothing"));
                // An incremental may save nothing, but it must have found something to compare.
                else if (incremental && seen.Count == 0)
                {
                    context.Warn(L.Text("LogNoneFound"));
                    status = RunStatus.Warnings;
                }
            }
            finally
            {
                // Keep what was written even if the run broke off, so it can be continued or cleaned up later.
                transaction.Commit();
                transaction.Dispose();
            }
        }
        record.Status = status;

        context.Progress.Operation = L.Text("OperationFinish");
        context.Progress.File = context.Progress.TargetFile = "";
        // Older backups may hold the last copy of a missing source.
        if (sourceMissing) context.Note(L.Text("LogRetentionPaused"));
        else if (status is RunStatus.Success or RunStatus.Warnings) Retention.Apply(job, storage, catalog, DateTime.Now, context, KeepNewest);
        if (record.Status == RunStatus.Success && context.HasWarnings) record.Status = RunStatus.Warnings;
        catalog.Dispose();
        CopyCatalog(catalogFile, Path.Combine(storage.Path, jobFolder, Catalog.TargetName), context, record);
    }

    private static bool SelectedMore(Catalog catalog, long full, JobDefinition job) =>
        catalog.Meta(SelectionKey(full)) is { } selected
        && Selection.Widened(JsonSerializer.Deserialize<List<SelectionRule>>(selected) ?? [], job.EffectiveRules);

    // ANCHOR FULL_DUE: the limits of the job for a new full backup; whichever is reached first. Null if none is.
    private static string? FullDue(JobDefinition job, IReadOnlyList<CatalogRun> runs, CatalogRun full, DateTime now)
    {
        // Whole days, so a start a little earlier in the day does not miss the limit.
        if (job.FullAfterDays > 0 && (now.Date - full.Started.Date).Days >= job.FullAfterDays)
            return L.Text("FullDueDays", full.Started.ToString("d"), job.FullAfterDays);
        int count = runs.Count(r => r.Type == RunType.Incremental && r.Chain == full.Chain && r.IsComplete);
        return job.FullAfterIncrementals > 0 && count >= job.FullAfterIncrementals ? L.Text("FullDueCount", count, job.FullAfterIncrementals) : null;
    }

    /// <summary>The question if an incremental run would become a full one although an incremental is possible; otherwise null.</summary>
    public string? AskBeforeFull(JobDefinition job, StorageTarget storage, DateTime now)
    {
        string file = CatalogFile(job.Id);
        if (!File.Exists(file)) return null;
        try
        {
            using var catalog = new Catalog(file);
            var runs = catalog.Runs();
            var full = runs.LastOrDefault(r => r.Type == RunType.Full && r.IsComplete);
            if (full is null || full.StorageId != storage.Id || !Directory.Exists(Path.Combine(storage.Path, full.Folder))) return null;
            if (long.TryParse(catalog.Meta(Inventory.RebuiltKey), out long rebuilt) && full.Id <= rebuilt) return null;
            return SelectedMore(catalog, full.Id, job) ? L.Text("AskSelectionWidened")
                : FullDue(job, runs, full, now) is { } due ? L.Text("AskFullDue", due) : null;
        }
        // The run itself reports what is wrong.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or JsonException) { return null; }
    }

    private static string SelectionKey(long run) => "selection:" + run;

    private static bool IsSameOrBelow(string path, string parent) =>
        path.Equals(parent, StringComparison.OrdinalIgnoreCase) || path.StartsWith(parent.TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase);

    // Source errors skip the file; errors while writing the target end the run.
    // Mirror workers call this side by side: the catalog guards itself and the messages, the progress its byte count.
    private static bool CopyFile(SourceFile file, string target, ZipSet? zips, Catalog catalog, long run, byte[][] buffers, RunContext context, RunRecord record, Action? replace = null, string? place = null)
    {
        static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
        FileStream? source = null;
        // ANCHOR SHADOW_READ: from the shadow copy if there is one, else directly as without it. Size and time
        // are those of what is read, so a file that changed since is taken again by the next run.
        if (context.SnapshotPath?.Invoke(file.Path) is { } copy)
        {
            try
            {
                source = Open(copy);
                file = file with { Size = source.Length, ModifiedUtc = File.GetLastWriteTimeUtc(copy) };
            }
            // Newer than the shadow copy.
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                lock (catalog)
                    if (!context.SnapshotReported)
                    {
                        context.SnapshotReported = true;
                        context.Warn(L.Text("LogShadowRead", copy, ex.Message));
                    }
            }
        }
        try { source ??= Open(file.Path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lock (catalog) context.Skip("LogFileSkipped", file.Path, ex);
            return false;
        }
        using (source)
        {
            long length = source.Length;
            string relative = place ?? RelativeName(file.Path);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long done = 0;
            Exception? readError = null;

            // 0 at the end or after an error.
            int Read(byte[] buffer, long count)
            {
                int read;
                try { read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, count)); }
                catch (IOException ex) { readError = ex; return 0; }
                hash.AppendData(buffer, 0, read);
                return read;
            }

            void Write(Stream output, byte[] buffer, int count)
            {
                context.Token.ThrowIfCancellationRequested();
                output.Write(buffer, 0, count);
                done += count;
                lock (context.Progress) context.Progress.Bytes += count;
                if (zips is not null) context.Progress.TargetBytes = zips.Written;
            }

            void Pump(Stream output, long count)
            {
                if (count > buffers[0].Length) { PumpBoth(output, count); return; }
                for (int read; count > 0 && (read = Read(buffers[0], count)) > 0; count -= read) Write(output, buffers[0], read);
            }

            // ANCHOR READ_AHEAD: the next blocks are read while one is packed and written, so only the slower side counts.
            void PumpBoth(Stream output, long count)
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(context.Token);
                using var free = new BlockingCollection<byte[]>();
                using var filled = new BlockingCollection<(byte[] Buffer, int Count)>();
                foreach (var buffer in buffers) free.Add(buffer);
                var reader = Task.Factory.StartNew(() =>
                {
                    try
                    {
                        while (count > 0)
                        {
                            var buffer = free.Take(stop.Token);
                            int read = Read(buffer, count);
                            if (read == 0) return;
                            count -= read;
                            filled.Add((buffer, read));
                        }
                    }
                    finally { filled.CompleteAdding(); }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                try
                {
                    foreach (var block in filled.GetConsumingEnumerable(stop.Token))
                    {
                        Write(output, block.Buffer, block.Count);
                        free.Add(block.Buffer);
                    }
                    reader.GetAwaiter().GetResult();
                }
                finally
                {
                    // The source must not be closed while it is still read; the first error is the one that counts.
                    stop.Cancel();
                    ((IAsyncResult)reader).AsyncWaitHandle.WaitOne();
                    _ = reader.Exception;
                }
            }

            void PumpZip(Stream output, long count)
            {
                context.Progress.TargetBytes = zips!.Written;
                context.Progress.TargetFile = zips.Current;
                Pump(output, count);
            }

            string stored, entry = "";
            int parts = 0;
            if (zips is null)
            {
                stored = relative;
                // A mirror writes beside the old file and swaps afterwards.
                string destination = Path.Combine(target, relative) + (replace is null ? "" : PartSuffix);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                context.Progress.TargetFile = Path.Combine(target, relative);
                bool complete = false;
                try
                {
                    using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16)) Pump(output, length);
                    complete = readError is null;
                    if (complete) File.SetLastWriteTimeUtc(destination, file.ModifiedUtc);
                }
                finally
                {
                    context.Progress.TargetFile = "";
                    // With the storage gone this fails too; the first error is the one that counts.
                    if (!complete) try { File.Delete(destination); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                if (complete) lock (catalog) record.WrittenBytes += done;
            }
            else
            {
                entry = relative.Replace('\\', '/');
                var modified = file.ModifiedUtc.ToLocalTime();
                bool pack = Packing.IsWorthIt(source, length);
                long partSize = zips.PartSize(pack);
                if (length <= partSize)
                {
                    stored = zips.Add(entry, length, modified, pack, output => PumpZip(output, length));
                    parts = 1;
                }
                else
                {
                    // Too big for one ZIP: name.001, name.002, … can be joined with "copy /b".
                    var names = new List<string>();
                    for (long offset = 0; offset < length && readError is null; offset += partSize)
                    {
                        long size = Math.Min(partSize, length - offset);
                        names.Add(zips.Add($"{entry}.{names.Count + 1:000}", size, modified, pack, output => PumpZip(output, size)));
                    }
                    stored = string.Join('|', names);
                    parts = names.Count;
                }
            }

            if (readError is not null)
            {
                lock (catalog) context.Skip(zips is null ? "LogFileSkipped" : "LogFileBroken", file.Path, readError);
                return false;
            }
            replace?.Invoke();
            lock (catalog)
            {
                if (done != length) context.Changed(file.Path);
                catalog.AddFile(run, file.Path, file.State, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant(), stored, entry, parts);
                context.Progress.Files++;
            }
            return true;
        }
    }

    /// <summary>C:\Data\a.txt becomes C\Data\a.txt, \\server\share\a.txt becomes UNC\server\share\a.txt.</summary>
    public static string RelativeName(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal) ? @"UNC\" + path.TrimStart('\\') : path.Remove(1, 1);

    public static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        string safe = new string(name.Select(c => invalid.Contains(c) ? '-' : c).ToArray()).Trim(' ', '.');
        return safe.Length == 0 ? "_" : safe;
    }

    public static string RunName(string scheme, string job, RunType type, DateTime started, int number) =>
        SafeName((string.IsNullOrWhiteSpace(scheme) ? DefaultScheme : scheme)
            .Replace("{Auftrag}", job, StringComparison.OrdinalIgnoreCase)
            .Replace("{Typ}", L.Text(type == RunType.Full ? "Full" : "Incremental"), StringComparison.OrdinalIgnoreCase)
            .Replace("{Datum}", started.ToString("yyyy-MM-dd"), StringComparison.OrdinalIgnoreCase)
            .Replace("{Zeit}", started.ToString("HH-mm"), StringComparison.OrdinalIgnoreCase)
            .Replace("{Nr}", number.ToString("000"), StringComparison.OrdinalIgnoreCase)
            // The English names of the same placeholders.
            .Replace("{Job}", job, StringComparison.OrdinalIgnoreCase)
            .Replace("{Type}", L.Text(type == RunType.Full ? "Full" : "Incremental"), StringComparison.OrdinalIgnoreCase)
            .Replace("{Date}", started.ToString("yyyy-MM-dd"), StringComparison.OrdinalIgnoreCase)
            .Replace("{Time}", started.ToString("HH-mm"), StringComparison.OrdinalIgnoreCase)
            .Replace("{No}", number.ToString("000"), StringComparison.OrdinalIgnoreCase));

    // Two jobs with the same name never share a folder.
    public const string DefaultSeparator = "_";

    public static bool IsSeparator(string text) => text.Length == 1 && !Path.GetInvalidFileNameChars().Contains(text[0]) && text != ".";

    /// <summary>D:\Daten\Paperless becomes D_Daten_Paperless.</summary>
    public static string JobFolderName(string name, string separator)
    {
        if (!IsSeparator(separator)) separator = DefaultSeparator;
        var parts = name.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries);
        string joined = string.Join(separator, parts).Trim(' ', '.');
        return joined.Length == 0 ? "_" : joined;
    }

    internal static string NewJobFolder(string root, JobDefinition job, string separator)
    {
        string name = JobFolderName(job.Name, separator), folder = name;
        for (int i = 2; Directory.Exists(Path.Combine(root, folder)); i++) folder = $"{name} ({i})";
        return folder;
    }

    // A lost local catalog comes back from the copy at the target.
    private static void RestoreCatalog(Guid jobId, string root, string file)
    {
        foreach (string folder in Directory.EnumerateDirectories(root))
        {
            string copy = Path.Combine(folder, Catalog.TargetName);
            if (!File.Exists(copy)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.Copy(copy, file, overwrite: true);
            try
            {
                using (var catalog = new Catalog(file))
                    if (catalog.Meta("job") == jobId.ToString()) return;
            }
            catch (Microsoft.Data.Sqlite.SqliteException) { }
            File.Delete(file);
        }
    }

    internal static void CopyCatalog(string file, string copy, RunContext context, RunRecord record)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy + ".part", overwrite: true);
            File.Move(copy + ".part", copy, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.Warn(L.Text("LogCatalogCopy", ex.Message));
            if (record.Status == RunStatus.Success) record.Status = RunStatus.Warnings;
        }
    }
}
