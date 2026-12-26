using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

public class SetlistSortTests
{
    private static readonly DateTime Now = new(2026, 12, 26, 20, 0, 0);

    private static List<(SortSong Song, string Group)> Order(SongSort sort, bool reversed, params SortSong[] songs) =>
        SetlistSort.Order(songs, s => s, sort, reversed, Now, "NO DRUMS");

    private static SortSong By(string artist, string title = "Song") => new(title, artist);

    [Fact]
    public void Artists_sort_the_way_people_look_for_them()
    {
        var names = new[]
        {
            "The Who", "ZZ Top", "3 Doors Down", "311", "30 Seconds to Mars", "AC/DC", "Accept", "Mötley Crüe", "Motorhead", "A Perfect Circle",
            ".38 Special", "The Black Keys", "Blink-182", "blur", "!!!", "",
        };
        var order = Order(SongSort.Artist, false, names.Select(n => By(n)).ToArray());
        Assert.Equal(new[] { "ACCEPT", "ACDC" }, order.Take(2).Select(x => SetlistSort.Plain(x.Song.Artist)));
        Assert.Equal(new[]
            {
                "The Black Keys", "Blink-182", "blur", "Mötley Crüe", "Motorhead", "A Perfect Circle", "The Who", "ZZ Top",
                "3 Doors Down", "30 Seconds to Mars", ".38 Special", "311", "!!!", "",
            },
            order.Skip(2).Select(x => x.Song.Artist));
        Assert.Equal("A A B B B M M P W Z # # # # # #", string.Join(' ', order.Select(x => x.Group)));
    }

    [Theory]
    [InlineData("The The", "THE")]
    [InlineData("The", "THE")]
    [InlineData("A", "A")]
    [InlineData("a-ha", "HA")]
    [InlineData("Simon & Garfunkel", "SIMON AND GARFUNKEL")]
    [InlineData("Ke$ha", "KESHA")]
    [InlineData("B.Y.O.B.", "BYOB")]
    [InlineData("Another One Bites the Dust", "ANOTHER ONE BITES THE DUST")]
    [InlineData("Theory of a Deadman", "THEORY OF A DEADMAN")]
    public void Names_lose_only_what_nobody_sorts_by(string name, string key) => Assert.Equal(key, SetlistSort.Key(name));

    [Fact]
    public void Ties_go_by_title_whatever_order_the_songs_came_in()
    {
        var songs = new[] { By("Queens Of The Stone Age", "The Vampyre"), By("Queens of the Stone Age", "No One Knows"), By("queens of the stone age", "A Song") };
        foreach (var way in new[] { songs, songs.Reverse().ToArray() })
        {
            Assert.Equal(new[] { "No One Knows", "A Song", "The Vampyre" }, Order(SongSort.Artist, false, way).Select(x => x.Song.Title));
        }
    }

    [Fact]
    public void Turned_round_keeps_titles_in_order_within_an_artist_and_unknowns_last()
    {
        var order = Order(SongSort.Year, true, By("B", "2") with { Year = 1994 }, By("B", "1") with { Year = 1994 }, By("A"), By("C") with { Year = 2009 });
        Assert.Equal(new[] { "C Song", "B 1", "B 2", "A Song" }, order.Select(x => $"{x.Song.Artist} {x.Song.Title}"));
        Assert.Equal(new[] { "2000s", "1990s", "1990s", "NO YEAR" }, order.Select(x => x.Group));
    }

    [Fact]
    public void Albums_play_in_track_order_and_two_bands_greatest_hits_stay_apart()
    {
        SortSong On(string artist, string title, int track, string album) => new(title, artist, album, Track: track);
        var order = Order(SongSort.Album, false, On("Queen", "Z", 1, "Greatest Hits"), On("Abba", "B", 0, "Greatest Hits"), On("Abba", "Y", 2, "Greatest Hits"),
            On("Queen", "A", 2, "Greatest Hits"), On("X", "None", 1, ""));
        Assert.Equal(new[] { "Y", "B", "Z", "A", "None" }, order.Select(x => x.Song.Title));
        Assert.Equal("NO ALBUM", order[^1].Group);
    }

    [Fact]
    public void Never_played_goes_last_and_first_when_turned_round()
    {
        var songs = new[]
        {
            By("New"), By("Combo") with { Accuracy = 100, FullCombo = true }, By("Good") with { Accuracy = 97 }, By("Rough") with { Accuracy = 55 },
        };
        Assert.Equal(new[] { "FULL COMBO", "95% AND UP", "UNDER 60%", "NOT PLAYED YET" }, Order(SongSort.Best, false, songs).Select(x => x.Group));
        Assert.Equal(new[] { "New", "Rough", "Good", "Combo" }, Order(SongSort.Best, true, songs).Select(x => x.Song.Artist));
        var played = new[] { By("New"), By("Old") with { Played = Now.AddDays(-90) }, By("Today") with { Played = Now.AddHours(-1) } };
        Assert.Equal(new[] { "TODAY", "SEPTEMBER 2026", "NOT PLAYED YET" }, Order(SongSort.Played, false, played).Select(x => x.Group));
        Assert.Equal(new[] { "New", "Old", "Today" }, Order(SongSort.Played, true, played).Select(x => x.Song.Artist));
    }

    [Fact]
    public void A_pack_added_in_one_go_stays_in_artist_order()
    {
        var order = Order(SongSort.Added, false, By("B") with { Added = Now.AddMinutes(-1) }, By("A") with { Added = Now.AddMinutes(-9) }, By("C") with { Added = Now.AddDays(-1) },
            By("D") with { Added = Now.AddDays(-5) }, By("E") with { Added = Now.AddDays(-20) });
        Assert.Equal("ABCDE", string.Concat(order.Select(x => x.Song.Artist)));
        Assert.Equal(new[] { "TODAY", "TODAY", "YESTERDAY", "THE LAST WEEK", "THE LAST MONTH" }, order.Select(x => x.Group));
    }

    [Fact]
    public void Difficulty_goes_by_pace_with_missing_parts_last()
    {
        var order = Order(SongSort.Difficulty, false, By("None"), By("Hard") with { NotesPerSec = 8 }, By("Easy") with { NotesPerSec = 2 }, By("NoLength") with { NotesPerSec = 0 });
        Assert.Equal(new[] { "LAID BACK", "RELENTLESS" }, order.Take(2).Select(x => x.Group));
        Assert.Equal(new[] { "LENGTH UNKNOWN", "NO DRUMS" }, order.Skip(2).Select(x => x.Group).OrderBy(x => x));
    }

    [Fact]
    public void One_genre_spelled_two_ways_is_one_group()
    {
        var order = Order(SongSort.Genre, false, By("B") with { Genre = "Nu-Metal" }, By("A") with { Genre = "Nu Metal" }, By("C") with { Genre = "nu metal" }, By("D") with { Genre = "Prog" }, By("E") with { Genre = "Progressive Rock" });
        Assert.Equal(new[] { "NU METAL", "NU METAL", "NU METAL", "PROGRESSIVE ROCK", "PROGRESSIVE ROCK" }, order.Select(x => x.Group));
    }

    [Fact]
    public void Every_group_is_in_one_piece_in_every_sort_both_ways()
    {
        var random = new Random(4);
        var songs = Enumerable.Range(0, 400).Select(i => new SortSong($"Title {random.Next(90)}", $"{"ABCDEFG123"[random.Next(10)]}rtist {random.Next(40)}",
            random.Next(4) == 0 ? "" : $"Album {random.Next(30)}", $"Pack {random.Next(5)}", new[] { "Rock", "rock", "Nu-Metal", "Nu Metal", "" }[random.Next(5)],
            random.Next(5) == 0 ? 0 : random.Next(1960, 2025), random.Next(12), random.NextDouble() * 600, random.Next(6) == 0 ? null : random.NextDouble() * 10,
            random.Next(3) == 0 ? null : random.Next(40, 101), random.Next(9) == 0, Now.AddHours(-random.Next(9000)), random.Next(2) == 0 ? null : Now.AddHours(-random.Next(9000)))).ToArray();
        foreach (var sort in Enum.GetValues<SongSort>())
        {
            foreach (var (reversed, scale) in new[] { (false, 1.0), (true, 1.0), (false, 2.5), (true, 2.5) }) // 2.5: a singer's pace
            {
                var groups = SetlistSort.Order(songs, s => s, sort, reversed, Now, paceScale: scale).Select(x => x.Group).ToList();
                Assert.Equal(400, groups.Count);
                Assert.DoesNotContain("", groups);
                var runs = groups.Where((g, i) => i == 0 || groups[i - 1] != g).ToList();
                Assert.True(runs.Distinct().Count() == runs.Count, $"{sort} {reversed}: {string.Join(", ", runs)}");
            }
        }
    }

    [Theory]
    [InlineData("acdc", "AC/DC")]
    [InlineData("motley crue", "Mötley Crüe")]
    [InlineData("black who", "")]
    [InlineData("  ", "AC/DC,Mötley Crüe,The Who")]
    [InlineData("the who", "The Who")]
    [InlineData("1978", "The Who")]
    [InlineData("rarities", "Mötley Crüe")]
    [InlineData("ac/dc", "AC/DC")]
    public void Search_forgives_how_names_are_written(string query, string found)
    {
        var songs = new[] { By("AC/DC"), By("Mötley Crüe") with { Pack = "Rarities" }, By("The Who") with { Year = 1978 } };
        Assert.Equal(found, string.Join(',', SetlistSort.Search(songs, s => s, query).Select(s => s.Artist)));
    }

    [Fact]
    public void The_window_always_shows_the_whole_selected_song()
    {
        var random = new Random(9);
        for (var round = 0; round < 60; round++)
        {
            var groups = new List<string>();
            for (var g = 0; g < random.Next(1, 30); g++)
            {
                groups.AddRange(Enumerable.Repeat($"G{g}", random.Next(1, 12)));
            }

            var (top, at) = (0, 0);
            for (var step = 0; step < 80; step++)
            {
                at = Math.Clamp(at + random.Next(-9, 10), 0, groups.Count - 1);
                top = SetlistWindow.Keep(groups, top, at);
                Assert.InRange(at, top, top + SetlistWindow.Fits(groups, top) - 1);
                Assert.InRange(top, 0, SetlistWindow.LastTop(groups));
            }

            Assert.Equal(groups.Count, SetlistWindow.LastTop(groups) + SetlistWindow.Fits(groups, SetlistWindow.LastTop(groups)));
        }

        Assert.Equal(0, SetlistWindow.Keep(new List<string>(), 3, 0));
        Assert.Equal(0, SetlistWindow.Jump(new List<string>(), 3, 1));
    }

    [Fact]
    public void Jumping_goes_group_by_group()
    {
        var groups = "A A A B C C".Split(' ');
        Assert.Equal(new[] { 3, 3, 3, 4, 5, 5 }, Enumerable.Range(0, 6).Select(i => SetlistWindow.Jump(groups, i, 1)));
        Assert.Equal(new[] { 0, 0, 0, 0, 3, 4 }, Enumerable.Range(0, 6).Select(i => SetlistWindow.Jump(groups, i, -1)));
    }

    [Theory]
    [InlineData("Quest/Bonus", "Quest · Bonus")]
    [InlineData("Quest", "Quest")]
    [InlineData("Quest/quest", "Quest")]
    [InlineData("", "Music")]
    public void Packs_are_named_by_their_folders(string inside, string name)
    {
        var root = Path.Combine(Path.GetTempPath(), "Music");
        Assert.Equal(name, SongPack.Name(root, Path.Combine(root, inside.Replace('/', Path.DirectorySeparatorChar))));
        Assert.Equal(name, SongPack.Name(root + Path.DirectorySeparatorChar, Path.Combine(root, inside.Replace('/', Path.DirectorySeparatorChar))));
    }

    [Theory]
    [InlineData("2007", 2007)]
    [InlineData(", 1975", 1975)]
    [InlineData("2007 (re-issue)", 2007)]
    [InlineData("unknown", 0)]
    [InlineData("0", 0)]
    public void Years_are_read_however_they_are_written(string text, int year) =>
        Assert.Equal(year, SongFacts.Year(new Dictionary<string, string> { ["year"] = text }));

    [Fact]
    public void Finishing_a_song_counts_as_playing_it_even_without_a_best()
    {
        var scores = new Scores();
        Assert.Null(scores.LastPlayed("a"));
        scores.Record("a", new Part(Instrument.Guitar, Difficulty.Easy), 100, 90, 10);
        scores.Played["a"] = DateTime.UtcNow.AddDays(-9);
        scores.Songs["a"][Instrument.Guitar][Difficulty.Easy].PlayedAt = DateTime.UtcNow.AddDays(-9);
        Assert.False(scores.Record("a", new Part(Instrument.Guitar, Difficulty.Easy), 50, 40, 5).SongBest);
        var again = Scores.Parse(scores.ToJson());
        Assert.True(DateTime.UtcNow - again.LastPlayed("a") < TimeSpan.FromMinutes(1));
        scores.Played.Clear();
        Assert.True(DateTime.UtcNow - scores.LastPlayed("a") > TimeSpan.FromDays(8));
    }
}
