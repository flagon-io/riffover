using Riffover.Game.Vocals;

namespace Riffover.Tests.Vocals;

/// <summary>Microphone delay from clicks heard through the microphone.</summary>
public class MicCalibrationTests
{
    private const int Rate = 16000;

    /// <summary>A recording of clicks that came out of the speakers at <paramref name="clicks"/>, heard <paramref name="delay"/> later, over noise.</summary>
    private static float[] Recording(IReadOnlyList<double> clicks, double delay, double noise = 0.005, double level = 0.3, int seed = 3, double jitter = 0, int rate = Rate)
    {
        var rng = new Random(seed);
        var n = (int)((clicks[^1] + 1) * rate);
        var x = new float[n];
        for (var i = 0; i < n; i++)
        {
            x[i] = (float)(noise * (rng.NextDouble() * 2 - 1));
        }

        foreach (var c in clicks)
        {
            var at = (int)((c + delay + (rng.NextDouble() * 2 - 1) * jitter) * rate);
            for (var k = 0; k < rate / 50 && at + k < n; k++)
            {
                // A decaying burst, like a stick click through a room.
                x[at + k] += (float)(level * Math.Exp(-k / (rate * 0.004)) * Math.Sin(k * 0.9));
            }
        }

        return x;
    }

    private static readonly double[] Clicks = Enumerable.Range(0, 16).Select(i => 1.0 + i * 0.5).ToArray();

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.035)]
    [InlineData(0.12)]
    [InlineData(0.3)]
    public void The_delay_is_found(double delay)
    {
        var result = MicCalibration.Analyze(Recording(Clicks, delay), Rate, Clicks);

        Assert.NotNull(result);
        Assert.InRange(result!.DelayMs, delay * 1000 - 6, delay * 1000 + 6);
        Assert.True(result.Used >= 14);
    }

    [Fact]
    public void A_mix_rate_of_44_1_khz_reads_the_same_delay()
    {
        const int rate = 14700; // 44100 / 3: the 5 ms window isn't a whole number of samples
        var result = MicCalibration.Analyze(Recording(Clicks, 0.12, rate: rate), rate, Clicks);

        Assert.NotNull(result);
        Assert.InRange(result!.DelayMs, 114, 126);
        Assert.True(result.Used >= 14);
    }

    [Fact]
    public void A_clapping_player_a_little_unsteady_still_gives_the_delay()
    {
        var result = MicCalibration.Analyze(Recording(Clicks, 0.08, jitter: 0.012), Rate, Clicks);

        Assert.NotNull(result);
        Assert.InRange(result!.DelayMs, 70, 90);
        Assert.True(result.SpreadMs > 0);
    }

    [Fact]
    public void Silence_or_noise_gives_no_answer()
    {
        Assert.Null(MicCalibration.Analyze(new float[Rate * 10], Rate, Clicks));
        Assert.Null(MicCalibration.Analyze(Recording(Clicks, 0.05, noise: 0.02, level: 0), Rate, Clicks));
    }

    [Fact]
    public void A_few_stray_sounds_dont_move_it()
    {
        var x = Recording(Clicks, 0.06);
        // Two knocks between clicks.
        foreach (var t in new[] { 3.25, 6.3 })
        {
            var at = (int)(t * Rate);
            for (var k = 0; k < 200; k++)
            {
                x[at + k] += (float)(0.4 * Math.Exp(-k / 60.0));
            }
        }

        var result = MicCalibration.Analyze(x, Rate, Clicks);

        Assert.NotNull(result);
        Assert.InRange(result!.DelayMs, 54, 66);
    }
}
