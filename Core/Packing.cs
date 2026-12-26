using System.IO.Compression;

namespace C2ZipZip.Core;

// ANCHOR PACKING: videos, pictures and archives do not get smaller, but packing them costs most of the time.
// Small samples decide, not the file name.
internal static class Packing
{
    private const int MinSample = 4 << 10, MaxSample = 64 << 10, AlwaysPack = 16 << 10, MaxSamples = 16;
    private const double MinSaving = 0.03;

    /// <summary>False if the file is stored better as it is. Leaves the file at its beginning.</summary>
    public static bool IsWorthIt(Stream file, long length)
    {
        if (length <= AlwaysPack) return true;
        // One for every 64 MB: a disk image can be packed in one place and empty in another.
        int samples = (int)Math.Clamp(length >> 26, 3, MaxSamples);
        long read = 0, packed = 0;
        var buffer = new byte[Math.Clamp(length / 16, MinSample, MaxSample)];
        try
        {
            for (int i = 0; i < samples; i++)
            {
                file.Position = (length - buffer.Length) / (samples - 1) * i;
                int count = file.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
                using var target = new MemoryStream(buffer.Length * 2);
                using (var deflate = new DeflateStream(target, CompressionLevel.Fastest, leaveOpen: true)) deflate.Write(buffer, 0, count);
                read += count;
                packed += target.Length;
            }
        }
        // Copying meets the same error and reports it.
        catch (IOException) { read = 0; }
        file.Position = 0;
        return read == 0 || packed < read * (1 - MinSaving);
    }
}
