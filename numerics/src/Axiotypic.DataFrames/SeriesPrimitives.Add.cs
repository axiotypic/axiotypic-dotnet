// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise <c>x + y</c>.</summary>
    public static Series<T> Add<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : struct, INumber<T>
    {
        return Map(x, y, ElementwiseKernels.Binary<T, ElementwiseKernels.Add>);
    }

    /// <summary>Element-wise <c>x + y</c>.</summary>
    public static Series<T> Add<T>(this IReadOnlySeries<T> x, T y)
        where T : struct, INumber<T>
    {
        return Map(x, y, ElementwiseKernels.Binary<T, ElementwiseKernels.Add>);
    }
}
