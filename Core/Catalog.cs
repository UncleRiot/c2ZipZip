using Microsoft.Data.Sqlite;

namespace C2ZipZip.Core;

public sealed record FileState(long Size, long ModifiedTicks);

/// <summary>Where a file lies in the backup. Stored: its path in the run folder, or the ZIPs it is spread over, split by '|'.</summary>
public sealed record StoredFile(long Run, string Path, FileState State, string Sha256, string Stored, string Entry, int Parts);

/// <summary>A run as the catalog knows it. Folder is relative to the storage root.</summary>
public sealed record CatalogRun(long Id, RunType Type, long Chain, DateTime Started, DateTime? Ended, RunStatus Status, string Folder, Guid StorageId)
{
    public bool IsComplete => Status is RunStatus.Success or RunStatus.Warnings;
}

// ANCHOR CATALOG: one SQLite file per job, kept locally and copied to the target after each run.
public sealed class Catalog : IDisposable
{
    public const string TargetName = "c2zipzip-catalog.db";
    private readonly SqliteConnection _db;

    public Catalog(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        // No pooling: the file has to be closed for real so it can be copied.
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        _db.Open();
        Run("""
            CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS runs(id INTEGER PRIMARY KEY AUTOINCREMENT, type TEXT NOT NULL, chain INTEGER NOT NULL,
                started TEXT NOT NULL, ended TEXT, status TEXT NOT NULL, folder TEXT NOT NULL, storage TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS files(run INTEGER NOT NULL, path TEXT NOT NULL, size INTEGER NOT NULL, modified INTEGER NOT NULL,
                sha256 TEXT NOT NULL, stored TEXT NOT NULL, entry TEXT NOT NULL, parts INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS zips(run INTEGER NOT NULL, name TEXT NOT NULL, size INTEGER NOT NULL, sha256 TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS deleted(run INTEGER NOT NULL, path TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS versions(path TEXT NOT NULL, stored TEXT NOT NULL, size INTEGER NOT NULL, created TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS notes(run INTEGER PRIMARY KEY, kept INTEGER, comment TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS files_run ON files(run);
            """);
    }

    private SqliteCommand Command(string sql, params object?[] values)
    {
        var command = _db.CreateCommand();
        command.CommandText = sql;
        for (int i = 0; i < values.Length; i++) command.Parameters.AddWithValue("$" + i, values[i] ?? DBNull.Value);
        return command;
    }

    private void Run(string sql, params object?[] values)
    {
        using var command = Command(sql, values);
        command.ExecuteNonQuery();
    }

    private List<T> Read<T>(Func<SqliteDataReader, T> map, string sql, params object?[] values)
    {
        using var command = Command(sql, values);
        using var reader = command.ExecuteReader();
        var list = new List<T>();
        while (reader.Read()) list.Add(map(reader));
        return list;
    }

    public SqliteTransaction Begin() => _db.BeginTransaction();

    public string? Meta(string key) => Read(r => r.GetString(0), "SELECT value FROM meta WHERE key=$0", key).FirstOrDefault();
    public void SetMeta(string key, string value) => Run("INSERT OR REPLACE INTO meta(key,value) VALUES($0,$1)", key, value);
    public void SetFolder(long run, string folder) => Run("UPDATE runs SET folder=$0 WHERE id=$1", folder, run);
    public void SetStorage(long run, Guid storage) => Run("UPDATE runs SET storage=$0 WHERE id=$1", storage.ToString(), run);

    public IReadOnlyList<CatalogRun> Runs() => Read(r => new CatalogRun(r.GetInt64(0), Enum.Parse<RunType>(r.GetString(1)), r.GetInt64(2),
        DateTime.Parse(r.GetString(3), null, System.Globalization.DateTimeStyles.RoundtripKind),
        r.IsDBNull(4) ? null : DateTime.Parse(r.GetString(4), null, System.Globalization.DateTimeStyles.RoundtripKind),
        Enum.Parse<RunStatus>(r.GetString(5)), r.GetString(6), Guid.Parse(r.GetString(7))),
        "SELECT id,type,chain,started,ended,status,folder,storage FROM runs ORDER BY id");

    /// <summary>A full backup starts its own chain (chain = 0).</summary>
    public long AddRun(RunType type, long chain, DateTime started, string folder, Guid storage)
    {
        using var command = Command("INSERT INTO runs(type,chain,started,status,folder,storage) VALUES($0,$1,$2,$3,$4,$5) RETURNING id",
            type.ToString(), chain, started.ToString("O"), nameof(RunStatus.Running), folder, storage.ToString());
        long id = (long)command.ExecuteScalar()!;
        if (chain == 0) Run("UPDATE runs SET chain=$0 WHERE id=$0", id);
        return id;
    }

    public void EndRun(long id, DateTime ended, RunStatus status) =>
        Run("UPDATE runs SET ended=$1, status=$2 WHERE id=$0", id, ended.ToString("O"), status.ToString());

    public void AddFile(long run, string path, FileState state, string sha256, string stored, string entry, int parts) =>
        Run("INSERT INTO files VALUES($0,$1,$2,$3,$4,$5,$6,$7)", run, path, state.Size, state.ModifiedTicks, sha256, stored, entry, parts);

    public void AddZip(long run, string name, long size, string sha256) => Run("INSERT INTO zips VALUES($0,$1,$2,$3)", run, name, size, sha256);
    /// <summary>A run that broke off is continued under its new start time, so set, history and log belong together.</summary>
    public void Reopen(long run, DateTime started) =>
        Run("UPDATE runs SET started=$1, ended=NULL, status=$2 WHERE id=$0", run, started.ToString("O"), nameof(RunStatus.Running));
    /// <summary>In the order they were written.</summary>
    public IReadOnlyList<(long Row, string Name, long Size, string Sha256)> ZipRows(long run) =>
        Read(r => (r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3)), "SELECT rowid,name,size,sha256 FROM zips WHERE run=$0 ORDER BY rowid", run);
    public IReadOnlyList<(long Row, string Path, FileState State, string Sha256, string Stored, int Parts)> FileRows(long run) =>
        Read(r => (r.GetInt64(0), r.GetString(1), new FileState(r.GetInt64(2), r.GetInt64(3)), r.GetString(4), r.GetString(5), r.GetInt32(6)),
            "SELECT rowid,path,size,modified,sha256,stored,parts FROM files WHERE run=$0 ORDER BY rowid", run);
    public void RemoveZipRow(long row) => Run("DELETE FROM zips WHERE rowid=$0", row);
    public void RemoveFileRow(long row) => Run("DELETE FROM files WHERE rowid=$0", row);
    public void ClearDeleted(long run) => Run("DELETE FROM deleted WHERE run=$0", run);

    /// <summary>What the user noted about sets, see KEPT_SETS.</summary>
    public Dictionary<long, SetNote> Notes() =>
        Read(r => (Run: r.GetInt64(0), Note: new SetNote(r.IsDBNull(1) ? null : r.GetInt64(1) != 0, r.GetString(2))), "SELECT run,kept,comment FROM notes")
            .ToDictionary(n => n.Run, n => n.Note);
    public void SetKept(long run, bool kept) =>
        Run("INSERT INTO notes VALUES($0,$1,'') ON CONFLICT(run) DO UPDATE SET kept=$1", run, kept ? 1 : 0);
    public void SetComment(long run, string comment) =>
        Run("INSERT INTO notes VALUES($0,NULL,$1) ON CONFLICT(run) DO UPDATE SET comment=$1", run, comment);

    public void AddDeleted(long run, string path) => Run("INSERT INTO deleted VALUES($0,$1)", run, path);
    public HashSet<string> Deleted(long run) =>
        Read(r => r.GetString(0), "SELECT path FROM deleted WHERE run=$0", run).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Overwritten files of a mirror; Stored: below the versions folder.</summary>
    public void AddVersion(string path, string stored, long size, DateTime created) =>
        Run("INSERT INTO versions VALUES($0,$1,$2,$3)", path, stored, size, created.ToString("O"));
    public IReadOnlyList<(long Row, string Path, string Stored, DateTime Created)> Versions() =>
        Read(r => (r.GetInt64(0), r.GetString(1), r.GetString(2), DateTime.Parse(r.GetString(3), null, System.Globalization.DateTimeStyles.RoundtripKind)),
            "SELECT rowid,path,stored,created FROM versions ORDER BY rowid");
    public void RemoveVersion(long row) => Run("DELETE FROM versions WHERE rowid=$0", row);

    /// <summary>What the chain looks like after its last complete run.</summary>
    public Dictionary<string, FileState> State(long chain)
    {
        var state = new Dictionary<string, FileState>(StringComparer.OrdinalIgnoreCase);
        foreach (var run in Runs().Where(r => r.Chain == chain && r.IsComplete))
        {
            foreach (string path in Read(r => r.GetString(0), "SELECT path FROM deleted WHERE run=$0", run.Id)) state.Remove(path);
            foreach (var (path, file) in Read(r => (r.GetString(0), new FileState(r.GetInt64(1), r.GetInt64(2))), "SELECT path,size,modified FROM files WHERE run=$0", run.Id))
                state[path] = file;
        }
        return state;
    }

    /// <summary>The files as they were after this run, each with the place of its newest copy.
    /// The run itself counts even if it broke off; earlier broken-off ones do not.</summary>
    public IReadOnlyCollection<StoredFile> StateAt(long run)
    {
        var state = new Dictionary<string, StoredFile>(StringComparer.OrdinalIgnoreCase);
        var runs = Runs();
        long chain = runs.First(r => r.Id == run).Chain;
        foreach (var part in runs.Where(r => r.Chain == chain && r.Id <= run && (r.IsComplete || r.Id == run)))
        {
            foreach (string path in Read(r => r.GetString(0), "SELECT path FROM deleted WHERE run=$0", part.Id)) state.Remove(path);
            foreach (var file in Read(r => new StoredFile(part.Id, r.GetString(0), new(r.GetInt64(1), r.GetInt64(2)), r.GetString(3), r.GetString(4), r.GetString(5), r.GetInt32(6)),
                "SELECT path,size,modified,sha256,stored,entry,parts FROM files WHERE run=$0", part.Id)) state[file.Path] = file;
        }
        return state.Values;
    }

    /// <summary>Everything a run wrote, relative to its folder.</summary>
    public IReadOnlyList<(string Name, long Size)> Zips(long run) =>
        Read(r => (r.GetString(0), r.GetInt64(1)), "SELECT name,size FROM zips WHERE run=$0 ORDER BY name", run);

    /// <summary>The files inside the ZIPs of a run. Stored: see StoredFile.</summary>
    public IReadOnlyList<(string Stored, long Size, int Parts)> Zipped(long run) =>
        Read(r => (r.GetString(0), r.GetInt64(1), r.GetInt32(2)), "SELECT stored,size,parts FROM files WHERE run=$0 AND parts>0", run);

    /// <summary>Files stored as they are, without a ZIP.</summary>
    public (int Files, long Bytes) Copies(long run) =>
        Read(r => (r.GetInt32(0), r.GetInt64(1)), "SELECT COUNT(*), COALESCE(SUM(size),0) FROM files WHERE run=$0 AND parts=0", run)[0];

    /// <summary>The files a run put at the target (ZIPs and copies) with their checksums.</summary>
    public IReadOnlyList<(string Name, long Size, string Sha256)> Stored(long run) =>
        Read(r => (r.GetString(0), r.GetInt64(1), r.GetString(2)),
            "SELECT name,size,sha256 FROM zips WHERE run=$0 UNION ALL SELECT stored,size,sha256 FROM files WHERE run=$0 AND parts=0", run);

    public IReadOnlyList<string> Written(long run) =>
        Read(r => r.GetString(0), "SELECT name FROM zips WHERE run=$0 UNION SELECT stored FROM files WHERE run=$0 AND parts=0", run);

    public long OriginalSize(long run) => Read(r => r.GetInt64(0), "SELECT COALESCE(SUM(size),0) FROM files WHERE run=$0", run)[0];

    /// <summary>What the run takes up at the target.</summary>
    public long Size(long run) => Read(r => r.GetInt64(0),
        "SELECT COALESCE((SELECT SUM(size) FROM zips WHERE run=$0),0) + COALESCE((SELECT SUM(size) FROM files WHERE run=$0 AND parts=0),0)", run)[0];

    public IReadOnlyList<(string Path, FileState State)> Files(long run) =>
        Read(r => (r.GetString(0), new FileState(r.GetInt64(1), r.GetInt64(2))), "SELECT path,size,modified FROM files WHERE run=$0", run);

    public void RemoveRun(long run)
    {
        foreach (string table in new[] { "files", "zips", "deleted", "notes" }) Run($"DELETE FROM {table} WHERE run=$0", run);
        Run("DELETE FROM runs WHERE id=$0", run);
    }

    public void Dispose() => _db.Dispose();
}
