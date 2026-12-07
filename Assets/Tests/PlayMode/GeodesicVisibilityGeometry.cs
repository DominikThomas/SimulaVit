using System;
using UnityEngine;

// Camera-scoped shadow proofs for the rendered benchmark.
internal static class GeodesicVisibilityGeometry
{
    // Float unit roundoff multiplied by 64 to cover the short transform and clip arithmetic.
    // Values on either side of an uncertain boundary remain potentially visible.
    private const double FloatGuard = 64.0 / (1 << 24);

    internal readonly struct Point
    {
        public readonly double X, Y, Z;
        public Point(double x, double y, double z) { X = x; Y = y; Z = z; }
        public Point(Vector3 value) : this(value.x, value.y, value.z) { }
        public bool Finite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);
        public double LengthSquared => Dot(this);
        public double MaxAbs => Math.Max(Math.Abs(X), Math.Max(Math.Abs(Y), Math.Abs(Z)));
        public double Dot(Point b) => X * b.X + Y * b.Y + Z * b.Z;
        public Point Cross(Point b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Point operator *(Point a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    }

    internal readonly struct Sphere
    {
        public readonly Point Center;
        public readonly double Radius;
        public Sphere(Point center, double radius) { Center = center; Radius = radius; }
        public bool Valid => Center.Finite && double.IsFinite(Radius) && Radius > 0;
    }

    internal static Point MeshReach(Bounds bounds)
    {
        Vector3 c = bounds.center, e = bounds.extents;
        return new Point(Math.Abs((double)c.x) + e.x, Math.Abs((double)c.y) + e.y, Math.Abs((double)c.z) + e.z);
    }

    internal static Sphere InstanceBound(in Matrix4x4 matrix, Point meshReach)
    {
        var center = new Point(matrix.m03, matrix.m13, matrix.m23);
        // The enclosing world AABB is centered on the record's translation. Use the
        // half-diagonal to cover all corners, including rotations and unequal scales.
        var reach = new Point(
            Math.Abs((double)matrix.m00) * meshReach.X + Math.Abs((double)matrix.m01) * meshReach.Y + Math.Abs((double)matrix.m02) * meshReach.Z,
            Math.Abs((double)matrix.m10) * meshReach.X + Math.Abs((double)matrix.m11) * meshReach.Y + Math.Abs((double)matrix.m12) * meshReach.Z,
            Math.Abs((double)matrix.m20) * meshReach.X + Math.Abs((double)matrix.m21) * meshReach.Y + Math.Abs((double)matrix.m22) * meshReach.Z);
        double radius = Math.Sqrt(reach.LengthSquared);
        if (!(radius > 0) || !meshReach.Finite || matrix.m30 != 0 || matrix.m31 != 0 || matrix.m32 != 0 || matrix.m33 != 1)
            return default;
        return new Sphere(center, radius + FloatGuard * (1 + center.MaxAbs + radius));
    }

    internal sealed class Frustum
    {
        private readonly ClipPlane[] planes = new ClipPlane[6];
        public bool Valid { get; }

        private readonly struct ClipPlane
        {
            public readonly Point Normal, ErrorWeights;
            public readonly double Distance, Length, ErrorConstant;
            public ClipPlane(Point normal, double distance, Point errorWeights, double errorConstant)
            {
                Normal = normal; Distance = distance; Length = Math.Sqrt(normal.LengthSquared);
                ErrorWeights = errorWeights; ErrorConstant = errorConstant;
            }
            public double Value(Sphere s) => Normal.Dot(s.Center) + Distance;
            public double Reach(Sphere s) => s.Radius * Length + FloatGuard * (ErrorConstant +
                ErrorWeights.X * (Math.Abs(s.Center.X) + s.Radius) +
                ErrorWeights.Y * (Math.Abs(s.Center.Y) + s.Radius) +
                ErrorWeights.Z * (Math.Abs(s.Center.Z) + s.Radius));
        }

        public Frustum(Matrix4x4 projection, Matrix4x4 view)
        {
            // Build w ± x/y/z planes from Unity's CPU clip convention. Taking the
            // magnitude before cancellation also bounds error near the far plane.
            Span<double> coefficients = stackalloc double[4];
            Span<double> weights = stackalloc double[4];
            Valid = true;
            for (int plane = 0; plane < planes.Length; plane++)
            {
                int axis = plane / 2;
                int sign = plane % 2 == 0 ? 1 : -1;
                for (int column = 0; column < 4; column++)
                {
                    coefficients[column] = weights[column] = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        double w = (double)projection[3, k] * view[k, column];
                        double a = sign * (double)projection[axis, k] * view[k, column];
                        coefficients[column] += w + a;
                        weights[column] += Math.Abs(w) + Math.Abs(a);
                    }
                }
                planes[plane] = new ClipPlane(new Point(coefficients[0], coefficients[1], coefficients[2]),
                    coefficients[3], new Point(weights[0], weights[1], weights[2]), weights[3]);
                Valid &= planes[plane].Length > 0 && double.IsFinite(planes[plane].Length) &&
                    double.IsFinite(coefficients[3]) && planes[plane].ErrorWeights.Finite && double.IsFinite(weights[3]);
            }
        }

        public bool Rejects(Sphere bound)
        {
            if (!Valid || !bound.Valid) return false;
            foreach (var plane in planes)
                if (plane.Value(bound) < -plane.Reach(bound)) return true;
            return false;
        }

        public bool ClearsDepthPlanes(Sphere outer) => Valid && outer.Valid &&
            planes[4].Value(outer) > planes[4].Reach(outer) &&
            planes[5].Value(outer) > planes[5].Reach(outer);
    }

    internal readonly struct Occlusion
    {
        private readonly Point eye, axis;
        private readonly Sphere inner;
        private readonly double distance, sine, cosine;
        public bool Valid => inner.Valid;

        public Occlusion(Frustum frustum, Point eye, Sphere inner, Sphere outer, bool exteriorPerspective)
        {
            this = default;
            Point eyeToCenter = inner.Center - eye;
            double d = Math.Sqrt(eyeToCenter.LengthSquared);
            if (!exteriorPerspective || !inner.Valid || !frustum.ClearsDepthPlanes(outer) ||
                (inner.Center - outer.Center).LengthSquared != 0 || inner.Radius > outer.Radius ||
                !(d > outer.Radius + FloatGuard * (1 + d))) return;
            this.eye = eye;
            this.inner = inner;
            distance = d;
            axis = eyeToCenter * (1 / d);
            sine = inner.Radius / d;
            cosine = Math.Sqrt(1 - sine * sine);
        }

        public bool Hides(Sphere bound)
        {
            if (!Valid || !bound.Valid) return false;
            Point v = bound.Center - eye;
            double z = v.Dot(axis);
            double guard = FloatGuard * (1 + v.MaxAbs + distance + bound.Radius);
            double r = bound.Radius + guard;
            if (z - r <= distance || (bound.Center - inner.Center).LengthSquared <= Square(inner.Radius + r))
                return false;
            // Every point lies inside the tangent cone and beyond the center plane.
            // First entry into the sphere along any of those rays is before that plane.
            double sideClearance = z * sine - r;
            return sideClearance > 0 && Square(sideClearance) > (v - axis * z).LengthSquared * Square(cosine);
        }
    }

    internal static bool TryTerrainRadii(Vector3[] vertices, int[] triangles, int[] closedTemplate, out double inner, out double outer)
    {
        inner = outer = 0;
        if (triangles.Length == 0 || triangles.Length != closedTemplate.Length || triangles.Length % 3 != 0) return false;
        double smallestPlane = double.PositiveInfinity;
        foreach (var vertex in vertices)
        {
            var point = new Point(vertex);
            if (!point.Finite) return false;
            outer = Math.Max(outer, Math.Sqrt(point.LengthSquared));
        }
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            if (a != closedTemplate[i] || b != closedTemplate[i + 1] || c != closedTemplate[i + 2] ||
                (uint)a >= vertices.Length || (uint)b >= vertices.Length || (uint)c >= vertices.Length) return false;
            var first = new Point(vertices[a]);
            var normal = (new Point(vertices[b]) - first).Cross(new Point(vertices[c]) - first);
            double distance = normal.Dot(first) / Math.Sqrt(normal.LengthSquared);
            if (!(distance > 0)) return false;
            smallestPlane = Math.Min(smallestPlane, distance);
        }
        inner = smallestPlane - FloatGuard * (1 + outer);
        outer += FloatGuard * (1 + outer);
        return inner > 0;
    }

    internal static bool TryWorldTerrain(Transform transform, double localInner, double localOuter, out Sphere inner, out Sphere outer)
    {
        inner = outer = default;
        Matrix4x4 forward = transform.localToWorldMatrix, inverse = transform.worldToLocalMatrix;
        double expansion = NormBound(forward);
        double inverseBound = NormBound(inverse);
        var center = new Point(transform.position);
        if (!(expansion > 0 && inverseBound > 0 && forward.determinant > 0)) return false;
        // Account for Unity's float inverse. If B approximates A^-1, the
        // inverse norm is bounded by ||B|| / (1 - ||I - BA||).
        double residual = 0;
        for (int row = 0; row < 3; row++)
        {
            double rowSum = 0;
            for (int column = 0; column < 3; column++)
            {
                double value = row == column ? 1 : 0;
                double magnitude = Math.Abs(value);
                for (int k = 0; k < 3; k++)
                {
                    double term = (double)inverse[row, k] * forward[k, column];
                    value -= term;
                    magnitude += Math.Abs(term);
                }
                rowSum += Math.Abs(value) + 32 * 2.220446049250313e-16 * magnitude;
            }
            residual = Math.Max(residual, rowSum);
        }
        if (!(residual < 1)) return false;
        // The inverse's row norm and its 2-norm require a compatible norm on
        // the residual. In three dimensions ||R||_2 <= sqrt(3) * ||R||_inf.
        residual *= Math.Sqrt(3);
        if (!(residual < 1)) return false;
        double guard = FloatGuard * (1 + center.MaxAbs + localOuter * expansion);
        inner = new Sphere(center, localInner * (1 - residual) / inverseBound - guard);
        outer = new Sphere(center, localOuter * expansion + guard);
        return inner.Valid && outer.Valid;
    }

    private static double NormBound(Matrix4x4 m)
    {
        double a = Math.Abs((double)m.m00), b = Math.Abs((double)m.m01), c = Math.Abs((double)m.m02);
        double d = Math.Abs((double)m.m10), e = Math.Abs((double)m.m11), f = Math.Abs((double)m.m12);
        double g = Math.Abs((double)m.m20), h = Math.Abs((double)m.m21), i = Math.Abs((double)m.m22);
        return Math.Sqrt(Math.Max(a + b + c, Math.Max(d + e + f, g + h + i)) *
            Math.Max(a + d + g, Math.Max(b + e + h, c + f + i)));
    }

    private static double Square(double value) => value * value;
}
