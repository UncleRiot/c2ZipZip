namespace C2ZipZip.Core;

public enum StorageKind { Folder, Drive }
public enum StorageSymbol { Folder, Disk, Cloud }
public enum Compression { Off, Fast, Normal, Maximum }
public enum KeepUnit { Days, Weeks, Months }

public sealed class StorageTarget
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public StorageKind Kind { get; set; }
    /// <summary>Only the icon; chosen by the user.</summary>
    public StorageSymbol? Symbol { get; set; }
    public StorageSymbol ShownSymbol() => Symbol ?? (Kind == StorageKind.Drive ? StorageSymbol.Disk : StorageSymbol.Folder);
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Path { get; set; } = "";
    public double MaxZipGb { get; set; } = 2;
}

/// <summary>Settings of one job type (full or incremental). Compression Off means a 1:1 copy.</summary>
public sealed class Stage
{
    public int KeepFor { get; set; } = 1;
    public KeepUnit Unit { get; set; } = KeepUnit.Weeks;
    public Compression Compression { get; set; } = Compression.Normal;
}

public sealed class JobDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<SelectionRule> Rules { get; set; } = [];
    // One target per job: a full backup and its incrementals have to stay together.
    public Guid? StorageId { get; set; }
    public Stage Full { get; set; } = new() { KeepFor = 2 };
    public Stage Incremental { get; set; } = new();
    public bool PreScan { get; set; } = true;
    /// <summary>Files another program holds open are listed in the log but are no warning.</summary>
    public bool IgnoreLocked { get; set; }
    /// <summary>Files and folders whose problems are no warning; same format as exclusions.</summary>
    public List<SelectionRule> IgnoreRules { get; set; } = [];
}

/// <summary>A named set of rules, mostly exclusions, to add to jobs.</summary>
public sealed class SelectionProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public List<SelectionRule> Rules { get; set; } = [];
}

public sealed class BackupData
{
    public List<StorageTarget> Storages { get; set; } = [];
    public List<JobDefinition> Jobs { get; set; } = [];
    public List<SelectionProfile> Profiles { get; set; } = [];
}

// A storage inside the program folder is stored relative, so the app can be moved as a whole.
public sealed class DataStore(string? folder = null) : JsonStore<BackupData>("jobs.json", folder)
{
    public override BackupData Load(out string? damagedCopy)
    {
        var data = base.Load(out damagedCopy);
        foreach (var storage in data.Storages.Where(s => s.Path.Length > 0)) storage.Path = AppFolders.Resolve(storage.Path);
        return data;
    }

    public override void Save(BackupData value)
    {
        var copy = Clone(value);
        foreach (var storage in copy.Storages.Where(s => s.Path.Length > 0)) storage.Path = AppFolders.Shorten(storage.Path);
        base.Save(copy);
    }
}
