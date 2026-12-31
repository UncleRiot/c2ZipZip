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
    /// <summary>Empty: named after the job.</summary>
    public string Name { get; set; } = "";
    public int KeepFor { get; set; } = 1;
    public KeepUnit Unit { get; set; } = KeepUnit.Weeks;
    public Compression Compression { get; set; } = Compression.Normal;
}

public sealed partial class JobDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<SelectionRule> Rules { get; set; } = [];
    // One target per job: a full backup and its incrementals have to stay together.
    public Guid? StorageId { get; set; }
    public Stage Full { get; set; } = new() { KeepFor = 2 };
    public Stage Incremental { get; set; } = new();
    /// <summary>A new full backup this many days after the last one, or after so many incrementals; 0: never.</summary>
    public int FullAfterDays { get; set; }
    public int FullAfterIncrementals { get; set; }
    public bool PreScan { get; set; } = true;
    /// <summary>Read the sources from a shadow copy, see SHADOW_COPY.</summary>
    public bool Shadow { get; set; }
    /// <summary>Instead of full and incremental backups: see MIRROR. Old versions have two independent limits,
    /// their age in days and their number per file; 0: no such limit.</summary>
    public bool Mirror { get; set; }
    public int VersionDays { get; set; } = 30;
    public int VersionCount { get; set; }
    public string MirrorName { get; set; } = "";
    /// <summary>The folder of the mirror below the storage. Empty: from the job name.</summary>
    public string MirrorFolder { get; set; } = "";
    /// <summary>Files another program holds open are listed in the log but are no warning.</summary>
    public bool IgnoreLocked { get; set; }
    /// <summary>Files and folders whose problems are no warning; same format as exclusions.</summary>
    public List<SelectionRule> IgnoreRules { get; set; } = [];
    /// <summary>Name of the upload rows; empty: named after the job.</summary>
    public string UploadName { get; set; } = "";

    // ANCHOR PART_NAMES: what the parts of a job are called; always "job - part", also the verify name (VerifyName).
    public string PartName(RunType type) => StageOf(type).Name is { Length: > 0 } own ? own : AutoPartName(Name, type);
    public Stage StageOf(RunType type) => type switch
    {
        RunType.Full => Full,
        RunType.Incremental => Incremental,
        _ => new() { Name = MirrorName, Compression = Compression.Off },
    };
    public static string AutoPartName(string job, RunType type) => $"{job} - {L.Text(type.ToString())}";
    public string UploadTitle() => UploadName.Length > 0 ? UploadName : AutoUploadName(Name);
    public static string AutoUploadName(string job) => $"{job} - {L.Text("Upload")}";
}

/// <summary>A selection list: named folders and exclusions, stored on its own, to add to jobs.</summary>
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
    public List<VerifyJob> Verifies { get; set; } = [];
    /// <summary>Restores that are on hold or waiting. Once finished they only live on in the history.</summary>
    public List<RestoreJob> Restores { get; set; } = [];
}

// A storage inside the program folder is stored relative, so the app can be moved as a whole.
public sealed class DataStore(string? folder = null) : JsonStore<BackupData>("jobs.json", folder)
{
    public override BackupData Load(out string? damagedCopy)
    {
        var data = base.Load(out damagedCopy);
        foreach (var storage in data.Storages.Where(s => s.Path.Length > 0)) storage.Path = AppFolders.Resolve(storage.Path);
        foreach (var job in data.Jobs) job.Resolve(data.Profiles);
        return data;
    }

    public override void Save(BackupData value)
    {
        // Every change of a job or a list is saved, so this keeps the linked patterns current.
        foreach (var job in value.Jobs) job.Resolve(value.Profiles);
        var copy = Clone(value);
        foreach (var storage in copy.Storages.Where(s => s.Path.Length > 0)) storage.Path = AppFolders.Shorten(storage.Path);
        base.Save(copy);
    }
}
