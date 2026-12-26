using System;

namespace Riffover;

/// <summary>
/// Surge screenshots (see Main.Shots.cs): --shot=surge-on, surge-activate, surge-drain on guitar, and
/// drums-surge-on, drums-surge-activate, drums-surge-drain on drums. Each is the playing (or drums)
/// shot with Surge on: on with most of the meter left, activate an eighth of a second after it went on
/// (the front mid-run), drain nearly empty (faltering). Add --graphics=low for LOW.
/// </summary>
public partial class Main
{
    private string? _shotSurgeFx;

    private void ShotSurgeBefore()
    {
        if (_shot == null)
        {
            return;
        }

        foreach (var (prefix, shot) in new[] { ("surge-", "playing"), ("drums-surge-", "drums") })
        {
            if (_shot.StartsWith(prefix, StringComparison.Ordinal) && _shot[prefix.Length..] is "on" or "activate" or "drain")
            {
                _shotSurgeFx = _shot[prefix.Length..];
                _shot = shot;
                return;
            }
        }
    }

    /// <summary>Each frame of a Surge shot (saved at frame 90).</summary>
    private void ShotSurgeFrame()
    {
        switch (_shotSurgeFx, _shotFrames)
        {
            case (null, _):
                return;
            case (_, 5):
                P1.Judge.DebugSetSurge(_shotSurgeFx == "drain" ? 0.5f : 0.9f, active: true);
                break;
            case ("drain", 84):
                P1.Judge.DebugSetSurge(0.05f, active: true);
                break;
            case ("activate", 88):
                _stage.DebugSurgeAge(0.12f);
                break;
            case ("on", 87):
                _stage.DebugSurgeAge(3);   // well into Surge, a bolt just landed on the left rail
                _stage.Strike(0, 0.02f);
                break;
            case (_, 86):
                _stage.Hit(1); // hits crackle while Surge is on
                _stage.Hit(3);
                break;
        }
    }
}
