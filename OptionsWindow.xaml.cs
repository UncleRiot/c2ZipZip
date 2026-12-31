using System.IO;
using System.Windows;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class OptionsWindow : Window
{
    private readonly JobDefinition _job;
    private readonly List<SelectionRule> _ignore;
    private readonly Func<StorageTarget, bool> _isCloud;

    private readonly Func<StorageTarget, string, (bool Taken, string Versions)> _mirrorTarget;
    private string? _folderSuggested;

    private string _suggested;
    private string? _shownName;

    // The automatic names of the parts; a box that still shows one follows the job name.
    private IEnumerable<(TextBox Box, Func<string, string> Auto)> Parts =>
    [
        (FullName, job => JobDefinition.AutoPartName(job, RunType.Full)),
        (IncrementalName, job => JobDefinition.AutoPartName(job, RunType.Incremental)),
        (UploadNameBox, JobDefinition.AutoUploadName),
        (MirrorName, job => JobDefinition.AutoPartName(job, RunType.Mirror)),
    ];

    // Empty or automatic is stored as empty, so it keeps following the job.
    private string Own(TextBox box, Func<string, string> auto) =>
        box.Text.Trim() is var text && text != auto(NameBox.Text.Trim()) ? text : "";
    /// <summary>Name of the verify job after each backup, null without one; valid after OK.</summary>
    public string? VerifyName { get; private set; }
    public VerifyLevels VerifyFull { get; private set; } = new();
    public VerifyLevels VerifyIncremental { get; private set; } = new();
    public DiskCheck VerifyDisk => DiskBox.Check;

    public OptionsWindow(JobDefinition job, IReadOnlyList<StorageTarget> storages, string? verifyName, VerifyLevels full, VerifyLevels incremental, DiskCheck disk, Func<StorageTarget, bool> isCloud,
        Func<StorageTarget, string, (bool Taken, string Versions)> mirrorTarget)
    {
        _mirrorTarget = mirrorTarget;
        _job = job;
        _isCloud = isCloud;
        (VerifyFull, VerifyIncremental) = (full, incremental);
        InitializeComponent();
        WindowPlacement.Track(this, "Options");
        Ui.Prepare(this);
        _suggested = L.Text("VerifyName", job.Name);
        VerifyCheck.IsChecked = verifyName is not null;
        VerifyFields.IsEnabled = Stages.LevelsEnabled = verifyName is not null;
        VerifyBox.Text = verifyName ?? _suggested;
        Stages.Load(full, incremental);
        DiskBox.Load(verifyName is not null, disk);
        NameBox.Text = job.Name;
        FullName.Text = job.PartName(RunType.Full);
        IncrementalName.Text = job.PartName(RunType.Incremental);
        UploadNameBox.Text = job.UploadTitle();
        MirrorName.Text = job.PartName(RunType.Mirror);
        VersionDays.Text = job.VersionDays.ToString();
        VersionCount.Text = job.VersionCount.ToString();
        _shownName = job.Name;
        Storages.ItemsSource = storages;
        Storages.SelectedValue = job.StorageId;
        Method.ItemsSource = new List<Choice> { new("Stages", L.Text("MethodFullIncremental")), new("Mirror", L.Text("Mirror")) };
        Method.SelectedValue = job.Mirror ? "Mirror" : "Stages";
        ShowStorageKind();
        ShowMethod();
        // Always filled in; a new suggestion follows the job name and the storage until it was changed by hand.
        _folderSuggested = job.MirrorFolder.Length > 0 ? null : SuggestFolder();
        MirrorFolder.Text = _folderSuggested ?? job.MirrorFolder;
        ShowMirrorTarget();
        PreScanBox.IsChecked = job.PreScan;
        ShadowBox.IsChecked = job.Shadow;
        FullAfterDays.Text = job.FullAfterDays.ToString();
        FullAfterCount.Text = job.FullAfterIncrementals.ToString();
        Show(job.Full, FullKeep, FullUnit, FullCompression);
        Show(job.Incremental, IncrementalKeep, IncrementalUnit, IncrementalCompression);
        IgnoreLockedBox.IsChecked = job.IgnoreLocked;
        _ignore = [.. job.IgnoreRules]; // a copy, so Cancel discards the changes
        IgnoreList.PathsOnly();
        IgnoreList.Bind(_ignore);
        Categories.SelectedIndex = 0;
    }

    // ANCHOR CLOUD_OPTIONS: uploads and verify levels only exist for cloud storage. Hidden values are kept.
    private bool ToCloud => Storages.SelectedItem is StorageTarget storage && _isCloud(storage);

    private void OnStorageChanged(object sender, SelectionChangedEventArgs e)
    {
        ShowStorageKind();
        FollowFolder();
    }

    private void OnMirrorFolderChanged(object sender, TextChangedEventArgs e) => ShowMirrorTarget();

    // ANCHOR MIRROR_FOLDER: the job name, or with the suffix if that folder already holds something else.
    private string SuggestFolder()
    {
        string name = BackupEngine.SafeName(NameBox.Text.Trim());
        return Storages.SelectedItem is StorageTarget storage && Target(storage, name).Taken ? $"{name}_{L.Text("MirrorFolderSuffix")}" : name;
    }

    private (bool Taken, string Versions) Target(StorageTarget storage, string folder)
    {
        try { return _mirrorTarget(storage, folder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            // The run checks again.
            return (false, Path.Combine(BackupEngine.VersionsRoot, folder));
        }
    }

    private void FollowFolder()
    {
        if (_folderSuggested is null) { ShowMirrorTarget(); return; }
        bool follows = MirrorFolder.Text == _folderSuggested;
        _folderSuggested = SuggestFolder();
        if (follows) MirrorFolder.Text = _folderSuggested;
        ShowMirrorTarget();
    }

    private void ShowMirrorTarget()
    {
        var storage = Storages.SelectedItem as StorageTarget;
        string folder = MirrorFolder.Text.Trim();
        bool valid = storage is not null && BackupEngine.IsFolderName(folder);
        MirrorStorage.Text = storage?.Path ?? "";
        MirrorTargetText.Text = valid ? Path.Combine(storage!.Path, folder) + '\\' : "—";
        MirrorVersionsText.Text = valid ? Path.Combine(storage!.Path, Target(storage, folder).Versions) + '\\' : "—";
    }

    private void ShowStorageKind()
    {
        bool cloud = ToCloud;
        UploadFields.Visibility = StagesCard.Visibility = VerifyCheck.Visibility = cloud ? Visibility.Visible : Visibility.Collapsed;
        DiskFields.Visibility = cloud ? Visibility.Collapsed : Visibility.Visible;
        VerifyNote.Text = L.Text(cloud ? "VerifyHintCloud" : ToMirror ? "VerifyHintMirror" : "VerifyHintLocal");
    }

    private bool ToMirror => Method.SelectedValue is "Mirror";

    private void OnMethodChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized) return;
        ShowMethod();
        ShowStorageKind();
    }

    // A mirror has one part instead of two. Hidden values are kept.
    private void ShowMethod()
    {
        foreach (var element in new FrameworkElement[] { FullNameLabel, FullName, IncrementalNameLabel, IncrementalName, FullCard, IncrementalCard, FullKeepCard, IncrementalKeepCard, FullSchedule, IncrementalSchedule })
            element.Visibility = ToMirror ? Visibility.Collapsed : Visibility.Visible;
        MirrorCard.Visibility = MirrorKeepCard.Visibility = MirrorNameFields.Visibility = ToMirror ? Visibility.Visible : Visibility.Collapsed;
    }

    // "<job> - Verify" follows the job name until it was changed by hand.
    private void OnNameChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized || _suggested is null) return;
        bool follows = VerifyBox.Text == _suggested;
        _suggested = L.Text("VerifyName", NameBox.Text.Trim());
        if (follows) VerifyBox.Text = _suggested;
        if (_shownName is null) return;
        foreach (var (box, auto) in Parts)
            if (box.Text == auto(_shownName)) box.Text = auto(NameBox.Text.Trim());
        _shownName = NameBox.Text.Trim();
        FollowFolder();
    }

    private void OnNameLeft(object sender, RoutedEventArgs e)
    {
        var left = (TextBox)sender;
        if (left.Text.Trim().Length > 0) return;
        if (left == VerifyBox) VerifyBox.Text = _suggested;
        else left.Text = Parts.First(p => p.Box == left).Auto(NameBox.Text.Trim());
    }

    private void OnVerifyChecked(object sender, RoutedEventArgs e)
    {
        VerifyFields.IsEnabled = Stages.LevelsEnabled = VerifyCheck.IsChecked == true;
        DiskBox.Load(VerifyCheck.IsChecked == true, DiskBox.Check);
    }

    // The same switch as the box for cloud storage.
    private void OnDiskChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized) return;
        VerifyCheck.IsChecked = VerifyFields.IsEnabled = Stages.LevelsEnabled = DiskBox.IsOn;
    }

    private static void Show(Stage stage, TextBox keep, ComboBox unit, ComboBox compression)
    {
        keep.Text = stage.KeepFor.ToString();
        unit.ItemsSource = Enum.GetValues<KeepUnit>().Select(u => new Choice(u.ToString(), L.Text("Unit" + u))).ToList();
        unit.SelectedValue = stage.Unit.ToString();
        compression.ItemsSource = Enum.GetValues<Compression>().Select(c => new Choice(c.ToString(), L.Text("Compression" + c))).ToList();
        compression.SelectedValue = stage.Compression.ToString();
    }

    private void OnCategory(object sender, SelectionChangedEventArgs e)
    {
        var pages = new FrameworkElement[] { GeneralPage, SchedulePage, StoragePage, MethodPage, RetentionPage, VerifyPage, WarningPage };
        for (int i = 0; i < pages.Length; i++) pages[i].Visibility = i == Categories.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(FullKeep.Text, out int full) || full < 1 || !int.TryParse(IncrementalKeep.Text, out int incremental) || incremental < 1)
        {
            Categories.SelectedIndex = 4;
            Ui.Warn(this, L.Text("ErrorKeep"));
            return;
        }
        if (!int.TryParse(FullAfterDays.Text.Trim(), out int afterDays) || afterDays < 0 || !int.TryParse(FullAfterCount.Text.Trim(), out int afterCount) || afterCount < 0)
        {
            Categories.SelectedIndex = 3;
            Ui.Warn(this, L.Text("ErrorFullAfter"));
            return;
        }
        if (!int.TryParse(VersionDays.Text.Trim(), out int versionDays) || versionDays < 0
            || !int.TryParse(VersionCount.Text.Trim(), out int versionCount) || versionCount < 0)
        {
            Categories.SelectedIndex = 4;
            Ui.Warn(this, L.Text("ErrorVersionDays"));
            return;
        }
        string folder = MirrorFolder.Text.Trim();
        if (ToMirror)
        {
            var storage = Storages.SelectedItem as StorageTarget;
            string? error = !BackupEngine.IsFolderName(folder) ? L.Text("ErrorMirrorFolder", folder)
                : storage is not null && Target(storage, folder).Taken ? L.Text("ErrorMirrorTaken", Path.Combine(storage.Path, folder)) : null;
            if (error is not null)
            {
                Categories.SelectedIndex = 3;
                Ui.Warn(this, error);
                return;
            }
        }
        string name = NameBox.Text.Trim();
        VerifyName = VerifyCheck.IsChecked == true ? VerifyBox.Text.Trim() : null;
        bool noStage = !Stages.Full.Any && !Stages.Incremental.Any;
        if (VerifyName is not null && noStage && ToCloud)
        {
            Categories.SelectedIndex = 5;
            Ui.Warn(this, L.Text("ErrorVerifyNoStage"));
            return;
        }
        // Without a cloud an empty choice means nothing; the previous one is there again for a cloud storage.
        if (!noStage || ToCloud) (VerifyFull, VerifyIncremental) = (Stages.Full, Stages.Incremental);
        if (name.Length == 0 || VerifyName is "")
        {
            Categories.SelectedIndex = 0;
            Ui.Warn(this, L.Text("ErrorNameMissing"));
            return;
        }
        _job.Name = name;
        var names = Parts.Select(p => Own(p.Box, p.Auto)).ToList();
        (_job.Full.Name, _job.Incremental.Name, _job.UploadName, _job.MirrorName) = (names[0], names[1], names[2], names[3]);
        (_job.Mirror, _job.VersionDays, _job.VersionCount) = (ToMirror, versionDays, versionCount);
        if (ToMirror) _job.MirrorFolder = folder;
        _job.StorageId = Storages.SelectedValue as Guid?;
        _job.PreScan = PreScanBox.IsChecked == true;
        _job.Shadow = ShadowBox.IsChecked == true;
        (_job.FullAfterDays, _job.FullAfterIncrementals) = (afterDays, afterCount);
        Apply(_job.Full, full, FullUnit, FullCompression);
        Apply(_job.Incremental, incremental, IncrementalUnit, IncrementalCompression);
        _job.IgnoreLocked = IgnoreLockedBox.IsChecked == true;
        _job.IgnoreRules = _ignore;
        DialogResult = true;
    }

    private static void Apply(Stage stage, int keep, ComboBox unit, ComboBox compression)
    {
        stage.KeepFor = keep;
        stage.Unit = Enum.Parse<KeepUnit>((string)unit.SelectedValue);
        stage.Compression = Enum.Parse<Compression>((string)compression.SelectedValue);
    }
}
