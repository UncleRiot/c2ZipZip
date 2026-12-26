using C2ZipZip.Core;

// Backups made by the engine come back as they were, with every choice of the restore wizard.
static class RestoreChecks
{
    public static void Run(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("c2zipzip-restore").FullName;
        try
        {
            L.Select("en");
            string source = Path.Combine(root, "source"), target = Path.Combine(root, "target"), data = Path.Combine(root, "data");
            string A = Path.Combine(source, "a.txt"), B = Path.Combine(source, "sub", "b.txt"), Same = Path.Combine(source, "sub", "a.txt"), Big = Path.Combine(source, "big.bin");
            Directory.CreateDirectory(Path.Combine(source, "sub"));
            Directory.CreateDirectory(target);
            var big = new byte[250_000];
            new Random(2).NextBytes(big);
            File.WriteAllBytes(Big, big);
            File.WriteAllText(A, "one");
            File.WriteAllText(B, "two");
            File.WriteAllText(Same, "other a");
            File.WriteAllText(Path.Combine(source, "empty.txt"), "");
            var time = new DateTime(2020, 5, 6, 7, 8, 9, 123, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(A, time);

            var storage = new StorageTarget { Path = target, MaxZipGb = 100_000.0 / (1L << 30) };
            StorageProbe.Attach(storage, true, []);
            var job = new JobDefinition { Name = "Test", StorageId = storage.Id, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
            var engine = new BackupEngine(data, BackupEngine.DefaultScheme);
            var started = new DateTime(2026, 1, 1, 10, 0, 0);
            string Backup(RunType type)
            {
                var record = new RunRecord { JobId = job.Id, JobName = job.Name, Type = type, Started = started = started.AddMinutes(1) };
                var context = new RunContext(default);
                engine.Run(job, storage, record, context);
                check(record.Status == RunStatus.Success, "backup for restore: " + string.Join(" | ", context.Messages.Select(m => m.Text)));
                return context.Progress.Target;
            }
            BackupSet Newest() => BackupSets.List(data, storage.Id, [job], new HashSet<Guid>())[0];
            RestoreJob Job(BackupSet set, string to = "") => new()
            {
                Name = "R", StorageId = storage.Id, SourceJobId = job.Id, RunId = set.RunId, RunStarted = set.Started, Target = to,
                Rules = [new() { Path = source, Kind = RuleKind.Include }],
            };
            (RunRecord Record, RunContext Context) Restore(RestoreJob restore, CancellationToken token = default)
            {
                var record = new RunRecord { JobId = restore.Id, JobName = restore.Name, Restore = restore };
                var context = new RunContext(token);
                new RestoreEngine(data).Run(restore, storage, record, context);
                return (record, context);
            }
            string Text(RunContext c) => string.Join(" | ", c.Messages.Select(m => m.Text));
            string In(string folder, string path) => Path.Combine(folder, BackupEngine.RelativeName(path));
            bool NoLeftovers(string folder) => !Directory.EnumerateFiles(folder, "*.c2zz-part", SearchOption.AllDirectories).Any();

            string fullFolder = Backup(RunType.Full);
            var full = Newest();
            File.WriteAllText(A, "changed");
            File.Delete(B);
            File.WriteAllText(Path.Combine(source, "new.txt"), "new");
            Backup(RunType.Incremental);
            var incremental = Newest();

            // Another place, with folders: the full set, then the later state without the deleted file.
            string one = Path.Combine(root, "one");
            var (r1, c1) = Restore(Job(full, one));
            check(r1.Status == RunStatus.Success && r1.Files == 5, "restore full: " + r1.Status + " " + r1.Files + " " + Text(c1));
            check(File.ReadAllText(In(one, A)) == "one" && File.GetLastWriteTimeUtc(In(one, A)) == time, "content and time are back");
            check(File.ReadAllBytes(In(one, Big)).AsSpan().SequenceEqual(big), "split file is joined");
            check(new FileInfo(In(one, Path.Combine(source, "empty.txt"))) is { Exists: true, Length: 0 }, "empty file is back");
            check(r1.Percent == 100 && r1.Bytes == r1.TotalBytes && NoLeftovers(one), "totals fit, nothing left over");
            string two = Path.Combine(root, "two");
            var (r2, c2) = Restore(Job(incremental, two));
            check(r2.Status == RunStatus.Success && File.ReadAllText(In(two, A)) == "changed" && !File.Exists(In(two, B)) && File.Exists(In(two, Big))
                && File.Exists(In(two, Path.Combine(source, "new.txt"))), "incremental state: " + Text(c2));

            // Existing files: skipped by default, replaced only on request.
            var (r3, c3) = Restore(Job(full, two));
            check(r3.Status == RunStatus.Success && File.ReadAllText(In(two, A)) == "changed" && File.Exists(In(two, B)) && r3.Files == 1 && c3.Progress.Skipped == 4, "existing files are skipped: " + r3.Files + " " + Text(c3));
            var older = Job(full, two);
            older.Existing = ExistingFiles.Older;
            Restore(older);
            check(File.ReadAllText(In(two, A)) == "changed", "a newer file stays");
            File.SetLastWriteTimeUtc(In(two, A), time.AddDays(-1));
            Restore(older);
            check(File.ReadAllText(In(two, A)) == "one", "an older file is replaced");
            File.WriteAllText(In(two, A), "mine");
            var over = Job(full, two);
            over.Existing = ExistingFiles.Overwrite;
            Restore(over);
            check(File.ReadAllText(In(two, A)) == "one", "overwrite replaces");

            // Without folders equal names are numbered; only ticked files come back.
            string flat = Path.Combine(root, "flat");
            var plain = Job(full, flat);
            plain.KeepStructure = false;
            plain.Rules.Add(new() { Path = Big, Kind = RuleKind.Exclude });
            var (r4, c4) = Restore(plain);
            check(r4.Files == 4 && Directory.GetFiles(flat).Select(Path.GetFileName).Order().SequenceEqual(new[] { "a (2).txt", "a.txt", "b.txt", "empty.txt" }.Order()), "flat restore: " + Text(c4));

            // The original location.
            File.Delete(A);
            var (r5, c5) = Restore(Job(incremental));
            check(r5.Status == RunStatus.Success && r5.Files == 1 && File.ReadAllText(A) == "changed", "original location: " + r5.Files + " " + Text(c5));

            // Cancel, a target inside the backup, and a set that is gone.
            using (var cancel = new CancellationTokenSource())
            {
                cancel.Cancel();
                check(Restore(Job(full, Path.Combine(root, "no")), cancel.Token).Record.Status == RunStatus.Canceled, "restore canceled");
            }
            check(Restore(Job(full, Path.Combine(fullFolder, "x"))).Record.Status == RunStatus.Failed && !Directory.Exists(Path.Combine(fullFolder, "x")), "never into the backup");
            var gone = Job(full, one);
            gone.RunStarted = gone.RunStarted.AddDays(1);
            check(Restore(gone).Record.Status == RunStatus.Failed, "unknown set fails");

            // A path from a manipulated catalog does not leave the target.
            using (var catalog = new Catalog(engine.CatalogFile(job.Id)))
                catalog.AddFile(full.RunId, source + @"\..\..\evil.txt", new(1, time.Ticks), "", "x.zip", "x", 1);
            string safe = Path.Combine(root, "safe");
            var (r6, c6) = Restore(Job(full, safe));
            check(r6.Status == RunStatus.Warnings && r6.Files == 5 && Text(c6).Contains("evil"), "unsafe path is refused: " + Text(c6));

            // 1:1 copies, and one of them damaged.
            job.Full.Compression = Compression.Off;
            string copies = Backup(RunType.Full);
            var copy = Newest();
            File.WriteAllText(In(copies, A), "chanXed");
            string bad = Path.Combine(root, "bad");
            var (r7, c7) = Restore(Job(copy, bad));
            check(r7.Status == RunStatus.Warnings && !File.Exists(In(bad, A)) && File.ReadAllText(In(bad, Same)) == "other a" && NoLeftovers(bad), "damaged file is not restored: " + Text(c7));
            var keep = Job(copy, bad);
            keep.Damaged = true;
            Restore(keep);
            check(!File.Exists(In(bad, A)) && File.ReadAllText(In(bad, A) + RestoreEngine.DamagedSuffix) == "chanXed", "damaged file is kept aside on request");

            // A missing ZIP: the rest still comes back.
            foreach (string zip in Directory.GetFiles(fullFolder, "*_001.zip")) File.Delete(zip);
            var (r8, c8) = Restore(Job(full, Path.Combine(root, "part")));
            check(r8.Status is RunStatus.Warnings or RunStatus.Failed && c8.Messages.Any(m => m.Kind == MessageKind.Error), "missing ZIP is an error: " + r8.Status);

            // The log and the history entry carry the settings.
            string html = Path.Combine(root, "log.html");
            r1.Restore!.SourceJobName = "Test";
            HtmlLog.Write(html, r1, c1.Progress, c1.Messages);
            check(File.ReadAllText(html).Contains("Restored files") && r1.TypeKey == "JobTypeRestore", "restore log");
            var again = JsonStore<RunRecord>.Clone(r1);
            check(again.Restore is { } saved && saved.RunStarted == full.Started && saved.Rules.Count == 1, "restore settings survive the history");

            check(RestoreJob.SuggestName(new DateTime(2026, 12, 26), ["Restore 2026-12-26"]) == "Restore 2026-12-26 (2)", "suggested name is numbered");
            check(DayStatus.Of([RunStatus.Success, RunStatus.Canceled]) == RunStatus.Warnings && DayStatus.Of([RunStatus.Warnings, RunStatus.Failed]) == RunStatus.Failed
                && DayStatus.Of([RunStatus.Success]) == RunStatus.Success && DayStatus.Of([RunStatus.Running]) is null, "colour of a day");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
