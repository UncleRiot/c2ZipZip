using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace C2ZipZip.Core;

// ANCHOR CHECK_CLIENT: asks rcloneWinLE (0.7.25 or newer, cache comparison 0.7.26) to check uploaded files.
public static class CheckClient
{
    public const string PipeName = "rcloneWinLE.check";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    // rcloneWinLE sends a sign of life every few seconds, also during long downloads.
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(90);

    public static async IAsyncEnumerable<CheckReply> Ask(string mount, string folder, IReadOnlyList<string> files,
        IReadOnlyList<string> download, IReadOnlyList<string> cache, [EnumeratorCancellation] CancellationToken token, string name = PipeName)
    {
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(3000, token).ConfigureAwait(false);
        var request = JsonSerializer.Serialize(new { mount, folder, files, download, cache }, Json) + "\n";
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(request), token).ConfigureAwait(false);
        using var reader = new StreamReader(pipe);
        while (true)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(Silence);
            string? line = await reader.ReadLineAsync(limit.Token).ConfigureAwait(false);
            if (line is null) throw new IOException("closed");
            if (JsonSerializer.Deserialize<CheckReply>(line, Json) is not { } reply || reply.Busy) continue;
            yield return reply;
            if (reply.End) yield break;
        }
    }
}
