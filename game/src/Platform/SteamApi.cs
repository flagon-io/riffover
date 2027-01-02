using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Riffover.Platform;

/// <summary>
/// The few Steamworks calls the game makes, through the flat C interface of Valve's library (steam_api64.dll,
/// libsteam_api.so, libsteam_api.dylib). The library isn't in the repository or the downloads, and nothing links to it:
/// it's loaded by its full path when it lies next to the game, and without it, or without Steam, <see cref="TryStart"/>
/// says why and the game goes on as it is. Callbacks are polled (Steam's manual dispatch), so every event arrives in
/// <see cref="Tick"/>, on the thread that calls it. Use it from one thread.
/// </summary>
public sealed unsafe class SteamApi : IDisposable
{
    private const int OverlayActivated = 331; // GameOverlayActivated_t
    private const int JoinRequested = 337; // GameRichPresenceJoinRequested_t
    private const int ErrorSize = 1024; // SteamErrMsg

    /// <summary>CallbackMsg_t. Valve packs it differently on Windows, which only changes its size: the fields lie the same.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct CallbackMsg
    {
        public int User;
        public int Callback;
        public byte* Data;
        public int Size;
    }

    private readonly delegate* unmanaged[Cdecl]<void> _shutdown;
    private readonly delegate* unmanaged[Cdecl]<int, void> _runFrame;
    private readonly delegate* unmanaged[Cdecl]<int, CallbackMsg*, byte> _next;
    private readonly delegate* unmanaged[Cdecl]<int, void> _free;
    private readonly delegate* unmanaged[Cdecl]<void*, byte*, byte*, byte> _setPresence;
    private readonly delegate* unmanaged[Cdecl]<void*, void> _clearPresence;
    private readonly delegate* unmanaged[Cdecl]<void*, byte*, void> _inviteDialog;
    private readonly delegate* unmanaged[Cdecl]<void*, byte> _overlayEnabled;
    private readonly void* _friends;
    private readonly void* _utils;
    private readonly int _pipe;
    private bool _running;

    /// <summary>Steam's overlay opened (true) or closed.</summary>
    public event Action<bool>? Overlay;

    /// <summary>The player accepted an invite or pressed JOIN GAME: what the friend's game set as its connect string.</summary>
    public event Action<string>? Join;

    private SteamApi(nint lib)
    {
        // Everything is looked up before Steam is started, so a library that lacks one never leaves it half up.
        nint F(string name) => NativeLibrary.GetExport(lib, name);
        var init = (delegate* unmanaged[Cdecl]<byte*, int>)F("SteamAPI_InitFlat");
        var manual = (delegate* unmanaged[Cdecl]<void>)F("SteamAPI_ManualDispatch_Init");
        var pipe = (delegate* unmanaged[Cdecl]<int>)F("SteamAPI_GetHSteamPipe");
        var friends = (delegate* unmanaged[Cdecl]<void*>)F("SteamAPI_SteamFriends_v018");
        var utils = (delegate* unmanaged[Cdecl]<void*>)F("SteamAPI_SteamUtils_v011");
        _shutdown = (delegate* unmanaged[Cdecl]<void>)F("SteamAPI_Shutdown");
        _runFrame = (delegate* unmanaged[Cdecl]<int, void>)F("SteamAPI_ManualDispatch_RunFrame");
        _next = (delegate* unmanaged[Cdecl]<int, CallbackMsg*, byte>)F("SteamAPI_ManualDispatch_GetNextCallback");
        _free = (delegate* unmanaged[Cdecl]<int, void>)F("SteamAPI_ManualDispatch_FreeLastCallback");
        _setPresence = (delegate* unmanaged[Cdecl]<void*, byte*, byte*, byte>)F("SteamAPI_ISteamFriends_SetRichPresence");
        _clearPresence = (delegate* unmanaged[Cdecl]<void*, void>)F("SteamAPI_ISteamFriends_ClearRichPresence");
        _inviteDialog = (delegate* unmanaged[Cdecl]<void*, byte*, void>)F("SteamAPI_ISteamFriends_ActivateGameOverlayInviteDialogConnectString");
        _overlayEnabled = (delegate* unmanaged[Cdecl]<void*, byte>)F("SteamAPI_ISteamUtils_IsOverlayEnabled");

        var error = stackalloc byte[ErrorSize];
        error[0] = 0;
        if (init(error) != 0)
        {
            throw new InvalidOperationException(Text(new ReadOnlySpan<byte>(error, ErrorSize)));
        }

        manual();
        _pipe = pipe();
        _friends = friends();
        _utils = utils();
        if (_friends == null || _utils == null)
        {
            _shutdown();
            throw new InvalidOperationException("Steam is older than its library");
        }

        _running = true;
    }

    public static string LibraryName =>
        OperatingSystem.IsWindows() ? "steam_api64.dll" : OperatingSystem.IsMacOS() ? "libsteam_api.dylib" : "libsteam_api.so";

    /// <summary>Connects to Steam with the library in the first of <paramref name="folders"/> that has it. Null, and why, when it can't. Never throws.</summary>
    public static SteamApi? TryStart(IEnumerable<string> folders, out string why)
    {
        foreach (var folder in folders)
        {
            var file = Path.Combine(folder, LibraryName);
            if (!File.Exists(file))
            {
                continue;
            }

            try
            {
                var api = new SteamApi(NativeLibrary.Load(file)); // stays loaded until the game closes
                why = "";
                return api;
            }
            catch (Exception ex)
            {
                why = ex.Message.Trim();
                return null;
            }
        }

        why = $"no {LibraryName} next to the game";
        return null;
    }

    /// <summary>Every frame: raises what happened since the last one.</summary>
    public void Tick()
    {
        if (!_running)
        {
            return;
        }

        _runFrame(_pipe);
        CallbackMsg msg;
        while (_running && _next(_pipe, &msg) != 0)
        {
            bool? overlay = null;
            string? join = null;
            try
            {
                var data = new ReadOnlySpan<byte>(msg.Data, msg.Size);
                overlay = msg.Callback == OverlayActivated ? OverlayIn(data) : null;
                join = msg.Callback == JoinRequested ? JoinIn(data) : null;
            }
            finally
            {
                _free(_pipe);
            }

            if (overlay is { } open)
            {
                Overlay?.Invoke(open);
            }

            if (join != null)
            {
                Join?.Invoke(join);
            }
        }
    }

    /// <summary>GameOverlayActivated_t starts with whether the overlay is up.</summary>
    public static bool? OverlayIn(ReadOnlySpan<byte> data) => data.Length > 0 ? data[0] != 0 : null;

    /// <summary>GameRichPresenceJoinRequested_t: the friend's 64-bit id, then the connect string in 256 bytes.</summary>
    public static string? JoinIn(ReadOnlySpan<byte> data) => data.Length > 8 ? Text(data[8..]) : null;

    private static string Text(ReadOnlySpan<byte> utf8)
    {
        var end = utf8.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? utf8 : utf8[..end]);
    }

    /// <summary>The overlay is there to open. Steam takes a few seconds after the start to say yes.</summary>
    public bool OverlayEnabled => _running && _overlayEnabled(_utils) != 0;

    public void SetPresence(SteamPresence presence)
    {
        if (!_running)
        {
            return;
        }

        _clearPresence(_friends);
        Set("status", presence.Status);
        Set("connect", presence.Connect);
    }

    private void Set(string key, string value)
    {
        if (value.Length == 0)
        {
            return;
        }

        fixed (byte* k = Utf8(key), v = Utf8(value))
        {
            _setPresence(_friends, k, v);
        }
    }

    /// <summary>Opens the overlay on Steam's list of friends to invite; <paramref name="connect"/> arrives in the friend's game.</summary>
    public void OpenInvites(string connect)
    {
        if (!_running)
        {
            return;
        }

        fixed (byte* c = Utf8(connect))
        {
            _inviteDialog(_friends, c);
        }
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + "\0");

    public void Dispose()
    {
        if (_running)
        {
            _running = false;
            _clearPresence(_friends);
            _shutdown();
        }
    }
}
