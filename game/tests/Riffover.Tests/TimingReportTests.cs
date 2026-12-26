using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

/// <summary>MY TIMING: hits by how early or late they were, and the presses that played nothing.</summary>
public sealed class TimingReportTests
{
    private static readonly bool[] Green = { true, false, false, false, false };

    private static Judge Played(double[] offsets, double speed = 1)
    {
        var j = new Judge();
        j.SetLeniency(Leniency.Standard, speed: speed);
        j.Load(Enumerable.Range(1, offsets.Length).Select(i => new Note { T = i, Lane = 0 }), 0);
        for (var i = 0; i < offsets.Length; i++)
        {
            j.Strum(i + 1 + offsets[i] * speed, Green);
        }

        return j;
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(0.5)]
    public void Hits_center_where_they_were_played_whatever_the_speed(double speed)
    {
        var offsets = Enumerable.Range(0, 100).Select(i => 0.03 + (i % 5 - 2) * 0.01).ToArray(); // 10 to 50 ms late
        var r = TimingReport.Of(Played(offsets, speed), "me", speed)!;
        Assert.Equal((30, 10, 100), (r.CenterMs, r.SpreadMs, r.Counted));
        Assert.Equal(70, r.HitMs); // real time, at any speed
        Assert.Equal(100, r.Bins.Sum());
        Assert.Equal(2 * r.HitMs / TimingReport.BinMs, r.Bins.Count);
        Assert.Equal(0, r.Bins.Take(r.Bins.Count / 2).Sum()); // none early
        Assert.StartsWith("About 30 ms late, and very steady", r.Says);
    }

    [Fact]
    public void Too_few_hits_say_nothing() => Assert.Null(TimingReport.Of(Played(new double[10]), "me"));

    [Fact]
    public void Extra_presses_are_counted_by_what_went_wrong()
    {
        var j = Played(new double[20]);
        j.Strum(20.5, Green); // nothing there
        j.Load(Enumerable.Range(1, 20).Select(i => new Note { T = i, Lane = 0 }), 0);
        Assert.Equal(0, j.GhostTaps + j.Overstrums);
        for (var i = 1; i <= 20; i++)
        {
            j.Tap(i, 0);
        }

        j.Tap(20.5, 3);
        j.Tap(20.6, 3);
        var r = TimingReport.Of(j, "me")!;
        Assert.Equal((0, 2), (r.WrongFrets, r.NothingThere));
        Assert.Equal("Extra presses: 2 with no note there.", r.Extra);
        Assert.Equal(0, j.Overstrums); // and the score doesn't mind
    }
}
