using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Riffover.Charts;
using Riffover.Explore;

namespace Riffover.Game;

/// <summary>Whose run to race: nobody's, this PC's best on the part, or the friend's just above it.</summary>
public enum Rival
{
    Off,
    Best,
    Friend,
}

public enum BindingKind
{
    Button,
    Axis,
}

/// <summary>A joypad input: a button index, or an axis pushed past a threshold in one direction.</summary>
public sealed class JoyBinding
{
    public BindingKind Kind { get; set; }
    public int Index { get; set; }

    /// <summary>For axes: +1 or -1.</summary>
    public int Sign { get; set; } = 1;

    public static JoyBinding Button(int index) => new() { Kind = BindingKind.Button, Index = index };

    public static JoyBinding Axis(int index, int sign) => new() { Kind = BindingKind.Axis, Index = index, Sign = sign };

    public override string ToString() => Kind == BindingKind.Button ? $"btn {Index}" : $"axis {Index}{(Sign > 0 ? "+" : "-")}";
}

public sealed class GuitarBindings
{
    /// <summary>
    /// Defaults match Xbox 360-style guitars through XInput:
    /// green=A, red=B, yellow=Y, blue=X, orange=LB, strum=d-pad up/down.
    /// Anything else: press B on the title screen to run the binding wizard.
    /// </summary>
    public List<JoyBinding> Frets { get; set; } = new()
    {
        JoyBinding.Button((int)JoyButton.A),
        JoyBinding.Button((int)JoyButton.B),
        JoyBinding.Button((int)JoyButton.Y),
        JoyBinding.Button((int)JoyButton.X),
        JoyBinding.Button((int)JoyButton.LeftShoulder),
    };

    public List<JoyBinding> Strum { get; set; } = new()
    {
        JoyBinding.Button((int)JoyButton.DpadUp),
        JoyBinding.Button((int)JoyButton.DpadDown),
    };
}

/// <summary>A joypad drum kit's pads, by drum lane: the kick, then red, yellow, blue and green (<see cref="DrumPads"/>).</summary>
public sealed class DrumBindings
{
    /// <summary>The usual layout of drum kits for Xbox 360: the pedal on the left bumper, pads on B, Y, X and A. The wizard rebinds it.</summary>
    public List<JoyBinding> Pads { get; set; } = DrumPads.JoypadLayout.Select(JoyBinding.Button).ToList();
}

/// <summary>Persisted to user://settings.json.</summary>
public sealed class Settings
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new DifficultyJsonConverter(), new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static string FilePath => ProjectSettings.GlobalizePath("user://settings.json");

    /// <summary>
    /// How late the audio reaches your ears relative to the position your music app reports,
    /// in ms. Raise it if notes feel early (Bluetooth headphones: try 150-250).
    /// </summary>
    public double AudioOffsetMs { get; set; }

    /// <summary>
    /// How far ahead the highway is drawn, in ms, on top of one screen refresh with VSync: raise it if gems reach the
    /// line after the beat you hear (TVs often need 30 to 100). Judging isn't affected; that's <see cref="AudioOffsetMs"/>.
    /// </summary>
    public double VideoOffsetMs { get; set; }

    /// <summary>The offsets were set on purpose: CALIBRATE, FIX MY TIMING, or by hand. Until then Settings says calibration isn't done.</summary>
    public bool Calibrated { get; set; }

    /// <summary>The first-time setup (screen, controller, calibration) has been finished or skipped, so it doesn't open by itself again.</summary>
    public bool SetupDone { get; set; }

    /// <summary>The build that ran last (0: none, or only local ones), so an update can show what's new once.</summary>
    public int LastBuild { get; set; }

    /// <summary>LEARN TO PLAY was played through, so it's no longer offered (it stays in Settings → HELP).</summary>
    public bool TutorialDone { get; set; }

    /// <summary>
    /// How long a music app takes to actually start audio after we tell it to play. The default
    /// for any app without its own value in <see cref="PlayLatencyByApp"/>.
    /// </summary>
    public double PlayLatencyMs { get; set; } = 150;

    /// <summary>Per-app start delays, keyed by <see cref="Bridge.PlayerApps.Key"/> (the app's exe or package name, lowercased).</summary>
    public Dictionary<string, double> PlayLatencyByApp { get; set; } = new();

    /// <summary>
    /// Follow only this app's media session (its SourceAppUserModelId), or null to follow
    /// whatever Windows considers the current session.
    /// </summary>
    public string? PinnedPlayerAppId { get; set; }

    /// <summary>The last guitar difficulty picked (the default the next time).</summary>
    public Difficulty Difficulty { get; set; } = Difficulty.Medium;

    /// <summary>
    /// The last instrument picked, by its chart key ("drums"). Kept as text so a settings file
    /// from a newer build, naming an instrument this one doesn't know, still loads.
    /// </summary>
    [JsonPropertyName("instrument")]
    public string InstrumentKey { get; set; } = Chart.Key(Instrument.Guitar);

    [JsonIgnore]
    public Instrument Instrument
    {
        get => Enum.TryParse<Instrument>(InstrumentKey, ignoreCase: true, out var i) ? i : Instrument.Guitar;
        set => InstrumentKey = Chart.Key(value);
    }

    /// <summary>The last difficulty picked on each instrument other than guitar, by chart key (unknown keys are kept).</summary>
    public Dictionary<string, Difficulty> PartDifficulty { get; set; } = new();

    public Difficulty DifficultyOf(Instrument instrument) =>
        instrument == Instrument.Guitar ? Difficulty : PartDifficulty.GetValueOrDefault(Chart.Key(instrument), Difficulty.Medium);

    /// <summary>The part offered first: the last one played.</summary>
    public Part LastPart => new(Instrument, DifficultyOf(Instrument));

    /// <summary>Remember a pick as the default for next time, and save.</summary>
    public void Remember(Part part)
    {
        Instrument = part.Instrument;
        if (part.Instrument == Instrument.Guitar)
        {
            Difficulty = part.Difficulty;
        }
        else
        {
            PartDifficulty[Chart.Key(part.Instrument)] = part.Difficulty;
        }

        Save();
    }

    /// <summary>Settings → NOTES &amp; HIGHWAY and the pause menu's MY HIGHWAY: how each seat's highway looks, player 1 first.</summary>
    public List<PlayerLook> Looks { get; set; } = PlayerLook.Seats(null, Lobby.MaxSeats);

    /// <summary>Settings → DISPLAY → LESS FLASHING.</summary>
    public bool LessFlash { get; set; }

    /// <summary>Settings → DISPLAY → LESS MOTION.</summary>
    public bool LessMotion { get; set; }

    public float CrowdVolumeDb { get; set; } = -4f;

    /// <summary>How the crowd's excitement spreads as you play well (Settings → CROWD REACTS).</summary>
    public Riffover.Stage.CrowdProgression CrowdMode { get; set; } = Riffover.Stage.CrowdProgression.Ripple;

    /// <summary>Settings → DISPLAY → GRAPHICS: a preset (AUTO by default) and each setting. See <see cref="GraphicsConfig"/>.</summary>
    public GraphicsConfig Graphics { get; set; } = new();

    /// <summary>
    /// Imported songs that came with their own audio stems play that audio in Riffover's own
    /// player (with your part dropping out when you miss), even when your music app has the song
    /// too. Off: always follow the music app. See docs/importing-charts.md.
    /// </summary>
    public bool PreferSongAudio { get; set; } = true;

    /// <summary>What a vocal part is sung with: "mic" (a microphone) or "virtual" (the virtual singer, for trying vocals with none).</summary>
    public string VoiceInput { get; set; } = "mic";

    /// <summary>The microphone to use, by the name the OS gives it; null for the system default.</summary>
    public string? MicDevice { get; set; }

    /// <summary>How late the microphone hears, in ms (Settings → CONTROLLERS → MICROPHONE → CALIBRATE MIC measures it).</summary>
    public int MicDelayMs { get; set; } = 30;

    /// <summary>
    /// Folders of community charts to import (song folders with song.ini and notes.chart or
    /// notes.mid, and .sng files), scanned at startup and on Rescan. See docs/importing-charts.md.
    /// </summary>
    public List<string> SongFolders { get; set; } = new();

    /// <summary>
    /// Settings → SONGS &amp; MUSIC → SHARE MY SONGS: run Riffover's song server (downloaded only when the player turns
    /// this on) and share the songs folders through Riffover with people who follow them and anyone with their code.
    /// </summary>
    public bool ShareSongs { get; set; }

    /// <summary>Share codes of people the player follows whose songs they chose not to see in EXPLORE.</summary>
    public List<string> HiddenShares { get; set; } = new();

    /// <summary>Settings → PRIVACY → SHOW FRIENDS I'M ONLINE: friends (people who follow each other) see when the player is online, playing or in a room.</summary>
    public bool ShowOnline { get; set; } = true;

    /// <summary>
    /// Who can join rooms this player opens: true, friends from their FRIENDS list as well as anyone with the code; false,
    /// only people with the code (friends don't see the room). Rooms are never public.
    /// </summary>
    public bool RoomFriendsJoin { get; set; } = true;

    /// <summary>How rooms this player hosts play: false, one band (results together); true, head to head (a winner).</summary>
    public bool RoomVersus { get; set; }

    /// <summary>Where the last chart export went (the export folder picker opens there).</summary>
    public string? ExportFolder { get; set; }

    /// <summary>
    /// DEV FLAG, not shown in the settings menu. Off (the default): the learn pass's audio stays
    /// in memory and is discarded; nothing is written. On: each pass's audio is also saved as a
    /// WAV under %TEMP%\Riffover\recordings (local only), for debugging the chart generator. Set "keepRecordings": true in
    /// user://settings.json by hand.
    /// </summary>
    public bool KeepRecordings { get; set; }

    /// <summary>
    /// Keyboard default: pressing a fret key hits the note (no strum needed).
    /// Guitars always require a strum. Toggle with T.
    /// </summary>
    public bool KeyboardTapMode { get; set; } = true;

    public GuitarBindings Guitar { get; set; } = new();

    /// <summary>Joypad drum kits' pads (Settings → BIND DRUMS on a joypad kit).</summary>
    public DrumBindings Drums { get; set; } = new();

    /// <summary>USB-MIDI kits mapped with Settings → BIND DRUMS: by the kit's MIDI name, each note it sends and its drum lane. Unlisted notes use General MIDI.</summary>
    public Dictionary<string, Dictionary<int, int>> DrumKits { get; set; } = new();

    /// <summary>
    /// Settings → LOCAL PLAYERS: up to three more guitars (or the keyboard, when player 1 isn't on it) can join
    /// on part select. Off: every device plays as player 1 and nobody is asked to join.
    /// </summary>
    public bool LocalPlayers { get; set; } = true;

    /// <summary>
    /// Explore's sources (Settings → EXPLORE SOURCES): Riffover's own, preinstalled (it can be turned off, and is
    /// always restorable), plus any the player added. Cleaned up on load by <see cref="SourceList.Sanitize"/>.
    /// </summary>
    public List<SourceConfig> Sources { get; set; } = SourceList.Defaults();

    public Leniency Leniency { get; set; } = Leniency.Standard;

    /// <summary>YOUR SHOW → VENUE: where songs are played off tour, or null for a different one each song.</summary>
    public VenueSize? Venue { get; set; } = VenueSize.Arena;

    /// <summary>SORT SONGS on the setlist, and whether it's turned round.</summary>
    public SongSort SongSort { get; set; } = SongSort.Artist;

    public bool SongSortReversed { get; set; }

    /// <summary>YOUR SHOW → BIG SCREENS: the song's cover or background on the stage's screens.</summary>
    public bool ArtOnScreens { get; set; } = true;

    /// <summary>HIT FEEL's numbers when they aren't the standard ones.</summary>
    public HitFeel? Feel { get; set; }

    /// <summary>The feel this PC plays with, in range whatever the file says.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public HitFeel HitFeel => Feel?.Clean() ?? HitFeel.Standard;

    /// <summary>
    /// No fail: play to the end however the crowd meter goes. Off in every build until the player turns it on
    /// (null: never chosen, so off).
    /// </summary>
    public bool? NoFail { get; set; }

    /// <summary>
    /// Settings → EXPLORE SOURCES → LOCAL PROXY. Off (the default): Explore never connects to a local address, including a
    /// proxy on this PC or the network (office networks, VPN tools), so a source can't reach devices on your network.
    /// On, set by the player: Explore may connect to the system proxy even when it's local. Source links that point at
    /// local addresses stay blocked either way.
    /// </summary>
    public bool AllowLocalProxy { get; set; }

    /// <summary>Settings → SOUND → SONG PREVIEWS: resting on a song in the setlist plays a bit of it, if it has its own audio.</summary>
    public bool SongPreviews { get; set; } = true;

    /// <summary>Settings → SOUND → MENU MUSIC: the player's own songs play in the menus, and the song just played on its results.</summary>
    public bool MenuMusic { get; set; } = true;

    /// <summary>Settings → SOUND → MENU VOLUME: how loud both are, in percent (<see cref="Game.MenuMusic.Volumes"/>).</summary>
    public int MenuVolume { get; set; } = 50;

    /// <summary>Part select → MODIFIERS → RACE: the run your score is compared with as you play.</summary>
    public Rival Race { get; set; } = Rival.Best;

    /// <summary>Short click/clunk sounds on misses and overstrums.</summary>
    public bool MissSounds { get; set; } = true;

    /// <summary>
    /// Settings → PRIVACY → CRASH REPORTS: send a report to Sentry when the game crashes or hits an error
    /// (<see cref="Platform.CrashReports"/>). On by default; off sends nothing.
    /// </summary>
    public bool CrashReports { get; set; } = true;

    /// <summary>
    /// Settings → PRIVACY → USAGE COUNTS: once a day, count that the game was opened and a song was played, with no ID
    /// (<see cref="Platform.UsageCounts"/>). On by default; off sends nothing.
    /// </summary>
    public bool UsageCounts { get; set; } = true;

    /// <summary>The main menu has said that the game counts, and where to turn it off. Nothing is sent before.</summary>
    public bool UsageNoticeShown { get; set; }

    /// <summary>The last UTC days that were counted ("2026-12-30"), or "".</summary>
    public string UsageOpenedDay { get; set; } = "";

    public string UsagePlayedDay { get; set; } = "";

    /// <summary>AUTO SURGE: Surge goes on by itself once it's ready, at a busy part of the song (see <see cref="AutoSurge"/>).</summary>
    public bool AutoSurge { get; set; }

    /// <summary>The start delay for an app (by <see cref="Bridge.PlayerApps.Key"/>), or the default.</summary>
    public double PlayLatencyFor(string appKey) =>
        appKey.Length > 0 && PlayLatencyByApp.TryGetValue(appKey, out var ms) ? ms : PlayLatencyMs;

    /// <summary>Sets the start delay for one app, or the default when no app is known.</summary>
    public void SetPlayLatency(string appKey, double ms)
    {
        if (appKey.Length == 0)
        {
            PlayLatencyMs = ms;
        }
        else
        {
            PlayLatencyByApp[appKey] = ms;
        }
    }

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new Settings();
                loaded.Sources = SourceList.Sanitize(loaded.Sources);
                loaded.Graphics = (loaded.Graphics ?? new GraphicsConfig()).Sanitized();
                loaded.FillMissing();
                // Offsets from before these were kept: whoever set them has been through this already.
                loaded.Calibrated |= loaded.AudioOffsetMs != 0 || loaded.VideoOffsetMs != 0;
                loaded.SetupDone |= loaded.Calibrated;
                return loaded;
            }
        }
        catch (Exception ex)
        {
            // Keep the unreadable file (guitar bindings and all) instead of overwriting it on the next save.
            var backup = $"{FilePath}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            try
            {
                File.Copy(FilePath, backup, overwrite: false);
            }
            catch
            {
                // best effort
            }

            GD.PrintErr($"Settings unreadable, using defaults (old file kept as {Path.GetFileName(backup)}): {ex.Message}");
        }

        return new Settings();
    }

    /// <summary>
    /// A hand-edited file can say null for a list (or leave nulls in one): put the defaults back, so
    /// nothing downstream (the guitar bindings above all) meets a null.
    /// </summary>
    private void FillMissing()
    {
        var defaults = new GuitarBindings();
        Guitar ??= defaults;
        Guitar.Frets = Guitar.Frets?.FindAll(b => b != null) is { Count: > 0 } frets ? frets : defaults.Frets;
        Guitar.Strum = Guitar.Strum?.FindAll(b => b != null) is { Count: > 0 } strum ? strum : defaults.Strum;
        var drums = new DrumBindings();
        Drums ??= drums;
        Drums.Pads = Drums.Pads?.FindAll(b => b != null) is { Count: 5 } pads ? pads : drums.Pads;
        DrumKits ??= new();
        PlayLatencyByApp ??= new();
        Looks = PlayerLook.Seats(Looks!, Lobby.MaxSeats);
        PartDifficulty ??= new();
        SongFolders = SongFolders?.FindAll(f => !string.IsNullOrWhiteSpace(f)) ?? new();
        HiddenShares = HiddenShares?.FindAll(c => !string.IsNullOrWhiteSpace(c)) ?? new();
        InstrumentKey ??= Chart.Key(Instrument.Guitar);
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception ex)
        {
            GD.PrintErr($"Couldn't save settings: {ex.Message}");
        }
    }
}
