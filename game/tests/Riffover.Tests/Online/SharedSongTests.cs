using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Riffover.Online.Rooms;

namespace Riffover.Tests.Online;

/// <summary>Song folders sent between PCs: packed whole, unpacked strictly.</summary>
public sealed class SharedSongTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "riffover-shared-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private string Song()
    {
        var song = Path.Combine(_dir, "source", "Sectoid - Metal Madness");
        Directory.CreateDirectory(Path.Combine(song, "art"));
        File.WriteAllText(Path.Combine(song, "song.ini"), "[song]\nname = Metal Madness\n");
        File.WriteAllText(Path.Combine(song, "notes.chart"), "[Song]\n{\n}\n");
        File.WriteAllBytes(Path.Combine(song, "song.ogg"), Enumerable.Range(0, 50_000).Select(i => (byte)i).ToArray());
        File.WriteAllBytes(Path.Combine(song, "art", "album.png"), new byte[] { 1, 2, 3 });
        File.WriteAllText(Path.Combine(song, "setup.exe"), "not a song file");
        return song;
    }

    private static byte[] Zip(params (string Name, string Text)[] files)
    {
        using var mem = new MemoryStream();
        using (var zip = new ZipArchive(mem, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in files)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write(text);
            }
        }

        return mem.ToArray();
    }

    [Fact]
    public void A_song_folder_arrives_with_its_song_files_and_nothing_else()
    {
        var source = Song();
        var folder = SharedSong.Unpack(SharedSong.Pack(source), Path.Combine(_dir, "shared"), "Sectoid - Metal Madness");

        Assert.Equal("Sectoid - Metal Madness", Path.GetFileName(folder));
        Assert.Equal(File.ReadAllBytes(Path.Combine(source, "song.ogg")), File.ReadAllBytes(Path.Combine(folder, "song.ogg")));
        Assert.True(File.Exists(Path.Combine(folder, "art", "album.png")));
        Assert.True(File.Exists(Path.Combine(folder, "notes.chart")));
        Assert.False(File.Exists(Path.Combine(folder, "setup.exe")));
        Assert.Equal(SharedSong.SizeOf(source), SharedSong.SizeOf(folder));
    }

    [Fact]
    public void The_same_song_twice_gets_a_second_folder()
    {
        var bytes = SharedSong.Pack(Song());
        var shared = Path.Combine(_dir, "shared");
        SharedSong.Unpack(bytes, shared, "Sectoid - Metal Madness");
        Assert.Equal("Sectoid - Metal Madness (2)", Path.GetFileName(SharedSong.Unpack(bytes, shared, "Sectoid - Metal Madness")));
    }

    [Fact]
    public void A_path_out_of_the_folder_is_refused_and_leaves_nothing_behind()
    {
        var shared = Path.Combine(_dir, "shared");
        Assert.Throws<InvalidDataException>(() => SharedSong.Unpack(Zip(("notes.chart", "x"), ("../../escaped.chart", "x")), shared, "Evil"));
        Assert.Empty(Directory.EnumerateFileSystemEntries(shared));
        Assert.False(File.Exists(Path.Combine(_dir, "escaped.chart")));
    }

    [Fact]
    public void Something_without_a_chart_is_refused() =>
        Assert.Throws<InvalidDataException>(() => SharedSong.Unpack(Zip(("song.ogg", "x"), ("run.bat", "x")), Path.Combine(_dir, "shared"), "Nope"));

    [Theory]
    [InlineData("Sectoid - Metal Madness", "Sectoid - Metal Madness")]
    [InlineData("AC/DC: Back\\In <Black>", "AC_DC_ Back_In _Black")]
    [InlineData("...", "song")]
    public void Folder_names_are_safe(string name, string expected) => Assert.Equal(expected, SharedSong.SafeName(name));
}
