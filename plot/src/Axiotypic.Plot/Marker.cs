// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>The shape of a point, centered on the origin. Every marker of one size covers the same area.</summary>
/// <param name="Shape">What the reader sees.</param>
/// <param name="Surround">
/// The shape grown by half of <see cref="OutlineWidth"/>. An outline of that width around it ends where the marker starts, so it
/// covers none of the marker.
/// </param>
/// <param name="Reach">The greatest distance from the origin to the edge of the shape.</param>
/// <param name="HalfWidth">The distance from the origin to the edge of the shape on a level line.</param>
internal sealed record Marker(Path2D Shape, Path2D Surround, double Reach, double HalfWidth)
{
    public const double OutlineWidth = 1.5;

    /// <summary>The diameter of the disc, and of the disc with the area of any other marker.</summary>
    public const double DefaultDiameter = 6;

    private const double DiscRadius = DefaultDiameter / 2;

    private static readonly ImmutableArray<Marker> _defaults =
        [.. Enum.GetValues<MarkerShape>().Select(shape => Make(shape, DefaultDiameter))];

    private static readonly double _maxReach = _defaults.Max(marker => marker.Reach);

    /// <summary>Gets a marker with the area of a disc of this diameter.</summary>
    public static Marker Create(MarkerShape shape, double diameter) =>
        diameter == DefaultDiameter ? _defaults[(int)shape] : Make(shape, diameter);

    /// <summary>Gets the height that holds a marker of any shape with its outline.</summary>
    public static double MaxHeight(double diameter) => 2 * ((_maxReach * (diameter / DefaultDiameter)) + OutlineWidth);

    private static Marker Make(MarkerShape shape, double diameter)
    {
        var scale = diameter / DefaultDiameter;
        return shape switch
        {
            MarkerShape.Disc => new(
                MakeDisc(DiscRadius * scale), MakeDisc((DiscRadius * scale) + (OutlineWidth / 2)), DiscRadius * scale, DiscRadius * scale),
            MarkerShape.Square => FromPolygon(scale, new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)),
            MarkerShape.Triangle => FromPolygon(scale, new(0, -4), new(3, 3), new(-3, 3)),
            MarkerShape.Diamond => FromPolygon(scale, new(0, -1), new(1, 0), new(0, 1), new(-1, 0)),
            MarkerShape.InvertedTriangle => FromPolygon(scale, new(-3, -3), new(3, -3), new(0, 4)),
            MarkerShape.Cross => FromPolygon(
                scale,
                new(-1, -3), new(1, -3), new(1, -1), new(3, -1), new(3, 1), new(1, 1),
                new(1, 3), new(-1, 3), new(-1, 1), new(-3, 1), new(-3, -1), new(-1, -1)),
            _ => throw new UnreachableException($"No marker for {shape}."),
        };
    }

    /// <summary>Gives a polygon the area of the disc.</summary>
    /// <param name="factor">What to multiply each length of the default size by.</param>
    /// <param name="corners">The corners, clockwise on the page. Only their proportions matter.</param>
    private static Marker FromPolygon(double factor, params ReadOnlySpan<PointD> corners)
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

        var halfWidth = 0.0;
        for (var i = 0; i < corners.Length; i++)
        {
            var (from, to) = (scaled[i], scaled[(i + 1) % corners.Length]);
            if (Math.Min(from.Y, to.Y) <= 0 && Math.Max(from.Y, to.Y) >= 0 && from.Y != to.Y)
            {
                halfWidth = Math.Max(halfWidth, from.X + ((to.X - from.X) * from.Y / (from.Y - to.Y)));
            }
        }

        return new(MakePolygon(scaled, factor), Grow(scaled, factor, OutlineWidth / 2), reach * factor, halfWidth * factor);
    }

    /// <summary>Makes the outline of all points within a distance of a polygon, so its outer corners are round.</summary>
    /// <remarks>
    /// <para>The directions come from the corners before the factor. The edges of a tiny marker can be too short to have one.</para>
    /// <para>
    /// An inner corner moves along its edges. If an edge is too short for that, the outer corners stay sharp, so that each moved edge
    /// is as long as its own. Otherwise the outline would leave some of the inner corner uncovered.
    /// </para>
    /// </remarks>
    private static Path2D Grow(ReadOnlySpan<PointD> corners, double factor, double distance)
    {
        var path = new PathBuilder();
        var sharp = false;
        for (var i = 0; i < corners.Length; i++)
        {
            var (last, corner, next) = (corners[(i + corners.Length - 1) % corners.Length], corners[i], corners[(i + 1) % corners.Length]);
            var (before, after) = (Direction(last, corner), Direction(corner, next));
            if (Cross(before, after) < 0)
            {
                // The distance along an edge is the tangent of half the turn.
                var moved = distance * -Cross(before, after) / (1 + Dot(before, after));
                sharp |= factor * Math.Min(Length(last, corner), Length(corner, next)) < moved;
            }
        }

        for (var i = 0; i < corners.Length; i++)
        {
            var before = Direction(corners[(i + corners.Length - 1) % corners.Length], corners[i]);
            var after = Direction(corners[i], corners[(i + 1) % corners.Length]);
            var corner = Scale(corners[i], factor);
            var cosine = Dot(before, after);

            // The outside is on the left of a clockwise edge. Both formulas need only square roots, which every machine rounds
            // the same way.
            if (sharp || Cross(before, after) < 0)
            {
                // The two moved edges meet at an inner corner, or at a sharp outer one.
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

    private static Path2D MakePolygon(ReadOnlySpan<PointD> corners, double factor)
    {
        var path = new PathBuilder();
        path.MoveTo(Scale(corners[0], factor));
        foreach (var corner in corners[1..])
        {
            path.LineTo(Scale(corner, factor));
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
        var length = Length(from, to);
        return new((to.X - from.X) / length, (to.Y - from.Y) / length);
    }

    private static double Length(PointD from, PointD to)
    {
        var (x, y) = (to.X - from.X, to.Y - from.Y);
        return Math.Sqrt((x * x) + (y * y));
    }

    private static PointD Scale(PointD point, double factor) => new(point.X * factor, point.Y * factor);

    private static double Dot(PointD a, PointD b) => (a.X * b.X) + (a.Y * b.Y);

    private static double Cross(PointD a, PointD b) => (a.X * b.Y) - (a.Y * b.X);
}
