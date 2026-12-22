// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>A displacement in logical units: how far to move, with no position of its own.</summary>
public readonly record struct VectorD
{
    /// <summary>Creates a displacement.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A component is not finite.</exception>
    public VectorD(double x, double y)
    {
        X = Finite.Argument(x);
        Y = Finite.Argument(y);
    }

    /// <summary>Gets the distance to move right.</summary>
    public double X { get; }

    /// <summary>Gets the distance to move down.</summary>
    public double Y { get; }

    /// <summary>Gets the straight-line distance. It is infinite if the distance is too large for a double.</summary>
    public double Length => double.Hypot(X, Y);

    /// <summary>Combines two displacements.</summary>
    /// <exception cref="OverflowException">The result is too large for a component.</exception>
    public static VectorD operator +(VectorD left, VectorD right)
    {
        return new(Finite.Result(left.X + right.X), Finite.Result(left.Y + right.Y));
    }

    /// <summary>Takes one displacement from another.</summary>
    /// <exception cref="OverflowException">The result is too large for a component.</exception>
    public static VectorD operator -(VectorD left, VectorD right)
    {
        return new(Finite.Result(left.X - right.X), Finite.Result(left.Y - right.Y));
    }

    /// <summary>Reverses a displacement.</summary>
    public static VectorD operator -(VectorD vector)
    {
        return new(-vector.X, -vector.Y);
    }

    /// <summary>Scales a displacement.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is not finite.</exception>
    /// <exception cref="OverflowException">The result is too large for a component.</exception>
    public static VectorD operator *(VectorD vector, double factor)
    {
        _ = Finite.Argument(factor);
        return new(Finite.Result(vector.X * factor), Finite.Result(vector.Y * factor));
    }

    /// <summary>Scales a displacement.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is not finite.</exception>
    /// <exception cref="OverflowException">The result is too large for a component.</exception>
    public static VectorD operator *(double factor, VectorD vector)
    {
        return vector * factor;
    }

    /// <summary>Combines this displacement with another.</summary>
    /// <exception cref="OverflowException">The result is too large for a component.</exception>
    public VectorD Add(VectorD other)
    {
        return this + other;
    }

    /// <summary>Takes another displacement from this one.</summary>
    /// <exception cref="OverflowException">The result is too large for a component.</exception>
    public VectorD Subtract(VectorD other)
    {
        return this - other;
    }

    /// <summary>Reverses this displacement.</summary>
    public VectorD Negate()
    {
        return -this;
    }

    /// <summary>Scales this displacement.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is not finite.</exception>
    /// <exception cref="OverflowException">The result is too large for a component.</exception>
    public VectorD Multiply(double factor)
    {
        return this * factor;
    }
}
