using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.Stage;

/// <summary>
/// The song's picture on the big screens: behind the band in the arena, and on the two beside the stage in the stadium.
/// A background fills the screen it's on; a cover stands whole in the middle, the lights still going either side of it.
/// </summary>
public partial class StageScene
{
    /// <summary>A screen that shows a picture: its material, its shape, and whether it's the wide one behind the band.</summary>
    private readonly List<(ShaderMaterial Mat, float Aspect, bool Wide)> _artScreens = new();

    private Texture2D? _cover, _background;
    private float _artOn;

    /// <summary>The song's cover and background, or null for none. Call each frame.</summary>
    public void ShowArt(Texture2D? cover, Texture2D? background)
    {
        if (cover == null && background == null)
        {
            _artWanted = false; // the picture stays up while it fades
            return;
        }

        _artWanted = true;
        if (ReferenceEquals(cover, _cover) && ReferenceEquals(background, _background) && _artOnScreens == _artScreens.Count)
        {
            return;
        }

        (_cover, _background, _artOnScreens) = (cover, background, _artScreens.Count);
        foreach (var (mat, aspect, wide) in _artScreens)
        {
            var fills = wide && background != null;
            var picture = fills ? background! : cover ?? background!;
            mat.SetShaderParameter("art", picture);
            mat.SetShaderParameter("art_aspect", picture.GetWidth() / (float)Math.Max(1, picture.GetHeight()));
            mat.SetShaderParameter("wall_aspect", aspect);
            mat.SetShaderParameter("art_fills", fills || !wide);
        }
    }

    private bool _artWanted;
    private int _artOnScreens;

    private void UpdateArt(float delta)
    {
        var to = _artWanted ? 1f : 0f;
        if (Mathf.IsEqualApprox(_artOn, to) && _artOn == to)
        {
            return;
        }

        _artOn = Mathf.MoveToward(_artOn, to, delta * 1.6f);
        foreach (var (mat, _, _) in _artScreens)
        {
            mat.SetShaderParameter("art_on", _artOn);
        }
    }
}
