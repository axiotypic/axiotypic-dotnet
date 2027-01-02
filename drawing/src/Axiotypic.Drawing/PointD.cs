// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>A position in logical units. X grows to the right and Y grows downward.</summary>
/// <remarks>
/// Subtracting two points gives a <see cref="VectorD"/>. A translation moves a point and leaves a vector unchanged.
/// </remarks>
public readonly record struct PointD
{
    /// <summary>Creates a point.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not finite.</exception>
    public PointD(double x, double y)
    {
        X = Finite.Argument(x);
        Y = Finite.Argument(y);
    }

    /// <summary>Gets the distance to the right of the origin.</summary>
    public double X { get; }

    /// <summary>Gets the distance below the origin.</summary>
    public double Y { get; }

    /// <summary>Moves a point.</summary>
    /// <exception cref="OverflowException">The result is too large for a coordinate.</exception>
    public static PointD operator +(PointD point, VectorD displacement)
    {
        return new(Finite.Result(point.X + displacement.X), Finite.Result(point.Y + displacement.Y));
    }

    /// <summary>Moves a point the opposite way.</summary>
    /// <exception cref="OverflowException">The result is too large for a coordinate.</exception>
    public static PointD operator -(PointD point, VectorD displacement)
    {
        return new(Finite.Result(point.X - displacement.X), Finite.Result(point.Y - displacement.Y));
    }

    /// <summary>Gets the displacement from <paramref name="start"/> to <paramref name="end"/>.</summary>
    /// <exception cref="OverflowException">The result is too large for a coordinate.</exception>
    public static VectorD operator -(PointD end, PointD start)
    {
        return new(Finite.Result(end.X - start.X), Finite.Result(end.Y - start.Y));
    }

    /// <summary>Moves this point.</summary>
    /// <exception cref="OverflowException">The result is too large for a coordinate.</exception>
    public PointD Add(VectorD displacement)
    {
        return this + displacement;
    }

    /// <summary>Moves this point the opposite way.</summary>
    /// <remarks>
    /// In C#, the compiler cannot choose an overload for <c>Subtract(new(1, 2))</c>. Name the type or the argument, as in
    /// <c>Subtract(displacement: new(1, 2))</c>.
    /// </remarks>
    /// <exception cref="OverflowException">The result is too large for a coordinate.</exception>
    public PointD Subtract(VectorD displacement)
    {
        return this - displacement;
    }

    /// <summary>Gets the displacement from <paramref name="start"/> to this point.</summary>
    /// <remarks>
    /// In C#, the compiler cannot choose an overload for <c>Subtract(new(1, 2))</c>. Name the type or the argument, as in
    /// <c>Subtract(start: new(1, 2))</c>.
    /// </remarks>
    /// <exception cref="OverflowException">The result is too large for a coordinate.</exception>
    public VectorD Subtract(PointD start)
    {
        return this - start;
    }
}
