// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>A point of a surface before it is placed in the box. <see cref="PlotScale.ToCut"/> gives the coordinates.</summary>
internal readonly record struct ExactPoint(ExactNumber X, ExactNumber Y, ExactNumber Z)
{
    public ExactNumber this[int axis] => axis switch { 0 => X, 1 => Y, _ => Z };

    public static ExactPoint Mean(ReadOnlySpan<ExactPoint> points)
    {
        var (x, y, z) = (points[0].X, points[0].Y, points[0].Z);
        foreach (var point in points[1..])
        {
            (x, y, z) = (x + point.X, y + point.Y, z + point.Z);
        }

        var count = ExactNumber.FromInteger(points.Length);
        return new(x / count, y / count, z / count);
    }
}

/// <summary>A limit of one axis, which is a side of the box.</summary>
/// <param name="Axis">The axis, as <see cref="ExactPoint"/> counts them.</param>
/// <param name="Limit">The limit, from <see cref="PlotScale.CutLimits"/>.</param>
/// <param name="Direction">-1 for the start of the axis and 1 for the end.</param>
internal sealed record BoxSide(int Axis, ExactNumber Limit, int Direction)
{
    /// <summary>Says whether a point is inside this limit. One on it is inside.</summary>
    public bool Keeps(ExactPoint point) => Direction * point[Axis].CompareTo(Limit) <= 0;

    /// <summary>Returns the point where a line reaches the limit. Its ends must be on different sides of it.</summary>
    public ExactPoint Cross(ExactPoint from, ExactPoint to)
    {
        var share = (Limit - from[Axis]) / (to[Axis] - from[Axis]);
        return new(At(0), At(1), At(2));

        ExactNumber At(int axis) => axis == Axis ? Limit : from[axis] + (share * (to[axis] - from[axis]));
    }
}

/// <summary>The three axes of a surface, and the limits at which they cut it.</summary>
/// <remarks>
/// The cut is exact. A cell can be far larger than the box, or cross a limit by less than a rounded position can show. In both cases
/// rounding would move the cut, or leave it out.
/// </remarks>
/// <param name="X">The scale of x, from <see cref="Scale"/>.</param>
/// <param name="Y">The scale of y.</param>
/// <param name="Z">The scale of the values.</param>
internal sealed record SurfaceBox(PlotScale X, PlotScale Y, PlotScale Z)
{
    /// <summary>Makes the scale that places the values of an axis in the box.</summary>
    public static PlotScale Scale(PreparedDomain domain, ScaleKind kind, bool reversed) => reversed
        ? new(domain, BoxPoint.Limit, -BoxPoint.Limit, kind)
        : new(domain, -BoxPoint.Limit, BoxPoint.Limit, kind);

    /// <summary>Finds the limits that leave out part of a cell. No point between its corners can be beyond any other.</summary>
    public BoxSide[] FindCuts(ExactPoint[] corners)
    {
        return [.. Sides(0, X), .. Sides(1, Y), .. Sides(2, Z)];

        IEnumerable<BoxSide> Sides(int axis, PlotScale scale)
        {
            var (start, end) = scale.CutLimits;
            BoxSide[] sides = [new(axis, start, -1), new(axis, end, 1)];
            return sides.Where(side => !Array.TrueForAll(corners, side.Keeps));
        }
    }

    /// <summary>Returns the part of a flat, convex shape inside the limits, going around it in the same direction.</summary>
    /// <param name="shape">The corners of the shape.</param>
    /// <param name="cuts">The limits to cut at, from <see cref="FindCuts"/>.</param>
    public List<BoxPoint> Cut(List<ExactPoint> shape, BoxSide[] cuts)
    {
        // See Sutherland and Hodgman, "Reentrant polygon clipping", https://doi.org/10.1145/360767.360802.
        foreach (var side in cuts)
        {
            var kept = new List<ExactPoint>(shape.Count + 1);
            for (var i = 0; i < shape.Count; i++)
            {
                var (point, next) = (shape[i], shape[(i + 1) % shape.Count]);
                var isInside = side.Keeps(point);
                if (isInside)
                {
                    kept.Add(point);
                }

                if (isInside != side.Keeps(next))
                {
                    kept.Add(side.Cross(point, next));
                }
            }

            shape = kept;
        }

        return shape.ConvertAll(Place);
    }

    /// <summary>Returns the part of a line inside the limits, or null when there is none.</summary>
    public BoxLine? Cut(ExactPoint from, ExactPoint to, BoxSide[] cuts)
    {
        var endsAtCorner = true;
        foreach (var side in cuts)
        {
            switch (side.Keeps(from), side.Keeps(to))
            {
                case (false, false):
                    return null;
                case (false, true):
                    from = side.Cross(from, to);
                    break;
                case (true, false):
                    (to, endsAtCorner) = (side.Cross(from, to), false);
                    break;
                default:
                    break;
            }
        }

        var line = new BoxLine(Place(from), Place(to), endsAtCorner);
        return line.From == line.To ? null : line;
    }

    private BoxPoint Place(ExactPoint point) => new(X.PositionOfCut(point.X), Y.PositionOfCut(point.Y), Z.PositionOfCut(point.Z));
}

/// <summary>The part of an edge inside the box.</summary>
/// <param name="From">Its start.</param>
/// <param name="To">Its end.</param>
/// <param name="EndsAtCorner">Whether it ends where the edge does.</param>
internal readonly record struct BoxLine(BoxPoint From, BoxPoint To, bool EndsAtCorner);
