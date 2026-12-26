using C2ZipZip.Core;

static class IgnoreChecks
{
    public static void Run(Action<bool, string> check)
    {
        var job = new JobDefinition { Rules = [new() { Path = @"C:\Daten", Kind = RuleKind.Include }] };
        const string db = @"C:\Daten\Firefox\Profiles\a\x.db";
        check(!Selection.IsIgnored(job, db, false, true), "nothing is ignored by default");
        job.IgnoreLocked = true;
        check(Selection.IsIgnored(job, db, false, true) && !Selection.IsIgnored(job, db, false, false), "locked files only");
        job.IgnoreLocked = false;
        foreach (string rule in new[] { @"*\Firefox\Profiles\", "*.db", @"C:\Daten\Firefox", db })
        {
            job.IgnoreRules = [new() { Path = rule, Kind = RuleKind.Exclude }];
            check(Selection.IsIgnored(job, db, false, false), "ignored by " + rule);
            check(!Selection.IsIgnored(job, @"C:\Daten\notiz.txt", false, false), "others still warn with " + rule);
        }

        var run = new RunContext(default) { Job = job };
        run.Skip("LogFileSkipped", db, new IOException("x"));
        check(!run.HasWarnings && run.Progress.Skipped == 1, "ignored file is listed without warning");
        check(new RunContext(default) { Job = new() { IgnoreRules = [new() { Path = @"C:\Gone", Kind = RuleKind.Exclude }] } } is var quiet
            && !quiet.Missing(@"C:\Gone") && !quiet.HasWarnings && quiet.Missing(@"C:\Other") && quiet.HasWarnings, "a missing source can be ignored");
        run.Skip("LogFileSkipped", @"C:\Daten\a&b.txt", new IOException("x", unchecked((int)0x80070020)));
        check(run.HasWarnings, "other file still warns");

        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".html");
        HtmlLog.Write(file, new RunRecord(), run.Progress, run.Messages);
        var read = HtmlLog.Warnings(File.ReadAllText(file));
        File.Delete(file);
        check(read is [(@"C:\Daten\a&b.txt", true)], "warnings can be read back from the log");
    }
}
