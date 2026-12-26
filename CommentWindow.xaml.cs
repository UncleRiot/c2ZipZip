using System.Windows;

namespace C2ZipZip;

/// <summary>The comment of a backup set.</summary>
public partial class CommentWindow : Window
{
    public CommentWindow(string comment)
    {
        InitializeComponent();
        Ui.Prepare(this);
        CommentBox.Text = comment;
        Loaded += (_, _) => { CommentBox.Focus(); CommentBox.SelectAll(); };
    }

    public string Comment => CommentBox.Text.Trim();

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
