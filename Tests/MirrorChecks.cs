using C2ZipZip.Core;

// A mirror: current state as plain files, old contents in the versions folder, nothing deleted at the target.
static class MirrorChecks
{
    public static void Run(Action<bool, string> check)
    {
        L.Select("en");
        string root = Directory.CreateTempSubdirectory("c2zipzip-mirror").FullName;
        try
        {
            string source = Path.Combine(root, "source"), target = Path.Combine(root, "target"), data = Path.Combine(root, "data");
            Directory.CreateDirectory(Path.Combine(source, "sub"));
            Directory.CreateDirectory(target);
            string a = Path.Combine(source, "a.txt"), b = Path.Combine(source, "sub", "b.txt");
            File.WriteAllText(a, "first");
            File.WriteAllText(b, "bee");
            var storage = new StorageTarget { Path = target };
            StorageProbe.Attach(storage, true, []);
            var job = new JobDefinition { Name = "Mirrored", StorageId = storage.Id, Mirror = true, VersionDays = 10, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
            var engine = new BackupEngine(data, BackupEngine.DefaultScheme);

            (RunRecord, RunContext) Start(DateTime started)
            {
                var record = new RunRecord { JobId = job.Id, JobName = job.Name, Type = RunType.Mirror, Started = started };
                var context = new RunContext(default);
                engine.Run(job, storage, record, context);
                return (record, context);
            }
            string Text(RunContext c) => string.Join(" | ", c.Messages.Select(m => m.Text));

            var day = new DateTime(2026, 1, 1, 12, 0, 0);
            var (first, c1) = Start(day);
            string mirror = Path.Combine(target, "Mirrored"), inMirror = Path.Combine(mirror, "a.txt"), versions = Path.Combine(target, "Versions", "Mirrored");
            check(first.Status == RunStatus.Success && first.Files == 2 && File.ReadAllText(inMirror) == "first", "mirror: first run " + Text(c1));

            check(Directory.GetFiles(mirror, "*.c2part", SearchOption.AllDirectories).Length == 0, "mirror: no part files left");

            var (same, _) = Start(day.AddDays(1));
            check(same.Status == RunStatus.Success && same.Files == 0 && !Directory.Exists(versions), "mirror: nothing changed, nothing copied");

            File.WriteAllText(a, "second content");
            File.Delete(b);
            var (third, c3) = Start(day.AddDays(2));
            var old = Directory.Exists(versions) ? Directory.GetFiles(versions, "a.txt", SearchOption.AllDirectories) : [];
            check(third.Status == RunStatus.Success && third.Files == 1 && File.ReadAllText(inMirror) == "second content", "mirror: changed file " + Text(c3));
            check(old.Length == 1 && File.ReadAllText(old[0]) == "first", "mirror: old content kept as version");
            check(File.Exists(Path.Combine(mirror, "sub", "b.txt")), "mirror: nothing is deleted at the target");

            var sets = BackupSets.List(data, storage.Id, [job], new HashSet<Guid>());
            check(sets is [{ Type: RunType.Mirror, Expires: null }], "mirror: one set that does not expire: " + sets.Count);
            using (var catalog = new Catalog(engine.CatalogFile(job.Id)))
            {
                long id = sets[0].RunId;
                check(catalog.Deleted(id).SetEquals([b]) && catalog.StateAt(id).Count == 2, "mirror: only the file gone from the source is marked");
                check(Retention.Expired(catalog.Runs(), job, storage.Id, day.AddYears(5)).Count == 0, "mirror: retention leaves it");
            }

            // A cloud target is not asked about what the catalog already has; a folder is.
            string lost = Path.Combine(mirror, "a.txt");
            File.Delete(lost);
            var cloud = new BackupEngine(data, BackupEngine.DefaultScheme) { Cloud = true };
            var trusted = new RunRecord { JobId = job.Id, JobName = job.Name, Type = RunType.Mirror, Started = day.AddDays(3) };
            cloud.Run(job, storage, trusted, new RunContext(default));
            check(trusted.Files == 0 && !File.Exists(lost), "mirror: the cloud run believes the catalog");
            var (looked, _) = Start(day.AddDays(4));
            check(looked.Files == 1 && File.Exists(lost), "mirror: a folder run copies what is missing");
            sets = BackupSets.List(data, storage.Id, [job], new HashSet<Guid>());

            // Restore and verify work from the plain files.
            var scope = Verifier.Scope(engine.CatalogFile(job.Id), storage.Id, manual: true, []);
            check(scope.Items.Count == 2 && scope.Items.All(i => new FileInfo(Path.Combine(target, i.Folder, i.Name)) is { Exists: true } f && f.Length == i.Size),
                "mirror: verify covers the current files: " + scope.Items.Count);
            string back = Path.Combine(root, "back");
            var restore = new RestoreJob
            {
                Name = "R", StorageId = storage.Id, SourceJobId = job.Id, RunId = sets[0].RunId, RunStarted = sets[0].Started, Target = back,
                Rules = [new() { Path = source, Kind = RuleKind.Include }],
            };
            var restored = new RunRecord { JobId = restore.Id, JobName = restore.Name, Restore = restore };
            var rc = new RunContext(default);
            new RestoreEngine(data).Run(restore, storage, restored, rc);
            check(restored.Status == RunStatus.Success && File.ReadAllText(Path.Combine(back, BackupEngine.RelativeName(a))) == "second content"
                && File.Exists(Path.Combine(back, BackupEngine.RelativeName(b))), "mirror: restore " + restored.Status + " " + Text(rc));

            var (later, c4) = Start(day.AddDays(20));
            check(later.Status == RunStatus.Success && Directory.GetFiles(mirror, "*", SearchOption.AllDirectories).Length == 3, "mirror: files stay, plus the catalog " + Text(c4));
            check(!Directory.Exists(versions) || Directory.GetFiles(versions, "*", SearchOption.AllDirectories).Length == 0, "mirror: old version expired");

            // Only the number limits: the two newest old contents stay.
            (job.VersionDays, job.VersionCount) = (0, 2);
            for (int i = 1; i <= 3; i++)
            {
                File.WriteAllText(a, "change " + new string('x', i));
                Start(day.AddDays(20).AddHours(i));
            }
            var kept = Directory.GetFiles(versions, "a.txt", SearchOption.AllDirectories).Select(File.ReadAllText).Order().ToList();
            check(kept.SequenceEqual(["change x", "change xx"]), "mirror: number of versions: " + string.Join(",", kept));

            // A folder where a file is needed: reported, nothing removed.
            File.WriteAllText(Path.Combine(source, "block"), "block");
            Directory.CreateDirectory(Path.Combine(mirror, "block"));
            var (blocked, c5) = Start(day.AddDays(21));
            check(blocked.Status == RunStatus.Warnings, "mirror: blocked file warns " + Text(c5));

            // A folder that holds something else is refused; a free one starts a new mirror and keeps the old files.
            Directory.CreateDirectory(Path.Combine(target, "Other"));
            File.WriteAllText(Path.Combine(target, "Other", "x"), "x");
            job.MirrorFolder = "Other";
            var (taken, c6) = Start(day.AddDays(22));
            check(taken.Status == RunStatus.Failed && Directory.GetFiles(Path.Combine(target, "Other")).Length == 1, "mirror: taken folder " + Text(c6));
            job.MirrorFolder = "D_Data";
            var (moved, c7) = Start(day.AddDays(23));
            check(File.Exists(Path.Combine(target, "D_Data", "a.txt")) && File.Exists(inMirror), "mirror: new folder " + Text(c7));
            check(BackupSets.List(data, storage.Id, [job], new HashSet<Guid>()) is [{ Folder: "D_Data" }], "mirror: one set for the new folder");

            // Two source folders keep their full paths.
            string second = Path.Combine(root, "second");
            Directory.CreateDirectory(second);
            File.WriteAllText(Path.Combine(second, "d.txt"), "d");
            job.Rules.Add(new() { Path = second, Kind = RuleKind.Include });
            Start(day.AddDays(24));
            check(File.Exists(Path.Combine(target, "D_Data", BackupEngine.RelativeName(Path.Combine(second, "d.txt"))))
                && File.Exists(Path.Combine(target, "D_Data", BackupEngine.RelativeName(a))), "mirror: several sources keep their paths");

            // Many small files and a big one go to a cloud side by side; everything arrives and is listed once.
            string bulk = Path.Combine(root, "bulk"), wideTarget = Path.Combine(root, "wide");
            string Name(int i) => Path.Combine("d" + i % 7, $"f{i}.txt");
            for (int i = 0; i < 60; i++)
            {
                Directory.CreateDirectory(Path.Combine(bulk, "d" + i % 7));
                File.WriteAllText(Path.Combine(bulk, Name(i)), "v1 " + i);
            }
            File.WriteAllBytes(Path.Combine(bulk, "big.bin"), new byte[9 << 20]);
            Directory.CreateDirectory(wideTarget);
            var far = new StorageTarget { Path = wideTarget };
            StorageProbe.Attach(far, true, []);
            var many = new JobDefinition { Name = "Many", StorageId = far.Id, Mirror = true, Rules = [new() { Path = bulk, Kind = RuleKind.Include }] };
            RunRecord Spread(int hour)
            {
                var record = new RunRecord { JobId = many.Id, JobName = many.Name, Type = RunType.Mirror, Started = day.AddHours(hour) };
                cloud.Run(many, far, record, new RunContext(default));
                return record;
            }
            var wide = Spread(1);
            var listed = new RunContext(default);
            cloud.Run(many, far, new RunRecord { JobId = many.Id, JobName = many.Name, Type = RunType.Mirror, Started = day.AddMinutes(90) }, listed);
            check(listed.Progress.Written is { Count: 1 }, "mirror: only what a run wrote is listed for the upload: " + listed.Progress.Written?.Count);
            string Mirrored(int i) => Path.Combine(wideTarget, "Many", Name(i));
            check(wide.Status == RunStatus.Success && wide.Files == 61 && Enumerable.Range(0, 60).All(i => File.ReadAllText(Mirrored(i)) == "v1 " + i),
                "mirror: copied side by side " + wide.Status + " " + wide.Files);
            for (int i = 0; i < 60; i++) File.WriteAllText(Path.Combine(bulk, Name(i)), "changed " + i);
            var rewritten = Spread(2);
            var unchanged = Spread(3);
            using (var catalog = new Catalog(cloud.CatalogFile(many.Id)))
                check(rewritten.Files == 60 && unchanged.Files == 0 && catalog.Versions().Count() == 60 && catalog.StateAt(catalog.Runs()[^1].Id).Count == 61
                    && Enumerable.Range(0, 60).All(i => File.ReadAllText(Mirrored(i)) == "changed " + i), "mirror: changed side by side " + rewritten.Files + " " + unchanged.Files);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
