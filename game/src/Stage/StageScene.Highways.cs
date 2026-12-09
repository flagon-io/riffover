using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.Stage;

/// <summary>
/// A band: one to four highways side by side on the one runway, each smaller and spread evenly
/// across it. Everything on a highway (board, frets, gems, flames, rails, sparks) is built under
/// <see cref="_hw"/>, so the stage's own highway (player 1's) moves aside and shrinks about its
/// strike line (notes still cross the line on time), and each other seat's is a
/// <see cref="HighwayOnly"/> copy of the stage with no venue, crowd or camera of its own. The venue,
/// crowd, band and lights stay shared; the crowd steps out so nobody stands on an outer highway, and the camera comes
/// in closer for a band so the highways span most of the screen.
/// </summary>
public partial class StageScene
{
    public const int MaxHighways = 4;

    /// <summary>
    /// Each highway's size and the gap between them, by how many there are (index 0: one highway). Like other band
    /// games, a full band's highways take most of the screen's width with narrow gaps, rather than shrinking into the
    /// middle; the crowd steps back to make room (<see cref="CrowdPush"/>).
    /// </summary>
    private static readonly (float Scale, float Gap)[] Layouts = { (1f, 0f), (0.72f, 0.25f), (0.6f, 0.16f), (0.5f, 0.12f) };

    /// <summary>How far the crowd steps out from the runway so nobody stands on a highway (meters each side).</summary>
    private float _crowdPush;

    /// <summary>
    /// The camera for each count (landscape, portrait), then the wide view <see cref="Focus"/> uses for three or more.
    /// A band's camera comes in closer and lower rather than pulling back, so the strike lines span most of the screen
    /// and each highway stays big where you read it, while the far ends still meet the stage.
    /// </summary>
    private static readonly (Vector3 Pos, float Look, float Fov, Vector3 PortraitPos, float PortraitFov)[] BandViews =
    {
        (new Vector3(0, 3.4f, 9.5f), 0.2f, 40f, new Vector3(0, 4.2f, 12f), 64f),
        (new Vector3(0, 3.6f, 9.0f), 0.0f, 46f, new Vector3(0, 5.6f, 13.5f), 74f),
        (new Vector3(0, 3.6f, 8.2f), -0.2f, 50f, new Vector3(0, 6.4f, 14.5f), 80f),
        (new Vector3(0, 3.6f, 7.8f), -0.3f, 55f, new Vector3(0, 7.0f, 15.5f), 86f),
        (new Vector3(0, 4.6f, 10f), -0.1f, 57f, new Vector3(0, 7.0f, 15.5f), 86f),
    };

    /// <summary>Where highway <paramref name="slot"/> of <paramref name="count"/> sits across the runway, and its size.</summary>
    public static (float X, float Scale) HighwayPlace(int slot, int count)
    {
        var (scale, gap) = Layouts[Math.Clamp(count, 1, MaxHighways) - 1];
        var pitch = BoardW * scale + gap;
        return ((slot - (count - 1) / 2f) * pitch, scale);
    }

    /// <summary>
    /// Online, with one player at this PC: their highway (the stage's own) in the middle at nearly a single player's size,
    /// and the other PCs' players smaller and faded at the sides, so it plays like single player and you can still see
    /// what they're up to.
    /// </summary>
    public bool Focus { get; set; }

    /// <summary>The middle highway's size, and the side ones', in <see cref="Focus"/>.</summary>
    private const float FocusMain = 0.84f, FocusSide = 0.4f, FocusGap = 0.5f;

    /// <summary>How see-through the side highways are in <see cref="Focus"/> (0 solid, 1 gone).</summary>
    private const float FocusFade = 0.55f;

    /// <summary>Where highway <paramref name="slot"/> sits in <see cref="Focus"/>: the first in the middle, the rest right, left, then further right.</summary>
    public static (float X, float Scale) FocusPlace(int slot)
    {
        if (slot <= 0)
        {
            return (0, FocusMain);
        }

        var side = slot % 2 == 1 ? 1 : -1;
        var ring = (slot - 1) / 2;
        var x = BoardW * FocusMain / 2 + FocusGap + BoardW * FocusSide / 2 + ring * (BoardW * FocusSide + FocusGap * 0.6f);
        return (side * x, FocusSide);
    }

    /// <summary>
    /// How see-through this highway is for where its player is (0 solid): a player on another PC is a little faded, so
    /// the highways played here stand out. Focus fades the side highways further.
    /// </summary>
    public float Dim { get; set; }

    /// <summary>The colour of this highway's rails when its player is on another PC (online, or on this network); null for a player here.</summary>
    public Color? Origin { get; set; }

    private float _dimShown = -1;
    private Color? _originShown;
    private bool _originSet;

    /// <summary>Only the highway: another seat's, added under the main stage, sharing its world and camera.</summary>
    public bool HighwayOnly { get; init; }

    /// <summary>
    /// How many highways to show (the stage's own first, then <see cref="HighwayAt"/> 1 and up); 0 for none, when
    /// everyone on stage sings. Ignored by the demo loop.
    /// </summary>
    public int Highways { get; set; } = 1;

    private int HighwaysOn => Demo || HighwayOnly ? 1 : Math.Clamp(Highways, 1, MaxHighways);

    private bool NoHighway => !Demo && !HighwayOnly && Highways <= 0;

    private Node3D _hw = null!;
    private Node3D _into = null!; // where Build* adds nodes: the stage, or the highway while building it
    private readonly List<StageScene> _others = new();
    private float _bandView;
    private int _placed = -1;
    private bool _placedFocus;
    private MeshInstance3D? _deck;
    private readonly List<MeshInstance3D> _deckTrims = new();

    /// <summary>
    /// Highway <paramref name="slot"/>, left to right: 0 is the stage's own, the rest are made the first time
    /// they're asked for. Feed each like the stage: SetSong, SetZones, SetCrowd, Hit.
    /// </summary>
    public StageScene HighwayAt(int slot)
    {
        if (slot <= 0 || HighwayOnly)
        {
            return this;
        }

        while (_others.Count < Math.Min(slot, MaxHighways - 1))
        {
            var other = new StageScene { Name = $"Highway{_others.Count + 2}", HighwayOnly = true, Demo = false, Visible = false };
            other._effects = _effects;
            other._restCamera = _restCamera; // its multiplier holds still too
            AddChild(other);
            _others.Add(other);
            _placed = -1; // place it next frame
        }

        return _others[Math.Min(slot, MaxHighways - 1) - 1];
    }

    private void UpdateHighways()
    {
        _hw.Visible = !NoHighway;
        var count = HighwaysOn;
        for (var i = 0; i < _others.Count; i++)
        {
            var on = i + 1 < count;
            _others[i].Visible = on;
            _others[i].ProcessMode = on ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        }

        var focus = Focus && count > 1;
        FadeTo(this, focus ? 0 : Dim);
        for (var i = 0; i < _others.Count; i++)
        {
            FadeTo(_others[i], focus ? Math.Max(FocusFade, _others[i].Dim) : _others[i].Dim);
        }

        if (count == _placed && focus == _placedFocus)
        {
            return;
        }

        _placed = count;
        _placedFocus = focus;
        Place(_hw, focus ? FocusPlace(0) : HighwayPlace(0, count));
        for (var i = 0; i < _others.Count; i++)
        {
            Place(_others[i]._hw, focus ? FocusPlace(i + 1) : HighwayPlace(i + 1, count));
        }

        // The runway under them widens to carry them all.
        var outer = 0f;
        for (var i = 0; i < count; i++)
        {
            var (x, scale) = focus ? FocusPlace(i) : HighwayPlace(i, count);
            outer = Math.Max(outer, Math.Abs(x) + BoardW / 2 * scale);
        }
        if (_deck != null)
        {
            _deck.Scale = new Vector3((outer * 2 + 0.1f) / (BoardW + 0.1f), 1, 1);
        }

        for (var i = 0; i < _deckTrims.Count; i++)
        {
            var p = _deckTrims[i].Position;
            _deckTrims[i].Position = new Vector3((i == 0 ? -1 : 1) * (outer + 0.06f), p.Y, p.Z);
        }

        // The crowd keeps a walkway clear of the outer highways.
        var push = CrowdPush(outer);
        if (!HighwayOnly && Math.Abs(push - _crowdPush) > 0.01f)
        {
            _crowdPush = push;
            if (_crowdBuilt)
            {
                FillCrowd();
            }
        }

        static void FadeTo(StageScene s, float amount)
        {
            if (!s._originSet || s._originShown != s.Origin)
            {
                s._originSet = true;
                s._originShown = s.Origin;
                s._board.SetShaderParameter("origin_k", s.Origin.HasValue ? 1f : 0f);
                s._board.SetShaderParameter("origin_tint", (s.Origin ?? Colors.White).SrgbToLinear());
            }

            if (Math.Abs(amount - s._dimShown) > 0.001f)
            {
                s._dimShown = amount;
                Fade(s._hw, amount);
            }
        }

        static void Fade(Node node, float amount)
        {
            // The notes (instanced gems, tails, sparks) stay solid: see-through, they'd sort against the board (which is
            // always see-through at its far end) by distance and could vanish under it.
            if (node is GeometryInstance3D g and not MultiMeshInstance3D)
            {
                g.Transparency = amount;
            }

            foreach (var child in node.GetChildren())
            {
                Fade(child, amount);
            }
        }

        static void Place(Node3D hw, (float X, float Scale) at)
        {
            // Shrink about the middle of the strike line, so notes reach it when they should.
            hw.Scale = new Vector3(at.Scale, at.Scale, at.Scale);
            hw.Position = new Vector3(at.X, DeckY * (1 - at.Scale), StrikeZ * (1 - at.Scale));
        }
    }

    /// <summary>How far the crowd steps out when the highways' outer edge is at <paramref name="outer"/> meters from the middle.</summary>
    public static float CrowdPush(float outer) => Math.Max(0, outer + CrowdWalkway - (float)CrowdModel.RunwayEdge);

    /// <summary>The clear walkway between the outer highway's edge and the crowd.</summary>
    private const float CrowdWalkway = 0.6f;

    /// <summary>
    /// The play camera for the band on stage, eased between counts: position, look target and field of view. A band's
    /// views are framed at 16:9; on a narrower screen (4:3, 16:10, a portrait window) the band keeps that view's width
    /// and sees more above and below, so the outer highways and their meters stay on screen.
    /// </summary>
    private (Vector3 Pos, Vector3 Look, float Fov) BandCamera(float aspect)
    {
        var (pos, look, fov) = BandView(aspect < 1);
        var band = Math.Clamp(_bandView, 0, 1); // 0 with one highway, which keeps its own framings
        if (band > 0 && aspect < 16f / 9)
        {
            var (lPos, lLook, lFov) = BandView(false, ease: false);
            var keepWidth = 2 * Mathf.RadToDeg(MathF.Atan(MathF.Tan(Mathf.DegToRad(lFov) / 2) * (16f / 9) / aspect));
            pos = pos.Lerp(lPos, band);
            look = look.Lerp(lLook, band);
            fov = Mathf.Lerp(fov, Math.Min(keepWidth, 120), band);
        }

        return (pos, look, fov);
    }

    private (Vector3 Pos, Vector3 Look, float Fov) BandView(bool portrait, bool ease = true)
    {
        // In Focus the middle highway is bigger and the sides go further out: three or more need the wider view.
        var view = Focus && HighwaysOn > 2 ? BandViews.Length - 1 : HighwaysOn - 1;
        if (ease)
        {
            _bandView += (view - _bandView) * 0.06f;
        }

        var i = Math.Clamp((int)_bandView, 0, BandViews.Length - 2);
        var f = _bandView - i;
        var w = f * f * (3 - 2 * f);
        var (a, b) = (BandViews[i], BandViews[i + 1]);
        var pos = portrait ? a.PortraitPos.Lerp(b.PortraitPos, w) : a.Pos.Lerp(b.Pos, w);
        var look = new Vector3(0, portrait ? Mathf.Lerp(-0.6f, -0.8f, Math.Min(1, _bandView)) : Mathf.Lerp(a.Look, b.Look, w), -6);
        var fov = portrait ? Mathf.Lerp(a.PortraitFov, b.PortraitFov, w) : Mathf.Lerp(a.Fov, b.Fov, w);
        return (pos, look, fov);
    }
}
