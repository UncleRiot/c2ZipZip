using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>What the wizard shows first: a job, a storage, one set, or the settings of an earlier restore.</summary>
public sealed record RestoreStart(Guid? Job = null, Guid? Storage = null, BackupSet? Set = null, RestoreJob? Settings = null);

// ANCHOR RESTORE_WIZARD: files, place, options, name. It only collects the settings; the job runner does the work.
public partial class RestoreWindow : Window
{
    private readonly string _catalogFolder;
    private readonly BackupData _data;
    private readonly IReadOnlySet<Guid> _running;
    private readonly RestoreStart _start;
    private readonly RestoreChoice _choice = new();
    private readonly Dictionary<BackupSet, RestoreNode> _nodes = [];
    private List<BackupSet> _sets = [];
    private int _page;

    public RestoreWindow(string catalogFolder, BackupData data, IReadOnlySet<Guid> running, RestoreStart start, string name, bool hold)
    {
        _catalogFolder = catalogFolder;
        _data = data;
        _running = running;
        _start = start;
        InitializeComponent();
        WindowPlacement.Track(this, "Restore");
        Ui.Prepare(this);

        var settings = start.Settings ?? new RestoreJob();
        ToOther.IsChecked = settings.Target.Length > 0;
        TargetBox.Text = settings.Target;
        DamagedBox.IsChecked = settings.Damaged;
        StructureBox.IsChecked = settings.KeepStructure;
        (settings.Existing switch { ExistingFiles.Older => ExistingOlderButton, ExistingFiles.Overwrite => ExistingOverwriteButton, _ => ExistingSkipButton }).IsChecked = true;
        NameBox.Text = name;
        HoldBox.IsChecked = hold;

        var missing = data.Jobs.Where(j => running.Contains(j.Id)).Select(j => j.Name).ToList();
        if (missing.Count > 0)
        {
            RunningNote.Text = L.Text("RestoreJobRunning", string.Join(", ", missing));
            RunningNote.Visibility = Visibility.Visible;
        }
        Show(0);
        Loaded += async (_, _) =>
        {
            // The hint of an empty date field comes from Windows otherwise.
            foreach (var box in new[] { FromDate, ToDate })
                if (box.Template.FindName("PART_TextBox", box) is Control text && text.Template.FindName("PART_Watermark", text) is ContentControl hint) hint.Content = L.Text("RestoreAnyDate");
            await LoadAsync();
        };
    }

    /// <summary>The finished settings; valid after the dialog returned true.</summary>
    public RestoreJob Job { get; private set; } = new();
    public bool Hold => HoldBox.IsChecked == true;

    private async Task LoadAsync()
    {
        var storages = _data.Storages.Where(s => _start.Storage is null || s.Id == _start.Storage).ToList();
        var jobs = _data.Jobs.ToList();
        Cursor = Cursors.Wait;
        try { _sets = await Task.Run(() => storages.SelectMany(s => BackupSets.List(_catalogFolder, s.Id, jobs, _running, skipRunning: true)).ToList()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException) { Ui.Warn(this, ex.Message); }
        finally { Cursor = null; }
        ShowSets();
        await PreselectAsync();
    }

    private void ShowSets()
    {
        bool Shown(BackupSet set) => (FromDate.SelectedDate is not { } from || set.Started >= from.Date) && (ToDate.SelectedDate is not { } to || set.Started < to.Date.AddDays(1));
        var open = Tree.Items.OfType<RestoreNode>().Where(n => n.IsExpanded).Select(n => n.Folders.FirstOrDefault()?.Set?.JobId).ToHashSet();
        var shown = _sets.Where(Shown).ToList();
        // What is no longer visible must not be restored unnoticed.
        if (_choice.Set is { } chosen && !shown.Contains(chosen)) { _choice.Set = null; _choice.Rules.Clear(); }
        var jobs = shown.GroupBy(s => s.JobId).OrderBy(g => g.First().JobName, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => RestoreNode.ForJob(g.First().JobName, g.OrderByDescending(s => s.Started).Select(NodeOf))).ToList();
        foreach (var job in jobs) job.IsExpanded = jobs.Count == 1 || open.Contains(job.Folders[0].Set!.JobId);
        Tree.ItemsSource = jobs;
        Contents.ItemsSource = null;
        NoSetsHint.Visibility = jobs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private RestoreNode NodeOf(BackupSet set)
    {
        if (!_nodes.TryGetValue(set, out var node))
            _nodes.Add(set, node = RestoreNode.ForSet(set, _data.Storages.FirstOrDefault(s => s.Id == set.StorageId)?.Name ?? "", _choice, _catalogFolder));
        return node;
    }

    private async Task PreselectAsync()
    {
        if (_start.Settings is { } settings)
        {
            var set = _sets.FirstOrDefault(s => s.JobId == settings.SourceJobId && s.Started == settings.RunStarted);
            if (set is null) { Ui.Warn(this, L.Text("ErrorSetGone")); return; }
            _choice.Set = set;
            _choice.Rules.AddRange(settings.Rules.Select(r => new SelectionRule { Path = r.Path, Kind = r.Kind }));
            await OpenAsync(set);
        }
        else if (_start.Set is { } start && _sets.FirstOrDefault(s => s.JobId == start.JobId && s.RunId == start.RunId) is { } found)
        {
            await NodeOf(found).ToggleAsync();
            await OpenAsync(found);
        }
        else if (_start.Job is { } job && JobNode(job) is { } node) node.IsExpanded = node.IsSelected = true;
    }

    private List<string> Sources() => _choice.Set is { } set ? Selection.Sources(_choice.Rules).Select(NodeOf(set).Narrow).ToList() : [];

    private RestoreNode? JobNode(Guid job) => Tree.Items.OfType<RestoreNode>().FirstOrDefault(n => n.Folders[0].Set!.JobId == job);

    private async Task OpenAsync(BackupSet set)
    {
        if (JobNode(set.JobId) is { } job) job.IsExpanded = true;
        var node = NodeOf(set);
        await node.LoadAsync();
        node.IsExpanded = node.IsSelected = true;
        node.Refresh();
    }

    private void OnPeriod(object? sender, SelectionChangedEventArgs e) { if (IsLoaded) ShowSets(); }

    private void OnTreeItemSelected(object sender, RoutedEventArgs e) { if (e.OriginalSource == sender) ((TreeViewItem)sender).BringIntoView(); }

    private async void OnNodeSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not RestoreNode { IsMessage: false } node) { Contents.ItemsSource = null; return; }
        Contents.ItemsSource = node.Items;
        await node.LoadAsync();
        if (Tree.SelectedItem == node) Contents.ItemsSource = node.Items;
    }

    private void OnStateClick(object sender, RoutedEventArgs e) => Toggle([((FrameworkElement)sender).DataContext]);

    private void OnTreeKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space) return;
        Toggle([Tree.SelectedItem]);
        e.Handled = true;
    }

    private void OnContentsKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space) return;
        Toggle(Contents.SelectedItems.Cast<object>().ToList());
        e.Handled = true;
    }

    private async void Toggle(IEnumerable<object?> items)
    {
        foreach (var node in items.OfType<RestoreNode>().ToList()) await node.ToggleAsync();
        foreach (var node in _nodes.Values) node.Refresh();
    }

    private void Show(int page)
    {
        _page = page;
        Question.Text = L.Text(page switch { 0 => "RestorePageFiles", 1 => "RestorePageTarget", 2 => "RestorePageOptions", _ => "RestorePageName" });
        UIElement[] pages = [FilesPage, TargetPage, OptionsPage, NamePage];
        for (int i = 0; i < pages.Length; i++) pages[i].Visibility = i == page ? Visibility.Visible : Visibility.Collapsed;
        BackButton.IsEnabled = page > 0;
        NextButton.Content = L.Text(page == pages.Length - 1 ? "Finish" : "Next");
        if (page == 1) OriginalPaths.Text = string.Join('\n', Sources());
        if (page == 2) ShowStructure();
        if (page == 3) NameBox.Focus();
    }

    // Files that return to their place always keep their folders.
    private void ShowStructure()
    {
        bool other = ToOther.IsChecked == true;
        StructureBox.IsEnabled = other;
        if (!other) StructureBox.IsChecked = true;
        StructureHint.Visibility = other ? Visibility.Visible : Visibility.Collapsed;
        if (other) StructureHint.Text = L.Text("RestoreStructureHint", Path.Combine(TargetBox.Text, BackupEngine.RelativeName(Sources()[0])));
    }

    private void OnTargetKind(object sender, RoutedEventArgs e) { if (OtherFields is not null) OtherFields.IsEnabled = ToOther.IsChecked == true; }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (Directory.Exists(TargetBox.Text)) dialog.InitialDirectory = TargetBox.Text;
        if (dialog.ShowDialog(this) == true) TargetBox.Text = dialog.FolderName;
    }

    private void OnBack(object sender, RoutedEventArgs e) => Show(_page - 1);

    private void OnNext(object sender, RoutedEventArgs e)
    {
        if (_page == 0 && (_choice.Set is null || Selection.Sources(_choice.Rules).Count == 0)) { Ui.Warn(this, L.Text("ErrorNothingTicked")); return; }
        if (_page == 1 && ToOther.IsChecked == true && !CheckTarget()) return;
        if (_page < 3) Show(_page + 1);
        else Finish();
    }

    private bool CheckTarget()
    {
        string path = TargetBox.Text.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(path) || !Directory.Exists(Path.GetPathRoot(path))) { Ui.Warn(this, L.Text("ErrorRestoreTarget")); return false; }
        TargetBox.Text = path = Selection.Normalize(Path.GetFullPath(path));
        if (_data.Storages.FirstOrDefault(s => s.Id == _choice.Set!.StorageId) is { } storage)
        {
            string backup = Path.Combine(storage.Path, _choice.Set!.Folder.Split('\\')[0]);
            if (path.Equals(backup, StringComparison.OrdinalIgnoreCase) || Selection.IsBelow(path, backup)) { Ui.Warn(this, L.Text("ErrorRestoreIntoBackup", backup)); return false; }
        }
        return true;
    }

    private void Finish()
    {
        string name = NameBox.Text.Trim();
        if (name.Length == 0) { Ui.Warn(this, L.Text("ErrorNameMissing")); return; }
        var set = _choice.Set!;
        bool other = ToOther.IsChecked == true;
        Job = new RestoreJob
        {
            Name = name,
            StorageId = set.StorageId,
            SourceJobId = set.JobId,
            SourceJobName = set.JobName,
            RunId = set.RunId,
            RunStarted = set.Started,
            Rules = [.. _choice.Rules],
            Sources = Sources(),
            Target = other ? TargetBox.Text : "",
            KeepStructure = !other || StructureBox.IsChecked == true,
            Damaged = DamagedBox.IsChecked == true,
            Existing = ExistingOverwriteButton.IsChecked == true ? ExistingFiles.Overwrite : ExistingOlderButton.IsChecked == true ? ExistingFiles.Older : ExistingFiles.Skip,
        };
        DialogResult = true;
    }
}
