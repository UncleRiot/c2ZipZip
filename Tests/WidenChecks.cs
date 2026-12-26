using C2ZipZip.Core;

static class WidenChecks
{
    public static void Run(Action<bool, string> check)
    {
        static SelectionRule In(string p) => new() { Path = p, Kind = RuleKind.Include };
        static SelectionRule Out(string p) => new() { Path = p, Kind = RuleKind.Exclude };
        check(Selection.Widened([In(@"D:\Daten\Paperless")], [In(@"D:\Daten")]), "bigger folder");
        check(Selection.Widened([In(@"D:\a")], [In(@"D:\a"), In(@"D:\b")]), "new folder");
        check(Selection.Widened([In(@"D:\a"), Out(@"D:\a\x")], [In(@"D:\a")]), "exclusion removed");
        check(Selection.Widened([In(@"D:\a"), Out("*.tmp")], [In(@"D:\a")]), "pattern removed");
        check(!Selection.Widened([In(@"D:\a")], [In(@"D:\a"), Out(@"D:\a\x"), Out("*.tmp")]), "more exclusions");
        check(!Selection.Widened([In(@"D:\a"), In(@"D:\b")], [In(@"D:\a")]), "less selected");
        check(!Selection.Widened([In(@"D:\"), Out(@"D:\x")], [In(@"D:\"), Out(@"D:\x")]), "unchanged");

        string root = Directory.CreateTempSubdirectory("c2zipzip-widen").FullName;
        try
        {
            string source = Path.Combine(root, "source"), sub = Path.Combine(source, "sub"), target = Path.Combine(root, "target");
            Directory.CreateDirectory(sub);
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(sub, "a.txt"), "x");
            var storage = new StorageTarget { Path = target };
            StorageProbe.Attach(storage, true, []);
            var job = new JobDefinition { Name = "Weit", StorageId = storage.Id, Rules = [In(sub)] };
            var engine = new BackupEngine(Path.Combine(root, "catalog"), BackupEngine.DefaultScheme);
            RunType Backup()
            {
                var record = new RunRecord { JobId = job.Id, JobName = job.Name, Type = RunType.Incremental, Started = DateTime.Now };
                engine.Run(job, storage, record, new RunContext(default));
                return record.Type;
            }
            Backup(); // becomes the first full
            check(Backup() == RunType.Incremental, "same selection stays incremental");
            job.Rules = [In(source)];
            job.Rules = [In(sub)];
            check(engine.AskBeforeFull(job, storage, DateTime.Now) is null, "no question without more selection");
            job.Rules = [In(source)];
            check(engine.AskBeforeFull(job, storage, DateTime.Now) is not null, "question if more is selected");
            var kept = new RunRecord { JobId = job.Id, JobName = job.Name, Type = RunType.Incremental, Started = DateTime.Now };
            engine.Run(job, storage, kept, new RunContext(default) { KeepIncremental = true });
            check(kept.Type == RunType.Incremental && kept.Status == RunStatus.Success, "stays incremental if chosen");
            check(Backup() == RunType.Full, "wider selection runs a full backup");
            job.Rules.Add(Out("*.tmp"));
            check(Backup() == RunType.Incremental, "extra exclusion stays incremental");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
