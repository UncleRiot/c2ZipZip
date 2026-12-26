using System.Windows;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>Properties of a verify job; written into it only with OK.</summary>
public partial class VerifyWindow : Window
{
    private readonly VerifyJob _verify;
    private readonly IReadOnlyList<VerifyJob> _others;
    private readonly Func<JobDefinition, bool> _toCloud;
    private string _suggested = "";

    public VerifyWindow(VerifyJob verify, IReadOnlyList<JobDefinition> jobs, IReadOnlyList<VerifyJob> all, bool isNew, Func<JobDefinition, bool> toCloud)
    {
        _verify = verify;
        _toCloud = toCloud;
        _others = all.Where(v => v != verify).ToList();
        InitializeComponent();
        Ui.Prepare(this);
        NameBox.Text = verify.Name;
        JobBox.ItemsSource = jobs.OrderBy(j => j.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        JobBox.SelectedItem = jobs.FirstOrDefault(j => j.Id == verify.JobId);
        JobBox.IsEnabled = isNew;
        Stages.Load(verify.Full, verify.Incremental);
        AfterBox.IsChecked = verify.AfterBackup;
        DiskBox.Load(verify.AfterBackup, verify.Disk);
        ShowStorageKind();
    }

    private bool ToCloud => JobBox.SelectedItem is JobDefinition job && _toCloud(job);

    // The levels only exist for cloud storage, see CLOUD_OPTIONS.
    private void ShowStorageKind()
    {
        bool cloud = ToCloud;
        Stages.Visibility = AfterBox.Visibility = cloud ? Visibility.Visible : Visibility.Collapsed;
        DiskLabel.Visibility = DiskBox.Visibility = cloud ? Visibility.Collapsed : Visibility.Visible;
        Note.Text = L.Text(cloud ? "VerifyHintCloud" : "VerifyHintLocal");
    }

    // "<job> - Verify" until the name was changed by hand.
    private void OnJobChanged(object sender, SelectionChangedEventArgs e)
    {
        ShowStorageKind();
        if (JobBox.SelectedItem is not JobDefinition job || (NameBox.Text.Length > 0 && NameBox.Text != _suggested)) return;
        string name = _suggested = L.Text("VerifyName", job.Name);
        for (int i = 2; _others.Any(v => v.Name.Equals(_suggested, StringComparison.CurrentCultureIgnoreCase)); i++) _suggested = $"{name} ({i})";
        NameBox.Text = _suggested;
    }

    private void OnNameLeft(object sender, RoutedEventArgs e)
    {
        if (NameBox.Text.Trim().Length > 0) return;
        NameBox.Text = "";
        OnJobChanged(sender, null!);
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        string name = NameBox.Text.Trim();
        string? error = name.Length == 0 ? "ErrorNameMissing"
            : _others.Any(v => v.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)) ? "ErrorNameUsed" : null;
        if (error is not null || JobBox.SelectedItem is not JobDefinition job) { if (error is not null) Ui.Warn(this, L.Text(error)); return; }
        var (full, incremental) = (Stages.Full, Stages.Incremental);
        if (!full.Any && !incremental.Any)
        {
            if (ToCloud) { Ui.Warn(this, L.Text("ErrorVerifyNoStage")); return; }
            (full, incremental) = (_verify.Full, _verify.Incremental);
        }
        (_verify.Name, _verify.JobId, _verify.Full, _verify.Incremental, _verify.Disk) = (name, job.Id, full, incremental, DiskBox.Check);
        _verify.AfterBackup = ToCloud ? AfterBox.IsChecked == true : DiskBox.IsOn;
        DialogResult = true;
    }
}
