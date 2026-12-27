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

    /// <summary>Lets the camera see this many more pieces.</summary>
    public void Reveal(int count)
    {
        while (count > 0 && _held3D.TryDequeue(out var piece))
        {
            if (IsInstanceValid(piece))
            {
                Warm(piece);
                count -= piece.IsVisibleInTree() ? 1 : 0;
            }
        }
    }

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
