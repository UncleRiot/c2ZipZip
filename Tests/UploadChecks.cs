using C2ZipZip.Core;

static class UploadChecks
{
    public static void Run(Action<bool, string> check)
    {
        var start = new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);
        UploadTask New() => new()
        {
            Mount = "Y:", Started = start, TotalFiles = 2, TotalBytes = 300,
            Files = [new() { Path = "c2/a.zip", Size = 100 }, new() { Path = "c2/b.zip", Size = 200 }],
        };
        FeedMessage Feed(bool known, FeedDone[]? done, params FeedUpload[] open) =>
            new(1, "t", [new("Y:", "Cloud", "upload", true, known, "Writes", open, false, 5, false, done)]);

        var task = New();
        task.Update(Feed(true, null, new("c2/a.zip", "active", 50), new("c2/b.zip", "waiting", null)), start.AddSeconds(2));
        check(task.State == UploadState.Uploading && task.Percent == 16, "upload percent counts the running file");
        task.Update(Feed(false, null), start.AddMinutes(1));
        check(task.OpenFiles == 2 && task.State == UploadState.Waiting, "an unknown drive finishes nothing");
        task.Update(null, start.AddMinutes(1));
        check(task.OpenFiles == 2, "silence finishes nothing");
        task.Update(Feed(true, [new("c2/a.zip", start.AddSeconds(20), true)], new FeedUpload("c2/b.zip", "waiting", null)), start.AddMinutes(1));
        check(task.OpenFiles == 1 && task.DoneBytes == 100, "a file from the log is finished");
        task.Update(Feed(true, null, new FeedUpload("c2/b.zip", "missing", null)), start.AddMinutes(2));
        check(task.State == UploadState.Missing && !task.Complete, "missing stays open");
        task.Update(Feed(true, null), start.AddMinutes(3));
        check(task.Complete && task.Percent == 100 && task.Ended is null, "one unknown time leaves the end unknown");

        task = New();
        task.Update(Feed(true, null), start.AddSeconds(5));
        check(task.OpenFiles == 2, "not queued yet is not finished");
        task.Update(Feed(true, [new("c2/a.zip", start.AddSeconds(20), true), new("c2/b.zip", start.AddSeconds(40), true)]), start.AddHours(5));
        check(task.Complete && task.Ended == start.AddSeconds(40), "times are filled in from the rclone log");

        task = New();
        task.Running = true;
        task.Update(Feed(true, null), start.AddHours(1));
        check(task.OpenFiles == 2, "while the backup writes, an unlisted file is not yet up");
        task.Update(Feed(true, [new("c2/a.zip", start.AddSeconds(20), true), new("c2/b.zip", start.AddSeconds(40), true)]), start.AddHours(1));
        check(task.OpenFiles == 0 && !task.Complete, "more files may follow while the backup runs");
        task.Running = false;
        task.Update(Feed(true, null), start.AddHours(1));
        check(task.Complete, "complete after the backup has ended");
        task.Add([]);
        task = New();
        task.Add([("c2/a.zip", 150), ("c2/c.zip", 50)]);
        check(task.TotalFiles == 3 && task.TotalBytes == 400, "new and grown files are taken over");

        task = New();
        task.Update(Feed(true, [new("c2/a.zip", start, true), new("c2/b.zip", start, true)]), start.AddSeconds(1));
        task = New();
        task.Update(Feed(true, null), start);
        task.Update(null, start.AddSeconds(3));
        check(task.Pauses.Count == 0, "a short gap is no interruption");
        task.Update(null, start.AddSeconds(20));
        check(task.Pauses is [{ Kind: UploadPauseKind.Lost, To: null }] && task.Pauses[0].From == start, "interruption starts when rclone was last seen");
        task.Update(Feed(true, null), start.AddMinutes(10));
        check(task.Pauses is [{ To: not null }] && task.Pauses[0].To == start.AddMinutes(10), "continuation is recorded");
        task = New();
        task.LastSeen = start;
        task.Update(Feed(true, null), start.AddHours(1));
        check(task.Pauses is [{ Kind: UploadPauseKind.Closed, To: not null }], "time without the program is named as such");

        task = New();
        task.Update(Feed(true, [new("c2/a.zip", start, true), new("c2/b.zip", start, true)]), start.AddSeconds(1));
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".html");
        task.AppendTo(file);
        check(File.ReadAllText(file).Contains("<h2>"), "upload section in the log");
        File.Delete(file);
    }
}
