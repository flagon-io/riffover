using System.Collections.Generic;
using System.Threading.Tasks;

namespace Riffover.Bridge;

/// <summary>
/// The bridge the game talks to: the music app's (<see cref="System"/>) normally, or the in-game
/// player (<see cref="Local"/>) while a downloaded song is picked. While local, every read and
/// command goes to the in-game player only, so whatever the music app does meanwhile (changing
/// tracks, starting up) can't reach the song. Pinning and the app list always describe the music
/// app, so Settings keeps working. Switching is the main thread's job (see Main.Local.cs).
/// </summary>
public sealed class SwitchableBridge : IMediaBridge
{
    public SwitchableBridge(IMediaBridge system, LocalAudioBridge local)
    {
        System = system;
        Local = local;
    }

    public IMediaBridge System { get; }

    public LocalAudioBridge Local { get; }

    /// <summary>True while the in-game player is the one in charge.</summary>
    public bool UseLocal { get; set; }

    private IMediaBridge Active => UseLocal ? Local : System;

    public string Name => Active.Name;

    public bool IsAvailable => Active.IsAvailable;

    public string? LastError => Active.LastError;

    public MediaSnapshot Current => Active.Current;

    public IReadOnlyList<string> SessionAppIds => System.SessionAppIds;

    public string? PinnedAppId
    {
        get => System.PinnedAppId;
        set => System.PinnedAppId = value;
    }

    /// <summary>Locks the music app's session; while local there's nothing to lock, so it's ignored.</summary>
    public string? LockedAppId
    {
        get => UseLocal ? Local.LockedAppId : System.LockedAppId;
        set
        {
            if (UseLocal)
            {
                Local.LockedAppId = value;
            }
            else
            {
                System.LockedAppId = value;
            }
        }
    }

    public void Start() => System.Start();

    public Task<bool> PlayAsync() => Active.PlayAsync();

    public Task<bool> PauseAsync() => Active.PauseAsync();

    public Task<bool> SeekAsync(double positionSec) => Active.SeekAsync(positionSec);

    public Task<bool> RestartAsync() => Active.RestartAsync();

    /// <summary>Always the music app's: the in-game player needs nobody's OK.</summary>
    public void Engage() => System.Engage();

    public void Dispose() => System.Dispose();
}
