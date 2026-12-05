using System.IO;
using System.Text;
using Riffover.Charts;
using Riffover.Charts.Import;

namespace Riffover.Tests.Import;

public class SngPackageTests
{
    private static readonly byte[] Mask = Enumerable.Range(0, 16).Select(i => (byte)(0xA5 ^ (i * 37))).ToArray();

    private static readonly KeyValuePair<string, string>[] Meta =
    {
        new("name", "Feelings"), new("artist", "Sectoid"), new("charter", "Chart Person"), new("song_length", "12000"), new("delay", "100"),
    };

    private static byte[] Package(out byte[] chart, out byte[] audio)
    {
        chart = Encoding.UTF8.GetBytes(Fixtures.DotChartText);
        // Longer than 256 bytes, so the (i & 0xFF) part of the mask wraps.
        audio = Enumerable.Range(0, 1000).Select(i => (byte)(i * 7)).ToArray();
        return SngPackage.Write(Meta, new[] { ("song.opus", audio), ("notes.chart", chart), ("album.png", new byte[] { 1, 2, 3 }) }, Mask);
    }

    [Fact]
    public void Reads_the_header_metadata_and_file_index()
    {
        var bytes = Package(out var chart, out var audio);
        var sng = SngPackage.Open(bytes);

        Assert.Equal(1u, sng.Version);
        Assert.Equal(Mask, sng.XorMask);
        Assert.Equal("Feelings", sng.Ini.Name);
        Assert.Equal(12.0, sng.Ini.SongLengthSec);
        Assert.Equal(new[] { "song.opus", "notes.chart", "album.png" }, sng.Files.Select(f => f.Name));
        Assert.Equal(chart.Length, sng.Find("NOTES.CHART")!.Size);
        Assert.Equal(sng.Files[0].Offset + audio.Length, sng.Files[1].Offset);
        Assert.Null(sng.Find("notes.mid"));
    }

    [Fact]
    public void Unmasks_file_contents_per_the_spec()
    {
        var bytes = Package(out var chart, out var audio);
        var sng = SngPackage.Open(bytes);
        Assert.Equal(chart, sng.Read(sng.Find("notes.chart")!));
        Assert.Equal(audio, sng.Read(sng.Files[0]));

        // The spec's formula, spelled out: stored[i] = data[i] ^ (mask[i % 16] ^ (i & 0xFF)), i from the file's first byte.
        var entry = sng.Files[0];
        foreach (var i in new[] { 0, 1, 15, 16, 255, 256, 257, 999 })
        {
            Assert.Equal((byte)(audio[i] ^ Mask[i % 16] ^ (i & 0xFF)), bytes[entry.Offset + i]);
        }
    }

    [Fact]
    public void Imports_a_package_file_with_its_metadata_and_delay()
    {
        var dir = Directory.CreateTempSubdirectory("riffover-sng-");
        try
        {
            var path = Path.Combine(dir.FullName, "Sectoid - Feelings.sng");
            File.WriteAllBytes(path, Package(out _, out _));
            var chart = ChartImporter.FromSng(path);

            Assert.Equal("Feelings", chart.Title);
            Assert.Equal("Sectoid", chart.Artist);
            Assert.Equal(12.0, chart.DurationSec);
            Assert.Equal(ChartOrigin.Authored, chart.Provenance!.Origin);
            Assert.Equal("Chart Person", chart.Provenance.Author);
            Assert.Equal(path, chart.Provenance.ImportedFrom);
            Assert.Equal(0.1, chart.Parts["guitar"]["expert"][0].T, 4); // delay = 100 ms
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void Rejects_broken_packages()
    {
        var bytes = Package(out _, out _);
        Assert.Throws<InvalidDataException>(() => SngPackage.Open(Encoding.ASCII.GetBytes("NOTSNG and some more bytes here")));
        Assert.Throws<InvalidDataException>(() => SngPackage.Open(bytes[..40])); // cut off in the metadata

        // A file index pointing past the end.
        var sng = SngPackage.Open(bytes[..^2]);
        Assert.Throws<InvalidDataException>(() => sng.Read(sng.Files[^1]));
    }
}
