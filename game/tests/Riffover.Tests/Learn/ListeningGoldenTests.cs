using System.Text.Json;
using System.Text.Json.Serialization;
using Riffover.Charts;
using Riffover.Charts.Learn;
using Xunit.Abstractions;

namespace Riffover.Tests.Learn;

/// <summary>
/// What the listening half of the charter (tempo, beats, onset envelope) must produce for each
/// synthetic song, kept in Golden/*.json. The C# charter is the only implementation; these
/// files pin its analysis so a DSP change can't drift unnoticed.
///
/// The files were captured from the C# charter at generator 1.3.1, the last version CI checked
/// against the original librosa implementation (BPM identical, 97.5-100% of beats within 30 ms,
/// over 99.9% of envelope samples within 3/255). If you change the analysis on purpose, check
/// the result with tools/eval, then rewrite them: set RIFFOVER_UPDATE_GOLDEN=1 and run the tests.
/// </summary>
public sealed class ListeningGoldenFixture
{
    public static string GoldenDir { get; } = Path.Combine(FindRepoRoot(), "game", "tests", "Riffover.Tests", "Learn", "Golden");

    public static bool Update => Environment.GetEnvironmentVariable("RIFFOVER_UPDATE_GOLDEN") == "1";

    public Dictionary<string, Chart> Charts { get; } = new();
    public Dictionary<string, string> Json { get; } = new();
    public Dictionary<string, Golden?> Expected { get; } = new();

    public ListeningGoldenFixture()
    {
        foreach (var spec in SyntheticSongs.Fixtures)
        {
            var samples = SyntheticSongs.Render(spec);
            var chart = ChartGenerator.Generate(samples, spec.SampleRate, spec.Name, "Riffover Tests", spec.SongDurationSec, spec.StartOffsetSec);
            var json = ChartGenerator.ToJson(chart);
            Json[spec.Name] = json;
            Charts[spec.Name] = JsonSerializer.Deserialize<Chart>(json, Chart.JsonOptions)!;

            var path = Path.Combine(GoldenDir, spec.Name + ".json");
            if (Update)
            {
                Directory.CreateDirectory(GoldenDir);
                File.WriteAllText(path, JsonSerializer.Serialize(Golden.From(Charts[spec.Name], json), Golden.Options) + "\n");
            }

            Expected[spec.Name] = File.Exists(path) ? JsonSerializer.Deserialize<Golden>(File.ReadAllText(path), Golden.Options) : null;
        }
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "game", "project.godot")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Couldn't find the repo root (game/project.godot) above " + AppContext.BaseDirectory);
    }
}

/// <summary>The listening half of one synthetic song's chart, plus the chart file's JSON shape.</summary>
public sealed class Golden
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public double Bpm { get; set; }
    public double DurationSec { get; set; }
    public double ChartStartSec { get; set; }
    public List<double> Beats { get; set; } = new();
    public double EnvelopeRate { get; set; }
    public double EnvelopeStartSec { get; set; }
    public List<int> Envelope { get; set; } = new();
    public string Shape { get; set; } = "";

    public static Golden From(Chart c, string json) => new()
    {
        Bpm = c.Bpm,
        DurationSec = c.DurationSec,
        ChartStartSec = c.ChartStartSec,
        Beats = c.Beats.ToList(),
        EnvelopeRate = c.Envelope!.Rate,
        EnvelopeStartSec = c.Envelope.StartSec,
        Envelope = c.Envelope.Data.ToList(),
        Shape = ListeningGoldenTests.Shape(JsonDocument.Parse(json).RootElement),
    };
}

public sealed class ListeningGoldenTests(ListeningGoldenFixture fx, ITestOutputHelper output) : IClassFixture<ListeningGoldenFixture>
{
    // Same tolerances the port met against librosa, so a run-to-run or platform wobble passes
    // and a real change fails. bpm comes from a discrete lag grid: 1% means "the same lag".
    private const double BpmRelTol = 0.01;
    private const double BeatTolSec = 0.030;
    private const double MinBeatMatch = 0.95;

    public static TheoryData<string> Names()
    {
        var d = new TheoryData<string>();
        foreach (var s in SyntheticSongs.Fixtures)
        {
            d.Add(s.Name);
        }

        return d;
    }

    private Golden Expected(string name) => fx.Expected[name]
        ?? throw new Xunit.Sdk.XunitException($"No golden file for {name} in {ListeningGoldenFixture.GoldenDir}. Run the tests once with RIFFOVER_UPDATE_GOLDEN=1.");

    [Theory]
    [MemberData(nameof(Names))]
    public void Bpm_matches(string name)
    {
        double want = Expected(name).Bpm, got = fx.Charts[name].Bpm;
        output.WriteLine($"{name}: bpm expected {want}, got {got}");
        Assert.InRange(Math.Abs(got - want) / want, 0, BpmRelTol);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Beats_match(string name)
    {
        var want = Expected(name).Beats;
        var got = fx.Charts[name].Beats;
        int matched = Match(want, got, BeatTolSec).Count;
        double rate = matched / (double)Math.Max(want.Count, got.Count);
        output.WriteLine($"{name}: beats expected {want.Count}, got {got.Count}, within {BeatTolSec * 1000} ms: {rate:P1}");
        Assert.True(rate >= MinBeatMatch, $"beat match {rate:P1} < {MinBeatMatch:P0}");
        Assert.InRange(got.Count - want.Count, -2, 2);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Envelope_matches(string name)
    {
        var want = Expected(name);
        var got = fx.Charts[name].Envelope!;
        Assert.Equal(want.EnvelopeRate, got.Rate);
        Assert.Equal(want.EnvelopeStartSec, got.StartSec);
        Assert.Equal(want.Envelope.Count, got.Data.Count);
        double rate = want.Envelope.Zip(got.Data).Count(p => Math.Abs(p.First - p.Second) <= 3) / (double)want.Envelope.Count;
        output.WriteLine($"{name}: envelope within 3 of 255: {rate:P2}");
        Assert.True(rate >= 0.995, $"envelope agreement {rate:P2}");
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Header_and_shape_match(string name)
    {
        var want = Expected(name);
        var got = fx.Charts[name];
        Assert.Equal(want.DurationSec, got.DurationSec);
        Assert.Equal(want.ChartStartSec, got.ChartStartSec);
        Assert.Equal(want.Shape, Shape(JsonDocument.Parse(fx.Json[name]).RootElement));
    }

    /// <summary>
    /// The chart's beats sit on the song's real beats: the median distance from each charted beat
    /// to the nearest true beat (the synthesizer's grid) is small. The beat tracker alone is
    /// coarse; the chart aligns its beats to the hits (<see cref="ChartRules.AlignBeats"/>).
    /// </summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void Beats_sit_on_the_true_beats(string name)
    {
        var spec = SyntheticSongs.Fixtures.First(s => s.Name == name);
        double beat = 60.0 / spec.Bpm;
        double t0 = (spec.QuietIntroSec > 0 ? spec.QuietIntroSec : 0.4) + spec.StartOffsetSec;
        double Err(IEnumerable<double> beats)
        {
            var errs = beats.Where(b => b >= t0).Select(b =>
            {
                double k = Math.Round((b - t0) / (beat / 2)); // nearest true 8th
                return Math.Abs(b - (t0 + k * beat / 2));
            }).OrderBy(x => x).ToList();
            return errs.Count == 0 ? double.NaN : errs[errs.Count / 2];
        }

        double charted = Err(fx.Charts[name].Beats), tracker = Err(Expected(name).Beats);
        output.WriteLine($"{name}: median beat error {charted * 1000:0.0} ms (tracker alone {tracker * 1000:0.0} ms)");
        Assert.True(charted <= 0.015, $"median beat error {charted * 1000:0.0} ms");
    }

    /// <summary>Field names, nesting and JSON value kinds (ints vs floats kept apart), with arrays collapsed.</summary>
    internal static string Shape(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => "{" + string.Join(",", e.EnumerateObject().Select(p => p.Name + ":" + Shape(p.Value))) + "}",
        JsonValueKind.Array => "[" + string.Join("|", e.EnumerateArray().Select(Shape).Distinct()) + "]",
        JsonValueKind.Number => e.GetRawText().Contains('.') || e.GetRawText().Contains('e') ? "float" : "int",
        _ => e.ValueKind.ToString(),
    };

    /// <summary>One-to-one matching of two ascending time lists within a tolerance.</summary>
    internal static List<(int A, int B)> Match(IReadOnlyList<double> a, IReadOnlyList<double> b, double tol)
    {
        var pairs = new List<(int, int)>();
        int j = 0;
        for (int i = 0; i < a.Count; i++)
        {
            while (j < b.Count && b[j] < a[i] - tol)
            {
                j++;
            }

            if (j < b.Count && Math.Abs(b[j] - a[i]) <= tol)
            {
                pairs.Add((i, j));
                j++;
            }
        }

        return pairs;
    }
}
