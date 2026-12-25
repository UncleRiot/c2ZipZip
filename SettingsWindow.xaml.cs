using System.Windows;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;

    public SettingsWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();
        Languages.ItemsSource = L.Choices();
        Languages.SelectedValue = L.NormalizeSelection(settings.Language);
        Designs.ItemsSource = new Choice[] { new(AppSettings.Dark, L.Text("DesignDark")), new(AppSettings.Light, L.Text("DesignLight")) };
        Designs.SelectedValue = settings.Design == AppSettings.Light ? AppSettings.Light : AppSettings.Dark;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        _settings.Language = (string)Languages.SelectedValue;
        _settings.Design = (string)Designs.SelectedValue;
        DialogResult = true;
    }
}
