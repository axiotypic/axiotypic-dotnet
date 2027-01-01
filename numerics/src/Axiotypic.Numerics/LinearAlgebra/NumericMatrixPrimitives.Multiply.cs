// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics.LinearAlgebra;

public static partial class NumericMatrixPrimitives
{
    /// <summary>
    /// Element-wise (Hadamard) multiply <paramref name="x"/> * <paramref name="y"/>,
    /// writing into <paramref name="destination"/>. (This is not matrix multiplication.)
    /// </summary>
    /// <remarks>For matrices, <see cref="Matrix.MultiplyElementwise"/> does the same.</remarks>
    public static void Multiply<T>(ReadOnlySpan2D<T> x, ReadOnlySpan2D<T> y, Span2D<T> destination)
        where T : struct, INumber<T>
    {
        GuardMatrix.EnsureSameDimensions(x, y);
        GuardMatrix.EnsureSameDimensions(x, destination);

        if (x.TryGetSpan(out var thisSpan)
            && y.TryGetSpan(out var otherSpan)
            && destination.TryGetSpan(out var destSpan))
        {
            PinnedPrimitives.Multiply(thisSpan, otherSpan, destSpan);
        }
        else
        {
            GuardMatrix.EnsureNoPartialOverlap(x, destination);
            GuardMatrix.EnsureNoPartialOverlap(y, destination);

            for (var i = 0; i < x.Height; i++)
            {
                var xRow = x.GetRowSpan(i);
                var yRow = y.GetRowSpan(i);
                var destinationRow = destination.GetRowSpan(i);
                PinnedPrimitives.Multiply(xRow, yRow, destinationRow);
            }
        }
    }
}
