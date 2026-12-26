using System.Windows.Controls;

namespace C2ZipZip;

/// <summary>The table of finished runs, used by the job monitor and the "Backup &amp; Restore" view.</summary>
public partial class HistoryGrid : DataGrid
{
    public HistoryGrid() => InitializeComponent();
}
