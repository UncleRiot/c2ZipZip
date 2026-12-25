using System.Windows;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR PROFILES: manage them (from the app menu) or tick several to add to a job.
public partial class ProfilesWindow : Window
{
    private readonly ProfileLibrary _library;
    private readonly bool _pick;
    private readonly HashSet<Guid> _ticked = [];

    public ProfilesWindow(ProfileLibrary library, bool pick)
    {
        _library = library;
        _pick = pick;
        InitializeComponent();
        Ui.Prepare(this);
        Title = L.Text(pick ? "AddProfiles" : "MenuProfiles").TrimEnd('…');
        Hint.Text = L.Text(pick ? "PickProfilesHint" : "ProfilesHint");
        OkButton.Visibility = pick ? Visibility.Visible : Visibility.Collapsed;
        CloseButton.Content = L.Text(pick ? "Cancel" : "Close");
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
        string text = L.Text("ProfileEntry", profile.Name, profile.Rules.Count);
        if (!_pick) return new ListBoxItem { Content = text, Tag = profile };
        var box = new CheckBox { Content = text, IsChecked = _ticked.Contains(profile.Id) };
        box.Checked += (_, _) => _ticked.Add(profile.Id);
        box.Unchecked += (_, _) => _ticked.Remove(profile.Id);
        return new ListBoxItem { Content = box, Tag = profile };
    }

    private SelectionProfile? Selected => (List.SelectedItem as ListBoxItem)?.Tag as SelectionProfile;

    private void OnSelected(object sender, SelectionChangedEventArgs? e) =>
        EditButton.IsEnabled = DeleteButton.IsEnabled = Selected is not null;

    private void OnNew(object sender, RoutedEventArgs e)
    {
        var dialog = new ProfileWindow(new SelectionProfile(), _library) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _library.Items.Add(dialog.Profile);
        _library.Save();
        _ticked.Add(dialog.Profile.Id);
        Show(dialog.Profile.Id);
    }

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } profile) return;
        var dialog = new ProfileWindow(profile, _library) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _library.Items[_library.Items.IndexOf(profile)] = dialog.Profile;
        _library.Save();
        Show(dialog.Profile.Id);
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } profile || !Ui.Confirm(this, L.Text("ConfirmDeleteProfile", profile.Name))) return;
        _library.Items.Remove(profile);
        _library.Save();
        Show(null);
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
