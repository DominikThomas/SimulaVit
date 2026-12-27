using System;
using NUnit.Framework;
using UnityEngine;
using static GeodesicVisibilityGeometry;
using Object = UnityEngine.Object;

public sealed class GeodesicVisibilityTests
{
    private static Matrix4x4 Perspective(float fov = 60) => Matrix4x4.Perspective(fov, 1, 0.3f, 100);
    private static Sphere Ball(double x, double y, double z, double radius = 0.1) => new(new Point(x, y, z), radius);
    private static Matrix4x4 View(float eyeZ) => Matrix4x4.Translate(new Vector3(0, 0, -eyeZ));

    [Test]
    public void FrustumProvesOnlyCompleteExclusionAndUsesBothDepthPlanes()
    {
        var view = new Frustum(Perspective(), Matrix4x4.identity);
        Assert.That(view.Valid, Is.True);
        Assert.That(view.Rejects(Ball(0, 0, -4, 3)), Is.False);
        Assert.That(view.Rejects(Ball(5, 0, -4)), Is.True);
        Assert.That(view.Rejects(Ball(2.4, 0, -4, 0.5)), Is.False);
        Assert.That(view.Rejects(Ball(0, 0, -.1, .05)), Is.True);
        Assert.That(view.Rejects(Ball(0, 0, -.27)), Is.False);
        Assert.That(view.Rejects(Ball(0, 0, -105)), Is.True);
        Assert.That(view.Rejects(Ball(0, 0, -100, 1)), Is.False);
        Assert.That(view.Rejects(Ball(double.NaN, 0, -4)), Is.False);
        Assert.That(view.Rejects(Ball(6, 0, -4, double.PositiveInfinity)), Is.False);
        Assert.That(new Frustum(default, Matrix4x4.identity).Rejects(Ball(10, 0, -4)), Is.False);
    }

    [Test]
    public void OrthographicAndCameraChangesMustUseTheirOwnFrusta()
    {
        var worldBound = Ball(3, 0, -4);
        var first = new Frustum(Perspective(), Matrix4x4.identity);
        var second = new Frustum(Perspective(90), Matrix4x4.identity);
        var moved = new Frustum(Perspective(), Matrix4x4.Translate(Vector3.left * 3));
        var ortho = new Frustum(Matrix4x4.Ortho(-2, 2, -2, 2, .3f, 100), Matrix4x4.identity);
        Assert.That(first.Rejects(worldBound), Is.True);
        Assert.That(second.Rejects(worldBound), Is.False);
        Assert.That(moved.Rejects(worldBound), Is.False);
        Assert.That(first.Rejects(worldBound) && second.Rejects(worldBound), Is.False);
        Assert.That(ortho.Rejects(worldBound), Is.True);
        Assert.That(ortho.Rejects(Ball(2.05, 0, -4)), Is.False);
    }

    [Test]
    public void OcclusionRetainsPartialIntersectionSilhouetteAndUnsupportedCameras()
    {
        var inner = Ball(0, 0, 0, 2);
        var outer = Ball(0, 0, 0, 2.2);
        Occlusion At(float eye, bool exterior = true) => new(new Frustum(Perspective(), View(eye)),
            new Point(0, 0, eye), inner, outer, exterior);
        var proof = At(10);
        Assert.That(proof.Valid, Is.True);
        Assert.That(proof.Hides(Ball(0, 0, -3)), Is.True);
        Assert.That(proof.Hides(Ball(0, 0, -1.99, .2)), Is.False);
        Assert.That(proof.Hides(Ball(0, 0, 3)), Is.False);
        Assert.That(proof.Hides(Ball(2.95, 0, -5, .4)), Is.False);
        Assert.That(proof.Hides(Ball(15 * 2 / Math.Sqrt(96), 0, -5, 0.00001)), Is.False);
        Assert.That(proof.Hides(Ball(double.NaN, 0, -5)), Is.False);
        Assert.That(At(0).Valid, Is.False);
        Assert.That(At(2.3f).Valid, Is.False);
        Assert.That(At(10, exterior: false).Valid, Is.False);
        Assert.That(At(2.6f).Hides(Ball(0, 0, -3)), Is.True);
        Assert.That(At(50).Hides(Ball(0, 0, -3)), Is.True);
    }

    [Test]
    public void TerrainUsesTrianglePlanesAndSupportsPositiveNonuniformTransforms()
    {
        var template = IcosphereRenderMeshBuilder.BuildUnitGeometry(0);
        Vector3[] vertices = Array.ConvertAll(template.UnitVertices, p => p * 2);
        Assert.That(TryTerrainRadii(vertices, template.Triangles, template.Triangles, out double flat, out _), Is.True);
        Assert.That(flat, Is.LessThan(1.7)); // The chord passes well inside the vertex radius of two.
        vertices[0] *= .8f;
        vertices[1] *= 1.2f;
        Assert.That(TryTerrainRadii(vertices, template.Triangles, template.Triangles, out double inner, out double outer), Is.True);
        Assert.That(inner, Is.LessThan(flat));
        Assert.That(outer, Is.GreaterThan(2.4));
        Assert.That(TryTerrainRadii(vertices, template.Triangles[3..], template.Triangles, out _, out _), Is.False);
        var obj = new GameObject("Visibility transform fixture");
        try
        {
            obj.transform.SetPositionAndRotation(new Vector3(4, -5, 6), Quaternion.Euler(12, 33, 54));
            obj.transform.localScale = new Vector3(.5f, 2, 3);
            Assert.That(TryWorldTerrain(obj.transform, inner, outer, out var smaller, out var larger), Is.True);
            Assert.That(smaller.Center.X, Is.EqualTo(4));
            Assert.That(smaller.Radius, Is.LessThan(inner * .5));
            foreach (Vector3 vertex in vertices)
                Assert.That((new Point(obj.transform.TransformPoint(vertex)) - larger.Center).LengthSquared,
                    Is.LessThan(larger.Radius * larger.Radius));
            obj.transform.localScale = new Vector3(-1, 1, 1);
            Assert.That(TryWorldTerrain(obj.transform, inner, outer, out _, out _), Is.False);
        }
        finally { Object.DestroyImmediate(obj); }
    }

    [Test]
    public void WorldBoundsCoverAnimatedDivisionAndBothAnchoredRecords()
    {
        var visual = new ReplicatorVisualState { divisionDurationSeconds = 1, divisionBirthDirectionLocal = Vector3.up,
            divisionStartOffsetLocal = Vector3.right * .2f };
        Vector3 from = Vector3.up * 9;
        Vector3 displayed = ReplicatorVisualGrowth.ResolveLocalPosition(visual, from);
        Assert.That(displayed, Is.Not.EqualTo(from));
        var rotation = Quaternion.Euler(42, -24, 152);
        var bounds = new Bounds(Vector3.one * .03f, Vector3.one);
        var amoeba = Matrix4x4.TRS(displayed, rotation, new Vector3(1.298f, 1.14f, 1.32f));
        var stalk = Matrix4x4.TRS(from - Vector3.up * (1.65f * .35f), rotation, new Vector3(.22f, 1.65f, .22f));
        var body = Matrix4x4.TRS(from + Vector3.up * .38f, rotation, new Vector3(.95f, 1.10f, .95f));
        foreach (var matrix in new[] { amoeba, stalk, body })
        {
            var bound = InstanceBound(matrix, MeshReach(bounds));
            Assert.That(bound.Valid, Is.True);
            for (int mask = 0; mask < 8; mask++)
            {
                var corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                    (mask & 1) == 0 ? -1 : 1, (mask & 2) == 0 ? -1 : 1, (mask & 4) == 0 ? -1 : 1));
                Assert.That((new Point(matrix.MultiplyPoint3x4(corner)) - bound.Center).LengthSquared,
                    Is.LessThan(bound.Radius * bound.Radius));
            }
        }
        amoeba.m03 = float.NaN;
        Assert.That(InstanceBound(amoeba, MeshReach(bounds)).Valid, Is.False);
    }

    [Test]
    public void RandomizedRejectionsAgreeWithIndependentPointProjectionAndSegmentChecks()
    {
        var eye = new Point(0, 0, 10);
        var frustum = new Frustum(Perspective(), View(10));
        var occluder = new Occlusion(frustum, eye, Ball(0, 0, 0, 2), Ball(0, 0, 0, 2.2), true);
        var random = new System.Random(283);
        int outside = 0, occluded = 0;
        double tan = Math.Tan(Math.PI / 6);
        for (int i = 0; i < 1500; i++)
        {
            var bound = Ball(random.NextDouble() * 36 - 18, random.NextDouble() * 36 - 18,
                random.NextDouble() * 22 - 15, random.NextDouble() * 1.3 + .005);
            bool frustumReject = frustum.Rejects(bound), terrainReject = occluder.Hides(bound);
            if (frustumReject) outside++;
            if (terrainReject) occluded++;
            if (!frustumReject && !terrainReject) continue;
            for (int direction = 0; direction < 64; direction++)
            {
                double z = 2 * random.NextDouble() - 1, phi = 2 * Math.PI * random.NextDouble();
                double ring = Math.Sqrt(1 - z * z);
                var p = bound.Center - new Point(ring * Math.Cos(phi), ring * Math.Sin(phi), z) * bound.Radius;
                double depth = eye.Z - p.Z;
                if (frustumReject)
                    Assert.That(depth < .3 || depth > 100 || Math.Abs(p.X) > depth * tan || Math.Abs(p.Y) > depth * tan);
                if (terrainReject)
                {
                    var ray = p - eye;
                    double t = Math.Clamp(-eye.Dot(ray) / ray.LengthSquared, 0d, 1d);
                    Assert.That((eye - ray * -t).LengthSquared, Is.LessThan(4));
                    Assert.That(t, Is.InRange(double.Epsilon, 1 - 1e-12));
                }
            }
        }
        Assert.That(outside, Is.GreaterThan(100));
        Assert.That(occluded, Is.GreaterThan(5));
    }
}
