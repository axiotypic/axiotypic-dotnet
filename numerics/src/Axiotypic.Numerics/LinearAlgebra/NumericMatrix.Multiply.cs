// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.LinearAlgebra;

public static partial class Matrix
{
    /// <summary>
    /// Multiplies each element of <paramref name="x"/> by the element of <paramref name="y"/> in the same position and
    /// writes the results to <paramref name="destination"/>. This is the Hadamard product.
    /// </summary>
    /// <remarks>
    /// The three matrices must have the same shape. The destination can be the same view as an input, but cannot
    /// otherwise overlap one. For the matrix product, which sums over the inner dimension, use
    /// <see cref="Multiply{T}(in ReadOnlyTensorSpan{T}, in ReadOnlyTensorSpan{T}, in TensorSpan{T})"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The shapes differ or the destination partially overlaps an input.</exception>
    public static void MultiplyElementwise<T>(ReadOnlyNumericMatrix<T> x, ReadOnlyNumericMatrix<T> y,
        NumericMatrix<T> destination)
        where T : struct, INumber<T>
    {
        NumericMatrixPrimitives.Multiply(x.Span, y.Span, destination.Span);
    }
}
