using System.Numerics;
using System.Runtime.InteropServices;

namespace Machy.Desktop.Expressive;

// Exact cubic outlines, in a common coordinate system. Each triplet is two
// controls and the next anchor. The last anchor closes onto the first curve.
internal static class Contours
{
    internal const int Segments = 96;
    internal static readonly (string Name, Vector2[] Points)[] Eligible = Build();

    private static (string, Vector2[])[] Build()
    {
        var shapes = new List<(string, Vector2[])>();
        foreach (var (name, data) in MaterialContours.All)
        {
            ReadOnlySpan<Vector2> points = MemoryMarshal.Cast<float, Vector2>(data);
            float inner = float.MaxValue, outer = 0;
            var lengths = new float[points.Length / 4];
            for (int i = 0; i < lengths.Length; ++i)
            {
                var curve = new Cubic(points.Slice(i * 4, 4));
                var last = curve.A;
                for (int j = 0; j <= 24; ++j)
                {
                    var point = curve.At(j / 24f);
                    inner = Math.Min(inner, point.Length());
                    outer = Math.Max(outer, point.Length());
                    lengths[i] += Vector2.Distance(point, last);
                    last = point;
                }
            }
            // Keep the entire glyph inside even the valleys of a rotated
            // shape. Very narrow and deeply indented silhouettes don't fit.
            if (inner < .65f * outer) continue;
            shapes.Add((name, Subdivide(points, lengths, outer)));
        }
        if (shapes.Count < 2) throw new InvalidOperationException("The rail needs at least two shapes.");
        return shapes.ToArray();
    }

    private static Vector2[] Subdivide(ReadOnlySpan<Vector2> points, float[] lengths, float radius)
    {
        // Spread subdivisions by arc length without discarding a single
        // original corner. This is a one-time cost, independent of tab order.
        int[] pieces = Enumerable.Repeat(1, lengths.Length).ToArray();
        for (int n = pieces.Length; n < Segments; ++n)
        {
            int longest = 0;
            for (int i = 1; i < pieces.Length; ++i)
                if (lengths[i] / pieces[i] > lengths[longest] / pieces[longest]) longest = i;
            pieces[longest]++;
        }

        var result = new Vector2[Segments * 3];
        int index = 0, seam = 0;
        float closest = float.MaxValue;
        for (int i = 0; i < pieces.Length; i++)
        {
            var c = new Cubic(points.Slice(i * 4, 4));
            for (int j = 0; j < pieces[i]; j++)
            {
                float t = (float)j / pieces[i], u = (float)(j + 1) / pieces[i];
                var a = c.At(t);
                var b = c.At(u);
                // All upstream curves wind clockwise. Line up their three
                // o'clock anchors so the spring changes shape without twisting.
                float distance = Math.Abs(MathF.Atan2(a.Y, a.X));
                if (distance < closest) (closest, seam) = (distance, index);
                result[index++] = (a + c.Tangent(t) / pieces[i]) / radius;
                result[index++] = (b - c.Tangent(u) / pieces[i]) / radius;
                result[index++] = b / radius;
            }
        }
        return [.. result.AsSpan(seam), .. result.AsSpan(0, seam)];
    }

    private readonly struct Cubic(ReadOnlySpan<Vector2> points)
    {
        private static readonly Vector2 Center = new(.5f);
        internal readonly Vector2 A = points[0] - Center;
        private readonly Vector2 B = points[1] - Center;
        private readonly Vector2 C = points[2] - Center;
        private readonly Vector2 D = points[3] - Center;

        internal Vector2 At(float t)
        {
            float s = 1 - t;
            return s * s * s * A + 3 * t * s * s * B + 3 * t * t * s * C + t * t * t * D;
        }

        // One third of the derivative gives the handle of a split cubic.
        internal Vector2 Tangent(float t)
        {
            float s = 1 - t;
            return s * s * (B - A) + 2 * t * s * (C - B) + t * t * (D - C);
        }
    }
}
