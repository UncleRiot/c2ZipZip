using System.Text.Json;
using System.IO.Compression;
using System.Security.Cryptography;

namespace C2ZipZip.Core;

// ANCHOR BACKUP_ENGINE: one run. Existing backups are never changed; only new files are written.
public sealed class BackupEngine(string catalogFolder, string nameScheme, string separator = BackupEngine.DefaultSeparator)
{
    public const string DefaultScheme = "{Datum}_{Zeit}_{Typ}";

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
            context.Error(L.Text("LogFailed", ex.Message));
        }
        record.Ended = DateTime.Now;
        record.Files = context.Progress.Files;
        record.Bytes = context.Progress.Bytes;
        record.TotalBytes = context.Progress.TotalBytes;
    }

    private void Backup(JobDefinition job, StorageTarget storage, RunRecord record, RunContext context)
    {
        var state = StorageProbe.Check(storage).State;
        if (state != StorageState.Online)
            throw new IOException(L.Text(state == StorageState.Offline ? "LogStorageOffline" : "LogStorageWrong", storage.Path));

        context.Progress.Operation = L.Text("OperationPrepare");
        string catalogFile = CatalogFile(job.Id);
        if (!File.Exists(catalogFile)) RestoreCatalog(job.Id, storage.Path, catalogFile);
        using var catalog = new Catalog(catalogFile);

        string jobFolder = catalog.Meta("folder") ?? NewJobFolder(storage.Path, job, separator);
        catalog.SetMeta("folder", jobFolder);
        catalog.SetMeta("job", job.Id.ToString());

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
        bool incremental = record.Type == RunType.Incremental;
        var stage = incremental ? job.Incremental : job.Full;
        record.Compression = stage.Compression;
        var previous = incremental ? catalog.State(full!.Chain) : [];

        string name = RunName(nameScheme, job.Name, record.Type, record.Started, runs.Count + 1);
        string folder = Path.Combine(jobFolder, name);
        for (int i = 2; Directory.Exists(Path.Combine(storage.Path, folder)) || File.Exists(Path.Combine(storage.Path, folder)); i++)
            folder = Path.Combine(jobFolder, $"{name}_{i}");
        string target = Path.Combine(storage.Path, folder);
        Directory.CreateDirectory(target);
        context.Progress.Target = target;

        long id = catalog.AddRun(record.Type, incremental ? full!.Chain : 0, record.Started, folder, storage.Id);
        if (!incremental) catalog.SetMeta(SelectionKey(id), JsonSerializer.Serialize(job.Rules));
        var status = RunStatus.Failed;
        var transaction = catalog.Begin();
        try
        {
            var scanner = new SourceScanner(job.Rules, Path.GetFullPath(storage.Path).TrimEnd('\\'), context);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool Needed(SourceFile file)
            {
                seen.Add(file.Path);
                return !previous.TryGetValue(file.Path, out var old) || old != file.State;
            }

            IEnumerable<SourceFile> files = scanner.Files().Where(Needed);
            if (job.PreScan)
            {
                context.Progress.Operation = L.Text("OperationCount");
                var list = files.ToList();
                context.Progress.TotalFiles = list.Count;
                context.Progress.TotalBytes = list.Sum(f => f.Size);
                files = list;
            }

            context.Progress.Operation = L.Text("OperationWrite");
            using var zips = stage.Compression == Compression.Off ? null : new ZipSet(target, name, (long)(storage.MaxZipGb * (1L << 30)),
                stage.Compression switch { Compression.Fast => CompressionLevel.Fastest, Compression.Maximum => CompressionLevel.SmallestSize, _ => CompressionLevel.Optimal },
                (zip, size, hash) => { catalog.AddZip(id, zip, size, hash); record.WrittenBytes += size; });
            var buffer = new byte[1 << 20];
            foreach (var file in files)
            {
                context.Token.ThrowIfCancellationRequested();
                context.Progress.File = file.Path;
                CopyFile(file, target, zips, catalog, id, buffer, context, record);
            }
            zips?.Close();

            foreach (string path in previous.Keys.Where(p => !seen.Contains(p) && !scanner.Unreadable.Any(u => IsSameOrBelow(p, u))))
                catalog.AddDeleted(id, path);

            status = scanner.SourceMissing || (!incremental && context.Progress.Files == 0) ? RunStatus.Failed
                : context.HasWarnings ? RunStatus.Warnings : RunStatus.Success;
            if (!incremental && context.Progress.Files == 0 && !scanner.SourceMissing) context.Error(L.Text("LogNothing"));
            // An incremental may save nothing, but it must have found something to compare.
            else if (incremental && seen.Count == 0 && !scanner.SourceMissing)
            {
                context.Warn(L.Text("LogNoneFound"));
                status = RunStatus.Warnings;
            }
        }
        catch (OperationCanceledException)
        {
            status = RunStatus.Canceled;
            throw;
        }
        finally
        {
            // Keep what was written even if the run broke off, so it can be cleaned up later.
            transaction.Commit();
            transaction.Dispose();
            catalog.EndRun(id, DateTime.Now, status);
        }
        record.Status = status;

        context.Progress.Operation = L.Text("OperationFinish");
        context.Progress.File = "";
        if (status is RunStatus.Success or RunStatus.Warnings) Retention.Apply(job, storage, catalog, DateTime.Now, context);
        if (record.Status == RunStatus.Success && context.HasWarnings) record.Status = RunStatus.Warnings;
        catalog.Dispose();
        CopyCatalog(catalogFile, Path.Combine(storage.Path, jobFolder, Catalog.TargetName), context, record);
    }

    private static bool SelectedMore(Catalog catalog, long full, JobDefinition job) =>
        catalog.Meta(SelectionKey(full)) is { } selected
        && Selection.Widened(JsonSerializer.Deserialize<List<SelectionRule>>(selected) ?? [], job.Rules);

    /// <summary>True if an incremental run would become a full one only because more is selected now.</summary>
    public bool WouldRunFullForSelection(JobDefinition job, StorageTarget storage)
    {
        string file = CatalogFile(job.Id);
        if (!File.Exists(file)) return false;
        try
        {
            using var catalog = new Catalog(file);
            var full = catalog.Runs().LastOrDefault(r => r.Type == RunType.Full && r.IsComplete);
            if (full is null || full.StorageId != storage.Id || !Directory.Exists(Path.Combine(storage.Path, full.Folder))) return false;
            if (long.TryParse(catalog.Meta(Inventory.RebuiltKey), out long rebuilt) && full.Id <= rebuilt) return false;
            return SelectedMore(catalog, full.Id, job);
        }
        // The run itself reports what is wrong.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or JsonException) { return false; }
    }

    private static string SelectionKey(long run) => "selection:" + run;

    private static bool IsSameOrBelow(string path, string parent) =>
        path.Equals(parent, StringComparison.OrdinalIgnoreCase) || path.StartsWith(parent.TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase);

    // Source errors skip the file; errors while writing the target end the run.
    private static void CopyFile(SourceFile file, string target, ZipSet? zips, Catalog catalog, long run, byte[] buffer, RunContext context, RunRecord record)
    {
        FileStream source;
        try { source = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.Skip("LogFileSkipped", file.Path, ex);
            return;
        }
        using (source)
        {
            long length = source.Length;
            string relative = RelativeName(file.Path);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long done = 0;
            Exception? readError = null;

            void Pump(Stream output, long count)
            {
                while (count > 0 && readError is null)
                {
                    context.Token.ThrowIfCancellationRequested();
                    int read;
                    try { read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, count)); }
                    catch (IOException ex) { readError = ex; return; }
                    if (read == 0) return;
                    output.Write(buffer, 0, read);
                    hash.AppendData(buffer, 0, read);
                    count -= read;
                    done += read;
                    context.Progress.Bytes += read;
                }
            }

            string stored, entry = "";
            int parts = 0;
            if (zips is null)
            {
                stored = relative;
                string destination = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                bool complete = false;
                try
                {
                    using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16)) Pump(output, length);
                    complete = readError is null;
                    if (complete) File.SetLastWriteTimeUtc(destination, file.ModifiedUtc);
                }
                finally { if (!complete) File.Delete(destination); }
                if (complete) record.WrittenBytes += done;
            }
            else
            {
                entry = relative.Replace('\\', '/');
                var modified = file.ModifiedUtc.ToLocalTime();
                long partSize = zips.PartSize;
                if (length <= partSize)
                {
                    stored = zips.Add(entry, length, modified, output => Pump(output, length));
                    parts = 1;
                }
                else
                {
                    // Too big for one ZIP: name.001, name.002, … can be joined with "copy /b".
                    var names = new List<string>();
                    for (long offset = 0; offset < length && readError is null; offset += partSize)
                    {
                        long size = Math.Min(partSize, length - offset);
                        names.Add(zips.Add($"{entry}.{names.Count + 1:000}", size, modified, output => Pump(output, size)));
                    }
                    stored = string.Join('|', names);
                    parts = names.Count;
                }
            }

            if (readError is not null)
            {
                context.Skip(zips is null ? "LogFileSkipped" : "LogFileBroken", file.Path, readError);
                return;
            }
            if (done != length) context.Changed(file.Path);
            catalog.AddFile(run, file.Path, file.State, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant(), stored, entry, parts);
            context.Progress.Files++;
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
            .Replace("{Nr}", number.ToString("000"), StringComparison.OrdinalIgnoreCase));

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
