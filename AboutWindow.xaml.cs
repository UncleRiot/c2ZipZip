using System.Windows;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        VersionText.Text = L.Text("Version", typeof(AboutWindow).Assembly.GetName().Version!.ToString(3));
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }
}
