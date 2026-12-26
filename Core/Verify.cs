using System.Security.Cryptography;

namespace C2ZipZip.Core;

/// <summary>A verify job: checks what the backup job has written. AfterBackup runs it by itself.</summary>
public sealed class VerifyJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public Guid JobId { get; set; }
    public bool AfterBackup { get; set; } = true;
    public VerifyLevels Full { get; set; } = new();
    public VerifyLevels Incremental { get; set; } = new();
    public VerifyLevels Levels(RunType type) => type == RunType.Full ? Full : Incremental;
    /// <summary>For folders and drives. Jobs saved before there was a choice compare checksums.</summary>
    public DiskCheck Disk { get; set; } = DiskCheck.Checksums;
}

// ANCHOR DISK_CHECK: Quick looks at presence, size and the directory of each ZIP; Checksums reads everything.
// After a backup only what is new is checked, by hand the newest full backup and its incrementals, always with checksums.
public enum DiskCheck { Checksums, Quick }

public enum DownloadMode { Off, Sample, All }

// ANCHOR VERIFY_LEVELS: what is compared in the cloud, per job type.
public sealed class VerifyLevels
{
    public bool Hash { get; set; } = true;
    public bool Cache { get; set; } = true;
    public DownloadMode Download { get; set; }
    public bool Any => Hash || Cache || Download != DownloadMode.Off;
}

public enum VerifyStatus { Never, Pending, Running, Passed, Unchecked, Failed }

public sealed class VerifyState
{
    public Guid VerifyId { get; set; }
    public VerifyStatus Status { get; set; }
    public DateTime? At { get; set; }
    /// <summary>The history entry of the open check; retries update it.</summary>
    public Guid? RecordId { get; set; }
    /// <summary>The backup run this check speaks for.</summary>
    public Guid? RunId { get; set; }
    /// <summary>The upload of that run was confirmed, so its fingerprints may be taken over.</summary>
    public bool Trusted { get; set; }
    public DateTime? NextTry { get; set; }
    public int Attempts { get; set; }
    /// <summary>Asked for by hand, so not only the new backups are checked. Folders and drives only.</summary>
    public bool Manual { get; set; }
    /// <summary>Start times of the backups on a folder or drive that still have to be checked.</summary>
    public List<DateTime> Open { get; set; } = [];
    /// <summary>Those found broken; checked again each time, so that a later good backup does not hide them.</summary>
    public List<DateTime> Broken { get; set; } = [];

    /// <summary>Takes over what a check found out about the backups it covered.</summary>
    /// <param name="chain">The newest chain; older backups are no longer followed.</param>
    public void Settle(IReadOnlyCollection<DateTime> covered, IReadOnlyCollection<DateTime> chain, IReadOnlyCollection<VerifyLine> lines, bool canceled)
    {
        foreach (var run in covered)
        {
            var results = lines.Where(l => l.Item.Run == run).Select(l => l.Result).ToList();
            bool broken = results.Any(r => r >= FileResult.Missing), complete = !canceled && !results.Contains(FileResult.NotChecked);
            if (broken && !Broken.Contains(run)) Broken.Add(run);
            if (!broken && complete) Broken.Remove(run);
            if (broken || complete || canceled) Open.Remove(run);
        }
        if (chain.Count == 0) return;
        Open.RemoveAll(r => r < chain.Min());
        Broken.RemoveAll(r => !chain.Contains(r));
    }
}

/// <summary>What the cloud stored for a file. Trusted: taken right after the upload or proven by a download.</summary>
public sealed class Fingerprint
{
    public string Type { get; set; } = "";
    public string Hash { get; set; } = "";
    public bool Trusted { get; set; }
    public DateTime? Downloaded { get; set; }
}

public sealed class VerifyData
{
    public List<VerifyState> States { get; set; } = [];
    public Dictionary<string, Fingerprint> Files { get; set; } = [];
}

public sealed class VerifyStore(string? folder = null) : JsonStore<VerifyData>("verify.json", folder);

/// <summary>Answer of rcloneWinLE for one file.</summary>
public sealed record CheckFile(string File, long? Size = null, string? HashType = null, string? Hash = null,
    string? Sha256 = null, string? Error = null, string? Cache = null, string? CacheSha256 = null);
public sealed record CheckReply(CheckFile? File = null, bool Busy = false, bool End = false, string? Error = null);

/// <summary>Folder: relative to the storage root. Name: below the folder, with '/'.</summary>
public sealed record VerifyItem(string Folder, string Name, long Size, string Sha256, DateTime Run, RunType Type = RunType.Full, bool IsZip = false);

/// <summary>What a check of a folder or drive covers, and the newest chain, both by start time.</summary>
public sealed record DiskScope(IReadOnlyList<VerifyItem> Items, IReadOnlyList<DateTime> Runs, IReadOnlyList<DateTime> Chain);

/// <summary>Order matters: from SizeOnly on a file is not verified, from Missing on it is broken.</summary>
public enum FileResult { Proven, Cached, Same, Recorded, Readable, SizeOnly, NotChecked, Missing, SizeWrong, Changed, Corrupt }

/// <summary>The steps say what each chosen level found: Ok, Differs, Noted, NoReference, Gone, Old, Failed; null: not chosen.</summary>
public sealed record VerifyLine(VerifyItem Item, FileResult Result, string? Error = null, Fingerprint? Store = null,
    string? HashStep = null, string? CacheStep = null, string? DownloadStep = null);

public delegate IAsyncEnumerable<CheckReply> CheckCall(string mount, string folder, IReadOnlyList<string> files,
    IReadOnlyList<string> download, IReadOnlyList<string> cache, CancellationToken token);

// ANCHOR VERIFY: green only for a passed check; "could not check" is never green.
public static class Verifier
{
    private const int Batch = 500;

    public static string Key(Guid jobId, VerifyItem item) => $"{jobId}|{item.Folder.Replace('\\', '/')}|{item.Name}";

    public static VerifyStatus Result(IReadOnlyCollection<VerifyLine> lines) =>
        lines.Any(l => l.Result >= FileResult.Missing) ? VerifyStatus.Failed
        : lines.Count == 0 || lines.Any(l => l.Result >= FileResult.SizeOnly) ? VerifyStatus.Unchecked
        : VerifyStatus.Passed;

    /// <summary>The ZIPs, or copied files, of all complete runs on the storage, newest run first.</summary>
    public static IReadOnlyList<VerifyItem> Items(string catalogFile, Guid storageId)
    {
        if (!File.Exists(catalogFile)) return [];
        using var catalog = new Catalog(catalogFile);
        return catalog.Runs().Where(r => r.IsComplete && r.StorageId == storageId).Reverse()
            .SelectMany(r => catalog.Stored(r.Id).Select(f => new VerifyItem(r.Folder, f.Name.Replace('\\', '/'), f.Size, f.Sha256, r.Started, r.Type)))
            .ToList();
    }

    /// <summary>The runs asked for, or by hand the whole newest chain: what it takes to restore the newest state.</summary>
    public static DiskScope Scope(string catalogFile, Guid storageId, bool manual, IReadOnlyCollection<DateTime> wanted)
    {
        if (!File.Exists(catalogFile)) return new([], [], []);
        using var catalog = new Catalog(catalogFile);
        // Newest by start: a mirror keeps its number.
        var chain = catalog.Runs().Where(r => r.IsComplete && r.StorageId == storageId).OrderByDescending(r => r.Started).ToList();
        if (chain.Count > 0) chain = chain.Where(r => r.Chain == chain[0].Chain).ToList();
        var runs = chain.Where(r => manual || wanted.Contains(r.Started)).ToList();
        var items = new List<VerifyItem>();
        foreach (var run in runs)
        {
            var zips = catalog.Zips(run.Id).Select(z => z.Name).ToHashSet();
            items.AddRange(catalog.Stored(run.Id).Select(f => new VerifyItem(run.Folder, f.Name.Replace('\\', '/'), f.Size, f.Sha256, run.Started, run.Type, zips.Contains(f.Name))));
        }
        return new(items, runs.Select(r => r.Started).ToList(), chain.Select(r => r.Started).ToList());
    }

    /// <summary>What to fetch back: all of the types set to "all", and of the sampled types the one downloaded longest ago.</summary>
    public static HashSet<string> Downloads(Guid jobId, IReadOnlyList<VerifyItem> items, IReadOnlyDictionary<string, Fingerprint> known,
        Func<RunType, VerifyLevels> levels) =>
        items.Where(i => levels(i.Type).Download == DownloadMode.All)
            .Concat(items.Where(i => levels(i.Type).Download == DownloadMode.Sample)
                .OrderBy(i => known.GetValueOrDefault(Key(jobId, i))?.Downloaded ?? DateTime.MinValue).ThenByDescending(i => i.Run).Take(1))
            .Select(i => Key(jobId, i)).ToHashSet();

    public static VerifyLine Judge(VerifyItem item, CheckFile file, Fingerprint? known, bool download, bool trusted, DateTime now,
        bool hash = true, bool cache = false)
    {
        if (file.Error == "missing") return new(item, FileResult.Missing);
        if (file.Size is { } size && size != item.Size) return new(item, FileResult.SizeWrong, $"{size} / {item.Size}");
        bool hashed = file is { Hash.Length: > 0, HashType.Length: > 0 };
        bool comparable = hashed && known is { Hash.Length: > 0 } && known.Type == file.HashType;
        bool Written(string? sha) => item.Sha256.Equals(sha, StringComparison.OrdinalIgnoreCase);
        Fingerprint Print(bool sure, DateTime? downloaded) => new() { Type = file.HashType!, Hash = file.Hash!, Trusted = sure, Downloaded = downloaded };

        string? hashStep = !hash ? null : comparable && known!.Hash != file.Hash ? "Differs"
            : comparable && known!.Trusted ? "Ok" : hashed && trusted ? "Noted" : "NoReference";
        // "match" says cache and cloud are equal; the cache itself must also be what was written.
        string? cacheStep = !cache ? null : file.Cache switch
        {
            "match" => Written(file.CacheSha256) ? "Ok" : "Differs",
            "differs" => "Differs",
            "none" => "Gone",
            null => "Old",
            _ => "Failed",
        };
        string? downloadStep = !download && file.Sha256 is null ? null : file.Sha256 is null ? "Failed" : Written(file.Sha256) ? "Ok" : "Differs";
        VerifyLine Line(FileResult result, string? error = null, Fingerprint? store = null) =>
            new(item, result, error, store, hashStep, cacheStep, downloadStep);

        if (downloadStep == "Differs" || cacheStep == "Differs") return Line(FileResult.Corrupt);
        if (downloadStep == "Ok")
            return Line(FileResult.Proven, store: hashed ? Print(true, now) : new() { Trusted = false, Downloaded = now });
        if (cacheStep == "Ok") return Line(FileResult.Cached, store: hashed ? Print(true, known?.Downloaded) : null);
        if (hashStep == "Differs") return Line(FileResult.Changed);
        if (file.Error is not null || downloadStep == "Failed" || cacheStep == "Failed")
            return Line(FileResult.NotChecked, file.Error ?? (downloadStep == "Failed" ? "download" : "cache"));
        if (!hashed || file.Size is null) return Line(FileResult.SizeOnly);
        // A chosen level that this rcloneWinLE cannot do is not passed.
        if (cacheStep == "Old") return Line(FileResult.SizeOnly, "needsUpdate");
        if (hashStep == "Ok") return Line(FileResult.Same);
        if (trusted && !comparable) return Line(hash ? FileResult.Recorded : FileResult.SizeOnly, store: Print(true, known?.Downloaded));
        if (hashStep == "Noted") return Line(FileResult.Recorded, store: Print(true, known?.Downloaded));
        return Line(FileResult.SizeOnly, store: comparable ? null : Print(false, known?.Downloaded));
    }

    /// <summary>A folder target, see DISK_CHECK.</summary>
    public static async Task LocalAsync(string root, IReadOnlyList<VerifyItem> items, DiskCheck check, Action<VerifyLine> report, CancellationToken token)
    {
        foreach (var item in items)
        {
            token.ThrowIfCancellationRequested();
            string path = Path.Combine(root, item.Folder, item.Name.Replace('/', '\\'));
            try
            {
                if (!Directory.Exists(root)) report(new(item, FileResult.NotChecked, "offline"));
                else if (!File.Exists(path)) report(new(item, FileResult.Missing));
                else if (new FileInfo(path).Length is var size && size != item.Size) report(new(item, FileResult.SizeWrong, $"{size} / {item.Size}"));
                else if (check == DiskCheck.Quick) report(new(item, !item.IsZip || HasDirectory(path) ? FileResult.Readable : FileResult.Corrupt));
                else report(new(item, (await HashAsync(path, token).ConfigureAwait(false)) == item.Sha256 ? FileResult.Proven : FileResult.Corrupt));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { report(new(item, FileResult.NotChecked, ex.Message)); }
        }
    }

    private static bool HasDirectory(string zip)
    {
        try
        {
            using var archive = System.IO.Compression.ZipFile.OpenRead(zip);
            return archive.Entries.Count > 0;
        }
        catch (InvalidDataException) { return false; }
    }

    public static async Task<string> HashAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false)).ToLowerInvariant();
    }

    /// <summary>A cloud target: rcloneWinLE asks the storage itself, past its cache.</summary>
    public static async Task CloudAsync(Guid jobId, string root, IReadOnlyList<VerifyItem> items, CheckCall call,
        IReadOnlyDictionary<string, Fingerprint> known, IReadOnlySet<string> download, Func<RunType, VerifyLevels> levels, Func<VerifyItem, bool> trusted,
        Action<VerifyLine> report, CancellationToken token)
    {
        string drive = Path.GetPathRoot(root) ?? "";
        foreach (var folder in items.GroupBy(i => i.Folder))
            foreach (var batch in folder.Chunk(Batch))
            {
                var open = batch.ToDictionary(i => i.Name, StringComparer.OrdinalIgnoreCase);
                string? problem = null;
                try
                {
                    string below = Path.Combine(root, folder.Key)[drive.Length..].Replace('\\', '/').Trim('/');
                    var wanted = batch.Where(i => download.Contains(Key(jobId, i))).Select(i => i.Name).ToList();
                    var cached = batch.Where(i => levels(i.Type).Cache).Select(i => i.Name).ToList();
                    await foreach (var reply in call(drive.TrimEnd('\\'), below, batch.Select(i => i.Name).ToList(), wanted, cached, token).ConfigureAwait(false))
                    {
                        if (reply.Error is not null) problem = reply.Error;
                        if (reply.File is not { } file || !open.Remove(file.File, out var item)) continue;
                        string key = Key(jobId, item);
                        var level = levels(item.Type);
                        report(Judge(item, file, known.GetValueOrDefault(key), download.Contains(key), trusted(item), DateTime.Now, level.Hash, level.Cache));
                    }
                }
                catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or System.Text.Json.JsonException
                    or OperationCanceledException && !token.IsCancellationRequested)
                {
                    problem = "unreachable";
                }
                // What was not answered is not checked.
                foreach (var item in open.Values) report(new(item, FileResult.NotChecked, problem ?? "unreachable"));
            }
    }
}
