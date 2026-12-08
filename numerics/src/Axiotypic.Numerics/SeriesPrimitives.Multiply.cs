// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise <c>x * y</c>.</summary>
    public static Series<T> Multiply<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        NumericsArgumentException.ThrowIfNot(x.Length == y.Length);
        var result = new T[x.Length];
        TensorPrimitives.Multiply(x.AsReadOnlySpan(), y.AsReadOnlySpan(), result);
        return WrapBinary(result, x, y);
    }

    /// <summary>Element-wise <c>x * y</c>.</summary>
    public static Series<T> Multiply<T>(this IReadOnlySeries<T> x, T y)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Multiply(x.AsReadOnlySpan(), y, result);
        return WrapUnary(result, x);
    }
}
