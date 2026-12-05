using System.Globalization;
using System.Text.Json;
using NVorbis;
using Riffover.Charts;
using Riffover.Charts.Export;
using Riffover.Charts.Import;
using Riffover.Charts.Learn;

// Usage: dotnet run --project tools/chartgen -c Release -- <song folder>... [--force]
//
// Each folder holds song.ogg (the full song, or the backing track) and optionally guitar.ogg (a
// separated guitar stem). The charter listens to the mix of both (tempo from the mix, notes from
// the guitar stem when there is one) and the four difficulties are written to notes.mid, then
// read back the way the game reads them to check nothing was lost. chartgen.json next to it
// records the charter version and the chart's stats. An existing notes.mid is kept unless
// --force is given.
//
//        dotnet run --project tools/chartgen -c Release -- export <song folder or .sng>... --out <folder> [--format chart|mid|sng]
//
// Rewrites songs (the game's library folders under charts/ in its user data folder, or any
// community song) as a song folder with song.ini and notes.chart (or notes.mid), or a .sng, under
// <folder>, the way the game reads them. Charts only, never audio. Only what Riffover reads is
// written: vocals, venue and other tracks it doesn't read are left out.

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

if (args.Length > 0 && args[0] == "export")
{
    return Export(args[1..]);
}

var folders = args.Where(a => !a.StartsWith("--")).ToList();
bool force = args.Contains("--force");
if (folders.Count == 0 || folders.Any(f => !Directory.Exists(f)))
{
    Console.Error.WriteLine("usage: chartgen <song folder>... [--force]");
    return 2;
}

int failed = 0;
foreach (var dir in folders)
{
    var name = Path.GetFileName(Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
    var song = Path.Combine(dir, "song.ogg");
    var guitar = Path.Combine(dir, "guitar.ogg");
    var output = Path.Combine(dir, "notes.mid");
    if (!File.Exists(song))
    {
        Console.Error.WriteLine($"{name}: no song.ogg");
        failed++;
        continue;
    }

    if (File.Exists(output) && !force)
    {
        Console.WriteLine($"{name}: notes.mid exists, skipped (--force to replace)");
        continue;
    }

    var started = DateTime.UtcNow;
    var (songMono, rate) = Decode(song);
    LearnAnalysis analysis;
    if (File.Exists(guitar))
    {
        var (guitarMono, guitarRate) = Decode(guitar);
        if (guitarRate != rate)
        {
            Console.Error.WriteLine($"{name}: guitar.ogg is {guitarRate} Hz, song.ogg {rate} Hz");
            failed++;
            continue;
        }

        var mix = new float[Math.Max(songMono.Length, guitarMono.Length)];
        for (int i = 0; i < mix.Length; i++)
        {
            mix[i] = (i < songMono.Length ? songMono[i] : 0) + (i < guitarMono.Length ? guitarMono[i] : 0);
        }

        Normalize(mix);
        analysis = ChartGenerator.Analyze(mix, guitarMono, rate);
    }
    else
    {
        analysis = ChartGenerator.Analyze(songMono, rate);
    }

    double duration = songMono.Length / (double)rate;
    var chart = ChartGenerator.BuildChart(analysis, name, "", duration, 0);
    var stamp = $"{ChartGenerator.GeneratorId} {ChartGenerator.GeneratorVersion}";
    var bytes = MidiChartWriter.Write(chart, stamp);

    // Read it back as the game will, and describe what a player gets.
    var back = MidiChart.Read(bytes, name, "", duration);
    var guitarPart = back.Parts[Chart.Key(Instrument.Guitar)];
    var stats = new Dictionary<string, object>
    {
        ["generator"] = ChartGenerator.GeneratorId,
        ["version"] = ChartGenerator.GeneratorVersion,
        ["guitarStem"] = File.Exists(guitar),
        ["durationSec"] = Math.Round(duration, 3),
        ["bpm"] = chart.Bpm,
    };
    var problems = new List<string>();
    int previous = 0;
    foreach (var d in ChartRules.Difficulties.Select(d => d.Name))
    {
        var made = chart.Difficulties.TryGetValue(d, out var m) ? m : new();
        var read = guitarPart.TryGetValue(d, out var r) ? r : new();
        if (read.Count != made.Count)
        {
            problems.Add($"{d}: wrote {made.Count} notes, read back {read.Count}");
        }

        var strums = read.GroupBy(n => Math.Round(n.T, 3)).ToList();
        if (strums.Count == 0)
        {
            problems.Add($"{d}: no notes");
            stats[d] = new { notes = 0 };
            continue;
        }

        double span = Math.Max(1, read[^1].T - read[0].T);
        var gaps = strums.Select(g => g.Key).Zip(strums.Skip(1).Select(g => g.Key), (a, b) => b - a).ToList();
        stats[d] = new
        {
            notes = strums.Count,
            gems = read.Count,
            nps = Math.Round(strums.Count / span, 2),
            chords = Math.Round(strums.Count(g => g.Count() > 1) / (double)strums.Count, 3),
            sustains = Math.Round(read.Count(n => n.Len > 0) / (double)read.Count, 3),
            lanes = Enumerable.Range(0, 5).Select(l => read.Count(n => n.Lane == l)).ToArray(),
            firstSec = read[0].T,
            longestGapSec = gaps.Count == 0 ? 0 : Math.Round(gaps.Max(), 2),
        };
        if (strums.Count < previous)
        {
            problems.Add($"{d}: fewer notes than the difficulty below");
        }

        previous = strums.Count;
    }

    stats["problems"] = problems;
    File.WriteAllBytes(output, bytes);
    File.WriteAllText(Path.Combine(dir, "chartgen.json"), JsonSerializer.Serialize(stats, new JsonSerializerOptions { WriteIndented = true }));
    string Count(string d) => stats.TryGetValue(d, out var s) && s.GetType().GetProperty("notes")?.GetValue(s) is int n ? n.ToString() : "0";
    Console.WriteLine($"{name}: {chart.Bpm:0.0} BPM, {duration:0}s, notes {Count("easy")}/{Count("medium")}/{Count("hard")}/{Count("expert")}" +
                      $"{(File.Exists(guitar) ? ", guitar stem" : "")}, {(DateTime.UtcNow - started).TotalSeconds:0}s{(problems.Count > 0 ? "  PROBLEMS: " + string.Join("; ", problems) : "")}");
    if (problems.Count > 0)
    {
        failed++;
    }
}

return failed == 0 ? 0 : 1;

static (float[] Mono, int Rate) Decode(string file)
{
    using var r = new VorbisReader(file);
    int ch = r.Channels, rate = r.SampleRate;
    var buf = new float[rate * ch];
    var mono = new List<float>((int)Math.Min(int.MaxValue, r.TotalSamples));
    int n;
    while ((n = r.ReadSamples(buf, 0, buf.Length)) > 0)
    {
        for (int i = 0; i + ch <= n; i += ch)
        {
            float s = 0;
            for (int c = 0; c < ch; c++)
            {
                s += buf[i + c];
            }

            mono.Add(s / ch);
        }
    }

    return (mono.ToArray(), rate);
}

static void Normalize(float[] mix)
{
    float peak = mix.Length == 0 ? 0 : mix.Max(MathF.Abs);
    if (peak > 1)
    {
        for (int i = 0; i < mix.Length; i++)
        {
            mix[i] /= peak;
        }
    }
}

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
        Console.Error.WriteLine("usage: chartgen export <song folder or .sng>... --out <folder> [--format chart|mid|sng]");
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
