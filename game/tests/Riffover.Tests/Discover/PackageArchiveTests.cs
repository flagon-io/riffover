using System.IO.Compression;
using Riffover.Discover;

namespace Riffover.Tests.Discover;

public sealed class PackageArchiveTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "riffover-pkg-" + Guid.NewGuid().ToString("N"));

    public PackageArchiveTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Zip(params (string Name, byte[] Bytes)[] files) => ZipWith(files.Select(f => (f.Name, f.Bytes, 0)).ToArray());

    private string ZipWith(params (string Name, byte[] Bytes, int UnixMode)[] files)
    {
        var path = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var (name, bytes, mode) in files)
            {
                var e = zip.CreateEntry(name);
                if (mode != 0)
                {
                    e.ExternalAttributes = mode << 16;
                }

                using var s = e.Open();
                s.Write(bytes);
            }
        }

        return path;
    }

    private static byte[] B(string s) => System.Text.Encoding.UTF8.GetBytes(s);

    private string Dest => Path.Combine(_dir, "out-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Unpacks_a_song_folder_at_the_root()
    {
        var dest = Dest;
        var names = PackageArchive.ExtractZip(Zip(("song.ini", B("[song]\nname=x")), ("notes.chart", B("[Song]")), ("song.ogg", B("OggS")), ("album.png", B("png"))), dest);
        Assert.Equal(4, names.Count);
        Assert.True(File.Exists(Path.Combine(dest, "notes.chart")));
    }

    [Fact]
    public void Unpacks_one_top_level_folder_flat_and_skips_unknown_types()
    {
        var dest = Dest;
        PackageArchive.ExtractZip(Zip(("My Song/song.ini", B("x")), ("My Song/notes.mid", B("MThd")), ("My Song/notes.json", B("{}")), ("My Song/.DS_Store", B("x"))), dest);
        Assert.Equal(new[] { "notes.mid", "song.ini" }, Directory.GetFiles(dest).Select(Path.GetFileName).Order());
    }

    [Theory]
    [InlineData("../evil.ini")]
    [InlineData("folder/../../evil.ini")]
    [InlineData("/abs/notes.chart")]
    [InlineData("C:/Windows/notes.chart")]
    [InlineData("..\\evil.ini")]
    public void Rejects_paths_that_leave_the_folder(string name)
    {
        var dest = Dest;
        Assert.Throws<InvalidDataException>(() => PackageArchive.ExtractZip(Zip(("notes.chart", B("x")), (name, B("x"))), dest));
        Assert.False(Directory.Exists(dest));
        Assert.False(File.Exists(Path.Combine(_dir, "evil.ini")));
    }

    [Theory]
    [InlineData("setup.exe")]
    [InlineData("run.bat")]
    [InlineData("script.ps1")]
    [InlineData("shortcut.lnk")]
    [InlineData("lib.dll")]
    public void Rejects_programs(string name) =>
        Assert.Throws<InvalidDataException>(() => PackageArchive.ExtractZip(Zip(("notes.chart", B("x")), (name, B("MZ"))), Dest));

    [Fact]
    public void Rejects_links()
    {
        const int symlink = 0xA000 | 0x1FF;
        Assert.Throws<InvalidDataException>(() => PackageArchive.ExtractZip(ZipWith(("notes.chart", B("x"), 0), ("song.ogg", B("/etc/passwd"), symlink)), Dest));
    }

    [Fact]
    public void Rejects_too_many_files()
    {
        var files = Enumerable.Range(0, PackageArchive.MaxFiles).Select(i => ($"f{i}.txt", B("x"))).Append(("notes.chart", B("x"))).ToArray();
        Assert.Throws<InvalidDataException>(() => PackageArchive.ExtractZip(Zip(files), Dest));
    }

    [Fact]
    public void Rejects_files_over_their_size_limit()
    {
        var big = new byte[SourceProtocol.MaxChartBytes + 1];
        Assert.Throws<InvalidDataException>(() => PackageArchive.ExtractZip(Zip(("notes.chart", big)), Dest));
    }

    [Fact]
    public void Rejects_nested_folders_two_top_levels_and_no_chart()
    {
        Assert.Throws<InvalidDataException>(() => PackageArchive.ExtractZip(Zip(("a/b/notes.chart", B("x"))), Dest));
        Assert.Throws<InvalidDataException>(() => PackageArchive.ExtractZip(Zip(("a/notes.chart", B("x")), ("b/notes.mid", B("x"))), Dest));
        Assert.Throws<InvalidDataException>(() => PackageArchive.ExtractZip(Zip(("song.ini", B("x")), ("song.ogg", B("x"))), Dest));
    }

    [Fact]
    public void Rejects_duplicate_names_and_non_zips()
    {
        Assert.Throws<InvalidDataException>(() => PackageArchive.ExtractZip(Zip(("notes.chart", B("x")), ("NOTES.CHART", B("y"))), Dest));
        var notZip = Path.Combine(_dir, "not.zip");
        File.WriteAllText(notZip, "hello");
        Assert.Throws<InvalidDataException>(() => PackageArchive.ExtractZip(notZip, Dest));
    }

    [Fact]
    public void Knows_sng_files()
    {
        Assert.True(PackageArchive.IsSng(new MemoryStream(B("SNGPKG\u0001rest"))));
        Assert.False(PackageArchive.IsSng(new MemoryStream(B("PK\u0003\u0004"))));
    }
}
