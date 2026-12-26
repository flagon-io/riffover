using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

public class MenuMusicTests
{
    private static readonly string[] Songs = { "a", "b", "c", "d" };

    [Fact]
    public void A_song_stays_on_until_it_ends_and_each_plays_once_before_any_repeats()
    {
        var music = new MenuMusic(new Random(4));
        var heard = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            var on = music.Pick(Songs)!;
            Assert.Equal(on, music.Pick(Songs));
            heard.Add(on);
            music.Ended(played: true);
        }

        Assert.Equal(Songs, heard.Order());
        Assert.NotNull(music.Pick(Songs));
    }

    [Fact]
    public void Songs_without_audio_are_skipped_for_good_and_a_library_of_them_is_quiet()
    {
        var music = new MenuMusic(new Random(4));
        for (var i = 0; i < 40; i++)
        {
            music.Ended(music.Pick(Songs) is "a" or "b");
        }

        Assert.All(Enumerable.Range(0, 6), _ =>
        {
            Assert.Contains(music.Pick(Songs), new[] { "a", "b" });
            music.Ended(true);
        });

        var none = new MenuMusic(new Random(4));
        var many = Enumerable.Range(0, 500).Select(i => $"{i}").ToList();
        var tried = 0;
        while (none.Pick(many) != null && tried < 100)
        {
            tried++;
            none.Ended(false);
        }

        Assert.True(tried < 10);
        Assert.Null(new MenuMusic().Pick(Array.Empty<string>()));
    }

    [Fact]
    public void Volume_steps_through_its_levels()
    {
        Assert.Equal(-10, MenuMusic.Db(50), 3);
        Assert.Equal(0, MenuMusic.Db(100), 3);
        Assert.Equal(75, MenuMusic.StepVolume(50, 1));
        Assert.Equal(100, MenuMusic.StepVolume(100, 1));
        Assert.Equal(25, MenuMusic.StepVolume(40, -1));
    }
}
