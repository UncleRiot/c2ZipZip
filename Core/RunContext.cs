namespace C2ZipZip.Core;

public enum MessageKind { Note, Warning, Error }
/// <summary>Group: language key of the fold-out heading in the log; null stands on its own.</summary>
public sealed record RunMessage(MessageKind Kind, string Text, string? Group = null, string? Path = null, bool Locked = false);

/// <summary>Live values of a run. Written by the worker thread, read by the window on a timer.</summary>
public sealed class RunProgress
{
    public string Operation { get; set; } = "";
    public string Directory { get; set; } = "";
    public string File { get; set; } = "";
    public string Target { get; set; } = "";
    public long Directories { get; set; }
    public long Files { get; set; }
    public long Skipped { get; set; }
    public long Errors { get; set; }
    public long Bytes { get; set; }
    public long? TotalFiles { get; set; }
    public long? TotalBytes { get; set; }
}

public sealed class RunContext(CancellationToken token)
{
    private readonly List<RunMessage> _messages = [];

    public CancellationToken Token => token;
    /// <summary>The user chose incremental although more is selected than in the full backup.</summary>
    public bool KeepIncremental { get; set; }
    public RunProgress Progress { get; } = new();
    public IReadOnlyList<RunMessage> Messages => _messages;
    public bool HasWarnings => _messages.Any(m => m.Kind != MessageKind.Note);

    public void Note(string text, string? group = null) => _messages.Add(new(MessageKind.Note, text, group));
    public void Warn(string text, string? group = null) => _messages.Add(new(MessageKind.Warning, text, group));
    public void Error(string text) { _messages.Add(new(MessageKind.Error, text)); Progress.Errors++; }
    /// <summary>The job of this run; its ignore rules decide what counts as a warning.</summary>
    public JobDefinition? Job { get; set; }

    /// <summary>A file or folder was left out.</summary>
    public void Skip(string key, string path, Exception error, bool isFolder = false)
    {
        // Sharing or lock violation: another program holds the file.
        bool locked = error is IOException && (error.HResult & 0xFFFF) is 32 or 33;
        Problem(L.Text(key, path, error.Message), "LogGroupSkipped", path, isFolder, locked);
        Progress.Skipped++;
    }

    public void Changed(string path) => Problem(L.Text("LogFileChanged", path), "LogGroupChanged", path, false, false);

    private void Problem(string text, string group, string path, bool isFolder, bool locked)
    {
        if (Job is not null && Selection.IsIgnored(Job, path, isFolder, locked)) Note(text, "LogGroupIgnored");
        else _messages.Add(new(MessageKind.Warning, text, group, path, locked));
    }
}
