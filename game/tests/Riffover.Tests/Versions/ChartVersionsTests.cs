using System;
using System.IO;
using System.Linq;
using Riffover.Charts;
using Xunit;

namespace Riffover.Tests.Versions;

/// <summary>Versions of a song's chart: kept on charting again, switched between, deleted, never lost by accident.</summary>
public sealed class ChartVersionsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "riffover-versions-" + Guid.NewGuid().ToString("N"));

    public ChartVersionsTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "song.ogg"), "audio stays with the song");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private void WriteChart(string notes, string ini = "[song]\nname = Test")
    {
        File.WriteAllText(Path.Combine(_dir, "notes.mid"), notes);
        File.WriteAllText(Path.Combine(_dir, "song.ini"), ini);
    }

    private string Notes() => File.ReadAllText(Path.Combine(_dir, "notes.mid"));

    [Fact]
    public void A_folder_without_a_chart_has_nothing_to_keep()
    {
        Assert.Null(ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart));
        Assert.Empty(ChartVersions.List(_dir));
        Assert.Null(ChartVersions.InUse(_dir));
    }

    [Fact]
    public void Keeping_the_same_chart_twice_makes_one_version()
    {
        WriteChart("chart A");
        var first = ChartVersions.SaveCurrent(_dir, VersionHow.HandMade)!;
        var again = ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart)!;
        Assert.Equal(1, first.Number);
        Assert.Equal(first.Number, again.Number);
        Assert.Equal(VersionHow.HandMade, again.How);
        Assert.Single(ChartVersions.List(_dir));
        Assert.Equal(1, ChartVersions.InUseNumber(_dir));
    }

    [Fact]
    public void Charting_again_keeps_the_old_version_and_lists_newest_first()
    {
        WriteChart("chart A");
        ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart, "1.3.0");
        WriteChart("chart B");
        var b = ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart, "1.4.0")!;

        var list = ChartVersions.List(_dir);
        Assert.Equal(new[] { 2, 1 }, list.Select(v => v.Number));
        Assert.Equal("1.4.0", list[0].Charter);
        Assert.Equal(b.Number, ChartVersions.InUseNumber(_dir));
        Assert.False(File.Exists(Path.Combine(list[0].Dir, "song.ogg"))); // audio is shared, not copied
    }

    [Fact]
    public void Using_an_older_version_puts_its_chart_back()
    {
        WriteChart("chart A", "[song]\nname = A");
        ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart);
        WriteChart("chart B", "[song]\nname = B");
        ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart);

        Assert.True(ChartVersions.Use(_dir, 1, out _));
        Assert.Equal("chart A", Notes());
        Assert.Contains("name = A", File.ReadAllText(Path.Combine(_dir, "song.ini")));
        Assert.Equal(1, ChartVersions.InUseNumber(_dir));
        Assert.True(File.Exists(Path.Combine(_dir, "song.ogg")));
    }

    [Fact]
    public void A_version_with_a_different_chart_format_replaces_the_other_file()
    {
        File.WriteAllText(Path.Combine(_dir, "notes.chart"), "chart file");
        ChartVersions.SaveCurrent(_dir, VersionHow.HandMade);
        File.Delete(Path.Combine(_dir, "notes.chart"));
        WriteChart("midi");
        ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart);

        Assert.True(ChartVersions.Use(_dir, 1, out _));
        Assert.False(File.Exists(Path.Combine(_dir, "notes.mid")));
        Assert.Equal(1, ChartVersions.InUseNumber(_dir));
    }

    [Fact]
    public void The_version_in_use_cant_be_deleted_but_others_can_and_numbers_arent_reused()
    {
        WriteChart("chart A");
        ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart);
        WriteChart("chart B");
        ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart);

        Assert.False(ChartVersions.Delete(_dir, 2, out var why));
        Assert.Contains("using", why);
        Assert.True(ChartVersions.Delete(_dir, 1, out _));
        Assert.Equal(new[] { 2 }, ChartVersions.List(_dir).Select(v => v.Number));

        WriteChart("chart C");
        Assert.Equal(3, ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart)!.Number);
    }

    [Fact]
    public void A_chart_changed_outside_versions_is_not_in_use_until_kept()
    {
        WriteChart("chart A");
        ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart);
        WriteChart("swapped by a download");
        Assert.Null(ChartVersions.InUse(_dir));
        Assert.True(ChartVersions.Delete(_dir, 1, out _)); // not in use any more, so it can go
    }

    [Fact]
    public void Rewriting_song_ini_alone_doesnt_change_the_version()
    {
        WriteChart("chart A", "[song]\nname = A");
        ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart);
        File.WriteAllText(Path.Combine(_dir, "song.ini"), "[song]\nname = A (renamed)");
        Assert.Equal(1, ChartVersions.InUseNumber(_dir));
    }

    [Fact]
    public void Half_written_folders_are_not_versions()
    {
        WriteChart("chart A");
        ChartVersions.SaveCurrent(_dir, VersionHow.AutoChart);
        Directory.CreateDirectory(Path.Combine(_dir, ChartVersions.Folder, "2.partial"));
        Directory.CreateDirectory(Path.Combine(_dir, ChartVersions.Folder, "junk"));
        Assert.Single(ChartVersions.List(_dir));
        Assert.True(ChartVersions.Bytes(_dir) > 0);
    }

    [Theory]
    [InlineData(500, "500 B")]
    [InlineData(9_000, "9 KB")]
    [InlineData(1_500_000, "1.4 MB")]
    public void Sizes_read_naturally(long bytes, string expected) => Assert.Equal(expected, ChartVersions.FormatBytes(bytes));
}
