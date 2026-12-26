using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR DISK_CHECK_BOX: "check after each backup" for folders and drives, used by the job options and the verify dialog.
public sealed class DiskCheckBox : ComboBox
{
    private DiskCheck _last;

    public DiskCheckBox()
    {
        SetResourceReference(StyleProperty, typeof(ComboBox));
        ItemsSource = new[] { L.Text("DiskCheckOff"), L.Text("DiskCheckQuick"), L.Text("DiskCheckChecksums") };
        SelectedIndex = 0;
    }

    public bool IsOn => SelectedIndex > 0;
    /// <summary>What is chosen; while off, what was chosen before.</summary>
    public DiskCheck Check => SelectedIndex switch { 1 => DiskCheck.Quick, 2 => DiskCheck.Checksums, _ => _last };

    public void Load(bool on, DiskCheck check)
    {
        _last = check;
        SelectedIndex = !on ? 0 : check == DiskCheck.Quick ? 1 : 2;
    }

    protected override void OnSelectionChanged(SelectionChangedEventArgs e)
    {
        _last = Check;
        base.OnSelectionChanged(e);
    }
}
