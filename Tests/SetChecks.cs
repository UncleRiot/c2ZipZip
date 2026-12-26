using C2ZipZip.Core;

static class SetChecks
{
    public static void Run(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("c2zipzip-sets").FullName;
        try
        {
            string source = Path.Combine(root, "source"), target = Path.Combine(root, "target"), data = Path.Combine(root, "catalog");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(target);
            var storage = new StorageTarget { Path = target };
            StorageProbe.Attach(storage, true, []);
            var job = new JobDefinition { Name = "Sets", StorageId = storage.Id, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
            var engine = new BackupEngine(data, BackupEngine.DefaultScheme);
            var started = new DateTime(2026, 1, 1, 10, 0, 0);
            void Backup(RunType type)
            {
                File.WriteAllText(Path.Combine(source, $"f{started.Minute}.txt"), "x");
                engine.Run(job, storage, new RunRecord { JobId = job.Id, JobName = job.Name, Type = type, Started = started = started.AddMinutes(1) }, new RunContext(default));
            }
            // Retention must not remove anything while the sets are built.
            job.Full.KeepFor = job.Incremental.KeepFor = 1000;
            Backup(RunType.Full); Backup(RunType.Incremental); Backup(RunType.Incremental); Backup(RunType.Full);

            List<BackupSet> Sets() => BackupSets.List(data, storage.Id, [job], new HashSet<Guid>(), keepNewest: false);
            var all = Sets();
            var oldest = all.OrderBy(s => s.RunId).ToList();
            check(all.Count == 4 && all.All(s => s.Size > 0 && s.Expires > s.Started), "four sets with size and expiry");
            check(all.All(s => s.Original > 0 && s.Factor > 0), "compression factor");
            check(BackupEngine.JobFolderName(@"D:\Daten\Paperless", "_") == "D_Daten_Paperless" && BackupEngine.JobFolderName(@"D:\", "-") == "D" && BackupEngine.JobFolderName("a?b", "\\") == "a_b", "job folder name");
            check(BackupSets.Dependents([oldest[0]], all).Count == 2, "a full takes its incrementals along");
            check(BackupSets.Dependents([oldest[1]], all).SequenceEqual([oldest[2]]), "later incrementals depend on an earlier one");
            check(BackupSets.LosingLastFull([oldest[0]], all).Count == 0 && BackupSets.LosingLastFull([oldest[0], oldest[3]], all).Count == 1, "warns about the last full");

            var messages = BackupSets.Delete(data, storage, [oldest[1]], keepNewest: false);
            check(messages.Count == 0 && Sets().Count == 3 && !Directory.Exists(Path.Combine(target, oldest[1].Folder)), "one set deleted");
            check(Directory.Exists(Path.Combine(target, oldest[2].Folder)), "others stay");
            using (var catalog = new Catalog(Path.Combine(target, "Sets", Catalog.TargetName)))
                check(catalog.Runs().Count == 3, "catalog copy at the target is updated");

            File.Delete(Path.Combine(target, StorageProbe.MarkerName));
            check(BackupSets.Delete(data, storage, [oldest[0]], keepNewest: false).Any(m => m.Kind == MessageKind.Error) && Sets().Count == 3, "wrong target: nothing is deleted");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
