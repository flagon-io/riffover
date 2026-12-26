using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Riffover.Bridge;

/// <summary>
/// Plays a song inside the game, no music app needed: a downloaded catalog song, or an imported
/// community song that came with its own audio. It looks to the rest of the game like any other
/// media session: a <see cref="MediaSnapshot"/> with the song, its state and its position, and
/// play / pause / seek / restart commands.
///
/// Every stem (backing track, guitar, bass, drums…) plays through one
/// <see cref="AudioStreamSynchronized"/>, so they start, stop and seek together on the same audio
/// frame and can't drift apart. Stems are named, and a stem can be ducked (<see cref="DuckStem"/>)
/// when the player misses on the part it belongs to. The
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

    /// <summary>How far a part's stem drops when you miss, in dB.</summary>
    private const float DuckDb = -30f;

    /// <summary>Most stems one song can have (AudioStreamSynchronized's limit is 32).</summary>
    public const int MaxStems = 32;

    private readonly int _mainThread = System.Environment.CurrentManagedThreadId;
    private readonly ConcurrentQueue<Action> _pending = new();

    private AudioStreamPlayer _player = null!;
    private AudioStreamSynchronized? _stream;
    private string[] _stems = Array.Empty<string>();
    private float[] _stemDb = Array.Empty<float>();
    private readonly HashSet<string> _ducked = new(StringComparer.OrdinalIgnoreCase);
    private string _title = "", _artist = "";
    private double _duration;
    private PlaybackState _state = PlaybackState.Unknown;
    private double _heldAt; // position while paused or stopped
    private volatile MediaSnapshot _snap = MediaSnapshot.None;
    private ulong _snapFrame = ulong.MaxValue;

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
        _player = new AudioStreamPlayer { Name = "LocalSong", Bus = SongBus() };
        AddChild(_player);
    }

    private const string BusName = "Song";

    /// <summary>
    /// The song's own bus, sending to Master, with a pitch shifter that's on only while the song plays at
    /// another speed: the player's pitch scale changes the speed and the pitch, and the shifter puts the pitch back.
    /// </summary>
    private static string SongBus()
    {
        if (AudioServer.GetBusIndex(BusName) < 0)
        {
            AudioServer.AddBus();
            var bus = AudioServer.BusCount - 1;
            AudioServer.SetBusName(bus, BusName);
            AudioServer.SetBusSend(bus, "Master");
            AudioServer.AddBusEffect(bus, new AudioEffectPitchShift { PitchScale = 1, FftSize = AudioEffectPitchShift.FftSizeEnum.Size2048 });
            AudioServer.SetBusEffectEnabled(bus, 0, false);
        }

        return BusName;
    }

    private double _rate = 1;

    private const int ShifterSamples = 2048;

    /// <summary>
    /// How long a sound takes from the mix to the speakers: the output's latency and, at any speed but the recorded one, the
    /// pitch shifter's. It can only work on a whole window of sound, so everything comes out a window late (measured: 46 ms at 44.1 kHz).
    /// </summary>
    public double DelaySec => AudioServer.GetOutputLatency() + (_rate != 1 ? ShifterSamples / AudioServer.GetMixRate() : 0);

    /// <summary>
    /// Playback speed (1 = as recorded), at the same pitch. Main thread. Takes effect at once, playing or not;
    /// positions stay in song seconds.
    /// </summary>
    public double Rate
    {
        get => _rate;
        set
        {
            var rate = Math.Clamp(value, 0.25, 2);
            if (rate == _rate)
            {
                return;
            }

            _rate = rate;
            if (_player != null)
            {
                _player.PitchScale = (float)rate;
            }

            var bus = AudioServer.GetBusIndex(BusName);
            if (bus >= 0 && AudioServer.GetBusEffect(bus, 0) is AudioEffectPitchShift shift)
            {
                shift.PitchScale = (float)(1 / rate);
                AudioServer.SetBusEffectEnabled(bus, 0, rate != 1);
            }
        }
    }

    public void Start()
    {
    }

    /// <summary>
    /// Load a downloaded song paused at 0:00: the backing track and, when there is one, the
    /// guitar stem (Ogg Vorbis files). Main thread. False (with <see cref="LastError"/>) if a file won't load.
    /// </summary>
    public bool Load(string title, string artist, double durationSec, string songPath, string? guitarPath)
    {
        try
        {
            var song = AudioStreamOggVorbis.LoadFromFile(songPath);
            if (song == null)
            {
                Unload();
                LastError = "The song's audio couldn't be read.";
                return false;
            }

            var stems = new List<(string, AudioStream)> { ("song", song) };
            if (!string.IsNullOrEmpty(guitarPath) && AudioStreamOggVorbis.LoadFromFile(guitarPath) is { } guitar)
            {
                stems.Add(("guitar", guitar));
            }

            return Load(title, artist, durationSec, stems);
        }
        catch (Exception ex)
        {
            Unload();
            LastError = $"The song's audio couldn't be read: {ex.Message}";
            GD.PrintErr($"[local] {LastError}");
            return false;
        }
    }

    /// <summary>
    /// Load a song paused at 0:00 from named stems (two files of one stem, like drums_1 and
    /// drums_2, share its name and duck together). Main thread. <paramref name="durationSec"/> 0
    /// uses the longest stem's length.
    /// </summary>
    public bool Load(string title, string artist, double durationSec, IReadOnlyList<(string Stem, AudioStream Stream)> stems)
    {
        Unload();
        if (stems.Count == 0)
        {
            LastError = "The song has no audio.";
            return false;
        }

        var list = stems.Take(MaxStems).ToList();
        var sync = new AudioStreamSynchronized { StreamCount = list.Count };
        for (var i = 0; i < list.Count; i++)
        {
            sync.SetSyncStream(i, list[i].Stream);
            sync.SetSyncStreamVolume(i, 0);
        }

        _stream = sync;
        _stems = list.Select(s => s.Stem).ToArray();
        _stemDb = new float[list.Count];
        _ducked.Clear();
        _player.Stream = sync;
        _title = title;
        _artist = artist;
        var length = list.Max(s => s.Stream.GetLength());
        _duration = durationSec > 0 ? durationSec : length;
        _state = PlaybackState.Paused;
        _heldAt = 0;
        LastError = null;
        _snapFrame = ulong.MaxValue;
        GD.Print($"[local] loaded {artist} - {title} ({length:0.0}s; {string.Join(", ", _stems)})");
        return true;
    }

    /// <summary>
    /// An audio stream from a stem read into memory (<see cref="Charts.Import.SongAudio"/>):
    /// Ogg Vorbis, MP3 or WAV from its bytes, Opus from its decoded PCM. Main thread. Null if the
    /// format isn't one Godot can play.
    /// </summary>
    public static AudioStream? StreamOf(Charts.Import.StemAudio stem)
    {
        if (stem.Pcm is { } pcm)
        {
            var data = new byte[pcm.Length * 2];
            Buffer.BlockCopy(pcm, 0, data, 0, data.Length);
            return new AudioStreamWav
            {
                Format = AudioStreamWav.FormatEnum.Format16Bits,
                MixRate = Audio.OpusFile.SampleRate,
                Stereo = true,
                Data = data,
            };
        }

        var bytes = stem.Encoded!;
        return stem.Source.Extension switch
        {
            ".ogg" => AudioStreamOggVorbis.LoadFromBuffer(bytes),
            ".mp3" => new AudioStreamMP3 { Data = bytes },
            ".wav" => AudioStreamWav.LoadFromBuffer(bytes),
            _ => null,
        };
    }

    /// <summary>Stop and forget the song. Main thread.</summary>
    public void Unload()
    {
        Rate = 1;
        if (_player != null)
        {
            _player.Stop();
            _player.Stream = null;
        }

        _stream = null;
        _stems = Array.Empty<string>();
        _stemDb = Array.Empty<float>();
        _ducked.Clear();
        _state = PlaybackState.Unknown;
        _snap = MediaSnapshot.None;
        _snapFrame = ulong.MaxValue;
    }

    /// <summary>Lower a stem (a miss on its part) or bring it back (a hit). Main thread. A stem the song doesn't have is ignored.</summary>
    public void DuckStem(string stem, bool duck)
    {
        if (duck)
        {
            _ducked.Add(stem);
        }
        else
        {
            _ducked.Remove(stem);
        }
    }

    /// <summary>Bring every stem back to full volume. Main thread.</summary>
    public void UnduckAll() => _ducked.Clear();

    /// <summary>The song's stems, by name (repeats for numbered files of one stem).</summary>
    public IReadOnlyList<string> Stems => _stems;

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
        for (var i = 0; i < _stems.Length; i++)
        {
            var ducked = _ducked.Contains(_stems[i]);
            var target = ducked ? DuckDb : 0f;
            var rate = ducked ? 400f : 150f; // dB per second
            var db = _stemDb[i];
            var next = db < target ? Math.Min(target, db + rate * (float)delta) : Math.Max(target, db - rate * (float)delta);
            if (next != db)
            {
                _stemDb[i] = next;
                _stream.SetSyncStreamVolume(i, next);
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

        // The time since the mix and the output latency are real seconds: in song seconds they're scaled by the speed.
        return _player.GetPlaybackPosition() + (AudioServer.GetTimeSinceLastMix() - DelaySec) * _rate;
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
