using System.IO.Compression;
using System.Text;

namespace C2ZipZip.Core;

// ANCHOR ZIP_SET: standalone ZIP files that never exceed the maximum size.
internal sealed class ZipSet(string folder, string baseName, long maxBytes, CompressionLevel level, Action<string, long, string> closed,
    int lastNumber = 0, Func<string, Stream>? create = null) : IDisposable
{
    private Stream? _file;
    private HashingStream? _stream;
    private ZipArchive? _zip;
    private long _directory;
    private int _number = lastNumber;
    private string _name = "";

    /// <summary>Final path and size so far of the ZIP being written.</summary>
    public string Current => Path.Combine(folder, _name);
    public long Written => _stream?.Written ?? 0;

    public CompressionLevel Level => level;

    /// <summary>Largest piece that always fits into one ZIP.</summary>
    public long PartSize(bool pack) => Math.Max(1, (pack && level == CompressionLevel.Fastest ? maxBytes / 9 * 8 : maxBytes - maxBytes / 500) - 4096);

    // The fastest level writes up to 9 bits for a byte it cannot pack.
    private long Worst(long size, bool pack) => size + (pack && level == CompressionLevel.Fastest ? size / 8 : size / 1000) + 64;

    /// <summary>Adds one entry, packed or stored as it is; starts a new ZIP if it might not fit any more. Returns the ZIP name.</summary>
    public string Add(string entry, long size, DateTime modified, bool pack, Action<Stream> write)
    {
        long header = 100 + 2L * Encoding.UTF8.GetByteCount(entry);
        if (_zip is not null && _stream!.Written + _directory + header + Worst(size, pack) + 200 > maxBytes) Close();
        if (_zip is null)
        {
            _name = $"{baseName}_{++_number:000}.zip";
            string part = Path.Combine(folder, _name + ".part");
            _file = create?.Invoke(part) ?? new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20);
            _stream = new HashingStream(_file);
            _zip = new ZipArchive(_stream, ZipArchiveMode.Create, leaveOpen: true);
        }
        var item = _zip.CreateEntry(entry, pack ? level : CompressionLevel.NoCompression);
        // ZIP cannot store dates before 1980 or after 2107.
        item.LastWriteTime = modified.Year is >= 1980 and <= 2107 ? modified : new DateTime(1980, 1, 1);
        _directory += header;
        using var output = item.Open();
        write(output);
        return _name;
    }

    /// <summary>Finishes the current ZIP and gives it its final name.</summary>
    public void Close()
    {
        if (_zip is null) return;
        _zip.Dispose();
        long size = _stream!.Written;
        string hash = _stream.Finish();
        // Only what is really on the drive counts as finished.
        if (_file is FileStream disk) disk.Flush(flushToDisk: true);
        _file!.Dispose();
        _zip = null;
        _stream = null;
        string file = Path.Combine(folder, _name);
        File.Move(file + ".part", file);
        closed(_name, size, hash);
    }

    /// <summary>Drops an unfinished ZIP (cancel or error).</summary>
    public void Dispose()
    {
        if (_zip is null) return;
        // Each on its own: with the drive gone the first ones fail, but the file must be closed in any case.
        foreach (Action step in new Action[] { _zip.Dispose, _file!.Dispose, () => File.Delete(Path.Combine(folder, _name + ".part")) })
            try { step(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException) { }
        _zip = null;
        _stream = null;
    }
}
