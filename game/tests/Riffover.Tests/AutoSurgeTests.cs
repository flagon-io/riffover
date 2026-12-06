using Riffover.Charts;
using Riffover.Game;
using Riffover.Stage;

namespace Riffover.Tests;

public class AutoSurgeTests
{
    private static List<double> Times(params (double From, double To, double Every)[] runs) =>
        runs.SelectMany(r => Enumerable.Range(0, (int)Math.Round((r.To - r.From) / r.Every)).Select(i => r.From + i * r.Every)).ToList();

    [Fact]
    public void Waits_for_the_busy_stretch_ahead()
    {
        // Sparse now (a note a second), busy from t=3 (four a second).
        var notes = Times((1, 3, 1), (3, 6, 0.25));
        Assert.False(AutoSurge.Decide(now: 0.95, waited: 0, meter: 0.5f, notes));
        Assert.True(AutoSurge.Decide(now: 2.95, waited: 2, meter: 0.5f, notes.Where(t => t >= 2.95).ToList()));
    }

    [Fact]
    public void Never_fires_into_a_gap()
    {
        var notes = Times((5, 8, 0.25));
        Assert.False(AutoSurge.Decide(now: 1, waited: 20, meter: 1f, notes)); // waited long, but nothing to play yet
        Assert.True(AutoSurge.Decide(now: 4.9, waited: 20, meter: 1f, notes));
    }

    [Fact]
    public void Does_not_sit_on_a_ready_meter()
    {
        var notes = Times((1, 20, 1)); // never busy
        Assert.False(AutoSurge.Decide(now: 0.95, waited: 2, meter: 0.6f, notes));
        Assert.True(AutoSurge.Decide(now: 0.95, waited: AutoSurge.MaxWait, meter: 0.6f, notes));
        Assert.True(AutoSurge.Decide(now: 0.95, waited: 0, meter: 1f, notes));
    }

    [Fact]
    public void Nothing_left_nothing_fired()
    {
        Assert.False(AutoSurge.Decide(now: 100, waited: 50, meter: 1f, new List<double>()));
    }

    private static Judge Ready(List<Note> notes, IReadOnlyList<Phrase>? fills = null)
    {
        var judge = new Judge();
        judge.Load(notes, playableFrom: 0, _ => 0.5);
        judge.UseFills(fills);
        judge.DebugSetSurge(0.5f, active: false);
        return judge;
    }

    [Fact]
    public void Ticks_on_a_judge_and_only_while_ready()
    {
        var notes = Times((1, 10, 0.25)).Select(t => new Note { T = t, Lane = 0 }).ToList();
        var judge = Ready(notes);
        var auto = new AutoSurge();
        Assert.False(auto.Tick(judge, 0.5));  // the next note is half a second off
        Assert.True(auto.Tick(judge, 0.95));  // busy from the first note
        judge.DebugSetSurge(0.4f, active: false);
        Assert.False(auto.Tick(judge, 1.2));  // not ready
    }

    [Fact]
    public void Drums_wait_for_the_fill_and_fire_just_after_it()
    {
        var notes = Times((1, 10, 0.25)).Select(t => new Note { T = t, Lane = 1 }).ToList();
        var judge = Ready(notes, new[] { new Phrase { T = 3, Len = 1 } }); // its last note at 4.0
        var auto = new AutoSurge();
        Assert.False(auto.Tick(judge, 0.95)); // busy, but a fill is coming
        Assert.False(auto.Tick(judge, 4.0));
        Assert.True(auto.Tick(judge, 4.0 + AutoSurge.FillGrace + 0.01));
    }

    [Fact]
    public void Surge_flicker_stays_under_three_soft_dips_a_second()
    {
        foreach (var meter in new[] { 0.14f, 0.1f, 0.05f, 0.01f })
        {
            var dips = 0;
            var wasLow = false;
            for (var i = 0; i < 20_000; i++)
            {
                var k = SurgeLook.Stutter(i / 1000.0, meter, quality: 2);
                Assert.InRange(k, SurgeLook.DipFloor - 1e-4f, 1f);
                var low = k < 0.98f;
                dips += low && !wasLow ? 1 : 0;
                wasLow = low;
            }

            Assert.True(dips / 20.0 <= 3, $"{dips / 20.0} dips/s at meter {meter}");
        }

        Assert.Equal(1f, SurgeLook.Stutter(1.1, 0.01f, quality: 0)); // highway effects off: never
        Assert.Equal(1f, SurgeLook.Stutter(1.1, 0.5f, quality: 2));  // plenty left: steady
    }
}
