using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Riffover.Bridge;

/// <summary>
/// Plays a downloaded song inside the game, no music app needed, and looks to the rest of the
/// game like any other media session: a <see cref="MediaSnapshot"/> with the song, its state and
/// its position, and play / pause / seek / restart commands.
///
/// The backing track and the guitar stem play through one <see cref="AudioStreamSynchronized"/>,
/// so they start, stop and seek together on the same audio frame and can't drift apart. The
/// position is the playback position plus the time since the last mix, minus the output latency
/// (what Godot's docs recommend for syncing gameplay to audio): what's coming out of the speakers
/// now, refreshed every frame, so the song clock barely has to correct.
///
/// Godot's audio nodes belong to the main thread. Commands from other threads (the game's intro
/// runs some on the thread pool) are queued and run on the next frame; on the main thread they run
/// at once.
/// </summary>
public sealed partial class LocalAudioBridge : Node, IMediaBridge
{
    /// <summary>The app id local songs report, so per-app settings and the HUD can tell them apart.</summary>
    public const string LocalAppId = "Riffover";

    /// <summary>How far the guitar stem drops when you miss, in dB.</summary>
    private const float DuckDb = -30f;

    private readonly int _mainThread = System.Environment.CurrentManagedThreadId;
    private readonly ConcurrentQueue<Action> _pending = new();

    private AudioStreamPlayer _player = null!;
    private AudioStreamSynchronized? _stream;
    private bool _hasGuitar;
    private string _title = "", _artist = "";
    private double _duration;
    private PlaybackState _state = PlaybackState.Unknown;
    private double _heldAt; // position while paused or stopped
    private volatile MediaSnapshot _snap = MediaSnapshot.None;
    private ulong _snapFrame = ulong.MaxValue;
    private float _guitarDb;
    private bool _ducked;

    string IMediaBridge.Name => "Riffover player";
    public bool IsAvailable => true;
    public string? LastError { get; private set; }
    public IReadOnlyList<string> SessionAppIds => Array.Empty<string>();
    public string? PinnedAppId { get; set; }
    public string? LockedAppId { get; set; }

    /// <summary>A song is loaded.</summary>
    public bool Loaded => _stream != null;

    public override void _Ready()
    {
        _player = new AudioStreamPlayer { Name = "LocalSong" };
        AddChild(_player);
    }

    public void Start()
    {
    }

    /// <summary>
    /// Load a song paused at 0:00: the backing track and, when there is one, the guitar stem
    /// (Ogg Vorbis files). Main thread. False (with <see cref="LastError"/>) if a file won't load.
    /// </summary>
    public bool Load(string title, string artist, double durationSec, string songPath, string? guitarPath)
    {
        Unload();
        try
        {
            var song = AudioStreamOggVorbis.LoadFromFile(songPath);
            var guitar = string.IsNullOrEmpty(guitarPath) ? null : AudioStreamOggVorbis.LoadFromFile(guitarPath);
            if (song == null)
            {
                LastError = "The song's audio couldn't be read.";
                return false;
            }

            var sync = new AudioStreamSynchronized { StreamCount = guitar == null ? 1 : 2 };
            sync.SetSyncStream(0, song);
            sync.SetSyncStreamVolume(0, 0);
            if (guitar != null)
            {
                sync.SetSyncStream(1, guitar);
                sync.SetSyncStreamVolume(1, 0);
            }

            _stream = sync;
            _hasGuitar = guitar != null;
            _player.Stream = sync;
            _title = title;
            _artist = artist;
            var length = Math.Max(song.GetLength(), guitar?.GetLength() ?? 0);
            _duration = durationSec > 0 ? durationSec : length;
            _state = PlaybackState.Paused;
            _heldAt = 0;
            _guitarDb = 0;
            _ducked = false;
            LastError = null;
            _snapFrame = ulong.MaxValue;
            GD.Print($"[local] loaded {artist} - {title} ({length:0.0}s{(_hasGuitar ? ", guitar stem" : "")})");
            return true;
        }
        catch (Exception ex)
        {
            LastError = $"The song's audio couldn't be read: {ex.Message}";
            GD.PrintErr($"[local] {LastError}");
            return false;
        }
    }

    /// <summary>Stop and forget the song. Main thread.</summary>
    public void Unload()
    {
        if (_player != null)
        {
            _player.Stop();
            _player.Stream = null;
        }

        _stream = null;
        _state = PlaybackState.Unknown;
        _snap = MediaSnapshot.None;
        _snapFrame = ulong.MaxValue;
    }

    /// <summary>Lower the guitar stem (a miss) or bring it back (a hit). Main thread.</summary>
    public void DuckGuitar(bool duck) => _ducked = duck;

    public MediaSnapshot Current
    {
        get
        {
            if (System.Environment.CurrentManagedThreadId == _mainThread)
            {
                var frame = Engine.GetProcessFrames();
                if (frame != _snapFrame)
                {
                    _snapFrame = frame;
                    _snap = Build();
                }
            }

            return _snap;
        }
    }

    public Task<bool> PlayAsync() => Run(() =>
    {
        if (_stream == null)
        {
            return false;
        }

        if (_state != PlaybackState.Playing)
        {
            _player.Play((float)Math.Clamp(_heldAt, 0, Math.Max(0, _duration - 0.05)));
            _state = PlaybackState.Playing;
        }

        return true;
    });

    public Task<bool> PauseAsync() => Run(() =>
    {
        if (_stream == null)
        {
            return false;
        }

        if (_state == PlaybackState.Playing)
        {
            _heldAt = Math.Max(0, HeardPosition());
            _player.Stop();
            _state = PlaybackState.Paused;
        }

        return true;
    });

    public Task<bool> SeekAsync(double positionSec) => Run(() =>
    {
        if (_stream == null)
        {
            return false;
        }

        _heldAt = Math.Clamp(positionSec, 0, _duration);
        if (_state == PlaybackState.Playing)
        {
            _player.Play((float)_heldAt);
        }
        else
        {
            _state = PlaybackState.Paused;
        }

        return true;
    });

    public Task<bool> RestartAsync() => SeekAsync(0);

    public override void _Process(double delta)
    {
        while (_pending.TryDequeue(out var action))
        {
            action();
        }

        if (_stream == null)
        {
            return;
        }

        if (_state == PlaybackState.Playing && !_player.Playing)
        {
            _state = PlaybackState.Stopped; // reached the end
            _heldAt = _duration;
        }

        // Duck fast on a miss, come back a little slower on the next hit.
        if (_hasGuitar)
        {
            var target = _ducked ? DuckDb : 0f;
            var rate = _ducked ? 400f : 150f; // dB per second
            var next = _guitarDb < target ? Math.Min(target, _guitarDb + rate * (float)delta) : Math.Max(target, _guitarDb - rate * (float)delta);
            if (next != _guitarDb)
            {
                _guitarDb = next;
                _stream.SetSyncStreamVolume(1, _guitarDb);
            }
        }
    }

    /// <summary>What's coming out of the speakers now, in song seconds.</summary>
    private double HeardPosition()
    {
        if (_state != PlaybackState.Playing || !_player.Playing)
        {
            return _heldAt;
        }

        return _player.GetPlaybackPosition() + AudioServer.GetTimeSinceLastMix() - AudioServer.GetOutputLatency();
    }

    private MediaSnapshot Build()
    {
        if (_stream == null)
        {
            return MediaSnapshot.None;
        }

        var playing = _state == PlaybackState.Playing && _player.Playing;
        var state = _state == PlaybackState.Playing && !playing ? PlaybackState.Stopped : _state;
        return new MediaSnapshot(LocalAppId, _title, _artist, "", state, Math.Min(HeardPosition(), _duration), _duration,
            DateTimeOffset.UtcNow, CanSeek: true);
    }

    private Task<bool> Run(Func<bool> action)
    {
        if (System.Environment.CurrentManagedThreadId == _mainThread)
        {
            var ok = action();
            _snapFrame = ulong.MaxValue; // the next read sees the change
            return Task.FromResult(ok);
        }

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending.Enqueue(() =>
        {
            try
            {
                tcs.SetResult(action());
                _snapFrame = ulong.MaxValue;
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        return tcs.Task;
    }

    void IDisposable.Dispose() => Unload();
}
