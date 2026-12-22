// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise <c>e^x</c>.</summary>
    public static Series<T> Exp<T>(this IReadOnlySeries<T> x)
        where T : struct, IExponentialFunctions<T>
    {
        return Map(x, TensorPrimitives.Exp);
    }
}
