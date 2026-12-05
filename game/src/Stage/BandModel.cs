using System;
using System.Collections.Generic;
using System.Numerics;
using static Riffover.Stage.CrowdModel;

namespace Riffover.Stage;

/// <summary>
/// The band on the stage deck, shared with the website's stage (web/components/stage/band.ts, kept
/// line for line): a guitarist, a singer at a mic stand, a bassist and a drummer on a riser. They
/// are crowd figures (<see cref="CrowdModel.BuildFigure"/>) with instruments added, posed and
/// animated by the band shader (band_rig.gdshaderinc). Everything stands outside the highway's
/// footprint on screen: the players beside the runway, the drummer above and behind its far end.
/// Pure C# (no Godot).
/// </summary>
public static class BandModel
{
    public enum Role : byte { Guitar, Bass, Drums, Singer, Props }

    /// <summary>Instrument colours (sRGB), after the crowd palette in the shader's band palette.</summary>
    public static readonly string[] Colors =
    {
        "b8262b", // 0 guitar body
        "d8d0bc", // 1 bass body
        "4a3220", // 2 neck wood
        "9a9aa4", // 3 metal (stands, hardware, cymbals are 3 too)
        "6e1a28", // 4 drum shells
        "cfc8b8", // 5 drum heads
        "d2b98a", // 6 sticks
        "141218", // 7 riser and amps
        "2a2630", // 8 amp grille
    };

    // Extra slots (after the crowd's), resolved by the band shader.
    public const byte SlotGuitarBody = 13, SlotNeck = 14, SlotMetal = 15, SlotShell = 16, SlotHead = 17, SlotStick = 18, SlotRiser = 19, SlotGrille = 20;

    // Extra parts: shown by role.
    public const byte PartGuitar = 13, PartSticks = 14;

    /// <summary>Static props are drawn in world space by the same shader (rig 4).</summary>
    public const byte RigProps = 4;

    /// <summary>The guitar neck's direction in figure space (toward the player's left, rising).</summary>
    public const float NeckAngle = 0.45f;

    public const float RiserH = 0.9f;
    public const float DrummerSit = 0.42f; // the drummer sits: lowered into the riser behind the kit

    /// <summary>Band members are drawn a bit larger than the crowd, so they read from the floor.</summary>
    public const float Scale = 1.15f;

    /// <summary>A member: where their feet are (on a riser <paramref name="Riser"/> high), facing, look.</summary>
    public sealed record Member(Role Role, Vector3 Pos, float Yaw, Person Look, float Riser);

    /// <summary>The band in world space (the deck's top is <paramref name="deckY"/>).</summary>
    public static IReadOnlyList<Member> Members(float deckY)
    {
        Person P(int id, double h, double build, int skin, int hairC, Hair hair, Hat hat, Top top, int topC, int jacketC, int bottomC, int shoe, int q) =>
            new(id, 0, 0, 0, h, build, skin, hairC, hair, hat, top, topC, jacketC, bottomC, shoe, 1, 2, q, 1, 0, Move.Nod, 2, 2, 0, 0.3, false);
        return new[]
        {
            new Member(Role.Guitar, new Vector3(-5.2f, deckY + 0.6f, -17.6f), MathF.PI + 0.35f,
                P(9001, 1.86, 0.95, 1, 0, Hair.Long, Hat.None, Top.Tank, 0, 0, 5, 0, 4), 0.6f),
            new Member(Role.Singer, new Vector3(-2.65f, deckY + 0.5f, -16.3f), MathF.PI + 0.12f,
                P(9002, 1.78, 0.98, 4, 1, Hair.Short, Hat.None, Top.Jacket, 7, 0, 1, 1, 5), 0.5f),
            new Member(Role.Bass, new Vector3(4.9f, deckY + 0.6f, -17.9f), MathF.PI - 0.3f,
                P(9003, 1.9, 1.05, 3, 6, Hair.Short, Hat.Beanie, Top.Hoodie, 1, 0, 1, 0, 6), 0.6f),
            new Member(Role.Drums, new Vector3(0, deckY + RiserH, -26.0f), MathF.PI,
                P(9004, 1.82, 1.1, 2, 0, Hair.Buzz, Hat.CapBack, Top.Tee, 9, 0, 5, 0, 7), RiserH),
        };
    }

    /// <summary>Per-member instance data: the crowd's packing, with the role in z.</summary>
    public static (float X, float Y, float Z, float W) Pack(Member m, int index)
    {
        var (x, y, _, w) = CrowdModel.Pack(m.Look);
        return (x, y, (int)m.Role | index << 3, w);
    }

    /// <summary>The members' mesh: a crowd figure plus a guitar (also the bass) and drumsticks.</summary>
    public static Mesh BuildMember()
    {
        var m = BuildFigure();
        const int seg = 6;

        // Guitar, slung at the right hip, the neck rising to the left hand. Neck vertices carry
        // deform.x = 1: the bass's neck is stretched along it in the shader.
        var u = new Vector3(-MathF.Cos(NeckAngle), MathF.Sin(NeckAngle), 0);
        var o = new Vector3(0.08f, 0.96f, -0.17f);
        var tilt = Matrix4x4.CreateRotationZ(-NeckAngle); // the box's long axis (x) along u
        Matrix4x4 At(Vector3 p) => tilt * Matrix4x4.CreateTranslation(p);
        m.With((Slot)SlotGuitarBody, (Part)PartGuitar).Sphere(0.17f, seg + 2, 4, Matrix4x4.CreateScale(1, 1, 0.3f) * At(o - u * 0.05f));
        m.With((Slot)SlotGuitarBody, (Part)PartGuitar).Sphere(0.125f, seg + 2, 4, Matrix4x4.CreateScale(1, 1, 0.3f) * At(o + u * 0.13f));
        // deform.x: 0 where the neck meets the body, 1 at the headstock (the bass stretches it).
        Vector2 Along(Vector3 p) => new(Math.Clamp((Vector3.Dot(p - o, u) - 0.22f) / 0.6f, 0, 1), 0);
        m.With((Slot)SlotNeck, (Part)PartGuitar, deform: Along)
            .Box(new Vector3(0.6f, 0.05f, 0.03f), At(o + u * 0.52f + new Vector3(0, 0, -0.01f)));
        m.With((Slot)SlotNeck, (Part)PartGuitar, deform: Along)
            .Box(new Vector3(0.14f, 0.075f, 0.035f), At(o + u * 0.88f + new Vector3(0, 0, -0.01f)));

        // Drumsticks, in each hand: forearm space, along the line that points the tip at a drum
        // in the playing pose (solved offline: right (0.241, -0.945, 0.22), left mirrored).
        foreach (var rig in new[] { Rig.LeftArm, Rig.RightArm })
        {
            var side = rig == Rig.LeftArm ? -1f : 1f;
            var dir = Vector3.Normalize(new Vector3(0.241f * side, -0.945f, 0.22f));
            var hand = new Vector3(0, ElbowY - ForearmLen - 0.035f, 0);
            m.With((Slot)SlotStick, (Part)PartSticks, rig, forearm: true).Limb(hand - dir * 0.04f, hand + dir * 0.4f, 0.012f, 0.009f, 4);
        }

        return m;
    }

    /// <summary>
    /// Everything that doesn't move, in world space: the drum riser and kit, the singer's mic
    /// stand, and amp stacks behind the guitarist and bassist.
    /// </summary>
    public static Mesh BuildProps(float deckY)
    {
        var m = new Mesh();
        const int seg = 10;
        var members = Members(deckY);
        foreach (var b in members)
        {
            // Figure space (facing -Z) to world.
            var sc = b.Look.Scale * Scale;
            var w = Matrix4x4.CreateScale(sc) * Matrix4x4.CreateRotationY(b.Yaw) * Matrix4x4.CreateTranslation(b.Pos);
            Vector3 W(float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z), w);
            // The riser they stand on.
            var (rw, rd) = b.Role switch { Role.Drums => (3.4f, 2.6f), Role.Singer => (1.3f, 1.1f), _ => (1.7f, 1.4f) };
            m.With((Slot)SlotRiser, rig: (Rig)RigProps).Box(new Vector3(rw, b.Riser, rd), Matrix4x4.CreateTranslation(b.Pos.X, deckY + b.Riser / 2, b.Pos.Z));
            switch (b.Role)
            {
                case Role.Drums:
                {
                    // Kick (on its side), snare, floor tom, rack tom; hi-hat, crash, ride.
                    m.With((Slot)SlotShell, rig: (Rig)RigProps).Drum(W(0, 0.27f, -0.82f), W(0, 0.27f, -1.14f), 0.27f, seg);
                    m.With((Slot)SlotHead, rig: (Rig)RigProps).Drum(W(0, 0.27f, -1.14f), W(0, 0.27f, -1.15f), 0.25f, seg);
                    foreach (var (x, z, r, h) in new[] { (-0.22f, -0.62f, 0.16f, 0.14f), (0.26f, -0.6f, 0.18f, 0.3f), (0f, -0.86f, 0.13f, 0.12f) })
                    {
                        var top = z == -0.86f ? 0.68f : 0.4f;
                        m.With((Slot)SlotShell, rig: (Rig)RigProps).Drum(W(x, top - h, z), W(x, top, z), r, seg);
                        m.With((Slot)SlotHead, rig: (Rig)RigProps).Drum(W(x, top, z), W(x, top + 0.008f, z), r * 0.96f, seg);
                        if (z != -0.86f)
                        {
                            m.With((Slot)SlotMetal, rig: (Rig)RigProps).Limb(W(x, 0, z), W(x, top - h, z), 0.012f, 0.012f, 4);
                        }
                    }

                    foreach (var (x, y, z, r) in new[] { (-0.55f, 0.82f, -0.52f, 0.17f), (-0.48f, 1.22f, -0.95f, 0.23f), (0.58f, 1.02f, -0.82f, 0.25f) })
                    {
                        m.With((Slot)SlotMetal, rig: (Rig)RigProps).Limb(W(x, 0, z), W(x, y, z), 0.012f, 0.012f, 4);
                        m.With((Slot)SlotMetal, rig: (Rig)RigProps).Lathe(new[] { (0.0001f, 0.025f), (r * 0.2f, 0.02f), (r, 0f) }, seg, Matrix4x4.CreateRotationX(x < 0 ? 0.12f : -0.12f) * Matrix4x4.CreateTranslation(W(x, y, z)));
                    }

                    break;
                }

                case Role.Singer:
                    m.With((Slot)SlotMetal, rig: (Rig)RigProps).Drum(W(0, 0, -0.36f), W(0, 0.02f, -0.36f), 0.13f, seg);
                    m.With((Slot)SlotMetal, rig: (Rig)RigProps).Limb(W(0, 0.02f, -0.36f), W(0, 1.4f, -0.3f), 0.012f, 0.012f, 4);
                    m.With((Slot)SlotMetal, rig: (Rig)RigProps).Limb(W(0, 1.4f, -0.3f), W(0, 1.5f, -0.22f), 0.01f, 0.01f, 4);
                    m.With((Slot)SlotRiser, rig: (Rig)RigProps).Limb(W(0, 1.5f, -0.22f), W(0, 1.53f, -0.17f), 0.02f, 0.024f, 6);
                    break;

                default:
                {
                    // An amp stack behind the player: cabinet, head, grille facing the room.
                    var a = Matrix4x4.CreateRotationY(b.Yaw) * Matrix4x4.CreateTranslation(new Vector3(b.Pos.X, deckY, b.Pos.Z) + Vector3.Transform(new Vector3(0, 0, 1.3f), Matrix4x4.CreateRotationY(b.Yaw)));
                    m.With((Slot)SlotRiser, rig: (Rig)RigProps).Box(new Vector3(0.9f, 1.0f, 0.45f), Matrix4x4.CreateTranslation(0, 0.5f, 0) * a);
                    m.With((Slot)SlotRiser, rig: (Rig)RigProps).Box(new Vector3(0.9f, 0.32f, 0.4f), Matrix4x4.CreateTranslation(0, 1.17f, 0) * a);
                    m.With((Slot)SlotGrille, rig: (Rig)RigProps).Quad(new Vector2(0.8f, 0.9f), Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(0, 0.5f, -0.228f) * a);
                    break;
                }
            }
        }

        return m;
    }

    /// <summary>
    /// Arm poses as (rx, rz, bend, twist) for the right arm (the left mirrors rz and twist), solved
    /// offline so the hands land on the instrument. The shader holds the same numbers.
    /// </summary>
    public static readonly (float Rx, float Rz, float Bend, float Twist)
        Strum = (0.284f, 0.320f, 1.154f, 1.071f),
        StrumUp = (0.281f, 0.420f, 1.496f, 0.925f),
        FretLeft = (-0.125f, -0.365f, 1.851f, 0.553f),
        DrumDown = (0.332f, 0.324f, 1.042f, 0.695f),
        DrumUp = (0.302f, 0.502f, 1.884f, 0.478f),
        Crash = (0.615f, 0.506f, 1.347f, 0.260f),
        Mic = (1.058f, -0.033f, 1.966f, 0.708f);
}
