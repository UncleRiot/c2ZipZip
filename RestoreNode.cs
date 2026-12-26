using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>What is ticked in the restore wizard: one backup set and the rules for its paths.</summary>
public sealed class RestoreChoice
{
    public BackupSet? Set { get; set; }
    public List<SelectionRule> Rules { get; } = [];
}

// ANCHOR RESTORE_NODE: a job, one of its sets, or a drive, folder or file in it. Like in the source
// selection the state is computed from the rules; the node itself stores no selection.
public sealed class RestoreNode : INotifyPropertyChanged
{
    private readonly RestoreChoice? _choice;
    private readonly string _iconKey;
    private readonly string? _catalogFolder;
    private Task? _loading;
    private bool _expanded, _selected;

    private RestoreNode(string name, string iconKey, RestoreChoice? choice = null, BackupSet? set = null, string path = "", string? catalogFolder = null)
    {
        (Name, _iconKey, _choice, Set, FullPath, _catalogFolder) = (name, iconKey, choice, set, path, catalogFolder);
    }

    private static RestoreNode Message(string text) => new(text, "IconFile") { IsMessage = true };

    public static RestoreNode ForJob(string name, IEnumerable<RestoreNode> sets)
    {
        var node = new RestoreNode(name, "IconJob");
        node.Folders.AddRange(sets);
        node.Items.AddRange(node.Folders);
        return node;
    }

    public static RestoreNode ForSet(BackupSet set, string storage, RestoreChoice choice, string catalogFolder)
    {
        var row = new SetRow(set);
        var node = new RestoreNode($"{row.StartText} - {row.Method} · {storage}", set.Type == RunType.Incremental ? "IconIncremental" : "IconFull", choice, set, "", catalogFolder);
        node.Folders.Add(Message(L.Text("Loading")));
        return node;
    }

    public string Name { get; }
    public string FullPath { get; }
    public BackupSet? Set { get; }
    public bool IsMessage { get; private init; }
    public bool IsSet => Set is not null && FullPath.Length == 0;
    public Visibility BoxVisibility => Set is null ? Visibility.Collapsed : Visibility.Visible;
    public ImageSource Icon => Images.Get(_iconKey);
    public Visibility IconVisibility => IsMessage ? Visibility.Collapsed : Visibility.Visible;
    public long? Length { get; private init; }
    public DateTime? Changed { get; private init; }
    public string Size => Length is { } bytes ? Ui.Size(bytes) : "";
    public string Modified => Changed?.ToString("g") ?? "";

    /// <summary>Folders shown in the tree.</summary>
    public List<RestoreNode> Folders { get; private set; } = [];
    /// <summary>Folders and files shown in the list on the right.</summary>
    public List<RestoreNode> Items { get; private set; } = [];

    public NodeState State
    {
        get
        {
            if (_choice is null || Set is null || _choice.Set != Set) return NodeState.Empty;
            if (!IsSet) return Selection.State(_choice.Rules, FullPath);
            var drives = Items.Select(d => d.State).Distinct().ToList();
            return drives.Count == 0 ? NodeState.Empty : drives.Count == 1 && drives[0] is NodeState.Checked or NodeState.Empty ? drives[0]
                : drives.All(s => s is NodeState.Empty or NodeState.Excluded) ? NodeState.Empty : NodeState.Partial;
        }
    }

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

    /// <summary>Reads the files of a set from the catalog, once.</summary>
    public Task LoadAsync() => IsSet ? _loading ??= ReadAsync() : Task.CompletedTask;

    private async Task ReadAsync()
    {
        try
        {
            var drives = await Task.Run(Build);
            Items = drives;
            Folders = drives.Count == 0 ? [Message(L.Text("CatalogEmpty"))] : drives;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            Folders = [Message(ex.Message)];
        }
        PropertyChanged?.Invoke(this, new(string.Empty));
    }

    private List<RestoreNode> Build()
    {
        IReadOnlyCollection<StoredFile> files;
        using (var catalog = new Catalog(Path.Combine(_catalogFolder!, Set!.JobId + ".db"))) files = catalog.StateAt(Set.RunId);
        var folders = new Dictionary<string, RestoreNode>(StringComparer.OrdinalIgnoreCase);
        var drives = new List<RestoreNode>();

        RestoreNode Folder(string path)
        {
            if (folders.TryGetValue(path, out var known)) return known;
            string? above = Path.GetDirectoryName(path);
            var node = new RestoreNode(above is null ? path.TrimEnd('\\') : Path.GetFileName(path), above is null ? "IconDrive" : "IconFolder", _choice, Set, path);
            folders.Add(path, node);
            if (above is null) drives.Add(node);
            else Folder(above).Folders.Add(node);
            return node;
        }

        foreach (var file in files)
            if (Path.GetDirectoryName(file.Path) is { } folder)
                Folder(folder).Items.Add(new(Path.GetFileName(file.Path), "IconFile", _choice, Set, file.Path)
                {
                    Length = file.State.Size,
                    Changed = new DateTime(file.State.ModifiedTicks, DateTimeKind.Utc).ToLocalTime(),
                });
        static List<RestoreNode> Sort(IEnumerable<RestoreNode> nodes) => nodes.OrderBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var node in folders.Values)
        {
            node.Folders = Sort(node.Folders);
            node.Items = [.. node.Folders, .. Sort(node.Items)];
        }
        return Sort(drives);
    }

    /// <summary>The folder below which the files of this path begin: "C:\" becomes "C:\Users\Me\Documents" if nothing else is in the set.</summary>
    public string Narrow(string path)
    {
        var node = this;
        while (node.Items.FirstOrDefault(i => i.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase) || Selection.IsBelow(path, i.FullPath)) is { } next)
        {
            node = next;
            if (node.FullPath.Length >= path.Length) break;
        }
        if (!node.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase)) return path;
        while (node.Items is [{ Length: null } only]) node = only;
        return node.FullPath;
    }

    /// <summary>One click on the box, the same steps as in the source selection.</summary>
    public async Task ToggleAsync()
    {
        if (_choice is null || Set is null) return;
        await LoadAsync();
        var before = State;
        if (_choice.Set != Set) { _choice.Set = Set; _choice.Rules.Clear(); }
        if (!IsSet) { Selection.Cycle(_choice.Rules, FullPath); return; }
        // The set itself only knows everything or nothing.
        _choice.Rules.Clear();
        if (before != NodeState.Checked) _choice.Rules.AddRange(Items.Select(d => new SelectionRule { Path = d.FullPath, Kind = RuleKind.Include }));
    }

    public void Refresh()
    {
        PropertyChanged?.Invoke(this, new(nameof(State)));
        foreach (var item in Items) item.Refresh();
    }

    public override string ToString() => Name;

    public event PropertyChangedEventHandler? PropertyChanged;
}
