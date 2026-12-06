using System.Collections.Generic;
using Godot;

namespace Riffover.Stage;

/// <summary>
/// Two players: two highways side by side on the one runway, each a little smaller and centered in
/// its half of the screen. Everything on a highway (board, frets, gems, flames, rails, sparks) is
/// built under <see cref="_hw"/>, so player 1's moves left and shrinks about its strike line (notes
/// still cross the line on time) and player 2's, a <see cref="HighwayOnly"/> copy of the stage
/// with no venue, crowd or camera of its own, sits on the right. The venue, crowd, band and lights
/// stay shared. The camera pulls back a touch to fit both.
/// </summary>
public partial class StageScene
{
    /// <summary>Each highway's size with two players, and how far each sits from the middle.</summary>
    public const float TwoUpScale = 0.66f;

    public const float TwoUpGap = 0.3f;

    public static float TwoUpX => TwoUpGap / 2 + BoardW / 2 * TwoUpScale;

    /// <summary>Only the highway: player 2's, added under the main stage, sharing its world and camera.</summary>
    public bool HighwayOnly { get; init; }

    /// <summary>Show two highways (player 1's on the left, <see cref="Partner"/>'s on the right). Ignored by the demo loop.</summary>
    public bool TwoUp { get; set; }

    private bool TwoUpOn => TwoUp && !Demo && !HighwayOnly;

    private Node3D _hw = null!;
    private Node3D _into = null!; // where Build* adds nodes: the stage, or the highway while building it
    private StageScene? _partner;
    private float _twoUpView;
    private bool? _twoUpPlaced;
    private MeshInstance3D? _deck;
    private readonly List<MeshInstance3D> _deckTrims = new();

    /// <summary>Player 2's highway (made the first time it's asked for). Feed it like the stage: SetSong, SetZones, SetCrowd, Hit.</summary>
    public StageScene Partner
    {
        get
        {
            if (_partner == null)
            {
                _partner = new StageScene { Name = "Player2Highway", HighwayOnly = true, Demo = false, Visible = false };
                _partner._effects = _effects;
                AddChild(_partner);
                _twoUpPlaced = null; // place it next frame
            }

            return _partner;
        }
    }

    private void UpdateTwoUp()
    {
        var on = TwoUpOn;
        if (_partner != null)
        {
            _partner.Visible = on;
            _partner.ProcessMode = on ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        }

        if (on == _twoUpPlaced)
        {
            return;
        }

        _twoUpPlaced = on;
        Place(_hw, on ? -TwoUpX : 0, on ? TwoUpScale : 1);
        if (_partner != null)
        {
            Place(_partner._hw, TwoUpX, TwoUpScale);
        }

        // The runway under them widens to carry both.
        var outer = on ? TwoUpX + BoardW / 2 * TwoUpScale : BoardW / 2;
        if (_deck != null)
        {
            _deck.Scale = new Vector3((outer * 2 + 0.1f) / (BoardW + 0.1f), 1, 1);
        }

        for (var i = 0; i < _deckTrims.Count; i++)
        {
            var p = _deckTrims[i].Position;
            _deckTrims[i].Position = new Vector3((i == 0 ? -1 : 1) * (outer + 0.06f), p.Y, p.Z);
        }

        static void Place(Node3D hw, float x, float scale)
        {
            // Shrink about the middle of the strike line, so notes reach it when they should.
            hw.Scale = new Vector3(scale, scale, scale);
            hw.Position = new Vector3(x, DeckY * (1 - scale), StrikeZ * (1 - scale));
        }
    }
}
