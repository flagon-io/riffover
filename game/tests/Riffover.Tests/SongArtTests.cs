using System;
using System.IO;
using Riffover.Charts.Import;

namespace Riffover.Tests;

public class SongArtTests
{
    private static byte[] Png(int w, int h)
    {
        var b = new byte[40];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(b, 0);
        (b[16], b[17], b[18], b[19]) = ((byte)(w >> 24), (byte)(w >> 16), (byte)(w >> 8), (byte)w);
        (b[20], b[21], b[22], b[23]) = ((byte)(h >> 24), (byte)(h >> 16), (byte)(h >> 8), (byte)h);
        return b;
    }

    private static byte[] Jpeg(int w, int h) => new byte[]
    {
        0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 0, 0, // a note first
        0xFF, 0xFF, 0xC2, 0, 11, 8, (byte)(h >> 8), (byte)h, (byte)(w >> 8), (byte)w, 1, 0, 0, 0, 0,
    };

    private static byte[] Webp(string kind, int w, int h)
    {
        var b = new byte[40];
        "RIFF1234WEBP"u8.CopyTo(b);
        System.Text.Encoding.ASCII.GetBytes(kind).CopyTo(b, 12);
        switch (kind)
        {
            case "VP8L":
                BitConverter.GetBytes((uint)(w - 1) | (uint)(h - 1) << 14).CopyTo(b, 21);
                break;
            case "VP8X":
                (b[24], b[25], b[27], b[28]) = ((byte)(w - 1), (byte)((w - 1) >> 8), (byte)(h - 1), (byte)((h - 1) >> 8));
                break;
            default:
                (b[26], b[27], b[28], b[29]) = ((byte)w, (byte)(w >> 8), (byte)h, (byte)(h >> 8));
                break;
        }

        return b;
    }

    [Fact]
    public void Finds_the_cover_and_the_background_by_name()
    {
        Assert.Equal(new SongArt("Album.PNG", "background.jpg"), SongArt.Of(new[] { "notes.mid", "song.ogg", "background.jpg", "Album.PNG", "folder.jpg" }));
        Assert.Equal(new SongArt("cover.jpeg", null), SongArt.Of(new[] { "cover.jpeg", "background.mp4", "album.txt" }));
        Assert.False(SongArt.Of(new[] { "song.ini", "gameplay.png" }).Any);
    }

    [Fact]
    public void Goes_by_what_a_picture_is_not_by_its_name()
    {
        Assert.Equal(SongArt.PictureKind.Png, SongArt.KindOf(Png(512, 512)));
        Assert.Equal(SongArt.PictureKind.None, SongArt.KindOf(Png(100_000, 100_000)));
        Assert.Equal(SongArt.PictureKind.None, SongArt.KindOf(Png(0, 10)));
        Assert.Equal(SongArt.PictureKind.Jpeg, SongArt.KindOf(Jpeg(640, 480)));
        Assert.Equal(SongArt.PictureKind.None, SongArt.KindOf(Jpeg(20_000, 20_000)));
        Assert.Equal(SongArt.PictureKind.None, SongArt.KindOf(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0 })); // no size in it
        Assert.Equal(SongArt.PictureKind.None, SongArt.KindOf(Jpeg(640, 480)[..12]));
        foreach (var kind in new[] { "VP8 ", "VP8L", "VP8X" })
        {
            Assert.Equal(SongArt.PictureKind.Webp, SongArt.KindOf(Webp(kind, 512, 300)));
            Assert.Equal(SongArt.PictureKind.None, SongArt.KindOf(Webp(kind, 16_000, 300)));
        }

        Assert.Equal(SongArt.PictureKind.None, SongArt.KindOf(Webp("ANIM", 512, 300)));
        Assert.Equal(SongArt.PictureKind.None, SongArt.KindOf("<html></html>....."u8));
    }

    [Fact]
    public void Reads_only_pictures_and_never_throws()
    {
        var dir = Directory.CreateTempSubdirectory("riffover-art").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(dir, "album.png"), Png(64, 64));
            File.WriteAllText(Path.Combine(dir, "background.png"), "not a picture at all, just text");
            Assert.Equal(new SongArt("album.png", "background.png"), SongArt.In(dir));
            Assert.NotNull(SongArt.Read(dir, "album.png"));
            Assert.Null(SongArt.Read(dir, "background.png"));
            Assert.Null(SongArt.Read(dir, "gone.png"));
            Assert.Equal(SongArt.None, SongArt.In(Path.Combine(dir, "nowhere")));
            Assert.Equal(SongArt.None, SongArt.In(Path.Combine(dir, "nowhere.sng")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
