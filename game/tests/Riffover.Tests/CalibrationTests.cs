using Riffover.Game;

namespace Riffover.Tests;

public class CalibrationTests
{
    private const double First = 2.0;
    private const double Period = 0.6;

    private static IEnumerable<double> Taps(int count, Func<int, double> errorAt) =>
        Enumerable.Range(0, count).Select(k => First + k * Period + errorAt(k));

    [Fact]
    public void Late_taps_give_a_positive_offset_and_early_ones_a_negative_one()
    {
        Assert.Equal(32, Calibration.Analyze(Taps(16, _ => 0.032), First, Period, 16)!.OffsetMs);
        Assert.Equal(-18, Calibration.Analyze(Taps(16, _ => -0.018), First, Period, 16)!.OffsetMs);
    }

    [Fact]
    public void Jitter_and_strays_dont_move_the_median()
    {
        var jitter = new[] { 0.035, 0.028, 0.041, 0.030, 0.033 };
        var taps = Taps(20, k => jitter[k % jitter.Length]).ToList();
        taps[3] += 0.12; // a sloppy one
        taps[9] -= 0.2; // way off
        var r = Calibration.Analyze(taps, First, Period, 20)!;
        Assert.InRange(r.OffsetMs, 32, 35);
        Assert.Equal(18, r.Used);
        Assert.True(r.Steady);
    }

    [Fact]
    public void Too_few_taps_on_the_beat_is_no_result()
    {
        Assert.Null(Calibration.Analyze(Taps(6, _ => 0.02), First, Period, 16));
        Assert.Null(Calibration.Analyze(Array.Empty<double>(), First, Period, 16));
    }

    [Fact]
    public void A_second_tap_on_the_same_beat_and_taps_outside_the_run_are_ignored()
    {
        var taps = Taps(12, _ => 0.01).ToList();
        taps.Add(First + 0.02); // double tap on beat 0
        taps.Add(First - 5); // before the run
        taps.Add(First + 40 * Period); // after it
        var r = Calibration.Analyze(taps, First, Period, 12)!;
        Assert.Equal(12, r.Used);
        Assert.Equal(10, r.OffsetMs);
    }

    [Fact]
    public void Windows_narrow_with_difficulty_and_drums_get_a_little_more()
    {
        Assert.Equal(0.100, Judge.Windows(Leniency.Standard, Charts.Difficulty.Easy, false).Hit, 3);
        Assert.Equal(0.070, Judge.Windows(Leniency.Standard, Charts.Difficulty.Expert, false).Hit, 3);
        Assert.Equal(0.075, Judge.Windows(Leniency.Standard, Charts.Difficulty.Expert, true).Hit, 3);
        Assert.Equal(0.100, Judge.Windows(Leniency.Relaxed, Charts.Difficulty.Expert, false).Hit, 3);
        Assert.Equal(0.060, Judge.Windows(Leniency.Strict, Charts.Difficulty.Expert, false).Hit, 3);
    }
}
