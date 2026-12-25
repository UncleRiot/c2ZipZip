using System.Windows;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class ProfileWindow : Window
{
    private readonly ProfileLibrary _library;
    /// <summary>Working copy; valid after the dialog returned true.</summary>
    public SelectionProfile Profile { get; }

    public ProfileWindow(SelectionProfile profile, ProfileLibrary library)
    {
        Profile = JsonStore<SelectionProfile>.Clone(profile);
        _library = library;
        InitializeComponent();
        Ui.Prepare(this);
        NameBox.Text = Profile.Name;
        Rules.Bind(Profile.Rules);
        NameBox.Focus();
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        string name = NameBox.Text.Trim();
        string? error = name.Length == 0 ? "ErrorNameMissing"
            : _library.NameUsed(name, Profile.Id) ? "ErrorNameUsed"
            : Profile.Rules.Count == 0 ? "ErrorProfileEmpty" : null;
        if (error is not null) { Ui.Warn(this, L.Text(error)); return; }
        Profile.Name = name;
        DialogResult = true;
    }
}
