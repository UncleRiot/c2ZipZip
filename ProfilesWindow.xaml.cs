using System.Windows;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR PROFILES: the selection lists; manage them (from the app menu) or tick several to add to a job.
public partial class ProfilesWindow : Window
{
    private readonly ProfileLibrary _library;
    private readonly bool _pick;
    private readonly HashSet<Guid> _ticked = [];

    public ProfilesWindow(ProfileLibrary library, bool pick, IEnumerable<Guid>? linked = null)
    {
        _ticked.UnionWith(linked ?? []);
        _library = library;
        _pick = pick;
        InitializeComponent();
        WindowPlacement.Track(this, "Profiles");
        Ui.Prepare(this);
        Title = L.Text(linked is not null ? "LinkLists" : pick ? "AddProfiles" : "MenuProfiles").TrimEnd('…');
        Hint.Text = L.Text(linked is not null ? "LinkHint" : pick ? "PickProfilesHint" : "ProfilesHint");
        OkButton.Visibility = pick ? Visibility.Visible : Visibility.Collapsed;
        CloseButton.Content = L.Text(pick ? "Cancel" : "Close");
        FromJobButton.IsEnabled = library.Jobs.Count > 0;
        Show(null);
    }

    public IReadOnlyList<SelectionProfile> Ticked => _library.Items.Where(p => _ticked.Contains(p.Id)).ToList();

    private void Show(Guid? select)
    {
        var items = _library.Items.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).Select(Item).ToList();
        List.ItemsSource = items;
        List.SelectedItem = items.FirstOrDefault(i => ((SelectionProfile)i.Tag).Id == select);
        OnSelected(this, null);
    }

    private ListBoxItem Item(SelectionProfile profile)
    {
        int included = profile.Rules.Count(r => r.Kind == RuleKind.Include);
        string text = L.Text("ProfileEntry", profile.Name, included, profile.Rules.Count - included);
        string? tip = included == 0 ? null : string.Join('\n', Selection.Sources(profile.Rules));
        if (!_pick) return new ListBoxItem { Content = text, Tag = profile, ToolTip = tip };
        var box = new CheckBox { Content = text, IsChecked = _ticked.Contains(profile.Id) };
        box.Checked += (_, _) => _ticked.Add(profile.Id);
        box.Unchecked += (_, _) => _ticked.Remove(profile.Id);
        return new ListBoxItem { Content = box, Tag = profile, ToolTip = tip };
    }

    private SelectionProfile? Selected => (List.SelectedItem as ListBoxItem)?.Tag as SelectionProfile;

    private void OnSelected(object sender, SelectionChangedEventArgs? e) =>
        EditButton.IsEnabled = ExportButton.IsEnabled = CopyButton.IsEnabled = DeleteButton.IsEnabled = Selected is not null;

    private void OnNew(object sender, RoutedEventArgs e) => Add(new SelectionProfile());

    // The selection of an existing job as a start; the job itself stays as it is.
    private void OnFromJob(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = FromJobButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var job in _library.Jobs.OrderBy(j => j.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            // As a text block, because a menu takes "_" in a plain text for an access key.
            var item = new MenuItem { Header = new TextBlock { Text = job.Name } };
            item.Click += (_, _) => AddCopy(job.Name, job.Rules);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    // As a new list named after the file; it can be looked through before it is saved.
    private void OnImport(object sender, RoutedEventArgs e)
    {
        if (ProfileLibrary.Import(this) is { } file) AddCopy(file.Name, file.Rules);
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        if (Selected is { } profile) ProfileLibrary.Export(this, profile.Name, profile.Rules);
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        if (Selected is { } profile) AddCopy(profile.Name, profile.Rules);
    }

    private void AddCopy(string name, List<SelectionRule> rules)
    {
        var copy = new SelectionProfile { Name = name };
        Selection.Merge(copy.Rules, rules);
        if (_library.NameUsed(name, copy.Id)) copy.Name = L.Text("CopyName", name);
        for (int number = 2; _library.NameUsed(copy.Name, copy.Id); number++) copy.Name = L.Text("CopyNameNumbered", name, number);
        Add(copy);
    }

    private void Add(SelectionProfile profile)
    {
        var dialog = new SelectionWindow(profile, _library) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _library.Items.Add(dialog.Profile!);
        _library.Save();
        _ticked.Add(dialog.Profile!.Id);
        Show(dialog.Profile.Id);
    }

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } profile) return;
        var dialog = new SelectionWindow(profile, _library) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        static IEnumerable<string> Shared(SelectionProfile list) => list.Rules.Where(ListLinks.IsShared).Select(r => r.Path).Order(StringComparer.OrdinalIgnoreCase);
        if (LinkedJobs(profile) is { Length: > 0 } jobs && !Shared(profile).SequenceEqual(Shared(dialog.Profile!), StringComparer.OrdinalIgnoreCase)
            && !Ui.Confirm(this, L.Text("ConfirmLinkedChange", jobs))) return;
        _library.Items[_library.Items.IndexOf(profile)] = dialog.Profile!;
        _library.Save();
        Show(dialog.Profile!.Id);
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } profile || !Ui.Confirm(this, L.Text("ConfirmDeleteProfile", profile.Name))) return;
        if (LinkedJobs(profile) is { Length: > 0 } jobs && !Ui.Confirm(this, L.Text("ConfirmLinkedDelete", jobs))) return;
        _library.Items.Remove(profile);
        _library.Save();
        Show(null);
    }

    private string LinkedJobs(SelectionProfile list) => string.Join('\n', _library.Jobs.Where(j => j.Lists.Linked.Contains(list.Id)).Select(j => j.Name));

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
