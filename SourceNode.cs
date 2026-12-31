using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR SOURCE_NODE: one drive, folder or file in the selection view. The state is always
// computed from the job rules; the node itself stores no selection.
public sealed class SourceNode : INotifyPropertyChanged
{
    private readonly Func<IReadOnlyCollection<SelectionRule>> _view;
    private readonly string _iconKey;
    private Task? _loading;
    private bool _expanded;
    private readonly bool _canExpand;

    public SourceNode(Func<IReadOnlyCollection<SelectionRule>> view, string path, string name, string iconKey, bool isFolder, bool canExpand)
    {
        _view = view;
        _iconKey = iconKey;
        FullPath = path;
        Name = name;
        IsFolder = isFolder;
        _canExpand = canExpand;
        if (canExpand) Folders.Add(Message("Loading"));
    }

    private SourceNode(string textKey)
    {
        _view = () => [];
        _iconKey = "IconFile";
        FullPath = "";
        Name = L.Text(textKey);
        IsMessage = true;
    }

    private static SourceNode Message(string textKey) => new(textKey);

    public string FullPath { get; }
    public string Name { get; }
    public bool IsFolder { get; }
    public bool IsMessage { get; }
    public long? Length { get; init; }
    public DateTime? Changed { get; init; }
    public string Size => Length is { } bytes ? Ui.Size(bytes) : "";
    public string Type => L.Text(_iconKey == "IconDrive" ? "TypeDrive" : IsFolder ? "TypeFolder" : "TypeFile");
    public string Modified => Changed?.ToString("g") ?? "";
    public ImageSource Icon => (ImageSource)System.Windows.Application.Current.FindResource(_iconKey);
    public NodeState State
    {
        get
        {
            if (IsMessage) return NodeState.Empty;
            var state = Selection.Shown(_view(), FullPath, IsFolder);
            // A folder pattern that only shows deeper down is known once the folder has been read.
            return state == NodeState.Checked && Items.Any(i => i.IsFolder && i.LeftOutByPattern) ? NodeState.Partial : state;
        }
    }

    /// <summary>The pattern that leaves this out.</summary>
    public string? Pattern => IsMessage ? null : Selection.ExcludedBy(_view(), FullPath, IsFolder);
    public string? Tip => Pattern is { } pattern ? L.Text("ExcludedByPattern", pattern) : null;

    private bool LeftOutByPattern => Pattern is not null || Items.Any(i => i.IsFolder && i.LeftOutByPattern);

    /// <summary>A folder was read, which can change the boxes above it.</summary>
    public Action? Read { get; init; }

    /// <summary>Folders shown in the tree.</summary>
    public ObservableCollection<SourceNode> Folders { get; } = [];
    /// <summary>Folders and files shown in the list on the right.</summary>
    public ObservableCollection<SourceNode> Items { get; } = [];

    private bool _selected;

    public bool IsSelected
    {
        get => _selected;
        set { _selected = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); }
    }

    public bool IsExpanded
    {
        get => _expanded;
        set
        {
            _expanded = value;
            if (value) _ = LoadAsync();
            PropertyChanged?.Invoke(this, new(nameof(IsExpanded)));
        }
    }

    public Task LoadAsync() => _canExpand ? _loading ??= ReadAsync() : Task.CompletedTask;

    private async Task ReadAsync()
    {
        List<FileSystemInfo>? entries = null;
        try
        {
            entries = await Task.Run(() => new DirectoryInfo(FullPath)
                .EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false })
                .OrderBy(e => e is FileInfo).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }

        Folders.Clear();
        if (entries is null) { Folders.Add(Message("AccessDenied")); return; }
        foreach (var entry in entries)
        {
            bool folder = entry is DirectoryInfo;
            // Junctions and links are shown but not followed.
            bool follow = folder && (entry.Attributes & FileAttributes.ReparsePoint) == 0;
            var node = new SourceNode(_view, entry.FullName, entry.Name, folder ? "IconFolder" : "IconFile", folder, follow)
            {
                Length = (entry as FileInfo)?.Length,
                Changed = entry.LastWriteTime,
                Read = Read,
            };
            Items.Add(node);
            if (folder) Folders.Add(node);
        }
        Read?.Invoke();
    }

    public void Refresh()
    {
        PropertyChanged?.Invoke(this, new(nameof(State)));
        PropertyChanged?.Invoke(this, new(nameof(Tip)));
        foreach (var item in Items) item.Refresh();
    }

    public override string ToString() => Name;

    public event PropertyChangedEventHandler? PropertyChanged;
}
