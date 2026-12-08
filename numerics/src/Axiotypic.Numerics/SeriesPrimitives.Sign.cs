// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise <c>CopySign</c>: returns <c>x</c> with the sign of <c>y</c>.</summary>
    public static Series<T> CopySign<T>(this IReadOnlySeries<T> x, T sign)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.CopySign(x.AsReadOnlySpan(), sign, result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise <c>CopySign</c>: returns <c>x</c> with the sign of <c>y</c>.</summary>
    public static Series<T> CopySign<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> sign)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(sign);
        NumericsArgumentException.ThrowIfNot(x.Length == sign.Length);
        var result = new T[x.Length];
        TensorPrimitives.CopySign(x.AsReadOnlySpan(), sign.AsReadOnlySpan(), result);
        return WrapBinary(result, x, sign);
    }

    /// <summary>Element-wise sign (-1, 0, or 1).</summary>
    public static Series<int> Sign<T>(this IReadOnlySeries<T> x)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new int[x.Length];
        TensorPrimitives.Sign(x.AsReadOnlySpan(), result);
        return WrapTypeChange(result, x);
    }
}
