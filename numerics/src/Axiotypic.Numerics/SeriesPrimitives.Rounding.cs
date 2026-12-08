// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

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
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Floor(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    // -------- Ceiling --------

    /// <summary>Element-wise ceiling.</summary>
    public static Series<T> Ceiling<T>(this IReadOnlySeries<T> x)
        where T : struct, IFloatingPoint<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Ceiling(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    // -------- Round --------

    /// <summary>Element-wise rounding.</summary>
    public static Series<T> Round<T>(this IReadOnlySeries<T> x)
        where T : struct, IFloatingPoint<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Round(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    // -------- Truncate --------

    /// <summary>Element-wise truncation toward zero.</summary>
    public static Series<T> Truncate<T>(this IReadOnlySeries<T> x)
        where T : struct, IFloatingPoint<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Truncate(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }
}
