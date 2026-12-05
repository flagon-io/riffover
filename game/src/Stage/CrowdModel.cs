using System;
using System.Collections.Generic;
using System.Numerics;

namespace Riffover.Stage;

/// <summary>Crowd density. Low/Medium/High are the graphics presets' crowd tiers.</summary>
public enum CrowdTier
{
    Low,
    Medium,
    High,
}

/// <summary>How the crowd's excitement spreads as the player does well.</summary>
public enum CrowdProgression
{
    /// <summary>The front rows react first; energy and phones spread back through the room.</summary>
    Ripple,

    /// <summary>The whole room rises and falls together.</summary>
    Together,

    /// <summary>Fairly calm, erupting at big moments (streaks, Surge, solos, the ending).</summary>
    Bursts,
}

/// <summary>
/// The audience, shared with the website's stage (web/components/stage/crowd.ts, kept line for line):
/// who stands where, what each person looks like, and the one figure mesh every person is drawn
/// from. Pure C# (no Godot), so the tests can check the layout.
///
/// Layout: rows from the barrier back, on both sides of the runway. Each person owns a slot as
/// wide as their shoulders and hanging arms, plus a gap that grows toward the back; every move
/// (sway, raised arms) stays inside half the smaller neighbouring gap, and jumps are straight up,
/// so neighbours never touch. Rows are 0.95 m apart, more than anyone reaches forward.
///
/// All layout math is in doubles from <see cref="Hash01"/>, so the website (JavaScript numbers are
/// doubles) lays the crowd out identically.
/// </summary>
public static class CrowdModel
{
    // --- Palette (sRGB hex). Index ranges are fixed: the shader reads them by offset. ---------

    public static readonly string[] Skins = { "f1c7a5", "e0ac85", "c48a62", "9a6342", "6e4630", "4e3121" };
    public static readonly string[] Hairs = { "17110d", "2e2118", "5a3d24", "8f6334", "cfb27a", "7a1f2b", "26262e", "b8b2a8" };
    public static readonly string[] Tops = { "1b1b22", "272a36", "5c1f2c", "1d3a4c", "3a3a3e", "6d5a28", "2d482e", "e6e1d6", "6f2c80", "b04a2e", "c9a227", "14365c" };
    public static readonly string[] Jackets = { "1a1a1d", "3b2a20", "2a3550", "4a4a4a" };
    public static readonly string[] Bottoms = { "1f2a44", "202329", "3a3a3a", "4a3b2a", "2b3d5e", "121214" };
    public static readonly string[] Shoes = { "151515", "e8e6e1" };
    public static readonly string[] Beanies = { "8a2d2d", "2d3a5a", "d9c27a", "3a3a3a" };
    public static readonly string[] Extras = { "e6e1d6", "1d1d22", "111111", "d6e4ff" }; // cap crown, brim, phone, screen

    public const int SkinAt = 0, HairAt = 6, TopAt = 14, JacketAt = 26, BottomAt = 30, ShoeAt = 36, BeanieAt = 38, CapAt = 42, BrimAt = 43, PhoneAt = 44, ScreenAt = 45;
    public const int PaletteSize = 46;

    /// <summary>The whole palette in shader order.</summary>
    public static IEnumerable<string> Palette()
    {
        foreach (var set in new[] { Skins, Hairs, Tops, Jackets, Bottoms, Shoes, Beanies, Extras })
        {
            foreach (var c in set)
            {
                yield return c;
            }
        }
    }

    // --- Per-vertex attributes -----------------------------------------------------------

    /// <summary>Which colour a vertex takes (resolved per person in the shader).</summary>
    public enum Slot : byte
    {
        Skin, Hair, Top, Jacket, Bottom, Shoe, Beanie, CapCrown, Brim,
        SleeveUpper, // tank: skin; tee/hoodie: top; jacket: jacket
        SleeveLower, // tank/tee: skin; hoodie: top; jacket: jacket
        Phone, Screen,
    }

    /// <summary>Optional parts, shown per person by a bit mask. Always-on parts use <see cref="Always"/>.</summary>
    public enum Part : byte
    {
        HairBuzz, HairShort, HairFull, HairLong, HairBun, HairPony,
        CapCrown, BrimFront, BrimBack, Beanie, Jacket, Hood, Phone,
    }

    public const byte Always = 255;

    /// <summary>What a vertex moves with.</summary>
    public enum Rig : byte
    {
        Body, Head, LeftArm, RightArm,
    }

    // Pivots in figure space (a 1.75 m person; each instance is scaled to its own height and build).
    public static readonly Vector3 NeckPivot = new(0, 1.53f, 0);
    public const float ShoulderY = 1.375f;
    public const float ShoulderK = 0.47f; // shoulder pivot x = side * sw * ShoulderK
    public const float BaseSw = 0.45f;    // the mesh is built at this shoulder width; the shader adjusts
    public const float ElbowY = -0.29f;   // arm space: the elbow, straight down from the shoulder
    public const float ForearmLen = 0.25f;
    public const float PhoneBend = 2.35f;
    public const float HipY = 0.86f;      // legs: the shader bends them at the knee, feet planted
    public const float KneeY = 0.47f;

    /// <summary>Half the width a person needs in figure units, hanging arms included.</summary>
    public const double HalfWidth = 0.33;

    // --- People --------------------------------------------------------------------------

    public enum Hair : byte { Short, Long, Bun, Buzz, Pony }
    public enum Hat : byte { None, Cap, CapBack, Beanie }
    public enum Top : byte { Tee, Hoodie, Jacket, Tank }
    public enum Move : byte { Jump, Sway, Nod }

    public sealed record Person(
        int Id, double X, double Z, double Yaw, double Height, double Build,
        int Skin, int HairColor, Hair Hair, Hat Hat, Top Top, int TopColor, int JacketColor, int BottomColor, int Shoe, int BeanieColor,
        int Belly, int ShoulderQ, double Keen, double Lag, Move Move, double PhoneAt, double FistAt, double Depth, double Room, bool Turned)
    {
        /// <summary>Shoulder width in figure units (0.4 to 0.5).</summary>
        public double Sw => 0.4 + ShoulderQ / 7.0 * 0.1;

        /// <summary>Instance scale: x (build), y (height), z.</summary>
        public Vector3 Scale => new((float)(Build * Height / 1.75), (float)(Height / 1.75), (float)((0.9 + Build * 0.1) * Height / 1.75));

        /// <summary>The parts this person shows.</summary>
        public int Mask
        {
            get
            {
                var m = 0;
                if (Hat is Hat.None or Hat.Cap or Hat.CapBack)
                {
                    m |= Bit(Hair == Hair.Buzz ? Part.HairBuzz : Hair == Hair.Short ? Part.HairShort : Part.HairFull);
                }

                m |= Hair switch
                {
                    Hair.Long => Bit(Part.HairLong),
                    Hair.Bun => Bit(Part.HairBun),
                    Hair.Pony => Bit(Part.HairPony),
                    _ => 0,
                };
                m |= Hat switch
                {
                    Hat.Cap => Bit(Part.CapCrown) | Bit(Part.BrimFront),
                    Hat.CapBack => Bit(Part.CapCrown) | Bit(Part.BrimBack),
                    Hat.Beanie => Bit(Part.Beanie),
                    _ => 0,
                };
                m |= Top switch
                {
                    Top.Jacket => Bit(Part.Jacket),
                    Top.Hoodie => Bit(Part.Hood),
                    _ => 0,
                };
                return m | Bit(Part.Phone); // the shader shows the phone only while filming
            }
        }
    }

    private static int Bit(Part p) => 1 << (int)p;

    /// <summary>Integer hash to [0, 1). Bit-exact with hash01 in the web scene.</summary>
    public static double Hash01(int n)
    {
        var x = (uint)n;
        x ^= x >> 16;
        x *= 0x7feb352d;
        x ^= x >> 15;
        x *= 0x846ca68b;
        x ^= x >> 16;
        return (x >> 8) / 16777216.0;
    }

    private static int Pick(int count, double u) => Math.Min(count - 1, (int)Math.Floor(u * count));

    private static readonly Hair[] HairPicks = { Hair.Short, Hair.Long, Hair.Bun, Hair.Buzz, Hair.Pony, Hair.Short, Hair.Long };
    private static readonly Top[] TopPicks = { Top.Tee, Top.Tee, Top.Hoodie, Top.Jacket, Top.Tank, Top.Hoodie };
    private static readonly Move[] MovePicks = { Move.Jump, Move.Sway, Move.Nod, Move.Jump, Move.Nod };

    public const int Rows = 12;
    public const double SideWidth = 8.0;

    /// <summary>
    /// Who's in at each tier (about 60, 120 and 200 people): everyone at HIGH; fewer at MEDIUM and
    /// LOW, thinning toward the back, so a smaller crowd still fills the room. Each tier is a subset
    /// of the one above, so it keeps everyone's personal space.
    /// </summary>
    public static bool InTier(CrowdTier tier, int id, double depth)
    {
        var keep = tier switch
        {
            CrowdTier.Low => 0.46 - 0.3 * depth,
            CrowdTier.Medium => 0.76 - 0.28 * depth,
            _ => 1.0,
        };
        return Hash01(id * 64 + 99) < keep;
    }

    public const double RunwayEdge = 1.65 + 0.7; // half the runway, plus a walkway
    public const double FrontZ = -12.6;          // the barrier row (the stage front is at -15)
    public const double RowPitch = 0.95;

    /// <summary>Everyone, front row first.</summary>
    public static List<Person> Layout(CrowdTier tier)
    {
        var people = new List<Person>();
        var id = 0;
        for (var row = 0; row < Rows; row++)
        {
            var z = FrontZ + row * RowPitch + (row > 0 ? Hash01(row * 7 + 3) * 0.1 : 0);
            var packed = Math.Min(1.0, row / 10.0);
            for (var s = 0; s < 2; s++)
            {
                var side = s == 0 ? -1 : 1;
                var x = RunwayEdge + Hash01(row * 13 + s * 5 + 1) * 0.3;
                var prevGap = 0.4; // nobody on the walkway side
                while (true)
                {
                    var p = Spec(id, 0, 0, 0, 0);
                    var w = 2 * HalfWidth * p.Build * p.Height / 1.75;
                    if (x + w > RunwayEdge + SideWidth)
                    {
                        break;
                    }

                    var r = (int k) => Hash01(id * 64 + k + 5000);
                    var gap = 0.05 + packed * 0.24 + (r(1) < 0.06 + packed * 0.14 ? 0.4 : 0);
                    var room = Math.Max(0, Math.Min(prevGap, gap) / 2 - 0.02);
                    var pz = z + (r(2) - 0.5) * 0.08;
                    if (InTier(tier, id, row / 10.0))
                    {
                        people.Add(Spec(id, side * (x + w / 2), pz, row / 10.0, room));
                    }

                    id++;
                    prevGap = gap;
                    x += w + gap;
                }

            }
        }

        return people;
    }

    /// <summary>What person <paramref name="id"/> looks like and how they move.</summary>
    private static Person Spec(int id, double x, double z, double depth, double room)
    {
        double R(int k) => Hash01(id * 64 + k + 1000);
        var turned = R(22) < 0.05;
        var yaw = (R(21) - 0.5) * 0.3 + (turned ? (R(23) < 0.5 ? 1.2 : -1.2) : 0);
        var phoneAt = R(19);
        return new Person(
            id, x, z, yaw,
            Height: 1.6 + R(1) * 0.32,
            Build: 0.86 + R(2) * 0.36,
            Skin: Pick(Skins.Length, R(6)),
            HairColor: Pick(Hairs.Length, R(7)),
            Hair: HairPicks[Pick(HairPicks.Length, R(8))],
            Hat: R(9) < 0.22 ? (Hat)(1 + Pick(3, R(10))) : Hat.None,
            Top: TopPicks[Pick(TopPicks.Length, R(11))],
            TopColor: Pick(Tops.Length, R(12)),
            JacketColor: Pick(Jackets.Length, R(13)),
            BottomColor: Pick(Bottoms.Length, R(14)),
            Shoe: R(15) < 0.4 ? 1 : 0,
            BeanieColor: Pick(Beanies.Length, phoneAt),
            Belly: R(3) < 0.25 ? Pick(16, R(4)) : 0,
            ShoulderQ: Pick(8, R(5)),
            Keen: 0.3 + R(16) * 0.7,
            Lag: R(17) * 0.2,
            Move: MovePicks[Pick(MovePicks.Length, R(18))],
            // People turned to a friend keep their arms down (raised arms would reach into the next slot).
            PhoneAt: turned ? 2 : phoneAt,
            FistAt: turned ? 2 : R(20),
            Depth: depth,
            Room: room,
            Turned: turned);
    }

    /// <summary>
    /// The four floats of per-instance data the shader decodes (each an exact integer below 2^24):
    /// x = palette indices, y = parts mask, move, top, belly; z = keen, lag, phone and fist thresholds;
    /// w = depth, room, shoulder width.
    /// </summary>
    public static (float X, float Y, float Z, float W) Pack(Person p)
    {
        var x = p.Skin | p.HairColor << 3 | p.TopColor << 6 | p.JacketColor << 10 | p.BottomColor << 12 | p.Shoe << 15 | p.BeanieColor << 16;
        var y = p.Mask | (int)p.Move << 13 | (int)p.Top << 15 | p.Belly << 17;
        var z = Q(p.Keen, 63) | Q(p.Lag / 0.2, 31) << 6 | Q(p.PhoneAt, 63) << 11 | Q(p.FistAt, 63) << 17;
        var w = Q(p.Depth, 127) | Math.Min(63, (int)Math.Floor(p.Room / 0.005)) << 7 | p.ShoulderQ << 13;
        return (x, y, z, w);
    }

    // Thresholds above 1 (never) quantize to 63, which the shader reads as "never".
    private static int Q(double v, int max) => Math.Clamp((int)Math.Round(v * max), 0, max);

    // --- The figure mesh -----------------------------------------------------------------

    /// <summary>One person with every optional part; the shader hides the parts each person doesn't have.</summary>
    public sealed class Mesh
    {
        public readonly List<Vector3> Positions = new();
        public readonly List<Vector3> Normals = new();
        /// <summary>Per vertex: slot, part (255 = always), rig, forearm (1 = bends at the elbow).</summary>
        public readonly List<(byte Slot, byte Part, byte Rig, byte Forearm)> Attrs = new();
        /// <summary>Per vertex: belly push (radial, m per unit belly), shoulder factor (radius = factor * sw).</summary>
        public readonly List<Vector2> Deform = new();
        public readonly List<int> Indices = new();

        public int Triangles => Indices.Count / 3;

        private Slot _slot;
        private byte _part = Always, _rig, _forearm;
        private Func<Vector3, Vector2>? _deform;

        public Mesh With(Slot slot, Part? part = null, Rig rig = Rig.Body, bool forearm = false, Func<Vector3, Vector2>? deform = null)
        {
            _slot = slot;
            _part = part is { } p ? (byte)p : Always;
            _rig = (byte)rig;
            _forearm = forearm ? (byte)1 : (byte)0;
            _deform = deform;
            return this;
        }

        private int Vert(Vector3 p, Vector3 n)
        {
            Positions.Add(p);
            Normals.Add(Vector3.Normalize(n));
            Attrs.Add(((byte)_slot, _part, _rig, _forearm));
            Deform.Add(_deform?.Invoke(p) ?? Vector2.Zero);
            return Positions.Count - 1;
        }

        /// <summary>A surface of revolution around Y: profile (radius, y) points, <paramref name="seg"/> sides, then transformed.</summary>
        public void Lathe((float R, float Y)[] profile, int seg, Matrix4x4 xf, float phiStart = 0, float phiLength = MathF.Tau)
        {
            var normalXf = NormalMatrix(xf);
            var start = Positions.Count;
            var closed = phiLength >= MathF.Tau - 1e-4f;
            var cols = closed ? seg : seg + 1;
            for (var j = 0; j < profile.Length; j++)
            {
                // Smooth profile normal from the neighbouring points.
                var a = profile[Math.Max(0, j - 1)];
                var b = profile[Math.Min(profile.Length - 1, j + 1)];
                var dr = b.R - a.R;
                var dy = b.Y - a.Y;
                for (var i = 0; i < cols; i++)
                {
                    var phi = phiStart + phiLength * i / seg;
                    var (s, c) = MathF.SinCos(phi);
                    var p = new Vector3(profile[j].R * s, profile[j].Y, profile[j].R * c);
                    var n = new Vector3(dy * s, -dr, dy * c);
                    if (n.LengthSquared() < 1e-12f)
                    {
                        n = new Vector3(0, profile[j].Y > 1 ? 1 : -1, 0);
                    }

                    Vert(Vector3.Transform(p, xf), Vector3.TransformNormal(n, normalXf));
                }
            }

            for (var j = 0; j < profile.Length - 1; j++)
            {
                for (var i = 0; i < seg; i++)
                {
                    var i1 = closed ? (i + 1) % seg : i + 1;
                    var a = start + j * cols + i;
                    var b = start + j * cols + i1;
                    var c = start + (j + 1) * cols + i;
                    var d = start + (j + 1) * cols + i1;
                    Indices.AddRange(new[] { a, b, c, b, d, c }); // counter-clockwise from outside
                }
            }
        }

        /// <summary>A UV sphere (or its top cap, to <paramref name="top"/> of the way down), transformed.</summary>
        public void Sphere(float r, int seg, int rings, Matrix4x4 xf, float top = 1)
        {
            var profile = new (float R, float Y)[rings + 1];
            for (var j = 0; j <= rings; j++)
            {
                var theta = MathF.PI * top * (rings - j) / rings; // from the bottom of the cap up to the pole
                profile[j] = (r * MathF.Sin(theta), r * MathF.Cos(theta));
            }

            profile[rings].R = 0;
            if (top >= 1)
            {
                profile[0].R = 0;
            }

            Lathe(profile, seg, xf);
        }

        /// <summary>A tapered tube from a (radius ra) to b (radius rb), open ends.</summary>
        public void Limb(Vector3 a, Vector3 b, float ra, float rb, int seg)
        {
            var d = b - a;
            Lathe(new[] { (ra, 0f), (rb, d.Length()) }, seg, FromUp(d) * Matrix4x4.CreateTranslation(a));
        }

        /// <summary>A tube with a middle ring at fraction <paramref name="t"/> (radius <paramref name="rm"/>): a joint.</summary>
        public void Limb(Vector3 a, Vector3 b, float ra, float rb, int seg, float t, float rm)
        {
            var d = b - a;
            var l = d.Length();
            Lathe(new[] { (ra, 0f), (rm, l * t), (rb, l) }, seg, FromUp(d) * Matrix4x4.CreateTranslation(a));
        }

        /// <summary>A closed cylinder from a to b (a drum, a stand's base).</summary>
        public void Drum(Vector3 a, Vector3 b, float r, int seg)
        {
            var d = b - a;
            var l = d.Length();
            Lathe(new[] { (0.0001f, 0f), (r, 0f), (r, l), (0.0001f, l) }, seg, FromUp(d) * Matrix4x4.CreateTranslation(a));
        }

        public void Box(Vector3 size, Matrix4x4 xf)
        {
            var normalXf = NormalMatrix(xf);
            var h = size / 2;
            Span<Vector3> axes = stackalloc[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ };
            foreach (var n in axes)
            {
                var u = MathF.Abs(n.Y) > 0.5f ? Vector3.UnitX : Vector3.UnitY;
                var v = Vector3.Cross(n, u);
                var start = Positions.Count;
                foreach (var (su, sv) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                {
                    var p = (n + u * su + v * sv) * h;
                    Vert(Vector3.Transform(p, xf), Vector3.TransformNormal(n, normalXf));
                }

                Indices.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
        }

        public void Quad(Vector2 size, Matrix4x4 xf)
        {
            var normalXf = NormalMatrix(xf);
            var start = Positions.Count;
            foreach (var (sx, sy) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
            {
                Vert(Vector3.Transform(new Vector3(sx * size.X / 2, sy * size.Y / 2, 0), xf), Vector3.TransformNormal(Vector3.UnitZ, normalXf));
            }

            Indices.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
        }

        private static Matrix4x4 NormalMatrix(Matrix4x4 xf)
        {
            Matrix4x4.Invert(xf, out var inv);
            return Matrix4x4.Transpose(inv);
        }

        private static Matrix4x4 FromUp(Vector3 d)
        {
            var dir = Vector3.Normalize(d);
            var axis = Vector3.Cross(Vector3.UnitY, dir);
            var dot = Math.Clamp(Vector3.Dot(Vector3.UnitY, dir), -1f, 1f);
            if (axis.LengthSquared() < 1e-10f)
            {
                return dot > 0 ? Matrix4x4.Identity : Matrix4x4.CreateRotationX(MathF.PI);
            }

            return Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(dot));
        }
    }

    internal static Matrix4x4 Xf(float x, float y, float z, float sx = 1, float sy = 1, float sz = 1, float rx = 0) =>
        Matrix4x4.CreateScale(sx, sy, sz) * Matrix4x4.CreateRotationX(rx) * Matrix4x4.CreateTranslation(x, y, z);

    /// <summary>
    /// The figure: faceted low-poly (6-sided limbs, a 10-sided lathe torso), facing -Z (the stage).
    /// Body parts are in figure space; head parts relative to <see cref="NeckPivot"/>; arm parts
    /// relative to the shoulder, hanging straight down with the forearm unbent (the shader bends it).
    /// </summary>
    public static Mesh BuildFigure()
    {
        const int seg = 6;
        var m = new Mesh();

        // Legs, shoes, hips.
        foreach (var x in new[] { -1f, 1f })
        {
            // A ring at the knee, so the shader can bend the leg there (shin and thigh).
            m.With(Slot.Bottom).Limb(new Vector3(x * 0.088f, 0.07f, 0), new Vector3(x * 0.1f, HipY, 0), 0.052f, 0.078f, seg, (KneeY - 0.07f) / (HipY - 0.07f), 0.06f);
            m.With(Slot.Shoe).Box(new Vector3(0.1f, 0.07f, 0.24f), Xf(x * 0.09f, 0.035f, -0.045f));
        }

        m.With(Slot.Bottom).Sphere(0.168f, seg, 4, Xf(0, 0.88f, 0, 1, 0.62f, 0.72f));

        // Torso: a lathe, flattened front to back. Belly pushes the waist rings out; sw sets the shoulders.
        Vector2 TorsoDeform(Vector3 p) =>
            MathF.Abs(p.Y - 0.98f) < 0.005f ? new Vector2(0.04f, 0) :
            MathF.Abs(p.Y - 1.12f) < 0.005f ? new Vector2(0.025f, 0) :
            MathF.Abs(p.Y - 1.365f) < 0.005f ? new Vector2(0, 0.5f) :
            MathF.Abs(p.Y - 1.43f) < 0.005f ? new Vector2(0, 0.38f) : Vector2.Zero;
        var torso = new (float, float)[]
        {
            (0.152f, 0.84f), (0.148f, 0.98f), (0.156f, 1.12f), (0.172f, 1.26f), (BaseSw * 0.5f, 1.365f), (BaseSw * 0.38f, 1.43f), (0.075f, 1.465f), (0.001f, 1.47f),
        };
        m.With(Slot.Top, deform: TorsoDeform).Lathe(torso, seg + 4, Xf(0, 0, 0, 1, 1, 0.62f));

        Vector2 JacketDeform(Vector3 p) =>
            MathF.Abs(p.Y - 1.0f) < 0.005f ? new Vector2(0.04f, 0) :
            MathF.Abs(p.Y - 1.37f) < 0.005f ? new Vector2(0, 0.52f) :
            MathF.Abs(p.Y - 1.44f) < 0.005f ? new Vector2(0, 0.4f) : Vector2.Zero;
        var jacket = new (float, float)[] { (0.19f, 0.86f), (0.175f, 1.0f), (0.18f, 1.2f), (BaseSw * 0.52f, 1.37f), (BaseSw * 0.4f, 1.44f), (0.11f, 1.47f) };
        m.With(Slot.Jacket, Part.Jacket, deform: JacketDeform).Lathe(jacket, seg + 4, Xf(0, 0, 0, 1, 1, 0.68f), MathF.PI * 0.62f, MathF.PI * 1.76f);
        m.With(Slot.Top, Part.Hood).Sphere(0.12f, seg, 4, Xf(0, 1.47f, 0.085f, 1.35f, 0.72f, 0.95f));
        m.With(Slot.Skin).Limb(new Vector3(0, 1.42f, 0), new Vector3(0, 1.56f, 0.005f), 0.052f, 0.046f, seg);

        // Head, hair and hats, around the neck pivot (0, 1.53, 0).
        const float hr = 0.112f;
        m.With(Slot.Skin, rig: Rig.Head).Sphere(hr, seg + 4, seg, Xf(0, 0.1f, 0, 0.92f, 1.08f, 1));
        void Cap(Slot slot, Part part, float r, float top, float y, float z, float sy = 1.05f) =>
            m.With(slot, part, Rig.Head).Sphere(r, seg + 4, 3, Xf(0, y, z, 0.96f, sy, 1.06f), top);
        Cap(Slot.Hair, Part.HairBuzz, hr * 1.012f, 0.5f, 0.105f, 0.004f);
        Cap(Slot.Hair, Part.HairShort, hr * 1.07f, 0.58f, 0.112f, 0.012f);
        Cap(Slot.Hair, Part.HairFull, hr * 1.07f, 0.66f, 0.112f, 0.012f);
        m.With(Slot.Hair, Part.HairLong, Rig.Head).Limb(new Vector3(0, 0.11f, 0.045f), new Vector3(0, -0.13f, 0.075f), hr * 0.95f, hr * 0.78f, seg);
        m.With(Slot.Hair, Part.HairBun, Rig.Head).Sphere(0.052f, seg, 4, Xf(0, 0.235f, 0.05f));
        m.With(Slot.Hair, Part.HairPony, Rig.Head).Limb(new Vector3(0, 0.13f, 0.105f), new Vector3(0, -0.07f, 0.15f), 0.034f, 0.018f, seg);
        Cap(Slot.CapCrown, Part.CapCrown, hr * 1.1f, 0.5f, 0.13f, 0, 0.9f);
        m.With(Slot.Brim, Part.BrimFront, Rig.Head).Box(new Vector3(0.19f, 0.014f, 0.12f), Xf(0, 0.135f, -0.13f));
        m.With(Slot.Brim, Part.BrimBack, Rig.Head).Box(new Vector3(0.19f, 0.014f, 0.12f), Xf(0, 0.135f, 0.13f));
        Cap(Slot.Beanie, Part.Beanie, hr * 1.13f, 0.6f, 0.12f, 0.005f, 1.2f);

        // Arms, in shoulder space. Sleeves are coloured per person (tank, tee or long sleeves).
        foreach (var rig in new[] { Rig.LeftArm, Rig.RightArm })
        {
            m.With(Slot.SleeveUpper, rig: rig).Limb(new Vector3(0, 0.01f, 0), new Vector3(0, -0.13f, 0), 0.062f, 0.058f, seg);
            m.With(Slot.SleeveLower, rig: rig).Limb(new Vector3(0, -0.13f, 0), new Vector3(0, ElbowY, 0), 0.05f, 0.046f, seg);
            m.With(Slot.SleeveLower, rig: rig).Sphere(0.047f, seg, 3, Xf(0, ElbowY, 0));
            m.With(Slot.SleeveLower, rig: rig, forearm: true).Limb(new Vector3(0, ElbowY, 0), new Vector3(0, ElbowY - ForearmLen, 0), 0.046f, 0.036f, seg);
            m.With(Slot.Skin, rig: rig, forearm: true).Sphere(0.043f, seg, 3, Xf(0, ElbowY - ForearmLen - 0.035f, 0, 1, 1.15f, 0.9f));
        }

        // The phone, in the right hand. Placed where it sits with the forearm bent to film, then
        // unbent into forearm space so the shader's bend puts it back.
        var elbow = new Vector3(0, ElbowY, 0);
        var dir = new Vector3(0, -MathF.Cos(PhoneBend), -MathF.Sin(PhoneBend));
        var hand = elbow + dir * (ForearmLen + 0.035f);
        var phoneXf = Matrix4x4.CreateRotationX(-0.5f) * Matrix4x4.CreateTranslation(hand + new Vector3(0, 0.07f, 0.01f));
        var unbend = Matrix4x4.CreateTranslation(-elbow) * Matrix4x4.CreateRotationX(-PhoneBend) * Matrix4x4.CreateTranslation(elbow);
        m.With(Slot.Phone, Part.Phone, Rig.RightArm, forearm: true).Box(new Vector3(0.075f, 0.15f, 0.012f), phoneXf * unbend);
        m.With(Slot.Screen, Part.Phone, Rig.RightArm, forearm: true).Quad(new Vector2(0.065f, 0.135f), Matrix4x4.CreateTranslation(0, 0, 0.007f) * phoneXf * unbend);

        return m;
    }
}
