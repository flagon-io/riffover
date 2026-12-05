using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.Audio;

/// <summary>
/// The audience. Plays through Godot's own audio output, alongside your music app.
///
/// Real recordings from res://assets/audio (see its README and CREDITS.txt), with procedural
/// placeholders from <see cref="Synth"/> for any that aren't there: a looping murmur before songs,
/// a roar for Surge and big finishes, cheers for streaks and solos, applause at the end scaled to
/// how the set went, a groan for lost streaks. Numbered variants (cheer_2.ogg, roar_2.ogg ...) are
/// picked at random, never the same one twice running, a touch above or below pitch, so a crowd
/// doesn't sound like one clip on repeat. Bigger moments layer the sounds (a roar under a cheer).
///
/// Keep crowd sounds out of the song body: the learn pass records the system mix.
/// </summary>
public partial class Crowd : Node
{
    private const float SilentDb = -60f;

    private AudioStreamPlayer _murmur = null!;
    private AudioStreamPlayer _oneShot = null!;
    private AudioStreamPlayer _reaction = null!;
    private AudioStreamPlayer _click = null!;
    private AudioStreamPlayer _sfx = null!;
    private AudioStreamPlayer _layer = null!;
    private AudioStream[] _roar = null!, _cheer = null!, _groan = null!, _applause = null!;
    private AudioStream _tick = null!, _tickAccent = null!;
    private readonly Dictionary<AudioStream[], int> _lastPick = new();
    private readonly RandomNumberGenerator _rng = new();
    private AudioStream _miss = null!, _move = null!, _confirm = null!, _back = null!;
    private Tween? _murmurTween;
    private Tween? _duckTween;

    // While the song plays the crowd sits well under it: reactions only, and quietly.
    private bool _inSong;
    private const float InSongDb = -14f;

    /// <summary>Overall crowd volume in dB (0 = as authored).</summary>
    public float VolumeDb { get; set; } = -4f;

    public override void _Ready()
    {
        var murmur = Load("murmur") ?? Synth.Murmur();
        if (murmur is AudioStreamOggVorbis ogg)
        {
            ogg.Loop = true; // the bed is cut to loop seamlessly
        }

        _murmur = AddPlayer("Murmur", murmur);
        _layer = AddPlayer("Layer", null);
        _oneShot = AddPlayer("OneShot", null);
        _reaction = AddPlayer("Reaction", null);
        _click = AddPlayer("Click", null);
        _sfx = AddPlayer("Sfx", null);
        _sfx.MaxPolyphony = 4;

        _roar = LoadAll("roar", () => Synth.Roar());
        _cheer = LoadAll("cheer", () => Synth.Cheer());
        _groan = LoadAll("groan", () => Synth.Groan());
        _applause = LoadAll("applause", () => Synth.Cheer());
        _tick = Load("click") ?? Synth.Click(accent: false);
        _tickAccent = Load("click_accent") ?? Synth.Click(accent: true);
        _miss = Load("miss") ?? Synth.Miss();
        var real = new List<string>();
        foreach (var name in new[] { "murmur", "roar", "cheer", "groan", "applause", "click", "click_accent", "miss" })
        {
            real.Add(Load(name) != null ? name : $"({name})");
        }

        GD.Print($"[crowd] sounds: {string.Join(", ", real)} (bracketed: procedural placeholder)");
        _move = Synth.Blip(880f, 0.045f);
        _confirm = Synth.Blip(1320f, 0.09f);
        _back = Synth.Blip(520f, 0.07f);
    }

    /// <summary>
    /// The song is starting: fade the intro roar and murmur out fast so the first notes are
    /// heard, and keep reactions quiet until <see cref="SongEnded"/>.
    /// </summary>
    public void SongStarted(float fade = 0.5f)
    {
        _inSong = true;
        StopMurmur(fade);
        if (_oneShot.Playing)
        {
            _duckTween?.Kill();
            _duckTween = CreateTween();
            _duckTween.TweenProperty(_oneShot, "volume_db", SilentDb, fade);
            _duckTween.TweenCallback(Callable.From(() => _oneShot.Stop()));
        }
    }

    public void SongEnded() => _inSong = false;

    public void Miss() => PlayOn(_sfx, _miss, -10f, duck: false);

    public void MenuMove() => PlayOn(_sfx, _move, -14f, duck: false);

    public void MenuConfirm() => PlayOn(_sfx, _confirm, -12f, duck: false);

    public void MenuBack() => PlayOn(_sfx, _back, -12f, duck: false);

    private AudioStreamPlayer AddPlayer(string name, AudioStream? stream)
    {
        var player = new AudioStreamPlayer { Name = name, Stream = stream };
        AddChild(player);
        return player;
    }

    private static AudioStream? Load(string name)
    {
        foreach (var ext in new[] { "ogg", "wav" })
        {
            var path = $"res://assets/audio/{name}.{ext}";
            if (ResourceLoader.Exists(path))
            {
                return GD.Load<AudioStream>(path);
            }
        }

        return null;
    }

    /// <summary>A sound and its numbered variants (name, name_2 ... name_9), or the placeholder.</summary>
    private static AudioStream[] LoadAll(string name, Func<AudioStream> placeholder)
    {
        var all = new List<AudioStream>();
        if (Load(name) is { } first)
        {
            all.Add(first);
        }

        for (var i = 2; i <= 9 && Load($"{name}_{i}") is { } more; i++)
        {
            all.Add(more);
        }

        return all.Count > 0 ? all.ToArray() : new[] { placeholder() };
    }

    /// <summary>One of the variants, not the one played last time.</summary>
    private AudioStream Pick(AudioStream[] set)
    {
        var last = _lastPick.GetValueOrDefault(set, -1);
        var i = set.Length == 1 ? 0 : (last + 1 + _rng.RandiRange(0, set.Length - 2)) % set.Length;
        _lastPick[set] = i;
        return set[i];
    }

    public void StartMurmur(float fadeIn = 1.5f)
    {
        _murmurTween?.Kill();
        if (!_murmur.Playing)
        {
            _murmur.VolumeDb = SilentDb;
            _murmur.Play();
        }

        _murmurTween = CreateTween();
        _murmurTween.TweenProperty(_murmur, "volume_db", VolumeDb - 8f, fadeIn);
    }

    public void StopMurmur(float fadeOut = 1.0f)
    {
        if (!_murmur.Playing)
        {
            return;
        }

        _murmurTween?.Kill();
        _murmurTween = CreateTween();
        _murmurTween.TweenProperty(_murmur, "volume_db", SilentDb, fadeOut);
        _murmurTween.TweenCallback(Callable.From(() => _murmur.Stop()));
    }

    public void Roar()
    {
        _duckTween?.Kill();
        PlayOn(_oneShot, Pick(_roar), -2f);
    }

    /// <summary>A cheer; <paramref name="size"/> 0..1 (a 25-note streak is small, a perfect solo is 1) sets how loud, and big ones get a roar under them.</summary>
    public void Cheer(float size = 0.5f)
    {
        PlayOn(_reaction, Pick(_cheer), -6f + 4f * Math.Clamp(size, 0, 1));
        if (size >= 0.8f)
        {
            PlayOn(_layer, Pick(_roar), -9f);
        }
    }

    public void Groan() => PlayOn(_reaction, Pick(_groan), -4f);

    /// <summary>
    /// The end of a set: applause as big as the performance (0..1, the accuracy), a roar on top of a
    /// great one; a groan and a few polite claps for a rough one.
    /// </summary>
    public void Applause(float performance)
    {
        var p = Math.Clamp(performance, 0, 1);
        if (p < 0.4f)
        {
            Groan();
            PlayOn(_layer, Pick(_applause), -16f);
            return;
        }

        PlayOn(_layer, Pick(_applause), -12f + 12f * (p - 0.4f) / 0.6f);
        if (p >= 0.7f)
        {
            Roar();
        }
    }

    public void Click(bool accent) => PlayOn(_click, accent ? _tickAccent : _tick, 2f, duck: false);

    private void PlayOn(AudioStreamPlayer player, AudioStream stream, float extraDb, bool duck = true)
    {
        if (duck && VolumeDb <= SilentDb + 1)
        {
            return; // crowd turned off (UI and count-in sounds still play)
        }

        player.Stream = stream;
        player.PitchScale = duck ? _rng.RandfRange(0.96f, 1.04f) : 1f; // a crowd never sounds the same twice
        player.VolumeDb = duck ? VolumeDb + extraDb + (_inSong ? InSongDb : 0f) : extraDb;
        player.Play();
    }
}
