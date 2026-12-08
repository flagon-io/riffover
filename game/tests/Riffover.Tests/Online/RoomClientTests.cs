using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;

namespace Riffover.Tests.Online;

/// <summary>Rooms over the in-memory relay: joining, seats, the song pick, the shared clock, snapshots, charts, leaving.</summary>
public class RoomClientTests
{
    private double _t = 1_000;

    private readonly LoopbackRelay _relay;

    public RoomClientTests() => _relay = new LoopbackRelay(() => _t + 1_700_000_000_000, seed: 7);

    // Every PC's monotonic clock reads differently; the relay's clock is what they share.
    private RoomClient Pc(string name, double clockOffset, string? code = null) =>
        new(_relay.Connect(), () => _t + clockOffset, name, null, "test", code);

    private static List<RoomEvent> Drain(RoomClient c)
    {
        c.Poll();
        var events = new List<RoomEvent>();
        while (c.TryEvent(out var e))
        {
            events.Add(e);
        }

        return events;
    }

    private (RoomClient Host, RoomClient Guest) Room()
    {
        var host = Pc("Chase", 500);
        Drain(host);
        var guest = Pc("Sam", 9_000_000, RoomClient.Pretty(host.Code));
        Drain(guest);
        Drain(host);
        return (host, guest);
    }

    /// <summary>Lets the clocks settle: a few ping rounds with time moving on.</summary>
    private void Settle(params RoomClient[] pcs)
    {
        for (var i = 0; i < 20; i++)
        {
            _t += 200;
            foreach (var pc in pcs)
            {
                Drain(pc);
            }
        }
    }

    /// <summary>A room where the guest's connection is in hand, so a test can close it without a goodbye, as a crash does.</summary>
    private (RoomClient Host, RoomClient Guest, IRoomTransport GuestLine) RoomWithLine()
    {
        var host = Pc("Chase", 500);
        Drain(host);
        var line = _relay.Connect();
        var guest = new RoomClient(line, () => _t + 9_000_000, "Sam", null, "test", host.Code);
        Drain(guest);
        Drain(host);
        return (host, guest, line);
    }

    [Fact]
    public void A_guest_whose_game_closes_keeps_its_place_and_comes_back_into_the_song()
    {
        var (host, guest, line) = RoomWithLine();
        Settle(host, guest);
        var token = guest.RejoinToken;
        Assert.NotEqual("", token);
        host.PickSong(new RoomSong("x", "Metal Madness", "Sectoid", "abc"));
        var zeroOnHost = host.StartIn("x", 3000);
        Settle(host, guest); // four seconds in: the song's playing

        line.Close(); // the game crashed: no goodbye
        Drain(host);
        Assert.True(host.Pcs.Single(p => p.Id == 2).Away);

        var back = new RoomClient(_relay.Connect(), () => _t + 7_000_000, "Sam", null, "test", host.Code, token);
        var heard = new List<RoomEvent>();
        heard.AddRange(Drain(back));
        Drain(host);
        heard.AddRange(Drain(back));
        Assert.Equal(2, back.You);
        Assert.False(host.Pcs.Single(p => p.Id == 2).Away);
        Assert.Contains(heard, e => e is RoomSongPicked { Song.Key: "x" });

        // Once its clock has settled, song time 0 lands where the host's did, on the new game's clock.
        var catchUp = heard.OfType<RoomCatchUp>().Single();
        Settle(host, back);
        Assert.Equal(-1, catchUp.PausedAtSec);
        Assert.InRange(back.Clock.ToLocal(catchUp.ZeroRelayMs) - 7_000_000 - (zeroOnHost - 500), -5, 5);
    }

    [Fact]
    public void A_guest_that_missed_the_start_asks_and_is_told_where_the_song_is()
    {
        var (host, guest, _) = RoomWithLine();
        Settle(host, guest);
        host.PickSong(new RoomSong("x", "Metal Madness", "Sectoid", "abc"));
        host.StartIn("x", 1000);
        Settle(host, guest);
        Drain(guest);

        guest.RequestCatchUp();
        Drain(host);
        var told = Drain(guest).OfType<RoomCatchUp>().Single();
        Assert.Equal("x", told.Key);
        Assert.Equal(-1, told.PausedAtSec);

        host.EndRun(); // results: the song's over
        guest.RequestCatchUp();
        Drain(host);
        Assert.Equal("", Drain(guest).OfType<RoomCatchUp>().Single().Key);
    }

    [Fact]
    public void A_paused_room_tells_the_PC_that_comes_back_where_it_stopped()
    {
        var (host, guest, line) = RoomWithLine();
        Settle(host, guest);
        host.PickSong(new RoomSong("x", "Metal Madness", "Sectoid", "abc"));
        host.StartIn("x", 1000);
        Settle(host, guest);
        guest.Pause(3.25);
        Drain(guest);
        Drain(host);

        var token = guest.RejoinToken;
        line.Close();
        Drain(host);
        var back = new RoomClient(_relay.Connect(), () => _t, "Sam", null, "test", host.Code, token);
        Drain(back);
        Drain(host);
        Assert.Equal(3.25, Drain(back).OfType<RoomCatchUp>().Single().PausedAtSec);
    }

    [Fact]
    public void The_hosts_game_closing_keeps_the_room_open_until_it_comes_back()
    {
        var host = Pc("Chase", 500);
        var hostLine = _relay.Connect();
        host = new RoomClient(hostLine, () => _t + 500, "Chase", null, "test", null);
        Drain(host);
        var guest = Pc("Sam", 9_000_000, host.Code);
        Drain(guest);
        Drain(host);
        var token = host.RejoinToken;

        hostLine.Close();
        Drain(guest);
        Assert.False(guest.Closed);
        Assert.True(guest.Pcs.Single(p => p.Id == 1).Away);

        var back = new RoomClient(_relay.Connect(), () => _t, "Chase", null, "test", host.Code, token);
        Drain(back);
        Drain(guest);
        Assert.True(back.IsHost);
        Assert.False(guest.Pcs.Single(p => p.Id == 1).Away);
    }

    [Fact]
    public void A_place_is_kept_only_so_long()
    {
        var (host, guest, line) = RoomWithLine();
        line.Close();
        Drain(host);
        Assert.Equal(2, host.Pcs.Count);

        _t += LoopbackRelay.AwayMs + 1;
        Drain(host); // the host's ping is the relay's chance to notice
        Drain(host); // and the room it sends back arrives on the next poll
        Assert.Single(host.Pcs);
    }

    [Fact]
    public void A_goodbye_leaves_for_good()
    {
        var (host, guest) = Room();
        guest.Leave();
        Drain(host);
        Assert.Single(host.Pcs);
    }

    [Fact]
    public void Each_PC_sees_what_the_others_are_up_to_and_a_late_joiner_hears_it_too()
    {
        var (host, guest) = Room();
        host.SetDoing("CHOOSING A SONG", "Metal Madness · Sectoid", "u:chase");
        Drain(host);
        Drain(guest);
        Assert.Equal(new RoomDoing("CHOOSING A SONG", "Metal Madness · Sectoid", "u:chase"), guest.DoingOf(host.You));

        // Changes go out at most four times a second, the latest winning.
        host.SetDoing("CHOOSING A SONG", "Song A", "u:chase");
        Drain(host);
        host.SetDoing("CHOOSING A SONG", "Song B", "u:chase");
        Drain(host);
        Drain(guest);
        Assert.Equal("Metal Madness · Sectoid", guest.DoingOf(host.You).Detail);
        _t += 300;
        Drain(host);
        Drain(guest);
        Assert.Equal("Song B", guest.DoingOf(host.You).Detail);

        var late = Pc("Alex", 0, host.Code);
        Drain(late);
        _t += 300;
        Drain(host);
        Drain(late);
        Assert.Equal("Song B", late.DoingOf(host.You).Detail);
    }

    [Fact]
    public void A_guest_joins_the_hosts_room_by_its_code()
    {
        var (host, guest) = Room();

        Assert.Matches("^[2-9A-HJKMNP-Z]{6}$", host.Code);
        Assert.Equal(host.Code, guest.Code);
        Assert.True(host.IsHost);
        Assert.False(guest.IsHost);
        Assert.Equal(new[] { "Chase", "Sam" }, guest.Pcs.Select(p => p.Name));
        Assert.Equal((1, 2), (host.You, guest.You));
    }

    [Fact]
    public void A_wrong_code_or_a_full_room_says_so()
    {
        var lost = Pc("Lost", 0, "ZZZ-ZZZ");
        Assert.Contains(Drain(lost), e => e is RoomClosed { Code: "not-found" });

        var (host, _) = Room();
        for (var i = 2; i < LoopbackRelay.MaxPcs; i++)
        {
            Assert.DoesNotContain(Drain(Pc($"PC {i}", 0, host.Code)), e => e is RoomClosed);
        }

        var extra = Pc("One too many", 0, host.Code);
        Assert.Contains(Drain(extra), e => e is RoomClosed { Code: "full" });
    }

    [Fact]
    public void Only_a_signed_in_player_opens_a_room_but_a_guest_can_join_it()
    {
        var relay = new LoopbackRelay(() => _t, seed: 3) { RequireAccountToOpen = true };
        var guestHost = new RoomClient(relay.Connect(), () => _t, "Guest", null, "test", null);
        Assert.Contains(Drain(guestHost), e => e is RoomClosed { Code: "sign-in" });

        var host = new RoomClient(relay.Connect(), () => _t, "Chase", "rva_token", "test", null);
        Drain(host);
        var guest = new RoomClient(relay.Connect(), () => _t, "Sam", null, "test", host.Code);
        Drain(guest);
        Assert.True(guest.InRoom);
    }

    [Fact]
    public void Seats_and_the_song_pick_reach_the_other_pc_and_answers_come_back()
    {
        var (host, guest) = Room();
        guest.SendSeats(new[] { new RoomSeat(1, new Part(Instrument.Drums, Difficulty.Hard), true, "Sam") });
        Assert.Contains(Drain(host), e => e is RoomSeatsChanged { Pc: 2 });
        Assert.Equal(Instrument.Drums, host.SeatsOf(2).Single().Part.Instrument);

        host.PickSong(new RoomSong("bug-eyes", "Bug Eyes", "Dredg", "abc"));
        var picked = Drain(guest).OfType<RoomSongPicked>().Single();
        Assert.Equal("abc", picked.Song.Chart);
        Assert.False(host.EveryoneHas);

        guest.Answer("bug-eyes", RoomHave.Have);
        Assert.Contains(Drain(host), e => e is RoomHaveChanged { Pc: 2, Answer: RoomHave.Have });
        Assert.True(host.EveryoneHas);
    }

    [Fact]
    public void A_pc_that_joins_late_hears_the_seats_and_the_pick_sent_before_it_came()
    {
        var host = Pc("Chase", 500);
        Drain(host);
        host.SendSeats(new[] { new RoomSeat(0, new Part(Instrument.Guitar, Difficulty.Hard), false, "") });
        host.PickSong(new RoomSong("bug-eyes", "Bug Eyes", "Dredg", "abc"));

        var guest = Pc("Sam", 0, host.Code);
        Drain(guest);
        Drain(host); // the host hears the guest arrive and fills them in
        var events = Drain(guest);

        Assert.Equal(Instrument.Guitar, guest.SeatsOf(host.You).Single().Part.Instrument);
        Assert.Equal("bug-eyes", events.OfType<RoomSongPicked>().Single().Song.Key);
    }

    [Fact]
    public void Only_the_host_can_start_and_the_start_falls_at_the_same_moment_on_every_pc()
    {
        var (host, guest) = Room();
        Settle(host, guest);
        Assert.True(host.Clock.Synced && guest.Clock.Synced);

        guest.StartIn("x", 3000); // not the host's to send: dropped
        Assert.DoesNotContain(Drain(host), e => e is RoomStart);

        var hostAt = host.StartIn("x", 3000);
        var start = Drain(guest).OfType<RoomStart>().Single();
        // The same instant, read on each PC's own clock: the host's reads 500 past _t, the guest's 9,000,000.
        Assert.Equal(hostAt - 500, start.AtLocalMs - 9_000_000, 3);
    }

    [Fact]
    public void Snapshots_carry_only_the_marks_that_changed_and_rebuild_the_seat_elsewhere()
    {
        var (host, guest) = Room();
        guest.SendSeats(new[] { new RoomSeat(1, new Part(Instrument.Bass, Difficulty.Expert), true, "Sam") });
        Drain(host);
        host.MapSeats(new() { [1] = (2, 1) }); // the guest's seat 1 shows in the host's seat 1

        NoteMark[] marks = { NoteMark.Hit, NoteMark.Missed, NoteMark.Pending, NoteMark.Pending };
        guest.Publish(Snap(1, 1, 120, marks));
        _t += 100;
        Drain(guest);
        Drain(host);
        Assert.True(host.TryLatest(1, out var first));
        Assert.Equal((120, NoteMark.Hit, NoteMark.Missed, NoteMark.Pending), (first.Score, first.Mark(0), first.Mark(1), first.Mark(2)));
        Assert.Equal(Instrument.Bass, first.Part.Instrument);

        marks[3] = NoteMark.Hit; // note 2 still pending: a gap in the middle stays as it was
        guest.Publish(Snap(1, 2, 300, marks));
        _t += 100;
        Drain(guest);
        Drain(host);
        Assert.True(host.TryLatest(1, out var second));
        Assert.Equal(new[] { NoteMark.Hit, NoteMark.Missed, NoteMark.Pending, NoteMark.Hit }, Enumerable.Range(0, 4).Select(second.Mark));
        Assert.Equal(300, second.Score);
        Assert.False(guest.TryLatest(1, out _)); // a PC doesn't hear its own seats back
    }

    [Fact]
    public void Snapshots_go_out_about_thirty_times_a_second_with_the_frets_held()
    {
        var (host, guest) = Room();
        host.MapSeats(new() { [1] = (2, 1) });
        var heard = new HashSet<long>();
        for (var frame = 0; frame < 60; frame++) // one second at 60 fps
        {
            guest.Publish(Snap(1, frame + 1, frame, new NoteMark[4]) with { Held = 0b10101 });
            _t += 1000.0 / 60;
            Drain(guest);
            Drain(host);
            if (host.TryLatest(1, out var s))
            {
                heard.Add(s.Seq);
                Assert.Equal(0b10101, s.Held);
            }
        }

        Assert.InRange(heard.Count, 26, 31);
    }

    [Fact]
    public void Four_seats_on_one_PC_stay_under_the_relays_rate()
    {
        var (host, guest) = Room();
        host.MapSeats(new() { [0] = (2, 0), [1] = (2, 1), [2] = (2, 2), [3] = (2, 3) });
        var heard = new HashSet<(int, long)>();
        for (var frame = 0; frame < 60; frame++)
        {
            for (var seat = 0; seat < 4; seat++)
            {
                guest.Publish(Snap(seat, frame + 1, frame, new NoteMark[4]));
            }

            _t += 1000.0 / 60;
            Drain(guest);
            Drain(host);
            for (var seat = 0; seat < 4; seat++)
            {
                if (host.TryLatest(seat, out var s))
                {
                    heard.Add((seat, s.Seq));
                }
            }
        }

        Assert.InRange(heard.Count, 60, RoomClient.SnapBudget + 4); // 22.5 a second each, not 30
    }

    [Fact]
    public void A_remote_seat_goes_quiet_when_its_snapshots_stop()
    {
        var (host, guest) = Room();
        host.MapSeats(new() { [1] = (2, 0) });
        host.NewRun();
        guest.NewRun();
        Assert.False(host.IsQuiet(1));

        guest.Publish(Snap(0, 1, 10, new NoteMark[4]));
        _t += 100;
        Drain(guest);
        Drain(host);
        _t += 2_500;
        Assert.False(host.IsQuiet(1));

        _t += 1_000; // 3.5 s since the last one
        Assert.True(host.IsQuiet(1));
        Assert.False(host.IsQuiet(2)); // nobody there
    }

    [Fact]
    public void The_hosts_chart_arrives_whole_in_pieces_when_asked_for()
    {
        var (host, guest) = Room();
        guest.RequestChart("bug-eyes");
        Assert.Contains(Drain(host), e => e is RoomChartRequested { Pc: 2, Key: "bug-eyes" });

        var zip = new byte[150_000];
        new Random(3).NextBytes(zip);
        host.SendChart("bug-eyes", 2, zip);
        var got = Drain(guest).OfType<RoomChartReceived>().Single();
        Assert.Equal(zip, got.Zip);
    }

    [Fact]
    public void The_hosts_song_folder_arrives_whole_paced_under_the_relays_limit()
    {
        var (host, guest) = Room();
        var zip = new byte[1_000_000];
        new Random(9).NextBytes(zip);

        host.SendSong("bug-eyes", guest.You, zip); // not asked for: the guest drops the pieces
        while (host.Sending)
        {
            _t += 1000.0 / 60;
            Drain(host);
            Assert.DoesNotContain(Drain(guest), e => e is RoomSongReceived);
        }

        guest.RequestSong("bug-eyes");
        Assert.Contains(Drain(host), e => e is RoomSongRequested { Pc: 2, Key: "bug-eyes" });
        host.SendSong("bug-eyes", guest.You, zip);
        var started = _t;
        RoomSongReceived? got = null;
        var halfway = false;
        while (got == null && _t - started < 60_000)
        {
            _t += 1000.0 / 60;
            Drain(host);
            got = Drain(guest).OfType<RoomSongReceived>().SingleOrDefault();
            halfway |= guest.ReceivingProgress("bug-eyes") is > 0.4 and < 0.6;
        }

        Assert.NotNull(got);
        Assert.Equal(zip, got!.Zip);
        Assert.True(halfway);
        var pieces = (int)Math.Ceiling(Math.Ceiling(zip.Length / 3.0) * 4 / RoomClient.ChartPiece);
        Assert.True(_t - started >= (pieces - 8) / RoomClient.FilePiecesPerSecond * 1000, "sent faster than the pace");
    }

    [Fact]
    public void Pause_and_resume_reach_everyone()
    {
        var (host, guest) = Room();
        Settle(host, guest);

        guest.Pause(42.5);
        Assert.Contains(Drain(host), e => e is RoomPaused { Pc: 2, AtSec: 42.5 });
        guest.RequestResume();
        Assert.Contains(Drain(host), e => e is RoomResumeRequested { Pc: 2 });

        host.ResumeIn(42.5, 3000);
        Assert.Contains(Drain(guest), e => e is RoomResumed { FromSec: 42.5 });
    }

    [Fact]
    public void The_room_closes_when_the_host_leaves_and_a_removed_pc_is_told()
    {
        var (host, guest) = Room();
        var third = Pc("Alex", 0, host.Code);
        Drain(third);

        host.Remove(third.You);
        Assert.Contains(Drain(third), e => e is RoomClosed { Code: "removed" });
        Assert.Equal(2, Drain(guest).OfType<RoomChanged>().Any() ? guest.Pcs.Count : -1);

        host.Leave();
        Assert.Contains(Drain(guest), e => e is RoomClosed { Code: "host-left" });
        Assert.Equal(0, _relay.RoomCount);
    }

    private static SeatSnapshot Snap(int seat, long seq, int score, NoteMark[] marks) =>
        new(seat, seq, new Part(Instrument.Bass, Difficulty.Expert), true, score, 3, 2, 0.6f, 0.25f, false, 90, false, 10, 1, (NoteMark[])marks.Clone());
}
