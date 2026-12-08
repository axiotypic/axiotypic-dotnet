// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise natural log.</summary>
    public static Series<T> Log<T>(this IReadOnlySeries<T> x)
        where T : struct, ILogarithmicFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Log(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise base-2 log.</summary>
    public static Series<T> Log2<T>(this IReadOnlySeries<T> x)
        where T : struct, ILogarithmicFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Log2(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise base-10 log.</summary>
    public static Series<T> Log10<T>(this IReadOnlySeries<T> x)
        where T : struct, ILogarithmicFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Log10(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }
}
