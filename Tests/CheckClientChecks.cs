using System.IO.Pipes;
using C2ZipZip.Core;

static class CheckClientChecks
{
    public static void Run(Action<bool, string> check)
    {
        string name = "c2zipzip.check." + Guid.NewGuid().ToString("N");
        var server = Task.Run(async () =>
        {
            using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            await pipe.WaitForConnectionAsync();
            using var reader = new StreamReader(pipe);
            string? request = await reader.ReadLineAsync();
            using var writer = new StreamWriter(pipe) { AutoFlush = true };
            await writer.WriteAsync("{\"busy\":true}\n{\"file\":{\"file\":\"a.zip\",\"size\":5,\"hashType\":\"quickxor\",\"hash\":\"h\"}}\n{\"end\":true}\n");
            return request;
        });
        var replies = Task.Run(async () =>
        {
            var list = new List<CheckReply>();
            await foreach (var reply in CheckClient.Ask("Y:", "Job/run", ["a.zip"], [], ["a.zip"], default, name)) list.Add(reply);
            return list;
        }).GetAwaiter().GetResult();
        check(replies.Count == 2 && replies[0].File is { File: "a.zip", Size: 5, Hash: "h" } && replies[1].End, "check answers are read, signs of life skipped");
        check(server.GetAwaiter().GetResult() is { } sent && sent.Contains("\"mount\":\"Y:\"") && sent.Contains("\"folder\":\"Job/run\"") && sent.Contains("\"files\":[\"a.zip\"]") && sent.Contains("\"cache\":[\"a.zip\"]"), "check request has the expected shape");
    }
}
