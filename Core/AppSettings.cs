namespace C2ZipZip.Core;

public sealed class AppSettings
{
    public const string Dark = "dark";
    public const string Light = "light";
    public string Language { get; set; } = L.Automatic;
    public string Design { get; set; } = Dark;
    public string NameScheme { get; set; } = BackupEngine.DefaultScheme;
    /// <summary>Stands for path characters in the name of a job folder.</summary>
    public string FolderSeparator { get; set; } = BackupEngine.DefaultSeparator;
    /// <summary>Column order, width and visibility per table.</summary>
    public Dictionary<string, List<ColumnState>> Tables { get; set; } = [];
    /// <summary>Size and position of windows that remember them.</summary>
    public Dictionary<string, WindowBounds> Windows { get; set; } = [];
    /// <summary>Which tab, view and size was chosen last, see VIEW_STATE.</summary>
    public Dictionary<string, string> Views { get; set; } = [];
    public bool MinimizeToTray { get; set; }
    public bool CloseToTray { get; set; }
    /// <summary>Show the upload status that rcloneWinLE sends.</summary>
    public bool ConnectRclone { get; set; }
    /// <summary>A job is shown red when its last backup is older than this; 0 switches it off.</summary>
    public int OverdueDays { get; set; } = 7;
    /// <summary>A backup waits this long for a storage that went away; 0: it fails at once.</summary>
    public int StorageWaitMinutes { get; set; } = BackupRecovery.DefaultMinutes;
    /// <summary>The next run completes a backup that broke off.</summary>
    public bool ContinueBackups { get; set; } = true;
    /// <summary>History entries and logs older than this are removed; 0: never. See LOG_CLEANUP.</summary>
    public int LogDays { get; set; }
    /// <summary>The newest backup of a job is never deleted, see KEPT_SETS.</summary>
    public bool KeepNewest { get; set; } = true;
    /// <summary>Restore from the cloud: download a ZIP first if at least this share of it is needed.</summary>
    public bool Staging { get; set; } = true;
    public int StagingPercent { get; set; } = StagingOptions.DefaultPercent;
}

public sealed class WindowBounds
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Maximized { get; set; }
}

public sealed class ColumnState
{
    public string Id { get; set; } = "";
    public int Index { get; set; }
    public bool Visible { get; set; } = true;
    public double? Width { get; set; }
    /// <summary>"Ascending" or "Descending" if the table is sorted by this column.</summary>
    public string? Sort { get; set; }
}

public sealed class SettingsStore(string? folder = null) : JsonStore<AppSettings>("settings.json", folder);
