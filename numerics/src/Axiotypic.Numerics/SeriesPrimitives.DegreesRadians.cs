// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise conversion from degrees to radians.</summary>
    public static Series<T> DegreesToRadians<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.DegreesToRadians(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise conversion from radians to degrees.</summary>
    public static Series<T> RadiansToDegrees<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.RadiansToDegrees(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }
}
