using System.Net;
using System.Text;

namespace C2ZipZip.Core;

// ANCHOR HTML_LOG: simple and readable; warnings orange, errors red.
public static class HtmlLog
{
    /// <summary>The files and folders behind the warnings of a saved log.</summary>
    public static List<(string Path, bool Locked)> Warnings(string html) =>
        System.Text.RegularExpressions.Regex.Matches(html, "<li class=\"Warning\" data-path=\"([^\"]*)\"( data-locked=\"1\")?>")
            .Select(m => (Path: WebUtility.HtmlDecode(m.Groups[1].Value), Locked: m.Groups[2].Success))
            .DistinctBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToList();

    public static void Write(string file, RunRecord record, RunProgress progress, IReadOnlyList<RunMessage> messages)
    {
        static string E(string text) => WebUtility.HtmlEncode(text);
        var html = new StringBuilder("<!DOCTYPE html>\n<meta charset=\"utf-8\">\n");
        html.Append($"<title>{E(record.JobName)}</title>\n<style>body{{font:15px Segoe UI,sans-serif;margin:24px;color:#222}}" +
            "table{border-collapse:collapse;margin-bottom:20px}td{border:1px solid #ccc;padding:4px 10px}td:first-child{font-weight:600}" +
            ".Warning{color:#c66a00}.Error,.Failed{color:#c62828}.Success{color:#2e7d32}.Warnings,.Canceled{color:#c66a00}li{margin:2px 0}" +
            ".group{position:relative}.group input{position:absolute;opacity:0}.group label{display:block;margin:10px 0 4px;font-weight:600;cursor:pointer}" +
            ".group label:before{content:'\\25B6\\00A0\\00A0'}.group input:checked+label:before{content:'\\25BC\\00A0\\00A0'}" +
            ".group input:focus+label{text-decoration:underline}.group ul{display:none}.group input:checked+label+ul{display:block}</style>\n");
        html.Append($"<h1>{E(record.JobName)}</h1>\n<table>\n");
        void Row(string key, string value, string css = "") => html.Append($"<tr><td>{E(L.Text(key))}</td><td class=\"{css}\">{E(value)}</td></tr>\n");
        Row("ColumnJobStatus", L.Text("Status" + record.Status), record.Status.ToString());
        Row("ColumnBackupMethod", L.Text("JobType" + record.Type) + " · " + L.Text("Compression" + record.Compression));
        Row("ColumnStorage", record.StorageName);
        Row("LogTargetFolder", progress.Target);
        Row("ColumnSelections", record.Selections);
        Row("ColumnStartTime", record.Started.ToString("G"));
        Row("ColumnEndTime", record.Ended?.ToString("G") ?? "");
        Row("LogDuration", Format.Duration(record.Elapsed));
        Row("LogFiles", progress.Files.ToString("N0"));
        Row("LogSkipped", progress.Skipped.ToString("N0"));
        Row("LogSourceBytes", Format.Size(record.Bytes));
        Row("LogWrittenBytes", Format.Size(record.WrittenBytes));
        if (record.Bytes > 0 && record.WrittenBytes > 0) Row("LogFactor", Format.Factor((double)record.Bytes / record.WrittenBytes));
        html.Append("</table>\n");
        if (messages.Count > 0)
        {
            html.Append($"<h2>{E(L.Text("LogMessages"))}</h2>\n");
            void List(IEnumerable<RunMessage> list)
            {
                html.Append("<ul>\n");
                foreach (var message in list)
                {
                    // ANCHOR LOG_PATHS: what "ignore warnings" in the log window reads back.
                    string data = message.Path is null ? "" : $" data-path=\"{E(message.Path)}\"{(message.Locked ? " data-locked=\"1\"" : "")}";
                    html.Append($"<li class=\"{message.Kind}\"{data}>{E(message.Text)}</li>\n");
                }
                html.Append("</ul>\n");
            }
            List(messages.Where(m => m.Group is null));
            int number = 0;
            foreach (var group in messages.Where(m => m.Group is not null).GroupBy(m => m.Group!))
            {
                string id = "g" + number++;
                html.Append($"<div class=\"group\"><input type=\"checkbox\" id=\"{id}\"><label for=\"{id}\" class=\"{group.Max(m => m.Kind)}\">" +
                    $"{E(L.Text(group.Key))} ({group.Count():N0})</label>\n");
                List(group);
                html.Append("</div>\n");
            }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, html.ToString());
    }
}
