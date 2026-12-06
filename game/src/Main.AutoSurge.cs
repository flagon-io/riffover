using Riffover.Game;

namespace Riffover;

/// <summary>Settings → AUTO SURGE: each player's Surge goes on by itself (see <see cref="AutoSurge"/> for when).</summary>
public partial class Main
{
    private readonly AutoSurge[] _autoSurge = { new(), new(), new(), new() };

    /// <summary>
    /// Each frame of play, per player: with AUTO SURGE on, fire their Surge at the moment AutoSurge
    /// picks, through the same path as Select or tilt, so the replay records an ordinary activation.
    /// Outside play (count-in, pause) TryActivateSurge does nothing.
    /// </summary>
    private void TickAutoSurge(int player, Judge judge)
    {
        if (!_settings.AutoSurge || _phase != Phase.Playing || player >= _autoSurge.Length)
        {
            return;
        }

        if (_autoSurge[player].Tick(judge, SongTimeAt(Now)))
        {
            TryActivateSurge(player);
        }
    }
}
