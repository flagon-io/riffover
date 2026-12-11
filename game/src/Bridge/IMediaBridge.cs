using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Riffover.Bridge;

/// <summary>
/// Reads and controls whichever music app is playing, through the OS media controls (the same
/// ones your keyboard's media keys and the volume flyout use). No app-specific APIs or logins.
/// Windows: SMTC (GlobalSystemMediaTransportControls). Linux: MPRIS over D-Bus (<see cref="MprisMediaBridge"/>).
/// macOS: Apple events to scriptable players (<see cref="MacMediaBridge"/>).
/// Platform/Capabilities.cs says what each OS can do; where it can't, the game uses <see cref="NullMediaBridge"/> and
/// plays only songs with their own audio.
/// </summary>
public interface IMediaBridge : IDisposable
{
    /// <summary>Human-readable backend name, shown in the HUD.</summary>
    string Name { get; }

    /// <summary>False when the platform isn't supported or initialization failed.</summary>
    bool IsAvailable { get; }

    /// <summary>Last error message from the bridge, if any (shown in the HUD).</summary>
    string? LastError { get; }

    /// <summary>Latest snapshot. Safe to read from the main thread every frame.</summary>
    MediaSnapshot Current { get; }

    /// <summary>App ids of every media session Windows knows about right now.</summary>
    IReadOnlyList<string> SessionAppIds { get; }

    /// <summary>
    /// Follow only this app (from Settings), or null to follow whatever Windows considers
    /// current. A pinned app that isn't open means no session, not a fallback to another app.
    /// </summary>
    string? PinnedAppId { get; set; }

    /// <summary>
    /// While a song is in progress the game locks onto the app that's playing it, so another
    /// app starting up can't take over mid-song. Takes priority over the pin. Null to release.
    /// </summary>
    string? LockedAppId { get; set; }

    void Start();

    Task<bool> PlayAsync();

    Task<bool> PauseAsync();

    Task<bool> SeekAsync(double positionSec);

    /// <summary>
    /// Back to 0:00 of the current track. Seeks when the app allows it; otherwise sends
    /// Previous, which restarts the current song in most apps once it's a few seconds in. Some
    /// apps go to the previous track instead, so this checks and sends Next to recover.
    /// True only when the same track ends up near 0:00.
    /// </summary>
    Task<bool> RestartAsync();

    /// <summary>
    /// The game needs the music app now (STUDIO, a cue screen). Where the OS asks the player before an app may control
    /// another (macOS), this is when that's asked; never at launch. Cheap to call every frame.
    /// </summary>
    void Engage()
    {
    }
}

public static class MediaBridgeFactory
{
    public static IMediaBridge Create()
    {
        if (!Riffover.Platform.Capabilities.MusicApp)
        {
            return new NullMediaBridge();
        }

#if WINDOWS
        if (Riffover.Platform.Capabilities.Actual == Riffover.Platform.OsKind.Windows)
        {
            return new WindowsMediaBridge();
        }
#endif
        return Riffover.Platform.Capabilities.Actual switch
        {
            Riffover.Platform.OsKind.Linux => new MprisMediaBridge(),
            Riffover.Platform.OsKind.MacOS => new MacMediaBridge(),
            _ => new NullMediaBridge(),
        };
    }
}

/// <summary>Fallback for platforms without a bridge yet. Lets the game boot anywhere.</summary>
public sealed class NullMediaBridge : IMediaBridge
{
    public string Name => "none (unsupported OS)";
    public bool IsAvailable => false;
    public string? LastError => $"Following your music app is coming to {Riffover.Platform.Capabilities.OsName}.";
    public MediaSnapshot Current => MediaSnapshot.None;
    public IReadOnlyList<string> SessionAppIds => Array.Empty<string>();
    public string? PinnedAppId { get; set; }
    public string? LockedAppId { get; set; }

    public void Start() { }
    public Task<bool> PlayAsync() => Task.FromResult(false);
    public Task<bool> PauseAsync() => Task.FromResult(false);
    public Task<bool> SeekAsync(double positionSec) => Task.FromResult(false);
    public Task<bool> RestartAsync() => Task.FromResult(false);
    public void Dispose() { }
}
