using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Management;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR SHADOW_COPY: only creating and deleting shadow copies needs admin rights. A second instance of
// the program does that with them; it lives as long as the pipe to this one, so the copies go away even
// if the program dies. The files themselves are read without admin rights.
public sealed class ShadowSession : IDisposable
{
    public const string Argument = "--shadow";
    private const string Prefix = "c2ZipZip.shadow.";
    private const string End = "end";

    private NamedPipeServerStream? _pipe;
    private readonly Dictionary<string, string> _devices = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string> Devices => _devices;
    /// <summary>What has no shadow copy, and why; for the log of the run.</summary>
    public List<string> Problems { get; } = [];

    /// <summary>Asks for admin rights once. Never throws for a shadow copy that cannot be had.</summary>
    public static async Task<ShadowSession> StartAsync(IReadOnlyList<string> volumes, CancellationToken token)
    {
        var session = new ShadowSession();
        var local = new List<string>();
        foreach (var volume in volumes)
        {
            var drive = new DriveInfo(volume);
            if (drive is { IsReady: true, DriveType: DriveType.Fixed or DriveType.Removable } && drive.DriveFormat is "NTFS" or "ReFS") local.Add(volume);
            else session.Problems.Add(L.Text("LogShadowDrive", volume));
        }
        if (local.Count == 0) return session;
        try
        {
            string name = Prefix + Guid.NewGuid().ToString("N");
            session._pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
            foreach (var argument in new[] { Argument, name }.Concat(local)) start.ArgumentList.Add(argument);
            using var helper = await Task.Run(() => Process.Start(start), token);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromMinutes(5));
            await session._pipe.WaitForConnectionAsync(limit.Token);
            var reader = new StreamReader(session._pipe);
            while (await reader.ReadLineAsync(limit.Token) is { } line && line != End)
            {
                string[] parts = line.Split('\t', 3);
                if (parts is ["ok", var volume, var device]) session._devices[volume] = device;
                else if (parts is ["error", var failed, var message]) session.Problems.Add(L.Text("LogShadowFailed", failed, message));
            }
            if (session._devices.Count == 0 && session.Problems.Count == 0) session.Problems.Add(L.Text("LogShadowFailed", string.Join(' ', local), "-"));
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            // A canceled run is noticed by the engine itself.
            session.Problems.Add(L.Text("LogShadowFailed", string.Join(' ', local), ex.Message));
        }
        return session;
    }

    public void Dispose() => _pipe?.Dispose();

    /// <summary>The work of the elevated instance: "--shadow pipe C:\ D:\".</summary>
    public static void RunHelper(string[] args)
    {
        if (args.Length < 3 || !args[1].StartsWith(Prefix, StringComparison.Ordinal)) return;
        var created = new List<string>();
        try
        {
            using var pipe = new NamedPipeClientStream(".", args[1], PipeDirection.Out);
            pipe.Connect(30_000);
            var writer = new StreamWriter(pipe) { AutoFlush = true };
            foreach (var volume in args.Skip(2).Where(v => v.Length == 3 && char.IsAsciiLetter(v[0]) && v[1..] == @":\"))
            {
                try
                {
                    var (id, device) = Create(volume);
                    created.Add(id);
                    writer.WriteLine($"ok\t{volume}\t{device}");
                }
                catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException or InvalidOperationException)
                {
                    writer.WriteLine($"error\t{volume}\t{ex.Message.ReplaceLineEndings(" ")}");
                }
            }
            writer.WriteLine(End);
            // Nothing is ever sent this way: a write fails as soon as the other side has closed the pipe.
            while (pipe.IsConnected)
            {
                Thread.Sleep(1000);
                writer.WriteLine();
            }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { }
        finally
        {
            foreach (var id in created) Delete(id);
        }
    }

    private static (string Id, string Device) Create(string volume)
    {
        using var type = new ManagementClass("Win32_ShadowCopy");
        using var input = type.GetMethodParameters("Create");
        input["Volume"] = volume;
        input["Context"] = "ClientAccessible";
        using var output = type.InvokeMethod("Create", input, null);
        uint result = (uint)output["ReturnValue"];
        if (result != 0) throw new InvalidOperationException("Win32_ShadowCopy.Create: " + result);
        string id = (string)output["ShadowID"];
        using var shadow = Find(id);
        return (id, (string)shadow["DeviceObject"]);
    }

    private static ManagementObject Find(string id)
    {
        var shadow = new ManagementObject($"Win32_ShadowCopy.ID=\"{id}\"");
        shadow.Get();
        return shadow;
    }

    private static void Delete(string id)
    {
        try
        {
            using var shadow = Find(id);
            shadow.Delete();
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
    }
}
