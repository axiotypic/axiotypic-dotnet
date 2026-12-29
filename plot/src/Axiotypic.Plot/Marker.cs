// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>The shape of a point, centered on the origin. Every marker covers the same area.</summary>
/// <param name="Shape">What the reader sees.</param>
/// <param name="Surround">
/// The shape grown by half of <see cref="OutlineWidth"/>. An outline of that width around it ends where the marker starts, so it
/// covers none of the marker.
/// </param>
/// <param name="Reach">The greatest distance from the origin to the edge of the shape.</param>
internal sealed record Marker(Path2D Shape, Path2D Surround, double Reach)
{
    public const double OutlineWidth = 1.5;

    private const double DiscRadius = 3;

    /// <summary>Gets the markers of the six styles, in order.</summary>
    public static ImmutableArray<Marker> Defaults { get; } =
    [
        new(MakeDisc(DiscRadius), MakeDisc(DiscRadius + (OutlineWidth / 2)), DiscRadius),
        FromPolygon(new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)),
        FromPolygon(new(0, -4), new(3, 3), new(-3, 3)),
        FromPolygon(new(0, -1), new(1, 0), new(0, 1), new(-1, 0)),
        FromPolygon(new(-3, -3), new(3, -3), new(0, 4)),
        FromPolygon(
            new(-1, -3), new(1, -3), new(1, -1), new(3, -1), new(3, 1), new(1, 1),
            new(1, 3), new(-1, 3), new(-1, 1), new(-3, 1), new(-3, -1), new(-1, -1)),
    ];

    /// <summary>Gets the height that holds any marker with its outline.</summary>
    public static double MaxHeight { get; } = 2 * (Defaults.Max(marker => marker.Reach) + OutlineWidth);

    /// <summary>Gives a polygon the area of the disc.</summary>
    /// <param name="corners">The corners, clockwise on the page. Only their proportions matter.</param>
    private static Marker FromPolygon(params ReadOnlySpan<PointD> corners)
    {
        var twiceArea = 0.0;
        for (var i = 0; i < corners.Length; i++)
        {
            twiceArea += Cross(corners[i], corners[(i + 1) % corners.Length]);
        }

        var scale = DiscRadius * Math.Sqrt(2 * Math.PI / twiceArea);
        var scaled = new PointD[corners.Length];
        var reach = 0.0;
        for (var i = 0; i < corners.Length; i++)
        {
            scaled[i] = new(scale * corners[i].X, scale * corners[i].Y);
            reach = Math.Max(reach, Math.Sqrt(Dot(scaled[i], scaled[i])));
        }

        return new(MakePolygon(scaled), Grow(scaled, OutlineWidth / 2), reach);
    }

    /// <summary>Makes the outline of all points within a distance of a polygon, so its outer corners are round.</summary>
    private static Path2D Grow(ReadOnlySpan<PointD> corners, double distance)
    {
        var path = new PathBuilder();
        for (var i = 0; i < corners.Length; i++)
        {
            var corner = corners[i];
            var before = Direction(corners[(i + corners.Length - 1) % corners.Length], corner);
            var after = Direction(corner, corners[(i + 1) % corners.Length]);
            var cosine = Dot(before, after);

            // The outside is on the left of a clockwise edge. Both formulas need only square roots, which every machine rounds
            // the same way.
            if (Cross(before, after) < 0)
            {
                // The two moved edges meet at an inner corner.
                var share = distance / (1 + cosine);
                Add(new(corner.X + (share * (before.Y + after.Y)), corner.Y - (share * (before.X + after.X))));
                continue;
            }

            // One curve for the arc. Its handles are 4/3 tan(turn / 4) of the radius long.
            var handle = 4.0 / 3 * Math.Sqrt((1 - cosine) / 2) / (1 + Math.Sqrt((1 + cosine) / 2)) * distance;
            var start = new PointD(corner.X + (distance * before.Y), corner.Y - (distance * before.X));
            var end = new PointD(corner.X + (distance * after.Y), corner.Y - (distance * after.X));
            Add(start);
            path.CubicTo(
                new(start.X + (handle * before.X), start.Y + (handle * before.Y)),
                new(end.X - (handle * after.X), end.Y - (handle * after.Y)),
                end);

            void Add(PointD point)
            {
                if (i == 0)
                {
                    path.MoveTo(point);
                }
                else
                {
                    path.LineTo(point);
                }
            }
        }

        path.Close();
        return path.Build();
    }

    private static Path2D MakePolygon(ReadOnlySpan<PointD> corners)
    {
        var path = new PathBuilder();
        path.MoveTo(corners[0]);
        foreach (var corner in corners[1..])
        {
            path.LineTo(corner);
        }

        path.Close();
        return path.Build();
    }

    private static Path2D MakeDisc(double radius)
    {
        var path = new PathBuilder();
        path.AddEllipse(new(0, 0), radius, radius);
        return path.Build();
    }

    private static PointD Direction(PointD from, PointD to)
    {
        var (x, y) = (to.X - from.X, to.Y - from.Y);
        var length = Math.Sqrt((x * x) + (y * y));
        return new(x / length, y / length);
    }

    private static double Dot(PointD a, PointD b) => (a.X * b.X) + (a.Y * b.Y);

    private static double Cross(PointD a, PointD b) => (a.X * b.Y) - (a.Y * b.X);
}
