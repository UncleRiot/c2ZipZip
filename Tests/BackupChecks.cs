using System.IO.Compression;
using C2ZipZip.Core;

// End to end checks of the backup engine in temporary folders.
static class BackupChecks
{
    public static void Run(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("c2zipzip-run").FullName;
        try
        {
            L.Select("en");
            string source = Path.Combine(root, "source"), target = Path.Combine(root, "target"), data = Path.Combine(root, "data");
            Directory.CreateDirectory(Path.Combine(source, "sub"));
            Directory.CreateDirectory(Path.Combine(source, "skip"));
            Directory.CreateDirectory(target);
            var big = new byte[250_000];
            new Random(1).NextBytes(big);
            File.WriteAllBytes(Path.Combine(source, "big.bin"), big);
            File.WriteAllText(Path.Combine(source, "a.txt"), "one");
            File.WriteAllText(Path.Combine(source, "sub", "b.txt"), "two");
            File.WriteAllText(Path.Combine(source, "sub", "c.tmp"), "temp");
            File.WriteAllText(Path.Combine(source, "skip", "d.txt"), "no");

            var storage = new StorageTarget { Path = target, MaxZipGb = 100_000.0 / (1L << 30) };
            StorageProbe.Attach(storage, true, []);
            var job = new JobDefinition
            {
                Name = "Test",
                StorageId = storage.Id,
                Rules =
                [
                    new() { Path = source, Kind = RuleKind.Include },
                    new() { Path = Path.Combine(source, "skip"), Kind = RuleKind.Exclude },
                    new() { Path = "*.tmp", Kind = RuleKind.Exclude },
                ],
            };
            var engine = new BackupEngine(data, BackupEngine.DefaultScheme);
            var started = new DateTime(2026, 1, 1, 10, 0, 0);

            (RunRecord, RunContext) Backup(RunType type, CancellationToken token = default)
            {
                var record = new RunRecord { JobId = job.Id, JobName = job.Name, Type = type, Started = started = started.AddMinutes(1) };
                var context = new RunContext(token);
                engine.Run(job, storage, record, context);
                return (record, context);
            }
            string Messages(RunContext c) => string.Join(" | ", c.Messages.Select(m => m.Text));
            string[] Zips(RunContext c) => Directory.GetFiles(c.Progress.Target, "*.zip").Order().ToArray();
            List<string> Entries(RunContext c) => Zips(c).SelectMany(z => { using var zip = ZipFile.OpenRead(z); return zip.Entries.Select(e => e.FullName).ToList(); }).ToList();

            // Full backup, also requested as incremental without a full one.
            var (first, c1) = Backup(RunType.Incremental);
            check(first.Status == RunStatus.Success && first.Type == RunType.Full, "first run is full: " + first.Status + " " + Messages(c1));
            var entries = Entries(c1);
            check(entries.Any(e => e.EndsWith("source/a.txt")) && entries.Any(e => e.EndsWith("sub/b.txt")), "files are in the ZIPs");
            check(!entries.Any(e => e.EndsWith("c.tmp") || e.EndsWith("d.txt")), "exclusions are respected");
            check(Zips(c1).All(z => new FileInfo(z).Length <= 100_000), "no ZIP above the maximum");
            using (var joined = new MemoryStream())
            {
                foreach (string zipFile in Zips(c1))
                {
                    using var zip = ZipFile.OpenRead(zipFile);
                    foreach (var part in zip.Entries.Where(e => e.FullName.Contains("big.bin.")))
                        using (var stream = part.Open()) stream.CopyTo(joined);
                }
                check(joined.ToArray().AsSpan().SequenceEqual(big), "split file joins to the original");
            }
            check(File.Exists(Path.Combine(target, "Test", Catalog.TargetName)), "catalog copy at the target");
            var originals = Zips(c1).Select(z => (z, File.GetLastWriteTimeUtc(z))).ToList();

            // Incremental: only what changed; deletions are noted.
            File.WriteAllText(Path.Combine(source, "a.txt"), "changed");
            File.Delete(Path.Combine(source, "sub", "b.txt"));
            var (second, c2) = Backup(RunType.Incremental);
            check(second.Status == RunStatus.Success && second.Type == RunType.Incremental, "incremental: " + Messages(c2));
            check(Entries(c2).Count == 1 && Entries(c2)[0].EndsWith("a.txt"), "incremental holds the changed file only");
            check(originals.All(o => File.GetLastWriteTimeUtc(o.z) == o.Item2), "earlier backups are untouched");
            var (third, c3) = Backup(RunType.Incremental);
            check(third.Status == RunStatus.Success && third.Files == 0, "nothing changed, nothing copied");

            // A locked file is skipped and picked up later.
            using (new FileStream(Path.Combine(source, "a.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                File.WriteAllText(Path.Combine(source, "new.txt"), "n");
                job.PreScan = false;
                var (locked, c4) = Backup(RunType.Full);
                check(locked.Status == RunStatus.Warnings && c4.Progress.Skipped == 1, "locked file is skipped: " + locked.Status + " " + Messages(c4));
                job.PreScan = true;
            }
            var (after, c5) = Backup(RunType.Incremental);
            check(after.Files == 1 && Entries(c5)[0].EndsWith("a.txt"), "skipped file follows in the next run");

            // Cancel: no unfinished files, and the run does not count.
            using (var cancel = new CancellationTokenSource())
            {
                cancel.Cancel();
                var (canceled, c6) = Backup(RunType.Full, cancel.Token);
                check(canceled.Status == RunStatus.Canceled, "canceled");
                check(!Directory.EnumerateFiles(target, "*.part", SearchOption.AllDirectories).Any(), "no unfinished files");
            }

            // 1:1 copy.
            job.Full.Compression = Compression.Off;
            var (copy, c7) = Backup(RunType.Full);
            string copied = Path.Combine(c7.Progress.Target, BackupEngine.RelativeName(Path.Combine(source, "big.bin")));
            check(copy.Status == RunStatus.Success && File.ReadAllBytes(copied).AsSpan().SequenceEqual(big), "1:1 copy: " + Messages(c7));

            // A missing source is a warning, but nothing older is deleted meanwhile.
            string gone = Path.Combine(root, "gone");
            job.Rules.Add(new() { Path = gone, Kind = RuleKind.Include });
            var (missing, c9) = Backup(RunType.Full);
            check(missing.Status == RunStatus.Warnings && c9.Messages.Any(m => m.Kind == MessageKind.Warning && m.Path == gone) && c9.Messages.All(m => m.Kind != MessageKind.Error), "missing source is a warning: " + Messages(c9));
            check(c9.Messages.Any(m => m.Text == L.Text("LogRetentionPaused")) && Zips(c1).Length > 0, "older backups stay while a source is missing");

            // Its files do not count as deleted while it is away.
            Directory.CreateDirectory(gone);
            File.WriteAllText(Path.Combine(gone, "g.txt"), "g");
            Backup(RunType.Incremental);
            Directory.Delete(gone, recursive: true);
            var (away, _) = Backup(RunType.Incremental);
            using (var catalog = new Catalog(engine.CatalogFile(job.Id)))
                check(away.Status == RunStatus.Warnings && catalog.StateAt(catalog.Runs()[^1].Id).Any(f => f.Path == Path.Combine(gone, "g.txt")), "missing source is not deleted from the set");

            // Nothing found at all is still a failure.
            var all = job.Rules;
            job.Rules = [new() { Path = gone, Kind = RuleKind.Include }];
            check(Backup(RunType.Full).Item1.Status == RunStatus.Failed, "all sources missing fails the run");
            job.Rules = all;
            job.Rules.RemoveAt(job.Rules.Count - 1);
            var (again, c10) = Backup(RunType.Full);
            check(again.Status == RunStatus.Success, "complete again: " + Messages(c10));
            copied = Path.Combine(c10.Progress.Target, BackupEngine.RelativeName(Path.Combine(source, "big.bin"))); // now the newest chain

            // A lost local catalog comes back from the target.
            Directory.Delete(data, recursive: true);
            var (restored, c8) = Backup(RunType.Incremental);
            check(restored.Type == RunType.Incremental && restored.Files == 0, "catalog restored: " + restored.Type + " " + restored.Files + " " + Messages(c8));

            // Retention: everything old goes, the newest complete chain stays, foreign files stay.
            string foreign = Path.Combine(c1.Progress.Target, "mine.txt");
            File.WriteAllText(foreign, "keep");
            using (var catalog = new Catalog(engine.CatalogFile(job.Id)))
            {
                var context = new RunContext(default);
                var latest = catalog.Runs().Last(r => r.IsComplete);
                Retention.Apply(job, storage, catalog, new DateTime(2030, 1, 1), context);
                check(catalog.Runs().Any(r => r.Id == latest.Id), "the newest backup stays");
                Retention.Apply(job, storage, catalog, new DateTime(2030, 1, 1), context, keepNewest: false);
                var left = catalog.Runs();
                check(left.Count > 0 && left.Select(r => r.Chain).Distinct().Count() == 1 && left[0].Type == RunType.Full, "only the newest chain is left");
                check(File.Exists(copied) && File.Exists(foreign) && Directory.GetFiles(c1.Progress.Target, "*.zip").Length == 0, "expired files removed, others kept");
            }

            // Another target under the same path is never written to.
            File.Delete(Path.Combine(target, StorageProbe.MarkerName));
            var (wrong, _) = Backup(RunType.Full);
            check(wrong.Status == RunStatus.Failed, "wrong target is refused");

            var html = Path.Combine(root, "log.html");
            HtmlLog.Write(html, first, c1.Progress, [new(MessageKind.Warning, "<tag>")]);
            check(File.ReadAllText(html).Contains("&lt;tag&gt;"), "log is escaped");
            check(BackupEngine.RunName("{Auftrag}:{Nr}", "a/b", RunType.Full, started, 7) == "a-b-007", "naming scheme");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
