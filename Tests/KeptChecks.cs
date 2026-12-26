using C2ZipZip.Core;

// Kept sets and the newest backup are never deleted; old history entries go.
static class KeptChecks
{
    public static void Run(Action<bool, string> check)
    {
        L.Select("en");
        var storage = Guid.NewGuid();
        var day = new DateTime(2026, 1, 1);
        CatalogRun Entry(long id, RunType type, long chain) =>
            new(id, type, chain, day.AddDays(id), day.AddDays(id), RunStatus.Success, "f" + id, storage);
        var runs = new List<CatalogRun> { Entry(1, RunType.Full, 1), Entry(2, RunType.Incremental, 1), Entry(3, RunType.Full, 3), Entry(4, RunType.Incremental, 3), Entry(5, RunType.Incremental, 3), Entry(6, RunType.Full, 6) };
        var none = new Dictionary<long, SetNote>();
        string Ids(HashSet<long> ids) => string.Join(",", ids.Order());

        check(Ids(SetProtection.Protected(runs, none, storage, keepNewest: true)) == "6", "kept: the newest backup");
        check(Ids(SetProtection.Protected(runs.Take(5).ToList(), none, storage, keepNewest: true)) == "3,4,5", "kept: the newest with what it builds on");
        check(SetProtection.Protected(runs, none, storage, keepNewest: false).Count == 0, "kept: nothing without the setting");
        var notes = new Dictionary<long, SetNote> { [4] = new(true, "") };
        check(Ids(SetProtection.Protected(runs, notes, storage, keepNewest: false)) == "3,4", "kept: an incremental keeps what it builds on");
        notes = new() { [3] = new(true, "") };
        check(Ids(SetProtection.Protected(runs, notes, storage, keepNewest: false)) == "3", "kept: a full backup alone");
        var mirror = new List<CatalogRun> { Entry(1, RunType.Mirror, 1) };
        check(Ids(SetProtection.Protected(mirror, none, storage, keepNewest: false)) == "1"
            && SetProtection.Protected(mirror, new Dictionary<long, SetNote> { [1] = new(false, "") }, storage, keepNewest: false).Count == 0, "kept: a mirror unless lifted");

        string root = Directory.CreateTempSubdirectory("c2zipzip-kept").FullName;
        try
        {
            string source = Path.Combine(root, "source"), target = Path.Combine(root, "target"), data = Path.Combine(root, "data");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(source, "a.txt"), "a");
            var disk = new StorageTarget { Path = target };
            StorageProbe.Attach(disk, true, []);
            var job = new JobDefinition { Name = "Kept", StorageId = disk.Id, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
            var engine = new BackupEngine(data, BackupEngine.DefaultScheme);
            engine.Run(job, disk, new RunRecord { JobId = job.Id, JobName = job.Name, Type = RunType.Full, Started = day }, new RunContext(default));
            engine.Run(job, disk, new RunRecord { JobId = job.Id, JobName = job.Name, Type = RunType.Full, Started = day.AddDays(1) }, new RunContext(default));
            List<BackupSet> Sets(bool newest) => BackupSets.List(data, disk.Id, [job], new HashSet<Guid>(), keepNewest: newest);

            var all = Sets(true);
            check(all.Count == 2 && all[0] is { Protected: true, Kept: false, Expires: null } && !all[1].Protected, "kept: the newest set is marked");
            BackupSets.Note(data, disk, all[1], kept: true);
            BackupSets.Note(data, disk, all[1], comment: "before update");
            var noted = Sets(true)[1];
            check(noted is { Kept: true, Protected: true, Comment: "before update" }, "kept: noted: " + noted);
            var refused = BackupSets.Delete(data, disk, Sets(true));
            check(refused.Count == 2 && Sets(true).Count == 2, "kept: not deleted by hand: " + refused.Count);
            BackupSets.Note(data, disk, noted, kept: false);
            BackupSets.Delete(data, disk, Sets(false), keepNewest: false);
            check(Sets(false).Count == 0, "kept: lifted sets are deleted");
        }
        finally { Directory.Delete(root, recursive: true); }

        var job1 = Guid.NewGuid();
        RunRecord Old(int age, RunStatus status) => new() { JobId = job1, Type = RunType.Full, Status = status, Started = day.AddDays(-age) };
        var history = new List<RunRecord> { Old(90, RunStatus.Success), Old(80, RunStatus.Success), Old(70, RunStatus.Failed) };
        check(LogCleanup.Expired(history, 0, day).Count == 0, "logs: unlimited by default");
        var gone = LogCleanup.Expired(history, 30, day);
        check(gone.Count == 1 && gone[0] == history[0], "logs: newest and newest success stay");
    }
}
