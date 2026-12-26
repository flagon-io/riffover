using System;
using System.IO;
using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online;

namespace Riffover;

/// <summary>
/// A room played with nobody at the controllers, for trying multiplayer from source on one PC (docs/development.md,
/// "Online rooms"). Dev builds only, never exported ones:
/// <list type="bullet">
/// <item><c>--bot</c>: every player on this PC hits every note on time.</item>
/// <item><c>--song=TEXT</c>: starts the first song on the setlist with that in its title, alone, on guitar at Expert. With
/// <c>--look=freestyle</c> its solos are free, and the bot improvises.</item>
/// <item><c>--guests=N</c>: N more players on this PC join the band (on stand-in devices nobody can press).</item>
/// <item><c>--watch</c>: in a room, this PC watches.</item>
/// <item><c>--start-when=N</c>: the host picks its first song once N PCs are in the room; part select confirms
/// everyone's part, and the host starts the song when the room's ready.</item>
/// <item><c>--list=N</c>: with <c>--start-when</c>, the host plays its N shortest songs as a room songlist instead
/// (Main.RoomSetlist.cs); after the first, the list starts each song by itself.</item>
/// <item><c>--tour</c>: with <c>--start-when</c>, the host takes the room on tour instead: the first gig and the first boost at
/// every stop, until the tour's over.</item>
/// <item><c>--sing</c> or <c>--sing=LINE</c>: this PC's player 1 sings, with the virtual singer, on a line nobody else
/// has (or that line: 0 the lead, 1-3 a harmony), for trying harmonies across PCs.</item>
/// <item><c>--snap-dir=PATH</c> with <c>--snap-every=S</c>: a screenshot every S seconds (default 10).</item>
/// </list>
/// </summary>
public partial class Main
{
    private static readonly string[] DemoArgs = OS.HasFeature("template") ? Array.Empty<string>() : OS.GetCmdlineUserArgs();

    private static string? DemoArg(string name) => DemoArgs.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..];

    private static readonly bool DemoBot = DemoArgs.Contains("--bot");
    private static readonly string? DemoSong = DemoArg("--song");
    private static readonly bool DemoWatch = DemoArgs.Contains("--watch");
    private static readonly int DemoGuests = int.TryParse(DemoArg("--guests"), out var g) ? Math.Clamp(g, 0, Lobby.MaxSeats - 1) : 0;
    private static readonly int DemoStartWhen = int.TryParse(DemoArg("--start-when"), out var n) ? n : 0;
    private static readonly int DemoList = int.TryParse(DemoArg("--list"), out var l) ? l : 0;
    private static readonly bool DemoTour = DemoArgs.Contains("--tour");
    private static readonly bool DemoSing = DemoArgs.Any(a => a == "--sing" || a.StartsWith("--sing=", StringComparison.Ordinal));
    private static readonly int? DemoSingLine = int.TryParse(DemoArg("--sing"), out var sl) ? sl : null;
    private static readonly string? DemoSnapDir = DemoArg("--snap-dir");
    private static readonly double DemoSnapEvery = double.TryParse(DemoArg("--snap-every"), System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : 10;

    private static bool DemoOn => DemoBot || DemoSong != null || DemoSing || DemoWatch || DemoGuests > 0 || DemoStartWhen > 0 || DemoSnapDir != null;

    private double _demoNext, _demoSnapAt;
    private double _demoTourAt;
    private int _demoSnaps, _demoGuestsSeated;
    private bool _demoWatched, _demoPicked;

    /// <summary>Every frame while playing (<c>--bot</c>): each player here strums or taps the notes that have come due.</summary>
    private void TickBot(double songTime)
    {
        if (!DemoBot && !SmokeOn || _smokeSitsOut || Rewatching)
        {
            return;
        }

        foreach (var p in LocalOnStage.Where(p => !p.Seat.Out && !Sings(p)))
        {
            var due = p.Judge.Notes.Where(x => !x.Resolved && x.Note.T <= songTime && x.Note.T > songTime - 0.06).GroupBy(x => x.Note.T).ToList();
            var replay = SmokeOn && p.Index == _lobby.AccountSeat ? _replayRec : null; // only the smoke test's bot leaves a replay
            if (p.Judge.InFreestyle(songTime))
            {
                Improvise(p, songTime, replay);
            }

            foreach (var chord in due)
            {
                var t = chord.Key;
                if (p.Seat.OnDrums)
                {
                    foreach (var x in chord)
                    {
                        if (x.Note.Open)
                        {
                            p.Judge.TapOpen(t);
                        }
                        else
                        {
                            p.Judge.Tap(t, x.Note.Lane);
                        }
                    }

                    continue;
                }

                var held = new bool[Seat.LaneCount];
                foreach (var x in chord.Where(x => !x.Note.Open))
                {
                    held[x.Note.Lane] = true;
                }

                p.Judge.FretsChanged(t, held);
                p.Judge.Strum(t, held);
                replay?.Frets(t, held);
                replay?.Strum(t, held);
            }
        }
    }

    private readonly int[] _demoLick = new int[8];

    /// <summary>The bot's solo: eighths up and down the frets, every fourth beat left empty.</summary>
    private void Improvise(SeatPlay p, double t, ReplayRecorder? replay)
    {
        var step = (int)Math.Floor(BeatAt(_chart!)(t) * 2);
        if (step == _demoLick[p.Index % 8])
        {
            return;
        }

        _demoLick[p.Index % 8] = step;
        if (step / 2 % 4 == 3)
        {
            return;
        }

        var lane = new[] { 0, 1, 2, 4, 3, 2, 3, 1 }[step % 8];
        if (p.Seat.OnDrums)
        {
            p.Judge.Tap(t, lane);
            return;
        }

        var held = new bool[Seat.LaneCount];
        held[lane] = true;
        p.Judge.FretsChanged(t, held);
        p.Judge.Strum(t, held);
        replay?.Frets(t, held);
        replay?.Strum(t, held);
    }

    /// <summary>Twice a second: seat the stand-in guests, watch, pick and confirm parts, start the room's song; and screenshots.</summary>
    private void TickDemo()
    {
        if (!DemoOn)
        {
            return;
        }

        if (DemoSnapDir != null && Now >= _demoSnapAt && _shot == null)
        {
            _demoSnapAt = Now + DemoSnapEvery;
            Directory.CreateDirectory(DemoSnapDir);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(DemoSnapDir, $"{_demoSnaps++:000}-{_phase}.png".ToLowerInvariant()));
        }

        if (Now < _demoNext)
        {
            return;
        }

        _demoNext = Now + 0.5;
        if (_demoGuestsSeated < DemoGuests && BandLobbyOpen && (_room == null ? _devLan == null : InRoom))
        {
            var device = InputDevices.FirstXboxOne + 40 + _demoGuestsSeated; // past any real guitar
            if (CanJoinHere(device))
            {
                JoinSeat(device);
                _demoGuestsSeated++;
            }
        }

        if (DemoSong != null && !_demoPicked && _phase == Phase.Menu && _library.FirstOrDefault(s => s.Title.Contains(DemoSong, StringComparison.OrdinalIgnoreCase)) is { } asked)
        {
            _demoPicked = true;
            P1.Part = new Part(Instrument.Guitar, Difficulty.Expert);
            StartSong(asked);
        }

        if (DemoWatch && !_demoWatched && InRoom && _phase == Phase.Room)
        {
            _demoWatched = true;
            if (!_lobby.Watching)
            {
                WatchInRoom(full: false);
            }
        }

        if (DemoStartWhen > 0 && !_demoPicked && _room is { InRoom: true, IsHost: true } room && _phase == Phase.Room
            && room.Pcs.Count >= DemoStartWhen && _demoGuestsSeated >= DemoGuests && _library.Count > 0)
        {
            _demoPicked = true;
            if (DemoTour)
            {
                GD.Print($"[demo] {room.Pcs.Count} PCs in: going on tour");
                EnterTour();
                return;
            }

            if (DemoList > 0)
            {
                var id = _songlists.CreateList($"Demo list {DateTime.Now:HHmmss}");
                foreach (var song in _library.OrderBy(x => x.DurationSec).ThenBy(x => x.Title, StringComparer.Ordinal).Take(DemoList)) // the shortest, for a quick run
                {
                    _songlists.Add(id, RefOf(song));
                }

                GD.Print($"[demo] {room.Pcs.Count} PCs in: playing a list of {Math.Min(DemoList, _library.Count)}");
                StartRoomSetlist(id);
                return;
            }

            GD.Print($"[demo] {room.Pcs.Count} PCs in: picking {_library[0].TrackKey}");
            EnterPartSelect(_library[0], Phase.Room);
        }

        if (DemoTour && _phase == Phase.Results && _tourOutcome is { TourDone: false } && Now - _demoTourAt > 6)
        {
            _demoTourAt = Now;
            EnterTour(); // on the road again
        }
        else if (DemoTour && _phase == Phase.Tour)
        {
            _demoTourAt = Now;
            if (_tour.Run == null)
            {
                StartTour();
            }

            _tourGo = true;
            TourMenu().FirstOrDefault(e => e.Item.Enabled)?.Activate?.Invoke();
        }

        if (_phase == Phase.Part && _partSong != null)
        {
            foreach (var p in _plays.Where(p => p.Lobby.Owner.IsLocal && p.Step < 2))
            {
                var vocals = _partChoices.FindIndex(i => i.Instrument == Instrument.Vocals);
                if (DemoSing && p == P1 && p.Step == 0 && vocals >= 0)
                {
                    _settings.VoiceInput = "virtual";
                    p.Instrument = vocals;
                }

                PartConfirm(p);
                if (DemoSing && p == P1 && p.Step == 1 && DemoSingLine is { } line && _partLines.Contains(line))
                {
                    p.VocalLine = line;
                }
            }

            if (_room is { IsHost: true } && RoomCanStart && !RoomListKeepsParts(_partSong)) // a list's later songs start themselves
            {
                GD.Print("[demo] everyone's ready: starting");
                StartRoomSong();
            }
        }
    }
}
