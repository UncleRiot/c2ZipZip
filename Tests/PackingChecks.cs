using System.IO.Compression;
using C2ZipZip.Core;

// Files that are packed already are stored as they are, and no level lets a ZIP grow too big.
static class PackingChecks
{
    public static void Run(Action<bool, string> check)
    {
        L.Select("en");
        byte[] Noise(int size, int seed) { var data = new byte[size]; new Random(seed).NextBytes(data); return data; }
        byte[] Text(int size) => Enumerable.Range(0, size).Select(i => (byte)("the quick brown fox "[i % 20] + i / 5000 % 3)).ToArray();
        bool Worth(byte[] data) { using var s = new MemoryStream(data); bool pack = Packing.IsWorthIt(s, data.Length); check(s.Position == 0, "back at the beginning"); return pack; }
        check(!Worth(Noise(3_000_000, 1)), "noise is not packed");
        check(Worth(Text(3_000_000)), "text is packed");
        check(Worth([.. Noise(2_000_000, 1), .. new byte[2_000_000]]), "a half empty image is packed");
        check(Worth([]) && Worth(Noise(1000, 1)), "small files are packed without a look");
        check(!Worth(Noise(20_000, 1)) && Worth(Text(20_000)), "smaller samples for smaller files");

        foreach (var level in new[] { Compression.Fast, Compression.Normal, Compression.Maximum })
        {
            string root = Directory.CreateTempSubdirectory("c2zipzip-pack").FullName;
            try
            {
                string source = Path.Combine(root, "source"), target = Path.Combine(root, "target"), data = Path.Combine(root, "data"), back = Path.Combine(root, "back");
                foreach (string folder in new[] { source, target, back }) Directory.CreateDirectory(folder);
                const int Max = 4_000_000;
                // Several blocks, several ZIPs, exact block sizes, and many that are packed although nothing is gained.
                File.WriteAllBytes(Path.Combine(source, "split.bin"), Noise(9_300_001, 2));
                File.WriteAllBytes(Path.Combine(source, "split.txt"), Text(9_300_001));
                // Bytes above 143 cost the fastest level 9 bits each.
                File.WriteAllBytes(Path.Combine(source, "worst.bin"), Noise(9_000_000, 3).Select((b, i) => (byte)(144 + b % 112)).ToArray());
                File.WriteAllBytes(Path.Combine(source, "block1.bin"), Noise(1 << 20, 4));
                File.WriteAllBytes(Path.Combine(source, "block2.bin"), Noise(2 << 20, 5));
                File.WriteAllBytes(Path.Combine(source, "block2a.bin"), Noise((2 << 20) + 1, 6));
                File.WriteAllBytes(Path.Combine(source, "empty.bin"), []);
                for (int i = 0; i < 600; i++) File.WriteAllBytes(Path.Combine(source, $"small{i:000}.bin"), Noise(16_000 + i % 300, 10 + i));

                var storage = new StorageTarget { Path = target, MaxZipGb = (double)Max / (1L << 30) };
                StorageProbe.Attach(storage, true, []);
                var job = new JobDefinition { Name = "Pack", StorageId = storage.Id, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
                job.Full.Compression = level;
                var record = new RunRecord { JobId = job.Id, JobName = job.Name, Type = RunType.Full, Started = new(2026, 1, 1) };
                var context = new RunContext(default);
                new BackupEngine(data, BackupEngine.DefaultScheme).Run(job, storage, record, context);
                check(record.Status == RunStatus.Success, $"{level}: " + string.Join(" | ", context.Messages.Select(m => m.Text)));

                var zips = Directory.GetFiles(context.Progress.Target, "*.zip");
                long biggest = zips.Max(z => new FileInfo(z).Length);
                check(biggest <= Max, $"{level}: no ZIP above the maximum ({biggest})");
                var entries = zips.SelectMany(z => { using var zip = ZipFile.OpenRead(z); return zip.Entries.Select(e => (e.FullName, e.Length, e.CompressedLength)).ToList(); }).ToList();
                check(entries.Where(e => e.FullName.Contains("split.bin") || e.FullName.Contains("block")).All(e => e.Length == e.CompressedLength), $"{level}: packed files are stored");
                check(entries.Where(e => e.FullName.Contains("split.txt")).All(e => e.CompressedLength < e.Length / 4), $"{level}: text is packed");

                var set = BackupSets.List(data, storage.Id, [job], new HashSet<Guid>())[0];
                var restore = new RestoreJob { Name = "R", StorageId = storage.Id, SourceJobId = job.Id, RunId = set.RunId, RunStarted = set.Started, Target = back, Rules = job.Rules };
                new RestoreEngine(data).Run(restore, storage, new() { JobId = restore.Id, JobName = "R", Restore = restore }, new RunContext(default));
                var restored = Directory.GetFiles(back, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetFileName(f), File.ReadAllBytes);
                var wrong = Directory.GetFiles(source).Where(f => !restored.TryGetValue(Path.GetFileName(f), out var b) || !b.AsSpan().SequenceEqual(File.ReadAllBytes(f))).Select(Path.GetFileName).ToList();
                check(wrong.Count == 0 && restored.Count == Directory.GetFiles(source).Length, $"{level}: restore equals source: " + string.Join(", ", wrong));
            }
            catch (Exception ex) { check(false, level + ": " + ex); }
            finally { Directory.Delete(root, recursive: true); }
        }

        // Canceled in the middle of a big file: the source is free again at once.
        string place = Directory.CreateTempSubdirectory("c2zipzip-pack").FullName;
        try
        {
            string source = Path.Combine(place, "source"), target = Path.Combine(place, "target");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(target);
            string file = Path.Combine(source, "big.txt");
            File.WriteAllBytes(file, Text(200_000_000));
            var storage = new StorageTarget { Path = target };
            StorageProbe.Attach(storage, true, []);
            var job = new JobDefinition { Name = "Cancel", StorageId = storage.Id, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
            using var cancel = new CancellationTokenSource();
            var context = new RunContext(cancel.Token);
            var record = new RunRecord { JobId = job.Id, JobName = job.Name, Type = RunType.Full, Started = new(2026, 1, 1) };
            using var watch = new Timer(_ => { if (context.Progress.Bytes > 5_000_000) cancel.Cancel(); }, null, 0, 1);
            new BackupEngine(Path.Combine(place, "data"), BackupEngine.DefaultScheme).Run(job, storage, record, context);
            check(record.Status == RunStatus.Canceled && record.Bytes < 200_000_000, "canceled inside a file: " + record.Status);
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None)) { }
            check(!Directory.EnumerateFiles(target, "*.part", SearchOption.AllDirectories).Any(), "nothing unfinished after a cancel");
        }
        catch (Exception ex) { check(false, "cancel inside a file: " + ex); }
        finally { Directory.Delete(place, recursive: true); }
    }
}
