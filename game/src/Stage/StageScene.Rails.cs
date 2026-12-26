using System;
using Godot;

namespace Riffover.Stage;

/// <summary>
/// The player's live meters, built into the highway's raised edges beside the strike line, where
/// they're read without looking away from the notes: the crowd on the left rail, Surge on the right.
/// Each rail runs from the strike line up the lower part of the highway (the far part of the edge
/// stays plain) and ends in an upright cap with the meter's icon. Mirrored on the website by the
/// Rails component in web/components/stage/Scene.tsx.
///
/// Both are drawn by rail.gdshader from a few uniforms (one draw per rail and per cap), so they cost
/// next to nothing, and they're in the 3D scene, so they follow the camera and its perspective.
/// Neither relies on color alone: the segment count and how high it's lit carry the level, a notch
/// marks the line that matters (Surge's half-way, the crowd's danger line with fail on), and the
/// caps carry icons.
/// </summary>
public partial class StageScene
{
    /// <summary>How far up the highway the rails run from the strike line, in world units.</summary>
    public const float RailLen = 4.2f;

    private const float RailW = 0.2f;
    private const float RailH = 0.08f;
    private const float SegNear = StrikeZ + 0.1f; // the segments start at the strike line
    private const float CapRun = 0.95f;           // the rail runs on below the strike line, under its cap
    private const float CapSize = 0.3f;
    private const int CrowdSegments = 8; // the bottom two are the danger zone
    private const int SurgeSegments = 8; // a completed phrase fills two

    /// <summary>The crowd's danger line: below it the meter's red, and with fail on, empty ends the song.</summary>
    public const float CrowdDanger = 0.25f;

    private static float RailX => LaneW * 2.5f + 0.13f;

    private static readonly Color CrowdGreen = new Color("3ddc84").SrgbToLinear();
    private static readonly Color CrowdAmber = new Color("ffb22e").SrgbToLinear();
    private static readonly Color CrowdRed = new Color("ff4d5e").SrgbToLinear();
    private static readonly Color SurgeCharge = new Color("5cc8ff").SrgbToLinear();

    private ShaderMaterial _crowdRail = null!, _surgeRail = null!, _crowdCap = null!, _surgeCap = null!;
    private MeshInstance3D _crowdCapMesh = null!, _surgeCapMesh = null!;

    private float _crowd = Riffover.Game.Health.Start;
    private bool _noFail;
    private float _crowdShown = Riffover.Game.Health.Start;
    private float _surgeShown;
    private float _surgeLast = -1;
    private float _surgeFlash, _surgeFlashLo, _surgeFlashHi;

    /// <summary>The crowd meter for this frame (ignored while Demo is on).</summary>
    public void SetCrowd(float health, bool noFail)
    {
        _crowd = health;
        _noFail = noFail;
    }

    private void BuildRails()
    {
        var rail = GD.Load<Shader>("res://assets/shaders/rail.gdshader");
        var cap = GD.Load<Shader>("res://assets/shaders/rail_cap.gdshader");
        var box = new BoxMesh { Size = new Vector3(RailW, RailH, RailLen + CapRun) };
        var tile = new QuadMesh { Size = new Vector2(CapSize, CapSize) };

        ShaderMaterial Rail(int segments)
        {
            var m = new ShaderMaterial { Shader = rail };
            m.SetShaderParameter("size", new Vector3(RailW, RailH, RailLen + CapRun));
            m.SetShaderParameter("seg_start", CapRun);
            m.SetShaderParameter("segments", segments);
            return m;
        }

        ShaderMaterial Cap(int icon)
        {
            var m = new ShaderMaterial { Shader = cap };
            m.SetShaderParameter("size", new Vector2(CapSize, CapSize));
            m.SetShaderParameter("icon", icon);
            return m;
        }

        _crowdRail = Rail(CrowdSegments);
        _surgeRail = Rail(SurgeSegments);
        _surgeRail.SetShaderParameter("mark", 0.5f);
        _surgeRail.SetShaderParameter("inner", -1f);
        _crowdCap = Cap(0);
        _surgeCap = Cap(1);

        var z = SegNear + (CapRun - RailLen) / 2;
        AddMesh(box, new Vector3(-RailX, DeckY + RailH / 2, z), _crowdRail);
        AddMesh(box, new Vector3(RailX, DeckY + RailH / 2, z), _surgeRail);
        _crowdCapMesh = AddMesh(tile, CapPosition(-1), _crowdCap);
        _surgeCapMesh = AddMesh(tile, CapPosition(1), _surgeCap);
    }

    /// <summary>
    /// The caps stand on the rails a little in front of the strike line: from the camera, anything
    /// standing at the line itself would hide the bottom segments behind it.
    /// </summary>
    private static Vector3 CapPosition(int side) => new(side * RailX, DeckY + RailH + CapSize / 2 + 0.01f, SegNear + CapRun - 0.16f);

    private void UpdateRails(float dt)
    {
        var t = (float)_clock;
        float crowd, surge;
        bool surgeOn, noFail;
        if (Demo)
        {
            (crowd, surge, surgeOn) = DemoSong.Meters(_time);
            noFail = true;
        }
        else
        {
            (crowd, surge, surgeOn, noFail) = (_crowd, _surgeMeter, _surgeOn, _noFail);
        }

        // Ease the levels, so a hit or a miss slides the meter instead of snapping it.
        var ease = 1 - MathF.Exp(-dt * 9);
        _crowdShown += (Math.Clamp(crowd, 0, 1) - _crowdShown) * ease;
        _surgeShown += (Math.Clamp(surge, 0, 1) - _surgeShown) * (1 - MathF.Exp(-dt * 12));

        // The crowd: lit in the color of how they feel; the danger zone marked, and pulsing when
        // they're about to give up, only when that can end the song.
        var c = _crowdShown;
        var danger = c < CrowdDanger;
        var lit = danger ? CrowdRed : c < 0.5f ? CrowdAmber : CrowdGreen;
        var pulse = danger && !noFail && !LessFlash ? 0.62f + 0.38f * (0.5f + 0.5f * MathF.Sin(t * 7f)) : 1f;
        _crowdRail.SetShaderParameter("fill", c);
        _crowdRail.SetShaderParameter("lit_color", Hdr(lit, 1.7f));
        _crowdRail.SetShaderParameter("pulse", pulse);
        _crowdRail.SetShaderParameter("zone", noFail ? 0f : CrowdDanger);
        _crowdRail.SetShaderParameter("zone_color", new Vector3(0.11f, 0.014f, 0.024f));
        _crowdRail.SetShaderParameter("mark", noFail ? -1f : CrowdDanger);
        _crowdRail.SetShaderParameter("mark_color", danger && !noFail ? Hdr(CrowdRed, 1.6f * pulse) : new Vector3(0.32f, 0.07f, 0.09f));
        _crowdCap.SetShaderParameter("lit_color", Hdr(lit, 1.4f));
        _crowdCap.SetShaderParameter("icon_color", Hdr(lit, (danger && !noFail ? 1.5f : 1.1f) * pulse));
        _crowdCap.SetShaderParameter("live", danger && !noFail ? pulse : 0f);

        // Surge: flash the stretch just earned (a completed phrase, or the whammy topping it up).
        if (_surgeLast >= 0 && surge > _surgeLast + 0.0005f && !surgeOn)
        {
            var big = surge - _surgeLast > 0.1f;
            var lo = MathF.Floor(_surgeLast * SurgeSegments + 0.001f) / SurgeSegments;
            _surgeFlashLo = _surgeFlash > 0.05f ? Math.Min(_surgeFlashLo, lo) : lo;
            _surgeFlashHi = surge;
            _surgeFlash = Math.Max(_surgeFlash, big ? 1f : 0.55f);
        }

        _surgeLast = surge;
        _surgeFlash *= MathF.Exp(-dt * 3f);

        var ready = surge >= 0.5f && !surgeOn;
        var hotColor = Hdr(SurgeLinear, 2.6f);
        var surgeLit = surgeOn ? hotColor : ready ? Hdr(SurgeLinear, 2.1f) : Hdr(SurgeCharge, 1.6f);
        var breathe = ready ? 0.88f + 0.12f * MathF.Sin(t * 4f) : 1f;
        var glow = Demo ? (surgeOn ? 1f : 0f) : _surgeGlow;
        _surgeRail.SetShaderParameter("fill", _surgeShown);
        _surgeRail.SetShaderParameter("lit_color", surgeLit);
        _surgeRail.SetShaderParameter("pulse", breathe);
        _surgeRail.SetShaderParameter("mark_color", ready || surgeOn ? Hdr(SurgeLinear, 2.2f) : new Vector3(0.3f, 0.5f, 0.7f));
        _surgeRail.SetShaderParameter("flash", _surgeFlash);
        _surgeRail.SetShaderParameter("flash_lo", _surgeFlashLo);
        _surgeRail.SetShaderParameter("flash_hi", _surgeFlashHi);
        _surgeRail.SetShaderParameter("hot", glow);
        _surgeRail.SetShaderParameter("hot_color", new Vector3(0.25f, 0.75f, 1.5f));
        _surgeRail.SetShaderParameter("rail_time", t);
        _surgeCap.SetShaderParameter("lit_color", surgeLit);
        _surgeCap.SetShaderParameter("icon_color", surge <= 0.001f ? new Vector3(0.3f, 0.3f, 0.34f) : surgeLit * breathe);
        _surgeCap.SetShaderParameter("live", ready || surgeOn ? breathe : 0f);

        // The caps stand upright, tipped back to face the camera.
        FaceCamera(_crowdCapMesh);
        FaceCamera(_surgeCapMesh);
    }

    private void FaceCamera(MeshInstance3D cap)
    {
        var to = _camera.GlobalPosition - cap.GlobalPosition;
        var pitch = MathF.Atan2(to.Y, new Vector2(to.Z, 0).Length());
        cap.Rotation = new Vector3(-pitch, 0, 0);
    }

    private static Vector3 Hdr(Color linear, float k) => new(linear.R * k, linear.G * k, linear.B * k);

    /// <summary>
    /// Where the strike-line ends of the rails are on screen, in HUD (canvas) coordinates: the middle
    /// of each cap. The HUD's multiplier sits beside the left one.
    /// </summary>
    public bool RailCapsOnScreen(out Vector2 left, out Vector2 right)
    {
        left = right = default;
        if (_camera == null || !_camera.IsInsideTree())
        {
            return false;
        }

        // From the rest framing: the multiplier beside the cap holds still while the camera sways.
        var cam = HudCamera;
        var l = _hw.GlobalTransform * CapPosition(-1);
        var r = _hw.GlobalTransform * CapPosition(1);
        if (cam.IsPositionBehind(l) || cam.IsPositionBehind(r))
        {
            return false;
        }

        left = cam.UnprojectPosition(l);
        right = cam.UnprojectPosition(r);
        return true;
    }
}
