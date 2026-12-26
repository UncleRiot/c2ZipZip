using C2ZipZip.Core;

static class ProgressChecks
{
    // The directory shown while copying belongs to the file shown next to it.
    public static void Run(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("c2zipzip-progress").FullName;
        try
        {
            string source = Path.Combine(root, "source");
            Directory.CreateDirectory(Path.Combine(source, "empty")); // looked at after the file
            File.WriteAllText(Path.Combine(source, "a.txt"), "a");
            var storage = new StorageTarget { Path = Directory.CreateDirectory(Path.Combine(root, "target")).FullName };
            check(StorageProbe.Attach(storage, true, []), "progress: attach");
            var job = new JobDefinition { Name = "Progress", StorageId = storage.Id, PreScan = true, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
            var context = new RunContext(default);
            new BackupEngine(Path.Combine(root, "catalog"), BackupEngine.DefaultScheme).Run(job, storage,
                new RunRecord { JobId = job.Id, JobName = job.Name, Type = RunType.Full, Started = DateTime.Now }, context);
            check(context.Progress.Files == 1 && context.Progress.Directory == source, "progress: directory of the copied file, not the last one scanned: " + context.Progress.Directory);
            check(context.Progress.File == "" && context.Progress.TargetFile == "", "progress: no file left over after the run");

            // Watched while running: the ZIP being written, its number and size.
            var data = new byte[6 << 20];
            for (int i = 0; i < 5; i++) { new Random(i).NextBytes(data); File.WriteAllBytes(Path.Combine(source, i + ".bin"), data); }
            storage.MaxZipGb = 8.0 / 1024;
            var catalog = Path.Combine(root, "catalog");
            List<(string Source, string File, long Bytes, long? Max)> Watch(Action<RunContext> run)
            {
                var watched = new RunContext(default);
                var seen = new List<(string, string, long, long?)>();
                var task = Task.Run(() => run(watched));
                while (!task.IsCompleted)
                {
                    var p = watched.Progress;
                    var now = (p.File, p.TargetFile, p.TargetBytes, p.TargetMaxBytes);
                    if (now.TargetFile.Length > 0 && (seen.Count == 0 || seen[^1] != now)) seen.Add(now);
                    Thread.Yield();
                }
                task.GetAwaiter().GetResult();
                return seen;
            }
            void Backup(RunContext c) => new BackupEngine(catalog, BackupEngine.DefaultScheme).Run(job, storage,
                new RunRecord { JobId = job.Id, JobName = job.Name, Type = RunType.Full, Started = DateTime.Now }, c);
            var zips = Watch(Backup);
            check(zips.Select(s => s.File).Distinct().Count() >= 3 && zips.All(s => s.File.EndsWith(".zip") && File.Exists(s.File) && s.Bytes <= s.Max)
                && zips.Any(s => s.Bytes > 1 << 20), "progress: every ZIP is shown with its size: " + string.Join(", ", zips.Select(s => Path.GetFileName(s.File)).Distinct()));

            var set = BackupSets.List(catalog, storage.Id, [job], new HashSet<Guid>())[0];
            var restore = new RestoreJob { Name = "R", StorageId = storage.Id, SourceJobId = job.Id, RunId = set.RunId, RunStarted = set.Started,
                Target = Path.Combine(root, "back"), Rules = job.Rules };
            var back = Watch(c => new RestoreEngine(catalog).Run(restore, storage, new RunRecord { JobId = restore.Id, JobName = "R", Restore = restore }, c));
            check(back.Any(s => s.File.EndsWith(".bin")) && back.All(s => s.Source.EndsWith(".zip") && s.Max is null && Selection.IsBelow(s.File, restore.Target)),
                "progress: a restore reads the ZIP and writes the file");

            job.Full.Compression = Compression.Off;
            var plain = Watch(Backup);
            check(plain.Any(s => s.File.EndsWith(".bin")) && plain.All(s => s.Max is null && !s.File.EndsWith(".zip")), "progress: without ZIP the copied file is shown");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
