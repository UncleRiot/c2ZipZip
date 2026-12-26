using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace C2ZipZip.Core;

/// <summary>What a backup does when its storage goes away. WaitMinutes 0: it fails at once. Continue: a broken-off run is completed by the next one.</summary>
public sealed record BackupRecovery(int WaitMinutes, bool Continue)
{
    public const int DefaultMinutes = 5;
    public static BackupRecovery Default { get; } = new(DefaultMinutes, true);
}

/// <summary>What is left of a run that broke off. Files: path, state and catalog row. Number: the last ZIP number in use.</summary>
internal sealed record KeptRun(Dictionary<string, (FileState State, long Row)> Files, string? ZipBase, int Number, long StoredBytes)
{
    public static KeptRun None => new(new(StringComparer.OrdinalIgnoreCase), null, 0, 0);
}

// ANCHOR BACKUP_RESUME: finished ZIPs and copies stay, only what was being written is done again.
internal static class BackupResume
{
    /// <summary>The newest full backup, or the newest incremental of the chain, if it broke off and its folder is still there.</summary>
    public static CatalogRun? Unfinished(Catalog catalog, IReadOnlyList<CatalogRun> runs, RunType type, long chain, StorageTarget storage)
    {
        var last = type == RunType.Full ? runs.LastOrDefault(r => r.Type == RunType.Full) : runs.LastOrDefault(r => r.Type == RunType.Incremental && r.Chain == chain);
        if (last is null || last.IsComplete || last.StorageId != storage.Id || !Directory.Exists(Path.Combine(storage.Path, last.Folder))) return null;
        // The times in a rebuilt catalog are too coarse to compare.
        return long.TryParse(catalog.Meta(Inventory.RebuiltKey), out long rebuilt) && last.Id <= rebuilt ? null : last;
    }

    /// <summary>Checks what is really there, and takes everything else of this run out of the catalog.</summary>
    public static KeptRun Keep(Catalog catalog, long run, StorageTarget storage, string folder, string? zipBase, RunContext context)
    {
        context.Progress.Operation = L.Text("OperationResume");
        var zips = catalog.ZipRows(run).ToList();
        string? name = zips.Select(z => Regex.Match(z.Name, @"^(.*)_\d{3,}\.zip$", RegexOptions.IgnoreCase)).FirstOrDefault(m => m.Success)?.Groups[1].Value ?? zipBase;
        int number = 0;
        if (name is not null)
            foreach (string file in Directory.EnumerateFiles(folder, "*.zip*").ToList())
            {
                var match = Regex.Match(Path.GetFileName(file), "^" + Regex.Escape(name) + @"_(\d{3,})\.zip(\.part)?$", RegexOptions.IgnoreCase);
                if (!match.Success) continue;
                if (match.Groups[2].Success) File.Delete(file);
                else number = Math.Max(number, int.Parse(match.Groups[1].Value));
            }

        void Drop((long Row, string Name, long Size, string Sha256) zip)
        {
            File.Delete(Path.Combine(folder, zip.Name));
            catalog.RemoveZipRow(zip.Row);
            zips.Remove(zip);
        }
        foreach (var zip in zips.Where(z => !HasSize(Path.Combine(folder, z.Name), z.Size)).ToList()) Drop(zip);
        // The last ones may only have reached the memory of the drive.
        while (zips.Count > 0 && !Intact(Path.Combine(folder, zips[^1].Name), zips[^1].Sha256, storage, context)) Drop(zips[^1]);

        var good = zips.Select(z => z.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = catalog.FileRows(run);
        const long CopiesToCheck = 256L << 20;
        long looked = 0;
        var gone = new List<long>();
        var kept = new Dictionary<string, (FileState State, long Row)>(StringComparer.OrdinalIgnoreCase);
        long stored = 0;
        foreach (var file in rows.Reverse())
        {
            context.Token.ThrowIfCancellationRequested();
            bool there = file.Parts > 0 ? file.Stored.Split('|').All(good.Contains) : HasSize(Path.Combine(folder, file.Stored), file.State.Size);
            if (there && file.Parts == 0)
            {
                if (looked < CopiesToCheck) there = Intact(Path.Combine(folder, file.Stored), file.Sha256, storage, context);
                looked += file.State.Size;
            }
            if (there && kept.TryAdd(file.Path, (file.State, file.Row))) stored += file.Parts == 0 ? file.State.Size : 0;
            else gone.Add(file.Row);
        }
        foreach (long row in gone) catalog.RemoveFileRow(row);
        // A ZIP that only holds the beginning of a big file is of no use.
        var used = rows.Where(r => r.Parts > 0 && kept.TryGetValue(r.Path, out var k) && k.Row == r.Row).SelectMany(r => r.Stored.Split('|')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var zip in zips.Where(z => !used.Contains(z.Name)).ToList()) Drop(zip);
        return new(kept, name, number, stored + zips.Sum(z => z.Size));
    }

    public static bool HasSize(string file, long size) => new FileInfo(file) is { Exists: true } info && info.Length == size;

    private static bool Intact(string file, string sha256, StorageTarget storage, RunContext context)
    {
        if (sha256.Length == 0) return true;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 0, FileOptions.SequentialScan);
            var buffer = new byte[1 << 20];
            for (int read; (read = input.Read(buffer, 0, buffer.Length)) > 0;)
            {
                context.Token.ThrowIfCancellationRequested();
                hash.AppendData(buffer, 0, read);
            }
        }
        // A bad spot on the drive must not stop every following run.
        catch (IOException) when (StorageProbe.Check(storage).State == StorageState.Online) { return false; }
        return Convert.ToHexString(hash.GetHashAndReset()).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }

    // Path not found, not ready, network gone, no longer available, device error, no such device, volume changed, not connected.
    // Unreadable sources only skip a file, so this is the target.
    public static bool IsLost(IOException ex, StorageTarget storage) =>
        (ex.HResult & 0xFFFF) is 3 or 21 or 55 or 59 or 64 or 121 or 433 or 1006 or 1117 or 1167 or 1231 || StorageProbe.Check(storage).State == StorageState.Offline;

    /// <summary>Waits until the same storage is back; false after the given time.</summary>
    public static bool WaitFor(StorageTarget storage, TimeSpan limit, TimeSpan settle, RunContext context)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        context.Progress.File = context.Progress.TargetFile = "";
        while (true)
        {
            context.Token.ThrowIfCancellationRequested();
            // A drive that comes back needs a moment before it can be used.
            if (clock.Elapsed >= settle && StorageProbe.Check(storage).State == StorageState.Online) return true;
            if (clock.Elapsed >= limit) return false;
            context.Progress.Operation = L.Text("OperationWait", (limit - clock.Elapsed).ToString(@"mm\:ss"));
            context.Token.WaitHandle.WaitOne(settle < TimeSpan.FromSeconds(1) ? settle : TimeSpan.FromSeconds(1));
        }
    }
}
