using System.IO.Pipes;
using System.Text.Json;

namespace C2ZipZip.Core;

public sealed record FeedUpload(string Path, string Phase, int? Percent);
/// <summary>An upload rclone has finished (Ok) or failed, with the time from its log.</summary>
public sealed record FeedDone(string Path, DateTimeOffset At, bool Ok);
public sealed record FeedDrive(string Mount, string Name, string State, bool Connected, bool Known, string CacheMode,
    IReadOnlyList<FeedUpload> Uploads, bool Truncated, long? BytesPerSecond, bool Verifies = false,
    IReadOnlyList<FeedDone>? Done = null);
public sealed record FeedMessage(int Version, string App, IReadOnlyList<FeedDrive> Drives);

/// <summary>Order of the tray icon of rcloneWinLE. None: nothing to show or nothing known.</summary>
public enum SyncState { None, Mounting, Error, Upload, Download, Idle }

/// <summary>What is still open below one storage folder.</summary>
public sealed record StorageSync(SyncState State, int Open, int Failed, long? BytesPerSecond, int? Percent, bool NoResume,
    int Verifying = 0, int Missing = 0, string MissingNames = "", bool Verifies = false)
{
    public static readonly StorageSync Unknown = new(SyncState.None, 0, 0, null, null, false);
    public bool IsKnown => this != Unknown;

    // ANCHOR STORAGE_SYNC: a check mark only if the drive answers and nothing below the storage is left.
    public static StorageSync Of(FeedMessage? message, string storagePath)
    {
        string? root = Path.GetPathRoot(storagePath);
        if (message is null || root is not { Length: >= 2 } || root[1] != ':') return Unknown;
        var drive = message.Drives.FirstOrDefault(d => d.Mount.Equals(root[..2], StringComparison.OrdinalIgnoreCase));
        if (drive is null) return Unknown;
        string prefix = storagePath[root.Length..].Replace('\\', '/').Trim('/');
        var mine = drive.Uploads.Where(u => prefix.Length == 0 || u.Path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase)).ToList();
        int failed = mine.Count(u => u.Phase == "failed");
        var missing = mine.Where(u => u.Phase == "missing").ToList();
        int verifying = mine.Count(u => u.Phase == "verify");
        var active = mine.Where(u => u.Phase == "active" && u.Percent is not null).ToList();
        var state = drive.State == "mounting" ? SyncState.Mounting
            : drive.State == "error" || failed > 0 || missing.Count > 0 ? SyncState.Error
            : mine.Count > 0 || drive.Truncated ? SyncState.Upload
            : drive.State == "download" ? SyncState.Download
            : drive.Known ? SyncState.Idle
            : SyncState.None;
        int open = mine.Count - failed - missing.Count - verifying;
        return new(state, open, failed, open > 0 ? drive.BytesPerSecond : null,
            active.Count == 1 ? active[0].Percent : null, drive.CacheMode == "Off",
            verifying, missing.Count, string.Join(", ", missing.Take(5).Select(u => u.Path.Split('/').Last())), drive.Verifies);
    }
}

// ANCHOR RCLONE_FEED: listens to the status pipe of rcloneWinLE; only reads.
public sealed class RcloneFeed(string name = RcloneFeed.PipeName) : IDisposable
{
    public const string PipeName = "rcloneWinLE.status";
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private CancellationTokenSource? _stop;
    private volatile Received? _last;

    private sealed record Received(FeedMessage Message, long Ticks);

    /// <summary>The latest status; null if not connected or silent for too long.</summary>
    public FeedMessage? Latest => _last is { } last && Environment.TickCount64 - last.Ticks < Stale.TotalMilliseconds ? last.Message : null;

    public bool Enabled
    {
        get => _stop is not null;
        set
        {
            if (value == Enabled) return;
            if (value)
            {
                var stop = _stop = new CancellationTokenSource();
                _ = Task.Run(() => ListenAsync(stop.Token));
            }
            else
            {
                _stop!.Cancel();
                _stop = null;
                _last = null;
            }
        }
    }

    public static FeedMessage? Parse(string line)
    {
        try { return JsonSerializer.Deserialize<FeedMessage>(line, Json) is { Version: 1, Drives: not null } message ? message : null; }
        catch (JsonException) { return null; }
    }

    private async Task ListenAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", name, PipeDirection.In, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.ConnectAsync(2000, token).ConfigureAwait(false);
                using var reader = new StreamReader(pipe);
                while (await reader.ReadLineAsync(token).ConfigureAwait(false) is { } line)
                    if (Parse(line) is { } message && !token.IsCancellationRequested) _last = new(message, Environment.TickCount64);
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException) { }
            if (!token.IsCancellationRequested) _last = null;
            try { await Task.Delay(TimeSpan.FromSeconds(3), token).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
    }

    public void Dispose() => Enabled = false;
}
