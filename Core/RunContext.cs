namespace C2ZipZip.Core;

public enum MessageKind { Note, Warning, Error }
/// <summary>Group: language key of the fold-out heading in the log; null stands on its own.</summary>
public sealed record RunMessage(MessageKind Kind, string Text, string? Group = null, string? Path = null, bool Locked = false);

/// <summary>Live values of a run. Written by the worker thread, read by the window on a timer.</summary>
public sealed class RunProgress
{
    public string Operation { get; set; } = "";
    /// <summary>Folder being read: of the current file, or the one just scanned.</summary>
    public string Directory { get; set; } = "";
    /// <summary>File being read; when restoring, the ZIP or file in the backup.</summary>
    public string File { get; set; } = "";
    /// <summary>Folder of the whole run.</summary>
    public string Target { get; set; } = "";
    /// <summary>File being written, a ZIP under its final name.</summary>
    public string TargetFile { get; set; } = "";
    /// <summary>Size of the ZIP so far.</summary>
    public long TargetBytes { get; set; }
    /// <summary>Largest size of a ZIP; null if no ZIP is written.</summary>
    public long? TargetMaxBytes { get; set; }
    /// <summary>Only for a restore; replaced as a whole while it runs.</summary>
    public DiagnosisView? Diagnosis { get; set; }
    public long Directories { get; set; }
    public long Files { get; set; }
    public long Skipped { get; set; }
    public long Errors { get; set; }
    public long Bytes { get; set; }
    public long? TotalFiles { get; set; }
    /// <summary>Everything this set will hold, with what was taken over.</summary>
    public long? TotalBytes { get; set; }
    /// <summary>Taken over from a run that broke off; not part of Bytes.</summary>
    public long KeptBytes { get; set; }
    /// <summary>What a mirror run wrote. Null otherwise: then everything in the run folder belongs to the run.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<(string File, long Size)>? Written { get; set; }
}

public sealed class RunContext(CancellationToken token)
{
    private readonly List<RunMessage> _messages = [];

    public CancellationToken Token => token;
    /// <summary>The user chose incremental although more is selected than in the full backup.</summary>
    public bool KeepIncremental { get; set; }
    public RunProgress Progress { get; } = new();
    /// <summary>Where a source file lies in the shadow copy; null without one.</summary>
    public Func<string, string?>? SnapshotPath { get; set; }
    /// <summary>A shadow copy that cannot be read is reported once, not for every file.</summary>
    public bool SnapshotReported { get; set; }
    public IReadOnlyList<RunMessage> Messages => _messages;
    public bool HasWarnings => _messages.Any(m => m.Kind != MessageKind.Note);

    public void Note(string text, string? group = null) => _messages.Add(new(MessageKind.Note, text, group));
    public void Warn(string text, string? group = null) => _messages.Add(new(MessageKind.Warning, text, group));
    public void Error(string text) { _messages.Add(new(MessageKind.Error, text)); Progress.Errors++; }
    /// <summary>Forgets what a broken-off attempt reported, because the next one reports it again.</summary>
    public (int Messages, long Skipped, long Errors) Mark() => (_messages.Count, Progress.Skipped, Progress.Errors);
    public void Rewind((int Messages, long Skipped, long Errors) mark)
    {
        _messages.RemoveRange(mark.Messages, _messages.Count - mark.Messages);
        (Progress.Skipped, Progress.Errors, Progress.Directories) = (mark.Skipped, mark.Errors, 0);
    }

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

    /// <summary>A selected source does not exist. False if the user ignores that.</summary>
    public bool Missing(string path) => Problem(L.Text("LogSourceMissing", path), null, path, true, false);

    private bool Problem(string text, string? group, string path, bool isFolder, bool locked)
    {
        bool ignored = Job is not null && Selection.IsIgnored(Job, path, isFolder, locked);
        if (ignored) Note(text, "LogGroupIgnored");
        else _messages.Add(new(MessageKind.Warning, text, group, path, locked));
        return !ignored;
    }
}
