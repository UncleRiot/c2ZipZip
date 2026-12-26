using System.Security.Cryptography;

namespace C2ZipZip.Core;

// ANCHOR RELOCATE: renaming a job folder and moving a storage. Only files the catalogs know about
// are touched, nothing is overwritten, and the old files go only after all new ones are verified.
public static class Relocate
{
    /// <summary>The folder a job writes to on a storage, and whether it is already there.</summary>
    public static (string Name, bool Exists) JobFolder(string catalogFolder, string storagePath, JobDefinition job, string separator)
    {
        string file = Path.Combine(catalogFolder, job.Id + ".db");
        if (File.Exists(file))
        {
            using var catalog = new Catalog(file);
            if (catalog.Meta("folder") is { } folder) return (folder, Directory.Exists(Path.Combine(storagePath, folder)));
        }
        return (BackupEngine.NewJobFolder(storagePath, job, separator), false);
    }

    /// <summary>False if the folder already is what the job name gives, numbered or not.</summary>
    public static bool Differs(string folder, string jobName, string separator)
    {
        string wanted = BackupEngine.JobFolderName(jobName, separator);
        return !folder.Equals(wanted, StringComparison.OrdinalIgnoreCase) && !folder.StartsWith(wanted + " (", StringComparison.OrdinalIgnoreCase);
    }

    public static void RenameJobFolder(string catalogFolder, StorageTarget storage, Guid jobId, string newName)
    {
        RequireOnline(storage);
        string file = Path.Combine(catalogFolder, jobId + ".db");
        string target = Path.Combine(storage.Path, newName);
        using (var catalog = new Catalog(file))
        {
            string old = catalog.Meta("folder") ?? throw new IOException(L.Text("ErrorPathMissing"));
            string source = Path.Combine(storage.Path, old);
            if (Directory.Exists(target) || File.Exists(target)) throw new IOException(L.Text("ErrorFolderExists", target));
            Directory.Move(source, target);
            try
            {
                using var transaction = catalog.Begin();
                foreach (var run in catalog.Runs().Where(r => r.StorageId == storage.Id && (r.Folder.Equals(old, StringComparison.OrdinalIgnoreCase) || r.Folder.StartsWith(old + '\\', StringComparison.OrdinalIgnoreCase))))
                    catalog.SetFolder(run.Id, newName + run.Folder[old.Length..]);
                catalog.SetMeta("folder", newName);
                transaction.Commit();
            }
            catch
            {
                Directory.Move(target, source);
                throw;
            }
        }
        var context = new RunContext(default);
        BackupEngine.CopyCatalog(file, Path.Combine(target, Catalog.TargetName), context, new RunRecord());
        if (context.Messages.Count > 0) throw new IOException(context.Messages[0].Text);
    }

    /// <summary>Takes over a path where the data of this storage already lies.</summary>
    public static void Repoint(StorageTarget storage, string newPath)
    {
        if (!Directory.Exists(newPath) || MarkerOf(newPath) != storage.Id) throw new IOException(L.Text("ErrorNotThisStorage", newPath));
        SetPath(storage, newPath);
    }

    /// <summary>Moves everything the app wrote to the new path.</summary>
    /// <returns>Old files that could not be removed; they exist at the new place as well.</returns>
    public static IReadOnlyList<string> Move(StorageTarget storage, string newPath, string catalogFolder,
        Action<int, int, string>? progress, CancellationToken token)
    {
        RequireOnline(storage);
        string from = Full(storage.Path), to = Full(newPath);
        if (from.StartsWith(to, StringComparison.OrdinalIgnoreCase) || to.StartsWith(from, StringComparison.OrdinalIgnoreCase))
            throw new IOException(L.Text("ErrorMoveInside"));
        if (Directory.Exists(to) && File.Exists(Path.Combine(to, StorageProbe.MarkerName))) throw new IOException(L.Text("ErrorTargetInUse"));

        var files = Files(storage, catalogFolder);
        files.Add(StorageProbe.MarkerName);
        foreach (string name in files)
            if (File.Exists(Path.Combine(to, name))) throw new IOException(L.Text("ErrorMoveExists", Path.Combine(to, name)));
        Directory.CreateDirectory(to);

        var leftovers = new List<string>();
        bool sameVolume = string.Equals(Path.GetPathRoot(from), Path.GetPathRoot(to), StringComparison.OrdinalIgnoreCase);
        var done = new List<string>();
        try
        {
            if (!sameVolume) RequireSpace(to, files.Sum(n => new FileInfo(Path.Combine(from, n)).Length));
            foreach (string name in files)
            {
                token.ThrowIfCancellationRequested();
                progress?.Invoke(done.Count + 1, files.Count, name);
                string source = Path.Combine(from, name), target = Path.Combine(to, name);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (sameVolume) File.Move(source, target);
                else CopyVerified(source, target, token);
                done.Add(name);
            }
        }
        catch
        {
            foreach (string name in done)
                if (sameVolume) File.Move(Path.Combine(to, name), Path.Combine(from, name));
                else File.Delete(Path.Combine(to, name));
            RemoveEmpty(to, done);
            throw;
        }
        if (!sameVolume)
            foreach (string name in files)
            {
                try { File.Delete(Path.Combine(from, name)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { leftovers.Add(Path.Combine(from, name)); }
            }
        RemoveEmpty(from, files);
        SetPath(storage, to);
        return leftovers;
    }

    /// <summary>What belongs to the app on a storage, relative to its root.</summary>
    public static List<string> Files(StorageTarget storage, string catalogFolder)
    {
        string root = Full(storage.Path);
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string relative)
        {
            string full = Path.GetFullPath(Path.Combine(root, relative));
            if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(full)) files.Add(full[root.Length..]);
        }
        void Read(string database)
        {
            using var catalog = new Catalog(database);
            foreach (var run in catalog.Runs().Where(r => r.StorageId == storage.Id))
            {
                foreach (string name in catalog.Written(run.Id))
                    Add(Path.Combine(run.Folder, name));
                if (run.Type == RunType.Mirror) Add(Path.Combine(run.Folder, Catalog.TargetName));
            }
            if (catalog.Meta("folder") is { } folder) Add(Path.Combine(folder, Catalog.TargetName));
            if (catalog.Meta("versions") is { } versions)
                foreach (var version in catalog.Versions()) Add(Path.Combine(versions, version.Stored));
        }

        if (Directory.Exists(catalogFolder))
            foreach (string database in Directory.EnumerateFiles(catalogFolder, "*.db")) Read(database);
        // Folders without a local catalog (deleted jobs, another computer) bring their own.
        foreach (string folder in Directory.EnumerateDirectories(root))
        {
            string copy = Path.Combine(folder, Catalog.TargetName);
            if (!File.Exists(copy)) continue;
            string temporary = Path.Combine(Path.GetTempPath(), $"c2zipzip-{Guid.NewGuid():N}.db");
            File.Copy(copy, temporary);
            try { Read(temporary); }
            finally { File.Delete(temporary); }
        }
        return files.ToList();
    }

    private static void CopyVerified(string source, string target, CancellationToken token)
    {
        string part = target + ".part";
        try
        {
            byte[] original;
            using (var input = File.OpenRead(source))
            using (var output = new FileStream(part, FileMode.CreateNew))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[1 << 20];
                for (int read; (read = input.Read(buffer)) > 0;)
                {
                    token.ThrowIfCancellationRequested();
                    output.Write(buffer, 0, read);
                    hash.AppendData(buffer, 0, read);
                }
                original = hash.GetHashAndReset();
            }
            using (var check = File.OpenRead(part))
                if (!SHA256.HashData(check).AsSpan().SequenceEqual(original)) throw new IOException(L.Text("ErrorMoveVerify", target));
            File.SetLastWriteTimeUtc(part, File.GetLastWriteTimeUtc(source));
            File.Move(part, target);
        }
        finally { File.Delete(part); }
    }

    private static void RequireOnline(StorageTarget storage)
    {
        var state = StorageProbe.Check(storage).State;
        if (state != StorageState.Online)
            throw new IOException(L.Text(state == StorageState.Offline ? "LogStorageOffline" : "LogStorageWrong", storage.Path));
    }

    private static void RequireSpace(string path, long needed)
    {
        string? root = Path.GetPathRoot(path);
        if (root is { Length: 3 } && root[1] == ':' && new DriveInfo(root).AvailableFreeSpace < needed) throw new IOException(L.Text("ErrorMoveSpace"));
    }

    // Only folders that held moved files, and only if nothing else is left in them.
    private static void RemoveEmpty(string root, IEnumerable<string> files)
    {
        foreach (string folder in files.Select(f => Path.GetDirectoryName(f) ?? "").Where(f => f.Length > 0).Distinct().OrderByDescending(f => f.Length))
            for (string? part = folder; !string.IsNullOrEmpty(part); part = Path.GetDirectoryName(part))
            {
                string full = Path.Combine(root, part);
                if (!Directory.Exists(full)) continue;
                if (Directory.EnumerateFileSystemEntries(full).Any()) break;
                Directory.Delete(full);
            }
    }

    private static Guid? MarkerOf(string path)
    {
        string marker = Path.Combine(path, StorageProbe.MarkerName);
        return File.Exists(marker) && Guid.TryParse(File.ReadAllText(marker), out var id) ? id : null;
    }

    private static void SetPath(StorageTarget storage, string path)
    {
        storage.Path = Selection.Normalize(Path.GetFullPath(path));
        storage.Kind = storage.Path.Equals(Path.GetPathRoot(storage.Path), StringComparison.OrdinalIgnoreCase) ? StorageKind.Drive : StorageKind.Folder;
    }

    private static string Full(string path) => Path.GetFullPath(path).TrimEnd('\\') + '\\';
}
