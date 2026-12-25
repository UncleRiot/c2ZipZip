using C2ZipZip.Core;

static class FolderChecks
{
    public static void Run(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("c2zipzip-folders").FullName;
        try
        {
            var folders = AppFolders.Load(root);
            check(folders.Settings == "Settings" && folders.Backups == "Backups", "portable defaults");
            check(AppFolders.Shorten(Path.Combine(root, "Backups"), root) == "Backups" && AppFolders.Shorten(@"X:\a", root) == @"X:\a", "relative inside the program folder");

            // Old layout moves to the new one.
            Directory.CreateDirectory(Path.Combine(root, "Settings", "Catalog"));
            string catalog = Guid.NewGuid() + ".db";
            File.WriteAllText(Path.Combine(root, "Settings", "Catalog", catalog), "c");
            File.WriteAllText(Path.Combine(root, "Settings", "jobs.json"), "{}");
            folders.MoveOldFolders(root);
            check(File.Exists(Path.Combine(root, "Catalog", catalog)), "old catalog folder is moved");

            // Backup and restore of the settings.
            string archive = Path.Combine(root, "Settings-Backup", "b.zip");
            File.WriteAllText(Path.Combine(root, "Settings", "uploads.json"), "[]");
            SettingsArchive.Export(archive, folders, root);
            File.Delete(Path.Combine(root, "Settings", "uploads.json"));
            File.WriteAllText(Path.Combine(root, "Settings", "jobs.json"), "{\"Jobs\":[]}");
            File.Delete(Path.Combine(root, "Catalog", catalog));
            SettingsArchive.Import(archive, folders, root);
            check(File.ReadAllText(Path.Combine(root, "Settings", "jobs.json")) == "{}" && File.Exists(Path.Combine(root, "Catalog", catalog)), "restore");
            check(File.Exists(Path.Combine(root, "Settings", "uploads.json")), "upload state is part of the backup");
            string other = Path.Combine(root, "other.zip");
            System.IO.Compression.ZipFile.CreateFromDirectory(Path.Combine(root, "Catalog"), other);
            try { SettingsArchive.Import(other, folders, root); check(false, "foreign ZIP refused"); }
            catch (InvalidDataException) { }

            // New folders take the files along and overwrite nothing.
            var next = new AppFolders { Settings = "Neu", Catalog = "Neu\\Catalog" };
            folders.CopyTo(next, root);
            check(File.Exists(Path.Combine(root, "Neu", "jobs.json")) && File.Exists(Path.Combine(root, "Neu", "Catalog", catalog)), "files are copied");
            next.Save(root);
            check(AppFolders.Load(root).Settings == "Neu", "folder file round trip");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
