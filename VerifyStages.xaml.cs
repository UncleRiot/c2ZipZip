using System.Windows;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR VERIFY_STAGES: the one table of verify levels, used by the job options and the verify dialog.
public partial class VerifyStages : UserControl
{
    public VerifyStages()
    {
        InitializeComponent();
        Load(new(), new());
    }

    /// <summary>The cloud levels only count with a verify job.</summary>
    public bool LevelsEnabled
    {
        set
        {
            foreach (var control in new Control[] { FullHash, FullCache, FullDownload, IncrementalHash, IncrementalCache, IncrementalDownload })
                control.IsEnabled = value;
        }
    }

    public void Load(VerifyLevels full, VerifyLevels incremental)
    {
        (FullHash.IsChecked, FullCache.IsChecked, FullDownload.SelectedIndex) = (full.Hash, full.Cache, (int)full.Download);
        (IncrementalHash.IsChecked, IncrementalCache.IsChecked, IncrementalDownload.SelectedIndex) = (incremental.Hash, incremental.Cache, (int)incremental.Download);
    }

    public VerifyLevels Full => Read(FullHash, FullCache, FullDownload);
    public VerifyLevels Incremental => Read(IncrementalHash, IncrementalCache, IncrementalDownload);

    private static VerifyLevels Read(CheckBox hash, CheckBox cache, ComboBox download) =>
        new() { Hash = hash.IsChecked == true, Cache = cache.IsChecked == true, Download = (DownloadMode)download.SelectedIndex };
}