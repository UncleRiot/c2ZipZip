using C2ZipZip.Core;

// Reading from a shadow copy, played by a second folder.
static class ShadowChecks
{
    public static void Run(Action<bool, string> check)
    {
        check(ShadowPaths.Volumes([new() { Path = @"c:\a", Kind = RuleKind.Include }, new() { Path = @"C:\b", Kind = RuleKind.Include }, new() { Path = @"\\nas\x", Kind = RuleKind.Include }]).SequenceEqual([@"C:\"]), "shadow: drives of the sources");
        var devices = new Dictionary<string, string> { [@"C:\"] = @"\\?\GLOBALROOT\Device\Shadow1" };
        check(ShadowPaths.Map(devices, @"c:\a\b.txt") == @"\\?\GLOBALROOT\Device\Shadow1\a\b.txt" && ShadowPaths.Map(devices, @"D:\b.txt") is null, "shadow: path in the copy");

        L.Select("en");
        string root = Directory.CreateTempSubdirectory("c2zipzip-shadow").FullName;
        try
        {
            string source = Path.Combine(root, "source"), copy = Path.Combine(root, "copy"), target = Path.Combine(root, "target"), data = Path.Combine(root, "data");
            foreach (var folder in new[] { source, copy, target }) Directory.CreateDirectory(folder);
            string held = Path.Combine(source, "held.txt"), added = Path.Combine(source, "added.txt");
            File.WriteAllText(held, "newer than the copy");
            File.WriteAllText(added, "new");
            File.WriteAllText(Path.Combine(copy, "held.txt"), "old");
            var storage = new StorageTarget { Path = target };
            StorageProbe.Attach(storage, true, []);
            var job = new JobDefinition { Name = "Shadowed", StorageId = storage.Id, Mirror = true, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
            var record = new RunRecord { JobId = job.Id, JobName = job.Name, Type = RunType.Mirror, Started = new DateTime(2026, 1, 1) };
            var context = new RunContext(default) { SnapshotPath = path => Path.Combine(copy, Path.GetFileName(path)) };
            using (new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                new BackupEngine(data, BackupEngine.DefaultScheme).Run(job, storage, record, context);
            string mirrored = Path.Combine(target, "Shadowed");
            check(record.Status == RunStatus.Success && File.ReadAllText(Path.Combine(mirrored, "held.txt")) == "old", "shadow: a held file comes from the copy");
            check(File.ReadAllText(Path.Combine(mirrored, "added.txt")) == "new", "shadow: a file newer than the copy is read directly");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
