namespace C2ZipZip.Core;

// ANCHOR FORMAT: how sizes, ratios and durations read everywhere.
public static class Format
{
    public static string Size(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return $"{value.ToString(unit == 0 || value >= 100 ? "0" : "0.#", System.Globalization.CultureInfo.CurrentCulture)} {units[unit]}";
    }

    public static string Factor(double factor) => $"{factor:0.#}:1";

    /// <summary>"35 minutes 18 seconds"; leading zero parts are left out.</summary>
    public static string Duration(TimeSpan time)
    {
        var parts = new List<string>();
        void Add(int value, string unit)
        {
            if (value > 0 || parts.Count > 0 || unit == "Second") parts.Add($"{value} {L.Text("Unit" + unit + (value == 1 ? "" : "s"))}");
        }
        Add((int)time.TotalDays, "Day");
        Add(time.Hours, "Hour");
        Add(time.Minutes, "Minute");
        Add(time.Seconds, "Second");
        return string.Join(' ', parts);
    }
}
