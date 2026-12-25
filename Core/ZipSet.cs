using System.IO.Compression;
using System.Text;

namespace C2ZipZip.Core;

// ANCHOR ZIP_SET: standalone ZIP files that never exceed the maximum size.
internal sealed class ZipSet(string folder, string baseName, long maxBytes, CompressionLevel level, Action<string, long, string> closed) : IDisposable
{
    private HashingStream? _stream;
    private ZipArchive? _zip;
    private long _directory;
    private int _number;
    private string _name = "";


    /// <summary>Largest piece that always fits into one ZIP.</summary>
    public long PartSize => Math.Max(1, maxBytes - maxBytes / 500 - 4096);

    private static long Worst(long size) => size + size / 1000 + 64;

    /// <summary>Adds one entry; starts a new ZIP if it might not fit any more. Returns the ZIP name.</summary>
    public string Add(string entry, long size, DateTime modified, Action<Stream> write)
    {
        long header = 100 + 2L * Encoding.UTF8.GetByteCount(entry);
        if (_zip is not null && _stream!.Written + _directory + header + Worst(size) + 200 > maxBytes) Close();
        if (_zip is null)
        {
            _name = $"{baseName}_{++_number:000}.zip";
            _stream = new HashingStream(new FileStream(Path.Combine(folder, _name + ".part"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20));
            _zip = new ZipArchive(_stream, ZipArchiveMode.Create, leaveOpen: true);
        }
        var item = _zip.CreateEntry(entry, level);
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
        _stream.Dispose();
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
        try { _zip.Dispose(); _stream!.Dispose(); File.Delete(Path.Combine(folder, _name + ".part")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _zip = null;
        _stream = null;
    }
}
