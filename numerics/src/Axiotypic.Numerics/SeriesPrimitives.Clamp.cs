// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise clamp into <c>[low, high]</c>.</summary>
    public static Series<T> Clamp<T>(this IReadOnlySeries<T> x, T min, T max)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Clamp(x.AsReadOnlySpan(), min, max, result);
        return WrapUnary(result, x);
    }
}
