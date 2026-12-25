using System.Windows;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR MESSAGE_WINDOW: replaces the Windows message box, which ignores the app design.
public partial class MessageWindow : Window
{
    public MessageWindow(Window? owner, string text, bool question)
    {
        InitializeComponent();
        Ui.Prepare(this);
        if (owner is { IsVisible: true }) Owner = owner;
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Message.Text = text;
        Sign.Text = question ? "?" : "!";
        Badge.SetResourceReference(Border.BackgroundProperty, question ? "InfoBrush" : "WarningBrush");
        YesButton.Content = L.Text(question ? "Yes" : "Ok");
        if (!question)
        {
            NoButton.Visibility = Visibility.Collapsed;
            NoButton.IsDefault = NoButton.IsCancel = false;
            YesButton.IsDefault = YesButton.IsCancel = true;
        }
    }

    /// <summary>A question with two named answers and Cancel. null: cancelled.</summary>
    public static bool? Choose(Window owner, string text, string first, string second)
    {
        var window = new MessageWindow(owner, text, question: true);
        window.YesButton.Content = first;
        window.NoButton.Content = second;
        window.NoButton.IsDefault = window.NoButton.IsCancel = false;
        window.YesButton.IsDefault = true;
        window.CancelButton.Visibility = Visibility.Visible;
        window.CancelButton.IsCancel = true;
        bool other = false;
        window.NoButton.Click += (_, _) => { other = true; window.DialogResult = false; };
        return window.ShowDialog() == true ? true : other ? false : null;
    }

    private void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;
}
