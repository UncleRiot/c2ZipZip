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

    public SelectionWindow(List<SelectionRule> rules, ProfileLibrary profiles, string? at = null)
    {
        _rules = rules;
        _profiles = profiles;
        InitializeComponent();
        Ui.Prepare(this);
        _drives = DriveInfo.GetDrives()
            .Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Network)
            .Select(d => new SourceNode(_rules, d.Name, d.Name.TrimEnd('\\'), "IconDrive", true, true))
            .ToList();
        Tree.ItemsSource = _drives;
        Rules.Bind(_rules);
        Rules.Changed += RefreshTree;
        if (at is not null) Loaded += async (_, _) => await ShowFolderAsync(at);
    }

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
        foreach (var node in items.OfType<SourceNode>().Where(n => !n.IsMessage)) Selection.Cycle(_rules, node.FullPath);
        RefreshTree();
        Rules.Show();
    }

    private void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource == Tabs && DetailsTab.IsSelected) Rules.Show();
    }

    // ANCHOR SELECTION_PROFILES: profile rules are copied into the job.
    private void OnAddProfiles(object sender, RoutedEventArgs e)
    {
        var dialog = new ProfilesWindow(_profiles, pick: true) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        foreach (var profile in dialog.Ticked) Selection.Merge(_rules, profile.Rules);
        Rules.Show();
        RefreshTree();
    }

    // Starts with the exclusions of this job; anything can be removed or added before saving.
    private void OnSaveProfile(object sender, RoutedEventArgs e)
    {
        var start = new SelectionProfile();
        Selection.Merge(start.Rules, _rules.Where(r => r.Kind == RuleKind.Exclude));
        var dialog = new ProfileWindow(start, _profiles) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _profiles.Items.Add(dialog.Profile);
        _profiles.Save();
    }

    private void RefreshTree()
    {
        foreach (var drive in _drives) drive.Refresh();
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
