using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.Stage;

/// <summary>
/// Low-poly audience figures for the crowd MultiMeshes: legs, hips, a tapered torso, shoulders,
/// neck, head and jointed arms, in a few poses. The crowd faces the stage (-Z), so the camera
/// mostly sees backs, shoulders, heads and raised arms; that's where the detail goes.
///
/// Vertex colors drive the crowd shader's animation: R = how much a vertex follows a raised
/// fist's punch (0 at the shoulder, 1 at the fist), G = head nod, B = phone screen.
/// </summary>
internal static class CrowdFigures
{
    public enum Pose
    {
        ArmsDown,
        BothFists,
        OneFist,
        Phone,
    }

    public static ArrayMesh Build(Pose pose)
    {
        var b = new Builder();

        // Legs, hips, torso, shoulders, neck.
        foreach (var s in new[] { -1f, 1f })
        {
            b.Limb(new Vector3(s * 0.085f, 0f, 0f), new Vector3(s * 0.095f, 0.76f, 0f), 0.055f, 0.08f, 7);
        }

        b.Add(new SphereMesh { Radius = 0.17f, Height = 0.34f, RadialSegments = 10, Rings = 5 },
            Xf(new Vector3(0, 0.8f, 0), new Vector3(1f, 0.75f, 0.7f)));
        b.Add(new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.165f, Height = 0.44f, RadialSegments = 10, Rings = 1 },
            Xf(new Vector3(0, 1.0f, 0), new Vector3(1f, 1f, 0.66f)));
        b.Add(new CapsuleMesh { Radius = 0.088f, Height = 0.56f, RadialSegments = 8, Rings = 2 },
            new Transform3D(new Basis(Vector3.Back, MathF.PI / 2).Scaled(new Vector3(1f, 1f, 0.8f)), new Vector3(0, 1.19f, 0)));
        b.Limb(new Vector3(0, 1.18f, 0), new Vector3(0, 1.33f, 0), 0.05f, 0.048f, 6);

        // Head (nods on the beat).
        b.Add(new SphereMesh { Radius = 0.115f, Height = 0.23f, RadialSegments = 12, Rings = 7 },
            Xf(new Vector3(0, 1.44f, 0.005f), new Vector3(0.94f, 1.1f, 1.04f)), _ => new Color(0, 1, 0));

        switch (pose)
        {
            case Pose.ArmsDown:
                ArmDown(b, -1);
                ArmDown(b, 1);
                break;
            case Pose.BothFists:
                FistUp(b, -1, 1.84f);
                FistUp(b, 1, 1.88f);
                break;
            case Pose.OneFist:
                ArmDown(b, -1);
                FistUp(b, 1, 1.9f);
                break;
            case Pose.Phone:
                ArmDown(b, -1);
                PhoneUp(b);
                break;
        }

        return b.Commit();
    }

    private static void ArmDown(Builder b, float s) =>
        b.Arm(new Vector3(s * 0.27f, 1.19f, 0), new Vector3(s * 0.31f, 0.93f, 0.02f), new Vector3(s * 0.29f, 0.68f, -0.04f), pump: false);

    private static void FistUp(Builder b, float s, float top) =>
        b.Arm(new Vector3(s * 0.27f, 1.21f, 0), new Vector3(s * 0.42f, 1.5f, -0.05f), new Vector3(s * 0.31f, top, -0.1f), pump: true);

    private static void PhoneUp(Builder b)
    {
        var wrist = new Vector3(0.17f, 1.64f, -0.36f);
        b.Arm(new Vector3(0.27f, 1.21f, 0), new Vector3(0.33f, 1.38f, -0.2f), wrist, pump: false);

        // Screen faces the holder (+Z, toward the camera), so it glows over the crowd.
        b.Add(new BoxMesh { Size = new Vector3(0.075f, 0.14f, 0.012f) },
            new Transform3D(new Basis(Vector3.Right, -0.25f), wrist + new Vector3(-0.01f, 0.13f, 0.02f)),
            (_, n) => new Color(0, 0, n.Z > 0.5f ? 1 : 0));
    }

    private static Transform3D Xf(Vector3 at, Vector3 scale) => new(Basis.Identity.Scaled(scale), at);

    private sealed class Builder
    {
        private readonly List<Vector3> _verts = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Color> _colors = new();
        private readonly List<int> _indices = new();

        public void Add(PrimitiveMesh mesh, Transform3D xf, Func<Vector3, Color>? color = null) =>
            Add(mesh, xf, color == null ? null : (v, _) => color(v));

        public void Add(PrimitiveMesh mesh, Transform3D xf, Func<Vector3, Vector3, Color>? color)
        {
            var arrays = mesh.GetMeshArrays();
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            var normalBasis = xf.Basis.Inverse().Transposed();
            var start = _verts.Count;
            for (var i = 0; i < verts.Length; i++)
            {
                var v = xf * verts[i];
                var n = (normalBasis * normals[i]).Normalized();
                _verts.Add(v);
                _normals.Add(n);
                _colors.Add(color?.Invoke(v, n) ?? new Color(0, 0, 0));
            }

            foreach (var index in indices)
            {
                _indices.Add(start + index);
            }
        }

        /// <summary>A tapered cylinder from <paramref name="a"/> (radius ra) to <paramref name="b"/> (radius rb).</summary>
        public void Limb(Vector3 a, Vector3 b, float ra, float rb, int segments, Func<Vector3, Color>? color = null)
        {
            var d = b - a;
            Add(new CylinderMesh { TopRadius = rb, BottomRadius = ra, Height = d.Length(), RadialSegments = segments, Rings = 1, CapTop = false, CapBottom = false },
                new Transform3D(FromUp(d.Normalized()), (a + b) / 2), color);
        }

        public void Arm(Vector3 shoulder, Vector3 elbow, Vector3 wrist, bool pump)
        {
            var reach = (elbow - shoulder).Length() + (wrist - elbow).Length();
            Func<Vector3, Color>? weight = pump
                ? v => new Color(Math.Clamp((v - shoulder).Length() / reach, 0f, 1f), 0, 0)
                : null;
            Limb(shoulder, elbow, 0.066f, 0.054f, 6, weight);
            Add(new SphereMesh { Radius = 0.054f, Height = 0.108f, RadialSegments = 6, Rings = 3 }, new Transform3D(Basis.Identity, elbow), weight);
            Limb(elbow, wrist, 0.054f, 0.044f, 6, weight);
            var fist = wrist + (wrist - elbow).Normalized() * 0.035f;
            Add(new SphereMesh { Radius = 0.058f, Height = 0.116f, RadialSegments = 7, Rings = 4 }, new Transform3D(Basis.Identity, fist), weight);
        }

        public ArrayMesh Commit()
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _verts.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }

        private static Basis FromUp(Vector3 dir)
        {
            var axis = Vector3.Up.Cross(dir);
            var dot = Math.Clamp(Vector3.Up.Dot(dir), -1f, 1f);
            if (axis.LengthSquared() < 1e-8f)
            {
                return dot > 0 ? Basis.Identity : new Basis(Vector3.Right, MathF.PI);
            }

            return new Basis(axis.Normalized(), MathF.Acos(dot));
        }
    }
}
