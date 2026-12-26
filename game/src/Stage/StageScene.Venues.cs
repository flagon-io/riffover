using System;
using System.Collections.Generic;
using Godot;
using Riffover.Game;

namespace Riffover.Stage;

/// <summary>
/// The venues: a garage, a club, a theater, an arena (the LED walls and truss the website shows too) and a stadium. Each is
/// a few walls around the same stage, runway and band, drawn by one shader (venue.gdshader), with its own light, crowd and
/// how many beams sweep it. Built the first time it's shown; a tour sets the one its gig is in (<see cref="Venue"/>).
/// </summary>
public partial class StageScene
{
    /// <summary>What a venue is besides its walls.</summary>
    /// <param name="Beams">The sweeping light cones, middle ones first.</param>
    /// <param name="BeamY">The rig they hang from.</param>
    /// <param name="CrowdWidth">How far out people stand, from the runway.</param>
    /// <param name="CrowdShare">How many of the crowd showed up (0 to 1).</param>
    private sealed record VenueLook(string Left, string Right, float LightPower, string Ambient, float AmbientPower, string Sky, int Beams, float BeamY,
        float CrowdWidth, float CrowdShare);

    private static readonly Dictionary<VenueSize, VenueLook> VenueLooks = new()
    {
        [VenueSize.Garage] = new("ffb45e", "ff9a4a", 4.5f, "a58a78", 0.3f, "050404", 0, 6, 3.6f, 0.4f),
        [VenueSize.Club] = new("ff2e88", "38a8ff", 6f, "7a5cff", 0.25f, "050308", 4, 7.4f, 6f, 0.75f),
        [VenueSize.Theater] = new("ff3b4e", "ffb22e", 6f, "b07060", 0.28f, "070304", 4, 10.1f, 8f, 1f),
        [VenueSize.Arena] = new("ff2e88", "ffb22e", 6f, "8a6cff", 0.25f, "06040a", 6, 10.1f, 8f, 1f),
        [VenueSize.Stadium] = new("6a5cff", "2ec8ff", 6.5f, "7a8cff", 0.28f, "03040c", 6, 10.1f, 8f, 1f),
    };

    private readonly Dictionary<VenueSize, Node3D> _venueNodes = new();
    private readonly List<ShaderMaterial> _venueMats = new();
    private readonly List<(Node3D Node, ShaderMaterial Mat, float Side)> _searchlights = new();
    private OmniLight3D _stageLeft = null!, _stageRight = null!;
    private MeshInstance3D _stageLip = null!;
    private Node3D _arena = null!;
    private VenueSize _venue = VenueSize.Arena;
    private bool _beams = true, _ledDetail = true;

    /// <summary>Where the show is. The arena until it's set.</summary>
    public VenueSize Venue
    {
        get => _venue;
        set
        {
            if (_venue != value && !HighwayOnly)
            {
                _venue = value;
                ShowVenue();
            }
        }
    }

    private void ShowVenue()
    {
        if (!_venueNodes.ContainsKey(_venue))
        {
            var node = new Node3D { Name = _venue.ToString() };
            AddChild(node);
            _venueNodes[_venue] = node;
            var into = _into;
            _into = node;
            switch (_venue)
            {
                case VenueSize.Garage: BuildGarage(); break;
                case VenueSize.Club: BuildClub(); break;
                case VenueSize.Theater: BuildTheater(); break;
                case VenueSize.Stadium: BuildStadium(); break;
            }

            _into = into;
        }

        foreach (var (size, node) in _venueNodes)
        {
            node.Visible = size == _venue;
        }

        _arena.Visible = _venue == VenueSize.Arena; // the LED walls and the truss
        _stageLip.Visible = _venue is not VenueSize.Garage;
        var look = VenueLooks[_venue];
        (_stageLeft.LightColor, _stageRight.LightColor) = (new Color(look.Left), new Color(look.Right));
        _stageLeft.LightEnergy = _stageRight.LightEnergy = look.LightPower;
        (_env.AmbientLightColor, _env.AmbientLightEnergy) = (new Color(look.Ambient), look.AmbientPower);
        _env.BackgroundColor = new Color(look.Sky);
        for (var i = 0; i < _deckTrims.Count; i++)
        {
            var c = new Color(i == 0 ? look.Left : look.Right).SrgbToLinear();
            _deckTrims[i].Visible = _venue != VenueSize.Garage;
            ((ShaderMaterial)_deckTrims[i].MaterialOverride).SetShaderParameter("tint", _venue == VenueSize.Arena
                ? i == 0 ? new Vector3(2.2f, 0.4f, 1.2f) : new Vector3(0.4f, 1.4f, 2.4f)
                : new Vector3(c.R, c.G, c.B) * 2.2f);
        }

        ApplyBeams();
        if (_crowdBuilt)
        {
            FillCrowd();
        }
    }

    /// <summary>The cones this venue has room for, from the middle out, at its rig's height.</summary>
    private void ApplyBeams()
    {
        var look = VenueLooks[_venue];
        for (var i = 0; i < _spots.Count; i++)
        {
            var fromMiddle = i < _spots.Count / 2 ? _spots.Count / 2 - 1 - i : i - _spots.Count / 2;
            var group = _spots[i].Group;
            group.Visible = _beams && fromMiddle * 2 < look.Beams;
            group.Position = new Vector3(group.Position.X, look.BeamY, group.Position.Z);
        }

        foreach (var (node, _, _) in _searchlights)
        {
            node.Visible = _beams;
        }
    }

    /// <summary>Who came: a garage holds a few friends, a club is packed in close.</summary>
    private bool InVenue(CrowdModel.Person p)
    {
        var look = VenueLooks[_venue];
        return Math.Abs(p.X) - CrowdModel.RunwayEdge < look.CrowdWidth && (look.CrowdShare >= 1 || CrowdModel.Hash01(p.Id * 31 + 7) < look.CrowdShare);
    }

    // --- Walls ------------------------------------------------------------------------------------------------------

    /// <summary>One surface: brick, a curtain, the stands…</summary>
    private MeshInstance3D Wall(int kind, Vector2 size, Vector3 at, float yaw = 0, float pitch = 0, float seed = 0)
    {
        var look = VenueLooks[_venue];
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/venue.gdshader") };
        mat.SetShaderParameter("kind", kind);
        mat.SetShaderParameter("size", size);
        mat.SetShaderParameter("seed", seed);
        mat.SetShaderParameter("light_a", new Color(look.Left));
        mat.SetShaderParameter("light_b", new Color(look.Right));
        mat.SetShaderParameter("detail", _ledDetail);
        _venueMats.Add(mat);
        var mesh = AddMesh(new QuadMesh { Size = size }, at, mat);
        mesh.Rotation = new Vector3(pitch, yaw, 0);
        mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return mesh;
    }

    private void Box(Vector3 size, Vector3 at, string color, float roughness = 0.6f, float metallic = 0.2f, float yaw = 0) =>
        AddMesh(new BoxMesh { Size = size }, at, new StandardMaterial3D { AlbedoColor = new Color(color), Roughness = roughness, Metallic = metallic })
            .Rotation = new Vector3(0, yaw, 0);

    /// <summary>Gilding: metal has little to reflect in the dark, so it carries some light of its own.</summary>
    private void Gold(Vector3 size, Vector3 at, float bright = 1) =>
        AddMesh(new BoxMesh { Size = size }, at, new StandardMaterial3D
        {
            AlbedoColor = new Color("a06a22"), Roughness = 0.35f, Metallic = 0.6f, EmissionEnabled = true, Emission = new Color("6b3f0c"), EmissionEnergyMultiplier = 0.45f * bright,
        });

    /// <summary>One of the arena's LED walls, anywhere.</summary>
    private void Screen(Vector2 size, Vector3 at, float yaw, Vector2 grid, float seed)
    {
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/led.gdshader") };
        mat.SetShaderParameter("grid", grid);
        mat.SetShaderParameter("seed", seed);
        mat.SetShaderParameter("detail", _ledDetail);
        mat.SetShaderParameter("art_on", _artOn);
        _venueMats.Add(mat);
        _artScreens.Add((mat, size.X / size.Y, size.X > size.Y * 2)); // StageScene.Art.cs
        AddMesh(new QuadMesh { Size = size }, at, mat).Rotation = new Vector3(0, yaw, 0);
    }

    /// <summary>Bulbs along a sagging wire, or in any row.</summary>
    private void Bulbs(IReadOnlyList<Vector3> at, Color linear, float radius = 0.07f)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new SphereMesh { Radius = radius, Height = radius * 2, RadialSegments = 10, Rings = 6 },
            InstanceCount = at.Count,
        };
        for (var i = 0; i < at.Count; i++)
        {
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, at[i]));
        }

        _into.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = Glow(linear), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private static IEnumerable<Vector3> Strand(Vector3 a, Vector3 b, float sag, int count)
    {
        for (var i = 0; i <= count; i++)
        {
            var t = i / (float)count;
            yield return a.Lerp(b, t) + new Vector3(0, -sag * 4 * t * (1 - t), 0);
        }
    }

    private void BuildGarage()
    {
        const float w = 17.5f, h = 6.4f, back = -28f;
        Wall(1, new Vector2(w, h), new Vector3(0, h / 2, back));
        foreach (var s in new[] { -1, 1 })
        {
            Wall(5, new Vector2(34, h), new Vector3(s * w / 2, h / 2, back + 17), -s * MathF.PI / 2, seed: 4 + s);
        }

        // Rafters over the band, and party lights strung between them.
        for (var z = back + 2; z < -5; z += 3.4f)
        {
            Box(new Vector3(w, 0.32f, 0.14f), new Vector3(0, h - 0.2f, z), "3a2a1e", 0.9f, 0);
        }

        AddMesh(new PlaneMesh { Size = new Vector2(w, 23), Orientation = PlaneMesh.OrientationEnum.Y, FlipFaces = true }, new Vector3(0, h, back + 11.5f),
            new StandardMaterial3D { AlbedoColor = new Color("120d0a"), Roughness = 1 });
        var bulbs = new List<Vector3>();
        for (var i = 0; i < 4; i++)
        {
            var z = back + 3.5f + i * 4.6f;
            bulbs.AddRange(Strand(new Vector3(-w / 2 + 0.2f, h - 0.5f, z), new Vector3(w / 2 - 0.2f, h - 0.5f, z + 2.4f), 1.0f, 22));
        }

        Bulbs(bulbs, new Color(2.6f, 1.0f, 0.2f), 0.075f);
        // The lamp over the door, and what every garage has: shelves and boxes.
        AddMesh(new SphereMesh { Radius = 0.16f, Height = 0.32f }, new Vector3(0, h - 0.9f, back + 0.5f), Glow(new Color(5f, 3.4f, 1.7f)));
        foreach (var s in new[] { -1, 1 })
        {
            for (var y = 0; y < 3; y++)
            {
                Box(new Vector3(0.7f, 0.06f, 5f), new Vector3(s * (w / 2 - 0.4f), 1.6f + y * 1.1f, -21), "4a3524", 0.9f, 0);
            }

            var rand = Seeded(90 + s);
            for (var i = 0; i < 9; i++)
            {
                var side = 0.35f + rand() * 0.4f;
                Box(new Vector3(0.5f, side, side + 0.1f), new Vector3(s * (w / 2 - 0.4f), 1.63f + i % 3 * 1.1f + side / 2, -23f + i / 3 * 1.8f + rand() * 0.6f),
                    new[] { "8a5a30", "6b4526", "31506b", "7a2f2a", "4d5a3a" }[(int)(rand() * 4.99f)], 0.9f, 0);
            }
        }
    }

    private void BuildClub()
    {
        const float w = 23f, h = 8.2f, back = -28.5f;
        Wall(0, new Vector2(w, h), new Vector3(0, h / 2, back), seed: 2);
        foreach (var s in new[] { -1, 1 })
        {
            Wall(0, new Vector2(36, h), new Vector3(s * w / 2, h / 2, back + 18), -s * MathF.PI / 2, seed: 7 + s);
        }

        // The sign behind the band.
        var sign = Wall(6, new Vector2(4.4f, 4.4f), new Vector3(0, 5.5f, back + 0.25f));
        ((ShaderMaterial)sign.MaterialOverride).Shader = GD.Load<Shader>("res://assets/shaders/venue_neon.gdshader");

        // A low black ceiling with its pipes and the bar the lights hang from.
        AddMesh(new PlaneMesh { Size = new Vector2(w, 24), Orientation = PlaneMesh.OrientationEnum.Y, FlipFaces = true }, new Vector3(0, h, back + 12),
            new StandardMaterial3D { AlbedoColor = new Color("08070a"), Roughness = 1 });
        for (var i = 0; i < 4; i++)
        {
            Box(new Vector3(w, 0.16f + i % 2 * 0.12f, 0.16f + i % 2 * 0.12f), new Vector3(0, h - 0.35f, back + 3 + i * 4.4f), "1b1a20", 0.5f, 0.7f);
        }

        Box(new Vector3(13, 0.12f, 0.12f), new Vector3(0, 7.5f, StageFrontZ - 0.4f), "4a4852", 0.35f, 0.9f);
        // Two shelves of bottles, lit from behind, at the bar down the side.
        var glow = new List<Vector3>[] { new(), new(), new() };
        foreach (var s in new[] { -1, 1 })
        {
            for (var y = 0; y < 2; y++)
            {
                for (var i = 0; i < 22; i++)
                {
                    glow[(i * 7 + y) % 3].Add(new Vector3(s * (w / 2 - 0.25f), 2.4f + y * 0.7f, -13 + i * 0.32f));
                }
            }
        }

        Bulbs(glow[0], new Color(0.8f, 0.3f, 0.03f), 0.08f);
        Bulbs(glow[1], new Color(0.03f, 0.5f, 0.25f), 0.08f);
        Bulbs(glow[2], new Color(0.6f, 0.04f, 0.3f), 0.08f);
    }

    private void BuildTheater()
    {
        const float w = 34f, h = 13.5f, back = -28.5f;
        Wall(2, new Vector2(w, h), new Vector3(0, h / 2, back));
        // The gilded arch round the stage, bulbs all the way along it.
        const float archZ = StageFrontZ + 0.2f, archX = 11.4f, archY = 8.6f;
        foreach (var s in new[] { -1, 1 })
        {
            Gold(new Vector3(1.4f, archY, 1.1f), new Vector3(s * archX, archY / 2, archZ));
            Gold(new Vector3(2.0f, 0.5f, 1.4f), new Vector3(s * archX, archY - 0.4f, archZ), 1.5f);
            Gold(new Vector3(2.0f, 0.9f, 1.4f), new Vector3(s * archX, 0.45f, archZ), 1.5f);
            Wall(6, new Vector2(30, h), new Vector3(s * (archX + 2.6f), h / 2, 0), -s * MathF.PI / 2, seed: 40 + s);
        }

        Gold(new Vector3(archX * 2 + 1.4f, 1.1f, 1.1f), new Vector3(0, archY + 0.5f, archZ));
        Gold(new Vector3(archX * 2 + 2f, 0.3f, 1.4f), new Vector3(0, archY + 1.15f, archZ), 1.5f);
        var bulbs = new List<Vector3>();
        for (var y = 0.8f; y < archY - 0.7f; y += 0.55f)
        {
            bulbs.Add(new Vector3(-archX + 0.4f, y, archZ + 0.62f));
            bulbs.Add(new Vector3(archX - 0.4f, y, archZ + 0.62f));
        }

        for (var x = -archX + 0.95f; x <= archX - 0.9f; x += 0.55f)
        {
            bulbs.Add(new Vector3(x, archY - 0.02f, archZ + 0.62f));
        }

        // Two balconies down each side, full, with a gold rail.
        foreach (var s in new[] { -1, 1 })
        {
            for (var level = 0; level < 2; level++)
            {
                // Boxes: people looking over a gold front, toward the stage.
                var y = 3.5f + level * 2.9f;
                Wall(3, new Vector2(15, 1.7f), new Vector3(s * (archX + 1.6f), y + 0.95f, -6.4f), -s * MathF.PI / 2, seed: 20 + s * 3 + level);
                Gold(new Vector3(0.5f, 0.75f, 15), new Vector3(s * (archX + 1.1f), y - 0.1f, -6.4f), 0.8f);
                for (var z = -13.4f; z < 1; z += 1.0f)
                {
                    bulbs.Add(new Vector3(s * (archX + 0.8f), y - 0.1f, z));
                }
            }
        }

        // The chandelier.
        foreach (var (r, y, n) in new[] { (1.9f, 9.2f, 22), (1.2f, 9.8f, 14), (0.5f, 10.3f, 8) })
        {
            for (var i = 0; i < n; i++)
            {
                var a = i / (float)n * MathF.Tau;
                bulbs.Add(new Vector3(MathF.Cos(a) * r, y, -11 + MathF.Sin(a) * r));
            }
        }

        Bulbs(bulbs, new Color(2.4f, 1.05f, 0.25f), 0.08f);
    }

    private void BuildStadium()
    {
        // The night, and the bowl: stands behind the stage and wrapping round both sides.
        Wall(4, new Vector2(190, 76), new Vector3(0, 32, -74));
        Wall(3, new Vector2(110, 8.8f), new Vector3(0, 6.6f, -54), pitch: -0.45f, seed: 1);
        Box(new Vector3(120, 6, 0.3f), new Vector3(0, 0.4f, -53.2f), "07070d", 1, 0); // what they stand on
        foreach (var s in new[] { -1, 1 })
        {
            Wall(3, new Vector2(56, 8.8f), new Vector3(s * 34, 6.2f, -34), -s * 0.95f, -0.45f, seed: 5 + s);
            Wall(3, new Vector2(44, 12f), new Vector3(s * 25, 5.4f, -4), -s * 1.45f, -0.4f, seed: 9 + s);
            // A screen as tall as a house each side of the stage.
            Screen(new Vector2(6.4f, 7.2f), new Vector3(s * 13.6f, DeckY + 4.4f, -23), -s * 0.32f, new Vector2(40, 45), 20 + s);
            Box(new Vector3(7f, 7.8f, 0.3f), new Vector3(s * 13.7f, DeckY + 4.4f, -23.4f), "14151c", 0.5f, 0.6f, -s * 0.32f);
            // The floodlights over it.
            var lamps = new List<Vector3>();
            for (var i = 0; i < 24; i++)
            {
                lamps.Add(new Vector3(s * 25 + (i % 6 - 2.5f) * 0.8f, 12.6f + i / 6 * 0.8f, -50));
            }

            Bulbs(lamps, new Color(4.2f, 4.4f, 5f), 0.26f);
            Box(new Vector3(0.7f, 12.4f, 0.7f), new Vector3(s * 25, 6.2f, -50.4f), "2a2c38", 0.5f, 0.7f);
        }

        // The wall behind the band is a low, wide screen: the crowd behind the stage shows over it.
        Screen(new Vector2(18, 4.2f), new Vector3(0, DeckY + 2.6f, -29), 0, new Vector2(108, 25), 3);
        Box(new Vector3(18.8f, 0.3f, 0.5f), new Vector3(0, DeckY + 4.85f, -29), "3a3c48", 0.4f, 0.8f);

        // Searchlights standing behind the stage, crossing over it.
        var shader = GD.Load<Shader>("res://assets/shaders/cone.gdshader");
        const float len = 34;
        foreach (var x in new[] { -17f, -11f, 11f, 17f })
        {
            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("color", new Color(Math.Abs(x) > 12 ? "8fa8ff" : "bfe9ff"));
            mat.SetShaderParameter("half_len", len / 2);
            var group = new Node3D { Position = new Vector3(x, 1, -31) };
            _into.AddChild(group);
            group.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 2.8f, Height = len, RadialSegments = 32, Rings = 1, CapTop = false, CapBottom = false },
                MaterialOverride = mat,
                Position = new Vector3(0, -len / 2, 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
            _searchlights.Add((group, mat, Math.Sign(x)));
        }
    }

    // --- Each frame ---------------------------------------------------------------------------------------------------

    private void UpdateVenue(float beatPhase)
    {
        if (_venue == VenueSize.Arena)
        {
            return;
        }

        var energy = LessFlash ? 0.3f : Math.Clamp(Math.Max(_energy, _crowdEnergy * 0.8f), 0, 1);
        foreach (var m in _venueMats)
        {
            m.SetShaderParameter("song_time", (float)_clock);
            m.SetShaderParameter("beat", LessFlash ? 1f : beatPhase);
            m.SetShaderParameter("energy", energy);
        }

        if (_venue != VenueSize.Stadium)
        {
            return;
        }

        var t = (float)_clock * (LessMotion ? 0.12f : 0.3f);
        for (var i = 0; i < _searchlights.Count; i++)
        {
            var (node, mat, side) = _searchlights[i];
            // Upside down: the cone points down from its apex, so half a turn sends it up.
            node.Rotation = new Vector3(0.12f * MathF.Sin(t * 1.3f + i), 0, MathF.PI + side * (0.32f + 0.22f * MathF.Sin(t + i * 1.9f)));
            mat.SetShaderParameter("intensity", 0.16f + 0.22f * energy);
        }
    }
}
