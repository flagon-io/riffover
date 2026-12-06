using System;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Screenshots with two players (see Main.Shots.cs): --shot=2p-part, 2p-part-difficulty, 2p-part-ready,
/// 2p-playing, 2p-results take the shot without the prefix with player 2 (drums, on the keyboard) in, and
/// player 1 on a guitar. --shot=2p-join is part select alone with player 1 on a guitar: the join hint.
/// </summary>
public partial class Main
{
    private string? _shotTwo;

    private void ShotTwoPlayerBefore()
    {
        if (_shot == null || !_shot.StartsWith("2p-", StringComparison.Ordinal))
        {
            return;
        }

        _shotTwo = _shot[3..];
        _local.Used(InputDevices.FirstXboxOne); // player 1 on an Xbox guitar
        _shot = _shotTwo switch
        {
            "join" => "part",
            "part-ready" => "part",
            "part-difficulty" => "part-difficulty",
            _ => _shotTwo,
        };
        if (_shotTwo == "join")
        {
            return;
        }

        _local.Join(InputDevices.Keyboard);
        _players.Add(_p2Slot);
        _p2Slot.Part = new Part(Instrument.Drums, Difficulty.Expert);
    }

    /// <summary>Frame 70 of a 2p- shot: player 2's picks, notes and a moment of play.</summary>
    private void ShotTwoPlayerMoment()
    {
        if (_shotTwo is null or "join")
        {
            return;
        }

        switch (_shotTwo)
        {
            case "part":
                _p2Step = 0;
                _p2Instrument = Math.Max(0, _partChoices.FindIndex(i => i.Instrument == Instrument.Drums));
                break;
            case "part-difficulty":
                _p2Instrument = Math.Max(0, _partChoices.FindIndex(i => i.Instrument == Instrument.Drums));
                _p2Step = 1;
                _p2Difficulty = Math.Max(0, P2Difficulties().Count - 1);
                break;
            case "part-ready":
                _partStep = 2;
                _p2Instrument = Math.Max(0, _partChoices.FindIndex(i => i.Instrument == Instrument.Drums));
                _p2Step = 1;
                _p2Difficulty = Math.Max(0, P2Difficulties().Count - 2);
                break;
            case "playing" when _chart != null:
                if (_judge2.Notes.Count == 0)
                {
                    _chart.Parts[Chart.Key(Instrument.Drums)] = new() { ["expert"] = FakeDrums(_chart) };
                    LoadSecondPlayer(_chart, 0);
                }

                _stage.Partner.Hit(1);
                _stage.Partner.Hit(3);
                ShowJudgement2("GOOD", "18 MS LATE", Colors.White);
                Banner2("SURGE READY!");
                _judge2.DebugSetSurge(0.5f, false);
                break;
            case "results":
                _results2 = new ResultsInfo(_songSnap.Title, _songSnap.Artist, "Nice set", 3, 121_400, 78, 301, 386, 42, 190,
                    "First score on this part!", true, false, "");
                break;
        }
    }
}
