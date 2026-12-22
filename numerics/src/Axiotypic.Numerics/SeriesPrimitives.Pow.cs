// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise <c>x^y</c>.</summary>
    public static Series<T> Pow<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : struct, IPowerFunctions<T>
    {
        return Map(x, y, TensorPrimitives.Pow);
    }

    /// <summary>Element-wise <c>x^y</c>.</summary>
    public static Series<T> Pow<T>(this IReadOnlySeries<T> x, T y)
        where T : struct, IPowerFunctions<T>
    {
        return Map(x, y, TensorPrimitives.Pow);
    }
}
