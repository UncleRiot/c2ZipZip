using C2ZipZip.Core;

// Restores from the cloud: which ZIPs are downloaded first, and what the diagnosis makes of the times.
static class StagingChecks
{
    private const long GB = 1L << 30;

    public static void Run(Action<bool, string> check)
    {
        L.Select("en");
        Advice(check);
        Restores(check);
    }

    // Made-up times with a known answer.
    private static void Advice(Action<bool, string> check)
    {
        ZipUse zip = null!;
        RestoreDiagnosis Direct(bool on, int percent, int needed, double share, double request, int? done = null)
        {
            var diagnosis = new RestoreDiagnosis(new(on, percent, ""));
            zip = new ZipUse(2 * GB, "", 10_000, needed, share);
            diagnosis.Use(zip);
            diagnosis.Loaded(null, 0.4, 0.1, 15 << 20); // 50 MB/s
            for (int i = 0; i < (done ?? needed); i++) diagnosis.Direct(zip, request, 0, 1000);
            return diagnosis;
        }
        RestoreDiagnosis Staged(int percent, int files, int needed, double share, double speed)
        {
            var diagnosis = new RestoreDiagnosis(new(true, percent, ""));
            zip = new ZipUse(2 * GB, "", files, needed, share) { Staged = true };
            diagnosis.Use(zip);
            diagnosis.Loaded(zip, 0.3 + 2 * GB / speed, 0.3, 2 * GB);
            diagnosis.Unpacked(1);
            return diagnosis;
        }
        var high = Direct(true, 25, 1000, 0.1, 0.3).Show(finished: true);
        check(high.Advice && high.Bottleneck == L.Text("DiagLower", 10), "many small files read one by one: " + high.Bottleneck + " / " + high.Indicator);
        check(Direct(true, 25, 1000, 0.1, 0.3, done: 30).Show(zip) is { Advice: true } early && early.Bottleneck == high.Bottleneck, "the advice comes while the ZIP is still being read");
        var off = Direct(false, 25, 5000, 0.5, 0.3).Show(finished: true);
        check(off.Advice && off.Bottleneck == L.Text("DiagSwitchOn", 25), "staging off: " + off.Bottleneck);
        var low = Staged(25, 10, 3, 0.3, 5 << 20).Show(finished: true);
        check(low.Advice && low.Bottleneck == L.Text("DiagRaise", 35), "a few big files, whole ZIP loaded: " + low.Bottleneck + " / " + low.Indicator);
        var fits = Staged(25, 10_000, 9_000, 0.9, 5 << 20).Show(finished: true);
        check(!fits.Advice && fits.Staging == L.Text("DiagStagedFits", 1, 1, 25) && fits.Bottleneck.StartsWith("Download"), "threshold fits: " + fits.Staging + " / " + fits.Bottleneck);
        var few = Direct(true, 25, 20, 0.002, 0.3).Show(finished: true);
        check(!few.Advice && few.Bottleneck.StartsWith("Single requests"), "a few files are fine as they are: " + few.Bottleneck);
        var brief = Direct(true, 25, 3, 0.001, 0.3);
        check(brief.Show(finished: true).Bottleneck == L.Text("DiagTooShort") && brief.Show().Bottleneck == L.Text("DiagMeasuring"), "no verdict on a short run");
        check(high.Indicator == "R1 S25>10 Z0+1 G2048/10000 N10-10 V50 L300 T0-300-0-0-0 X259", "indicator: " + high.Indicator);
        var disk = new RestoreDiagnosis(null);
        disk.Direct(null, 1, 8, 900 << 20);
        disk.Written(2, 900 << 20);
        check(disk.Show(finished: true) is { Advice: false, Indicator: "R1 Slocal T0-0-9-0-2" } view && view.Staging == L.Text("DiagNoCloud") && view.Bottleneck == L.Text("DiagRead", "100 MB"), "a disk needs no staging");
    }

    private static void Restores(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("c2zipzip-staging").FullName;
        try
        {
            string source = Path.Combine(root, "source"), folder = Path.Combine(root, "staging"), data = Path.Combine(root, "catalog");
            Directory.CreateDirectory(source);
            var bytes = new byte[20_000];
            for (int i = 0; i < 20; i++) { new Random(i).NextBytes(bytes); File.WriteAllBytes(Path.Combine(source, $"{i:00}.bin"), bytes); }
            var storage = new StorageTarget { Path = Directory.CreateDirectory(Path.Combine(root, "cloud")).FullName, MaxZipGb = 210_000.0 / GB };
            StorageProbe.Attach(storage, true, []);
            var job = new JobDefinition { Name = "S", StorageId = storage.Id, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
            var backup = new RunContext(default);
            new BackupEngine(data, BackupEngine.DefaultScheme).Run(job, storage, new RunRecord { JobId = job.Id, JobName = "S", Type = RunType.Full, Started = DateTime.Now }, backup);
            var set = BackupSets.List(data, storage.Id, [job], new HashSet<Guid>())[0];
            string[] zips = Directory.GetFiles(backup.Progress.Target, "*.zip").Order().ToArray();
            check(zips.Length == 2, "staging: two ZIPs, not " + zips.Length);

            int number = 0;
            string to = "";
            (RunRecord Record, RunContext Context) Restore(StagingOptions? options, Action<RestoreJob>? change = null, CancellationToken token = default)
            {
                var restore = new RestoreJob { Name = "R", StorageId = storage.Id, SourceJobId = job.Id, RunId = set.RunId, RunStarted = set.Started,
                    Target = Path.Combine(root, "back" + number++), KeepStructure = false, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
                change?.Invoke(restore);
                to = restore.Target;
                var (record, context) = (new RunRecord { JobId = restore.Id, JobName = "R", Restore = restore }, new RunContext(token));
                new RestoreEngine(data, options).Run(restore, storage, record, context);
                return (record, context);
            }
            bool Good(int files) => Directory.GetFiles(to).Length == files && Directory.GetFiles(to).All(f => File.ReadAllBytes(f).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(source, Path.GetFileName(f)))));
            bool Empty() => !Directory.Exists(folder) || Directory.GetFiles(folder).Length == 0;
            string Zips(RunContext c) => c.Progress.Diagnosis!.Indicator.Split(' ').FirstOrDefault(p => p[0] == 'Z') ?? "-";
            string Text(RunContext c) => string.Join(" | ", c.Messages.Select(m => m.Text));

            var (r1, c1) = Restore(new(true, 25, folder));
            check(r1.Status == RunStatus.Success && Good(20) && Zips(c1) == "Z2+0" && Empty(), "whole set: both ZIPs staged, nothing left: " + Zips(c1) + " " + Text(c1));
            check(c1.Progress is { TargetFile: "", TargetMaxBytes: null }, "staging: no download shown after the run");
            var (_, c2) = Restore(new(false, 25, folder));
            check(Good(20) && Zips(c2) == "Z0+2", "staging off: " + Zips(c2));
            var (_, c3) = Restore(null);
            check(Good(20) && c3.Progress.Diagnosis!.Indicator.StartsWith("R1 Slocal"), "a disk is read directly");

            // Two files of the first ZIP: 2 of 10 or 11 are below 25 but above 10 percent; one file never.
            void Two(RestoreJob r) => r.Rules = [new() { Path = Path.Combine(source, "00.bin"), Kind = RuleKind.Include }, new() { Path = Path.Combine(source, "01.bin"), Kind = RuleKind.Include }];
            var (_, c4) = Restore(new(true, 25, folder), Two);
            check(Good(2) && Zips(c4) == "Z0+1", "below the threshold: " + Zips(c4));
            var (_, c5) = Restore(new(true, 10, folder), Two);
            check(Good(2) && Zips(c5) == "Z1+0", "above the threshold: " + Zips(c5));
            var (_, c6) = Restore(new(true, 1, folder), r => r.Rules = [new() { Path = Path.Combine(source, "00.bin"), Kind = RuleKind.Include }]);
            check(Good(1) && Zips(c6) == "Z0+1", "a single file is never staged: " + Zips(c6));

            // Files that are already there are not downloaded again.
            string full = Path.Combine(root, "back0");
            var (r7, c7) = Restore(new(true, 25, folder), r => r.Target = full);
            check(r7.Files == 0 && Zips(c7) == "Z0+0", "nothing to do, nothing downloaded: " + Zips(c7));

            // Leftovers of a crash go away, other files stay.
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "old.zip.c2zz-stage"), "x");
            File.WriteAllText(Path.Combine(folder, "mine.txt"), "x");
            Restore(new(true, 25, folder));
            check(Directory.GetFiles(folder).Select(Path.GetFileName).SequenceEqual(["mine.txt"]), "only own leftovers are removed");

            // An unusable staging folder does not stop the restore.
            var (r8, c8) = Restore(new(true, 25, Path.Combine(folder, "mine.txt")));
            check(r8.Status == RunStatus.Success && Good(20) && Zips(c8) == "Z0+2" && c8.Messages.Count == 2, "falls back to direct reading: " + Zips(c8) + " " + Text(c8));

            // Canceled in the middle of a download: nothing stays behind.
            using (var cancel = new CancellationTokenSource())
            {
                cancel.Cancel();
                check(Restore(new(true, 25, folder), token: cancel.Token).Record.Status == RunStatus.Canceled && Directory.GetFiles(folder).Length == 1, "staging canceled");
            }

            // A damaged ZIP: noticed by its checksum, the intact files still come back.
            var broken = File.ReadAllBytes(zips[0]);
            broken[5_000] ^= 0xFF;
            File.WriteAllBytes(zips[0], broken);
            var (r9, c9) = Restore(new(true, 25, folder));
            check(r9.Status == RunStatus.Warnings && Good(19) && Zips(c9) == "Z1+1", "damaged ZIP: " + r9.Status + " " + Zips(c9) + " " + Text(c9));

            string log = Path.Combine(root, "log.html");
            HtmlLog.Write(log, r9, c9.Progress, c9.Messages);
            check(File.ReadAllText(log).Contains(c9.Progress.Diagnosis!.Indicator.Replace(">", "&gt;")), "the log holds the indicator");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
