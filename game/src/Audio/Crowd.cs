using Godot;

namespace Riffover.Audio;

/// <summary>
/// The audience. Plays through Godot's own audio output, alongside your music app.
///
/// Uses procedural placeholders from <see cref="Synth"/> unless real files exist at
/// res://assets/audio/{murmur,roar,cheer,groan,click,click_accent}.{ogg,wav}.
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
    private AudioStream _roar = null!, _cheer = null!, _groan = null!, _tick = null!, _tickAccent = null!;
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
        _murmur = AddPlayer("Murmur", Load("murmur") ?? Synth.Murmur());
        _oneShot = AddPlayer("OneShot", null);
        _reaction = AddPlayer("Reaction", null);
        _click = AddPlayer("Click", null);
        _sfx = AddPlayer("Sfx", null);
        _sfx.MaxPolyphony = 4;

        _roar = Load("roar") ?? Synth.Roar();
        _cheer = Load("cheer") ?? Synth.Cheer();
        _groan = Load("groan") ?? Synth.Groan();
        _tick = Load("click") ?? Synth.Click(accent: false);
        _tickAccent = Load("click_accent") ?? Synth.Click(accent: true);
        _miss = Load("miss") ?? Synth.Miss();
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
        PlayOn(_oneShot, _roar, -2f);
    }

    public void Cheer() => PlayOn(_reaction, _cheer, -3f);

    public void Groan() => PlayOn(_reaction, _groan, -4f);

    public void Click(bool accent) => PlayOn(_click, accent ? _tickAccent : _tick, 2f, duck: false);

    private void PlayOn(AudioStreamPlayer player, AudioStream stream, float extraDb, bool duck = true)
    {
        if (duck && VolumeDb <= SilentDb + 1)
        {
            return; // crowd turned off (UI and count-in sounds still play)
        }

        player.Stream = stream;
        player.VolumeDb = duck ? VolumeDb + extraDb + (_inSong ? InSongDb : 0f) : extraDb;
        player.Play();
    }
}
