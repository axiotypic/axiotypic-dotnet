// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>A position in the box around a surface. Each coordinate runs from −½ to ½ inside the limits of its axis.</summary>
/// <param name="U">The position along x.</param>
/// <param name="V">The position along y.</param>
/// <param name="W">The position along z. The floor is at −½.</param>
internal readonly record struct BoxPoint(double U, double V, double W)
{
    /// <summary>The distance from the middle of the box to each side.</summary>
    public const double Limit = 0.5;

    public const int Axes = 3;

    public bool IsInside => Math.Abs(U) <= Limit && Math.Abs(V) <= Limit && Math.Abs(W) <= Limit;

    public double Coordinate(int axis) => axis switch { 0 => U, 1 => V, _ => W };

    /// <summary>Returns the position at a share of the way from one position to another. Both ends are exact.</summary>
    public static BoxPoint Between(BoxPoint from, BoxPoint to, double share)
    {
        return share <= 0 ? from : share >= 1 ? to : new(Mix(from.U, to.U), Mix(from.V, to.V), Mix(from.W, to.W));

        double Mix(double first, double last) => first + (share * (last - first));
    }

    public BoxPoint With(int axis, double value) => axis switch
    {
        0 => this with { U = value },
        1 => this with { V = value },
        _ => this with { W = value },
    };
}

/// <summary>A position as the reader sees it, in widths of the box from its middle.</summary>
/// <param name="Right">The distance to the right.</param>
/// <param name="Down">The distance down.</param>
/// <param name="Depth">The distance along the line of sight. A larger one is farther from the reader.</param>
internal readonly record struct SeenPoint(double Right, double Down, double Depth)
{
    /// <summary>Returns twice the area of a triangle on the page. It is positive when the corners run clockwise.</summary>
    public static double Cross(SeenPoint a, SeenPoint b, SeenPoint c) =>
        ((b.Right - a.Right) * (c.Down - a.Down)) - ((b.Down - a.Down) * (c.Right - a.Right));
}

/// <summary>The direction from which the reader sees the box. Lines of sight are parallel.</summary>
internal sealed class SurfaceView
{
    /// <summary>The height of the box as a share of its width.</summary>
    public const double BoxHeight = 0.5;

    private readonly double _sinTurn;
    private readonly double _cosTurn;
    private readonly double _sinElevation;
    private readonly double _cosElevation;

    /// <summary>Makes a view from two angles in degrees.</summary>
    /// <param name="turn">
    /// How far the box turns clockwise, seen from above. At zero, x runs to the right and y runs away from the reader.
    /// </param>
    /// <param name="elevation">The height of the eye above the floor, from 0 up to but not including 90.</param>
    /// <exception cref="ArgumentOutOfRangeException">The turn is not finite, or the elevation is outside its range.</exception>
    public SurfaceView(double turn, double elevation)
    {
        if (!double.IsFinite(turn))
        {
            throw new ArgumentOutOfRangeException(nameof(turn), turn, "The turn must be a finite number of degrees.");
        }

        // NaN fails both comparisons.
        if (elevation is not (>= 0 and < 90))
        {
            throw new ArgumentOutOfRangeException(
                nameof(elevation), elevation, "The elevation must be at least 0 and less than 90 degrees.");
        }

        // The remainder is exact, and so are the sine and cosine of a quarter turn. An axis that should be level or seen end on then is.
        (_sinTurn, _cosTurn) = double.SinCosPi(turn % 360 / 180);
        (_sinElevation, _cosElevation) = double.SinCosPi(elevation / 180);

        // At a quarter turn, two sides are equally far. Take the left one as the far one.
        FarU = _sinTurn < 0 || (_sinTurn == 0 && _cosTurn < 0) ? BoxPoint.Limit : -BoxPoint.Limit;
        FarV = _cosTurn > 0 || (_cosTurn == 0 && _sinTurn < 0) ? BoxPoint.Limit : -BoxPoint.Limit;
    }

    /// <summary>Gets the end of x that is farther from the reader.</summary>
    public double FarU { get; }

    /// <summary>Gets the end of y that is farther from the reader.</summary>
    public double FarV { get; }

    public SeenPoint See(BoxPoint point)
    {
        var right = (point.U * _cosTurn) + (point.V * _sinTurn);
        var away = (point.V * _cosTurn) - (point.U * _sinTurn);
        var up = point.W * BoxHeight;
        return new(right, -((up * _cosElevation) + (away * _sinElevation)), (away * _cosElevation) - (up * _sinElevation));
    }
}

/// <summary>Places the box on the page.</summary>
/// <param name="View">The direction of sight.</param>
/// <param name="Width">The width of the box in page units.</param>
/// <param name="Middle">Where the middle of the box goes.</param>
internal sealed record SurfaceProjection(SurfaceView View, double Width, PointD Middle)
{
    public PointD ToPage(BoxPoint point) => ToPage(View.See(point));

    public PointD ToPage(SeenPoint point) => new(Middle.X + (Width * point.Right), Middle.Y + (Width * point.Down));
}
