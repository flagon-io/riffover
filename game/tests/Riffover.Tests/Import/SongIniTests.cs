using System.Text;
using Riffover.Charts.Import;

namespace Riffover.Tests.Import;

public class SongIniTests
{
    private const string Basic = """
        [Song]
        Name = Feelings
        ARTIST=Sectoid
        album = Demo Tape
        charter = <color=#FF8800>Some Charter</color>
        frets = Old Name
        song_length = 215400
        delay = -120
        preview_start_time = 45000
        diff_guitar = 4
        pro_drums = True
        """;

    [Fact]
    public void Reads_keys_case_insensitively_with_or_without_spaces()
    {
        var ini = SongIni.Parse(Basic);
        Assert.Equal("Feelings", ini.Name);
        Assert.Equal("Sectoid", ini.Artist);
        Assert.Equal("Demo Tape", ini.Album);
        Assert.Equal(215.4, ini.SongLengthSec, 6);
        Assert.Equal(-0.12, ini.DelaySec, 6);
        Assert.True(ini.HasDelay);
        Assert.Equal(45.0, ini.PreviewStartSec);
        Assert.Equal(4, ini.Difficulty("guitar"));
        Assert.Equal(-1, ini.Difficulty("bass"));
    }

    [Fact]
    public void Strips_rich_text_tags_and_prefers_charter_over_frets()
    {
        var ini = SongIni.Parse(Basic);
        Assert.Equal("Some Charter", ini.Charter);
        Assert.Equal("Old Name", SongIni.Parse("[song]\nfrets = Old Name").Charter);
    }

    [Theory]
    [InlineData("utf8bom")]
    [InlineData("utf16le")]
    [InlineData("utf16be")]
    [InlineData("utf16le-nobom")]
    [InlineData("latin1")]
    public void Decodes_boms_utf16_and_ansi(string encoding)
    {
        const string text = "[song]\r\nname = Café Olé\r\nartist = Señor\r\n";
        byte[] bytes = encoding switch
        {
            "utf8bom" => Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray(),
            "utf16le" => Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(text)).ToArray(),
            "utf16be" => Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes(text)).ToArray(),
            "utf16le-nobom" => Encoding.Unicode.GetBytes(text),
            _ => Encoding.Latin1.GetBytes(text),
        };

        var ini = SongIni.Parse(bytes);
        Assert.Equal("Café Olé", ini.Name);
        Assert.Equal("Señor", ini.Artist);
    }

    [Fact]
    public void Skips_junk_comments_and_other_sections()
    {
        var ini = SongIni.Parse("""
            ; made by a tool
            # another comment
            this line is junk
            = no key
            [song]
            name = Real
            artist =
            some key with spaces = nope
            song_length = not a number
            [other]
            name = Not This
            artist = Nor This
            """);
        Assert.Equal("Real", ini.Name);
        Assert.Equal("", ini.Artist);
        Assert.Equal(0, ini.SongLengthSec);
        Assert.False(ini.HasDelay);
        Assert.Equal(0, ini.DelaySec);
        Assert.Null(ini.PreviewStartSec);
    }

    [Fact]
    public void A_file_with_no_header_still_reads_and_the_first_value_wins()
    {
        var ini = SongIni.Parse("name = First\nname = Second\nartist = A");
        Assert.Equal("First", ini.Name);
        Assert.Equal("A", ini.Artist);
    }
}
