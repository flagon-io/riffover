using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Riffover.Stage;

/// <summary>
/// Bringing the stage in a few pieces at a time, so no single frame waits for all of its shaders (Main.Warmup.cs).
/// While it's held back, the camera only sees <see cref="WarmLayer"/>, which starts out with nothing but the lights on
/// it. The scene still renders, which has the engine compile what every piece needs in the background; then
/// <see cref="Reveal"/> puts pieces on the layer. Nothing's own visibility is touched.
/// </summary>
public partial class StageScene
{
    private const uint WarmLayer = 1u << 19;
    private const uint AllLayers = (1u << 20) - 1;

    private readonly Queue<VisualInstance3D> _held3D = new();
    private readonly List<VisualInstance3D> _onWarmLayer = new();
    private readonly HashSet<string> _kindsShown = new();

    /// <summary>The stage is held back, or only part of it shows.</summary>
    public bool HeldBack { get; private set; }

    /// <summary>Pieces still to bring in.</summary>
    public int PiecesLeft => _held3D.Count;

    /// <summary>Hides the whole stage from the camera, to bring back with <see cref="Reveal"/>.</summary>
    public void HoldBack()
    {
        ShowAll(); // starting over
        HeldBack = true;
        _camera.CullMask = WarmLayer;
        _kindsShown.Clear();
        var pieces = FindChildren("*", nameof(VisualInstance3D), recursive: true, owned: false).OfType<VisualInstance3D>().ToList();
        foreach (var light in pieces.OfType<Light3D>())
        {
            Warm(light);
        }

        // What's on screen first: a hidden piece costs nothing to bring in.
        foreach (var piece in pieces.Where(p => p is not Light3D).OrderByDescending(p => p.IsVisibleInTree()))
        {
            _held3D.Enqueue(piece);
        }
    }

    /// <summary>
    /// Lets the camera see this many more kinds of piece. The first of a kind may make the drawing wait for a shader;
    /// the rest of it, and hidden pieces, cost nothing and come along.
    /// </summary>
    public void Reveal(int kinds)
    {
        while (_held3D.TryPeek(out var piece))
        {
            if (IsInstanceValid(piece))
            {
                if (piece.IsVisibleInTree() && !_kindsShown.Contains(KindOf(piece)))
                {
                    if (kinds-- <= 0)
                    {
                        return;
                    }

                    _kindsShown.Add(KindOf(piece));
                }

                Warm(piece);
            }

            _held3D.Dequeue();
        }
    }

    /// <summary>What decides the shaders a piece draws with: its materials and the shape of its mesh's data.</summary>
    private static string KindOf(VisualInstance3D piece)
    {
        if (piece is not GeometryInstance3D g)
        {
            return piece.GetClass();
        }

        var many = (g as MultiMeshInstance3D)?.Multimesh;
        var mesh = many?.Mesh ?? (g as MeshInstance3D)?.Mesh;
        var material = g.MaterialOverride ?? (mesh != null && mesh.GetSurfaceCount() > 0 ? mesh.SurfaceGetMaterial(0) : null);
        var shape = mesh is ArrayMesh a && a.GetSurfaceCount() > 0 ? $"{a.SurfaceGetFormat(0)}|{a.SurfaceGetPrimitiveType(0)}" : "";
        return $"{g.GetClass()}|{shape}|{many?.UseColors}|{many?.UseCustomData}|{KindOf(material)}|{KindOf(g.MaterialOverlay)}";
    }

    private static string KindOf(Material? material) => material switch
    {
        ShaderMaterial s => $"{s.Shader?.GetInstanceId()}",
        BaseMaterial3D b => $"{b.Transparency}|{b.ShadingMode}|{b.BlendMode}|{b.CullMode}|{b.EmissionEnabled}|{b.AlbedoTexture != null}",
        _ => material?.GetClass() ?? "",
    };

    /// <summary>Everything at once, as if it had never been held back.</summary>
    public void ShowAll()
    {
        if (!HeldBack)
        {
            return;
        }

        HeldBack = false;
        _camera.CullMask = AllLayers;
        foreach (var piece in _onWarmLayer.Where(IsInstanceValid))
        {
            piece.Layers &= ~WarmLayer;
        }

        _onWarmLayer.Clear();
        _held3D.Clear();
    }

    private void Warm(VisualInstance3D piece)
    {
        piece.Layers |= WarmLayer;
        _onWarmLayer.Add(piece);
    }
}
