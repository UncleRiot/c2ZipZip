namespace C2ZipZip.Core;

internal sealed record SourceFile(string Path, long Size, DateTime ModifiedUtc)
{
    public FileState State => new(Size, ModifiedUtc.Ticks);
}

// ANCHOR SOURCE_SCAN: walks exactly what the selection rules say. Links are never followed.
internal sealed class SourceScanner(IReadOnlyCollection<SelectionRule> rules, string targetFolder, RunContext run)
{
    /// <summary>Folders that could not be read; nothing below them may count as deleted.</summary>
    public List<string> Unreadable { get; } = [];
    /// <summary>A selected source is completely missing: a warning, but older backups may hold its last copy.</summary>
    public bool SourceMissing { get; private set; }

    private bool HasIncludeBelow(string path) =>
        rules.Any(r => r.Kind == RuleKind.Include && !Selection.IsPattern(r.Path) && Selection.IsBelow(r.Path, path));

    public IEnumerable<SourceFile> Files()
    {
        foreach (string start in Selection.Sources(rules))
        {
            if (Directory.Exists(start))
            {
                foreach (var file in Walk(new DirectoryInfo(start))) yield return file;
            }
            else if (File.Exists(start))
            {
                if (Selection.IsIncluded(rules, start)) yield return Describe(new FileInfo(start));
            }
            else
            {
                Unreadable.Add(start);
                if (run.Missing(start)) SourceMissing = true;
            }
        }
    }

    private static SourceFile Describe(FileInfo file) => new(file.FullName, file.Length, file.LastWriteTimeUtc);

    private IEnumerable<SourceFile> Walk(DirectoryInfo start)
    {
        var pending = new Stack<DirectoryInfo>();
        pending.Push(start);
        while (pending.TryPop(out var folder))
        {
            run.Token.ThrowIfCancellationRequested();
            if (folder.FullName.Equals(targetFolder, StringComparison.OrdinalIgnoreCase) || Selection.IsBelow(folder.FullName, targetFolder))
            {
                run.Warn(L.Text("LogTargetSkipped", folder.FullName));
                continue;
            }
            List<FileSystemInfo> entries;
            try
            {
                entries = folder.EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                Unreadable.Add(folder.FullName);
                run.Skip("LogFolderUnreadable", folder.FullName, ex, isFolder: true);
                continue;
            }
            run.Progress.Directories++;
            run.Progress.Directory = folder.FullName;
            run.Progress.File = ""; // the last copied file is not from here
            foreach (var entry in entries)
            {
                bool included = Selection.IsIncluded(rules, entry.FullName, entry is DirectoryInfo);
                if (!included && !(entry is DirectoryInfo && HasIncludeBelow(entry.FullName))) continue;
                SourceFile? file = null;
                try
                {
                    // Cloud placeholders are reparse points too but have no link target.
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0 && entry.LinkTarget is { } link)
                        run.Note(L.Text("LogLink", entry.FullName, link), "LogGroupLinks");
                    else if (entry is DirectoryInfo sub) pending.Push(sub);
                    else file = Describe((FileInfo)entry);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Unreadable.Add(entry.FullName);
                    run.Skip("LogFileSkipped", entry.FullName, ex);
                }
                if (file is not null) yield return file;
            }
        }
    }
}
