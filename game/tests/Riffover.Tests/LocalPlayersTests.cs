using Riffover.Charts;
using Riffover.Game;

namespace Riffover.Tests;

/// <summary>Local two-player: which device drives which player, joining and leaving, and each player scored on their own.</summary>
public class LocalPlayersTests
{
    private const int Keyboard = InputDevices.Keyboard;
    private const int Guitar = 0;      // a joypad Godot sees
    private const int XboxGuitar = 64; // an Xbox One guitar read through Windows.Gaming.Input

    private static PlayInput Down(int device, int lane, double at) => new(PlayInputKind.FretDown, lane, at, device != Keyboard, device);

    private static PlayInput Up(int device, int lane, double at) => new(PlayInputKind.FretUp, lane, at, device != Keyboard, device);

    private static PlayInput Strum(int device, double at) => new(PlayInputKind.Strum, 1, at, device != Keyboard, device);

    [Fact]
    public void One_player_every_device_drives_player_one()
    {
        var players = new LocalPlayers();
        Assert.False(players.TwoPlayers);
        Assert.Equal(0, players.PlayerFor(Keyboard));
        Assert.Equal(0, players.PlayerFor(Guitar));
        Assert.Equal(0, players.PlayerFor(XboxGuitar));
    }

    [Fact]
    public void A_second_device_joins_and_each_drives_its_own_player()
    {
        var players = new LocalPlayers();
        players.Used(Guitar); // player 1 picked the song on the guitar
        Assert.False(players.CanJoin(Guitar));
        Assert.True(players.CanJoin(Keyboard));
        Assert.True(players.Join(Keyboard));

        Assert.True(players.TwoPlayers);
        Assert.Equal(Guitar, players.P1Device);
        Assert.Equal(0, players.PlayerFor(Guitar));
        Assert.Equal(1, players.PlayerFor(Keyboard));
        Assert.Equal(-1, players.PlayerFor(XboxGuitar)); // a third device isn't anyone's
    }

    [Fact]
    public void The_keyboard_can_be_player_one()
    {
        var players = new LocalPlayers();
        players.Used(Keyboard);
        Assert.False(players.Join(Keyboard));
        Assert.True(players.Join(XboxGuitar));
        Assert.Equal(0, players.PlayerFor(Keyboard));
        Assert.Equal(1, players.PlayerFor(XboxGuitar));
    }

    [Fact]
    public void Player_one_switching_devices_alone_keeps_them_player_one()
    {
        var players = new LocalPlayers();
        players.Used(Keyboard);
        players.Used(Guitar); // put the keyboard down and strummed the guitar
        Assert.False(players.CanJoin(Guitar));
        Assert.True(players.CanJoin(Keyboard));
    }

    [Fact]
    public void With_the_setting_off_nobody_joins_and_everything_drives_player_one()
    {
        var players = new LocalPlayers { Allowed = false };
        players.Used(Guitar);
        Assert.False(players.CanJoin(Keyboard));
        Assert.False(players.Join(Keyboard));
        Assert.Equal(0, players.PlayerFor(Keyboard));
        Assert.Equal(0, players.PlayerFor(Guitar));
    }

    [Fact]
    public void Only_player_two_can_leave_and_then_every_device_is_player_one_again()
    {
        var players = new LocalPlayers();
        players.Used(Guitar);
        players.Join(Keyboard);
        Assert.False(players.Leave(Guitar));
        Assert.True(players.TwoPlayers);
        Assert.True(players.Leave(Keyboard));
        Assert.False(players.TwoPlayers);
        Assert.Equal(0, players.PlayerFor(Keyboard));
        Assert.True(players.CanJoin(Keyboard)); // and can join again
    }

    [Fact]
    public void Player_ones_device_is_fixed_while_two_play()
    {
        var players = new LocalPlayers();
        players.Used(Guitar);
        players.Join(Keyboard);
        players.Used(Keyboard); // menus: either player may move the cursor; seats don't change
        Assert.Equal(0, players.PlayerFor(Guitar));
        Assert.Equal(1, players.PlayerFor(Keyboard));
    }

    [Fact]
    public void Frets_are_held_per_player_not_merged()
    {
        var players = new LocalPlayers();
        players.Used(Guitar);
        players.Join(XboxGuitar);
        var held = new Dictionary<int, bool[]>();
        Assert.Equal(0, players.Route(Down(Guitar, 0, 1), held, out var p1));
        Assert.Equal(1, players.Route(Down(XboxGuitar, 3, 1), held, out var p2));
        Assert.Equal(new[] { true, false, false, false, false }, p1);
        Assert.Equal(new[] { false, false, false, true, false }, p2);
        Assert.Equal(new[] { true, false, false, false, false }, players.HeldFor(0, held));
    }

    [Fact]
    public void With_one_player_frets_from_every_device_combine()
    {
        var players = new LocalPlayers();
        var held = new Dictionary<int, bool[]>();
        players.Route(Down(Guitar, 0, 1), held, out _);
        players.Route(Down(Keyboard, 2, 1), held, out var both);
        Assert.Equal(new[] { true, false, true, false, false }, both);
    }

    /// <summary>Plays inputs through the router into two seats, the way Main does each frame.</summary>
    private static void Play(LocalPlayers players, Seat[] seats, IEnumerable<PlayInput> inputs, bool keyboardTap = false)
    {
        var held = new Dictionary<int, bool[]>();
        foreach (var input in inputs.OrderBy(i => i.LocalTime))
        {
            var player = players.Route(input, held, out var frets);
            if (player >= 0 && player < seats.Length)
            {
                seats[player].Apply(input, input.LocalTime, frets, keyboardTap);
            }
        }
    }

    private static Seat NewSeat(int index, Instrument instrument, IEnumerable<Note> notes)
    {
        var seat = new Seat(index, new Judge(), new Health()) { Part = new Part(instrument, Difficulty.Expert) };
        seat.Judge.Load(notes, playableFrom: 0, _ => 0.5, hopos: instrument != Instrument.Drums);
        seat.Health.Reset(Difficulty.Expert);
        return seat;
    }

    [Fact]
    public void Each_player_is_scored_on_their_own_part()
    {
        var players = new LocalPlayers();
        players.Used(Guitar);
        players.Join(Keyboard);
        var guitarNotes = new[] { new Note { T = 1, Lane = 0 }, new Note { T = 2, Lane = 1 } };
        var drumNotes = new[] { new Note { T = 1, Lane = 2 }, new Note { T = 1.5, Lane = 3 }, new Note { T = 2, Lane = 0 } };
        var seats = new[] { NewSeat(0, Instrument.Guitar, guitarNotes), NewSeat(1, Instrument.Drums, drumNotes) };

        Play(players, seats, new[]
        {
            // Player 1, guitar: both notes, frets then strum.
            Down(Guitar, 0, 0.9), Strum(Guitar, 1.0), Up(Guitar, 0, 1.1),
            Down(Guitar, 1, 1.9), Strum(Guitar, 2.0), Up(Guitar, 1, 2.1),
            // Player 2, drums on the keyboard: hits the first two, misses the kick (hits a pad instead).
            Down(Keyboard, 2, 1.0), Up(Keyboard, 2, 1.05),
            Down(Keyboard, 3, 1.5), Up(Keyboard, 3, 1.55),
            Down(Keyboard, 4, 2.0), Up(Keyboard, 4, 2.05),
        });
        foreach (var s in seats)
        {
            s.Judge.Update(4, 1, new bool[5]);
        }

        Assert.Equal(2, seats[0].Judge.Hits);
        Assert.Equal(0, seats[0].Judge.Misses);
        Assert.Equal(2, seats[1].Judge.Hits);
        Assert.Equal(1, seats[1].Judge.Misses);
        Assert.True(seats[0].Judge.Score > 0);
        Assert.True(seats[1].Judge.Score > 0);
    }

    [Fact]
    public void A_players_frets_never_play_the_other_players_notes()
    {
        var players = new LocalPlayers();
        players.Used(Guitar);
        players.Join(XboxGuitar);
        var notes = new[] { new Note { T = 1, Lane = 2 } };
        var seats = new[] { NewSeat(0, Instrument.Guitar, notes), NewSeat(1, Instrument.Guitar, notes) };

        // Player 2 holds yellow; player 1 strums with nothing held. Merged frets would hit for player 1.
        Play(players, seats, new[] { Down(XboxGuitar, 2, 0.9), Strum(Guitar, 1.0), Strum(XboxGuitar, 1.0) });
        foreach (var s in seats)
        {
            s.Judge.Update(3, 1, new bool[5]);
        }

        Assert.Equal(0, seats[0].Judge.Hits);
        Assert.Equal(1, seats[1].Judge.Hits);
    }

    [Fact]
    public void A_third_device_plays_nobody()
    {
        var players = new LocalPlayers();
        players.Used(Guitar);
        players.Join(Keyboard);
        var notes = new[] { new Note { T = 1, Lane = 0 } };
        var seats = new[] { NewSeat(0, Instrument.Guitar, notes), NewSeat(1, Instrument.Guitar, notes) };
        Play(players, seats, new[] { Down(XboxGuitar, 0, 0.9), Strum(XboxGuitar, 1.0) });
        Assert.Equal(0, seats[0].Judge.Hits);
        Assert.Equal(0, seats[1].Judge.Hits);
    }

    [Fact]
    public void Keyboard_tap_mode_is_per_player()
    {
        var notes = new[] { new Note { T = 1, Lane = 0 } };
        var keys = NewSeat(0, Instrument.Guitar, notes);
        var guitar = NewSeat(1, Instrument.Guitar, notes);
        Assert.Equal(SeatCall.Tap, keys.Apply(Down(Keyboard, 0, 1), 1, new[] { true, false, false, false, false }, keyboardTap: true));
        Assert.Equal(SeatCall.Frets, guitar.Apply(Down(Guitar, 0, 1), 1, new[] { true, false, false, false, false }, keyboardTap: true));
        Assert.Equal(1, keys.Judge.Hits);
        Assert.Equal(0, guitar.Judge.Hits); // a guitar still has to strum
    }
}
