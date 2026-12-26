using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Riffover.Charts;

namespace Riffover.Game;

/// <summary>A song a tour can book: how long it is, and how busy its hardest part gets (notes a second).</summary>
public sealed record TourSong(string Key, string Title, string Artist, double Seconds, double Nps);

/// <summary>Where a gig is played. The stage is built to match.</summary>
public enum VenueSize
{
    Garage,
    Club,
    Theater,
    Arena,
    Stadium,
}

public enum GoalKind
{
    /// <summary>Notes hit, of the notes there were.</summary>
    Accuracy,

    /// <summary>The longest streak, of the song's notes.</summary>
    Streak,

    /// <summary>Hits that were Perfect.</summary>
    Perfect,

    /// <summary>The crowd meter as the song ends.</summary>
    Crowd,
}

/// <summary>What one player's run says to a goal.</summary>
public readonly record struct TourSeat(int Hits, int Judged, int Playable, int MaxStreak, int Perfects, double Crowd, Difficulty Difficulty);

/// <summary>What a song at a gig asks for, always a percentage. A band's is everyone's average, and its best streak.</summary>
public sealed record TourGoal(GoalKind Kind, int Percent)
{
    [JsonIgnore]
    public string Text => Kind switch
    {
        GoalKind.Accuracy => $"Hit {Percent}% of the notes",
        GoalKind.Streak => $"Hit {Percent}% of the song in one streak",
        GoalKind.Perfect => $"Make {Percent}% of your hits Perfect",
        _ => $"End with the crowd at {Percent}%",
    };

    /// <summary>A word for it on stage.</summary>
    [JsonIgnore]
    public string Short => Kind switch { GoalKind.Accuracy => "NOTES", GoalKind.Streak => "STREAK", GoalKind.Perfect => "PERFECT", _ => "CROWD" };

    /// <summary>Where a run (finished or not) stands on this goal, in percent, rounded down so 80% means it.</summary>
    public int Of(IReadOnlyCollection<TourSeat> band)
    {
        if (band.Count == 0)
        {
            return 0;
        }

        static double Share(double part, double whole) => whole <= 0 ? 0 : part / whole;
        var share = Kind switch
        {
            GoalKind.Accuracy => band.Average(s => Share(s.Hits, s.Judged)),
            GoalKind.Streak => band.Max(s => Share(s.MaxStreak, s.Playable)),
            GoalKind.Perfect => band.Average(s => Share(s.Perfects, s.Hits)),
            _ => band.Average(s => s.Crowd),
        };
        return (int)Math.Floor(share * 100 + 1e-6);
    }
}

/// <summary>A gig on offer: a venue, its set (one song until the big rooms), what each song asks for, and the fans it's worth.</summary>
public sealed record Gig(string Venue, List<string> Songs, TourGoal Goal, int Fans);

/// <summary>What the band picks up between gigs. They last the whole tour, and add up.</summary>
public enum TourBoost
{
    LoyalCrowd,
    HotStart,
    WordOfMouth,
    Soundcheck,
    SecondChance,
    LooseHands,
    LongShot,
}

/// <summary>How a song at a gig went.</summary>
public sealed record TourOutcome(bool Met, int Percent, TourGoal Goal, int Fans, bool GigDone, bool TourDone, int ChancesLeft, string NewRank);

/// <summary>One tour: eight stops, from a garage to a stadium.</summary>
public sealed class TourRun
{
    public int Seed { get; set; }

    /// <summary>Which songs it books: "" for all of them, or a songlist's id.</summary>
    public string From { get; set; } = "";

    /// <summary>Gigs played so far (0 to <see cref="Tour.Stops"/> - 1).</summary>
    public int Stop { get; set; }

    public int Chances { get; set; } = Tour.StartChances;

    public int Fans { get; set; }

    /// <summary>Times offers were drawn, so the next ones differ.</summary>
    public int Draws { get; set; }

    public List<TourBoost> Boosts { get; set; } = new();

    public List<string> Played { get; set; } = new();

    /// <summary>The gigs to choose from, or empty while a boost is being picked.</summary>
    public List<Gig> Offers { get; set; } = new();

    public List<TourBoost> BoostOffers { get; set; } = new();

    /// <summary>The gig being played, and how far into its set.</summary>
    public Gig? Gig { get; set; }

    public int SongInSet { get; set; }

    public int Count(TourBoost boost) => Boosts.Count(b => b == boost);
}

/// <summary>How the last tour ended, for the page that says so.</summary>
public sealed record TourEnd(bool Finished, int Stop, int Fans);

/// <summary>
/// The tour: eight stops through the player's own songs, from a garage to a stadium. Each stop offers three gigs (a song
/// or a set, a goal and the fans it's worth); between gigs the band picks a boost. Missing a goal costs a chance, and when
/// they're gone the tour is over. Fans are kept for good, and make a band's rank: each one adds something to later tours.
/// Kept in user://tour.json, so a tour can be put down and picked up. No Godot here: unit tested.
/// </summary>
public sealed class Tour
{
    public const int Stops = 8, StartChances = 3, MaxChances = 5, MinSongs = 3;

    private static readonly VenueSize[] SizeAt =
    {
        VenueSize.Garage, VenueSize.Garage, VenueSize.Club, VenueSize.Club, VenueSize.Theater, VenueSize.Theater, VenueSize.Arena, VenueSize.Stadium,
    };

    private static readonly int[] FansAt = { 100, 150, 300, 450, 1_000, 1_500, 4_000, 10_000 };

    private static readonly Dictionary<VenueSize, string[]> Venues = new()
    {
        [VenueSize.Garage] = new[] { "Mom's Garage", "The Laundry Room", "Storage Unit 9", "Dave's Basement", "The Back Porch", "Behind the Diner", "The Rec Center" },
        [VenueSize.Club] = new[] { "The Sticky Floor", "Club Static", "The Broken Amp", "Last Call", "The Low Ceiling", "Neon Alley", "The Loading Dock" },
        [VenueSize.Theater] = new[] { "The Grand Marquee", "The Velvet Balcony", "The Old Ballroom", "The Crescent", "Palace Hall", "The Gilded Room" },
        [VenueSize.Arena] = new[] { "Thunder Hall", "Harbor Arena", "The Ice House", "Summit Center", "The Big Barn" },
        [VenueSize.Stadium] = new[] { "Riverside Stadium", "The Coliseum", "Skyline Field", "Northern Lights Park" },
    };

    /// <summary>Ranks by all-time fans, and what each adds to every tour from then on.</summary>
    public static readonly (int Fans, string Name, string Unlock)[] Ranks =
    {
        (0, "GARAGE BAND", ""),
        (500, "LOCAL HEROES", "SECOND CHANCE joins the boosts"),
        (2_500, "OPENING ACT", "LOOSE HANDS joins the boosts"),
        (10_000, "CLUB FAVORITES", "LONG SHOT joins the boosts"),
        (40_000, "HEADLINERS", "every tour starts with a boost"),
        (120_000, "ARENA ACT", "every tour starts with four chances"),
        (350_000, "ROCK STARS", "every gig pays 25% more"),
        (1_000_000, "LEGENDS", ""),
    };

    /// <summary>Fans won on every tour ever.</summary>
    public long Fans { get; set; }

    public int Tours { get; set; }

    public int Finished { get; set; }

    /// <summary>The furthest stop reached (1 to 8; 0 before the first tour).</summary>
    public int Furthest { get; set; }

    public TourRun? Run { get; set; }

    public TourEnd? Last { get; set; }

    [JsonIgnore]
    public int Rank => RankOf(Fans);

    private static int RankOf(long fans) => Array.FindLastIndex(Ranks, r => fans >= r.Fans);

    /// <summary>The venues to play in off tour: the arena, and every kind of room a tour has got to.</summary>
    public IReadOnlyList<VenueSize> Rooms() => Enum.GetValues<VenueSize>()
        .Where(v => v == VenueSize.Arena || Array.IndexOf(SizeAt, v) < Furthest).ToList();

    public static VenueSize SizeOf(int stop) => SizeAt[Math.Clamp(stop, 0, Stops - 1)];

    /// <summary>How many songs a gig at this stop is: one, two in an arena, three in a stadium.</summary>
    public static int SetOf(int stop) => SizeOf(stop) switch { VenueSize.Stadium => 3, VenueSize.Arena => 2, _ => 1 };

    public static string SizeName(VenueSize size) => size switch
    {
        VenueSize.Garage => "GARAGES", VenueSize.Club => "CLUBS", VenueSize.Theater => "THEATERS", VenueSize.Arena => "ARENA", _ => "STADIUM",
    };

    public static (string Name, string Text) Describe(TourBoost boost) => boost switch
    {
        TourBoost.LoyalCrowd => ("LOYAL CROWD", "Misses cost half as much of the crowd."),
        TourBoost.HotStart => ("HOT START", "Every song starts with Surge ready to go. A second one fills it."),
        TourBoost.WordOfMouth => ("WORD OF MOUTH", "Every gig brings 50% more fans."),
        TourBoost.Soundcheck => ("SOUNDCHECK", "Every goal asks for 5% less."),
        TourBoost.SecondChance => ("SECOND CHANCE", "One more chance, right now."),
        TourBoost.LooseHands => ("LOOSE HANDS", "Hits count 10 ms earlier and later."),
        _ => ("LONG SHOT", "The hardest gig at every stop pays double."),
    };

    /// <summary>The boosts this band can be offered: more with each rank.</summary>
    public IEnumerable<TourBoost> Pool()
    {
        var pool = new List<TourBoost> { TourBoost.LoyalCrowd, TourBoost.HotStart, TourBoost.WordOfMouth, TourBoost.Soundcheck };
        if (Rank >= 1)
        {
            pool.Add(TourBoost.SecondChance);
        }

        if (Rank >= 2)
        {
            pool.Add(TourBoost.LooseHands);
        }

        if (Rank >= 3)
        {
            pool.Add(TourBoost.LongShot);
        }

        // Two of a kind is the most that does anything (one LOYAL CROWD or LONG SHOT), and chances have a limit.
        return pool.Where(b => Run == null || b switch
        {
            TourBoost.LoyalCrowd or TourBoost.LongShot => Run.Count(b) == 0,
            TourBoost.SecondChance => Run.Chances < MaxChances,
            _ => Run.Count(b) < 2,
        });
    }

    // --- A tour ---------------------------------------------------------------------------------------------------

    public void Start(int seed, string from, IReadOnlyList<TourSong> songs)
    {
        Last = null;
        Tours++;
        Run = new TourRun { Seed = seed, From = from, Chances = Rank >= 5 ? StartChances + 1 : StartChances };
        if (Rank >= 4)
        {
            DrawBoosts();
        }
        else
        {
            DrawGigs(songs);
        }
    }

    /// <summary>Ends it here. The fans stay.</summary>
    public void Stop() => End(finished: false);

    private void End(bool finished)
    {
        if (Run is not { } run)
        {
            return;
        }

        Last = new TourEnd(finished, Math.Min(run.Stop + 1, Stops), run.Fans);
        Finished += finished ? 1 : 0;
        Run = null;
    }

    /// <summary>
    /// Three gigs for this stop, each with its own songs: near where the tour is among the player's songs by how hard and
    /// long they are, and ones this tour hasn't played while there are any. The first asks the least and pays the least.
    /// </summary>
    public void DrawGigs(IReadOnlyList<TourSong> songs)
    {
        if (Run is not { } run || songs.Count == 0)
        {
            return;
        }

        var rng = new Random(unchecked(run.Seed * 397 ^ ++run.Draws * 7919));
        var size = SizeOf(run.Stop);
        var set = SetOf(run.Stop);
        var ordered = songs.OrderBy(Weight).ThenBy(s => s.Key, StringComparer.Ordinal).ToList();
        var want = Math.Min(ordered.Count, 3 * set);
        var fresh = ordered.Where(s => !run.Played.Contains(s.Key)).ToList();
        if (fresh.Count < want)
        {
            fresh = ordered;
        }

        // A window of them, wide enough for a choice, that slides from the easiest to the hardest.
        var window = Math.Min(fresh.Count, Math.Max(want + 3, fresh.Count / 3));
        var from = (int)Math.Round((fresh.Count - window) * (run.Stop / (double)(Stops - 1)));
        var bag = fresh.Skip(from).Take(window).OrderBy(_ => rng.Next()).ToList();
        var names = Venues[size].OrderBy(_ => rng.Next()).ToList();
        var kinds = Enum.GetValues<GoalKind>().OrderBy(_ => rng.Next()).ToList();
        run.Offers = Enumerable.Range(0, 3).Select(i =>
        {
            // With fewer songs than places, sets share them.
            var picked = Enumerable.Range(0, Math.Min(set, bag.Count)).Select(k => bag[(i * set + k) % bag.Count].Key).ToList();
            return new Gig(names[i], picked, GoalFor(kinds[i], run.Stop, i), FansFor(run.Stop, i));
        }).ToList();
        run.BoostOffers = new();
        run.Gig = null;
        run.SongInSet = 0;
    }

    /// <summary>Somebody in the room can't play the song: another for the set's next one, or three other gigs.</summary>
    public void OtherSongs(IReadOnlyList<TourSong> songs)
    {
        if (Run is not { BoostOffers.Count: 0 } run)
        {
            return;
        }

        if (run is not { SongInSet: > 0, Gig: { } gig })
        {
            DrawGigs(songs);
            return;
        }

        var others = songs.Where(s => !gig.Songs.Contains(s.Key)).ToList();
        var now = songs.FirstOrDefault(s => s.Key == gig.Songs[run.SongInSet]);
        if (others.Count > 0)
        {
            var rng = new Random(unchecked(run.Seed * 397 ^ ++run.Draws * 7919));
            // About as hard as the one it replaces.
            gig.Songs[run.SongInSet] = others.OrderBy(s => now is null ? 0 : Math.Abs(Weight(s) - Weight(now))).Take(6).OrderBy(_ => rng.Next()).First().Key;
        }
    }

    private static double Weight(TourSong s) => s.Nps * (0.75 + Math.Clamp(s.Seconds, 60, 480) / 720);

    /// <param name="step">0 for the safe gig, 1, or 2 for the hard one.</param>
    private static TourGoal GoalFor(GoalKind kind, int stop, int step) => new(kind, kind switch
    {
        GoalKind.Accuracy => 65 + stop * 2 + step * 7, // 65 to 93
        GoalKind.Streak => 6 + stop + step * 5, // 6 to 23
        GoalKind.Perfect => 35 + stop * 2 + step * 7, // 35 to 63
        _ => 55 + stop * 2 + step * 10, // 55 to 89
    });

    private static int FansFor(int stop, int step) => FansAt[stop] * (step switch { 0 => 10, 1 => 15, _ => 25 }) / 10;

    /// <summary>What a gig asks for with this tour's boosts.</summary>
    public TourGoal GoalOf(Gig gig) => gig.Goal with { Percent = Math.Max(1, gig.Goal.Percent - 5 * (Run?.Count(TourBoost.Soundcheck) ?? 0)) };

    /// <summary>The fans a gig is worth to this band on Medium: harder difficulties bring more.</summary>
    public int FansOf(Gig gig)
    {
        var fans = gig.Fans * (1 + 0.5 * (Run?.Count(TourBoost.WordOfMouth) ?? 0)) * (Rank >= 6 ? 1.25 : 1);
        if (Run is { } run && run.Count(TourBoost.LongShot) > 0 && gig.Fans == FansFor(run.Stop, 2))
        {
            fans *= 2;
        }

        return (int)Math.Round(fans / 10) * 10;
    }

    /// <summary>Fans for the difficulty played, against <see cref="FansOf"/>'s Medium.</summary>
    public static double Worth(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => 0.7, Difficulty.Medium => 1, Difficulty.Hard => 1.5, Difficulty.Expert => 2, _ => 2.5,
    };

    public void Play(int offer)
    {
        if (Run is { } run && offer >= 0 && offer < run.Offers.Count)
        {
            run.Gig = run.Offers[offer];
            run.SongInSet = 0;
        }
    }

    /// <summary>The song on now, or next: null when no gig is picked.</summary>
    [JsonIgnore]
    public string? SongNow => Run is { Gig: { } gig } run && run.SongInSet < gig.Songs.Count ? gig.Songs[run.SongInSet] : null;

    /// <summary>
    /// The song ended. Meeting the goal goes on to the next song of the set, or wins the gig: fans, then a boost to pick.
    /// Missing it (failing or leaving included) costs a chance and the gig, and the same stop offers others.
    /// </summary>
    public TourOutcome? SongEnded(IReadOnlyCollection<TourSeat> band, bool finished, IReadOnlyList<TourSong> songs)
    {
        if (Run is not { Gig: { } gig } run)
        {
            return null;
        }

        var goal = GoalOf(gig);
        var percent = goal.Of(band);
        run.Played.Add(gig.Songs[Math.Min(run.SongInSet, gig.Songs.Count - 1)]);
        Furthest = Math.Max(Furthest, run.Stop + 1);
        if (!finished || percent < goal.Percent)
        {
            run.Chances--;
            if (run.Chances <= 0)
            {
                End(finished: false);
                return new TourOutcome(false, percent, goal, 0, true, true, 0, "");
            }

            DrawGigs(songs);
            return new TourOutcome(false, percent, goal, 0, true, false, run.Chances, "");
        }

        // Its share of the gig's fans, for the difficulty played, and a little more for beating the goal by a lot.
        var worth = band.Count == 0 ? 1 : band.Average(s => Worth(s.Difficulty));
        var fans = (int)Math.Round(FansOf(gig) / (double)gig.Songs.Count * worth * (1 + Math.Min(25, percent - goal.Percent) * 0.02));
        var before = Rank;
        run.Fans += fans;
        Fans += fans;
        var rank = Rank > before ? Ranks[Rank].Name : "";
        run.SongInSet++;
        if (run.SongInSet < gig.Songs.Count)
        {
            return new TourOutcome(true, percent, goal, fans, false, false, run.Chances, rank);
        }

        if (run.Stop >= Stops - 1)
        {
            End(finished: true);
            return new TourOutcome(true, percent, goal, fans, true, true, run.Chances, rank);
        }

        run.Stop++;
        DrawBoosts();
        return new TourOutcome(true, percent, goal, fans, true, false, run.Chances, rank);
    }

    /// <summary>
    /// A gig on another band's tour, played with them: its fans count here too, and so does how far it got (their venues
    /// open up). Returns the rank it brought, or "".
    /// </summary>
    public string PlayedWith(int stop, int fans)
    {
        var before = Rank;
        Fans += Math.Max(0, fans);
        Furthest = Math.Max(Furthest, Math.Clamp(stop, 0, Stops - 1) + 1);
        return Rank > before ? Ranks[Rank].Name : "";
    }

    private void DrawBoosts()
    {
        var run = Run!;
        var rng = new Random(unchecked(run.Seed * 397 ^ ++run.Draws * 7919));
        run.BoostOffers = Pool().OrderBy(_ => rng.Next()).Take(3).ToList();
        run.Offers = new();
        run.Gig = null;
        run.SongInSet = 0;
    }

    public void TakeBoost(int offer, IReadOnlyList<TourSong> songs)
    {
        if (Run is not { } run || offer < 0 || offer >= run.BoostOffers.Count)
        {
            return;
        }

        var boost = run.BoostOffers[offer];
        run.Boosts.Add(boost);
        if (boost == TourBoost.SecondChance)
        {
            run.Chances++;
        }

        DrawGigs(songs);
    }

    /// <summary>
    /// Songs come and go between plays: gigs with one that's gone are drawn again. Mid-set, the songs left are swapped for
    /// others, so nobody loses the gig.
    /// </summary>
    public void Refresh(IReadOnlyList<TourSong> songs)
    {
        if (Run is not { } run || run.BoostOffers.Count > 0 || songs.Count == 0)
        {
            return;
        }

        var have = songs.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        if (run.Gig is { } gig)
        {
            for (var i = run.SongInSet; i < gig.Songs.Count; i++)
            {
                if (!have.Contains(gig.Songs[i]))
                {
                    gig.Songs[i] = (songs.FirstOrDefault(s => !run.Played.Contains(s.Key) && !gig.Songs.Contains(s.Key)) ?? songs[0]).Key;
                }
            }
        }
        else if (run.Offers.Count == 0 || run.Offers.Any(o => o.Songs.Count == 0 || o.Songs.Exists(s => !have.Contains(s))))
        {
            DrawGigs(songs);
        }
    }

    // --- The file ---------------------------------------------------------------------------------------------------

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>The file was there and couldn't be opened (another program had it): saving over it would lose the career in it.</summary>
    private bool _keepFile;

    public static Tour Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Tour>(File.ReadAllText(path), Json) is { } tour)
            {
                if (tour.Run is { } run && (run.Stop is < 0 or >= Stops || run.Chances <= 0))
                {
                    tour.Run = null;
                }

                return tour;
            }
        }
        catch (JsonException)
        {
            // Unreadable: a new career, rather than no tour at all. The old file stays beside it.
            try
            {
                File.Copy(path, path + ".bad", overwrite: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return new Tour { _keepFile = true };
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new Tour { _keepFile = true };
        }

        return new Tour();
    }

    public void Save(string path)
    {
        if (_keepFile)
        {
            return;
        }

        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, overwrite: true);
    }
}
