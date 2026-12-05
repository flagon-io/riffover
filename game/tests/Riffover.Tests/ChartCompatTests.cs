using Riffover.Charts;

namespace Riffover.Tests;

/// <summary>Charts from other versions: older ones lack parts, newer ones may carry parts this build doesn't know.</summary>
public sealed class ChartCompatTests
{
    [Fact]
    public void A_part_this_build_does_not_know_loads_and_survives_a_save()
    {
        var json = """
            {"version":3,"title":"T","artist":"A","durationSec":100,"bpm":120,"chartStartSec":0,"beats":[],
             "parts":{"guitar":{"expert":[{"t":1,"lane":0,"len":0}]},"keytar":{"expert":[{"t":2,"lane":1,"len":0}]}}}
            """;
        var chart = Chart.Parse(json)!;

        Assert.Equal(new[] { Instrument.Guitar }, chart.Instruments);
        Assert.Single(chart.NotesFor(Instrument.Guitar, Difficulty.Expert));
        Assert.Contains("keytar", Chart.Parse(chart.ToJson())!.Parts.Keys);
    }

    [Fact]
    public void A_version_1_chart_has_guitar_only_and_no_empty_drum_part()
    {
        var chart = Chart.Parse("""{"version":1,"title":"T","artist":"A","difficulties":{"expert":[{"t":1,"lane":2,"len":0}]}}""")!;

        Assert.True(chart.Has(Instrument.Guitar));
        Assert.False(chart.Has(Instrument.Drums));
        Assert.Empty(chart.NotesFor(Instrument.Drums, Difficulty.Expert));
        Assert.Null(chart.Provenance);
    }
}
