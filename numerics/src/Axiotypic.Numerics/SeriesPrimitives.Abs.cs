// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// Operations over <see cref="IReadOnlySeries{T}"/>. An element-wise member allocates a new
/// <see cref="Series{T}"/> for the result and calls the matching <see cref="TensorPrimitives"/> method. The
/// result has the name of the series, or of the left one of two. It has no categories or value labels, which
/// need not fit the new values. The statistics call the <see cref="SpanPrimitives"/> kernels. To write into an
/// existing buffer or to work in place, call <see cref="TensorPrimitives"/> with the spans of the series.
/// </summary>
public static partial class SeriesPrimitives
{
    /// <summary>Element-wise absolute value.</summary>
    public static Series<T> Abs<T>(this IReadOnlySeries<T> x)
        where T : struct, INumberBase<T>
    {
        return Map(x, ElementwiseKernels.Unary<T, ElementwiseKernels.Abs>);
    }
}
