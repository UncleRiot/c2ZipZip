using System.Diagnostics;
using System.Security.Cryptography;
using System.IO.Compression;

namespace C2ZipZip.Core;

/// <summary>What happens to a file that is already there. Skip is the default: nothing is lost.</summary>
public enum ExistingFiles { Skip, Older, Overwrite }

/// <summary>One restore: files of one backup set. It runs once and stays in the history with its settings.</summary>
public sealed class RestoreJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public Guid StorageId { get; set; }
    /// <summary>The backup job whose catalog holds the set.</summary>
    public Guid SourceJobId { get; set; }
    public string SourceJobName { get; set; } = "";
    public long RunId { get; set; }
    public DateTime RunStarted { get; set; }
    /// <summary>Same rules as in the source selection, applied to the paths in the catalog.</summary>
    public List<SelectionRule> Rules { get; set; } = [];
    /// <summary>What the lists show as selection: the folders that really hold the files, not a whole drive.</summary>
    public List<string> Sources { get; set; } = [];
    /// <summary>Empty: the original location.</summary>
    public string Target { get; set; } = "";
    public bool KeepStructure { get; set; } = true;
    public ExistingFiles Existing { get; set; }
    /// <summary>Keep files that do not match their checksum, under another name.</summary>
    public bool Damaged { get; set; }

    public string Selections() => string.Join(", ", Sources.Count > 0 ? Sources : Selection.Sources(Rules));

    /// <summary>"Restore 2026-12-26", numbered if that is taken.</summary>
    public static string SuggestName(DateTime day, IReadOnlyCollection<string> used)
    {
        string name = L.Text("RestoreName", day.ToString("yyyy-MM-dd")), free = name;
        for (int i = 2; used.Contains(free, StringComparer.CurrentCultureIgnoreCase); i++) free = $"{name} ({i})";
        return free;
    }
}

// ANCHOR RESTORE_ENGINE: brings back files of one set. The backups are only read. A file is written
// under a temporary name, compared with its checksum and only then takes its place.
/// <param name="staging">Null for folders and drives, which are always read directly.</param>
public sealed class RestoreEngine(string catalogFolder, StagingOptions? staging = null)
{
    private const string Unfinished = ".c2zz-part";
    public const string DamagedSuffix = ".defekt";
    // ZIP archives and FAT drives keep times in steps of two seconds.
    private static readonly long Tolerance = TimeSpan.FromSeconds(2).Ticks;

    /// <summary>Runs the job and fills the record. Does not throw for problems of the run itself.</summary>
    public void Run(RestoreJob job, StorageTarget storage, RunRecord record, RunContext context)
    {
        try { Restore(job, storage, record, context); }
        catch (OperationCanceledException)
        {
            record.Status = RunStatus.Canceled;
            context.Warn(L.Text("LogRestoreCanceled"));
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

    private void Restore(RestoreJob job, StorageTarget storage, RunRecord record, RunContext context)
    {
        var state = StorageProbe.Check(storage).State;
        if (state != StorageState.Online)
            throw new IOException(L.Text(state == StorageState.Offline ? "LogStorageOffline" : "LogRestoreWrongStorage", storage.Path));

        var progress = context.Progress;
        progress.Operation = L.Text("OperationPrepare");
        progress.Target = job.Target.Length > 0 ? job.Target : L.Text("RestoreOriginal");
        string file = Path.Combine(catalogFolder, job.SourceJobId + ".db");
        if (!File.Exists(file)) throw new IOException(L.Text("ErrorSetGone"));

        if (staging is not null) StagingArea.Clean(staging.Folder);
        List<StoredFile> files;
        Dictionary<long, string> folders;
        var contents = new List<ZipContent>();
        using (var catalog = new Catalog(file))
        {
            var runs = catalog.Runs();
            // A rebuilt catalog may give the number of a run to another one.
            // A mirror keeps its number but every run gives it a new time.
            var run = runs.FirstOrDefault(r => r.Id == job.RunId && (r.Started == job.RunStarted || r.Type == RunType.Mirror)) ?? runs.FirstOrDefault(r => r.Started == job.RunStarted)
                ?? throw new IOException(L.Text("ErrorSetGone"));
            string jobFolder = Path.Combine(storage.Path, run.Folder.Split('\\')[0]);
            if (job.Target.Length > 0 && (job.Target.Equals(jobFolder, StringComparison.OrdinalIgnoreCase) || Selection.IsBelow(job.Target, jobFolder)))
                throw new IOException(L.Text("ErrorRestoreIntoBackup", jobFolder));
            if (!runs.Any(r => r.Chain == run.Chain && r.Id <= run.Id && r.Type != RunType.Incremental && r.IsComplete)) context.Warn(L.Text("LogRestoreNoFull"));
            files = catalog.StateAt(run.Id).Where(f => Selection.IsIncluded(job.Rules, f.Path)).ToList();
            folders = runs.ToDictionary(r => r.Id, r => Path.Combine(storage.Path, r.Folder));
            if (staging is not null)
                foreach (long id in files.Where(f => f.Parts > 0).Select(f => f.Run).Distinct()) contents.Add(new(id, catalog.Stored(id), catalog.Zipped(id)));
        }

        var plan = Plan(job, files, context);
        progress.TotalFiles = plan.Count;
        progress.TotalBytes = plan.Sum(p => p.File.State.Size);
        if (plan.Count == 0) context.Error(L.Text("LogRestoreNothing"));

        progress.Operation = L.Text("OperationRestore");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int unproven = 0;
        var uses = ZipUses(contents, plan, job, folders);
        var diagnosis = new RestoreDiagnosis(staging) { Planned = uses.Count };
        using (var reader = new SetReader(folders, uses, diagnosis, staging is null ? null : new StagingArea(staging, context, diagnosis)))
        try
        {
            foreach (var (stored, destination) in plan)
            {
                context.Token.ThrowIfCancellationRequested();
                ShowSource(progress, reader.FileOf(stored, 0));
                progress.TargetFile = destination;
                if (seen.Add(Path.GetDirectoryName(destination) ?? "")) progress.Directories = seen.Count;
                try
                {
                    if (!MayWrite(job, stored, destination, context))
                    {
                        progress.Skipped++;
                        progress.TotalFiles--;
                        progress.TotalBytes -= stored.State.Size;
                        continue;
                    }
                    if (WriteFile(job, stored, destination, reader, record, context) && stored.Sha256.Length == 0) unproven++;
                }
                // 39 and 112: the disk is full, so every further file would fail as well.
                catch (Exception ex) when (ex is IOException && (ex.HResult & 0xFFFF) is not (39 or 112)
                    || ex is UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
                {
                    if (!Directory.Exists(storage.Path)) throw new IOException(L.Text("LogStorageOffline", storage.Path));
                    context.Skip("LogRestoreSkipped", destination, ex);
                }
            }
        }
        finally { if (plan.Count > 0) progress.Diagnosis = diagnosis.Show(finished: true); }
        if (unproven > 0) context.Note(L.Text("LogRestoreUnproven", unproven));

        progress.Operation = L.Text("OperationFinish");
        progress.File = progress.TargetFile = "";
        record.Status = !context.HasWarnings ? RunStatus.Success : progress.Files == 0 ? RunStatus.Failed : RunStatus.Warnings;
    }

    private sealed record ZipContent(long Run, IReadOnlyList<(string Name, long Size, string Sha256)> Stored, IReadOnlyList<(string Stored, long Size, int Parts)> Files);

    // How much of each ZIP is needed; files that stay as they are do not count.
    private static Dictionary<string, ZipUse> ZipUses(List<ZipContent> contents, List<(StoredFile File, string Destination)> plan, RestoreJob job, Dictionary<long, string> folders)
    {
        var uses = new Dictionary<string, ZipUse>(StringComparer.OrdinalIgnoreCase);
        static Dictionary<string, (int Files, double Bytes)> Sum(IEnumerable<(string Stored, long Size, int Parts)> files) =>
            files.SelectMany(f => f.Stored.Split('|').Select(zip => (Zip: zip, Bytes: (double)f.Size / f.Parts)))
                .GroupBy(f => f.Zip, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => (g.Count(), g.Sum(f => f.Bytes)), StringComparer.OrdinalIgnoreCase);
        foreach (var content in contents)
        {
            var all = Sum(content.Files);
            var needed = Sum(plan.Where(p => p.File.Run == content.Run && p.File.Parts > 0 && (job.Existing != ExistingFiles.Skip || !File.Exists(p.Destination)))
                .Select(p => (p.File.Stored, p.File.State.Size, p.File.Parts)));
            foreach (var (name, size, sha256) in content.Stored)
                if (needed.TryGetValue(name, out var part) && all.TryGetValue(name, out var whole))
                    uses[Path.Combine(folders[content.Run], name)] = new(size, sha256, whole.Files, part.Files, whole.Bytes > 0 ? part.Bytes / whole.Bytes : 0) { NeededBytes = (long)part.Bytes };
        }
        return uses;
    }

    private static void ShowSource(RunProgress progress, string file) => (progress.Directory, progress.File) = (Path.GetDirectoryName(file) ?? "", file);

    // ANCHOR RESTORE_PLAN: where each file goes, ordered so that every ZIP is opened once if possible.
    private static List<(StoredFile File, string Destination)> Plan(RestoreJob job, List<StoredFile> files, RunContext context)
    {
        var plan = new List<(StoredFile File, string Destination)>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool flat = job.Target.Length > 0 && !job.KeepStructure;
        foreach (var file in files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase))
        {
            if (!IsSafe(file.Path)) { context.Warn(L.Text("LogRestoreUnsafe", file.Path)); context.Progress.Skipped++; continue; }
            string path = job.Target.Length == 0 ? file.Path : Path.Combine(job.Target, flat ? Path.GetFileName(file.Path) : BackupEngine.RelativeName(file.Path));
            // Files of the same name from different folders all come back.
            if (flat) path = Numbered(path, p => !used.Add(p));
            plan.Add((file, path));
        }

        // A drive that does not exist here is one message, not one per file.
        foreach (var root in plan.GroupBy(p => Path.GetPathRoot(p.Destination) ?? "", StringComparer.OrdinalIgnoreCase).Where(g => !Directory.Exists(g.Key)).ToList())
        {
            context.Error(L.Text("LogRestoreNoDrive", root.Key, root.Count()));
            context.Progress.Skipped += root.Count();
            plan.RemoveAll(p => (Path.GetPathRoot(p.Destination) ?? "").Equals(root.Key, StringComparison.OrdinalIgnoreCase));
        }
        return plan.OrderBy(p => p.File.Run).ThenBy(p => p.File.Stored.Split('|')[0], StringComparer.OrdinalIgnoreCase).ThenBy(p => p.File.Parts).ToList();
    }

    // Names in a catalog rebuilt from ZIP files are not trusted: nothing may leave the chosen folder.
    private static bool IsSafe(string path) =>
        Path.IsPathFullyQualified(path) && path.LastIndexOf(':') <= 1 && !path.Split('\\', '/').Any(part => part is "." or "..");

    private static string Numbered(string path, Func<string, bool> taken)
    {
        string free = path;
        for (int i = 2; taken(free); i++)
            free = Path.Combine(Path.GetDirectoryName(path)!, $"{Path.GetFileNameWithoutExtension(path)} ({i}){Path.GetExtension(path)}");
        return free;
    }

    private static bool MayWrite(RestoreJob job, StoredFile stored, string destination, RunContext context)
    {
        var present = new FileInfo(destination);
        if (!present.Exists) return true;
        // Replacing a link would destroy it.
        if (present.LinkTarget is not null) { context.Note(L.Text("LogRestoreLink", destination), "LogGroupExisting"); return false; }
        if (job.Existing == ExistingFiles.Overwrite || job.Existing == ExistingFiles.Older && present.LastWriteTimeUtc.Ticks < stored.State.ModifiedTicks - Tolerance) return true;
        context.Note(destination, "LogGroupExisting");
        return false;
    }

    private static bool WriteFile(RestoreJob job, StoredFile stored, string destination, SetReader reader, RunRecord record, RunContext context)
    {
        string part = destination + Unfinished;
        var clock = Stopwatch.StartNew();
        double reading = 0;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        try
        {
            string? problem = null;
            long written = 0;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
            {
                var buffer = new byte[1 << 17];
                for (int i = 0; i < Math.Max(1, stored.Parts) && problem is null; i++)
                {
                    if (i > 0) ShowSource(context.Progress, reader.FileOf(stored, i));
                    double began = clock.Elapsed.TotalSeconds;
                    reader.Prepare(stored, i, context);
                    reading += clock.Elapsed.TotalSeconds - began;
                    Stream? input = null;
                    double first = 0, rest = 0;
                    long before = written;
                    try
                    {
                        while (true)
                        {
                            context.Token.ThrowIfCancellationRequested();
                            int read;
                            bool isFirst = input is null;
                            began = clock.Elapsed.TotalSeconds;
                            // Problems of the backup end this file; problems of the target are thrown to the caller.
                            try { read = (input ??= reader.Open(stored, i)).Read(buffer, 0, buffer.Length); }
                            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { problem = ex.Message; break; }
                            finally
                            {
                                double took = clock.Elapsed.TotalSeconds - began;
                                reading += took;
                                if (isFirst) first = took; else rest += took;
                            }
                            if (read == 0) break;
                            output.Write(buffer, 0, read);
                            hash.AppendData(buffer, 0, read);
                            written += read;
                            context.Progress.Bytes += read;
                            reader.ShowDiagnosis(context);
                        }
                    }
                    finally
                    {
                        input?.Dispose();
                        reader.Measured(first, rest, written - before);
                    }
                }
            }
            if (problem is not null) reader.CheckOnline();
            if (problem is null && stored.Sha256.Length > 0 && !stored.Sha256.Equals(Convert.ToHexString(hash.GetHashAndReset()), StringComparison.OrdinalIgnoreCase))
                problem = L.Text("LogRestoreChecksum");

            if (problem is not null)
            {
                string text = L.Text("LogRestoreDamaged", destination, problem);
                if (job.Damaged && written > 0)
                {
                    string kept = Numbered(destination + DamagedSuffix, File.Exists);
                    File.Move(part, kept);
                    text += " " + L.Text("LogRestoreKept", Path.GetFileName(kept));
                }
                context.Error(text);
                return false;
            }
            File.SetLastWriteTimeUtc(part, new DateTime(stored.State.ModifiedTicks, DateTimeKind.Utc));
            // Without permission to replace, a file that appeared meanwhile makes this fail.
            File.Move(part, destination, overwrite: job.Existing != ExistingFiles.Skip);
            record.WrittenBytes += written;
            context.Progress.Files++;
            reader.Wrote(clock.Elapsed.TotalSeconds - reading, written);
            return true;
        }
        finally
        {
            try { File.Delete(part); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Opens stored files; the last ZIP stays open because the next file is mostly in it too.</summary>
    private sealed class SetReader(Dictionary<long, string> folders, Dictionary<string, ZipUse> uses, RestoreDiagnosis diagnosis, StagingArea? staging) : IDisposable
    {
        private const int WorthSample = 10;
        private string _name = "", _local = "";
        private ZipArchive? _zip;
        private ZipUse? _use;
        private long _shown;

        /// <summary>Closes the last ZIP and brings the next one here if that pays off.</summary>
        public void Prepare(StoredFile file, int part, RunContext context)
        {
            string name = FileOf(file, part);
            if (file.Parts == 0 || name == _name) return;
            Close();
            (_name, _local) = (name, name);
            if (staging is null || !uses.TryGetValue(name, out _use)) return;
            diagnosis.Use(_use);
            context.Progress.Diagnosis = diagnosis.Show(_use);
            _local = staging.Fetch(name, _use, _use.NeededBytes) ?? name;
            if (!_use.Staged && !diagnosis.KnowsSpeed && _use.Needed >= WorthSample) staging.Sample(name);
        }

        public void Measured(double first, double rest, long bytes)
        {
            if (_use is { Staged: true }) diagnosis.Unpacked(first + rest);
            else diagnosis.Direct(_use, first, rest, bytes);
        }

        public void Wrote(double seconds, long bytes) => diagnosis.Written(seconds, bytes);

        public void ShowDiagnosis(RunContext context)
        {
            if (context.Progress.Diagnosis is not null && Environment.TickCount64 - _shown < 500) return;
            _shown = Environment.TickCount64;
            context.Progress.Diagnosis = diagnosis.Show(_use);
        }

        /// <summary>The ZIP or file of the backup that holds this part.</summary>
        public string FileOf(StoredFile file, int part) =>
            Path.Combine(folders[file.Run], file.Parts == 0 ? file.Stored : file.Stored.Split('|')[part]);

        public Stream Open(StoredFile file, int part)
        {
            if (file.Parts == 0) return new FileStream(FileOf(file, part), FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
            _zip ??= ZipFile.OpenRead(_local);
            string entry = file.Parts == 1 ? file.Entry : $"{file.Entry}.{part + 1:000}";
            return (_zip.GetEntry(entry) ?? throw new InvalidDataException(L.Text("LogRestoreNoEntry", Path.GetFileName(_name)))).Open();
        }

        // A drive that went away is one message instead of one per file.
        public void CheckOnline()
        {
            if (folders.Values.All(f => !Directory.Exists(f))) throw new IOException(L.Text("LogStorageOffline", folders.Values.First()));
        }

        private void Close()
        {
            _zip?.Dispose();
            _zip = null;
            _use = null;
            staging?.Release();
        }

        public void Dispose() => Close();
    }
}
