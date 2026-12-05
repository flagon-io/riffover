using Riffover.Catalog;
using Riffover.Explore;
using static Riffover.Tests.Explore.ProtocolFixtures;

namespace Riffover.Tests.Explore;

public class ExploreInstallerTests
{
    private static Offer O(object song) => new("https://other.example.com", "Other", false, SourceProtocol.ParsePage(Page(song), false).Items[0]);

    [Fact]
    public void Install_ids_are_safe_and_stable()
    {
        var a = ExploreInstaller.InstallIdOf(O(Song("Abc_1")));
        Assert.Matches("^s[0-9a-f]{8}-[0-9a-f]{12}$", a);
        Assert.Equal(a, ExploreInstaller.InstallIdOf(O(Song("Abc_1"))));
        Assert.NotEqual(a, ExploreInstaller.InstallIdOf(O(Song("abc_1"))));
    }

    [Fact]
    public void Full_songs_become_catalog_songs_with_their_own_urls()
    {
        var o = O(Song("x", files: new[] { File("chart", "mid"), File("song", "ogg", 5000), File("guitar", "ogg", 4000), File("cover", "png") }));
        var id = ExploreInstaller.InstallIdOf(o);
        var song = ExploreInstaller.ToCatalogSong(o, id)!;
        Assert.Equal(id, song.Id);
        Assert.Equal($"explore/{id}/chart.mid", song.Files["chart"].Path);
        Assert.Equal("https://cdn.example.com/song.ogg", song.Files["song"].Url);
        Assert.True(CatalogIndex.IsValid(song));
    }

    [Fact]
    public void Songs_the_catalog_path_cant_take_are_left_to_the_importer()
    {
        Assert.Null(ExploreInstaller.ToCatalogSong(O(Song("a", files: new[] { File("chart", "chart"), File("song", "ogg") })), "s1-a"));
        Assert.Null(ExploreInstaller.ToCatalogSong(O(Song("b", files: new[] { File("chart", "mid"), File("song", "mp3") })), "s1-b"));
        Assert.Null(ExploreInstaller.ToCatalogSong(O(Song("c", files: new[] { File("chart", "mid") })), "s1-c"));
        // Its own song.ini (delay and the rest) only reaches the game as a song folder.
        Assert.Null(ExploreInstaller.ToCatalogSong(O(Song("d", files: new[] { File("chart", "mid"), File("song", "ogg"), File("ini", "ini") })), "s1-d"));
    }

    [Fact]
    public void Song_folder_files_get_their_community_names()
    {
        Assert.Equal("song.ini", ExploreInstaller.FolderName("ini", "ini"));
        Assert.Equal("song.ogg", ExploreInstaller.FolderName("song", "ogg"));
        Assert.Equal("drums.opus", ExploreInstaller.FolderName("drums", "OPUS"));
        Assert.Equal("album.jpg", ExploreInstaller.FolderName("cover", "jpeg"));
        Assert.Equal("license.txt", ExploreInstaller.FolderName("license", "txt"));
        Assert.Null(ExploreInstaller.FolderName("chart", "riffover"));
        Assert.Null(ExploreInstaller.FolderName("song", "exe"));
        Assert.True(SourceProtocol.KnownFormat("ini", "ini"));
    }

    [Fact]
    public void A_sources_own_song_ini_keeps_its_settings_under_the_listings_names()
    {
        var dir = Directory.CreateTempSubdirectory("riffover-ini-").FullName;
        try
        {
            System.IO.File.WriteAllText(Path.Combine(dir, "song.ini"), "[Song]\r\nname = Old\r\nDelay = 120\r\npreview_start_time = 30000\r\n[other]\r\nfoo = bar\r\n");
            ExploreInstaller.WriteSongIni(dir, "Title", "Band", "", 0);
            var ini = Riffover.Charts.Import.SongIni.Parse(System.IO.File.ReadAllBytes(Path.Combine(dir, "song.ini")));
            Assert.Equal("Title", ini.Name);
            Assert.Equal(0.12, ini.DelaySec, 3);
            Assert.Equal(30.0, ini.PreviewStartSec);
            Assert.Equal("", ini.Raw("foo"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Song_ini_carries_the_listing()
    {
        var dir = Directory.CreateTempSubdirectory("riffover-ini-").FullName;
        try
        {
            ExploreInstaller.WriteSongIni(dir, "Title = Bad\nLine", "Band", "Charter", 201.5);
            var ini = System.IO.File.ReadAllText(Path.Combine(dir, "song.ini"));
            Assert.Contains("name = Title - Bad Line\n", ini);
            Assert.Contains("song_length = 201500\n", ini);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
