using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class AboutWindow : Window
{
    // ANCHOR ABOUT_LINKS
    private const string Copyright = "Copyright © Daniel Capilla";
    private const string GitHubUrl = "https://github.com/UncleRiot/c2ZipZip";
    internal const string HelpUrl = GitHubUrl + "/wiki";
    private const string SupportUrl = "https://ko-fi.com/uncleriot";

    public AboutWindow()
    {
        InitializeComponent();
        CopyrightText.Text = Copyright;
        VersionText.Text = L.Text("Version", typeof(AboutWindow).Assembly.GetName().Version!.ToString(3));
        GitHubLink.Inlines.Add(new Run(GitHubUrl));
        HelpLink.Inlines.Add(new Run(L.Text("AboutHelp", HelpUrl)));
        FreeText.Text = L.Text("AboutFree", L.Text("AppName"));
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    private void OnGitHub(object sender, RoutedEventArgs e) => Open(this, GitHubUrl);
    private void OnHelp(object sender, RoutedEventArgs e) => Open(this, HelpUrl);
    private void OnSupport(object sender, MouseButtonEventArgs e) => Open(this, SupportUrl);

    internal static void Open(Window owner, string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Win32Exception ex) { Ui.Warn(owner, ex.Message); }
    }
}
