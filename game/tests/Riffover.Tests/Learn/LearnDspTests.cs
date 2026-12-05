using System.Text.Json;
using Riffover.Charts;
using Riffover.Charts.Learn;

namespace Riffover.Tests.Learn;

/// <summary>Building blocks of the C# learn pass, and its end-to-end output, without Python.</summary>
public class LearnDspTests
{
    [Theory]
    [InlineData(8)]
    [InlineData(64)]
    [InlineData(2048)]
    public void Real_fft_matches_a_naive_dft_and_inverts(int n)
    {
        var rng = new Random(n);
        var x = Enumerable.Range(0, n).Select(_ => rng.NextDouble() * 2 - 1).ToArray();
        var re = new double[n / 2 + 1];
        var im = new double[n / 2 + 1];
        var scratch = new double[n];
        var fft = Fft.Get(n);
        fft.RealForward(x, re, im, scratch);
        for (int k = 0; k <= n / 2; k++)
        {
            double sr = 0, si = 0;
            for (int j = 0; j < n; j++)
            {
                double a = -2 * Math.PI * k * j / n;
                sr += x[j] * Math.Cos(a);
                si += x[j] * Math.Sin(a);
            }

            Assert.True(Math.Abs(sr - re[k]) < 1e-9 * n, $"re[{k}]");
            Assert.True(Math.Abs(si - im[k]) < 1e-9 * n, $"im[{k}]");
        }

        var back = new double[n];
        fft.RealInverse(re, im, back, scratch);
        for (int j = 0; j < n; j++)
        {
            Assert.Equal(x[j], back[j], 12);
        }
    }

    [Fact]
    public void Median_filter_matches_naive_reflect()
    {
        var rng = new Random(3);
        foreach (int n in new[] { 1, 5, 20, 200 })
        {
            var x = Enumerable.Range(0, n).Select(_ => (float)Math.Round(rng.NextDouble() * 10, 1)).ToArray();
            var got = new float[n];
            Hpss.MedianFilter(x, got, 31, new float[31]);
            for (int i = 0; i < n; i++)
            {
                var w = Enumerable.Range(i - 15, 31).Select(j => x[Reflect(j, n)]).OrderBy(v => v).ToArray();
                Assert.Equal(w[15], got[i]);
            }
        }

        static int Reflect(int i, int n)
        {
            int p = 2 * n, m = ((i % p) + p) % p;
            return m < n ? m : p - 1 - m;
        }
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    [InlineData(16000)]
    public void Resampler_keeps_in_band_sines_and_length(int rate)
    {
        int n = rate * 2;
        var x = Enumerable.Range(0, n).Select(i => (float)Math.Sin(2 * Math.PI * 1000 * i / rate)).ToArray();
        var y = Resampler.Resample(x, rate, 22050);
        Assert.Equal((long)Math.Ceiling(n * 22050.0 / rate), y.Length);
        // Away from the edges, the output is the same 1 kHz sine at 22050 Hz, in phase.
        for (int i = 2000; i < y.Length - 2000; i += 37)
        {
            Assert.Equal(Math.Sin(2 * Math.PI * 1000 * i / 22050.0), y[i], 3);
        }
    }

    [Fact]
    public void Resampler_rejects_content_above_the_new_nyquist()
    {
        int rate = 44100, n = rate;
        var x = Enumerable.Range(0, n).Select(i => (float)Math.Sin(2 * Math.PI * 15000 * i / rate)).ToArray();
        var y = Resampler.Resample(x, rate, 22050);
        double rms = Math.Sqrt(y.Skip(2000).Take(y.Length - 4000).Average(v => v * v));
        Assert.True(rms < 1e-4, $"alias rms {rms}");
    }

    [Theory]
    [InlineData("float")]
    [InlineData("pcm16")]
    public void Wav_round_trip(string kind)
    {
        var path = Path.Combine(Path.GetTempPath(), $"riffover-wav-{Guid.NewGuid():N}.wav");
        try
        {
            var x = Enumerable.Range(0, 1000).Select(i => (float)Math.Sin(i / 10.0) * 0.5f).ToArray();
            if (kind == "float")
            {
                WavFile.WriteFloat32(path, x, 48000);
            }
            else
            {
                WavFile.WritePcm16(path, x, 48000);
            }

            var (y, rate) = WavFile.ReadMono(path);
            Assert.Equal(48000, rate);
            Assert.Equal(x.Length, y.Length);
            for (int i = 0; i < x.Length; i++)
            {
                Assert.True(Math.Abs(x[i] - y[i]) <= (kind == "float" ? 0 : 1.0 / 32767), $"sample {i}");
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Wav_reader_mixes_stereo_pcm24_to_mono()
    {
        // 2 frames of stereo 24-bit: (0.5, -0.5) and (0.25, 0.75).
        using var ms = new MemoryStream();
        using (var bw = new BinaryWriter(ms, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            int[] s = { 4194304, -4194304, 2097152, 6291456 };
            bw.Write("RIFF"u8.ToArray());
            bw.Write(36 + s.Length * 3);
            bw.Write("WAVEfmt "u8.ToArray());
            bw.Write(16);
            bw.Write((ushort)1);
            bw.Write((ushort)2);
            bw.Write(44100);
            bw.Write(44100 * 6);
            bw.Write((ushort)6);
            bw.Write((ushort)24);
            bw.Write("data"u8.ToArray());
            bw.Write(s.Length * 3);
            foreach (var v in s)
            {
                bw.Write((byte)(v & 0xFF));
                bw.Write((byte)((v >> 8) & 0xFF));
                bw.Write((byte)((v >> 16) & 0xFF));
            }
        }

        ms.Position = 0;
        var (y, rate) = WavFile.ReadMono(ms);
        Assert.Equal(44100, rate);
        Assert.Equal(new[] { 0.0f, 0.5f }, y);
    }

    [Fact]
    public void Short_audio_is_refused_with_a_player_message()
    {
        var x = new float[44100 * 4];
        var e = Assert.Throws<InvalidOperationException>(() => ChartGenerator.Generate(x, 44100, "t", "a", 0, 0));
        Assert.Equal("Only heard 4.0s of audio; nothing to chart.", e.Message);
    }

    [Fact]
    public void Silence_gives_an_empty_but_valid_chart()
    {
        var chart = ChartGenerator.Generate(new float[22050 * 6], 22050, "t", "a", 0, 0);
        Assert.Equal(0.0, chart.Bpm);
        Assert.Empty(chart.Beats);
        Assert.All(chart.Difficulties.Values, Assert.Empty);
        Assert.NotNull(JsonSerializer.Deserialize<Chart>(ChartGenerator.ToJson(chart), Chart.JsonOptions));
    }

    [Fact]
    public void Cancellation_is_honoured()
    {
        var x = SyntheticSongs.Render(SyntheticSongs.Fixtures[0]);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => ChartGenerator.Generate(x, 44100, "t", "a", 0, 0, cts.Token));
    }

    /// <summary>
    /// The JSON learn.py writes, field by field (see docs/chart-format.md), with int vs float
    /// kept apart. Checked against live Python output in LearnComparisonTests too.
    /// </summary>
    private const string ExpectedShape =
        "{version:int,title:String,artist:String,durationSec:float,bpm:float,chartStartSec:float,beats:[float]," +
        "difficulties:{easy:[{t:float,lane:int,len:float}],medium:[{t:float,lane:int,len:float}]," +
        "hard:[{t:float,lane:int,len:float}],expert:[{t:float,lane:int,len:float}]}," +
        "envelope:{rate:float,startSec:float,data:[int]},generator:String}";

    [Fact]
    public void End_to_end_json_has_the_learn_py_shape_and_loads_in_the_game()
    {
        var spec = SyntheticSongs.Fixtures[0];
        var x = SyntheticSongs.Render(spec);
        var chart = ChartGenerator.Generate(x, spec.SampleRate, "Tést \"Song\"", "Bänd", 43.0, 1.25);
        var json = ChartGenerator.ToJson(chart);

        Assert.Equal(ExpectedShape, LearnComparisonTests.Shape(JsonDocument.Parse(json).RootElement));
        Assert.DoesNotContain(": ", json); // separators=(",", ":")
        Assert.DoesNotContain(", ", json);
        Assert.StartsWith("{\"version\":1,\"title\":\"T\\u00e9st \\\"Song\\\"\",\"artist\":\"B\\u00e4nd\",\"durationSec\":43.0,", json);

        var loaded = Chart.Parse(json)!; // the game's loader: upgrades version 1 to parts
        Assert.Equal("Tést \"Song\"", loaded.Title);
        Assert.Equal(chart.Bpm, loaded.Bpm);
        Assert.Equal(1.25, loaded.ChartStartSec);
        Assert.Equal(chart.Beats.Length, loaded.Beats.Count);
        Assert.InRange(loaded.Bpm, 110, 125);
        foreach (Difficulty d in Enum.GetValues<Difficulty>())
        {
            var notes = loaded.NotesFor(d);
            Assert.NotEmpty(notes);
            Assert.All(notes, n => Assert.InRange(n.T, 1.25, 43.0));
        }

        Assert.Equal(ChartGenerator.GeneratorName, loaded.Generator);
        Assert.Equal(86.1328, loaded.Envelope!.Rate);
    }
}
