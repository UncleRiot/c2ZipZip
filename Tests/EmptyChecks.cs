using C2ZipZip.Core;

static class EmptyChecks
{
    public static void Run(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("c2zipzip-empty").FullName;
        try
        {
            string source = Path.Combine(root, "source"), target = Path.Combine(root, "target");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(source, "a.txt"), "x");
            var storage = new StorageTarget { Path = target };
            StorageProbe.Attach(storage, true, []);
            var job = new JobDefinition { Name = "Leer", StorageId = storage.Id, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
            var engine = new BackupEngine(Path.Combine(root, "catalog"), BackupEngine.DefaultScheme);
            RunStatus Backup(RunType type)
            {
                var record = new RunRecord { JobId = job.Id, JobName = job.Name, Type = type, Started = DateTime.Now };
                engine.Run(job, storage, record, new RunContext(default));
                return record.Status;
            }
            Backup(RunType.Full);
            check(Backup(RunType.Incremental) == RunStatus.Success, "unchanged incremental is fine");
            File.Delete(Path.Combine(source, "a.txt"));
            check(Backup(RunType.Incremental) == RunStatus.Warnings, "incremental of an empty source warns");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
