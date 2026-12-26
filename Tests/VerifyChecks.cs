using System.Text.Json;
using C2ZipZip.Core;

static class VerifyChecks
{
    public static void Run(Action<bool, string> check)
    {
        string good = new('a', 64);
        var item = new VerifyItem("Job\\run", "a.zip", 100, good, new DateTime(2026, 12, 26));
        CheckFile File(string? hash = "abc", long? size = 100, string? sha = null, string? error = null) =>
            new("a.zip", size, hash is null ? null : "quickxor", hash, sha, error);
        VerifyLine Judge(CheckFile file, Fingerprint? known = null, bool download = false, bool trusted = false) =>
            Verifier.Judge(item, file, known, download, trusted, new DateTime(2026, 12, 26));
        Fingerprint sure = new() { Type = "quickxor", Hash = "abc", Trusted = true };

        check(Judge(File(), trusted: true) is { Result: FileResult.Recorded, Store.Trusted: true }, "fingerprint right after upload counts");
        check(Judge(File()) is { Result: FileResult.SizeOnly, Store.Trusted: false }, "a first look later is no proof");
        check(Judge(File(), new() { Type = "quickxor", Hash = "abc" }).Result == FileResult.SizeOnly, "an unproven fingerprint stays unproven");
        check(Judge(File(), sure).Result == FileResult.Same, "unchanged fingerprint passes");
        check(Judge(File("xyz"), sure).Result == FileResult.Changed, "changed fingerprint fails");
        check(Judge(File(sha: good), download: true) is { Result: FileResult.Proven, Store.Trusted: true }, "matching download proves");
        check(Judge(File(sha: new string('b', 64)), sure, download: true).Result == FileResult.Corrupt, "differing download fails");
        check(Judge(File(), sure, download: true).Result == FileResult.NotChecked, "wanted download that did not come is not checked");
        check(Judge(File(size: 99), sure).Result == FileResult.SizeWrong, "wrong size fails");
        check(Judge(File(error: "missing")).Result == FileResult.Missing, "missing fails");
        check(Judge(File(null), sure).Result == FileResult.SizeOnly, "without a cloud checksum never green");

        check(Verifier.Result([new(item, FileResult.Same)]) == VerifyStatus.Passed, "all verified passes");
        check(Verifier.Result([new(item, FileResult.Same), new(item, FileResult.SizeOnly)]) == VerifyStatus.Unchecked, "one unverified is not green");
        check(Verifier.Result([new(item, FileResult.NotChecked), new(item, FileResult.Corrupt)]) == VerifyStatus.Failed, "a broken file wins");
        check(Verifier.Result([]) == VerifyStatus.Unchecked, "nothing to check is not green");

        CheckFile Cache(string? state, string? sha = null) => new("a.zip", 100, "quickxor", "h", Cache: state, CacheSha256: sha);
        VerifyLine Cached(CheckFile file, bool hash = true) => Verifier.Judge(item, file, null, false, false, new DateTime(2026, 12, 26), hash, cache: true);
        check(Cached(Cache("match", good)) is { Result: FileResult.Cached, CacheStep: "Ok" }, "cache and cloud equal passes");
        check(Cached(Cache("match", "other")).Result == FileResult.Corrupt, "a cache that is not what was written fails");
        check(Cached(Cache("differs", good)).Result == FileResult.Corrupt, "cloud unlike the cache fails");
        check(Cached(Cache("none"), hash: false) is { Result: FileResult.SizeOnly, CacheStep: "Gone" }, "without a cache file nothing is proven");
        check(Cached(Cache(null)) is { Result: FileResult.SizeOnly, Error: "needsUpdate" }, "an old rcloneWinLE does not pass the cache level");
        check(Cached(Cache("error")).Result == FileResult.NotChecked, "a failed comparison is tried again");

        var job = Guid.NewGuid();
        var other = item with { Name = "b.zip", Run = item.Run.AddDays(1) };
        var known = new Dictionary<string, Fingerprint> { [Verifier.Key(job, other)] = new() { Downloaded = DateTime.Now } };
        check(Verifier.Downloads(job, [item, other], known, _ => new() { Download = DownloadMode.Sample }).Single() == Verifier.Key(job, item), "the sample rotates");

        var lines = new List<VerifyLine>();
        async IAsyncEnumerable<CheckReply> Silent(string m, string f, IReadOnlyList<string> files, IReadOnlyList<string> d, IReadOnlyList<string> c, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken t)
        {
            await Task.Yield();
            yield return new(End: true, Error: "notConnected");
        }
        Verifier.CloudAsync(job, "Y:\\Backups", [item], Silent, known, new HashSet<string>(), _ => new(), _ => true, lines.Add, default).GetAwaiter().GetResult();
        check(lines.Single() is { Result: FileResult.NotChecked, Error: "notConnected" }, "an unconnected drive checks nothing");

        string folder = Directory.CreateTempSubdirectory().FullName;
        Directory.CreateDirectory(Path.Combine(folder, "Job", "run"));
        string path = Path.Combine(folder, "Job", "run", "a.zip");
        System.IO.File.WriteAllText(path, "content");
        var local = item with { Size = 7, Sha256 = Verifier.HashAsync(path, default).GetAwaiter().GetResult() };
        lines.Clear();
        Verifier.LocalAsync(folder, [local, local with { Name = "gone.zip" }, local with { Sha256 = good }], DiskCheck.Checksums, lines.Add, default).GetAwaiter().GetResult();
        check(lines.Select(l => l.Result).SequenceEqual([FileResult.Proven, FileResult.Missing, FileResult.Corrupt]), "folder targets are read and compared");
        Disk(check, folder, item);
        Directory.Delete(folder, true);
        Settling(check, item);
    }

    private static void Disk(Action<bool, string> check, string folder, VerifyItem item)
    {
        string run = Path.Combine(folder, "Job", "run");
        using (var zip = System.IO.Compression.ZipFile.Open(Path.Combine(run, "ok.zip"), System.IO.Compression.ZipArchiveMode.Create))
        using (var entry = zip.CreateEntry("x.bin").Open()) entry.Write(new byte[100_000].Select((_, i) => (byte)(i * 7919 >> 3)).ToArray());
        byte[] bytes = System.IO.File.ReadAllBytes(Path.Combine(run, "ok.zip"));
        System.IO.File.WriteAllBytes(Path.Combine(run, "short.zip"), bytes[..^30]);
        System.IO.File.WriteAllBytes(Path.Combine(run, "tail.zip"), [.. bytes[..^30], .. new byte[30]]);
        byte[] flipped = [.. bytes];
        flipped[500] ^= 0xFF;
        System.IO.File.WriteAllBytes(Path.Combine(run, "flipped.zip"), flipped);
        string sha = Verifier.HashAsync(Path.Combine(run, "ok.zip"), default).GetAwaiter().GetResult();
        VerifyItem Zip(string name) => item with { Name = name, Size = bytes.Length, Sha256 = sha, IsZip = true };
        FileResult[] Check(DiskCheck how, params VerifyItem[] items)
        {
            var lines = new List<VerifyLine>();
            Verifier.LocalAsync(folder, items, how, lines.Add, default).GetAwaiter().GetResult();
            return [.. lines.Select(l => l.Result)];
        }
        VerifyItem[] all = [Zip("ok.zip"), Zip("gone.zip"), Zip("short.zip"), Zip("tail.zip"), Zip("flipped.zip"), Zip("tail.zip") with { IsZip = false }];
        var quick = Check(DiskCheck.Quick, all);
        check(quick.SequenceEqual([FileResult.Readable, FileResult.Missing, FileResult.SizeWrong, FileResult.Corrupt, FileResult.Readable, FileResult.Readable]), "quick check: " + string.Join(", ", quick));
        var full = Check(DiskCheck.Checksums, all);
        check(full.SequenceEqual([FileResult.Proven, FileResult.Missing, FileResult.SizeWrong, FileResult.Corrupt, FileResult.Corrupt, FileResult.Corrupt]), "checksums: " + string.Join(", ", full));
        check(Verifier.Result([new(item, FileResult.Readable)]) == VerifyStatus.Passed, "a quick check can pass");
        check(JsonSerializer.Deserialize<VerifyJob>("{}")!.Disk == DiskCheck.Checksums, "existing jobs keep comparing checksums");

        // Two chains, a run that is not complete and one on another storage.
        string file = Path.Combine(folder, "scope.db");
        var storage = Guid.NewGuid();
        var day = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Local);
        using (var catalog = new Catalog(file))
        {
            void Add(int at, RunType type, long chain, RunStatus status, Guid target, params string[] zips)
            {
                long id = catalog.AddRun(type, chain, day.AddDays(at), "r" + at, target);
                foreach (string zip in zips) catalog.AddZip(id, zip, 5, "s");
                catalog.EndRun(id, day.AddDays(at), status);
            }
            Add(0, RunType.Full, 0, RunStatus.Success, storage, "a.zip");
            Add(1, RunType.Incremental, 1, RunStatus.Success, storage, "b.zip");
            Add(2, RunType.Full, 0, RunStatus.Warnings, storage, "c.zip", "d.zip");
            Add(3, RunType.Incremental, 3, RunStatus.Success, storage);
            Add(4, RunType.Incremental, 3, RunStatus.Success, storage, "e.zip");
            Add(5, RunType.Incremental, 3, RunStatus.Canceled, storage, "f.zip");
            Add(6, RunType.Full, 0, RunStatus.Success, Guid.NewGuid(), "g.zip");
        }
        static string Names(DiskScope scope) => string.Join(" ", scope.Items.Select(i => i.Name).Order());
        check(Names(Verifier.Scope(file, storage, manual: true, [])) == "c.zip d.zip e.zip", "by hand: the newest full backup and its incrementals");
        check(Names(Verifier.Scope(file, storage, manual: false, [day.AddDays(4)])) == "e.zip", "after a backup: only the new one");
        check(Verifier.Scope(file, storage, manual: false, [day.AddDays(3)]) is { Runs.Count: 1, Items.Count: 0 }, "a backup without new files");
        check(Names(Verifier.Scope(file, storage, manual: false, [day, day.AddDays(4)])) == "e.zip", "older chains are no longer checked");
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    private static void Settling(Action<bool, string> check, VerifyItem item)
    {
        DateTime a = new(2026, 12, 1), b = a.AddDays(1), c = a.AddDays(2);
        VerifyLine Line(DateTime run, FileResult result) => new(item with { Run = run }, result);
        var state = new VerifyState { Open = [a] };
        state.Settle([a], [a], [Line(a, FileResult.Proven), Line(a, FileResult.Corrupt)], canceled: false);
        check(state.Open.Count == 0 && state.Broken.SequenceEqual([a]), "a broken backup is remembered");
        state.Open.Add(b);
        state.Settle([a, b], [b, a], [Line(a, FileResult.NotChecked), Line(b, FileResult.Readable)], canceled: false);
        check(state.Open.Count == 0 && state.Broken.SequenceEqual([a]), "and not forgotten because it could not be read");
        state.Open.Add(b);
        state.Settle([a, b], [b, a], [Line(a, FileResult.Proven), Line(b, FileResult.NotChecked)], canceled: false);
        check(state.Open.SequenceEqual([b]) && state.Broken.Count == 0, "what could not be checked stays open");
        state.Open.Add(c);
        state.Settle([b], [c, b, a], [], canceled: true);
        check(state.Open.SequenceEqual([c]), "canceling skips only what was being checked");
        state.Broken.Add(a);
        state.Settle([c], [c], [Line(c, FileResult.Proven)], canceled: false);
        check(state.Open.Count == 0 && state.Broken.Count == 0, "a new full backup ends the old chain");
    }
}
