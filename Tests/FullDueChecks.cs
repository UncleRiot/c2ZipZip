using C2ZipZip.Core;

// A new full backup after a number of days or of incremental backups.
static class FullDueChecks
{
    public static void Run(Action<bool, string> check)
    {
        L.Select("en");
        // Runs on the given days; F or I for what each of them became.
        string Runs(int days, int count, int[] on, bool keep = false, int cancel = -1)
        {
            string root = Directory.CreateTempSubdirectory("c2zipzip-due").FullName;
            try
            {
                string source = Path.Combine(root, "source"), target = Path.Combine(root, "target");
                Directory.CreateDirectory(source);
                Directory.CreateDirectory(target);
                File.WriteAllText(Path.Combine(source, "a.txt"), "a");
                var storage = new StorageTarget { Path = target };
                StorageProbe.Attach(storage, true, []);
                var job = new JobDefinition { Name = "Due", StorageId = storage.Id, FullAfterDays = days, FullAfterIncrementals = count, Rules = [new() { Path = source, Kind = RuleKind.Include }] };
                var engine = new BackupEngine(Path.Combine(root, "data"), BackupEngine.DefaultScheme);
                string result = "";
                for (int i = 0; i < on.Length; i++)
                {
                    // Each start a minute earlier in the day than the one before.
                    var started = new DateTime(2026, 1, 1, 12, 0, 0).AddDays(on[i]).AddMinutes(-i);
                    bool asks = engine.AskBeforeFull(job, storage, started) is not null;
                    using var stop = new CancellationTokenSource();
                    if (i == cancel) stop.Cancel();
                    var record = new RunRecord { JobId = job.Id, JobName = job.Name, Type = RunType.Incremental, Started = started };
                    var context = new RunContext(stop.Token) { KeepIncremental = keep };
                    engine.Run(job, storage, record, context);
                    result += record.Type == RunType.Full ? "F" : "I";
                    bool noted = context.Messages.Any(m => m.Text.Contains("limit"));
                    check(asks == noted && (i == 0 || keep || asks == (record.Type == RunType.Full)), $"question and log agree at run {i}: {result}");
                }
                return result;
            }
            finally { Directory.Delete(root, recursive: true); }
        }
        void Is(string expected, string result, string name) => check(result == expected, $"{name}: {result} instead of {expected}");

        Is("FIIII", Runs(0, 0, [0, 4, 18, 400, 900]), "no limit");
        Is("FIIFIF", Runs(30, 0, [0, 4, 29, 30, 59, 60]), "after 30 days");
        Is("FIIFIIF", Runs(0, 2, [0, 1, 2, 3, 4, 5, 6]), "after 2 incrementals");
        Is("FIFIIF", Runs(10, 2, [0, 1, 10, 11, 12, 13]), "whichever comes first");
        Is("FIII", Runs(0, 1, [0, 1, 2, 3], keep: true), "incremental anyway");
        Is("FIIIF", Runs(0, 2, [0, 1, 2, 3, 4], cancel: 1), "a canceled one does not count");
    }
}
