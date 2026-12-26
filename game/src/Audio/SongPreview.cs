using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Bridge;
using Riffover.Charts.Import;

namespace Riffover.Audio;

/// <summary>
/// Plays a bit of the song the setlist rests on (<see cref="PreviewPlan"/> says which bit). The game says what it wants
/// heard each frame (<see cref="Want"/>); nothing is read until the choice has rested for a moment, so scrolling a long
/// list stays quiet and costs nothing. Files are read and streams made off the main thread, and a song scrolled past while
/// it loads never sounds. Loops a few times, then stays quiet.
/// </summary>
public sealed partial class SongPreview : Node
{
    private const float FadeInSec = 0.6f, FadeOutSec = 0.35f, SilentDb = -50f;

    /// <summary>How loud, MENU VOLUME. A change while something plays is heard at once.</summary>
    public float VolumeDb
    {
        get => _volumeDb;
        set
        {
            if (Mathf.IsEqualApprox(_volumeDb, value))
            {
                return;
            }

            _volumeDb = value;
            if (_playing != null && _left > FadeOutSec * 3)
            {
                _tween?.Kill();
                _player.VolumeDb = value;
            }
        }
    }

    private float _volumeDb = -10f;
    private double _restSec;
    private int _rounds;

    private sealed record Loaded(AudioStream Stream, double From, double Seconds);

    private AudioStreamPlayer _player = null!;
    private Tween? _tween;
    private string? _want;
    private Func<Loaded?>? _read;
    private double _rested;
    private bool _started;
    private Task<Loaded?>? _load, _last;
    private Loaded? _playing;
    private double _left;
    private int _round;

    /// <summary>The song asked for, or null.</summary>
    public string? Wanted => _want;

    /// <summary>The song asked for has played all its rounds, or had nothing to play; null until then.</summary>
    public (string Key, bool Played)? Over { get; private set; }

    /// <summary>The song being heard, or null.</summary>
    public string? Hearing => _playing != null && _player.Playing ? _want : null;

    public override void _Ready()
    {
        _player = new AudioStreamPlayer { Name = "Preview", VolumeDb = SilentDb };
        AddChild(_player);
    }

    /// <summary>The song to preview, by any key that tells songs apart, or null for none. Call every frame.</summary>
    /// <param name="plan">Its files; called once, off the main thread, when the choice has rested.</param>
    /// <param name="lengthSec">The song's length, or 0 if the library doesn't know.</param>
    /// <param name="seconds">How long it plays each time, and <paramref name="rounds"/> how many times.</param>
    /// <param name="restSec">How long the choice has to rest before anything is read.</param>
    public void Want(string? key, Func<PreviewPlan?>? plan = null, double lengthSec = 0, double seconds = PreviewPlan.Seconds, int rounds = 3, double restSec = 0.45)
    {
        if (key == _want)
        {
            return;
        }

        _want = key;
        _read = key == null || plan == null ? null : () => Make(plan(), lengthSec, seconds);
        (_rounds, _restSec) = (rounds, restSec);
        Over = null;
        _rested = 0;
        _started = false;
        _load = null; // one still loading finishes on its own and is dropped
        if (_playing != null)
        {
            _playing = null;
            FadeOut();
        }
    }

    public override void _Process(double delta)
    {
        if (_want == null || _read == null)
        {
            return;
        }

        if (!_started)
        {
            _rested += delta;
            if (_rested >= _restSec && _last is not { IsCompleted: false }) // one at a time: a song scrolled past may still be loading
            {
                _started = true;
                _last = _load = Task.Run(_read);
            }

            return;
        }

        if (_load is { IsCompleted: true } load)
        {
            _load = null;
            if (load.IsCompletedSuccessfully && load.Result is { } ready)
            {
                _playing = ready;
                _round = 0;
                GD.Print($"[preview] {ready.Seconds:0}s from {ready.From:0.0}s");
                Play(ready);
            }
            else
            {
                Over = (_want, false);
                if (load.Exception != null)
                {
                    GD.Print($"[preview] {load.Exception.GetBaseException().Message}");
                }
            }
        }

        if (_playing is not { } on)
        {
            return;
        }

        _left -= delta;
        if (_left <= FadeOutSec * 3 && _left + delta > FadeOutSec * 3)
        {
            FadeOut(FadeOutSec * 3);
        }

        if (_left <= -0.8 && Over == null)
        {
            if (++_round < _rounds)
            {
                Play(on);
            }
            else
            {
                Over = (_want, true);
            }
        }
    }

    private void Play(Loaded ready)
    {
        _tween?.Kill();
        _player.Stream = ready.Stream;
        _player.VolumeDb = SilentDb;
        _player.Play((float)ready.From);
        _left = ready.Seconds;
        _tween = CreateTween();
        _tween.TweenProperty(_player, "volume_db", VolumeDb, FadeInSec).SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
    }

    private void FadeOut(float seconds = FadeOutSec)
    {
        _tween?.Kill();
        if (!_player.Playing)
        {
            return;
        }

        _tween = CreateTween();
        _tween.TweenProperty(_player, "volume_db", SilentDb, seconds).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        _tween.TweenCallback(Callable.From(() =>
        {
            _player.Stop();
            if (_playing == null)
            {
                _player.Stream = null; // let the song's audio go
            }
        }));
    }

    /// <summary>Off the main thread: read the files and make one stream of them.</summary>
    private static Loaded? Make(PreviewPlan? plan, double lengthSec, double seconds)
    {
        if (plan == null)
        {
            return null;
        }

        var streams = new List<(AudioStream Stream, bool FromStart)>();
        foreach (var (audio, fromStart) in plan.Read(lengthSec, seconds))
        {
            if (LocalAudioBridge.StreamOf(audio) is { } stream)
            {
                streams.Add((stream, fromStart));
            }
        }

        // Decoded stems hold only the stretch, the others the whole song: a mix of both (rare) plays the whole ones.
        if (streams.Any(s => !s.FromStart))
        {
            streams.RemoveAll(s => s.FromStart);
        }

        if (streams.Count == 0)
        {
            return null;
        }

        var length = streams.Max(s => s.Stream.GetLength());
        var from = streams[0].FromStart ? 0 : plan.StartIn(length);
        var sync = new AudioStreamSynchronized { StreamCount = Math.Min(streams.Count, LocalAudioBridge.MaxStems) };
        for (var i = 0; i < sync.StreamCount; i++)
        {
            sync.SetSyncStream(i, streams[i].Stream);
        }

        return new Loaded(sync, from, Math.Min(seconds, length - from));
    }
}
