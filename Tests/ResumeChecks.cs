using C2ZipZip.Core;

// A storage that goes away in the middle of a backup, for a moment or for good.
static class ResumeChecks
{
    private const int NoSuchDevice = unchecked((int)0x800701B1); // 433

    // Writes to the disk until the limit; then the drive is gone, with an unfinished file left on it.
    private sealed class FailingStream(string file, long limit, Action lost) : Stream
    {
        private readonly FileStream _file = new(file, FileMode.CreateNew);
        private bool _lost;
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (!_lost && _file.Position + buffer.Length > limit) { _lost = true; _file.Dispose(); lost(); }
            if (_lost) throw new IOException("no such device", NoSuchDevice);
            _file.Write(buffer);
        }
        protected override void Dispose(bool disposing) { if (!_lost) _file.Dispose(); base.Dispose(disposing); }
        public override void Flush() { if (_lost) throw new IOException("no such device", NoSuchDevice); _file.Flush(); }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    public static void Run(Action<bool, string> check)
    {
        L.Select("en");
        // Away in the first ZIP, away in the fourth one.
        Case(check, "retry first zip", (Setup s) =>
        {
            var (record, context) = s.Backup(failAt: [1]);
            check(record.Status == RunStatus.Warnings && context.Messages.Any(m => m.Text.Contains("continued automatically")), "retry in the first ZIP: " + s.Text(context));
            s.Complete(check, "retry in the first ZIP");
        });
        Case(check, "retry later", (Setup s) =>
        {
            var (record, context) = s.Backup(failAt: [4, 6]);
            check(record.Status == RunStatus.Warnings && record.Files == Setup.Count && context.Messages.Count(m => m.Text.Contains("continued automatically")) == 2, "retry twice: " + record.Files + " " + s.Text(context));
            s.Complete(check, "retry twice");
            var (next, _) = s.Backup(RunType.Incremental);
            check(next is { Type: RunType.Incremental, Status: RunStatus.Success, Files: 0 }, "nothing left after a retry");
        });
        // Always failing at the same place ends the run.
        Case(check, "no progress", (Setup s) =>
        {
            var (record, _) = s.Backup(failAt: [3, 4, 5, 6, 7, 8, 9, 10], alwaysAt: 3);
            check(record.Status == RunStatus.Failed, "gives up without progress: " + record.Status);
        });
        Case(check, "cancel while waiting", (Setup s) =>
        {
            using var cancel = new CancellationTokenSource(700);
            var (record, _) = s.Backup(failAt: [3], away: 3000, token: cancel.Token);
            check(record.Status == RunStatus.Canceled, "cancel while waiting: " + record.Status);
            s.Return();
        });

        // Gone for good: the next run completes the same set.
        Case(check, "continue", (Setup s) =>
        {
            var (broken, c1) = s.Backup(failAt: [5], wait: 0);
            check(broken.Status == RunStatus.Failed && c1.Messages.Any(m => m.Text.Contains("no such device")), "breaks off without waiting: " + s.Text(c1));
            int done = s.Zips(c1).Length;
            check(done == 4, "finished ZIPs stay: " + done);
            var before = s.Zips(c1).ToDictionary(z => z, File.GetLastWriteTimeUtc);
            // Changed, deleted and new since then.
            File.WriteAllBytes(s.FileName(0), new byte[1234]);
            File.Delete(s.FileName(1));
            File.WriteAllText(Path.Combine(s.Source, "new.txt"), "new");
            var (after, c2) = s.Backup(RunType.Incremental);
            check(after is { Type: RunType.Full, Status: RunStatus.Success } && after.Files < Setup.Count, "continued as a full backup: " + after.Files + " " + s.Text(c2));
            check(c2.Progress.Target == c1.Progress.Target && c2.Messages.Any(m => m.Text.Contains("taken over")), "same folder is used");
            check(before.Skip(1).All(z => File.GetLastWriteTimeUtc(z.Key) == z.Value), "finished ZIPs are not written again");
            check(BackupSets.List(s.Data, s.Storage.Id, [s.Job], new HashSet<Guid>()) is [{ IsComplete: true } set] && set.Started == after.Started, "one complete set");
            s.Complete(check, "continued");
        });
        // The progress counts the whole set, the bytes only this run.
        Case(check, "progress", (Setup s) =>
        {
            long all = Directory.GetFiles(s.Source).Sum(f => new FileInfo(f).Length);
            var (first, _) = s.Backup(failAt: [2, 4]);
            check(first.KeptBytes == 0 && first.Bytes == all && first.TotalBytes == all, $"a retry takes nothing over: {first.KeptBytes} {first.Bytes} {first.TotalBytes}");
        });
        Case(check, "progress of a continued run", (Setup s) =>
        {
            s.Backup(failAt: [5], wait: 0);
            s.Fill(0, 500); // changed, so taken over in vain
            File.Delete(s.FileName(1));
            long all = Directory.GetFiles(s.Source).Sum(f => new FileInfo(f).Length);
            var (broken, _) = s.Backup(failAt: [4], wait: 0);
            check(broken.TotalBytes == all && broken.KeptBytes > all / 5 && broken.Percent > 100.0 * broken.KeptBytes / all, $"percent of the whole set: {broken.Percent} {broken.KeptBytes} {broken.TotalBytes}/{all}");
            var (after, _) = s.Backup(failAt: [2]);
            check(after.KeptBytes > broken.KeptBytes && after.KeptBytes + after.Bytes == all && after.TotalBytes == all, $"taken over and written make the whole set: {after.KeptBytes} + {after.Bytes} = {after.TotalBytes}/{all}");
        });
        Case(check, "damaged zip", (Setup s) =>
        {
            var (_, c1) = s.Backup(failAt: [5], wait: 0);
            string last = s.Zips(c1)[^1];
            var bytes = File.ReadAllBytes(last);
            bytes[bytes.Length / 2] ^= 1;
            File.WriteAllBytes(last, bytes);
            File.Delete(s.Zips(c1)[1]);
            var (after, c2) = s.Backup(RunType.Full);
            check(after.Status == RunStatus.Success, "continued with damaged ZIPs: " + s.Text(c2));
            s.Complete(check, "damaged ZIPs are replaced");
        });
        Case(check, "locked", (Setup s) =>
        {
            s.Backup(failAt: [5], wait: 0);
            string file = s.FileName(0);
            var old = File.ReadAllBytes(file);
            File.WriteAllBytes(file, new byte[99]);
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None)) s.Backup(RunType.Full);
            check(s.Restored().TryGetValue(s.Relative(file), out var kept) && kept.SequenceEqual(old), "older version of a locked file stays");
        });
        Case(check, "switched off", (Setup s) =>
        {
            s.Backup(failAt: [5], wait: 0);
            var (after, c2) = s.Backup(RunType.Full, resume: false);
            check(after.Files == Setup.Count && !c2.Messages.Any(m => m.Text.Contains("taken over")), "continuing can be switched off");
        });
        // A big file over several ZIPs, broken off inside.
        Case(check, "split file", (Setup s) =>
        {
            var big = new byte[350_000];
            new Random(5).NextBytes(big);
            File.WriteAllBytes(Path.Combine(s.Source, "f05a.bin"), big);
            s.Backup(failAt: [6], wait: 0);
            var (after, c2) = s.Backup(RunType.Full);
            check(after.Status == RunStatus.Success, "split file: " + s.Text(c2));
            s.Complete(check, "split file");
        });
        // Copies without compression, cancelled in the middle; and an incremental that breaks off.
        Case(check, "plain copy", (Setup s) =>
        {
            s.Job.Full.Compression = Compression.Off;
            var (broken, c1) = s.Backup(cancelAfter: 5);
            check(broken.Status == RunStatus.Canceled, "plain copy canceled: " + broken.Status);
            var (after, c2) = s.Backup(RunType.Full);
            check(after.Status == RunStatus.Success && after.Files < Setup.Count && c2.Progress.Target == c1.Progress.Target, "plain copy continued: " + after.Files + " " + s.Text(c2));
            s.Complete(check, "plain copy");
        });
        Case(check, "incremental", (Setup s) =>
        {
            s.Backup();
            for (int i = 0; i < Setup.Count; i++) s.Fill(i, 100 + i);
            File.Delete(s.FileName(3));
            var (broken, c1) = s.Backup(RunType.Incremental, failAt: [4], wait: 0);
            check(broken is { Type: RunType.Incremental, Status: RunStatus.Failed }, "incremental breaks off");
            var (after, c2) = s.Backup(RunType.Incremental);
            check(after is { Type: RunType.Incremental, Status: RunStatus.Success } && after.Files < Setup.Count - 1 && c2.Progress.Target == c1.Progress.Target, "incremental continued: " + after.Files + " " + s.Text(c2));
            s.Complete(check, "incremental");
        });
    }

    private static void Case(Action<bool, string> check, string name, Action<Setup> run)
    {
        string root = Directory.CreateTempSubdirectory("c2zipzip-resume").FullName;
        try { run(new Setup(root)); }
        catch (Exception ex) { check(false, name + ": " + ex); }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class Setup
    {
        public const int Count = 20;
        private readonly string _root;
        private DateTime _started = new(2026, 1, 1, 10, 0, 0);
        public string Source { get; }
        public string Data { get; }
        public StorageTarget Storage { get; }
        public JobDefinition Job { get; }

        public Setup(string root)
        {
            _root = root;
            (Source, Data) = (Path.Combine(root, "source"), Path.Combine(root, "data"));
            string target = Path.Combine(root, "target");
            Directory.CreateDirectory(Source);
            Directory.CreateDirectory(target);
            for (int i = 0; i < Count; i++) Fill(i, i);
            Storage = new() { Path = target, MaxZipGb = 100_000.0 / (1L << 30) };
            StorageProbe.Attach(Storage, true, []);
            Job = new() { Name = "Test", StorageId = Storage.Id, Rules = [new() { Path = Source, Kind = RuleKind.Include }] };
        }

        public string FileName(int i) => Path.Combine(Source, $"f{i:00}.bin");
        public string Relative(string file) => Path.GetRelativePath(Source, file);
        // Two of them fill a ZIP.
        public void Fill(int i, int seed) { var data = new byte[40_000 + seed]; new Random(seed).NextBytes(data); File.WriteAllBytes(FileName(i), data); }

        public void Return() { if (Directory.Exists(Storage.Path + "-gone")) Directory.Move(Storage.Path + "-gone", Storage.Path); }

        /// <summary>failAt: which of the created ZIPs, counted over the whole run, loses the drive.</summary>
        public (RunRecord, RunContext) Backup(RunType type = RunType.Full, int[]? failAt = null, int alwaysAt = 0, int wait = 1, int away = 300, bool resume = true,
            int cancelAfter = 0, CancellationToken token = default)
        {
            int created = 0;
            var back = new List<Task>();
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
            var engine = new BackupEngine(Data, BackupEngine.DefaultScheme)
            {
                Recovery = new(wait, resume),
                Settle = TimeSpan.FromMilliseconds(50),
                CreateZip = file => failAt?.Contains(++created) == true || alwaysAt > 0 && file.Contains($"_{alwaysAt:000}.zip")
                    ? new FailingStream(file, 50_000, () =>
                    {
                        Directory.Move(Storage.Path, Storage.Path + "-gone");
                        if (away < 3000) back.Add(Task.Run(async () => { await Task.Delay(away); Return(); }));
                    })
                    : new FileStream(file, FileMode.CreateNew),
            };
            var record = new RunRecord { JobId = Job.Id, JobName = Job.Name, Type = type, Started = _started = _started.AddMinutes(1) };
            var context = new RunContext(cancel.Token);
            using var watch = cancelAfter == 0 ? null : new Timer(_ => { if (context.Progress.Files >= cancelAfter) cancel.Cancel(); }, null, 0, 1);
            if (cancelAfter > 0) for (int i = 0; i < Count; i++) { var data = new byte[4_000_000]; new Random(i).NextBytes(data); File.WriteAllBytes(FileName(i), data); }
            engine.Run(Job, Storage, record, context);
            Task.WaitAll(back);
            return (record, context);
        }

        public string Text(RunContext c) => string.Join(" | ", c.Messages.Select(m => m.Text));
        public string[] Zips(RunContext c) => Directory.GetFiles(c.Progress.Target, "*.zip").Order().ToArray();

        public Dictionary<string, byte[]> Restored()
        {
            string to = Path.Combine(_root, "restored" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(to);
            var set = BackupSets.List(Data, Storage.Id, [Job], new HashSet<Guid>())[0];
            var restore = new RestoreJob
            {
                Name = "R", StorageId = Storage.Id, SourceJobId = Job.Id, RunId = set.RunId, RunStarted = set.Started, Target = to,
                Rules = [new() { Path = Source, Kind = RuleKind.Include }],
            };
            new RestoreEngine(Data).Run(restore, Storage, new() { JobId = restore.Id, JobName = "R", Restore = restore }, new RunContext(default));
            return Directory.GetFiles(to, "*", SearchOption.AllDirectories).ToDictionary(f => f[(f.LastIndexOf(@"\source\", StringComparison.Ordinal) + 8)..], File.ReadAllBytes);
        }

        /// <summary>What comes back is exactly the source, and nothing unfinished or unlisted is left.</summary>
        public void Complete(Action<bool, string> check, string name)
        {
            var back = Restored();
            var source = Directory.GetFiles(Source).ToDictionary(Relative, File.ReadAllBytes);
            check(back.Count == source.Count && source.All(s => back.TryGetValue(s.Key, out var data) && data.SequenceEqual(s.Value)), $"{name}: restore equals source ({back.Count}/{source.Count})");
            check(!Directory.EnumerateFiles(Storage.Path, "*.part", SearchOption.AllDirectories).Any(), name + ": no unfinished files");
            using var catalog = new Catalog(Path.Combine(Data, Job.Id + ".db"));
            foreach (var run in catalog.Runs().Where(r => r.IsComplete))
            {
                string folder = Path.Combine(Storage.Path, run.Folder);
                var listed = catalog.Stored(run.Id).Select(f => f.Name.Replace('/', '\\')).Order().ToList();
                var there = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f)).Order().ToList();
                check(listed.SequenceEqual(there, StringComparer.OrdinalIgnoreCase), $"{name}: catalog lists exactly the files ({listed.Count}/{there.Count})");
            }
        }
    }
}
