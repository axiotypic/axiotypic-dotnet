// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise unary negation.</summary>
    public static Series<T> Negate<T>(this IReadOnlySeries<T> x)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Negate(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }
}
