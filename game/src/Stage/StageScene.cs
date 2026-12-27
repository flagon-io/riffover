using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Game;

namespace Riffover.Stage;

/// <summary>A gem on the runway, in song time.</summary>
/// <param name="Surge">Part of a Surge phrase that can still pay out.</param>
/// <param name="Wobble">A held sustain with the whammy down: the tail waves.</param>
/// <param name="Open">An open note: a violet bar across every lane.</param>
/// <param name="Tap">A tap note: a dark, hollow cap ringed in the lane's color.</param>
/// <param name="Cymbal">Drums: a cymbal, drawn as a wide dome with a bell instead of a pad gem.</param>
/// <param name="Accent">Drums: an accent, a bigger, brighter gem.</param>
/// <param name="Ghost">Drums: a ghost note, a smaller, dimmer gem.</param>
/// <param name="Activation">Drums: the last note of a fill while Surge is ready: hitting it turns Surge on.</param>
public readonly record struct GemView(double T, int Lane, double Len, bool Missed, bool Sustaining, bool Hopo = false, bool Surge = false, bool Wobble = false,
    bool Open = false, bool Tap = false, bool Cymbal = false, bool Accent = false, bool Ghost = false, bool Activation = false);

/// <summary>What a stretch of the highway is marked as.</summary>
public enum ZoneKind
{
    /// <summary>A lane marker (roll, swell, tremolo, trill) on one lane.</summary>
    Lane,

    /// <summary>A drum fill, shown while Surge is ready.</summary>
    Fill,

    /// <summary>A big rock ending: play anything.</summary>
    Ending,

    /// <summary>A solo.</summary>
    Solo,

    /// <summary>One lane of a freestyle solo: play anything.</summary>
    Freestyle,
}

/// <summary>A marked stretch of the highway in song time: a lane (<see cref="Lane"/>) for <see cref="ZoneKind.Lane"/>, the whole width otherwise.</summary>
public readonly record struct StageZone(double T, double Len, ZoneKind Kind, int Lane = 0);

/// <summary>
/// The arena: a port of the website's three.js stage (web/components/stage/Scene.tsx) with the
/// same world layout, colors and shaders. The highway is a raised runway that leaves the stage
/// and runs out over the crowd.
///
/// Two drivers: <see cref="Demo"/> plays the site's procedural riff by itself (menus), otherwise
/// Main feeds the real song each frame through <see cref="SetSong"/> and <see cref="Hit"/>.
/// </summary>
public partial class StageScene : Node3D
{
    // World layout (same numbers as the web scene).
    public const float LaneW = 0.56f;
    public const float BoardW = LaneW * 5 + 0.5f;
    public const float DeckY = 0.9f;
    public const float StrikeZ = 3.0f;
    public const float NearZ = 14f;
    public const float FarZ = -24f;
    public const float Speed = 10f;
    public const float StageFrontZ = -15f;
    private const float ConeLen = 15f;

    private static readonly string[] LaneHex = { "3ddc84", "ff4d5e", "ffd43b", "4dabf7", "ff922b" };
    private static readonly string[] SpotHex = { "ff2e88", "8b5cf6", "ffb22e", "4dd8ff", "8b5cf6", "ff2e88" };
    public static readonly Color[] LaneColors = Array.ConvertAll(LaneHex, h => new Color(h));

    /// <summary>Open notes' violet (the spotlights' purple).</summary>
    public static readonly Color OpenColor = new("8b5cf6");
    private static readonly Color OpenLinear = OpenColor.SrgbToLinear();
    private static readonly Color[] LaneLinear = Array.ConvertAll(LaneHex, h => new Color(h).SrgbToLinear());

    /// <summary>Surge's electric blue-white (linear).</summary>
    private static readonly Color SurgeLinear = new Color("bfe9ff").SrgbToLinear();

    private static readonly Color FogColor = new("0c0814");
    private const float FogDensity = 0.028f;

    public static float LaneX(int lane) => (lane - 2) * LaneW;

    /// <summary>When true the stage plays the built-in demo riff and ignores SetSong.</summary>
    public bool Demo { get; set; } = true;

    /// <summary>
    /// Camera framing: false = the website hero shot (wide, crowd and stage), true = the website's
    /// feature shot centered on the runway, for playing. The camera eases between them.
    /// </summary>
    public bool PlayView { get; set; }

    private float _view;

    // three.js gl_PointSize = size * 220 / depth pixels; as a world-space quad at fov 48 that's
    // about 0.22 world units per unit of size.
    private const float PointScale = 0.22f;

    private readonly DemoSong _demo = new();

    // Song state for this frame.
    private double _time;
    private double _beatLen = DemoSong.Beat;
    private double _beatOrigin;
    private float _energy;
    private float _surgeMeter;
    private bool _surgeOn;
    private float _surgeGlow; // eased 0..1 while Surge is on
    private MultiMesh _gemHalo = null!;
    private readonly float[] _flash = new float[5];
    private readonly bool[] _held = new bool[5];
    private readonly List<GemView> _gems = new();
    private readonly List<StageZone> _zones = new();
    private MultiMesh _zoneStrips = null!;
    private MultiMesh _cymbals = null!;
    private const int MaxZones = 48;
    private IReadOnlyList<double>? _barLines;
    private readonly float[] _barZ = new float[16];

    private Camera3D _camera = null!;
    private Godot.Environment _env = null!;
    private EffectsLevel _effects = EffectsLevel.Full;
    private ShaderMaterial _board = null!;
    private ShaderMaterial _crowdMat = null!;
    private readonly List<ShaderMaterial> _led = new();
    private readonly List<(Node3D Group, ShaderMaterial Cone)> _spots = new();
    private readonly List<(MeshInstance3D Inner, ShaderMaterial InnerMat, ShaderMaterial RingMat)> _frets = new();
    private readonly List<ShaderMaterial> _flames = new();
    private MultiMesh _gemBase = null!, _gemCap = null!, _gemRim = null!, _tails = null!;

    // Render layer lit by the key light: gems and frets only, so the venue keeps its moody lighting.
    private const uint PlayLayer = 2;
    private MultiMesh _bulbs = null!;
    private Vector3[] _bulbPos = Array.Empty<Vector3>();
    private Node3D _dust = null!;
    private SparkPool _sparks = null!;
    private double _clock;

    private const int MaxGems = 128;
    private const int MaxTails = 32;


    /// <summary>Built by the owner with <see cref="Build"/>, a piece a frame, and held back from the camera; otherwise all at once.</summary>
    public bool Staged { get; init; }

    /// <summary>Glow from the first frame on (<see cref="ApplyQuality"/> can change it): the shaders depend on it.</summary>
    public bool GlowAtFirst { get; init; } = true;

    public override void _Ready()
    {
        if (Staged)
        {
            SetProcess(false); // the owner turns it on once everything is built
            return;
        }

        foreach (var _ in Build())
        {
        }
    }

    /// <summary>Builds the stage, stopping after each piece.</summary>
    public IEnumerable<bool> Build()
    {
        _into = this;
        _hw = new Node3D { Name = "Highway" };
        AddChild(_hw);
        if (!HighwayOnly)
        {
            _demo.Hit += lane => Hit(lane);
            _demo.HitOpen += HitOpen;

            BuildEnvironment();
            BuildCamera();
            yield return true;
            BuildVenue();
            yield return true;
            _into = _arena = new Node3D { Name = "Arena" }; // StageScene.Venues.cs hides it in the smaller rooms
            AddChild(_arena);
            BuildLedWall();
            yield return true;
            BuildTruss();
            yield return true;
            _into = this;
            BuildSpotlights();
            yield return true;
        }

        // Everything on the highway goes in _hw, so it can move aside for other seats' highways.
        _into = _hw;
        BuildRunway();
        yield return true;
        BuildFrets();
        yield return true;
        BuildGems();
        yield return true;
        BuildFlames();
        yield return true;
        BuildDrums();
        yield return true;
        BuildShapes();
        yield return true;
        BuildRails();
        yield return true;
        _sparks = new SparkPool(_hw);
        BuildSurge();
        yield return true;
        _into = this;
        if (!HighwayOnly)
        {
            BuildCrowd();
            yield return true;
            BuildBand();
            yield return true;
            BuildDust();
            yield return true;
        }
    }

    // --- Driving -------------------------------------------------------------

    /// <summary>Feed the real song for this frame (ignored while Demo is on).</summary>
    /// <param name="barLines">Song times of the chart's bar lines (from its time signatures); null: one every 4 beats.</param>
    public void SetSong(double songTime, double beatLen, double beatOrigin, IEnumerable<GemView> gems, bool[] held,
        float surgeMeter = 0, bool surgeActive = false, IReadOnlyList<double>? barLines = null)
    {
        _barLines = barLines is { Count: > 0 } ? barLines : null;
        _surgeMeter = surgeMeter;
        _surgeOn = surgeActive;
        _time = songTime;
        _beatLen = Math.Clamp(beatLen, 0.25, 1.5);
        _beatOrigin = beatOrigin;
        Array.Copy(held, _held, 5);
        _gems.Clear();
        _gems.AddRange(gems);
    }

    /// <summary>The marked stretches of the highway for this frame (lanes, fills, endings, solos). Cleared by passing none.</summary>
    public void SetZones(IEnumerable<StageZone> zones)
    {
        _zones.Clear();
        _zones.AddRange(zones);
    }

    /// <summary>A note was hit on this lane: flash the fret, burst sparks, lift the crowd.</summary>
    public void Hit(int lane)
    {
        _flash[lane] = LessFlash ? CalmFlash : 1;
        _energy = Math.Min(1, _energy + 0.18f);
        if (Drums && lane == DrumKickLane)
        {
            for (var p = 1; p <= 4; p++)
            {
                _sparks.Burst(X(p), _laneLin[lane], 5);
            }
        }
        else
        {
            _sparks.Burst(X(lane), _laneLin[lane]);
        }
    }

    /// <summary>An open note was hit: every fret flashes, sparks along the whole strike line.</summary>
    public void HitOpen()
    {
        _energy = Math.Min(1, _energy + 0.18f);
        for (var l = 0; l < 5; l++)
        {
            _flash[l] = LessFlash ? CalmFlash : 0.7f;
            _sparks.Burst(X(l), OpenLinear, 4);
        }
    }

    private double _skipped; // time from main-loop iterations that didn't draw (see FramePacer)

    public override void _Process(double delta)
    {
        if (!FramePacer.DrawThisFrame)
        {
            _skipped += delta;
            return;
        }

        delta += _skipped;
        _skipped = 0;
        var dt = (float)delta;
        _clock += delta;

        if (Demo)
        {
            _demo.Advance(delta);
            _time = _demo.Time;
            _beatLen = DemoSong.Beat;
            _beatOrigin = 0;
            _barLines = null;
            _gems.Clear();
            foreach (var n in _demo.NotesNear())
            {
                if (n.T > _time || n.T + n.Len > _time)
                {
                    _gems.Add(new GemView(n.T, n.Lane, n.Len, false, n.T <= _time && _demo.IsHeld(n.Lane), Open: n.Open, Hopo: n.Hopo));
                }
            }

            for (var l = 0; l < 5; l++)
            {
                _held[l] = _demo.IsHeld(l);
            }
        }

        var decay = MathF.Exp(-dt * 7);
        for (var l = 0; l < 5; l++)
        {
            var sustaining = false;
            foreach (var g in _gems)
            {
                if (g.Lane == l && g.Sustaining)
                {
                    sustaining = true;
                    break;
                }
            }

            _flash[l] = sustaining ? Math.Max(_flash[l] * decay, 0.4f) : _flash[l] * decay;
        }

        _energy *= MathF.Exp(-dt * 2.5f);
        var beatPhase = (float)(((_time - _beatOrigin) / _beatLen % 1.0 + 1.0) % 1.0);

        if (HighwayOnly)
        {
            _camera ??= GetViewport().GetCamera3D();
            if (_camera == null)
            {
                return;
            }
        }
        else
        {
            UpdateCamera();
            UpdateVenue(beatPhase);
            UpdateArt(dt); // StageScene.Art.cs
            if (_arena.Visible)
            {
                UpdateLed(beatPhase);
                UpdateBulbs();
            }

            UpdateSpots(beatPhase);
            UpdateHighways();
        }

        _surgeGlow = Mathf.MoveToward(_surgeGlow, !Demo && _surgeOn ? 1f : 0f, dt * 3f);
        UpdateRunway();
        UpdateRails(dt);
        UpdateSurge(dt);
        UpdateFrets();
        UpdateKickBar();
        UpdateGems();
        UpdateZones();
        UpdateFlames();
        _sparks.Amount = _effects switch { EffectsLevel.Off => 0, EffectsLevel.Reduced => 0.4f, _ => 1 };
        _sparks.Update(dt);
        if (HighwayOnly)
        {
            return;
        }

        UpdateCrowd(dt, beatPhase);
        UpdateBand(dt, beatPhase);
        _dust.Position = new Vector3(0, MathF.Sin((float)_clock * 0.1f) * 0.4f, 0);
        _dust.Rotation = new Vector3(0, MathF.Sin((float)_clock * 0.05f) * 0.05f, 0);
    }

    // --- Environment and camera ----------------------------------------------

    private void BuildEnvironment()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color("06040a"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("8a6cff"),
            AmbientLightEnergy = 0.25f,
            TonemapMode = Godot.Environment.ToneMapper.Aces,
            TonemapExposure = 1.0f,
            GlowEnabled = GlowAtFirst,
            GlowIntensity = 0.65f,
            GlowStrength = 1.0f,
            GlowBloom = 0.0f,
            GlowHdrThreshold = 1.0f,
            GlowHdrScale = 1.5f,
            GlowHdrLuminanceCap = 6f,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive,
            FogEnabled = true,
            FogLightColor = FogColor,
            FogDensity = 0.02f,
        };
        env.SetGlowLevel(0, 0f);
        env.SetGlowLevel(1, 0.5f);
        env.SetGlowLevel(2, 0.7f);
        env.SetGlowLevel(3, 0.7f);
        env.SetGlowLevel(4, 0.45f);
        env.SetGlowLevel(5, 0.25f);
        _env = env;
        AddChild(new WorldEnvironment { Environment = env });

        _stageLeft = new OmniLight3D { Position = new Vector3(-6, 7, -12), LightColor = new Color("ff2e88"), LightEnergy = 6f, OmniRange = 30f, OmniAttenuation = 1.2f };
        AddChild(_stageLeft);
        _stageRight = new OmniLight3D { Position = new Vector3(6, 7, -12), LightColor = new Color("ffb22e"), LightEnergy = 6f, OmniRange = 30f, OmniAttenuation = 1.2f };
        AddChild(_stageRight);
        // Soft fill over the front of the stage. Not on the playfield (notes and frets have their
        // own key and fill below): it sits right above the middle lane, and lit the yellow notes
        // there past the bloom threshold, so they flared as they came in.
        AddChild(new OmniLight3D { Position = new Vector3(0, 4, 2), LightColor = new Color("b9a8ff"), LightEnergy = 1.5f, LightSpecular = 0f, OmniRange = 14f, LightCullMask = ~PlayLayer });

        // Key light for the playfield: from above and behind the camera, so gems and fret rings
        // get a top highlight and shaded sides. Only lights PlayLayer.
        var key = new DirectionalLight3D
        {
            LightColor = new Color("fff1e0"),
            LightEnergy = 1.1f,
            LightCullMask = PlayLayer,
            // Half strength: at full, a note reaching the middle fret (square to the camera)
            // mirrored it straight into the lens and bloomed into a flare.
            LightSpecular = 0.5f,
        };
        AddChild(key);
        key.Rotation = new Vector3(Mathf.DegToRad(-58), Mathf.DegToRad(12), 0);

        // Cool fill from the stage side, for a two-tone edge.
        // No specular: it shines from the far end toward the camera, so on notes in the middle
        // lane its reflection went straight into the lens and bloomed into a purple-white flare.
        var fill = new DirectionalLight3D { LightColor = new Color("8a6cff"), LightEnergy = 0.45f, LightCullMask = PlayLayer, LightSpecular = 0f };
        AddChild(fill);
        fill.Rotation = new Vector3(Mathf.DegToRad(-20), Mathf.DegToRad(180), 0);
    }

    /// <summary>
    /// Where the highway sits on screen, in HUD (canvas) coordinates: both ends of the strike line,
    /// and the middle of the far end where notes start to show. Hit feedback and banners are placed
    /// from these so they never cover a note that's on its way.
    /// </summary>
    public bool HighwayOnScreen(out Vector2 strikeLeft, out Vector2 strikeRight, out Vector2 farCenter)
    {
        strikeLeft = strikeRight = farCenter = default;
        if (_camera == null || !_camera.IsInsideTree())
        {
            return false;
        }

        var l = _hw.GlobalTransform * new Vector3(-BoardW / 2, DeckY, StrikeZ);
        var r = _hw.GlobalTransform * new Vector3(BoardW / 2, DeckY, StrikeZ);
        var f = _hw.GlobalTransform * new Vector3(0, DeckY, FarZ + 4);
        if (_camera.IsPositionBehind(l) || _camera.IsPositionBehind(r) || _camera.IsPositionBehind(f))
        {
            return false;
        }

        strikeLeft = _camera.UnprojectPosition(l);
        strikeRight = _camera.UnprojectPosition(r);
        farCenter = _camera.UnprojectPosition(f);
        return true;
    }

    private void BuildCamera()
    {
        _camera = new Camera3D { Fov = 48, Near = 0.1f, Far = 90f, Current = true };
        AddChild(_camera);
        _camera.Position = new Vector3(0, 4.6f, 10.5f);
        _restCamera = new Camera3D { Fov = 48, Near = 0.1f, Far = 90f, Current = false };
        AddChild(_restCamera);
        if (Staged)
        {
            HoldBack(); // until Main.Warmup.cs brings it in
        }
    }

    /// <summary>
    /// The camera's framing without its slow sway, never rendered: HUD pieces pinned beside the highway (the
    /// multiplier) are placed from it, so they hold still while the stage drifts behind them.
    /// </summary>
    private Camera3D? _restCamera;

    /// <summary>The camera HUD pieces are placed from: the rest framing, or the live camera when there isn't one.</summary>
    private Camera3D HudCamera => _restCamera is { } rest && rest.IsInsideTree() ? rest : _camera;

    private void UpdateRestCamera(Vector3 position, Vector3 look)
    {
        if (_restCamera == null)
        {
            return;
        }

        _restCamera.Fov = _camera.Fov;
        _restCamera.Position = position;
        _restCamera.LookAt(look, Vector3.Up);
    }

    /// <summary>Screenshots: a fixed camera (position, look-at) instead of the hero and play framings.</summary>
    public (Vector3 Pos, Vector3 Look)? CameraOverride { get; set; }

    private void UpdateCamera()
    {
        if (CameraOverride is { } fixedCam)
        {
            _camera.Position = fixedCam.Pos;
            _camera.LookAt(fixedCam.Look, Vector3.Up);
            UpdateRestCamera(fixedCam.Pos, fixedCam.Look);
            return;
        }

        var t = (float)_clock;
        var size = GetViewport().GetVisibleRect().Size;
        var portrait = size.X / Math.Max(1, size.Y) < 1;
        _view += ((PlayView ? 1f : 0f) - _view) * 0.035f;
        var v = _view * _view * (3 - 2 * _view);

        // Hero (web "hero" variant) and play (web "feature" variant, centered) framings.
        var heroPos = portrait ? new Vector3(0, 4.9f, 10.8f) : new Vector3(0, 4.6f, 10.5f);
        var heroLook = new Vector3(0, portrait ? -3.4f : -1.5f, -14);
        var (playPos, playLook, playFov) = BandCamera(size.X / Math.Max(1, size.Y)); // one highway, or a band's (StageScene.Highways.cs)

        _camera.Fov = Mathf.Lerp(portrait ? 68 : 48, playFov, v);

        var sway = new Vector3(MathF.Sin(t * 0.17f) * Mathf.Lerp(0.35f, 0.12f, v), MathF.Sin(t * 0.23f) * Mathf.Lerp(0.12f, 0.05f, v), 0) * (LessMotion ? 0 : 1);
        var target = heroPos.Lerp(playPos, v) + sway;
        var p = _camera.Position;
        _camera.Position = new Vector3(p.X + (target.X - p.X) * 0.04f, p.Y + (target.Y - p.Y) * 0.04f, target.Z);
        _camera.LookAt(heroLook.Lerp(playLook, v), Vector3.Up);
        UpdateRestCamera(heroPos.Lerp(playPos, v), heroLook.Lerp(playLook, v));
    }

    // --- Venue ---------------------------------------------------------------

    private void BuildVenue()
    {
        AddMesh(new PlaneMesh { Size = new Vector2(80, 60) }, new Vector3(0, 0, -10),
            new StandardMaterial3D { AlbedoColor = new Color("0a0810"), Roughness = 0.55f, Metallic = 0.3f });

        AddMesh(new BoxMesh { Size = new Vector3(26, DeckY, 16) }, new Vector3(0, DeckY / 2, StageFrontZ - 8),
            new StandardMaterial3D { AlbedoColor = new Color("121018"), Roughness = 0.4f, Metallic = 0.5f });

        _stageLip = AddMesh(new BoxMesh { Size = new Vector3(26, 0.06f, 0.02f) }, new Vector3(0, DeckY - 0.05f, StageFrontZ + 0.01f),
            Glow(new Color(2.4f, 1.2f, 2.2f)));

        _deck = AddMesh(new BoxMesh { Size = new Vector3(BoardW + 0.1f, DeckY, NearZ - StageFrontZ) }, new Vector3(0, DeckY / 2, (NearZ + StageFrontZ) / 2),
            new StandardMaterial3D { AlbedoColor = new Color("0d0b12"), Roughness = 0.35f, Metallic = 0.6f });

        foreach (var s in new[] { -1, 1 })
        {
            _deckTrims.Add(AddMesh(new BoxMesh { Size = new Vector3(0.03f, 0.03f, NearZ - StageFrontZ) },
                new Vector3(s * (BoardW / 2 + 0.06f), 0.06f, (NearZ + StageFrontZ) / 2),
                Glow(s < 0 ? new Color(2.2f, 0.4f, 1.2f) : new Color(0.4f, 1.4f, 2.4f))));
        }
    }

    // --- LED wall --------------------------------------------------------------

    private void BuildLedWall()
    {
        var shader = GD.Load<Shader>("res://assets/shaders/led.gdshader");
        (Vector3 Pos, float RotY, Vector2 Size, Vector2 Grid)[] walls =
        {
            (new Vector3(0, DeckY + 6.2f, -29), 0, new Vector2(30, 11.2f), new Vector2(150, 56)),
            (new Vector3(-13.5f, DeckY + 5, -21), 0.55f, new Vector2(7, 8.3f), new Vector2(44, 52)),
            (new Vector3(13.5f, DeckY + 5, -21), -0.55f, new Vector2(7, 8.3f), new Vector2(44, 52)),
        };
        for (var i = 0; i < walls.Length; i++)
        {
            var w = walls[i];
            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("grid", w.Grid);
            mat.SetShaderParameter("seed", i * 13.7f);
            _led.Add(mat);
            if (i == 0)
            {
                mat.SetShaderParameter("art_low", 0.17f); // the players' camera cuts the top of this wall off
                _artScreens.Add((mat, w.Size.X / w.Size.Y, true));
            }

            var mesh = AddMesh(new QuadMesh { Size = w.Size }, w.Pos, mat);
            mesh.Rotation = new Vector3(0, w.RotY, 0);
        }
    }

    private void UpdateLed(float beatPhase)
    {
        foreach (var m in _led)
        {
            m.SetShaderParameter("song_time", (float)_clock);
            m.SetShaderParameter("beat", LessFlash ? 1f : beatPhase);
            m.SetShaderParameter("energy", LessFlash ? 0.3f : Math.Max(_energy, _crowdEnergy * 0.7f));
        }
    }

    // --- Truss and marquee bulbs ----------------------------------------------

    private static void Tower(List<(Vector3, Vector3)> segs, float x, float z, float h, float w = 0.6f)
    {
        (float, float)[] corners = { (-w / 2, -w / 2), (w / 2, -w / 2), (w / 2, w / 2), (-w / 2, w / 2) };
        foreach (var (cx, cz) in corners)
        {
            segs.Add((new Vector3(x + cx, 0, z + cz), new Vector3(x + cx, h, z + cz)));
        }

        const float step = 0.7f;
        for (var y = 0f; y < h - step; y += step)
        {
            for (var i = 0; i < 4; i++)
            {
                var (ax, az) = corners[i];
                var (bx, bz) = corners[(i + 1) % 4];
                segs.Add((new Vector3(x + ax, y, z + az), new Vector3(x + bx, y + step, z + bz)));
            }
        }
    }

    private static void Beam(List<(Vector3, Vector3)> segs, float x0, float x1, float y, float z, float w = 0.6f)
    {
        (float, float)[] rails = { (-w / 2, -w / 2), (w / 2, -w / 2), (w / 2, w / 2), (-w / 2, w / 2) };
        foreach (var (dy, dz) in rails)
        {
            segs.Add((new Vector3(x0, y + dy, z + dz), new Vector3(x1, y + dy, z + dz)));
        }

        const float step = 0.7f;
        for (var x = x0; x < x1 - step; x += step)
        {
            for (var i = 0; i < 4; i++)
            {
                var (ay, az) = rails[i];
                var (by, bz) = rails[(i + 1) % 4];
                segs.Add((new Vector3(x, y + ay, z + az), new Vector3(x + step, y + by, z + bz)));
            }
        }
    }

    private void BuildTruss()
    {
        const float top = 10.5f;
        var segs = new List<(Vector3, Vector3)>();
        Tower(segs, -10, StageFrontZ - 1, top);
        Tower(segs, 10, StageFrontZ - 1, top);
        Tower(segs, -14.5f, -7, 8.5f);
        Tower(segs, 14.5f, -7, 8.5f);
        Beam(segs, -10, 10, top, StageFrontZ - 1);

        var truss = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.035f, Height = 1, RadialSegments = 5, Rings = 1 },
            InstanceCount = segs.Count,
        };
        for (var i = 0; i < segs.Count; i++)
        {
            var (a, b) = segs[i];
            var dir = b - a;
            var len = dir.Length();
            var basis = BasisFromUp(dir / len).Scaled(new Vector3(1, len, 1));
            truss.SetInstanceTransform(i, new Transform3D(basis, a + dir * 0.5f));
        }

        _into.AddChild(new MultiMeshInstance3D
        {
            Multimesh = truss,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("5b5866"), Metallic = 0.9f, Roughness = 0.35f },
        });

        var bulbs = new List<Vector3>();
        foreach (var (x, z, h) in new[] { (-10f, StageFrontZ - 0.6f, top), (10f, StageFrontZ - 0.6f, top), (-14.5f, -6.6f, 8.5f), (14.5f, -6.6f, 8.5f) })
        {
            for (var y = 0.6f; y < h; y += 0.42f)
            {
                bulbs.Add(new Vector3(x - 0.36f, y, z));
                bulbs.Add(new Vector3(x + 0.36f, y, z));
            }
        }

        for (var x = -9.4f; x <= 9.4f; x += 0.42f)
        {
            bulbs.Add(new Vector3(x, top - 0.42f, StageFrontZ - 0.6f));
        }

        _bulbPos = bulbs.ToArray();
        _bulbs = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new SphereMesh { Radius = 0.07f, Height = 0.14f, RadialSegments = 10, Rings = 6 },
            InstanceCount = _bulbPos.Length,
        };
        for (var i = 0; i < _bulbPos.Length; i++)
        {
            _bulbs.SetInstanceTransform(i, new Transform3D(Basis.Identity, _bulbPos[i]));
        }

        _into.AddChild(new MultiMeshInstance3D { Multimesh = _bulbs, MaterialOverride = GlowInstanced() });
    }

    private void UpdateBulbs()
    {
        // Chase that speeds up with crowd energy, plus a full flash on each bar's downbeat.
        var t = (float)_time;
        var barPos = (float)((((_time - _beatOrigin) / _beatLen) % 4 + 4) % 4);
        var bar = LessFlash ? 0 : 1 - barPos / 0.5f;
        var warm = new Color(3.2f, 2.1f, 1.1f);
        for (var i = 0; i < _bulbPos.Length; i++)
        {
            var chase = LessFlash ? 0.5f : 0.25f + 0.75f * MathF.Pow(0.5f + 0.5f * MathF.Sin(i * 0.9f - t * 9), 6);
            var k = Math.Max(chase, bar > 0 ? bar : 0) * (0.65f + _energy * 0.5f);
            _bulbs.SetInstanceColor(i, new Color(warm.R * k, warm.G * k, warm.B * k));
        }
    }

    // --- Moving-head light cones ----------------------------------------------

    private void BuildSpotlights()
    {
        var shader = GD.Load<Shader>("res://assets/shaders/cone.gdshader");
        var cone = new CylinderMesh { TopRadius = 0, BottomRadius = 2.3f, Height = ConeLen, RadialSegments = 40, Rings = 1, CapTop = false, CapBottom = false };
        for (var i = 0; i < SpotHex.Length; i++)
        {
            var color = new Color(SpotHex[i]);
            var group = new Node3D { Position = new Vector3(-8 + i * 3.2f, 10.1f, StageFrontZ - 0.4f), RotationOrder = EulerOrder.Xyz };
            AddChild(group);
            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("color", color);
            mat.SetShaderParameter("half_len", ConeLen / 2);
            group.AddChild(new MeshInstance3D { Mesh = cone, MaterialOverride = mat, Position = new Vector3(0, -ConeLen / 2, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            var lin = color.SrgbToLinear();
            group.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.18f, Height = 0.36f, RadialSegments = 12, Rings = 8 },
                MaterialOverride = Glow(new Color(lin.R * 4, lin.G * 4, lin.B * 4)),
            });
            _spots.Add((group, mat));
        }
    }

    private void UpdateSpots(float beatPhase)
    {
        var t = (float)_clock;
        for (var i = 0; i < _spots.Count; i++)
        {
            var (g, mat) = _spots[i];
            var dir = i < 3 ? 1 : -1;
            // They sweep harder (and quicker) the more the room is going.
            var swing = LessMotion ? 0.25f : 0.7f + _crowdEnergy * 0.6f;
            var tt = t * (LessMotion ? 0.3f : 0.8f + _crowdEnergy * 0.5f);
            g.Rotation = new Vector3(-0.45f - MathF.Sin(tt * 0.5f + i * 0.8f) * 0.3f * swing, 0, dir * (0.25f + MathF.Sin(tt * 0.35f + i * 1.7f) * 0.4f * swing));
            mat.SetShaderParameter("intensity", 0.75f + _energy * (LessFlash ? 0 : 0.4f) + (LessFlash ? 0 : (1 - beatPhase) * 0.12f));
        }
    }

    // --- Runway ----------------------------------------------------------------

    private void BuildRunway()
    {
        _board = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/board.gdshader") };
        _board.SetShaderParameter("speed", _speed);
        _board.SetShaderParameter("lane_w", Drums ? PadW : LaneW);
        _board.SetShaderParameter("lanes", Drums ? 4f : 5f);
        _board.SetShaderParameter("strike_z", StrikeZ);
        _board.SetShaderParameter("far_z", FarZ);
        _board.SetShaderParameter("fog_color", FogColor.SrgbToLinear());
        _board.SetShaderParameter("fog_density", FogDensity);
        var len = NearZ - FarZ;
        var at = new Vector3(0, DeckY + 0.01f, (NearZ + FarZ) / 2);
        _board.SetShaderParameter("mesh_origin", at);
        AddMesh(new PlaneMesh { Size = new Vector2(BoardW, len) }, at, _board);
    }

    private void UpdateRunway()
    {
        _board.SetShaderParameter("song_time", (float)_time);
        _board.SetShaderParameter("beat_len", (float)(_speed * _beatLen));
        _board.SetShaderParameter("beat_origin", (float)_beatOrigin);
        var bars = -1;
        if (_barLines != null)
        {
            // The bar lines on screen: from just behind the strike line to the far end.
            bars = 0;
            var from = _time - (NearZ - StrikeZ) / _speed;
            var to = _time + (StrikeZ - FarZ) / _speed;
            var i = BarIndex(_barLines, from);
            for (; i < _barLines.Count && _barLines[i] <= to && bars < _barZ.Length; i++)
            {
                _barZ[bars++] = (float)((_barLines[i] - _time) * _speed);
            }
        }

        _board.SetShaderParameter("bar_count", bars);
        _board.SetShaderParameter("bars", _barZ);
        _board.SetShaderParameter("energy", _energy);
        _board.SetShaderParameter("surge", _surgeGlow);
    }

    /// <summary>The first bar line at or after a time.</summary>
    private static int BarIndex(IReadOnlyList<double> bars, double t)
    {
        int lo = 0, hi = bars.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (bars[mid] < t)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    // --- Frets ---------------------------------------------------------------

    private void BuildFrets()
    {
        // Frets are matte: the middle one sits square to the camera under the key light, and a
        // glossy finish mirrored that light straight into the lens as a big white flare.
        var metal = new StandardMaterial3D { AlbedoColor = new Color("2a2833"), Metallic = 0.9f, Roughness = 0.6f };
        for (var l = 0; l < 5; l++)
        {
            var group = new Node3D { Position = new Vector3(LaneX(l), 0, StrikeZ) };
            _into.AddChild(group);
            group.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.27f, BottomRadius = 0.29f, Height = 0.05f, RadialSegments = 40, Rings = 1 },
                MaterialOverride = metal,
                Position = new Vector3(0, DeckY + 0.03f, 0),
            });
            var innerMat = Plastic(new Color("0b0a10").SrgbToLinear(), emission: 0f, rim: 0.2f);
            var inner = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.2f, BottomRadius = 0.2f, Height = 0.03f, RadialSegments = 40, Rings = 1 },
                MaterialOverride = innerMat,
                Position = new Vector3(0, DeckY + 0.05f, 0),
                Layers = 1 | PlayLayer,
            };
            group.AddChild(inner);
            var ringMat = Plastic(LaneLinear[l], emission: 0.25f, rim: 0.5f);
            group.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.2f, OuterRadius = 0.28f, Rings = 48, RingSegments = 16 },
                MaterialOverride = ringMat,
                Position = new Vector3(0, DeckY + 0.065f, 0),
                Layers = 1 | PlayLayer,
            });
            _frets.Add((inner, innerMat, ringMat));
            _fretGroups.Add(group);
        }
    }

    private void UpdateFrets()
    {
        var dark = new Color("0b0a10").SrgbToLinear();
        for (var l = 0; l < 5; l++)
        {
            var (inner, innerMat, ringMat) = _frets[l];
            var f = Math.Max(_flash[l], _held[l] ? 0.35f : 0f);
            var c = dark.Lerp(_laneLin[l], Math.Min(1, f * 1.2f));
            innerMat.SetShaderParameter("tint", new Vector3(c.R, c.G, c.B));
            innerMat.SetShaderParameter("emission", f * 2.2f);
            inner.Position = new Vector3(0, DeckY + 0.05f - f * 0.02f, 0);
            ringMat.SetShaderParameter("emission", 0.25f + f * 1.6f);
        }
    }

    // --- Gems and sustain tails ------------------------------------------------

    private void BuildGems()
    {
        // A near-black skirt under each gem separates it from the board like a drop shadow.
        _gemRim = Instanced(new CylinderMesh { TopRadius = 0.265f, BottomRadius = 0.275f, Height = 0.05f, RadialSegments = 36, Rings = 1 }, MaxGems,
            PlasticInstanced(0f, 0.15f, 0.4f));
        _gemBase = Instanced(new CylinderMesh { TopRadius = 0.215f, BottomRadius = 0.25f, Height = 0.1f, RadialSegments = 36, Rings = 2 }, MaxGems,
            PlasticInstanced(0.28f, 0.55f, 0.2f));
        _gemCap = Instanced(new CylinderMesh { TopRadius = 0.11f, BottomRadius = 0.15f, Height = 0.05f, RadialSegments = 28, Rings = 1 }, MaxGems,
            PlasticInstanced(0.35f, 0.3f, 0.12f));
        // Surge notes wear a glowing ring so they read at a glance.
        _gemHalo = InstancedGlow(new TorusMesh { InnerRadius = 0.31f, OuterRadius = 0.37f, Rings = 48, RingSegments = 8 }, MaxGems);
        _tails = InstancedTails(new BoxMesh { Size = new Vector3(0.09f, 0.02f, 1), SubdivideDepth = 48 }, MaxTails);
        // Cymbals: a wide, low dome in the lane's color (the cap on top is its bell).
        _cymbals = Instanced(new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.31f, Height = 0.08f, RadialSegments = 36, Rings = 1 }, MaxGems,
            PlasticInstanced(0.4f, 0.65f, 0.15f));
        // Zones: flat translucent strips just above the board.
        var strip = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            RenderPriority = 1, // over the (transparent) board, whatever the sort says
        };
        _zoneStrips = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new BoxMesh { Size = new Vector3(1, 0.004f, 1) },
            InstanceCount = MaxZones,
            VisibleInstanceCount = 0,
        };
        _into.AddChild(new MultiMeshInstance3D { Multimesh = _zoneStrips, MaterialOverride = strip });
    }

    private static readonly Color ZoneFill = new("bfe9ff");
    private static readonly Color ZoneEnding = new("ffb22e");
    private static readonly Color ZoneSolo = new("4dd8ff");

    private void UpdateZones()
    {
        var zi = 0;
        foreach (var z in Demo ? new List<StageZone>() : _zones)
        {
            var nearZ = Math.Min(StrikeZ, StrikeZ - (float)((z.T - _time) * _speed));
            var farZ = Math.Max(FarZ + 1, StrikeZ - (float)((z.T + z.Len - _time) * _speed));
            if (nearZ - farZ < 0.05f || zi >= MaxZones)
            {
                continue;
            }

            var lanes = Drums ? 4 : 5;
            var laneW = Drums ? PadW : LaneW;
            var (x, width) = z.Kind is ZoneKind.Lane or ZoneKind.Freestyle
                ? (X(z.Lane), laneW * 0.9f)
                : (0f, laneW * lanes);
            var color = z.Kind switch
            {
                ZoneKind.Lane or ZoneKind.Freestyle => (Drums ? _drumRgb : _guitarRgb)[Math.Clamp(z.Lane, 0, 4)],
                ZoneKind.Fill => ZoneFill,
                ZoneKind.Ending => ZoneEnding,
                _ => ZoneSolo,
            };
            var alpha = z.Kind switch
            {
                ZoneKind.Lane => 0.07f,
                ZoneKind.Freestyle => LessFlash ? 0.13f : 0.13f + 0.05f * MathF.Sin((float)_clock * 5f + z.Lane * 1.2f), // a slow wave across the lanes
                ZoneKind.Fill => 0.1f + 0.04f * MathF.Sin((float)_clock * 6f),
                ZoneKind.Ending => 0.12f + 0.04f * MathF.Sin((float)_clock * 8f),
                _ => 0.015f,
            };
            var y = DeckY + (z.Kind is ZoneKind.Lane or ZoneKind.Freestyle ? 0.016f : 0.012f);
            _zoneStrips.SetInstanceTransform(zi, new Transform3D(Basis.Identity.Scaled(new Vector3(width, 1, nearZ - farZ)), new Vector3(x, y, (nearZ + farZ) / 2)));
            _zoneStrips.SetInstanceColor(zi, new Color(color, alpha));
            zi++;
        }

        _zoneStrips.VisibleInstanceCount = zi;
    }

    private MultiMesh Instanced(Mesh mesh, int count, Material material)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = mesh,
            InstanceCount = count,
            VisibleInstanceCount = 0,
        };
        _into.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = material, Layers = 1 | PlayLayer });
        return mm;
    }

    private static ShaderMaterial Plastic(Color linear, float emission, float rim)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/gem.gdshader") };
        m.SetShaderParameter("use_instance_color", false);
        m.SetShaderParameter("tint", new Vector3(linear.R, linear.G, linear.B));
        m.SetShaderParameter("emission", emission);
        m.SetShaderParameter("rim", rim);
        m.SetShaderParameter("gloss", 0f);
        m.SetShaderParameter("roughness_v", 0.6f);
        return m;
    }

    private static ShaderMaterial PlasticInstanced(float emission, float rim, float roughness)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/gem.gdshader") };
        m.SetShaderParameter("use_instance_color", true);
        m.SetShaderParameter("emission", emission);
        m.SetShaderParameter("rim", rim);
        m.SetShaderParameter("roughness_v", roughness);
        return m;
    }

    /// <summary>Sustain tails: glow plus a wave along their length (custom data: amplitude, length).</summary>
    private MultiMesh InstancedTails(Mesh mesh, int count)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = mesh,
            InstanceCount = count,
            VisibleInstanceCount = 0,
        };
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/tail.gdshader") };
        _into.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat });
        return mm;
    }

    private MultiMesh InstancedGlow(Mesh mesh, int count)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = mesh,
            InstanceCount = count,
            VisibleInstanceCount = 0,
        };
        _into.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = GlowInstanced() });
        return mm;
    }

    private void UpdateGems()
    {
        var gi = 0;
        var bi = 0;
        var ci = 0;
        var ti = 0;
        var hi = 0;
        var ki = 0;
        var haloPulse = 0.75f + 0.25f * MathF.Sin((float)_clock * 9f);
        var missed = new Color(0.08f, 0.08f, 0.1f);
        foreach (var n in _gems)
        {
            var end = n.T + n.Len;
            var headZ = StrikeZ - (float)((n.T - _time) * _speed);
            var endZ = StrikeZ - (float)((end - _time) * _speed);
            if (headZ < FarZ + 1 || endZ > StrikeZ + (n.Missed ? 4f : 0.2f))
            {
                continue;
            }

            var x = X(n.Lane);
            var fadeIn = Smoothstep(FarZ + 1, FarZ + 7, headZ) * (n.Missed ? 1 : Seen(headZ));
            var lane = n.Missed ? missed : _laneLin[n.Lane];
            if (Drums && n.Lane == DrumKickLane)
            {
                if ((n.T > _time || n.Missed) && headZ <= StrikeZ + 4f)
                {
                    AddKickGem(ref ki, headZ, fadeIn, n.Missed ? missed : lane, (n.Surge || n.Activation) && !n.Missed);
                }

                continue;
            }

            if (n.Open && !Drums)
            {
                // A violet bar across the board (brighter for a HOPO), its tail down the middle.
                var open = n.Missed ? missed : n.Hopo ? OpenLinear * 1.8f : OpenLinear;
                if (n.Len > 0 && ti < MaxTails)
                {
                    var z0 = n.Missed ? headZ : Math.Min(headZ, n.Sustaining ? StrikeZ : TailFrom);
                    var len = z0 - endZ;
                    if (len > 0.05f)
                    {
                        var k = n.Sustaining ? (n.Wobble ? 2.8f : 2.2f) : 0.8f;
                        var tail = n.Surge && !n.Missed ? SurgeLinear.Lerp(OpenLinear, 0.35f) : OpenLinear;
                        _tails.SetInstanceTransform(ti, new Transform3D(Basis.Identity.Scaled(new Vector3(1, 1, len)), new Vector3(0, DeckY + 0.04f, (z0 + endZ) / 2)));
                        _tails.SetInstanceColor(ti, new Color(tail.R * k, tail.G * k, tail.B * k));
                        _tails.SetInstanceCustomData(ti, new Color(n.Wobble ? 0.07f : 0f, len, 2, 0));
                        ti++;
                    }
                }

                if ((n.T > _time || n.Missed) && headZ <= StrikeZ + 4f)
                {
                    AddKickGem(ref ki, headZ, fadeIn, open, n.Surge && !n.Missed, LaneW * 5 / (PadW * 4 - 0.2f));
                }

                continue;
            }

            if (n.Len > 0 && ti < MaxTails)
            {
                var z0 = n.Missed ? headZ : Math.Min(headZ, n.Sustaining ? StrikeZ : TailFrom);
                var len = z0 - endZ;
                if (len > 0.05f)
                {
                    var k = n.Sustaining ? (n.Wobble ? 2.8f : 2.2f) : 0.8f;
                    var tail = n.Surge && !n.Missed ? SurgeLinear.Lerp(lane, 0.35f) : lane;
                    _tails.SetInstanceTransform(ti, new Transform3D(Basis.Identity.Scaled(new Vector3(1, 1, len)), new Vector3(x, DeckY + 0.04f, (z0 + endZ) / 2)));
                    _tails.SetInstanceColor(ti, new Color(tail.R * k, tail.G * k, tail.B * k));
                    _tails.SetInstanceCustomData(ti, new Color(n.Wobble ? 0.07f : 0f, len, n.Lane, 0));
                    ti++;
                }
            }

            var ahead = n.T > _time || n.Missed;
            if (ahead && headZ <= StrikeZ + 4f && gi < MaxGems)
            {
                // Drum dynamics: accents bigger and brighter, ghosts smaller and dimmer.
                var dyn = Drums && !n.Missed ? n.Accent ? 1.12f : n.Ghost ? 0.78f : 1f : 1f;
                var s = Math.Max(0.001f, fadeIn) * (Drums ? 1.15f : 1f) * dyn;
                var basis = Basis.Identity.Scaled(new Vector3(s, s, s));
                _gemRim.SetInstanceTransform(gi, new Transform3D(basis, new Vector3(x, DeckY + 0.035f, headZ)));
                _gemRim.SetInstanceColor(gi, new Color(0.012f, 0.01f, 0.016f));
                // Surge notes: an electric pearl body with a hint of the lane color, glowing.
                var surge = (n.Surge || n.Activation) && !n.Missed;
                var body = surge ? SurgeLinear.Lerp(lane, n.Activation ? 0.05f : 0.15f) * (n.Activation ? 2.8f : 2.2f) : lane;
                if (Drums && !n.Missed)
                {
                    body = n.Accent ? body * 1.9f : n.Ghost ? body * 0.5f : body;
                }

                var cymbal = Drums && n.Cymbal;
                if (cymbal)
                {
                    _cymbals.SetInstanceTransform(ci, new Transform3D(basis, new Vector3(x, DeckY + 0.08f, headZ)));
                    _cymbals.SetInstanceColor(ci, body);
                    ci++;
                }
                else
                {
                    _gemBase.SetInstanceTransform(bi, new Transform3D(basis, new Vector3(x, DeckY + 0.085f, headZ)));
                    _gemBase.SetInstanceColor(bi, body);
                    bi++;
                }

                if (surge && hi < MaxGems)
                {
                    var hs = s * (1f + 0.08f * haloPulse);
                    _gemHalo.SetInstanceTransform(hi, new Transform3D(Basis.Identity.Scaled(new Vector3(hs, s, hs)), new Vector3(x, DeckY + 0.06f, headZ)));
                    var k = 2.2f * haloPulse * fadeIn;
                    _gemHalo.SetInstanceColor(hi, new Color(0.25f * k, 0.75f * k, 1.0f * k));
                    hi++;
                }
                // HOPOs get a big white-hot cap so they read as "no strum needed". Taps get a big
                // dark cap, so the gem reads as a hollow ring of its color: "just fret it".
                // A cymbal's cap is its small bell, sitting on the dome.
                var capScale = cymbal ? 0.6f : (n.Hopo || n.Tap) && !n.Missed ? 1.55f : 1f;
                _gemCap.SetInstanceTransform(gi, new Transform3D(Basis.Identity.Scaled(new Vector3(s * capScale, s, s * capScale)), new Vector3(x, DeckY + (cymbal ? 0.13f : 0.155f), headZ)));
                var cap = n.Missed ? missed : n.Tap ? new Color(0.03f, 0.025f, 0.04f) : n.Hopo ? new Color(1.25f, 1.25f, 1.3f) : surge ? lane * 2.2f : new Color(0.92f, 0.92f, 0.95f);
                if (Drums && !n.Missed)
                {
                    cap = n.Accent ? new Color(1.4f, 1.4f, 1.45f) : n.Ghost ? new Color(0.35f, 0.35f, 0.4f) : cap;
                }

                if (!n.Missed && AddShape(n.Lane, new Transform3D(ShapeTurn(n.Lane).Scaled(new Vector3(s, s, s) * (n.Hopo || n.Tap ? 1.4f : 1f)), new Vector3(x, DeckY + (cymbal ? 0.14f : 0.155f), headZ)), cap))
                {
                    _gemCap.SetInstanceTransform(gi, new Transform3D(Basis.Identity.Scaled(new Vector3(0.001f, 0.001f, 0.001f)), new Vector3(x, DeckY, headZ)));
                }

                _gemCap.SetInstanceColor(gi, cap);
                if (n.Tap && !n.Missed && !cymbal && bi > 0)
                {
                    _gemBase.SetInstanceColor(bi - 1, (surge ? SurgeLinear.Lerp(lane, 0.3f) : lane) * 2.4f);
                }
                gi++;
            }
        }

        _gemRim.VisibleInstanceCount = gi;
        _gemBase.VisibleInstanceCount = bi;
        _cymbals.VisibleInstanceCount = ci;
        _gemCap.VisibleInstanceCount = gi;
        _tails.VisibleInstanceCount = ti;
        _gemHalo.VisibleInstanceCount = hi;
        ShowShapes();
        _kickGems.VisibleInstanceCount = ki;
    }

    // --- Hit flames ------------------------------------------------------------

    private void BuildFlames()
    {
        var shader = GD.Load<Shader>("res://assets/shaders/flame.gdshader");
        for (var l = 0; l < 5; l++)
        {
            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("color", LaneColors[l]);
            _flames.Add(mat);
            _flameMeshes.Add(AddMesh(new QuadMesh { Size = new Vector2(0.8f, 1.0f), CenterOffset = new Vector3(0, 0.5f, 0) }, new Vector3(LaneX(l), DeckY + 0.04f, StrikeZ), mat));
        }
    }

    private void UpdateFlames()
    {
        for (var l = 0; l < 5; l++)
        {
            // The kick has its own bar flash instead of a flame in the middle of the pads.
            _flames[l].SetShaderParameter("flash", Drums && l == DrumKickLane ? 0f : _flash[l]);
            _flames[l].SetShaderParameter("flame_time", (float)_clock + l * 3.1f);
        }
    }

    // --- Crowd -----------------------------------------------------------------

    /// <summary>How many people, and whether they get ink outlines (a second pass). Rebuilds the crowd.</summary>
    public void SetCrowdQuality(CrowdTier tier, bool outlines)
    {
        _crowdOutlines = outlines;
        if (_crowdBuilt && tier == _crowdTier)
        {
            _crowdNode.MaterialOverlay = outlines ? _crowdOutlineMat : null;
            return;
        }

        _crowdTier = tier;
        if (_crowdBuilt)
        {
            FillCrowd();
        }
    }

    /// <summary>How the crowd's excitement spreads (Settings).</summary>
    public CrowdProgression CrowdMode { get; set; } = CrowdProgression.Ripple;

    /// <summary>How well the player is doing right now, 0..1 (ignored in the demo).</summary>
    public float CrowdPerf { get; set; } = 0.5f;

    /// <summary>A big moment (a streak, Surge, a solo, the end): the room erupts, scaled by <paramref name="amount"/>.</summary>
    public void CrowdBurst(float amount)
    {
        _crowdBurst = Math.Max(_crowdBurst, Math.Clamp(amount, 0, 1));
        if (amount >= 0.5f && _bandAge > 1.5f)
        {
            _bandAge = 0; // the band reacts too: a jump, a guitar up, a spotlight hit
        }
    }

    /// <summary>Overrides the player's performance for the crowd (screenshots), or null.</summary>
    public float? CrowdPerfOverride
    {
        get => _crowdPerfOverride;
        set
        {
            _crowdPerfOverride = value;
            if (value is { } v)
            {
                _crowdEnergy = _crowdPerfShown = v; // start there, no easing in
            }
        }
    }

    private float? _crowdPerfOverride;

    /// <summary>
    /// The graphics settings the stage owns: crowd density and outlines, light beams, the LED walls'
    /// detail, glow, haze and the highway's particles.
    /// </summary>
    public void ApplyQuality(GraphicsConfig g)
    {
        SetCrowdQuality(g.Crowd, g.CrowdOutlines);
        (_beams, _ledDetail) = (g.Beams, g.LedDetail);
        ApplyBeams(); // StageScene.Venues.cs
        foreach (var m in _venueMats)
        {
            m.SetShaderParameter("detail", g.LedDetail);
        }

        foreach (var m in _led)
        {
            m.SetShaderParameter("detail", g.LedDetail);
        }

        _env.GlowEnabled = g.Glow;
        _env.FogEnabled = g.Fog;
        foreach (var m in new[] { _crowdMat, _crowdOutlineMat })
        {
            m.SetShaderParameter("fog_on", g.Fog);
        }

        // The band: LOW holds their poses (no animation), outlines with the crowd's, spot hits with the beams.
        _bandBeams = g.Beams;
        foreach (var m in new[] { _bandMat, _bandOutlineMat })
        {
            m.SetShaderParameter("anim", g.Crowd == CrowdTier.Low ? 0f : 1f);
            m.SetShaderParameter("fog_on", g.Fog);
        }

        foreach (var node in _bandNodes)
        {
            node.MaterialOverlay = g.CrowdOutlines ? _bandOutlineMat : null;
        }

        _effects = g.HighwayEffects;
        _dust.Visible = g.HighwayEffects == EffectsLevel.Full;
        foreach (var other in _others)
        {
            other._effects = g.HighwayEffects;
        }
    }

    /// <summary>Triangles in one person (the figure mesh, every optional part included).</summary>
    public int CrowdFigureTriangles { get; private set; }

    /// <summary>People on stage now.</summary>
    public int CrowdCount => _crowdMesh?.InstanceCount ?? 0;

    private CrowdTier _crowdTier = CrowdTier.High;
    private bool _crowdOutlines = true;
    private bool _crowdBuilt;
    private MultiMesh _crowdMesh = null!;
    private MultiMeshInstance3D _crowdNode = null!;
    private ShaderMaterial _crowdOutlineMat = null!;
    private float _crowdEnergy = 0.5f;
    private float _crowdPerfShown = 0.5f;
    private float _crowdBurst;

    /// <summary>
    /// The crowd (same people and layout as the web stage; see <see cref="CrowdModel"/>): one figure
    /// mesh with every optional part, drawn once for everyone from a MultiMesh. Each person's look
    /// (palette, hair, hat, top, build) and behaviour live in their instance data, and the vertex
    /// shader poses and animates them, so a frame costs a few uniform writes. Outlines are the same
    /// MultiMesh drawn again with an inverted-hull material.
    /// </summary>
    private void BuildCrowd()
    {
        var shader = GD.Load<Shader>("res://assets/shaders/crowd.gdshader");
        _crowdMat = new ShaderMaterial { Shader = shader };
        _crowdOutlineMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/crowd_outline.gdshader") };
        var palette = new Godot.Collections.Array();
        foreach (var hex in CrowdModel.Palette())
        {
            var c = new Color(hex).SrgbToLinear();
            palette.Add(new Vector3(c.R, c.G, c.B));
        }

        foreach (var m in new[] { _crowdMat, _crowdOutlineMat })
        {
            m.SetShaderParameter("palette", palette);
            m.SetShaderParameter("fog_color", FogColor.SrgbToLinear());
            m.SetShaderParameter("fog_density", FogDensity);
        }

        var fig = CrowdModel.BuildFigure();
        CrowdFigureTriangles = fig.Triangles;
        var mesh = ToArrayMesh(fig);

        _crowdMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = mesh,
            // Jumps and raised arms reach past the figure's own bounds.
            CustomAabb = new Aabb(new Vector3(-16, -0.5f, -15), new Vector3(32, 4, 16)),
        };
        _crowdNode = new MultiMeshInstance3D { Multimesh = _crowdMesh, MaterialOverride = _crowdMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_crowdNode);
        _crowdBuilt = true;
        FillCrowd();
    }

    /// <summary>A crowd/band model mesh as a Godot mesh (attributes in COLOR and UV, see crowd_rig).</summary>
    private static ArrayMesh ToArrayMesh(CrowdModel.Mesh fig)
    {
        var verts = new Vector3[fig.Positions.Count];
        var normals = new Vector3[verts.Length];
        var colors = new Color[verts.Length];
        var uvs = new Vector2[verts.Length];
        for (var i = 0; i < verts.Length; i++)
        {
            var p = fig.Positions[i];
            var n = fig.Normals[i];
            var a = fig.Attrs[i];
            verts[i] = new Vector3(p.X, p.Y, p.Z);
            normals[i] = new Vector3(n.X, n.Y, n.Z);
            colors[i] = new Color(a.Slot / 255f, a.Part / 255f, a.Rig / 255f, a.Forearm);
            uvs[i] = new Vector2(fig.Deform[i].X, fig.Deform[i].Y);
        }

        // Godot's front faces wind clockwise; the model winds counter-clockwise (three.js).
        var indices = new int[fig.Indices.Count];
        for (var i = 0; i < indices.Length; i += 3)
        {
            indices[i] = fig.Indices[i];
            indices[i + 1] = fig.Indices[i + 2];
            indices[i + 2] = fig.Indices[i + 1];
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private void FillCrowd()
    {
        // With a full band the crowd steps out (see CrowdPush); whoever that would put through the side walls stays home.
        var people = CrowdModel.Layout(_crowdTier).Where(InVenue).ToList();
        if (_crowdPush > 0)
        {
            var wall = CrowdModel.RunwayEdge + CrowdModel.SideWidth;
            people = people
                .Select(p => p with { X = p.X + Math.Sign(p.X) * _crowdPush })
                .Where(p => Math.Abs(p.X) < wall)
                .ToList();
        }

        _crowdMesh.InstanceCount = 0;
        _crowdMesh.InstanceCount = people.Count;
        for (var i = 0; i < people.Count; i++)
        {
            var p = people[i];
            var s = p.Scale;
            var basis = new Basis(Vector3.Up, (float)p.Yaw) * Basis.FromScale(new Vector3(s.X, s.Y, s.Z));
            _crowdMesh.SetInstanceTransform(i, new Transform3D(basis, new Vector3((float)p.X, 0, (float)p.Z)));
            var (x, y, z, w) = CrowdModel.Pack(p);
            _crowdMesh.SetInstanceCustomData(i, new Color(x, y, z, w));
        }

        _crowdNode.MaterialOverlay = _crowdOutlines ? _crowdOutlineMat : null;
    }

    private void UpdateCrowd(float dt, float beatPhase)
    {
        // The demo (menus, the title) plays a good set; a real song follows the player.
        var perf = CrowdPerfOverride ?? (Demo ? 0.62f + 0.3f * MathF.Sin((float)_clock * 0.07f) : CrowdPerf);
        _crowdPerfShown += (perf - _crowdPerfShown) * (1 - MathF.Exp(-dt * 1.5f));
        _crowdEnergy += (_crowdPerfShown - _crowdEnergy) * (1 - MathF.Exp(-dt * 0.8f));
        _crowdBurst *= MathF.Exp(-dt * 0.7f);
        var beat = (float)((_time - _beatOrigin) / _beatLen);
        foreach (var m in new[] { _crowdMat, _crowdOutlineMat })
        {
            m.SetShaderParameter("beat", beat);
            m.SetShaderParameter("crowd_time", (float)_clock);
            m.SetShaderParameter("energy", _crowdEnergy);
            m.SetShaderParameter("perf", _crowdPerfShown);
            m.SetShaderParameter("burst", _crowdBurst);
            m.SetShaderParameter("mode", (int)CrowdMode);
            m.SetShaderParameter("beat_len", (float)_beatLen);
        }

        _crowdMat.SetShaderParameter("back_boost", MathF.Pow(1 - beatPhase, 3) * 0.3f * _crowdEnergy);
    }

    // --- Band --------------------------------------------------------------------

    private ShaderMaterial _bandMat = null!;
    private ShaderMaterial _bandOutlineMat = null!;
    private readonly List<MultiMeshInstance3D> _bandNodes = new();
    private readonly List<(MeshInstance3D Cone, ShaderMaterial Mat)> _bandCones = new();
    private float _bandAge = 100; // seconds since the last big moment
    private bool _bandBeams = true;
    private double _demoBurstAt = 24;

    /// <summary>Triangles in one band member (figure and instruments) and in the static gear.</summary>
    public (int Member, int Props) BandTriangles { get; private set; }

    /// <summary>
    /// The band (see <see cref="BandModel"/>): four members drawn from one MultiMesh with the band
    /// shader, their gear (riser, kit, mic stand, amps) as a second, static MultiMesh. Outlines are a
    /// material overlay, as for the crowd. On High (beams on) a white spot drops on each member at
    /// big moments.
    /// </summary>
    private void BuildBand()
    {
        _bandMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/band.gdshader") };
        _bandOutlineMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/band_outline.gdshader") };
        var palette = new Godot.Collections.Array();
        foreach (var hex in CrowdModel.Palette())
        {
            var c = new Color(hex).SrgbToLinear();
            palette.Add(new Vector3(c.R, c.G, c.B));
        }

        var bandPalette = new Godot.Collections.Array();
        foreach (var hex in BandModel.Colors)
        {
            var c = new Color(hex).SrgbToLinear();
            bandPalette.Add(new Vector3(c.R, c.G, c.B));
        }

        foreach (var m in new[] { _bandMat, _bandOutlineMat })
        {
            m.SetShaderParameter("palette", palette);
            m.SetShaderParameter("band_palette", bandPalette);
            m.SetShaderParameter("fog_color", FogColor.SrgbToLinear());
            m.SetShaderParameter("fog_density", FogDensity);
        }

        var memberMesh = BandModel.BuildMember();
        var propsMesh = BandModel.BuildProps(DeckY);
        BandTriangles = (memberMesh.Triangles, propsMesh.Triangles);
        var members = BandModel.Members(DeckY);
        var bandMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = ToArrayMesh(memberMesh),
            CustomAabb = new Aabb(new Vector3(-8, -1, -30), new Vector3(16, 5, 14)),
            InstanceCount = members.Count,
        };
        for (var i = 0; i < members.Count; i++)
        {
            var b = members[i];
            var s = b.Look.Scale * BandModel.Scale;
            var basis = new Basis(Vector3.Up, b.Yaw) * Basis.FromScale(new Vector3(s.X, s.Y, s.Z));
            bandMm.SetInstanceTransform(i, new Transform3D(basis, new Vector3(b.Pos.X, b.Pos.Y, b.Pos.Z)));
            var (x, y, z, w) = BandModel.Pack(b, i);
            bandMm.SetInstanceCustomData(i, new Color(x, y, z, w));
        }

        var propsMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = ToArrayMesh(propsMesh),
            InstanceCount = 1,
        };
        propsMm.SetInstanceTransform(0, Transform3D.Identity);
        propsMm.SetInstanceCustomData(0, new Color(0, 0, (int)BandModel.Role.Props, 0));

        foreach (var mm in new[] { bandMm, propsMm })
        {
            var node = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = _bandMat, MaterialOverlay = _bandOutlineMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(node);
            _bandNodes.Add(node);
        }

        // Spot hits: a narrow white cone from the rig onto each member.
        var shader = GD.Load<Shader>("res://assets/shaders/cone.gdshader");
        foreach (var b in members)
        {
            var h = 10.1f - b.Pos.Y;
            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("color", new Color(1f, 0.93f, 0.85f));
            mat.SetShaderParameter("half_len", h / 2);
            mat.SetShaderParameter("intensity", 0f);
            var cone = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 1.0f, Height = h, RadialSegments = 24, Rings = 1, CapTop = false, CapBottom = false },
                MaterialOverride = mat,
                Position = new Vector3(b.Pos.X, b.Pos.Y + h / 2, b.Pos.Z),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false,
            };
            AddChild(cone);
            _bandCones.Add((cone, mat));
        }
    }

    private void UpdateBand(float dt, float beatPhase)
    {
        _bandAge += dt;
        if (Demo && _clock >= _demoBurstAt)
        {
            // The menus' show has its big moments too.
            _demoBurstAt = _clock + 40;
            CrowdBurst(0.8f);
        }

        var beat = (float)((_time - _beatOrigin) / _beatLen);
        foreach (var m in new[] { _bandMat, _bandOutlineMat })
        {
            m.SetShaderParameter("beat", beat);
            m.SetShaderParameter("energy", _crowdEnergy);
            m.SetShaderParameter("burst_age", _bandAge);
        }

        var spot = _bandAge < 3 ? MathF.Exp(-_bandAge * 1.6f) * 1.6f : 0;
        _bandMat.SetShaderParameter("spot", spot);
        _bandMat.SetShaderParameter("back_boost", MathF.Pow(1 - beatPhase, 3) * 0.3f * _crowdEnergy);
        foreach (var (cone, mat) in _bandCones)
        {
            cone.Visible = _bandBeams && spot > 0.02f;
            mat.SetShaderParameter("intensity", spot * 0.8f);
        }
    }

    // --- Haze dust -------------------------------------------------------------

    private void BuildDust()
    {
        const int count = 600;
        var rand = Seeded(7);
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = Vector2.One },
            InstanceCount = count,
        };
        for (var i = 0; i < count; i++)
        {
            var pos = new Vector3((rand() - 0.5f) * 30, rand() * 11, -26 + rand() * 22);
            var warm = rand();
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, pos));
            mm.SetInstanceColor(i, new Color(0.9f, 0.7f + warm * 0.2f, 0.9f - warm * 0.3f));
            mm.SetInstanceCustomData(i, new Color((0.15f + rand() * 0.35f) * PointScale, 0.15f + rand() * 0.35f, 0, 0));
        }

        _dust = new Node3D();
        AddChild(_dust);
        _dust.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = Points() });
    }

    // --- Sparks ------------------------------------------------------------------

    /// <summary>A fixed pool of additive points: each hit recycles the oldest sparks.</summary>
    private sealed class SparkPool
    {
        private const int Size = 420;
        private readonly MultiMesh _mm;
        private readonly Vector3[] _pos = new Vector3[Size];
        private readonly Vector3[] _vel = new Vector3[Size];
        private readonly float[] _life = new float[Size];
        private readonly float[] _size = new float[Size];
        private int _next;

        public SparkPool(Node3D parent)
        {
            _mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                Mesh = new QuadMesh { Size = Vector2.One },
                InstanceCount = Size,
            };
            for (var i = 0; i < Size; i++)
            {
                _mm.SetInstanceCustomData(i, new Color(0, 0, 0, 0));
            }

            parent.AddChild(new MultiMeshInstance3D { Multimesh = _mm, MaterialOverride = Points() });
        }

        /// <summary>1 = every spark, 0.5 = half, 0 = none (the highway effects setting).</summary>
        public float Amount { get; set; } = 1;

        public void Burst(float x, Color c, int count = 16)
        {
            count = (int)MathF.Round(count * Amount);
            var rng = Random.Shared;
            for (var n = 0; n < count; n++)
            {
                var i = _next;
                _next = (_next + 1) % Size;
                _pos[i] = new Vector3(x + ((float)rng.NextDouble() - 0.5f) * 0.3f, DeckY + 0.1f, StrikeZ + ((float)rng.NextDouble() - 0.5f) * 0.2f);
                var a = (float)rng.NextDouble() * MathF.Tau;
                var s = 1 + (float)rng.NextDouble() * 2.2f;
                _vel[i] = new Vector3(MathF.Cos(a) * s * 0.6f, 2.5f + (float)rng.NextDouble() * 3.5f, MathF.Sin(a) * s * 0.6f + 0.8f);
                var w = rng.NextDouble() < 0.35 ? 1f : 0f;
                _mm.SetInstanceColor(i, new Color((c.R + w) * 2.2f, (c.G + w) * 2.2f, (c.B + w) * 2.2f));
                _size[i] = (0.18f + (float)rng.NextDouble() * 0.32f) * PointScale;
                _life[i] = 0.5f + (float)rng.NextDouble() * 0.5f;
            }
        }

        public void Update(float dt)
        {
            var step = Math.Min(dt, 1f / 20);
            for (var i = 0; i < Size; i++)
            {
                if (_life[i] <= 0)
                {
                    continue;
                }

                _life[i] -= step;
                _vel[i].Y -= 9 * step;
                _pos[i] += _vel[i] * step;
                var alpha = Math.Clamp(_life[i] * 2, 0, 1);
                _mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, _pos[i]));
                _mm.SetInstanceCustomData(i, new Color(_size[i], alpha, 0, 0));
            }
        }
    }

    // --- Helpers -------------------------------------------------------------

    private MeshInstance3D AddMesh(Mesh mesh, Vector3 position, Material material)
    {
        var mi = new MeshInstance3D { Mesh = mesh, Position = position, MaterialOverride = material };
        _into.AddChild(mi);
        return mi;
    }

    private static ShaderMaterial Glow(Color linear)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/glow.gdshader") };
        m.SetShaderParameter("use_instance_color", false);
        m.SetShaderParameter("tint", new Vector3(linear.R, linear.G, linear.B));
        return m;
    }

    private static ShaderMaterial GlowInstanced()
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/glow.gdshader") };
        m.SetShaderParameter("use_instance_color", true);
        return m;
    }

    private static ShaderMaterial Points() => new() { Shader = GD.Load<Shader>("res://assets/shaders/points.gdshader") };

    private static Basis BasisFromUp(Vector3 dir)
    {
        var up = Vector3.Up;
        var axis = up.Cross(dir);
        var dot = Math.Clamp(up.Dot(dir), -1f, 1f);
        if (axis.LengthSquared() < 1e-8f)
        {
            return dot > 0 ? Basis.Identity : new Basis(Vector3.Right, MathF.PI);
        }

        return new Basis(axis.Normalized(), MathF.Acos(dot));
    }

    private static float Smoothstep(float e0, float e1, float x)
    {
        var t = Math.Clamp((x - e0) / (e1 - e0), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Same seeded PRNG as the web scene, so the crowd and dust lay out identically.</summary>
    private static Func<float> Seeded(long seed)
    {
        return () =>
        {
            seed = seed * 16807 % 2147483647;
            return (seed - 1) / 2147483646f;
        };
    }
}
