using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class SelectionWindow : Window
{
    private readonly List<SelectionRule> _rules;
    private readonly List<SourceNode> _drives;

    /// <param name="rules">Working copy; only taken over by the caller if the dialog returns true.</param>
    private readonly ProfileLibrary _profiles;

    public SelectionWindow(List<SelectionRule> rules, ProfileLibrary profiles, string? at = null, ListLinks? links = null)
    {
        _rules = rules;
        _links = links;
        _profiles = profiles;
        InitializeComponent();
        WindowPlacement.Track(this, "Selection");
        Ui.Prepare(this);
        LinkButton.Visibility = links is null ? Visibility.Collapsed : Visibility.Visible;
        Resolve();
        _drives = DriveInfo.GetDrives()
            .Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Network)
            .Select(d => new SourceNode(() => _view, d.Name, d.Name.TrimEnd('\\'), "IconDrive", true, true) { Read = RefreshTree })
            .ToList();
        Tree.ItemsSource = _drives;
        Rules.Bind(_rules);
        Rules.Use(profiles, links);
        Rules.Changed += RefreshTree;
        if (at is not null) Loaded += async (_, _) => await ShowFolderAsync(at);
    }

    private readonly ListLinks? _links;
    // The own rules and the linked patterns, as the backup will see them.
    private List<SelectionRule> _view = [];

    private List<SelectionRule> Shared() => _links?.Shared(_profiles.Items, _rules) ?? [];

    private void Resolve() => _view = [.. _rules, .. Shared()];

    private void OnLink(object sender, RoutedEventArgs e)
    {
        var dialog = new ProfilesWindow(_profiles, pick: true, linked: _links!.Linked) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _links.Linked = dialog.Ticked.Select(p => p.Id).ToList();
        Rules.Show();
        RefreshTree();
    }

    /// <summary>The same window for a selection list: with a name, working on a copy.</summary>
    public SelectionWindow(SelectionProfile profile, ProfileLibrary profiles) : this(JsonStore<SelectionProfile>.Clone(profile), profiles, asList: true) { }

    private SelectionWindow(SelectionProfile copy, ProfileLibrary profiles, bool asList) : this(copy.Rules, profiles)
    {
        Profile = copy;
        Title = L.Text("Profile");
        NamePanel.Visibility = Visibility.Visible;
        SaveListButton.Visibility = Visibility.Collapsed;
        NameBox.Text = copy.Name;
        Rules.ExportName = () => NameBox.Text;
        Rules.IsTemplate = true;
        Rules.Show();
        NameBox.Focus();
    }

    /// <summary>The edited list; null when a job is edited.</summary>
    public SelectionProfile? Profile { get; }

    // Unfolds the tree down to the folder; a file or a missing folder ends at the one above.
    private async Task ShowFolderAsync(string path)
    {
        IEnumerable<SourceNode> level = _drives;
        SourceNode? found = null;
        while (level.FirstOrDefault(n => !n.IsMessage && (n.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase) || Selection.IsBelow(path, n.FullPath))) is { } next)
        {
            found = next;
            if (next.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase)) break;
            await next.LoadAsync();
            next.IsExpanded = true;
            level = next.Folders;
        }
        if (found is not null) found.IsSelected = true;
    }

    private void OnTreeItemSelected(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource != sender) return;
        ((TreeViewItem)sender).BringIntoView();
    }

    private async void OnNodeSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not SourceNode { IsMessage: false } node) { Items.ItemsSource = null; return; }
        Items.ItemsSource = node.Items;
        await node.LoadAsync();
    }

    private void OnStateClick(object sender, RoutedEventArgs e) => Toggle([((FrameworkElement)sender).DataContext]);

    private void OnTreeKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space) return;
        Toggle([Tree.SelectedItem]);
        e.Handled = true;
    }

    private void OnItemsKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space) return;
        Toggle(Items.SelectedCells.Select(c => c.Item).Distinct().ToList());
        e.Handled = true;
    }

    // The same step as a click on the box, for every marked row.
    private void Toggle(IEnumerable<object?> items)
    {
        // Where a pattern is in the way, the user says what is meant; asked once per pattern.
        var answers = new Dictionary<string, bool?>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in items.OfType<SourceNode>().Where(n => !n.IsMessage).ToList())
        {
            if (node.Pattern is null) { Selection.Cycle(_rules, node.FullPath, node.IsFolder, Shared()); Resolve(); continue; }
            // Another pattern may be behind the removed one.
            while (node.Pattern is { } pattern)
            {
                if (!answers.TryGetValue(pattern, out var onlyHere))
                    answers[pattern] = onlyHere = MessageWindow.Choose(this, L.Text("AskPattern", node.Name, pattern), L.Text("PatternOnlyHere"), L.Text("PatternRemove"));
                if (onlyHere == false)
                {
                    if (_rules.Any(r => r.Path.Equals(pattern, StringComparison.OrdinalIgnoreCase))) Selection.RemovePattern(_rules, pattern);
                    else if (!LinkedPatterns.Remove(this, _profiles, _links!, pattern)) break;
                    Selection.Settle(_rules, Shared());
                    Resolve();
                    continue;
                }
                if (onlyHere == true) Selection.Cycle(_rules, node.FullPath, node.IsFolder, Shared());
                Resolve();
                break;
            }
        }
        RefreshTree();
        Rules.Show();
    }

    private void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource == Tabs && DetailsTab.IsSelected) Rules.Show();
    }

    private void OnAddProfiles(object sender, RoutedEventArgs e)
    {
        if (!_profiles.AddTo(_rules, this)) return;
        Rules.Show();
        RefreshTree();
    }

    // Starts with the whole selection of this job; anything can be removed or added before saving.
    private void OnSaveProfile(object sender, RoutedEventArgs e)
    {
        var start = new SelectionProfile();
        Selection.Merge(start.Rules, _rules);
        var dialog = new SelectionWindow(start, _profiles) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _profiles.Items.Add(dialog.Profile!);
        _profiles.Save();
    }

    private void RefreshTree()
    {
        Resolve();
        foreach (var drive in _drives) drive.Refresh();
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (Profile is not null)
        {
            string name = NameBox.Text.Trim();
            string? error = name.Length == 0 ? "ErrorNameMissing"
                : _profiles.NameUsed(name, Profile.Id) ? "ErrorNameUsed"
                : Profile.Rules.Count == 0 ? "ErrorProfileEmpty" : null;
            if (error is not null) { Ui.Warn(this, L.Text(error)); return; }
            Profile.Name = name;
        }
        DialogResult = true;
    }
}
