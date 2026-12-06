using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

public class DrumPadsTests
{
    private const int Kit = InputDevices.FirstMidi;

    [Theory]
    [InlineData(35, DrumPads.Kick)]
    [InlineData(36, DrumPads.Kick)]
    [InlineData(37, DrumPads.Red)]
    [InlineData(38, DrumPads.Red)]
    [InlineData(40, DrumPads.Red)]
    [InlineData(42, DrumPads.Yellow)]
    [InlineData(44, DrumPads.Yellow)]
    [InlineData(46, DrumPads.Yellow)]
    [InlineData(48, DrumPads.Yellow)]
    [InlineData(50, DrumPads.Yellow)]
    [InlineData(51, DrumPads.Blue)]
    [InlineData(53, DrumPads.Blue)]
    [InlineData(59, DrumPads.Blue)]
    [InlineData(45, DrumPads.Blue)]
    [InlineData(47, DrumPads.Blue)]
    [InlineData(49, DrumPads.Green)]
    [InlineData(57, DrumPads.Green)]
    [InlineData(52, DrumPads.Green)]
    [InlineData(55, DrumPads.Green)]
    [InlineData(41, DrumPads.Green)]
    [InlineData(43, DrumPads.Green)]
    public void General_MIDI_drum_notes_play_their_lanes(int note, int lane) => Assert.Equal(lane, DrumPads.GmLane(note));

    [Theory]
    [InlineData(0)]
    [InlineData(34)]
    [InlineData(39)] // hand clap
    [InlineData(54)] // tambourine
    [InlineData(60)]
    [InlineData(127)]
    public void Other_notes_are_ignored(int note) => Assert.Equal(-1, DrumPads.GmLane(note));

    [Fact]
    public void The_table_covers_every_lane_and_nothing_else()
    {
        Assert.Equal(21, DrumPads.GmMap.Count);
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, DrumPads.GmMap.Values.Distinct().OrderBy(l => l));
    }

    [Fact]
    public void A_kits_own_mapping_comes_first_and_can_ignore_a_note()
    {
        var kit = new Dictionary<int, int> { [60] = DrumPads.Blue, [38] = DrumPads.Green, [42] = -1 };
        Assert.Equal(DrumPads.Blue, DrumPads.LaneOf(60, kit));
        Assert.Equal(DrumPads.Green, DrumPads.LaneOf(38, kit));
        Assert.Equal(-1, DrumPads.LaneOf(42, kit));
        Assert.Equal(DrumPads.Kick, DrumPads.LaneOf(36, kit)); // unmapped: General MIDI
        Assert.Equal(DrumPads.Kick, DrumPads.LaneOf(36, null));
    }

    [Fact]
    public void A_pad_takes_one_hit_per_25_ms()
    {
        var d = new DrumPads.Debounce();
        Assert.True(d.Accept(Kit, DrumPads.Red, 1.000));
        Assert.False(d.Accept(Kit, DrumPads.Red, 1.010)); // the same hit chattering
        Assert.False(d.Accept(Kit, DrumPads.Red, 1.024));
        Assert.True(d.Accept(Kit, DrumPads.Red, 1.026)); // 26 ms after the first: a new hit
        Assert.True(d.Accept(Kit, DrumPads.Yellow, 1.027)); // other pads aren't held back
        Assert.True(d.Accept(Kit + 1, DrumPads.Red, 1.027)); // nor other kits
    }

    [Fact]
    public void A_fast_roll_still_counts_every_hit()
    {
        var d = new DrumPads.Debounce();
        var hits = Enumerable.Range(0, 16).Count(i => d.Accept(Kit, DrumPads.Red, i * 0.040)); // 16ths at 375 bpm
        Assert.Equal(16, hits);
    }

    [Fact]
    public void Hitting_each_pad_maps_its_note_and_skipping_keeps_the_default()
    {
        var w = new DrumPads.PadWizard();
        Assert.Equal("Hit the KICK PEDAL", w.Prompt);
        Assert.Equal(DrumPads.Kick, w.Lane);
        Assert.True(w.Hit(24));   // kick
        Assert.False(w.Hit(24));  // the pedal again: ignored, still on the snare
        Assert.True(w.Hit(26));   // snare
        Assert.True(w.Hit(30));   // hi-hat
        w.Skip();                 // no high tom
        Assert.Equal(DrumPads.Blue, w.Lane);
        Assert.True(w.Hit(33));   // ride
        Assert.True(w.Hit(31));   // mid tom
        Assert.True(w.Hit(28));   // crash
        Assert.False(w.Done);
        Assert.True(w.Hit(29));   // floor tom
        Assert.True(w.Done);
        Assert.False(w.Hit(40));
        Assert.Equal(new Dictionary<int, int> { [24] = 0, [26] = 1, [30] = 2, [33] = 3, [31] = 3, [28] = 4, [29] = 4 }, w.Map);
        Assert.Equal(DrumPads.Kick, DrumPads.LaneOf(24, w.Map));
        Assert.Equal(DrumPads.Yellow, DrumPads.LaneOf(48, w.Map)); // the skipped high tom plays as General MIDI says
    }

    [Theory]
    [InlineData("XInput DrumKit", true)]
    [InlineData("Rock Band Drum Kit", true)]
    [InlineData("Guitar Hero World Tour Drums", true)]
    [InlineData("XInput Guitar", false)]
    [InlineData("Xbox 360 Controller", false)]
    [InlineData("", false)]
    public void Drum_controllers_are_told_apart_by_name(string name, bool drums) => Assert.Equal(drums, DrumPads.LooksLikeDrums(name));

    [Fact]
    public void Midi_kits_and_drum_controllers_drive_pads_only()
    {
        Assert.Equal(PartInputs.Pads, InputDevices.Drives(InputDevices.FirstMidi));
        Assert.Equal(PartInputs.Pads, InputDevices.Drives(InputDevices.FirstMicrophone - 1));
        Assert.Equal(PartInputs.Pads, InputDevices.Drives(0, "XInput DrumKit"));
        Assert.Equal(PartInputs.Voice, InputDevices.Drives(InputDevices.FirstMicrophone));
        Assert.Equal(PartInputs.Frets, InputDevices.Drives(InputDevices.FirstXboxOne));
        Assert.True(InputDevices.IsMidi(InputDevices.FirstMidi + 3));
        Assert.False(InputDevices.IsMidi(InputDevices.FirstXboxOne));
    }

    [Fact]
    public void A_kit_joins_as_its_own_player_and_starts_on_drums_but_may_pick_anything()
    {
        var lobby = new Lobby();
        lobby.Used(InputDevices.FirstXboxOne);
        var seat = lobby.Join(Kit);
        Assert.Equal(1, seat);
        var connected = new[] { InputDevices.FirstXboxOne, Kit };
        Func<int, PartInputs> drives = d => InputDevices.Drives(d);
        Assert.True(lobby.Suits(seat, Instrument.Drums, connected, drives));
        Assert.False(lobby.Suits(seat, Instrument.Guitar, connected, drives));
        Assert.True(lobby.CanPlay(seat, Instrument.Bass, connected, drives));
        Assert.Equal(1, lobby.SeatOf(Kit));
    }

    [Fact]
    public void Pads_tap_a_five_lane_part()
    {
        var lobby = new Lobby();
        lobby.Seats[0].Part = new Part(Instrument.Guitar, Difficulty.Expert);
        var seat = new Seat(lobby.Seats[0]);
        seat.Judge.Load(new[] { new Note { T = 1, Lane = 2 } }, playableFrom: 0, _ => 0.5, hopos: true);
        seat.Health.Reset(Difficulty.Expert);
        var hit = new PlayInput(PlayInputKind.FretDown, 2, 1, FromGuitar: true, Kit, Pads: true);
        Assert.Equal(SeatCall.Tap, seat.Apply(hit, 1, new[] { false, false, true, false, false }, keyboardTap: false));
        Assert.Equal(1, seat.Judge.Hits);
    }
}
