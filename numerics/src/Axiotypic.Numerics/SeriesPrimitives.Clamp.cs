// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise clamp into <c>[min, max]</c>.</summary>
    /// <remarks>If <paramref name="min"/> is greater than <paramref name="max"/>, every value that is not missing
    /// becomes <paramref name="max"/>.</remarks>
    public static Series<T> Clamp<T>(this IReadOnlySeries<T> x, T min, T max)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Clamp(x.AsReadOnlySpan(), min, max, result);
        return WrapUnary(result, x);
    }
}
