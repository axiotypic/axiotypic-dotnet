// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise square root.</summary>
    public static Series<T> Sqrt<T>(this IReadOnlySeries<T> x)
        where T : struct, IRootFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Sqrt(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise cube root.</summary>
    public static Series<T> Cbrt<T>(this IReadOnlySeries<T> x)
        where T : struct, IRootFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Cbrt(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }
}
