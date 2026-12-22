// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    // -------- Floor --------

    /// <summary>Element-wise floor.</summary>
    public static Series<T> Floor<T>(this IReadOnlySeries<T> x)
        where T : struct, IFloatingPoint<T>
    {
        return Map(x, TensorPrimitives.Floor);
    }

    // -------- Ceiling --------

    /// <summary>Element-wise ceiling.</summary>
    public static Series<T> Ceiling<T>(this IReadOnlySeries<T> x)
        where T : struct, IFloatingPoint<T>
    {
        return Map(x, TensorPrimitives.Ceiling);
    }

    // -------- Round --------

    /// <summary>Element-wise rounding.</summary>
    public static Series<T> Round<T>(this IReadOnlySeries<T> x)
        where T : struct, IFloatingPoint<T>
    {
        return Map(x, TensorPrimitives.Round);
    }

    // -------- Truncate --------

    /// <summary>Element-wise truncation toward zero.</summary>
    public static Series<T> Truncate<T>(this IReadOnlySeries<T> x)
        where T : struct, IFloatingPoint<T>
    {
        return Map(x, TensorPrimitives.Truncate);
    }
}
