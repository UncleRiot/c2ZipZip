using C2ZipZip.Core;

static class FeedChecks
{
    public static void Run(Action<bool, string> check)
    {
        // Exactly what rcloneWinLE 0.7.22.0 sends.
        const string line = """{"version":1,"app":"test","drives":[{"mount":"Y:","name":"Cloud","state":"upload","connected":true,"known":true,"cacheMode":"Writes","uploads":[{"path":"c2/Job/a.zip","phase":"active","percent":40},{"path":"c2/Job/b.zip","phase":"waiting","percent":null}],"truncated":false,"bytesPerSecond":null}]}""";
        var message = RcloneFeed.Parse(line);
        check(message is { Drives.Count: 1 }, "rclone status is read");
        check(StorageSync.Of(message, @"Y:\c2") is { State: SyncState.Upload, Open: 2, Percent: 40 }, "open uploads below the storage");
        check(StorageSync.Of(message, @"y:\").Open == 2, "storage at the drive root");
        check(StorageSync.Of(message, @"Y:\c").State == SyncState.Idle, "other folder has nothing open");
        check(!StorageSync.Of(message, @"Z:\c2").IsKnown && !StorageSync.Of(null, @"Y:\c2").IsKnown, "unknown drive or no connection");
        var silent = message! with { Drives = [message.Drives[0] with { Uploads = [], State = "idle", Known = false }] };
        check(StorageSync.Of(silent, @"Y:\c2").State == SyncState.None, "no check mark without telemetry");
        var failed = message with { Drives = [message.Drives[0] with { Uploads = [new("c2/x", "failed", null)] }] };
        check(StorageSync.Of(failed, @"Y:\c2") is { State: SyncState.Error, Failed: 1, Open: 0 }, "failed upload");
        var checking = message with { Drives = [message.Drives[0] with { Uploads = [new("c2/a", "verify", null), new("c2/b.zip", "missing", null)], Verifies = true }] };
        check(StorageSync.Of(checking, @"Y:\c2") is { State: SyncState.Error, Verifying: 1, Missing: 1, Open: 0, MissingNames: "b.zip" }, "missing and unconfirmed files");
        var waiting = message with { Drives = [message.Drives[0] with { Uploads = [new("c2/a", "verify", null)], State = "idle" }] };
        check(StorageSync.Of(waiting, @"Y:\c2").State == SyncState.Upload, "no check mark before the cloud confirmed");
        check(RcloneFeed.Parse("{}") is null && RcloneFeed.Parse("x") is null, "junk is ignored");

        string name = "c2zipzip.check." + Guid.NewGuid().ToString("N");
        using var server = new System.IO.Pipes.NamedPipeServerStream(name, System.IO.Pipes.PipeDirection.Out, 1,
            System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly);
        using var feed = new RcloneFeed(name) { Enabled = true };
        check(server.WaitForConnectionAsync().Wait(5000), "connects to the pipe");
        server.Write(System.Text.Encoding.UTF8.GetBytes(line + "\n"));
        check(SpinWait.SpinUntil(() => feed.Latest is not null, 5000), "receives live");
        server.Disconnect();
        check(SpinWait.SpinUntil(() => feed.Latest is null, 5000), "unknown after the sender is gone");
    }
}
