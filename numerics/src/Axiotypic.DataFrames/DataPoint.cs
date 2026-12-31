// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// Factory helpers for creating <see cref="DataPoint{T}"/> and
/// <see cref="DataPoint3D{T}"/> instances individually or in bulk.
/// </summary>
public static class DataPoint
{
    /// <summary>Creates a 2-D <see cref="DataPoint{T}"/>.</summary>
    public static DataPoint<T> Create<T>(T x, T y)
        where T : struct, INumber<T>
    {
        return new DataPoint<T>(x, y);
    }

    /// <summary>Creates a 3-D <see cref="DataPoint3D{T}"/>.</summary>
    public static DataPoint3D<T> Create<T>(T x, T y, T z)
        where T : struct, INumber<T>
    {
        return new DataPoint3D<T>(x, y, z);
    }

    /// <summary>
    /// Pairs the coordinates at each index. The method checks the lengths now and reads the lists
    /// on each enumeration. Keep their lengths equal.
    /// </summary>
    /// <param name="x">The X coordinates.</param>
    /// <param name="y">The Y coordinates. Must have the same length as <paramref name="x"/>.</param>
    /// <exception cref="NumericsArgumentException"><paramref name="x"/> and <paramref name="y"/> have different lengths.</exception>
    public static IEnumerable<DataPoint<T>> CreateRange<T>(
        [NotNull] IReadOnlyList<T> x,
        [NotNull] IReadOnlyList<T> y)
        where T : struct, INumber<T>
    {
        // An iterator would delay this check until the caller enumerated the result.
        NumericsArgumentException.ThrowIfNotEqualLength(x, y);
        return Zip(x, y);
    }

    private static IEnumerable<DataPoint<T>> Zip<T>(IReadOnlyList<T> x, IReadOnlyList<T> y)
        where T : struct, INumber<T>
    {
        for (var i = 0; i < x.Count; i++)
        {
            yield return new DataPoint<T>(x[i], y[i]);
        }
    }

    /// <summary>
    /// Groups the three coordinates at each index. The method checks the lengths now and reads the
    /// lists on each enumeration. Keep their lengths equal.
    /// </summary>
    /// <param name="x">The X coordinates.</param>
    /// <param name="y">The Y coordinates. Must have the same length as <paramref name="x"/>.</param>
    /// <param name="z">The Z coordinates. Must have the same length as <paramref name="x"/>.</param>
    /// <exception cref="NumericsArgumentException">Inputs have different lengths.</exception>
    public static IEnumerable<DataPoint3D<T>> CreateRange<T>(
        [NotNull] IReadOnlyList<T> x,
        [NotNull] IReadOnlyList<T> y,
        [NotNull] IReadOnlyList<T> z)
        where T : struct, INumber<T>
    {
        NumericsArgumentException.ThrowIfNotEqualLength(x, y, z);
        return Zip(x, y, z);
    }

    private static IEnumerable<DataPoint3D<T>> Zip<T>(IReadOnlyList<T> x, IReadOnlyList<T> y, IReadOnlyList<T> z)
        where T : struct, INumber<T>
    {
        for (var i = 0; i < x.Count; i++)
        {
            yield return new DataPoint3D<T>(x[i], y[i], z[i]);
        }
    }
}
