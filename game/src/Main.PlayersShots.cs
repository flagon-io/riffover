using System;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Screenshots with a band (see Main.Shots.cs): --shot=2p-part, 2p-part-difficulty, 2p-part-ready, 2p-playing,
/// 2p-results take the shot without the prefix with player 2 (drums, on the keyboard) in, and player 1 on a
/// guitar; 3p- and 4p- add player 3 (guitar on a second Xbox guitar) and player 4 (guitar on a joypad).
/// --shot=2p-join is part select alone with player 1 on a guitar: the join hint. Also: 2p-paused (the
/// DIFFICULTY row), 2p-paused-difficulty (its dialog), 2p-results-unranked, and 2p-vocals (player 1 sings, the others play).
/// </summary>
public partial class Main
{
    private string? _shotBand;
    private int _shotSeats;

    /// <summary>
    /// --shot=Np-playing-online or -lan: players 3 and 4 look like they're on other PCs (online, or on this network),
    /// to see how their highways and score cards are marked. Null otherwise.
    /// </summary>
    private string? _shotOrigin;

    /// <summary>Another PC's player, or one a shot dresses up as one.</summary>
    private bool LooksRemote(SeatPlay p) => p.Remote || (_shotOrigin != null && p.Index >= 2);

    private static readonly string[] ShotRemoteNames = { "", "", "SAM", "ALEX" };

    /// <summary>Who's in a band shot: the device each seat plays on, and its part.</summary>
    private static readonly (int Device, Part Part)[] ShotBand =
    {
        (InputDevices.FirstXboxOne, new Part(Instrument.Guitar, Difficulty.Expert)),
        (InputDevices.Keyboard, new Part(Instrument.Drums, Difficulty.Expert)),
        (InputDevices.FirstXboxOne + 1, new Part(Instrument.Guitar, Difficulty.Hard)),
        (0, new Part(Instrument.Guitar, Difficulty.Medium)),
    };

    private void ShotTwoPlayerBefore()
    {
        if (_shot is not { Length: > 3 } shot || shot[1] != 'p' || shot[2] != '-' || shot[0] is < '2' or > '4')
        {
            return;
        }

        _shotSeats = shot[0] - '0';
        _shotBand = shot[3..];
        _lobby.Used(ShotBand[0].Device); // player 1 on an Xbox guitar
        _shot = _shotBand switch
        {
            "join" => "part",
            "part-ready" => "part",
            "results-unranked" => "results",
            "paused-difficulty" or "paused-highway" => "paused",
            "playing-online" or "playing-lan" => "playing",
            _ => _shotBand,
        };
        _shotOrigin = _shotBand switch { "playing-online" => "online", "playing-lan" => "lan", _ => null };
        if (_shotBand == "join")
        {
            return;
        }

        for (var i = 1; i < _shotSeats; i++)
        {
            var seat = _lobby.Join(ShotBand[i].Device);
            _plays[seat].Part = ShotBand[i].Part;
        }
    }

    private int ShotInstrumentOf(Instrument instrument) => Math.Max(0, _partChoices.FindIndex(i => i.Instrument == instrument));

    /// <summary>Frame 70 of a band shot: the guests' picks, notes and a moment of play.</summary>
    private void ShotTwoPlayerMoment()
    {
        if (_shotBand is null or "join")
        {
            return;
        }

        for (var i = 1; i < _shotSeats; i++)
        {
            var p = _plays[i];
            p.Instrument = ShotInstrumentOf(ShotBand[i].Part.Instrument);
            switch (_shotBand)
            {
                case "part":
                    p.Step = 0;
                    break;
                case "part-difficulty":
                    p.Step = 1;
                    p.Difficulty = Math.Max(0, PartDifficulties(p).Count - i);
                    break;
                case "part-ready":
                    P1.Step = 2;
                    P1.Lobby.Ready = true;
                    p.Step = i == 1 ? 1 : i == 2 ? 2 : 0;
                    p.Difficulty = Math.Max(0, PartDifficulties(p).Count - 2);
                    p.Lobby.Ready = p.Step == 2;
                    break;
                case "playing" or "vocals" when _chart != null:
                    if (p.Judge.Notes.Count == 0)
                    {
                        if (p.Seat.OnDrums)
                        {
                            _chart.Parts[Chart.Key(Instrument.Drums)] = new() { ["expert"] = FakeDrums(_chart) };
                        }

                        LoadSeat(p, _chart, 0);
                    }

                    p.Highway.Hit(1);
                    p.Highway.Hit(3);
                    ShowJudgement(p, i == 1 ? "GOOD" : "PERFECT", i == 1 ? "18 MS LATE" : "", i == 1 ? Colors.White : Brand.AmberHot);
                    Banner(p, i == 1 ? "SURGE READY!" : i == 2 ? "SOLO!" : "SURGE!");
                    p.Judge.DebugSetSurge(0.5f, i == 3);
                    break;
                case "paused-difficulty" when i == 1:
                    ShowDifficultyOf(P1); // player 2 is on drums, which the sample chart may not have
                    break;
                case "paused-highway" when i == 1:
                    OpenLook();
                    break;
                case "results" or "results-unranked":
                    p.Results = new ResultsInfo(_songSnap.Title, _songSnap.Artist, i == 1 ? "Nice set" : "Encore!", i == 1 ? 3 : 4,
                        i == 1 ? 121_400 : 98_250 - i * 9_000, i == 1 ? 78 : 88, 301, 386, 42, 190,
                        _shotBand == "results" ? "First score on this part!" : "", _shotBand == "results", false, "");
                    break;
            }
        }

        if (_shotBand == "results-unranked")
        {
            _run.ChangeDifficulty();
        }

        if (_shotBand is "results" or "results-unranked")
        {
            _resultSeats = OnStage;
            _resultsMulti = true;
        }
    }
}
