using Riffover.Charts.Learn;
using Xunit.Abstractions;

namespace Riffover.Tests.Learn;

public sealed class BassCharterTests(ITestOutputHelper output)
{
    private const int Sr = 22050;
    private const double Beat = 0.5;

    /// <summary>A riff that climbs and falls from the open low E, one note a beat, with a kick (a falling thump) on every off-beat.</summary>
    private static readonly int[] Riff = { 28, 31, 33, 35, 38, 35, 33, 31 };

    private static (double[] Y, double[] Times, double[] Pitches) Song(double seconds, bool bass = true)
    {
        var y = new double[(int)(seconds * Sr)];
        var times = new List<double>();
        var pitches = new List<double>();
        int k = 0;
        for (double t = 0.5; t < seconds - 1; t += Beat, k++)
        {
            if (bass)
            {
                int midi = Riff[k % Riff.Length];
                double f = 440 * Math.Pow(2, (midi - 69) / 12.0);
                Add(y, t, 0.24, s => (1 - Math.Exp(-s * 300)) * Math.Exp(-s * 3)
                    * (0.5 * Math.Sin(2 * Math.PI * f * s) + 0.3 * Math.Sin(4 * Math.PI * f * s) + 0.15 * Math.Sin(6 * Math.PI * f * s)));
                times.Add(t);
                pitches.Add(midi);
            }

            Add(y, t + Beat / 2, 0.12, s => 0.5 * Math.Exp(-s * 45) * Math.Sin(2 * Math.PI * (45 * s + 5 * (1 - Math.Exp(-s * 25))))); // 170 Hz falling to 45
        }

        return (y, times.ToArray(), pitches.ToArray());
    }

    private static void Add(double[] y, double at, double length, Func<double, double> wave)
    {
        int from = (int)(at * Sr);
        for (int i = 0; i < length * Sr && from + i < y.Length; i++)
        {
            y[from + i] += wave(i / (double)Sr);
        }
    }

    [Fact]
    public void Hears_when_each_note_starts_and_its_pitch_and_leaves_the_kick_out()
    {
        var (y, times, pitches) = Song(30);
        // The mix's onsets, as the analysis would hand them over: the bass and the kicks alike.
        var mix = times.Concat(times.Select(t => t + Beat / 2)).Order().ToArray();
        var line = BassCharter.Detect(y, Sr, mix, mix.Select(_ => 1.0).ToArray());

        int heard = 0;
        for (int i = 0; i < times.Length; i++)
        {
            int at = Array.FindIndex(line.Times, t => Math.Abs(t - times[i]) <= 0.04);
            heard += at >= 0 && Math.Abs(line.Pitches[at] - pitches[i]) < 0.6 ? 1 : 0;
        }

        int extra = line.Times.Count(t => times.All(x => Math.Abs(x - t) > 0.06));
        output.WriteLine($"{heard} of {times.Length} notes at the right pitch, {extra} that aren't there");
        Assert.True(heard >= times.Length * 0.95, $"{heard} of {times.Length}");
        Assert.True(extra <= times.Length * 0.05, $"{extra} extra");
    }

    [Fact]
    public void A_silent_or_very_short_recording_has_no_bass()
    {
        Assert.Empty(BassCharter.Detect(new double[Sr * 5], Sr, [1.0], [1.0]).Times);
        Assert.Empty(BassCharter.Detect(new double[100], Sr, [], []).Times);
    }

    [Fact]
    public void A_song_with_drums_and_no_bass_gets_no_bass_part()
    {
        var (y, _, _) = Song(40, bass: false);
        var chart = ChartGenerator.Generate(y.Select(v => (float)v).ToArray(), Sr, "Kicks", "Tests", 0, 0);
        Assert.Empty(chart.Bass);
    }

    [Fact]
    public void The_part_follows_the_riff_up_and_down_with_no_chords_and_fewer_notes_on_easy()
    {
        var (y, times, _) = Song(60);
        var chart = ChartGenerator.Generate(y.Select(v => (float)v).ToArray(), Sr, "Riff", "Tests", 0, 0);
        var expert = chart.Bass["expert"];
        Assert.Equal(expert.Count, expert.Select(n => n.T).Distinct().Count()); // no chords
        Assert.True(chart.Bass["easy"].Count <= expert.Count);

        // Where our note sits on a riff note and so does the next one, the fret must move the way the pitch does.
        int right = 0, moves = 0;
        for (int i = 1; i < times.Length; i++)
        {
            var a = expert.Cast<ChartJsonNote?>().FirstOrDefault(n => Math.Abs(n!.Value.T - times[i - 1]) < 0.06);
            var b = expert.Cast<ChartJsonNote?>().FirstOrDefault(n => Math.Abs(n!.Value.T - times[i]) < 0.06);
            if (a is null || b is null)
            {
                continue;
            }

            moves++;
            right += Math.Sign(b.Value.Lane - a.Value.Lane) == Math.Sign(Riff[i % Riff.Length] - Riff[(i - 1) % Riff.Length]) ? 1 : 0;
        }

        output.WriteLine($"{moves} moves of {times.Length - 1}, {right} the right way");
        Assert.True(moves >= times.Length * 0.8, $"{moves} moves");
        Assert.True(right >= moves * 0.9, $"{right} of {moves}");
    }
}
