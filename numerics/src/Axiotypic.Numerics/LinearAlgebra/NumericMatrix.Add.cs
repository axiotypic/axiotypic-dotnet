// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>Creates matrices and computes products, symmetric updates, and element-wise sums and products.</summary>
public static partial class Matrix
{
    /// <summary>Adds the scalar <paramref name="y"/> to every element of <paramref name="x"/>, writing the result to <paramref name="destination"/>.</summary>
    /// <exception cref="ArgumentException">The destination has a different shape or partially overlaps the input.</exception>
    public static void Add<T>(ReadOnlyNumericMatrix<T> x, T y, NumericMatrix<T> destination)
        where T : struct, INumber<T>
    {
        NumericMatrixPrimitives.Add(x.Span, y, destination.Span);
    }

    /// <summary>Element-wise <paramref name="x"/> + <paramref name="y"/>, written to <paramref name="destination"/>.</summary>
    /// <exception cref="ArgumentException">The shapes differ or the destination partially overlaps an input.</exception>
    public static void Add<T>(ReadOnlyNumericMatrix<T> x, ReadOnlyNumericMatrix<T> y, NumericMatrix<T> destination)
        where T : struct, INumber<T>
    {
        NumericMatrixPrimitives.Add(x.Span, y.Span, destination.Span);
    }

    /// <summary>Adds the scalar <paramref name="y"/> to every element of <paramref name="x"/> in place.</summary>
    public static void AddInPlace<T>(NumericMatrix<T> x, T y)
        where T : struct, INumber<T>
    {
        NumericMatrixPrimitives.AddInPlace(x.Span, y);
    }

    /// <summary>Element-wise <paramref name="x"/> += <paramref name="y"/> in place.</summary>
    /// <exception cref="ArgumentException">The shapes differ or the inputs overlap without sharing the same view.</exception>
    public static void AddInPlace<T>(NumericMatrix<T> x, ReadOnlyNumericMatrix<T> y)
        where T : struct, INumber<T>
    {
        NumericMatrixPrimitives.AddInPlace(x.Span, y.Span);
    }
}
