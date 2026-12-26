using System;
using Godot;
using Riffover.Game;

namespace Riffover.Stage;

/// <summary>
/// Surge on the highway: electricity with depth, not a tint. Each highway draws its own from its own
/// player's Surge (player 2's highway is its own StageScene), in layers that sit around and under
/// the notes, never over them:
///   - the board (board.gdshader, surge_layers): it darkens and cools; an energy field glows 0.9
///     units below it, seen through it with parallax, moving with the notes; arcs jump between
///     nodes along the lane dividers; the lane edges glow; hits crackle out from the fret;
///   - curtains (surge_curtain.gdshader) standing on both lane edges: a glow rising off them and
///     lightning crawling along them toward the strike line, with branches flicking up;
///   - spill: the light Surge throws on the floor beside the runway;
///   - activation: a jagged front races up the board and both curtains, the strike line flashes
///     white, sparks burst off every fret, and a short synthesized zap plays;
///   - drain: as the meter empties the arcs thin out and the whole effect weakens, then falters
///     (<see cref="SurgeLook.Stutter"/>: at most 2.5 soft dips a second, never dark).
/// Graphics: HIGHWAY EFFECTS FULL draws it all; REDUCED (LOW) drops the field's parallax and a
/// bolt per edge, and thins the arcs; OFF keeps only a steady glow (no lightning, flicker or flash).
/// </summary>
public partial class StageScene
{
    private const float CurtainH = 0.8f;
    private const float CurtainLean = 0.5f; // radians outward from upright, so the camera sees it, over the crowd
    private const float CurtainNear = 0.8f; // the curtains start this far in front of the strike line
    private const float SpillW = 2.6f;
    private static float CurtainLen => StrikeZ + CurtainNear - (FarZ + 2);
    private static float CurtainX => BoardW / 2 + 0.005f; // the runway's outer edge, beyond the meters on the rails

    private static AudioStreamWav? _zapSound;

    private ShaderMaterial _curtainMat = null!, _spillMat = null!;
    private readonly MeshInstance3D[] _curtains = new MeshInstance3D[2];
    private readonly MeshInstance3D[] _spills = new MeshInstance3D[2];
    private AudioStreamPlayer? _zap;
    private bool _surgeWasOn;
    private float _surgeShownFx;
    private float _surgeAge = 99;
    private readonly float[] _surgeHit = new float[5];
    private readonly float[] _surgePrevFlash = new float[5];
    private readonly float[] _surgeHitX = new float[5];
    private float _surgeKick;

    private void BuildSurge()
    {
        var shader = GD.Load<Shader>("res://assets/shaders/surge_curtain.gdshader");
        ShaderMaterial Mat(int mode, Vector2 size)
        {
            // Over the board (transparent, so sorted) whatever the sort says, as the zone strips are.
            var m = new ShaderMaterial { Shader = shader, RenderPriority = 2 };
            m.SetShaderParameter("mode", mode);
            m.SetShaderParameter("size", size);
            return m;
        }

        _curtainMat = Mat(0, new Vector2(CurtainLen, CurtainH));
        _spillMat = Mat(1, new Vector2(CurtainLen, SpillW));
        var zMid = StrikeZ + CurtainNear - CurtainLen / 2;
        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? -1 : 1;
            // Each side its own material copy, so the two edges don't crackle in step.
            var curtainMat = i == 0 ? _curtainMat : (ShaderMaterial)_curtainMat.Duplicate();
            curtainMat.SetShaderParameter("side", (float)side);
            _curtains[i] = new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(CurtainLen, CurtainH) },
                MaterialOverride = curtainMat,
                // Stood on the edge, leaning out: the quad's x runs from the strike line up the highway, its y up and out.
                Transform = new Transform3D(Curtain(side), new Vector3(side * CurtainX, DeckY + 0.012f, zMid) + Curtain(side).Y * (CurtainH / 2)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false,
            };
            _into.AddChild(_curtains[i]);

            // The spill lies on the floor beside the runway: x up the highway, y outward.
            var spillMat = i == 0 ? _spillMat : (ShaderMaterial)_spillMat.Duplicate();
            _spills[i] = new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(CurtainLen, SpillW) },
                MaterialOverride = spillMat,
                Transform = new Transform3D(new Basis(new Vector3(0, 0, -1), new Vector3(side, 0, 0), new Vector3(0, -side, 0)),
                    new Vector3(side * (BoardW / 2 + 0.05f + SpillW / 2), 0.02f, zMid)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false,
            };
            _into.AddChild(_spills[i]);
        }
    }

    private static Basis Curtain(int side)
    {
        var up = new Vector3(side * MathF.Sin(CurtainLean), MathF.Cos(CurtainLean), 0);
        var along = new Vector3(0, 0, -1);
        return new Basis(along, up, along.Cross(up));
    }

    /// <summary>Screenshots: Surge went on this many seconds ago (to catch the activation front mid-run).</summary>
    public void DebugSurgeAge(float seconds)
    {
        _surgeWasOn = true;
        _surgeAge = seconds;
    }

    private void UpdateSurge(float dt)
    {
        var on = !Demo && _surgeOn;
        var quality = LessFlash ? 0 : (int)_effects;
        if (on && !_surgeWasOn)
        {
            SurgeActivated();
        }

        _surgeWasOn = on;
        _surgeAge += dt;
        _surgeShownFx = SurgeLook.Ease(_surgeShownFx, on, dt);

        // Hits while Surge is on crackle (a fret's flash jumping up is a hit).
        var decay = MathF.Exp(-dt * 9f);
        _surgeKick *= decay;
        for (var l = 0; l < 5; l++)
        {
            _surgeHit[l] *= decay;
            if (on && _flash[l] > _surgePrevFlash[l] + 0.25f)
            {
                if (Drums && l == DrumKickLane)
                {
                    _surgeKick = 1;
                }
                else
                {
                    _surgeHit[l] = 1;
                    _sparks.Burst(X(l), SurgeLinear, 6);
                }
            }

            _surgePrevFlash[l] = _flash[l];
            _surgeHitX[l] = X(l);
        }

        var strength = SurgeLook.Strength(_surgeShownFx, _surgeMeter, _clock, quality);
        var (wave, waveK) = quality > 0 ? SurgeLook.Wave(_surgeAge) : (-1f, 0f);
        var flash = LessFlash ? 0 : SurgeLook.Flash(_surgeAge);
        var arcs = SurgeLook.Arcs(_surgeMeter);
        var t = (float)(_clock % 3600);

        _board.SetShaderParameter("surge", strength);
        _board.SetShaderParameter("surge_quality", quality);
        _board.SetShaderParameter("surge_time", t);
        _board.SetShaderParameter("surge_arcs", arcs);
        _board.SetShaderParameter("surge_wave", wave);
        _board.SetShaderParameter("surge_wave_k", waveK);
        _board.SetShaderParameter("surge_flash", flash);
        _board.SetShaderParameter("hit_x", _surgeHitX);
        _board.SetShaderParameter("hit_k", _surgeHit);
        _board.SetShaderParameter("kick_k", _surgeKick);

        var visible = strength > 0.002f || waveK > 0.002f;
        for (var i = 0; i < 2; i++)
        {
            _curtains[i].Visible = visible;
            _spills[i].Visible = visible;
            if (!visible)
            {
                continue;
            }

            foreach (var mi in new[] { _curtains[i], _spills[i] })
            {
                var m = (ShaderMaterial)mi.MaterialOverride;
                m.SetShaderParameter("surge", Math.Max(strength, waveK));
                m.SetShaderParameter("quality", quality);
                m.SetShaderParameter("surge_time", t);
                m.SetShaderParameter("arcs", arcs);
                m.SetShaderParameter("wave", wave < 0 ? -1f : wave + CurtainNear);
                m.SetShaderParameter("wave_k", waveK);
            }

            // The spill lies on the floor wherever this highway sits (two players move and shrink it).
            var floorInHw = _hw.GlobalTransform.AffineInverse() * new Vector3(0, 0.02f, 0);
            var p = _spills[i].Position;
            _spills[i].Position = new Vector3(p.X, floorInHw.Y, p.Z);
        }
    }

    /// <summary>Surge just went on: the front starts its run, sparks fly off every fret, and it zaps.</summary>
    private void SurgeActivated()
    {
        _surgeAge = 0;
        if (_effects != EffectsLevel.Off)
        {
            for (var l = 0; l < 5; l++)
            {
                if (!(Drums && l == DrumKickLane))
                {
                    _sparks.Burst(X(l), SurgeLinear, 18);
                }
            }
        }

        if (_zap == null)
        {
            _zapSound ??= Audio.Synth.SurgeZap();
            _zap = new AudioStreamPlayer { Name = "SurgeZap", Stream = _zapSound, VolumeDb = -9f };
            AddChild(_zap);
        }

        _zap.Play();
    }
}
