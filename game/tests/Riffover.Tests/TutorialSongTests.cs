using System;
using System.IO;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

/// <summary>The tutorial's song: every lesson teaches what it says and can be passed, and the notes and the sound line up.</summary>
public class TutorialSongTests
{
    private static Judge Play(TutorialSong song, TutorialLesson lesson)
    {
        var instrument = song.Drums ? Instrument.Drums : Instrument.Guitar;
        var judge = new Judge();
        judge.SetLeniency(Leniency.Standard, Difficulty.Easy, song.Drums);
        judge.Load(song.Chart.NotesFor(instrument, Difficulty.Easy), lesson.Start - 0.05, song.Chart.BeatLengthAt, hopos: !song.Drums,
            song.Chart.HopoThreshold, song.Chart.SurgeFor(instrument, Difficulty.Easy));
        if (song.Drums)
        {
            judge.UseFills(song.Chart.FillsFor(instrument, Difficulty.Easy));
        }

        return judge;
    }

    [Theory]
    [InlineData(false, 6)]
    [InlineData(true, 5)]
    public void Each_lesson_is_a_section_with_notes_and_the_song_comes_last(bool drums, int count)
    {
        var song = new TutorialSong(drums);
        var notes = song.Chart.NotesFor(drums ? Instrument.Drums : Instrument.Guitar, Difficulty.Easy);

        Assert.Equal(count, song.Lessons.Count);
        Assert.Equal(TutorialSong.Song, song.Lessons[^1].Id);
        Assert.InRange(song.Lessons[^1].End - song.Lessons[^1].Start, 40, 50);
        foreach (var l in song.Lessons)
        {
            var practice = Practice.At(SectionBreakdown.SectionsOf(song.Chart), song.Chart.DurationSec, l.Start);
            Assert.Equal((l.Start, l.End), (practice.Start, practice.End));
            var inside = notes.Where(n => n.T >= l.Start && n.T < l.End).ToList();
            Assert.True(inside.Count >= 6, $"{l.Id}: {inside.Count} notes");
            Assert.All(inside, n => Assert.True(n.T + n.Len < l.End - 0.5, $"{l.Id}: a note at {n.T} runs to the end"));
            Assert.DoesNotContain(notes, n => n.T < l.Start && n.T > practice.From - 0.3); // the run-up is clear
        }
    }

    [Fact]
    public void The_guitar_lessons_teach_what_they_say()
    {
        var song = new TutorialSong(drums: false);
        var notes = song.Chart.NotesFor(Difficulty.Easy);
        Note[] In(string id) => song.Lessons.First(l => l.Id == id) is var l ? notes.Where(n => n.T >= l.Start && n.T < l.End).ToArray() : [];

        Assert.All(In(TutorialSong.FirstNotes), n => Assert.Equal((0.0, false), (n.Len, n.Hopo)));
        Assert.All(In(TutorialSong.LongNotes), n => Assert.True(n.Len > 0.5));
        Assert.Contains(In(TutorialSong.Chords).GroupBy(n => n.T), c => c.Count() == 2);
        Assert.Contains(In(TutorialSong.HammerOns), n => n.Hopo);
        Assert.DoesNotContain(notes, n => n.Lane > 2); // three frets: nobody has to move their hand yet
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Half_the_surge_lessons_phrases_are_enough_for_surge(bool drums)
    {
        var song = new TutorialSong(drums);
        var lesson = song.Lessons.First(l => l.Id == TutorialSong.Surge);
        var judge = Play(song, lesson);
        var bar = 2.4;
        var instrument = drums ? Instrument.Drums : Instrument.Guitar;
        foreach (var chord in song.Chart.NotesFor(instrument, Difficulty.Easy).Where(n => n.T >= lesson.Start && n.T < lesson.Start + 4 * bar).GroupBy(n => n.T))
        {
            judge.Update(chord.Key, 0.01, new bool[5]);
            if ((int)Math.Floor((chord.Key - lesson.Start) / bar + 1e-6) % 2 == 0)
            {
                foreach (var n in chord)
                {
                    judge.Tap(chord.Key, n.Lane);
                }
            }
        }

        judge.Update(lesson.Start + 4 * bar - 0.05, 0.01, new bool[5]);
        Assert.True(judge.SurgeReady);
        if (!drums)
        {
            Assert.True(judge.ActivateSurge());
            return;
        }

        // On drums, playing through the first fill turns it on by itself.
        foreach (var n in song.Chart.NotesFor(instrument, Difficulty.Easy).Where(n => n.T >= lesson.Start + 4 * bar - 0.01 && n.T < lesson.Start + 5 * bar - 0.01))
        {
            judge.Tap(n.T, n.Lane);
        }

        Assert.True(judge.SurgeActive);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_sound_starts_where_the_notes_are_and_never_clips(bool drums)
    {
        var song = new TutorialSong(drums);
        var (backing, part) = song.Render();

        Assert.Equal(backing.Length, part.Length);
        Assert.InRange(backing.Length / 2.0 / TutorialSong.SampleRate, song.Chart.DurationSec, song.Chart.DurationSec + 0.01);
        Assert.Equal(part, new TutorialSong(drums).Render().Part); // the same every time

        double Loud(short[] pcm, double from, double to)
        {
            var a = (int)(from * TutorialSong.SampleRate) * 2;
            var b = Math.Min(pcm.Length, (int)(to * TutorialSong.SampleRate) * 2);
            return Math.Sqrt(Enumerable.Range(a, b - a).Average(i => (double)pcm[i] * pcm[i]));
        }

        foreach (var t in song.Chart.NotesFor(drums ? Instrument.Drums : Instrument.Guitar, Difficulty.Easy).Select(n => n.T).Distinct())
        {
            Assert.True(Loud(part, t, t + 0.05) > 300, $"nothing sounds at {t}");
        }

        Assert.All(song.Lessons, l => Assert.True(Loud(part, l.Start - 1.9, l.Start - 0.1) < 1, $"{l.Id}'s run-up isn't quiet"));
        Assert.All(new[] { backing, part }, s => Assert.InRange(s.Max(x => Math.Abs((int)x)), 6000, 29900));

        // RIFFOVER_WRITE_TUTORIAL=<folder> writes the stems out, to listen to them.
        if (Environment.GetEnvironmentVariable("RIFFOVER_WRITE_TUTORIAL") is { Length: > 0 } dir)
        {
            var mix = backing.Zip(part, (a, b) => (short)Math.Clamp((a + b) * 0.7, short.MinValue, short.MaxValue)).ToArray();
            using var w = new BinaryWriter(File.Create(Path.Combine(dir, drums ? "tutorial-drums.wav" : "tutorial-guitar.wav")));
            w.Write("RIFF"u8);
            w.Write(36 + mix.Length * 2);
            w.Write("WAVEfmt "u8);
            w.Write(16);
            w.Write((short)1);
            w.Write((short)2);
            w.Write(TutorialSong.SampleRate);
            w.Write(TutorialSong.SampleRate * 4);
            w.Write((short)4);
            w.Write((short)16);
            w.Write("data"u8);
            w.Write(mix.Length * 2);
            foreach (var s in mix)
            {
                w.Write(s);
            }
        }
    }
}
