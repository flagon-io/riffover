using System;
using Godot;
using Riffover.Game;

namespace Riffover.Stage;

/// <summary>
/// A highway the way its player set it (<see cref="PlayerLook"/>): note speed, left-handed, the lanes' colors and a shape per
/// lane. Also LESS FLASHING and LESS MOTION, which are for the whole screen.
/// </summary>
public partial class StageScene
{
    /// <summary>Turns bright, quick flashes down: hits, the strike line, the marquee and the surge lightning.</summary>
    public static bool LessFlash { get; set; }

    /// <summary>Holds the camera still and slows the moving lights.</summary>
    public static bool LessMotion { get; set; }

    /// <summary>Notes disappear before the strike line (the VANISHING NOTES modifier).</summary>
    public bool Vanish { get; set; }

    /// <summary>How much of a note still shows at this point: 1, or falling to 0 before the strike line with <see cref="Vanish"/>.</summary>
    private float Seen(float z) => Vanish ? 1f - Smoothstep(VanishZ, VanishZ + (StrikeZ - FarZ) * 0.12f, z) : 1f;

    private const float VanishZ = FarZ + (StrikeZ - FarZ) * 0.68f;

    /// <summary>The nearest point a sustain still coming is drawn from: its tail goes with its note.</summary>
    private float TailFrom => Vanish ? VanishZ : StrikeZ;

    private const float CalmFlash = 0.3f;

    private readonly PlayerLook _look = new();
    private float _speed = Speed;
    private Color[] _guitarLin = LaneLinear, _drumLin = DrumLinear;
    private Color[] _guitarRgb = LaneColors, _drumRgb = DrumColors;

    /// <summary>A shape's cap on each note, per lane of the guitar's five colors, and the mark on each fret.</summary>
    private readonly MultiMesh[] _shapeCaps = new MultiMesh[5];
    private readonly int[] _shapeCount = new int[5];
    private readonly MeshInstance3D[] _fretShapes = new MeshInstance3D[5];

    /// <summary>The drum lanes' colors as guitar lanes: the kick is orange, then red, yellow, blue and green.</summary>
    private static readonly int[] DrumAsGuitar = { 4, 1, 2, 3, 0 };

    public static int DrumColor(int lane) => DrumAsGuitar[lane];

    /// <summary>How many seconds of song the highway shows ahead of the strike line.</summary>
    public double Ahead => (StrikeZ - FarZ) / _speed;

    /// <summary>Which guitar color a lane has: its own, or a drum lane's.</summary>
    private int ColorOf(int lane) => Drums ? DrumAsGuitar[lane] : lane;

    /// <summary>Shows a player's look. Cheap when nothing changed, so it's called each frame.</summary>
    public void SetLook(PlayerLook look)
    {
        if (look.Speed == _look.Speed && look.Lefty == _look.Lefty && look.Colors == _look.Colors && look.Shapes == _look.Shapes && look.Board == _look.Board)
        {
            return;
        }

        (_look.Speed, _look.Lefty, _look.Colors, _look.Shapes, _look.Board) = (look.Speed, look.Lefty, look.Colors, look.Shapes, look.Board);
        _speed = Speed * look.Speed / 100f;
        _guitarRgb = Array.ConvertAll(look.Palette.Lanes, h => new Color(h));
        _drumRgb = Array.ConvertAll(DrumAsGuitar, l => _guitarRgb[l]);
        _guitarLin = Array.ConvertAll(_guitarRgb, c => c.SrgbToLinear());
        _drumLin = Array.ConvertAll(_drumRgb, c => c.SrgbToLinear());
        _board.SetShaderParameter("speed", _speed);
        _board.SetShaderParameter("design", BoardDesigns.IndexOf(look.Board));
        ApplyLayout();
    }

    /// <summary>Green is a circle, red a square, yellow a triangle, blue a diamond and orange a bar.</summary>
    private static Mesh ShapeMesh(int color, float size) => color switch
    {
        1 => new BoxMesh { Size = new Vector3(size * 1.7f, 0.05f, size * 1.7f) },
        2 => new PrismMesh { Size = new Vector3(size * 2.4f, size * 2.1f, 0.05f) }, // standing; ShapeTurn lays it down
        3 => new CylinderMesh { TopRadius = size * 1.25f, BottomRadius = size * 1.3f, Height = 0.05f, RadialSegments = 4, Rings = 1 },
        4 => new BoxMesh { Size = new Vector3(size * 2.3f, 0.05f, size * 0.85f) },
        _ => new CylinderMesh { TopRadius = size, BottomRadius = size * 1.04f, Height = 0.05f, RadialSegments = 32, Rings = 1 },
    };

    /// <summary>Lays the triangle flat, pointing up the highway.</summary>
    private Basis ShapeTurn(int lane) => ColorOf(lane) == 2 ? new Basis(Vector3.Right, -Mathf.Pi / 2) : Basis.Identity;

    private void BuildShapes()
    {
        for (var c = 0; c < 5; c++)
        {
            _shapeCaps[c] = Instanced(ShapeMesh(c, 0.13f), MaxGems, PlasticInstanced(0.35f, 0.3f, 0.12f));
        }

        for (var l = 0; l < 5; l++)
        {
            _fretShapes[l] = new MeshInstance3D { Position = new Vector3(0, DeckY + 0.06f, 0), Layers = 1 | PlayLayer, Visible = false };
            _fretGroups[l].AddChild(_fretShapes[l]);
        }
    }

    private void ApplyShapes()
    {
        for (var l = 0; l < 5; l++)
        {
            _fretShapes[l].Visible = _look.Shapes;
            if (_look.Shapes)
            {
                _fretShapes[l].Basis = ShapeTurn(l);
                _fretShapes[l].Mesh = ShapeMesh(ColorOf(l), 0.1f);
                _fretShapes[l].MaterialOverride = Plastic(_laneLin[l], emission: 0.6f, rim: 0.2f);
            }
        }
    }

    /// <summary>A note's cap in its lane's shape. False when shapes are off, and the round cap is drawn instead.</summary>
    private bool AddShape(int lane, Transform3D at, Color color)
    {
        var c = ColorOf(lane);
        if (!_look.Shapes || _shapeCount[c] >= MaxGems)
        {
            return false;
        }

        _shapeCaps[c].SetInstanceTransform(_shapeCount[c], at);
        _shapeCaps[c].SetInstanceColor(_shapeCount[c], color);
        _shapeCount[c]++;
        return true;
    }

    private void ShowShapes()
    {
        for (var c = 0; c < 5; c++)
        {
            _shapeCaps[c].VisibleInstanceCount = _shapeCount[c];
            _shapeCount[c] = 0;
        }
    }
}
