using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;

namespace C2ZipZip.Core;

/// <summary>How a restore from the cloud works. Percent: from which share of its content on a ZIP is downloaded as a whole.</summary>
public sealed record StagingOptions(bool On, int Percent, string Folder)
{
    public const int DefaultPercent = 25;
}

/// <summary>One ZIP in the cloud and what a restore needs of it. Shares from 0 to 1.</summary>
public sealed class ZipUse(long size, string sha256, int files, int needed, double byteShare)
{
    public long Size => size;
    public string Sha256 => sha256;
    public int Files => files;
    public int Needed => needed;
    public double ByteShare => byteShare;
    /// <summary>Many small files count as much as a few big ones.</summary>
    public double Percent => 100 * Math.Max(byteShare, files > 0 ? (double)needed / files : 0);
    /// <summary>A single file is read in one go anyway.</summary>
    public bool WantsStaging(int percent) => needed > 1 && size > 0 && Percent >= percent;

    public long NeededBytes { get; init; }
    public bool Staged { get; set; }
    public bool Loading { get; set; }
    public bool NoSpace { get; set; }
    public bool Used { get; set; }
    /// <summary>Time spent on the cloud for this ZIP.</summary>
    public double Seconds { get; set; }
}

/// <summary>What the live window and the log show. Advice: the user can change something.</summary>
public sealed record DiagnosisView(string Staging, string Bottleneck, bool Advice, string Times, string Indicator);

// ANCHOR RESTORE_DIAGNOSIS: measures where the time goes and compares the threshold with others.
// Direct reading costs one request per file, staging the whole ZIP. Used by the worker only; Show() returns a finished copy.
public sealed class RestoreDiagnosis(StagingOptions? options)
{
    private const double Shortest = 5, Clear = 0.6, WorthIt = 0.1;
    private readonly List<ZipUse> _zips = [];
    private double _load, _wait, _read, _unpack, _write;
    private double _firstSeconds, _streamSeconds;
    private int _firsts, _waits;
    private long _streamBytes, _readBytes, _writeBytes;

    /// <summary>Null for folders and drives.</summary>
    public StagingOptions? Options => options;
    public bool KnowsSpeed => Speed is not null;
    /// <summary>How many ZIPs the restore will open.</summary>
    public int Planned { get; init; }

    /// <summary>A long read from the cloud: a whole ZIP, or a short sample of one.</summary>
    public void Loaded(ZipUse? zip, double seconds, double first, long bytes)
    {
        _load += seconds;
        _firstSeconds += first;
        _firsts++;
        _streamSeconds += seconds - first;
        _streamBytes += bytes;
        if (zip is not null) zip.Seconds += seconds;
    }

    /// <summary>A file from the storage. First: until the first bytes were there.</summary>
    public void Direct(ZipUse? zip, double first, double rest, long bytes)
    {
        _readBytes += bytes;
        if (options is null) { _read += first + rest; return; }
        _wait += first;
        _waits++;
        _read += rest;
        if (zip is not null) zip.Seconds += first + rest;
    }

    public void Unpacked(double seconds) => _unpack += seconds;
    public void Written(double seconds, long bytes) { _write += seconds; _writeBytes += bytes; }
    public void Use(ZipUse zip) { if (!zip.Used) { zip.Used = true; _zips.Add(zip); } }

    private double? Speed => _streamBytes >= 1 << 18 && _streamSeconds > 0.001 ? _streamBytes / _streamSeconds : null;
    private double? Request => _waits >= 3 ? _wait / _waits : _firsts > 0 ? _firstSeconds / _firsts : null;
    private double Total => _load + _wait + _read + _unpack + _write;

    // Measured if the ZIP was read this way, otherwise estimated. The one being read is at least what is to be expected.
    private static double Cost(ZipUse zip, bool staged, double speed, double request, ZipUse? current)
    {
        if (staged) return zip.Staged ? zip.Seconds : request + zip.Size / speed;
        double expected = zip.Needed * request + zip.ByteShare * zip.Size / speed;
        return zip.Staged ? expected : zip == current ? Math.Max(zip.Seconds, expected) : zip.Seconds;
    }

    /// <summary>The threshold that fits best and the seconds it would have saved; null if not known yet.</summary>
    /// <param name="current">The ZIP still being read.</param>
    public (int Percent, double Saving)? Best(ZipUse? current = null)
    {
        var zips = _zips.Where(z => !z.Loading).ToList();
        if (options is null || zips.Count == 0 || Speed is not { } speed || Request is not { } request) return null;
        var costs = Enumerable.Range(1, 20).Select(i => i * 5).Append(options.Percent).Distinct()
            .Select(p => (Percent: p, Cost: zips.Sum(z => Cost(z, z.WantsStaging(p), speed, request, current)))).ToList();
        double least = costs.Min(c => c.Cost);
        // Several thresholds often treat these ZIPs the same; the nearest changes least.
        var best = costs.Where(c => c.Cost <= least * 1.02 + 0.01).MinBy(c => Math.Abs(c.Percent - options.Percent));
        return (best.Percent, Math.Max(0, zips.Sum(z => Cost(z, z.Staged, speed, request, current)) - best.Cost));
    }

    private static string Rate(double bytes, double seconds) => Format.Size((long)(bytes / Math.Max(seconds, 0.001)));

    public DiagnosisView Show(ZipUse? current = null, bool finished = false)
    {
        var best = Best(current);
        bool measured = Total >= Shortest;
        bool worthIt = measured && best is { } b && b.Saving > WorthIt * Total && b.Saving > 3;
        bool noSpace = _zips.Any(z => z.NoSpace);

        (string Text, bool Advice) Bottleneck()
        {
            if (!measured) return (L.Text(finished ? "DiagTooShort" : "DiagMeasuring"), false);
            if (worthIt)
            {
                if (noSpace) return (L.Text("DiagNoSpace"), true);
                if (!options!.On) return (L.Text("DiagSwitchOn", best!.Value.Percent), true);
                if (best!.Value.Percent != options.Percent)
                    return (L.Text(best.Value.Percent < options.Percent ? "DiagLower" : "DiagRaise", best.Value.Percent), true);
            }
            var parts = new[]
            {
                (Time: _load, Text: L.Text("DiagDownload", Rate(_streamBytes, _streamSeconds))),
                (Time: _wait, Text: L.Text("DiagRequests", (1000 * _wait / Math.Max(1, _waits)).ToString("0"))),
                (Time: _read, Text: L.Text("DiagRead", Rate(_readBytes, _wait + _read))),
                (Time: _unpack, Text: L.Text("DiagUnpack")),
                (Time: _write, Text: L.Text("DiagWrite", Rate(_writeBytes, _write))),
            };
            var most = parts.MaxBy(p => p.Time);
            return (most.Time >= Clear * Total ? most.Text : L.Text("DiagNone"), false);
        }

        string staging = options is null ? L.Text("DiagNoCloud") : !options.On ? L.Text("DiagOff")
            : _zips.Count == 0 ? L.Text("DiagNoZips")
            : L.Text(measured && best is not null && !worthIt ? "DiagStagedFits" : "DiagStaged", _zips.Count(z => z.Staged), finished ? _zips.Count : Math.Max(Planned, _zips.Count), options.Percent);
        var (text, advice) = Bottleneck();
        return new(staging, text, advice, Times(), Indicator(best));
    }

    private string Times() => Total <= 0 ? "" : string.Join(" · ", new[] { ("DiagPartDownload", _load), ("DiagPartRequests", _wait), ("DiagPartRead", _read), ("DiagPartUnpack", _unpack), ("DiagPartWrite", _write) }
        .Where(p => p.Item2 >= 0.005 * Total).Select(p => $"{L.Text(p.Item1)} {100 * p.Item2 / Total:0} %"));

    // ANCHOR RESTORE_INDICATOR: one line to pass on; the same in every language, explained in the wiki.
    // R1 = format, S = threshold>best, Z = ZIPs downloaded+direct, G = MB and files per ZIP, N = needed percent (least-most),
    // V = MB/s, L = ms per request, T = seconds download-requests-read-unpack-write, X = seconds the best threshold would save.
    private string Indicator((int Percent, double Saving)? best)
    {
        string N(double? value, string format = "0") => value?.ToString(format, CultureInfo.InvariantCulture) ?? "?";
        string s = options is null ? "local" : (options.On ? N(options.Percent) : "off") + ">" + N(best?.Percent);
        string zips = _zips.Count == 0 ? "" : $" G{N(_zips.Average(z => z.Size) / (1 << 20))}/{N(_zips.Average(z => z.Files))} N{N(_zips.Min(z => z.Percent))}-{N(_zips.Max(z => z.Percent))}";
        string cloud = options is null ? "" : $" Z{_zips.Count(z => z.Staged)}+{_zips.Count(z => !z.Staged && !z.Loading)}{zips} V{N(Speed / (1 << 20), "0.#")} L{N(1000 * Request)}";
        return $"R1 S{s}{cloud} T{N(_load)}-{N(_wait)}-{N(_read)}-{N(_unpack)}-{N(_write)}" + (options is null ? "" : $" X{N(best?.Saving)}");
    }
}

// ANCHOR RESTORE_STAGING: one ZIP at a time is copied from the cloud into the staging folder and removed after use.
internal sealed class StagingArea(StagingOptions options, RunContext context, RestoreDiagnosis diagnosis) : IDisposable
{
    private const string Suffix = ".c2zz-stage";
    private const int SampleBytes = 16 << 20;
    private string _file = "";
    private bool _spaceNoted;

    /// <summary>Left over after a crash.</summary>
    public static void Clean(string folder)
    {
        try { if (Directory.Exists(folder)) foreach (string old in Directory.GetFiles(folder, "*" + Suffix)) File.Delete(old); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The local copy, or null if the ZIP is to be read where it is.</summary>
    public string? Fetch(string source, ZipUse zip, long needed)
    {
        if (!options.On || !zip.WantsStaging(options.Percent)) return null;
        if (!HasSpace(zip.Size + needed))
        {
            zip.NoSpace = true;
            if (!_spaceNoted) context.Note(L.Text("LogStagingNoSpace", options.Folder));
            _spaceNoted = true;
            return null;
        }
        var progress = context.Progress;
        var (operation, target) = (progress.Operation, progress.TargetFile);
        string name = Path.GetFileName(source);
        try
        {
            Directory.CreateDirectory(options.Folder);
            _file = Path.Combine(options.Folder, name + Suffix);
            zip.Loading = true;
            progress.Diagnosis = diagnosis.Show(zip);
            progress.Operation = L.Text("OperationStaging");
            progress.TargetBytes = 0;
            progress.TargetFile = Path.Combine(options.Folder, name);
            progress.TargetMaxBytes = zip.Size;
            string hash = Copy(source, zip);
            if (zip.Sha256.Length > 0 && !hash.Equals(zip.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(L.Text("LogRestoreChecksum"));
            zip.Staged = true;
            return _file;
        }
        // Reading it directly still brings back whatever is intact.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            context.Note(L.Text("LogStagingFailed", name, ex.Message));
            Release();
            return null;
        }
        finally { zip.Loading = false; (progress.Operation, progress.TargetFile, progress.TargetMaxBytes) = (operation, target, null); }
    }

    private string Copy(string source, ZipUse zip)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var clock = Stopwatch.StartNew();
        double first = 0;
        long bytes = 0;
        try
        {
            using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 0, FileOptions.SequentialScan);
            using var output = new FileStream(_file, FileMode.Create, FileAccess.Write, FileShare.None, 0);
            var buffer = new byte[1 << 20];
            while (true)
            {
                context.Token.ThrowIfCancellationRequested();
                int read = input.Read(buffer, 0, buffer.Length);
                if (bytes == 0) first = clock.Elapsed.TotalSeconds;
                if (read == 0) break;
                output.Write(buffer, 0, read);
                hash.AppendData(buffer, 0, read);
                context.Progress.TargetBytes = bytes += read;
            }
        }
        finally { diagnosis.Loaded(zip, clock.Elapsed.TotalSeconds, first, bytes); }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>Without a download the speed is unknown: a short read, two seconds at most, makes the threshold comparable.</summary>
    public void Sample(string source)
    {
        var clock = Stopwatch.StartNew();
        double first = 0;
        long bytes = 0;
        try
        {
            using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 0, FileOptions.SequentialScan);
            var buffer = new byte[1 << 18];
            while (bytes < SampleBytes && clock.Elapsed.TotalSeconds < 2)
            {
                context.Token.ThrowIfCancellationRequested();
                int read = input.Read(buffer, 0, buffer.Length);
                if (bytes == 0) first = clock.Elapsed.TotalSeconds;
                if (read == 0) break;
                bytes += read;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; } // reported by the restore itself
        diagnosis.Loaded(null, clock.Elapsed.TotalSeconds, first, bytes);
    }

    // The restored files may go to the same drive.
    private bool HasSpace(long bytes)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(options.Folder))!).AvailableFreeSpace > bytes + (100L << 20); }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { return true; }
    }

    public void Release()
    {
        if (_file.Length == 0) return;
        try { File.Delete(_file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _file = "";
    }

    public void Dispose() => Release();
}
