using System.Numerics;
using Riffover.Stage;
using Xunit;

namespace Riffover.Tests;

public class CrowdModelTests
{
    [Theory]
    [InlineData(CrowdTier.Low, 45, 80)]
    [InlineData(CrowdTier.Medium, 100, 145)]
    [InlineData(CrowdTier.High, 180, 230)]
    public void TiersHoldAboutTheAskedNumberOfPeople(CrowdTier tier, int min, int max)
    {
        var n = CrowdModel.Layout(tier).Count;
        Assert.InRange(n, min, max);
    }

    [Fact]
    public void SmallerTiersAreSubsetsOfHigh()
    {
        var high = CrowdModel.Layout(CrowdTier.High).ToDictionary(p => p.Id);
        foreach (var tier in new[] { CrowdTier.Low, CrowdTier.Medium })
        {
            foreach (var p in CrowdModel.Layout(tier))
            {
                Assert.Equal(high[p.Id], p);
            }
        }
    }

    [Fact]
    public void NeighboursInARowNeverTouchWhateverTheyDo()
    {
        // Each person's widest reach (hanging arms, raised arms, sway) is HalfWidth × their x scale plus
        // their room, by the shader's limits. Neighbours in a row must have that much between them.
        foreach (var row in CrowdModel.Layout(CrowdTier.High).GroupBy(p => (Math.Round((p.Z - CrowdModel.FrontZ) / CrowdModel.RowPitch), Math.Sign(p.X))))
        {
            var line = row.OrderBy(p => p.X).ToList();
            for (var i = 1; i < line.Count; i++)
            {
                var a = line[i - 1];
                var b = line[i];
                var need = Reach(a) + Reach(b);
                Assert.True(b.X - a.X >= need, $"people {a.Id} and {b.Id}: {b.X - a.X:0.000} m apart, need {need:0.000}");
            }
        }

        static double Reach(CrowdModel.Person p) => CrowdModel.HalfWidth * p.Scale.X + p.Room;
    }

    [Fact]
    public void NobodyStandsOnTheWalkway()
    {
        foreach (var p in CrowdModel.Layout(CrowdTier.High))
        {
            Assert.True(Math.Abs(p.X) - CrowdModel.HalfWidth * p.Scale.X >= CrowdModel.RunwayEdge - 1e-9, $"person {p.Id} at x {p.X:0.00}");
        }
    }

    [Fact]
    public void RowsAreFurtherApartThanAnyoneReachesForward()
    {
        // Forward reach: a fist on its way up with the elbow folded (upper arm horizontal), or a phone
        // held out; both under 0.45 m from the shoulder at the largest size. The person ahead's back is
        // at most 0.17 m behind their own centre.
        var people = CrowdModel.Layout(CrowdTier.High);
        foreach (var a in people)
        {
            foreach (var b in people)
            {
                if (b.Z >= a.Z || Math.Abs(b.X - a.X) > 0.9 || a.Id == b.Id || Math.Sign(a.X) != Math.Sign(b.X))
                {
                    continue;
                }

                var dz = a.Z - b.Z;
                if (dz < 0.5)
                {
                    continue; // same row (covered by the slot test)
                }

                Assert.True(dz >= 0.45 * a.Scale.Z + 0.17 * b.Scale.Z, $"people {a.Id} and {b.Id}: rows {dz:0.00} m apart");
            }
        }
    }

    [Fact]
    public void HangingArmsStayInsideHalfWidth()
    {
        // The mesh with arms down (the shader's rest pose) at the widest shoulders fits HalfWidth.
        var fig = CrowdModel.BuildFigure();
        const float sw = 0.5f;
        var widest = 0f;
        for (var i = 0; i < fig.Positions.Count; i++)
        {
            var (slot, part, rig, forearm) = fig.Attrs[i];
            var v = fig.Positions[i];
            if (rig >= (byte)CrowdModel.Rig.LeftArm)
            {
                if (part != CrowdModel.Always)
                {
                    continue; // the phone, only while filming (held in front)
                }

                var side = rig == (byte)CrowdModel.Rig.LeftArm ? -1f : 1f;
                if (forearm == 1)
                {
                    var e = new Vector3(0, CrowdModel.ElbowY, 0);
                    v = Vector3.Transform(v - e, Matrix4x4.CreateRotationX(0.28f)) + e;
                }

                v = Vector3.Transform(v, Matrix4x4.CreateRotationZ(side * 0.1f));
                v += new Vector3(side * sw * CrowdModel.ShoulderK, CrowdModel.ShoulderY, 0);
            }
            else if (rig == (byte)CrowdModel.Rig.Body)
            {
                v.X += Math.Sign(v.X) * fig.Deform[i].Y * (sw - CrowdModel.BaseSw);
            }

            widest = Math.Max(widest, Math.Abs(v.X));
        }

        Assert.True(widest <= CrowdModel.HalfWidth, $"widest {widest:0.000}");
    }

    [Fact]
    public void PackedDataIsExactIn32BitFloats()
    {
        foreach (var p in CrowdModel.Layout(CrowdTier.High))
        {
            var (x, y, z, w) = CrowdModel.Pack(p);
            foreach (var f in new[] { x, y, z, w })
            {
                Assert.True(f < 1 << 24 && f == MathF.Floor(f));
            }
        }
    }

    [Fact]
    public void FigureIsLowPoly()
    {
        var fig = CrowdModel.BuildFigure();
        Assert.InRange(fig.Triangles, 800, 1600);
        Assert.True(fig.Positions.Count == fig.Attrs.Count && fig.Positions.Count == fig.Deform.Count);
    }

    [Fact]
    public void LayoutMatchesTheWebsite()
    {
        // Same numbers in web/tests/crowd.test.ts: the website lays out the same people.
        var high = CrowdModel.Layout(CrowdTier.High);
        var first = high[0];
        Assert.Equal(CrowdFixture.HighCount, high.Count);
        Assert.Equal(CrowdFixture.LowCount, CrowdModel.Layout(CrowdTier.Low).Count);
        Assert.Equal(CrowdFixture.FirstX, first.X, 9);
        Assert.Equal(CrowdFixture.SumX, high.Sum(p => p.X), 6);
        Assert.Equal(CrowdFixture.SumZ, high.Sum(p => p.Z), 6);
        Assert.Equal(CrowdFixture.PackSum, high.Sum(p => { var (x, y, z, w) = CrowdModel.Pack(p); return (double)x + y + z + w; }), 0);
    }
}
