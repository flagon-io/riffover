using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

/// <summary>The tour: its gigs, goals, boosts, chances and fans.</summary>
public sealed class TourTests
{
    private static List<TourSong> Songs(int n) => Enumerable.Range(0, n).Select(i => new TourSong($"s{i:00}", $"Song {i}", "Band", 180 + i, 1 + i * 0.1)).ToList();

    private static TourSeat[] Band(double share, Difficulty d = Difficulty.Medium) =>
        new[] { new TourSeat((int)(share * 200), 200, 200, (int)(share * 200), (int)(share * share * 200), share, d) };

    private static readonly TourSeat[] Flawless = { new(200, 200, 200, 200, 200, 1, Difficulty.Medium) };

    private static Tour OnTour(List<TourSong> songs, long fans = 0, int seed = 5)
    {
        var tour = new Tour { Fans = fans };
        tour.Start(seed, "", songs);
        return tour;
    }

    [Fact]
    public void A_flawless_band_plays_garages_to_a_stadium()
    {
        var songs = Songs(40);
        var tour = OnTour(songs);
        var played = 0;
        while (tour.Run is { } run)
        {
            Assert.True(played < 50);
            if (run.BoostOffers.Count > 0)
            {
                Assert.Equal(3, run.BoostOffers.Distinct().Count());
                tour.TakeBoost(played % 3, songs);
                continue;
            }

            Assert.Equal(3, run.Offers.Count);
            Assert.All(run.Offers, o => Assert.Equal(Tour.SetOf(run.Stop), o.Songs.Distinct().Count()));
            Assert.True(run.Offers[0].Fans < run.Offers[1].Fans && run.Offers[1].Fans < run.Offers[2].Fans);
            tour.Play(played % 3);
            while (tour.SongNow is { } key)
            {
                Assert.DoesNotContain(key, run.Played);
                var outcome = tour.SongEnded(Flawless, finished: true, songs)!;
                Assert.True(outcome.Met && outcome.Fans > 0);
                played++;
            }
        }

        Assert.Equal(11, played); // six single songs, an arena's two and a stadium's three
        Assert.Equal((1, 1, 8), (tour.Tours, tour.Finished, tour.Furthest));
        Assert.True(tour.Last!.Finished);
        Assert.Equal(tour.Fans, tour.Last.Fans);
        Assert.True(tour.Rank >= 3); // a whole tour opens up most of the boosts
    }

    [Fact]
    public void Early_gigs_book_easier_songs_than_late_ones()
    {
        var songs = Songs(60);
        double Average(int stop)
        {
            var tour = OnTour(songs);
            tour.Run!.Stop = stop;
            tour.DrawGigs(songs);
            return tour.Run.Offers.SelectMany(o => o.Songs).Average(k => songs.First(s => s.Key == k).Nps);
        }

        Assert.True(Average(0) + 1 < Average(4) && Average(4) + 1 < Average(7));
    }

    [Fact]
    public void Missing_goals_ends_a_tour_and_keeps_its_fans()
    {
        var songs = Songs(20);
        var tour = OnTour(songs);
        tour.Play(0);
        tour.SongEnded(Flawless, true, songs);
        tour.TakeBoost(0, songs);
        var fans = tour.Fans;
        for (var left = 2; left >= 0; left--)
        {
            var stop = tour.Run!.Stop;
            tour.Play(2);
            var outcome = tour.SongEnded(Band(0.1), true, songs)!;
            Assert.False(outcome.Met);
            Assert.Equal(left, outcome.ChancesLeft);
            Assert.Equal(left == 0, outcome.TourDone);
            Assert.Equal(left == 0 ? null : stop, tour.Run?.Stop); // the same stop, other gigs
        }

        Assert.Equal(fans, tour.Fans);
        Assert.False(tour.Last!.Finished);
        Assert.Equal(2, tour.Last.Stop);
    }

    [Fact]
    public void Leaving_a_gig_misses_its_goal_however_well_it_went()
    {
        var songs = Songs(20);
        var tour = OnTour(songs);
        tour.Play(0);
        Assert.False(tour.SongEnded(Flawless, finished: false, songs)!.Met);
        Assert.Equal(2, tour.Run!.Chances);
    }

    [Fact]
    public void Goals_are_measured_as_they_read()
    {
        var two = new[] { new TourSeat(90, 100, 200, 60, 45, 0.5, Difficulty.Easy), new TourSeat(70, 100, 100, 20, 70, 1, Difficulty.Expert) };
        Assert.Equal(80, new TourGoal(GoalKind.Accuracy, 1).Of(two));
        Assert.Equal(30, new TourGoal(GoalKind.Streak, 1).Of(two));
        Assert.Equal(75, new TourGoal(GoalKind.Perfect, 1).Of(two));
        Assert.Equal(75, new TourGoal(GoalKind.Crowd, 1).Of(two));
        Assert.Equal(0, new TourGoal(GoalKind.Accuracy, 1).Of(new[] { default(TourSeat) }));
        Assert.Equal(79, new TourGoal(GoalKind.Accuracy, 80).Of(new[] { new TourSeat(799, 1000, 1000, 0, 0, 0, Difficulty.Easy) })); // not rounded up to it
    }

    [Fact]
    public void Boosts_do_what_they_say()
    {
        var songs = Songs(20);
        var tour = OnTour(songs, fans: 10_000);
        var (safe, hard) = (tour.Run!.Offers[0], tour.Run.Offers[2]);
        var (pay, goal) = (tour.FansOf(hard), tour.GoalOf(safe).Percent);
        tour.Run.Boosts.AddRange(new[] { TourBoost.LongShot, TourBoost.Soundcheck });
        Assert.Equal(pay * 2, tour.FansOf(hard));
        Assert.Equal(safe.Fans, tour.FansOf(safe));
        Assert.Equal(goal - 5, tour.GoalOf(safe).Percent);
        Assert.DoesNotContain(TourBoost.LongShot, tour.Pool());
        Assert.Contains(TourBoost.Soundcheck, tour.Pool());

        tour.Run.BoostOffers = new() { TourBoost.SecondChance };
        tour.TakeBoost(0, songs);
        Assert.Equal(4, tour.Run.Chances);
    }

    [Fact]
    public void Ranks_open_boosts_and_chances()
    {
        Assert.DoesNotContain(TourBoost.SecondChance, new Tour().Pool());
        Assert.Contains(TourBoost.SecondChance, new Tour { Fans = 500 }.Pool());
        Assert.Equal(3, OnTour(Songs(9), 40_000).Run!.BoostOffers.Count);
        Assert.Equal(4, OnTour(Songs(9), 120_000).Run!.Chances);
        Assert.Equal(Tour.Ranks.Length - 1, new Tour { Fans = long.MaxValue }.Rank);
        Assert.True(Tour.Ranks.Zip(Tour.Ranks.Skip(1)).All(p => p.First.Fans < p.Second.Fans));
    }

    [Fact]
    public void Rooms_a_tour_got_to_stay_open()
    {
        Assert.Equal(new[] { VenueSize.Arena }, new Tour().Rooms());
        Assert.Equal(new[] { VenueSize.Garage, VenueSize.Club, VenueSize.Arena }, new Tour { Furthest = 3 }.Rooms());
        Assert.Equal(5, new Tour { Furthest = Tour.Stops }.Rooms().Count);
    }

    [Fact]
    public void Harder_difficulties_bring_more_fans()
    {
        int Won(Difficulty d)
        {
            var songs = Songs(20);
            var tour = OnTour(songs);
            tour.Play(0);
            return tour.SongEnded(new[] { Flawless[0] with { Difficulty = d } }, true, songs)!.Fans;
        }

        Assert.True(Won(Difficulty.Easy) < Won(Difficulty.Medium) && Won(Difficulty.Medium) < Won(Difficulty.Hard) && Won(Difficulty.Hard) < Won(Difficulty.Expert));
    }

    [Fact]
    public void Three_songs_are_enough_for_a_whole_tour()
    {
        var songs = Songs(3);
        var tour = OnTour(songs);
        for (var i = 0; tour.Run is { } run && i < 60; i++)
        {
            if (run.BoostOffers.Count > 0)
            {
                tour.TakeBoost(0, songs);
            }
            else if (tour.SongNow != null)
            {
                tour.SongEnded(Flawless, true, songs);
            }
            else
            {
                Assert.All(run.Offers, o => Assert.NotEmpty(o.Songs));
                tour.Play(1);
            }
        }

        Assert.Equal(1, tour.Finished);
    }

    [Fact]
    public void Songs_that_are_gone_are_swapped()
    {
        var songs = Songs(20);
        var tour = OnTour(songs);
        var gone = tour.Run!.Offers[1].Songs[0];
        var left = songs.Where(s => s.Key != gone).ToList();
        tour.Refresh(left);
        Assert.DoesNotContain(gone, tour.Run.Offers.SelectMany(o => o.Songs));

        tour.Play(0);
        var now = tour.SongNow;
        tour.Refresh(left.Where(s => s.Key != now).ToList());
        Assert.NotNull(tour.SongNow);
        Assert.NotEqual(now, tour.SongNow);
        Assert.Equal(3, tour.Run.Chances);
    }

    [Fact]
    public void A_tour_is_picked_up_where_it_was_put_down()
    {
        var path = Path.Combine(Path.GetTempPath(), $"riffover-tour-{Guid.NewGuid():N}.json");
        try
        {
            var songs = Songs(20);
            var tour = OnTour(songs);
            tour.Play(1);
            tour.SongEnded(Flawless, true, songs);
            tour.TakeBoost(1, songs);
            tour.Play(2);
            tour.Save(path);
            var back = Tour.Load(path);
            Assert.Equal(tour.Fans, back.Fans);
            Assert.Equal(tour.SongNow, back.SongNow);
            Assert.Equal(tour.Run!.Boosts, back.Run!.Boosts);
            Assert.Equal(tour.Run.Gig!.Goal, back.Run.Gig!.Goal);

            File.WriteAllText(path, "{ not json");
            Assert.Equal(0, Tour.Load(path).Fans);
            Assert.Equal("{ not json", File.ReadAllText(path + ".bad")); // kept, before a new career is saved over it
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".bad");
        }
    }

    [Fact]
    public void A_file_another_program_has_open_is_never_saved_over()
    {
        var path = Path.Combine(Path.GetTempPath(), $"riffover-tour-{Guid.NewGuid():N}.json");
        try
        {
            new Tour { Fans = 5000 }.Save(path);
            Tour held;
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                held = Tour.Load(path);
            }

            held.Fans = 10;
            held.Save(path);
            Assert.Equal(5000, Tour.Load(path).Fans);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Other_songs_swap_the_sets_next_one_or_draw_other_gigs()
    {
        var songs = Songs(40);
        var tour = OnTour(songs);
        var offered = tour.Run!.Offers.SelectMany(o => o.Songs).ToList();
        tour.OtherSongs(songs);
        Assert.Equal(3, tour.Run.Offers.Count);
        Assert.NotEqual(offered, tour.Run.Offers.SelectMany(o => o.Songs));

        while (tour.Run.Stop < 6 || tour.Run.Gig == null || tour.Run.SongInSet == 0) // into an arena's set
        {
            if (tour.Run.BoostOffers.Count > 0)
            {
                tour.TakeBoost(0, songs);
                continue;
            }

            if (tour.Run.Gig == null)
            {
                tour.Play(0);
            }

            tour.SongEnded(Flawless, true, songs);
        }

        var (set, chances) = (tour.Run.Gig!.Songs.ToList(), tour.Run.Chances);
        tour.OtherSongs(songs);
        Assert.Equal(set[0], tour.Run.Gig.Songs[0]); // already played
        Assert.NotEqual(set[1], tour.SongNow);
        Assert.DoesNotContain(tour.SongNow!, set);
        Assert.Equal(chances, tour.Run.Chances);
    }
}
