// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// Operations over <see cref="IReadOnlySeries{T}"/>. An element-wise member allocates a new
/// <see cref="Series{T}"/> for the result and calls the matching <see cref="TensorPrimitives"/> method, except
/// where that method is inaccurate or overflows: <c>Sinh</c>, <c>Tanh</c>, <c>SoftMax</c>, and <c>Sigmoid</c> for
/// <see cref="Half"/>. The result has the name of the series, or of the left one of two. It has no categories or
/// value labels, which need not fit the new values. The statistics call the <see cref="SpanPrimitives"/> kernels.
/// To write into an existing buffer or to work in place, call <see cref="TensorPrimitives"/> with the spans of
/// the series.
/// </summary>
/// <remarks>
/// Element-wise arithmetic is unchecked, so an integer sum, difference, product or negation that overflows wraps.
/// The absolute value of the smallest signed integer throws, and so do its copy with a positive sign, its quotient
/// by -1 in 32 bits or more and an integer division by zero. For <see cref="NaInt{T}"/>, a division by zero gives
/// NA, and a result that is the value that marks NA throws.
/// </remarks>
public static partial class SeriesPrimitives
{
    /// <summary>Element-wise absolute value.</summary>
    public static Series<T> Abs<T>(this IReadOnlySeries<T> x)
        where T : struct, INumberBase<T>
    {
        return Map(x, ElementwiseKernels.Unary<T, ElementwiseKernels.Abs>);
    }
}
