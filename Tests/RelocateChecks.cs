using C2ZipZip.Core;

static class RelocateChecks
{
    public static void Run(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("c2zipzip-move").FullName;
        try
        {
            string source = Path.Combine(root, "source"), target = Path.Combine(root, "target"), data = Path.Combine(root, "catalog");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(target);
            var storage = new StorageTarget { Path = target };
            StorageProbe.Attach(storage, true, []);
            var job = new JobDefinition { Name = "Alt", StorageId = storage.Id, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
            job.Full.KeepFor = job.Incremental.KeepFor = 1000;
            var engine = new BackupEngine(data, BackupEngine.DefaultScheme);
            int i = 0;
            void Backup(RunType type)
            {
                File.WriteAllText(Path.Combine(source, $"f{++i}.txt"), new string('x', 1000 * i));
                engine.Run(job, storage, new RunRecord { JobId = job.Id, JobName = job.Name, Type = type, Started = DateTime.Now.AddMinutes(i) }, new RunContext(default));
            }
            Backup(RunType.Full);

            job.Name = @"D:\Neu";
            check(Relocate.JobFolder(data, target, job, "_") is ("Alt", true) && Relocate.Differs("Alt", job.Name, "_") && !Relocate.Differs("D_Neu (2)", job.Name, "_"), "current job folder");
            Directory.CreateDirectory(Path.Combine(target, "D_Neu"));
            try { Relocate.RenameJobFolder(data, storage, job.Id, "D_Neu"); check(false, "existing folder is not overwritten"); }
            catch (IOException) { }
            Directory.Delete(Path.Combine(target, "D_Neu"));
            Relocate.RenameJobFolder(data, storage, job.Id, "D_Neu");
            Backup(RunType.Incremental);
            using (var catalog = new Catalog(Path.Combine(target, "D_Neu", Catalog.TargetName)))
                check(!Directory.Exists(Path.Combine(target, "Alt")) && catalog.Runs().Count == 2 && catalog.Runs().All(r => r.Folder.StartsWith(@"D_Neu\")) && catalog.Runs()[1].Type == RunType.Incremental, "renamed, incremental continues");

            File.WriteAllText(Path.Combine(target, "D_Neu", "fremd.txt"), "stays");
            var before = Relocate.Files(storage, data);
            string moved = Path.Combine(root, "moved");
            try { Relocate.Move(storage, Path.Combine(target, "innen"), data, null, default); check(false, "no move into itself"); }
            catch (IOException) { }
            var left = Relocate.Move(storage, moved, data, null, default);
            check(left.Count == 0 && storage.Path == moved && before.All(n => File.Exists(Path.Combine(moved, n))), "all files moved");
            check(File.Exists(Path.Combine(target, "D_Neu", "fremd.txt")) && !File.Exists(Path.Combine(target, StorageProbe.MarkerName)), "foreign files stay");
            check(StorageProbe.Check(storage).State == StorageState.Online, "moved storage is online");

            string manual = Path.Combine(root, "manual");
            try { Relocate.Repoint(storage, manual); check(false, "repoint needs the data"); }
            catch (IOException) { }
            Directory.Move(moved, manual);
            Relocate.Repoint(storage, manual);
            check(storage.Path == manual && StorageProbe.Check(storage).State == StorageState.Online, "repoint");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
