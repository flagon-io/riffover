using System.Globalization;
using Riffover.Charts.Export;
using Riffover.Charts.Import;

// Usage: dotnet run --project tools/chartexport -c Release -- <song folder or .sng>... --out <folder> [--format chart|mid|sng]
//
// Rewrites songs (the game's library folders under charts/ in its user data folder, or any
// community song) as a song folder with song.ini and notes.chart (or notes.mid), or a .sng, under
// <folder>, the way the game reads them. Charts only, never audio. Only what Riffover reads is
// written: vocals, venue and other tracks it doesn't read are left out.

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

return Export(args);

static int Export(string[] args)
{
    string? Option(string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    var outDir = Option("--out");
    var formatName = Option("--format") ?? "chart";
    var options = new HashSet<string?> { outDir, Option("--format") };
    var files = args.Where(a => !a.StartsWith("--") && !options.Contains(a)).ToList();
    if (outDir == null || files.Count == 0 || !Enum.TryParse<ExportFormat>(formatName, ignoreCase: true, out var format))
    {
        Console.Error.WriteLine("usage: chartexport <song folder or .sng>... --out <folder> [--format chart|mid|sng]");
        return 2;
    }

    var failed = 0;
    foreach (var file in files)
    {
        try
        {
            var chart = Directory.Exists(file) ? ChartImporter.FromFolder(file) : ChartImporter.FromSng(file);
            var path = ChartExporter.Export(chart, outDir, format);
            Console.WriteLine($"{Path.GetFileName(Path.TrimEndingDirectorySeparator(file))} → {path}");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{Path.GetFileName(file)}: {ex.Message}");
            failed++;
        }
    }

    return failed == 0 ? 0 : 1;
}
