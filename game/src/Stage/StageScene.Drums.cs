using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.Stage;

/// <summary>
/// The drum highway: the same board split into four pad lanes (red, yellow, blue, green), with
/// the kick as a bar across the whole highway. Drum charts use lane 0 for the kick and 1-4 for
/// the pads, so the guitar's five frets map onto them: fret 0 hides, frets 1-4 move onto the pads.
/// </summary>
public partial class StageScene
{
    public const int DrumKickLane = 0;

    /// <summary>Pad lane width: four pads span the board's five guitar lanes.</summary>
    public const float PadW = LaneW * 5 / 4;

    private static readonly string[] DrumHex = { "ff922b", "ff4d5e", "ffd43b", "4dabf7", "3ddc84" };
    public static readonly Color[] DrumColors = Array.ConvertAll(DrumHex, h => new Color(h));
    private static readonly Color[] DrumLinear = Array.ConvertAll(DrumHex, h => new Color(h).SrgbToLinear());

    private bool _drums;
    private Color[] _laneLin = LaneLinear;
    private readonly List<Node3D> _fretGroups = new();
    private readonly List<MeshInstance3D> _flameMeshes = new();
    private MultiMesh _kickGems = null!;
    private MeshInstance3D _kickBar = null!;
    private ShaderMaterial _kickBarMat = null!;

    /// <summary>Show the drum highway instead of the guitar's (ignored by the demo loop, which is guitar).</summary>
    public bool Drums
    {
        get => _drums && !Demo;
        set => _drums = value; // applied next frame (UpdateKickBar)
    }

    /// <summary>The x position of a lane's center in the current layout.</summary>
    public float X(int lane) => (_look.Lefty ? -1 : 1) * (Drums ? lane == DrumKickLane ? 0 : (lane - 2.5f) * PadW : LaneX(lane));

    private void BuildDrums()
    {
        // The kick gem: a flat bar across the board.
        var width = PadW * 4 - 0.2f;
        _kickGems = Instanced(new BoxMesh { Size = new Vector3(width, 0.07f, 0.16f) }, 32, PlasticInstanced(0.35f, 0.4f, 0.25f));

        // The kick's strike bar, at the fret line, lit when the kick lands.
        _kickBarMat = Plastic(DrumLinear[DrumKickLane], emission: 0.2f, rim: 0.4f);
        _kickBar = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(width + 0.1f, 0.03f, 0.07f) },
            MaterialOverride = _kickBarMat,
            Position = new Vector3(0, DeckY + 0.015f, StrikeZ),
            Layers = 1 | PlayLayer,
            Visible = false,
        };
        _into.AddChild(_kickBar);
    }

    /// <summary>Move frets and flames, and recolor them, for the layout in use.</summary>
    private void ApplyLayout()
    {
        var drums = Drums;
        _laneLin = drums ? _drumLin : _guitarLin;
        for (var l = 0; l < _fretGroups.Count; l++)
        {
            var group = _fretGroups[l];
            group.Visible = !(drums && l == DrumKickLane);
            group.Position = new Vector3(X(l), 0, StrikeZ);
            group.Scale = drums ? new Vector3(1.15f, 1, 1.15f) : Vector3.One;
            var c = _laneLin[l];
            _frets[l].RingMat.SetShaderParameter("tint", new Vector3(c.R, c.G, c.B));
        }

        for (var l = 0; l < _flameMeshes.Count; l++)
        {
            var pos = _flameMeshes[l].Position;
            _flameMeshes[l].Position = new Vector3(X(l), pos.Y, pos.Z);
            _flames[l].SetShaderParameter("color", drums ? _drumRgb[l] : _guitarRgb[l]);
        }

        var kick = _drumLin[DrumKickLane];
        _kickBarMat.SetShaderParameter("tint", new Vector3(kick.R, kick.G, kick.B));
        ApplyShapes();
        _kickBar.Visible = drums;
        _board.SetShaderParameter("lane_w", drums ? PadW : LaneW);
        _board.SetShaderParameter("lanes", drums ? 4f : 5f);
    }

    private bool _layoutDrums;

    private void UpdateKickBar()
    {
        // Demo toggles with the menus; re-apply when the effective layout changes.
        if (_layoutDrums != Drums)
        {
            _layoutDrums = Drums;
            ApplyLayout();
        }

        if (!Drums)
        {
            return;
        }

        var f = Math.Max(_flash[DrumKickLane], _held[DrumKickLane] ? 0.35f : 0f);
        _kickBarMat.SetShaderParameter("emission", 0.2f + f * 2.4f);
        _kickBar.Position = new Vector3(0, DeckY + 0.015f - f * 0.008f, StrikeZ);
    }

    /// <param name="width">Width relative to the kick bar (open notes span the five guitar lanes).</param>
    private void AddKickGem(ref int ki, float headZ, float fadeIn, Color color, bool surge, float width = 1)
    {
        if (ki >= _kickGems.InstanceCount)
        {
            return;
        }

        var s = Math.Max(0.001f, fadeIn);
        _kickGems.SetInstanceTransform(ki, new Transform3D(Basis.Identity.Scaled(new Vector3(s * width, 1, 1)), new Vector3(0, DeckY + 0.05f, headZ)));
        _kickGems.SetInstanceColor(ki, surge ? SurgeLinear.Lerp(color, 0.25f) * 2.2f : color);
        ki++;
    }
}
