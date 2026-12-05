using System.IO;
using System.Text;
using Concentus;
using Concentus.Enums;
using Concentus.Oggfile;
using Riffover.Audio;
using Riffover.Charts.Import;

namespace Riffover.Tests.Import;

/// <summary>Finding and reading an imported song's own audio stems in place (folder and .sng), and Opus decoding.</summary>
public sealed class SongAudioTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("riffover-audio-");

    public void Dispose() => _root.Delete(recursive: true);

    private static readonly byte[] Mask = Enumerable.Range(0, 16).Select(i => (byte)(0x3C ^ (i * 29))).ToArray();

    private int _folders;

    private string Folder(params (string Name, byte[] Data)[] files)
    {
        var dir = Path.Combine(_root.FullName, $"Band - Song {++_folders}");
        Directory.CreateDirectory(dir);
        foreach (var (name, data) in files)
        {
            File.WriteAllBytes(Path.Combine(dir, name), data);
        }

        return dir;
    }

    private static byte[] Bytes(string s) => Encoding.ASCII.GetBytes(s);

    [Fact]
    public void Finds_the_stems_in_a_song_folder_by_their_reserved_names()
    {
        var dir = Folder(("notes.chart", Bytes("[Song]")), ("song.ogg", Bytes("s")), ("guitar.opus", Bytes("g")), ("drums.ogg", Bytes("d")),
            ("drums_1.ogg", Bytes("d1")), ("drums_2.ogg", Bytes("d2")), ("preview.ogg", Bytes("p")), ("album.png", Bytes("a")));

        var stems = SongAudio.Locate(dir);

        Assert.Equal(new[] { ("drums", "drums_1.ogg"), ("drums", "drums_2.ogg"), ("guitar", "guitar.opus"), ("song", "song.ogg") },
            stems.Select(s => (s.Stem, s.FileName)).OrderBy(x => x.Item1).ThenBy(x => x.Item2));
        Assert.All(stems, s => Assert.Equal(dir, s.Source));
        Assert.Equal("d2", Encoding.ASCII.GetString(SongAudio.Read(stems.Single(s => s.FileName == "drums_2.ogg"))));
    }

    [Fact]
    public void Reads_stems_out_of_a_sng_package_unmasked()
    {
        var audio = Enumerable.Range(0, 5000).Select(i => (byte)(i * 7)).ToArray();
        var path = Path.Combine(_root.FullName, "song.sng");
        File.WriteAllBytes(path, SngPackage.Write(new[] { new KeyValuePair<string, string>("name", "Song") },
            new[] { ("notes.chart", Bytes("[Song]")), ("bass.ogg", audio), ("crowd.mp3", Bytes("c")) }, Mask));

        var stems = SongAudio.Locate(path);

        Assert.Equal(new[] { "bass", "crowd" }, stems.Select(s => s.Stem).OrderBy(s => s));
        Assert.All(stems, s => Assert.True(s.InPackage));
        Assert.Equal(audio, SongAudio.Read(stems.Single(s => s.Stem == "bass")));
    }

    [Fact]
    public void Refuses_stems_over_the_size_cap_and_songs_without_audio()
    {
        var dir = Folder(("notes.mid", Bytes("MThd")), ("song.ogg", new byte[100]));
        var stem = SongAudio.Locate(dir).Single();
        Assert.Throws<InvalidDataException>(() => SongAudio.Read(stem, maxBytes: 99));

        var path = Path.Combine(_root.FullName, "big.sng");
        File.WriteAllBytes(path, SngPackage.Write(Array.Empty<KeyValuePair<string, string>>(), new[] { ("song.opus", new byte[100]) }, Mask));
        Assert.Throws<InvalidDataException>(() => SongAudio.Read(SongAudio.Locate(path).Single(), maxBytes: 99));

        Assert.Empty(SongAudio.Locate(Folder(("notes.chart", Bytes("[Song]")))));
        Assert.Empty(SongAudio.Locate(Path.Combine(_root.FullName, "missing.sng")));
    }

    [Fact]
    public void A_stem_that_fails_is_reported_and_the_rest_still_load()
    {
        var dir = Folder(("song.ogg", Bytes("ok")), ("guitar.opus", Bytes("not opus")));
        var (stems, problems) = SongAudio.LoadAll(SongAudio.Locate(dir));

        Assert.Equal("song", Assert.Single(stems).Stem);
        Assert.Contains("guitar.opus", Assert.Single(problems));
    }

    /// <summary>A second of a 440 Hz stereo tone as Ogg Opus, made with Concentus's own encoder.</summary>
    private static (byte[] File, int Samples) OpusTone()
    {
        const int samples = 48000;
        var pcm = new short[samples * 2];
        for (var i = 0; i < samples; i++)
        {
            pcm[2 * i] = pcm[2 * i + 1] = (short)(Math.Sin(2 * Math.PI * 440 * i / 48000.0) * 12000);
        }

        OpusCodecFactory.AttemptToUseNativeLibrary = false;
        var encoder = OpusCodecFactory.CreateEncoder(48000, 2, OpusApplication.OPUS_APPLICATION_AUDIO);
        var output = new MemoryStream();
        var ogg = new OpusOggWriteStream(encoder, output);
        ogg.WriteSamples(pcm, 0, pcm.Length);
        ogg.Finish();
        return (output.ToArray(), samples);
    }

    [Fact]
    public void Decodes_opus_to_48k_stereo_and_trims_the_pre_skip()
    {
        var (file, samples) = OpusTone();
        var (channels, preSkip) = OpusFile.ReadHead(file);
        Assert.Equal(2, channels);
        Assert.Equal(0, preSkip); // Concentus's writer doesn't set one

        var pcm = OpusFile.Decode(file);
        Assert.Equal(0, pcm.Length % 2);
        Assert.InRange(pcm.Length / 2, samples, samples + 960); // the last packet is padded to a whole 20 ms frame
        var middle = pcm.Skip(pcm.Length / 2).Take(2000).Select(s => Math.Abs((int)s)).Max();
        Assert.InRange(middle, 6000, 20000); // the tone survives

        // Encoders normally write a pre-skip (312 samples is typical): those samples are trimmed.
        var patched = WithPreSkip(file, 312);
        Assert.Equal((2, 312), OpusFile.ReadHead(patched));
        var trimmed = OpusFile.Decode(patched);
        Assert.Equal(pcm.Length - 312 * 2, trimmed.Length);
        Assert.Equal(pcm.Skip(624).Take(5000), trimmed.Take(5000));
    }

    /// <summary>The file with OpusHead's pre-skip changed, and the first Ogg page's CRC redone so readers accept it.</summary>
    private static byte[] WithPreSkip(byte[] file, int preSkip)
    {
        var b = (byte[])file.Clone();
        var segments = b[26];
        var head = 27 + segments;
        b[head + 10] = (byte)preSkip;
        b[head + 11] = (byte)(preSkip >> 8);
        var pageLen = head + Enumerable.Range(0, segments).Sum(i => b[27 + i]);
        b[22] = b[23] = b[24] = b[25] = 0;
        uint crc = 0;
        for (var i = 0; i < pageLen; i++)
        {
            crc ^= (uint)b[i] << 24;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 0x80000000) != 0 ? (crc << 1) ^ 0x04C11DB7 : crc << 1;
            }
        }

        BitConverter.GetBytes(crc).CopyTo(b, 22); // little-endian, as Ogg stores it
        return b;
    }

    [Fact]
    public void Opus_stems_load_as_pcm_and_others_as_their_bytes()
    {
        var (file, _) = OpusTone();
        var dir = Folder(("guitar.opus", file), ("song.mp3", Bytes("mp3")));
        var (stems, problems) = SongAudio.LoadAll(SongAudio.Locate(dir));

        Assert.Empty(problems);
        var guitar = stems.Single(s => s.Stem == "guitar");
        Assert.NotNull(guitar.Pcm);
        Assert.Null(guitar.Encoded);
        Assert.Equal(Bytes("mp3"), stems.Single(s => s.Stem == "song").Encoded);
        Assert.Throws<InvalidDataException>(() => OpusFile.ReadHead(Bytes("OggS but not really, too short")));
    }
}
