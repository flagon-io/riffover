using Riffover.Charts;
using Riffover.Game;

namespace Riffover.Tests;

/// <summary>Multiplayer: the lobby's seats and who owns them, which device drives which seat, joining and leaving, input kinds, and each seat scored on its own.</summary>
public class LobbyTests
{
    private const int Keyboard = InputDevices.Keyboard;
    private const int Guitar = 0;      // a joypad Godot sees
    private const int Pad2 = 1;        // another joypad
    private const int XboxGuitar = 64; // an Xbox One guitar read through Windows.Gaming.Input
    private const int XboxGuitar2 = 65;

    private static PlayInput Down(int device, int lane, double at) => new(PlayInputKind.FretDown, lane, at, device != Keyboard, device);

    private static PlayInput Up(int device, int lane, double at) => new(PlayInputKind.FretUp, lane, at, device != Keyboard, device);

    private static PlayInput Strum(int device, double at) => new(PlayInputKind.Strum, 1, at, device != Keyboard, device);

    // --- Seats and owners --------------------------------------------------------

    [Fact]
    public void A_new_lobby_is_one_local_seat_and_three_open_ones()
    {
        var lobby = new Lobby();
        Assert.Equal(Lobby.MaxSeats, lobby.Seats.Count);
        Assert.True(lobby.Seats[0].Owner.IsLocal);
        Assert.All(lobby.Seats.Skip(1), s => Assert.True(s.Owner.IsOpen));
        Assert.Equal(1, lobby.Count);
        Assert.False(lobby.Multiplayer);
        Assert.True(lobby.SharedDevices);
        Assert.Equal(0, lobby.AccountSeat);
    }

    [Fact]
    public void One_player_every_device_drives_player_one()
    {
        var lobby = new Lobby();
        Assert.Equal(0, lobby.SeatOf(Keyboard));
        Assert.Equal(0, lobby.SeatOf(Guitar));
        Assert.Equal(0, lobby.SeatOf(XboxGuitar));
    }

    [Fact]
    public void A_second_device_joins_and_each_drives_its_own_seat()
    {
        var lobby = new Lobby();
        lobby.Used(Guitar); // player 1 picked the song on the guitar
        Assert.False(lobby.CanJoin(Guitar));
        Assert.True(lobby.CanJoin(Keyboard));
        Assert.Equal(1, lobby.Join(Keyboard));

        Assert.True(lobby.Multiplayer);
        Assert.Equal(Guitar, lobby.AccountDevice);
        Assert.Equal(0, lobby.SeatOf(Guitar));
        Assert.Equal(1, lobby.SeatOf(Keyboard));
        Assert.Equal(-1, lobby.SeatOf(XboxGuitar)); // a device without a seat isn't anyone's
    }

    [Fact]
    public void Four_devices_fill_four_seats_and_a_fifth_cant_join()
    {
        var lobby = new Lobby();
        lobby.Used(Guitar);
        Assert.Equal(1, lobby.Join(XboxGuitar));
        Assert.Equal(2, lobby.Join(Keyboard));
        Assert.Equal(3, lobby.Join(XboxGuitar2));
        Assert.Equal(4, lobby.Count);
        Assert.False(lobby.CanJoin(Pad2));
        Assert.Equal(-1, lobby.Join(Pad2));
        Assert.Equal(new[] { 0, 1, 2, 3, -1 }, new[] { Guitar, XboxGuitar, Keyboard, XboxGuitar2, Pad2 }.Select(lobby.SeatOf));
    }

    [Fact]
    public void A_leaver_opens_their_seat_and_the_next_joiner_takes_the_lowest_open_one()
    {
        var lobby = new Lobby();
        lobby.Used(Guitar);
        lobby.Join(XboxGuitar);
        lobby.Join(Keyboard);
        lobby.Join(XboxGuitar2);
        Assert.Equal(1, lobby.Leave(XboxGuitar));
        Assert.True(lobby.Seats[1].Owner.IsOpen);
        Assert.Equal(2, lobby.SeatOf(Keyboard)); // the others keep their seats (and colors)
        Assert.Equal(1, lobby.Join(Pad2));
    }

    [Fact]
    public void The_keyboard_can_be_player_one()
    {
        var lobby = new Lobby();
        lobby.Used(Keyboard);
        Assert.Equal(-1, lobby.Join(Keyboard));
        Assert.Equal(1, lobby.Join(XboxGuitar));
        Assert.Equal(0, lobby.SeatOf(Keyboard));
        Assert.Equal(1, lobby.SeatOf(XboxGuitar));
    }

    [Fact]
    public void Player_one_switching_devices_alone_keeps_them_player_one()
    {
        var lobby = new Lobby();
        lobby.Used(Keyboard);
        lobby.Used(Guitar); // put the keyboard down and strummed the guitar
        Assert.False(lobby.CanJoin(Guitar));
        Assert.True(lobby.CanJoin(Keyboard));
    }

    [Fact]
    public void With_joining_off_nobody_joins_and_everything_drives_player_one()
    {
        var lobby = new Lobby { JoiningAllowed = false };
        lobby.Used(Guitar);
        Assert.False(lobby.CanJoin(Keyboard));
        Assert.Equal(-1, lobby.Join(Keyboard));
        Assert.Equal(0, lobby.SeatOf(Keyboard));
        Assert.Equal(0, lobby.SeatOf(Guitar));
    }

    [Fact]
    public void Only_guests_leave_and_when_the_last_goes_every_device_is_player_one_again()
    {
        var lobby = new Lobby();
        lobby.Used(Guitar);
        lobby.Join(Keyboard);
        Assert.Equal(-1, lobby.Leave(Guitar)); // the account seat never leaves
        Assert.True(lobby.Multiplayer);
        Assert.Equal(1, lobby.Leave(Keyboard));
        Assert.False(lobby.Multiplayer);
        Assert.Equal(0, lobby.SeatOf(Keyboard));
        Assert.True(lobby.CanJoin(Keyboard)); // and can join again
    }

    [Fact]
    public void Seats_are_fixed_while_several_play()
    {
        var lobby = new Lobby();
        lobby.Used(Guitar);
        lobby.Join(Keyboard);
        lobby.Used(Keyboard); // menus: anyone may move the cursor; seats don't change
        Assert.Equal(0, lobby.SeatOf(Guitar));
        Assert.Equal(1, lobby.SeatOf(Keyboard));
    }

    [Fact]
    public void Reset_drops_every_guest_and_keeps_player_one_on_their_device()
    {
        var lobby = new Lobby();
        lobby.Used(Guitar);
        lobby.Join(Keyboard);
        lobby.Join(XboxGuitar);
        lobby.SeatRemote(3, "peer-7", "Sam");
        lobby.Reset();
        Assert.Equal(1, lobby.Count);
        Assert.Equal(Guitar, lobby.AccountDevice);
        Assert.Equal(0, lobby.SeatOf(XboxGuitar));
    }

    [Fact]
    public void Everyone_ready_means_every_taken_seat()
    {
        var lobby = new Lobby();
        lobby.Used(Guitar);
        lobby.Join(Keyboard);
        lobby.Join(XboxGuitar);
        lobby.Seats[0].Ready = lobby.Seats[1].Ready = true;
        Assert.False(lobby.AllReady);
        lobby.Seats[2].Ready = true;
        Assert.True(lobby.AllReady); // the open seat doesn't hold anyone up
    }

    // --- Remote seats -----------------------------------------------------------

    [Fact]
    public void A_remote_seat_takes_no_input_from_this_pc()
    {
        var lobby = new Lobby();
        Assert.True(lobby.SeatRemote(1, "peer-1", "Alex"));
        Assert.Equal(new SeatOwner(SeatOwnerKind.Remote, 0, "peer-1", "Alex"), lobby.Seats[1].Owner);
        Assert.True(lobby.Multiplayer);
        Assert.True(lobby.SharedDevices); // still one player here: every device drives player 1
        Assert.Equal(0, lobby.SeatOf(Guitar));
        Assert.Equal(0, lobby.SeatOf(Keyboard));
        Assert.False(lobby.SeatRemote(1, "peer-2", "Kim")); // taken
        Assert.Equal(2, lobby.Join(Guitar)); // a local joiner skips it
    }

    [Fact]
    public void A_remote_seat_can_never_be_the_account_seat_or_upload()
    {
        var lobby = new Lobby();
        lobby.SeatRemote(1, "peer-1", "Alex");
        Assert.False(lobby.SetAccountSeat(1));
        Assert.Equal(0, lobby.AccountSeat);
        var rules = new RunRules();
        Assert.True(rules.Uploads(lobby, 0));
        Assert.False(rules.Uploads(lobby, 1));
        Assert.False(rules.SavesBest(lobby, 1, finished: true)); // their PC keeps their score
    }

    [Fact]
    public void Releasing_a_remote_seat_opens_it()
    {
        var lobby = new Lobby();
        lobby.SeatRemote(2, "peer-1", "Alex");
        lobby.Release(2);
        Assert.True(lobby.Seats[2].Owner.IsOpen);
        lobby.Release(0); // the account seat stays
        Assert.True(lobby.Seats[0].Owner.IsLocal);
    }

    [Fact]
    public void A_remote_seat_reads_its_state_from_the_feed_that_its_own_pc_publishes()
    {
        // Two PCs: on A, Alex is player 1 (local) and Sam player 2 (remote). Sam's PC (B) judges Sam and publishes.
        var wire = new InMemorySeatFeed();
        var a = new Lobby();
        a.SeatRemote(1, "sam", "Sam");
        var notes = new[] { new Note { T = 1, Lane = 0 }, new Note { T = 2, Lane = 1 }, new Note { T = 3, Lane = 2 } };
        var samOnB = NewSeat(a.Seats[1], Instrument.Drums, notes); // B judges Sam's seat
        samOnB.Judge.Tap(1, 0);
        samOnB.Judge.Update(2.5, 1, new bool[5]); // the second note goes by
        a.Seats[1].Ready = true;

        Assert.False(wire.TryLatest(1, out _)); // nothing heard yet: A shows an empty seat, and doesn't wait
        wire.Publish(samOnB.Snapshot(seq: 1));
        Assert.True(wire.TryLatest(1, out var heard));
        ISeatState state = heard;
        Assert.Equal(1, state.Index);
        Assert.Equal(Instrument.Drums, state.Part.Instrument);
        Assert.True(state.Ready);
        Assert.True(state.Score > 0);
        Assert.Equal(1, state.Hits);
        Assert.Equal(1, state.Misses);
        Assert.Equal(NoteMark.Hit, state.Mark(0));
        Assert.Equal(NoteMark.Missed, state.Mark(1));
        Assert.Equal(NoteMark.Pending, state.Mark(2));
        Assert.Equal(NoteMark.Pending, state.Mark(99));
    }

    [Fact]
    public void The_feed_keeps_the_newest_snapshot_per_seat()
    {
        var feed = new InMemorySeatFeed();
        var part = new Part(Instrument.Guitar, Difficulty.Hard);
        feed.Publish(SeatSnapshot.Empty(2, part) with { Seq = 5, Score = 500 });
        feed.Publish(SeatSnapshot.Empty(2, part) with { Seq = 4, Score = 400 }); // late
        feed.Publish(SeatSnapshot.Empty(3, part) with { Seq = 1, Score = 10 });
        Assert.True(feed.TryLatest(2, out var two));
        Assert.Equal(500, two.Score);
        Assert.True(feed.TryLatest(3, out var three));
        Assert.Equal(10, three.Score);
        feed.Forget(2);
        Assert.False(feed.TryLatest(2, out _));
    }

    [Fact]
    public void A_local_seat_and_its_snapshot_show_the_same_state()
    {
        var lobby = new Lobby();
        var notes = new[] { new Note { T = 1, Lane = 0 }, new Note { T = 2, Lane = 0 } };
        var seat = NewSeat(lobby.Seats[0], Instrument.Guitar, notes);
        seat.Judge.Strum(1, new[] { true, false, false, false, false });
        var snap = seat.Snapshot(1);
        Assert.Equal(seat.Score, snap.Score);
        Assert.Equal(seat.Streak, snap.Streak);
        Assert.Equal(seat.AccuracyPct, snap.AccuracyPct);
        Assert.Equal(((ISeatState)seat).Health, snap.Health);
        Assert.Equal(seat.Mark(0), snap.Mark(0));
        Assert.Equal(NoteMark.Hit, snap.Mark(0));
    }

    // --- Input kinds ------------------------------------------------------------

    [Fact]
    public void Each_instrument_says_what_it_is_played_with()
    {
        Assert.Equal(PartInput.Frets, Instruments.Info(Instrument.Guitar).Input);
        Assert.Equal(PartInput.Frets, Instruments.Info(Instrument.Bass).Input);
        Assert.Equal(PartInput.Frets, Instruments.Info(Instrument.Rhythm).Input);
        Assert.Equal(PartInput.Frets, Instruments.Info(Instrument.Keys).Input);
        Assert.Equal(PartInput.Pads, Instruments.Info(Instrument.Drums).Input);
        Assert.Equal(PartInput.Voice, Instruments.Info(Instrument.Vocals).Input);
    }

    [Fact]
    public void Each_device_says_what_it_can_drive()
    {
        Assert.Equal(PartInputs.Frets | PartInputs.Pads, InputDevices.Drives(Keyboard));
        Assert.False(InputDevices.Drives(Keyboard).CanDrive(PartInput.Voice));
        Assert.Equal(PartInputs.Frets, InputDevices.Drives(XboxGuitar));
        Assert.Equal(PartInputs.Frets, InputDevices.Drives(Guitar, "Guitar Hero X-plorer"));
        Assert.Equal(PartInputs.Pads, InputDevices.Drives(Guitar, "Rock Band Drum Kit"));
        Assert.Equal(PartInputs.Frets | PartInputs.Pads, InputDevices.Drives(Guitar, "XInput Gamepad"));
        Assert.Equal(PartInputs.Voice, InputDevices.Drives(InputDevices.FirstMicrophone));
    }

    private static PartInputs Drives(int device) => InputDevices.Drives(device, device == Pad2 ? "Drum Kit" : device == Guitar ? "Guitar" : "");

    [Fact]
    public void Alone_a_player_can_pick_any_part_on_any_device_and_vocals_once_there_is_a_voice()
    {
        foreach (var device in new[] { Keyboard, XboxGuitar, Guitar, Pad2 })
        {
            var lobby = new Lobby();
            lobby.Used(device);
            var connected = new[] { XboxGuitar, Guitar, Pad2 };
            foreach (var instrument in new[] { Instrument.Guitar, Instrument.Bass, Instrument.Rhythm, Instrument.Keys, Instrument.Drums })
            {
                Assert.True(lobby.CanPlay(0, instrument, connected, Drives), $"{instrument} on device {device}");
            }

            Assert.False(lobby.CanPlay(0, Instrument.Vocals, connected, Drives)); // no microphone, no virtual singer
            lobby.VoiceAvailable = true;
            Assert.True(lobby.CanPlay(0, Instrument.Vocals, connected, Drives));
            Assert.False(lobby.Suits(0, Instrument.Vocals, connected, Drives)); // a voice isn't the seat's device: never where it starts
        }
    }

    [Fact]
    public void Alone_on_a_drum_kit_with_no_keyboard_part_left_bass_is_still_open()
    {
        var lobby = new Lobby();
        lobby.Used(Pad2); // a drum kit
        Assert.True(lobby.CanPlay(0, Instrument.Bass, new[] { Pad2 }, Drives));
        Assert.True(lobby.CanPlay(0, Instrument.Guitar, Array.Empty<int>(), d => PartInputs.Pads));
    }

    [Fact]
    public void In_a_band_every_seat_may_pick_any_part_and_its_device_only_decides_what_it_starts_on()
    {
        var lobby = new Lobby();
        lobby.Used(XboxGuitar);
        lobby.Join(Keyboard);
        lobby.Join(Pad2); // a drum kit
        var connected = new[] { XboxGuitar, Pad2 };
        Assert.True(lobby.CanPlay(0, Instrument.Drums, connected, Drives)); // frets tap drums
        Assert.True(lobby.CanPlay(2, Instrument.Bass, connected, Drives));  // pads play five lanes
        Assert.False(lobby.CanPlay(1, Instrument.Vocals, connected, Drives));

        Assert.True(lobby.Suits(0, Instrument.Bass, connected, Drives));
        Assert.False(lobby.Suits(0, Instrument.Drums, connected, Drives));
        Assert.True(lobby.Suits(1, Instrument.Guitar, connected, Drives)); // the keyboard suits both
        Assert.True(lobby.Suits(1, Instrument.Drums, connected, Drives));
        Assert.True(lobby.Suits(2, Instrument.Drums, connected, Drives));
        Assert.False(lobby.Suits(2, Instrument.Guitar, connected, Drives));
    }

    [Fact]
    public void A_microphone_seat_can_sing()
    {
        var lobby = new Lobby();
        lobby.Used(XboxGuitar);
        var mic = InputDevices.FirstMicrophone;
        lobby.Join(mic);
        Assert.True(lobby.DrivesFor(1, new[] { XboxGuitar, mic }, d => InputDevices.Drives(d)).CanDrive(PartInput.Voice));
        Assert.True(lobby.CanPlay(1, Instrument.Vocals, new[] { XboxGuitar, mic }, d => InputDevices.Drives(d)));
        Assert.True(lobby.Suits(1, Instrument.Vocals, new[] { XboxGuitar, mic }, d => InputDevices.Drives(d)));
    }

    [Fact]
    public void Bass_is_always_offered_and_rhythm_and_keys_only_when_the_chart_has_them()
    {
        var offered = Instruments.OfferedFor(null).Select(i => i.Instrument).ToList();
        Assert.Contains(Instrument.Bass, offered);
        Assert.DoesNotContain(Instrument.Rhythm, offered);
        Assert.DoesNotContain(Instrument.Keys, offered);
    }

    // --- Routing and scoring ---------------------------------------------------------

    [Fact]
    public void Frets_are_held_per_seat_not_merged()
    {
        var lobby = new Lobby();
        lobby.Used(Guitar);
        lobby.Join(XboxGuitar);
        lobby.Join(Keyboard);
        var held = new Dictionary<int, bool[]>();
        Assert.Equal(0, lobby.Route(Down(Guitar, 0, 1), held, out var p1));
        Assert.Equal(1, lobby.Route(Down(XboxGuitar, 3, 1), held, out var p2));
        Assert.Equal(2, lobby.Route(Down(Keyboard, 4, 1), held, out var p3));
        Assert.Equal(new[] { true, false, false, false, false }, p1);
        Assert.Equal(new[] { false, false, false, true, false }, p2);
        Assert.Equal(new[] { false, false, false, false, true }, p3);
        Assert.Equal(new[] { true, false, false, false, false }, lobby.HeldFor(0, held));
    }

    [Fact]
    public void With_one_player_frets_from_every_device_combine()
    {
        var lobby = new Lobby();
        var held = new Dictionary<int, bool[]>();
        lobby.Route(Down(Guitar, 0, 1), held, out _);
        lobby.Route(Down(Keyboard, 2, 1), held, out var both);
        Assert.Equal(new[] { true, false, true, false, false }, both);
    }

    /// <summary>Plays inputs through the router into the seats, the way Main does each frame.</summary>
    private static void Play(Lobby lobby, Seat[] seats, IEnumerable<PlayInput> inputs, bool keyboardTap = false)
    {
        var held = new Dictionary<int, bool[]>();
        foreach (var input in inputs.OrderBy(i => i.LocalTime))
        {
            var seat = lobby.Route(input, held, out var frets);
            if (seat >= 0 && seat < seats.Length)
            {
                seats[seat].Apply(input, input.LocalTime, frets, keyboardTap);
            }
        }
    }

    private static Seat NewSeat(LobbySeat lobbySeat, Instrument instrument, IEnumerable<Note> notes, Difficulty difficulty = Difficulty.Expert)
    {
        lobbySeat.Part = new Part(instrument, difficulty);
        var seat = new Seat(lobbySeat);
        seat.Judge.Load(notes, playableFrom: 0, _ => 0.5, hopos: instrument != Instrument.Drums);
        seat.Health.Reset(difficulty);
        return seat;
    }

    [Fact]
    public void A_seat_and_its_lobby_seat_share_one_part()
    {
        var lobby = new Lobby();
        var seat = new Seat(lobby.Seats[2]);
        lobby.Seats[2].Part = new Part(Instrument.Drums, Difficulty.Hard);
        Assert.Equal(new Part(Instrument.Drums, Difficulty.Hard), seat.Part);
        Assert.True(seat.OnDrums);
        Assert.Equal(2, seat.Index);
    }

    [Fact]
    public void Each_player_is_scored_on_their_own_part()
    {
        var lobby = new Lobby();
        lobby.Used(Guitar);
        lobby.Join(Keyboard);
        var guitarNotes = new[] { new Note { T = 1, Lane = 0 }, new Note { T = 2, Lane = 1 } };
        var drumNotes = new[] { new Note { T = 1, Lane = 2 }, new Note { T = 1.5, Lane = 3 }, new Note { T = 2, Lane = 0 } };
        var seats = new[] { NewSeat(lobby.Seats[0], Instrument.Guitar, guitarNotes), NewSeat(lobby.Seats[1], Instrument.Drums, drumNotes) };

        Play(lobby, seats, new[]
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
    public void Four_players_each_hit_only_their_own_notes()
    {
        var lobby = new Lobby();
        lobby.Used(Guitar);
        lobby.Join(XboxGuitar);
        lobby.Join(Keyboard);
        lobby.Join(XboxGuitar2);
        var notes = new[] { new Note { T = 1, Lane = 0 }, new Note { T = 2, Lane = 1 } };
        var seats = lobby.Seats.Select(s => NewSeat(s, Instrument.Guitar, notes)).ToArray();

        // Player 1 plays both, player 2 only the first, player 3 nothing, player 4 only the second.
        Play(lobby, seats, new[]
        {
            Down(Guitar, 0, 0.9), Strum(Guitar, 1.0), Up(Guitar, 0, 1.1), Down(Guitar, 1, 1.9), Strum(Guitar, 2.0),
            Down(XboxGuitar, 0, 0.9), Strum(XboxGuitar, 1.0),
            Down(XboxGuitar2, 1, 1.9), Strum(XboxGuitar2, 2.0),
        });
        foreach (var s in seats)
        {
            s.Judge.Update(4, 1, new bool[5]);
        }

        Assert.Equal(new[] { 2, 1, 0, 1 }, seats.Select(s => s.Judge.Hits));
        Assert.Equal(new[] { 0, 1, 2, 1 }, seats.Select(s => s.Judge.Misses));
    }

    [Fact]
    public void A_players_frets_never_play_another_players_notes()
    {
        var lobby = new Lobby();
        lobby.Used(Guitar);
        lobby.Join(XboxGuitar);
        var notes = new[] { new Note { T = 1, Lane = 2 } };
        var seats = new[] { NewSeat(lobby.Seats[0], Instrument.Guitar, notes), NewSeat(lobby.Seats[1], Instrument.Guitar, notes) };

        // Player 2 holds yellow; player 1 strums with nothing held. Merged frets would hit for player 1.
        Play(lobby, seats, new[] { Down(XboxGuitar, 2, 0.9), Strum(Guitar, 1.0), Strum(XboxGuitar, 1.0) });
        foreach (var s in seats)
        {
            s.Judge.Update(3, 1, new bool[5]);
        }

        Assert.Equal(0, seats[0].Judge.Hits);
        Assert.Equal(1, seats[1].Judge.Hits);
    }

    [Fact]
    public void A_device_without_a_seat_plays_nobody()
    {
        var lobby = new Lobby();
        lobby.Used(Guitar);
        lobby.Join(Keyboard);
        var notes = new[] { new Note { T = 1, Lane = 0 } };
        var seats = new[] { NewSeat(lobby.Seats[0], Instrument.Guitar, notes), NewSeat(lobby.Seats[1], Instrument.Guitar, notes) };
        Play(lobby, seats, new[] { Down(XboxGuitar, 0, 0.9), Strum(XboxGuitar, 1.0) });
        Assert.Equal(0, seats[0].Judge.Hits);
        Assert.Equal(0, seats[1].Judge.Hits);
    }

    [Fact]
    public void Keyboard_tap_mode_is_per_player()
    {
        var lobby = new Lobby();
        var notes = new[] { new Note { T = 1, Lane = 0 } };
        var keys = NewSeat(lobby.Seats[0], Instrument.Guitar, notes);
        var guitar = NewSeat(lobby.Seats[1], Instrument.Guitar, notes);
        Assert.Equal(SeatCall.Tap, keys.Apply(Down(Keyboard, 0, 1), 1, new[] { true, false, false, false, false }, keyboardTap: true));
        Assert.Equal(SeatCall.Frets, guitar.Apply(Down(Guitar, 0, 1), 1, new[] { true, false, false, false, false }, keyboardTap: true));
        Assert.Equal(1, keys.Judge.Hits);
        Assert.Equal(0, guitar.Judge.Hits); // a guitar still has to strum
    }
}
