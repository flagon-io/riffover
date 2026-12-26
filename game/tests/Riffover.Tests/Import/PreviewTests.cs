using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Concentus;
using Concentus.Enums;
using Concentus.Oggfile;
using Riffover.Audio;
using Riffover.Charts.Import;
using Xunit;

namespace Riffover.Tests.Import;

/// <summary>What the setlist plays when it rests on a song: which files, from where, and a stretch of Opus without the rest.</summary>
public sealed class PreviewTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("riffover-preview-");

    public void Dispose() => _root.Delete(recursive: true);

    private string Folder(string? ini, params string[] files)
    {
        foreach (var f in files)
        {
            File.WriteAllBytes(Path.Combine(_root.FullName, f), new byte[] { 1 });
        }

        if (ini != null)
        {
            File.WriteAllText(Path.Combine(_root.FullName, "song.ini"), "[song]\n" + ini);
        }

        return _root.FullName;
    }

    private static PreviewPlan Plan(string folder) => PreviewPlan.For(folder, SongAudio.Locate(folder))!;

    [Fact]
    public void A_preview_clip_plays_from_its_start_instead_of_the_song()
    {
        var plan = Plan(Folder("preview_start_time = 60000", "song.ogg", "guitar.ogg", "Preview.opus", "preview.ogg"));
        Assert.Equal("preview.ogg", Assert.Single(plan.Stems).FileName);
        Assert.Equal(0, plan.StartIn(200));
    }

    [Fact]
    public void Without_a_clip_every_stem_but_the_audience_plays_from_where_song_ini_says()
    {
        var plan = Plan(Folder("preview_start_time = 61500", "song.ogg", "guitar.ogg", "crowd.ogg"));
        Assert.Equal(new[] { "guitar", "song" }, plan.Stems.Select(s => s.Stem).Order());
        Assert.Equal(61.5, plan.StartIn(200));
    }

    [Theory]
    [InlineData(null, 200, 70)] // nothing said: past the intro
    [InlineData("preview_start_time = -1", 200, 70)]
    [InlineData("preview_start_time = 199000", 200, 70)] // nothing left to hear there
    [InlineData(null, 30, 2)] // a short song still gets its whole preview
    [InlineData(null, 10, 0)]
    public void Otherwise_it_starts_a_third_in(string? ini, double length, double start) =>
        Assert.Equal(start, Plan(Folder(ini, "song.ogg")).StartIn(length), 3);

    [Fact]
    public void No_audio_no_preview() => Assert.Null(PreviewPlan.For(Folder(null), SongAudio.Locate(_root.FullName)));

    /// <summary>Twelve seconds whose pitch keeps rising, so every moment sounds different.</summary>
    private static byte[] Sweep()
    {
        var pcm = new short[48000 * 12 * 2];
        double phase = 0;
        for (var i = 0; i < pcm.Length / 2; i++)
        {
            phase += 2 * Math.PI * (200 + 60.0 * i / 48000) / 48000;
            pcm[2 * i] = pcm[2 * i + 1] = (short)(Math.Sin(phase) * 12000);
        }

        OpusCodecFactory.AttemptToUseNativeLibrary = false;
        var output = new MemoryStream();
        var ogg = new OpusOggWriteStream(OpusCodecFactory.CreateEncoder(48000, 2, OpusApplication.OPUS_APPLICATION_AUDIO), output);
        ogg.WriteSamples(pcm, 0, pcm.Length);
        ogg.Finish();
        return output.ToArray();
    }

    [Fact]
    public void A_stretch_of_opus_is_the_same_samples_as_decoding_it_all()
    {
        var file = Sweep();
        var all = OpusFile.Decode(file);
        Assert.InRange(OpusCut.LengthSec(file), 11.9, 12.1);
        foreach (var start in new[] { 0, 0.5, 5.25, 9 })
        {
            var cut = OpusCut.Decode(file, start, 2);
            Assert.Equal(2 * 48000 * 2, cut.Length);
            var at = (int)(start * 48000) * 2;
            double error = 0, power = 0;
            for (var i = 0; i < cut.Length; i++)
            {
                error += Math.Pow(cut[i] - all[at + i], 2);
                power += Math.Pow(all[at + i], 2);
            }

            Assert.True(error < power * 0.001, $"from {start} s: {error / power:0.0000} of the sound is off"); // one sample late would be far more by 9 s
        }
    }

    [Fact]
    public void Past_the_end_there_is_nothing()
    {
        var file = Sweep();
        Assert.Empty(OpusCut.Decode(file, 60, 5));
        Assert.InRange(OpusCut.Decode(file, 11, 5).Length / 2, 47000, 49000);
    }
}
