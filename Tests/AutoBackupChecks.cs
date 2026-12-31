using C2ZipZip.Core;

static class AutoBackupChecks
{
    public static void Run(Action<bool, string> check)
    {
        string root = Path.Combine(Path.GetTempPath(), "c2zz-auto-" + Guid.NewGuid().ToString("N"));
        var folders = new AppFolders();
        string jobs = Path.Combine(root, "Settings", "jobs.json"), target = Path.Combine(root, "Settings-Backup");
        int Count() => Directory.GetFiles(target, SettingsArchive.AutoPrefix + "*.zip").Length;
        var day = new DateTime(2020, 1, 1, 8, 0, 0);
        bool Start(int days, bool changed = true)
        {
            File.SetLastWriteTimeUtc(jobs, DateTime.UtcNow.AddDays(changed ? 1 : -1));
            return SettingsArchive.AutoExport(folders, day.AddDays(days), root);
        }
        try
        {
            check(!SettingsArchive.AutoExport(folders, day, root), "no copy without data");
            Directory.CreateDirectory(Path.GetDirectoryName(jobs)!);
            File.WriteAllText(jobs, "{}");
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(target).FullName, "c2ZipZip-manual.zip"), "");
            check(Start(0) && Count() == 1, "first copy");
            check(!Start(0), "one copy a day");
            check(!Start(1, changed: false), "no copy without a change");
            check(Start(2) && Start(3) && Start(4) && Count() == 3, "three copies are kept");
            check(File.Exists(Path.Combine(target, "c2ZipZip-manual.zip")), "copies made by hand stay");
            File.WriteAllText(jobs, "{broken");
            check(!Start(5) && Count() == 3, "a damaged file does not rotate");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
