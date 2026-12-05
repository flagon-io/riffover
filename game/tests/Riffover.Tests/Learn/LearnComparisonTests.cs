using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Riffover.Charts;
using Riffover.Charts.Learn;
using Xunit.Abstractions;

namespace Riffover.Tests.Learn;

/// <summary>
/// Renders the synthetic fixtures once, charts each with the C# port and with the Python
/// reference (one Python process for all of them), and keeps both charts for the tests below.
/// </summary>
public sealed class LearnComparisonFixture : IDisposable
{
    public string WorkDir { get; } = Path.Combine(Path.GetTempPath(), "riffover-learn-cmp-" + Guid.NewGuid().ToString("N")[..8]);
    public Dictionary<string, Chart> CSharp { get; } = new();
    public Dictionary<string, string> CSharpJson { get; } = new();
    public Dictionary<string, Chart> Python { get; } = new();
    public Dictionary<string, string> PythonJson { get; } = new();
    public Dictionary<string, double> CSharpSeconds { get; } = new();
    public string? PythonUnavailable { get; }
    public string PythonInfo { get; } = "";

    public LearnComparisonFixture()
    {
        Directory.CreateDirectory(WorkDir);
        var jobs = new List<PythonReference.Job>();
        foreach (var spec in SyntheticSongs.Fixtures)
        {
            var samples = SyntheticSongs.Render(spec);
            var wav = Path.Combine(WorkDir, spec.Name + ".wav");
            WavFile.WriteFloat32(wav, samples, spec.SampleRate);

            // Read back through the WAV helper so both sides see the same file.
            var (mono, rate) = WavFile.ReadMono(wav);
            var sw = Stopwatch.StartNew();
            var chart = ChartGenerator.Generate(mono, rate, spec.Name, "Riffover Tests", spec.SongDurationSec, spec.StartOffsetSec);
            CSharpSeconds[spec.Name] = sw.Elapsed.TotalSeconds;
            var json = ChartGenerator.ToJson(chart);
            CSharpJson[spec.Name] = json;
            CSharp[spec.Name] = JsonSerializer.Deserialize<Chart>(json, Chart.JsonOptions)!;

            jobs.Add(new PythonReference.Job(wav, Path.Combine(WorkDir, spec.Name + ".py.json"), spec.Name, "Riffover Tests",
                spec.SongDurationSec, spec.StartOffsetSec));
        }

        var (python, why) = PythonReference.Find();
        if (python == null)
        {
            PythonUnavailable = why;
            return;
        }

        PythonInfo = why;
        PythonReference.RunLearn(python, jobs, WorkDir);
        foreach (var spec in SyntheticSongs.Fixtures)
        {
            var path = Path.Combine(WorkDir, spec.Name + ".py.json");
            PythonJson[spec.Name] = File.ReadAllText(path);
            Python[spec.Name] = Chart.Load(path);
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(WorkDir, recursive: true);
        }
        catch (IOException)
        {
            // best effort; it's in the temp dir
        }
    }
}

/// <summary>
/// Cross-implementation check: the C# learn pass against tools/learn/learn.py on the same WAVs.
///
/// The port is faithful but not bit-exact: librosa runs in float32, resamples with soxr, and
/// computes the CQT octave by octave on downsampled audio, where the port works in float64 with
/// its own resampler and a direct CQT. Onsets that sit right at a peak-picking threshold can
/// therefore flip, and a flipped onset shifts which neighbours survive each difficulty's
/// spacing rules. The tolerances below are what the port actually meets on these fixtures,
/// with some headroom; the measured numbers are printed with each test.
/// </summary>
public sealed class LearnComparisonTests(LearnComparisonFixture fx, ITestOutputHelper output) : IClassFixture<LearnComparisonFixture>
{
    // bpm comes from a discrete grid of autocorrelation lags (steps of 3-6% at these tempos), so
    // 1% means "picked the same lag". Measured: identical on every fixture.
    private const double BpmRelTol = 0.01;

    // Beats: within 30 ms (about one 23 ms beat frame), for at least this share of beats.
    // Measured 97.5-100%: the misses are 1-2 frame shifts inside the one-bar breaks, where the
    // envelope is nearly flat and the DP is choosing between near-equal paths.
    private const double BeatTolSec = 0.030;
    private const double MinBeatMatch = 0.95;

    // Notes aren't compared any more: since generator 1.2.0 the C# charter is the source of truth
    // for note placement and is tuned against hand-made charts with tools/eval. Python remains
    // the reference for the listening half (tempo, beats, envelope), checked above and below.

    public static TheoryData<string> Names()
    {
        var d = new TheoryData<string>();
        foreach (var s in SyntheticSongs.Fixtures)
        {
            d.Add(s.Name);
        }

        return d;
    }

    private bool Skip()
    {
        if (fx.PythonUnavailable == null)
        {
            output.WriteLine("Python reference: " + fx.PythonInfo);
            return false;
        }

        var msg = "Python reference (librosa) not available, comparison skipped: " + fx.PythonUnavailable;
        if (PythonReference.Required)
        {
            Assert.Fail("RIFFOVER_REQUIRE_PYTHON_REFERENCE=1 but " + msg);
        }

        output.WriteLine(msg);
        return true;
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Bpm_matches(string name)
    {
        if (Skip())
        {
            return;
        }

        double py = fx.Python[name].Bpm, cs = fx.CSharp[name].Bpm;
        output.WriteLine($"{name}: bpm python {py} c# {cs} (c# analysis {fx.CSharpSeconds[name]:0.00}s)");
        Assert.InRange(Math.Abs(cs - py) / py, 0, BpmRelTol);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Beats_match(string name)
    {
        if (Skip())
        {
            return;
        }

        var py = fx.Python[name].Beats;
        var cs = fx.CSharp[name].Beats;
        int matched = Match(py, cs, BeatTolSec).Count;
        double rate = matched / (double)Math.Max(py.Count, cs.Count);
        output.WriteLine($"{name}: beats python {py.Count} c# {cs.Count}, matched within {BeatTolSec * 1000} ms: {matched} ({rate:P1})");
        Assert.True(rate >= MinBeatMatch, $"beat match {rate:P1} < {MinBeatMatch:P0}");
        Assert.InRange(cs.Count - py.Count, -2, 2);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Envelope_matches(string name)
    {
        if (Skip())
        {
            return;
        }

        var py = fx.Python[name].Envelope!;
        var cs = fx.CSharp[name].Envelope!;
        Assert.Equal(py.Rate, cs.Rate);
        Assert.Equal(py.StartSec, cs.StartSec);
        Assert.Equal(py.Data.Count, cs.Data.Count);
        int close = py.Data.Zip(cs.Data).Count(p => Math.Abs(p.First - p.Second) <= 3);
        double meanAbs = py.Data.Zip(cs.Data).Average(p => Math.Abs(p.First - p.Second));
        double rate = close / (double)py.Data.Count;
        output.WriteLine($"{name}: envelope {py.Data.Count} samples at {py.Rate}/s, within 3 of 255: {rate:P2}, mean |diff| {meanAbs:0.000}");
        Assert.True(rate >= 0.995, $"envelope agreement {rate:P2}"); // measured >= 99.9%
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Header_fields_match(string name)
    {
        if (Skip())
        {
            return;
        }

        var py = fx.Python[name];
        var cs = fx.CSharp[name];
        Assert.Equal(py.Version, cs.Version);
        Assert.Equal(py.Title, cs.Title);
        Assert.Equal(py.Artist, cs.Artist);
        Assert.Equal(py.DurationSec, cs.DurationSec);
        Assert.Equal(py.ChartStartSec, cs.ChartStartSec);
    }

    [Fact]
    public void Json_shape_matches_python()
    {
        if (Skip())
        {
            return;
        }

        foreach (var name in fx.PythonJson.Keys)
        {
            var py = Shape(JsonDocument.Parse(fx.PythonJson[name]).RootElement);
            var cs = Shape(JsonDocument.Parse(fx.CSharpJson[name]).RootElement);
            Assert.Equal(py, cs);
        }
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
                // Prefer the closer of this and the next candidate for a[i + 1].
                pairs.Add((i, j));
                j++;
            }
        }

        return pairs;
    }
}
