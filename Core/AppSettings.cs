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
    /// <summary>Show the upload status that rcloneWinLE sends.</summary>
    public bool ConnectRclone { get; set; }
    /// <summary>A job is shown red when its last backup is older than this; 0 switches it off.</summary>
    public int OverdueDays { get; set; } = 7;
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
}

public sealed class SettingsStore(string? folder = null) : JsonStore<AppSettings>("settings.json", folder);
