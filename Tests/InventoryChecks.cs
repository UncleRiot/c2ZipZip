using C2ZipZip.Core;

static class InventoryChecks
{
    public static void Run(Action<bool, string> check)
    {
        check(Format.Duration(TimeSpan.FromSeconds(5)).StartsWith("5 ") && Format.Duration(new TimeSpan(1, 0, 0, 2)).Split(' ').Length == 8, "duration reads in words");
        foreach (var compression in new[] { Compression.Normal, Compression.Off })
        {
            string root = Directory.CreateTempSubdirectory("c2zipzip-inventory").FullName;
            try
            {
                string source = Path.Combine(root, "source"), target = Path.Combine(root, "target"), catalogs = Path.Combine(root, "catalog");
                Directory.CreateDirectory(source);
                Directory.CreateDirectory(target);
                File.WriteAllText(Path.Combine(source, "a.txt"), "x");
                File.WriteAllBytes(Path.Combine(source, "big.bin"), new byte[20000]);
                var storage = new StorageTarget { Path = target, MaxZipGb = 0.00001 };
                StorageProbe.Attach(storage, true, []);
                var job = new JobDefinition { Name = "Inv", StorageId = storage.Id, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
                job.Full.Compression = job.Incremental.Compression = compression;
                var engine = new BackupEngine(catalogs, BackupEngine.DefaultScheme);
                RunType Backup(RunType type)
                {
                    var record = new RunRecord { JobId = job.Id, JobName = job.Name, Type = type, Started = DateTime.Now };
                    engine.Run(job, storage, record, new RunContext(default));
                    return record.Type;
                }
                Backup(RunType.Full);
                File.WriteAllText(Path.Combine(source, "b.txt"), "yy");
                Backup(RunType.Incremental);
                List<BackupSet> Sets() => BackupSets.List(catalogs, storage.Id, [job], new HashSet<Guid>());
                var before = Sets();
                List<string> Inventorize() => Inventory.Run(catalogs, storage, [storage], [job], "_");
                string mode = compression.ToString();

                Directory.Delete(catalogs, recursive: true);
                Inventorize();
                check(Sets().Count == 2 && Sets().Sum(s => s.Original) == before.Sum(s => s.Original), mode + ": from the catalog copy");

                Directory.Delete(catalogs, recursive: true);
                foreach (string copy in Directory.EnumerateFiles(target, Catalog.TargetName, SearchOption.AllDirectories)) File.Delete(copy);
                Inventorize();
                var rebuilt = Sets();
                check(rebuilt.Count == 2 && rebuilt.Select(s => s.Type).Order().SequenceEqual([RunType.Full, RunType.Incremental]), mode + ": types from the folders");
                check(rebuilt.Sum(s => s.Original) == before.Sum(s => s.Original), mode + ": every file and its size");
                using (var catalog = new Catalog(engine.CatalogFile(job.Id)))
                    check(catalog.Files(rebuilt.Single(s => s.Type == RunType.Full).RunId).Any(f => f.Path == Path.Combine(source, "big.bin") && f.State.Size == 20000), mode + ": source paths");
                Inventorize();
                check(Sets().Count == 2, mode + ": twice adds nothing");
                check(Backup(RunType.Incremental) == RunType.Full, mode + ": full backup after a rebuild");
                check(Backup(RunType.Incremental) == RunType.Incremental, mode + ": then incremental again");

                // The storage was set up again without its marker and has a new id.
                File.Delete(Path.Combine(target, StorageProbe.MarkerName));
                storage.Id = Guid.NewGuid();
                job.StorageId = storage.Id;
                StorageProbe.Attach(storage, true, []);
                Inventorize();
                check(Sets().Count == 4, mode + ": runs follow the new storage");
            }
            finally { Directory.Delete(root, recursive: true); }
        }
    }
}
