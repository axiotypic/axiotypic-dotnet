// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>A width and a height in logical units. Each is zero or more.</summary>
public readonly record struct SizeD
{
    /// <summary>Creates a size.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A length is negative or not finite.</exception>
    public SizeD(double width, double height)
    {
        Width = Finite.Length(width);
        Height = Finite.Length(height);
    }

    /// <summary>Gets the width.</summary>
    public double Width { get; }

    /// <summary>Gets the height.</summary>
    public double Height { get; }
}
