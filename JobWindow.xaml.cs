using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>What the dialog needs to know about the target folder of a job.</summary>
public sealed record TargetInfo(string CatalogFolder, string Separator, string Scheme, bool Busy);

public partial class JobWindow : Window
{
    private readonly IReadOnlyList<StorageTarget> _storages;
    private readonly IReadOnlyList<JobDefinition> _others;
    /// <summary>Working copy of the job; valid after the dialog returned true.</summary>
    public JobDefinition Job { get; }

    private readonly ProfileLibrary _profiles;
    private readonly TargetInfo _info;
    private (string Name, bool Exists)? _folder;

    public JobWindow(JobDefinition job, IReadOnlyList<StorageTarget> storages, IReadOnlyList<JobDefinition> others, ProfileLibrary profiles, TargetInfo info)
    {
        Job = JsonStore<JobDefinition>.Clone(job);
        _storages = storages;
        _others = others;
        _profiles = profiles;
        _info = info;
        InitializeComponent();
        Ui.Prepare(this);
        NameBox.Text = Job.Name;
        DescriptionBox.Text = Job.Description;
        ShowSources();
        ShowStages();
        ReadFolder();
    }

    private void OnNameChanged(object sender, TextChangedEventArgs e)
    {
        Job.Name = NameBox.Text.Trim();
        if (!IsInitialized || StageList.Children.Count == 0) return;
        ShowStages();
        ShowTarget();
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
        TargetText.Text = Path.Combine(Target!.Path, name, _info.Scheme.Replace('{', '<').Replace('}', '>')) + '\\';
        RenameButton.Visibility = exists && Relocate.Differs(name, Job.Name, _info.Separator) ? Visibility.Visible : Visibility.Collapsed;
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
            var rules = Job.Rules.Where(r => r.Kind == kind)
                .OrderBy(r => Selection.IsPattern(r.Path)).ThenBy(r => r.Path, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (rules.Count == 0) continue;
            DetailList.Children.Add(Header(L.Text("Rule" + kind), null));
            foreach (var rule in rules)
                DetailList.Children.Add(Row(rule.Path, Selection.IsPattern(rule.Path) ? null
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
        ShowDetails();
        SourceTree.ItemsSource = SelectionOverview.Build(Job.Rules).Select(ToRow).ToList();
        NothingNote.Visibility = Selection.Sources(Job.Rules).Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        int patterns = Job.Rules.Count(r => r.Kind != RuleKind.Include && Selection.IsPattern(r.Path));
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

    // The tree rows are as wide as their content, so a name has to be told where it must wrap:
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
        AddStage("Full", "IconFull", Job.Full);
        AddStage("Incremental", "IconIncremental", Job.Incremental);
    }

    private void AddStage(string key, string icon, Stage stage)
    {
        StageList.Children.Add(Header(L.Text(key), icon));
        string storage = _storages.FirstOrDefault(s => s.Id == Job.StorageId)?.Name ?? "—";
        AddField("JobNameLabel", $"{Job.Name}-{L.Text(key)}");
        AddField("ScheduleLabel", L.Text("ScheduleLater"), muted: true);
        AddField("StorageLabel", storage);
        AddField("KeepLabel", Ui.Keep(stage));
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

    private DockPanel Row(string text, string? icon)
    {
        var row = new DockPanel { Margin = new Thickness(6, 3, 6, 3) };
        if (icon is not null) row.Children.Add(new Image { Source = (ImageSource)FindResource(icon), Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0) });
        row.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        return row;
    }

    private void OnEditSources(object sender, RoutedEventArgs e) => EditSources(null);

    private void EditSources(string? at)
    {
        var rules = JsonStore<JobDefinition>.Clone(Job).Rules;
        if (new SelectionWindow(rules, _profiles, at) { Owner = this }.ShowDialog() != true) return;
        Job.Rules = rules;
        ShowSources();
    }

    private void OnEditOptions(object sender, RoutedEventArgs e)
    {
        if (new OptionsWindow(Job, _storages) { Owner = this }.ShowDialog() != true) return;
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
        Job.Description = DescriptionBox.Text.Trim();
        DialogResult = true;
    }
}
