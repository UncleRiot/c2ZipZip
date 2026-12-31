using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>What the dialog needs to know about the target folder of a job.</summary>
public sealed record TargetInfo(string CatalogFolder, string Separator, string Scheme, bool Busy, Func<StorageTarget, bool> IsCloud);

public partial class JobWindow : Window
{
    private readonly IReadOnlyList<StorageTarget> _storages;
    private readonly IReadOnlyList<JobDefinition> _others;
    /// <summary>Working copy of the job; valid after the dialog returned true.</summary>
    public JobDefinition Job { get; }

    private readonly ProfileLibrary _profiles;
    private readonly TargetInfo _info;
    private (string Name, bool Exists)? _folder;
    private readonly IReadOnlyList<VerifyJob> _verifies;
    private string _suggested = "";
    /// <summary>Name of the verify job that runs after each backup; null without one.</summary>
    public string? VerifyName { get; private set; }
    public VerifyLevels VerifyFull { get; private set; } = new();
    public VerifyLevels VerifyIncremental { get; private set; } = new();
    public DiskCheck VerifyDisk { get; set; } = DiskCheck.Quick;

    public JobWindow(JobDefinition job, IReadOnlyList<StorageTarget> storages, IReadOnlyList<JobDefinition> others, ProfileLibrary profiles, TargetInfo info,
        string? verifyName, IReadOnlyList<VerifyJob> verifies)
    {
        _verifies = verifies.Where(v => v.JobId != job.Id || !v.AfterBackup).ToList();
        if (verifies.FirstOrDefault(v => v.JobId == job.Id && v.AfterBackup) is { } auto) (VerifyFull, VerifyIncremental, VerifyDisk) = (auto.Full, auto.Incremental, auto.Disk);
        Job = JsonStore<JobDefinition>.Clone(job);
        _storages = storages;
        _others = others;
        _profiles = profiles;
        _info = info;
        InitializeComponent();
        WindowPlacement.Track(this, "Job");
        Ui.Prepare(this);
        VerifyCheck.IsChecked = verifyName is not null;
        VerifyBox.IsEnabled = verifyName is not null;
        // ANCHOR NAME_SUGGESTION: a name field is never empty; without an own name it shows the suggested one.
        NameBox.Text = Job.Name;
        SuggestVerify();
        if (verifyName is { Length: > 0 }) VerifyBox.Text = verifyName;
        DescriptionBox.Text = Job.Description;
        ShowSources();
        ShowStages();
        ReadFolder();
    }

    private void OnNameChanged(object sender, TextChangedEventArgs e)
    {
        Job.Name = NameBox.Text.Trim();
        if (VerifyBox.Text == _suggested) SuggestVerify();
        if (!IsInitialized || StageList.Children.Count == 0) return;
        ShowStages();
        ShowTarget();
    }

    // "<job> - Verify" until the name was changed by hand.
    private void SuggestVerify() => VerifyBox.Text = _suggested = L.Text("VerifyName", Job.Name);

    private void OnVerifyLeft(object sender, RoutedEventArgs e)
    {
        if (VerifyBox.Text.Trim().Length == 0) SuggestVerify();
    }

    private void OnVerifyChecked(object sender, RoutedEventArgs e)
    {
        VerifyBox.IsEnabled = VerifyCheck.IsChecked == true;
        if (VerifyCheck.IsChecked == true && VerifyBox.Text.Trim().Length == 0) SuggestVerify();
    }

    // ANCHOR TARGET_PREVIEW: where the next run of this job will be written.
    private StorageTarget? Target => _storages.FirstOrDefault(s => s.Id == Job.StorageId);

    private void ReadFolder()
    {
        _folder = null;
        try
        {
            if (Target is { } target) _folder = Relocate.JobFolder(_info.CatalogFolder, target.Path, Job, _info.Separator);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException) { Ui.Warn(this, ex.Message); }
        ShowTarget();
    }

    private void ShowTarget()
    {
        bool ready = Target is not null && Job.Name.Length > 0 && _folder is not null;
        TargetBox.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        if (!ready) return;
        var (name, exists) = _folder!.Value;
        // A folder that is not there yet still follows the name as typed.
        if (!exists && Relocate.Differs(name, Job.Name, _info.Separator)) name = BackupEngine.JobFolderName(Job.Name, _info.Separator);
        TargetText.Text = (Job.Mirror
                ? Path.Combine(Target!.Path, Job.MirrorFolder.Length > 0 ? Job.MirrorFolder : BackupEngine.SafeName(Job.Name))
                : Path.Combine(Target!.Path, name, _info.Scheme.Replace('{', '<').Replace('}', '>'))) + '\\';
        // A mirror has its own folder, which a new job name does not move.
        RenameButton.Visibility = !Job.Mirror && exists && Relocate.Differs(name, Job.Name, _info.Separator) ? Visibility.Visible : Visibility.Collapsed;
        RenameButton.IsEnabled = !_info.Busy;
    }

    private void OnRenameFolder(object sender, RoutedEventArgs e)
    {
        if (Target is not { } target || _folder is not { } folder) return;
        string wanted = BackupEngine.JobFolderName(Job.Name, _info.Separator);
        if (!Ui.Confirm(this, L.Text("ConfirmRename", folder.Name, wanted))) return;
        try { Relocate.RenameJobFolder(_info.CatalogFolder, target, Job.Id, wanted); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException) { Ui.Warn(this, ex.Message); }
        ReadFolder();
    }

    // Every rule by kind, patterns after the full paths.
    private void ShowDetails()
    {
        DetailList.Children.Clear();
        foreach (var kind in Enum.GetValues<RuleKind>())
        {
            var rules = Job.EffectiveRules.Where(r => r.Kind == kind)
                .OrderBy(r => Selection.IsPattern(r.Path)).ThenBy(r => r.Path, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (rules.Count == 0) continue;
            DetailList.Children.Add(Header(L.Text("Rule" + kind), null));
            foreach (var rule in rules)
                DetailList.Children.Add(Row(path: true, text: rule.Path, icon: Selection.IsPattern(rule.Path) ? null
                    : Path.GetPathRoot(rule.Path) == rule.Path ? "IconDrive" : File.Exists(rule.Path) ? "IconFile" : "IconFolder"));
        }
        if (DetailList.Children.Count == 0) DetailList.Children.Add(new TextBlock { Text = L.Text("NothingSelected"), TextWrapping = TextWrapping.Wrap });
    }

    private sealed class SourceRow
    {
        public required string Name { get; init; }
        public required string Path { get; init; }
        public required NodeState State { get; init; }
        public required ImageSource Icon { get; init; }
        public required List<SourceRow> Children { get; init; }
        public bool IsExpanded { get; set; }
    }

    private void ShowSources()
    {
        Job.Resolve(_profiles.Items);
        ShowDetails();
        SourceTree.ItemsSource = SelectionOverview.Build(Job.EffectiveRules).Select(ToRow).ToList();
        NothingNote.Visibility = Selection.Sources(Job.Rules).Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        int patterns = Job.EffectiveRules.Count(r => r.Kind != RuleKind.Include && Selection.IsPattern(r.Path));
        PatternNote.Text = patterns == 0 ? "" : L.Text("ExcludePatterns", patterns);
    }

    private SourceRow ToRow(OverviewNode node)
    {
        bool drive = System.IO.Path.GetPathRoot(node.Path) == node.Path;
        return new SourceRow
        {
            Name = drive && node.State == NodeState.Checked ? L.Text("WholeDrive", node.Name) : node.Name,
            Path = node.Path,
            State = node.State,
            Icon = (ImageSource)FindResource(drive ? "IconDrive" : File.Exists(node.Path) ? "IconFile" : "IconFolder"),
            Children = node.Children.Select(ToRow).ToList(),
            IsExpanded = node.Open,
        };
    }

    // The tree rows are as wide as their content, so a name has to be told where it must end:
    // before the vertical scroll bar.
    private void OnSourceNameLoaded(object sender, RoutedEventArgs e) => Fit((TextBlock)sender);

    private void Fit(TextBlock name)
    {
        if (!name.IsDescendantOf(SourceTree)) return;
        double left = name.TranslatePoint(default, SourceTree).X;
        name.MaxWidth = Math.Max(60, SourceTree.ActualWidth - left - SystemParameters.VerticalScrollBarWidth - 4);
    }

    private void OnSourceTreeSized(object sender, SizeChangedEventArgs e)
    {
        var pending = new Stack<DependencyObject>([SourceTree]);
        while (pending.TryPop(out var node))
        {
            if (node is TextBlock name) Fit(name);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) pending.Push(VisualTreeHelper.GetChild(node, i));
        }
    }

    // Opens the selection window at the marked folder.
    private void OnSourceDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var node = e.OriginalSource as DependencyObject;
        while (node is not null and not TreeViewItem and not ToggleButton) node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        if (node is not TreeViewItem { DataContext: SourceRow row }) return;
        e.Handled = true;
        EditSources(row.Path);
    }

    private void OnSourceKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || SourceTree.SelectedItem is not SourceRow row) return;
        e.Handled = true;
        EditSources(row.Path);
    }

    private void ShowStages()
    {
        StageList.Children.Clear();
        if (Job.Mirror) AddStage("Mirror", "IconFull", Job.StageOf(RunType.Mirror));
        else
        {
            AddStage("Full", "IconFull", Job.Full);
            AddStage("Incremental", "IconIncremental", Job.Incremental);
        }
    }

    private void AddStage(string key, string icon, Stage stage)
    {
        StageList.Children.Add(Header(L.Text("JobType" + key), icon));
        string storage = _storages.FirstOrDefault(s => s.Id == Job.StorageId)?.Name ?? "—";
        AddField("JobNameLabel", Job.PartName(Enum.Parse<RunType>(key)));
        AddField("ScheduleLabel", L.Text("ScheduleLater"), muted: true);
        AddField("StorageLabel", storage);
        AddField(Job.Mirror ? "VersionsLabel" : "KeepLabel", Job.Mirror ? Texts.Versions(Job) : Ui.Keep(stage));
        AddField("CompressionLabel", L.Text("Compression" + stage.Compression));
    }

    private void AddField(string labelKey, string value, bool muted = false)
    {
        var grid = new Grid { Margin = new Thickness(6, 3, 6, 3) };
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(105) });
        grid.ColumnDefinitions.Add(new());
        grid.Children.Add(new TextBlock { Text = L.Text(labelKey), FontWeight = FontWeights.SemiBold });
        var text = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
        if (muted) text.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        StageList.Children.Add(grid);
    }

    private Border Header(string text, string? icon)
    {
        var row = Row(text, icon);
        row.Margin = default;
        return new Border { Style = (Style)FindResource("SectionHeader"), Child = row };
    }

    private DockPanel Row(string text, string? icon, bool path = false)
    {
        var row = new DockPanel { Margin = new Thickness(6, 3, 6, 3) };
        if (icon is not null) row.Children.Add(new Image { Source = (ImageSource)FindResource(icon), Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0) });
        // A path stays on one line and ends with "…" where the window ends.
        row.Children.Add(path ? new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = text } : new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        return row;
    }

    private void OnAddLists(object sender, RoutedEventArgs e) { if (_profiles.AddTo(Job.Rules, this)) ShowSources(); }

    private void OnEditSources(object sender, RoutedEventArgs e) => EditSources(null);

    private void EditSources(string? at)
    {
        var rules = JsonStore<JobDefinition>.Clone(Job).Rules;
        var links = Job.Lists.Copy();
        if (new SelectionWindow(rules, _profiles, at, links) { Owner = this }.ShowDialog() != true) return;
        (Job.Rules, Job.Lists) = (rules, links);
        ShowSources();
    }

    private void OnEditOptions(object sender, RoutedEventArgs e)
    {
        var options = new OptionsWindow(Job, _storages, VerifyCheck.IsChecked == true ? VerifyBox.Text.Trim() : null, VerifyFull, VerifyIncremental, VerifyDisk, _info.IsCloud,
            (storage, folder) => BackupEngine.MirrorTarget(Path.Combine(_info.CatalogFolder, Job.Id + ".db"), storage, folder)) { Owner = this };
        if (options.ShowDialog() != true) return;
        (VerifyFull, VerifyIncremental, VerifyDisk) = (options.VerifyFull, options.VerifyIncremental, options.VerifyDisk);
        VerifyCheck.IsChecked = VerifyBox.IsEnabled = options.VerifyName is not null;
        _suggested = L.Text("VerifyName", Job.Name);
        VerifyBox.Text = options.VerifyName ?? _suggested;
        NameBox.Text = Job.Name;
        ShowStages();
        ReadFolder();
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        string? error =
            Job.Name.Length == 0 ? "ErrorNameMissing" :
            _others.Any(j => j.Name.Equals(Job.Name, StringComparison.CurrentCultureIgnoreCase)) ? "ErrorNameUsed" :
            !Job.Rules.Any(r => r.Kind == RuleKind.Include) ? "ErrorNoSources" :
            _storages.All(s => s.Id != Job.StorageId) ? "ErrorNoStorage" : null;
        if (error is not null) { Ui.Warn(this, L.Text(error)); return; }
        VerifyName = VerifyCheck.IsChecked == true ? VerifyBox.Text.Trim() : null;
        if (VerifyName is "") { Ui.Warn(this, L.Text("ErrorNameMissing")); return; }
        if (VerifyName is not null && _verifies.Any(v => v.Name.Equals(VerifyName, StringComparison.CurrentCultureIgnoreCase))) { Ui.Warn(this, L.Text("ErrorNameUsed")); return; }
        Job.Description = DescriptionBox.Text.Trim();
        DialogResult = true;
    }
}
