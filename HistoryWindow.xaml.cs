using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>The history of one job: the table of the job monitor, filtered.</summary>
public partial class HistoryWindow : Window
{
    private readonly Action<Window, HistoryRow> _open;



    public HistoryWindow(string name, IReadOnlyList<HistoryRow> rows, Action<Window, HistoryRow> open)
    {
        _open = open;
        InitializeComponent();
        Ui.Prepare(this);
        WindowPlacement.Track(this, "JobHistory");
        Title = L.Text("JobHistoryTitle", name);
        Entries.ItemsSource = rows;
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        for (var element = e.OriginalSource as DependencyObject; element is not null; element = System.Windows.Media.VisualTreeHelper.GetParent(element))
            if (element is DataGridRow { Item: HistoryRow row }) { _open(this, row); return; }
    }



    private void OnKey(object sender, KeyEventArgs e)
    {

        if (e.Key != Key.Enter || Entries.SelectedItem is not HistoryRow row) return;
        e.Handled = true;
        _open(this, row);
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
