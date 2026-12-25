namespace C2ZipZip.Core;

public enum StorageState { Online, Offline, WrongTarget }
public sealed record StorageStatus(StorageState State, long? Free = null, long? Total = null);

// ANCHOR STORAGE_MARKER: a small file at the target identifies it, so a different drive
// under the same letter is never written to.
public static class StorageProbe
{
    public const string MarkerName = ".c2zipzip-storage";

    /// <summary>Marks the target. A new storage takes over an unused existing marker.</summary>
    /// <returns>False if the target already belongs to another configured storage.</returns>
    public static bool Attach(StorageTarget target, bool isNew, IReadOnlyCollection<Guid> otherIds)
    {
        if (!Directory.Exists(target.Path)) throw new DirectoryNotFoundException(target.Path);
        string marker = Path.Combine(target.Path, MarkerName);
        if (File.Exists(marker) && Guid.TryParse(File.ReadAllText(marker), out var found))
        {
            if (otherIds.Contains(found)) return false;
            if (found == target.Id) return true;
            if (isNew) { target.Id = found; return true; }
            File.Delete(marker); // hidden files cannot be overwritten
        }
        File.WriteAllText(marker, target.Id.ToString());
        return true;
    }

    public static StorageStatus Check(StorageTarget target)
    {
        try
        {
            if (!Directory.Exists(target.Path)) return new(StorageState.Offline);
            string marker = Path.Combine(target.Path, MarkerName);
            bool ours = File.Exists(marker) && Guid.TryParse(File.ReadAllText(marker), out var id) && id == target.Id;
            string? root = Path.GetPathRoot(Path.GetFullPath(target.Path));
            var drive = root is { Length: 3 } && root[1] == ':' ? new DriveInfo(root) : null;
            return new(ours ? StorageState.Online : StorageState.WrongTarget, drive?.AvailableFreeSpace, drive?.TotalSize);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(StorageState.Offline);
        }
    }
}
