// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

public sealed partial class CholeskyFactorization
{
    // The smallest diagonal entry to factor as it is. A product or a difference below the normal range of double rounds
    // to a multiple of the smallest double. From here up, that adds less than the other rounding errors at any order.
    // Below, it can change the sign of a pivot.
    private const double MinUnscaledDiagonal = 1e-302;

    // The number of rows to scale between checks for cancellation.
    private const int ScaledRows = 32;

    // Returns a power of two for each row, or null if no row needs one. Multiplying the row and the column by it brings
    // a positive diagonal entry below the limit into [1, 4). The others get one, so their entries keep their bits.
    // Inlined, this can make Create 7% slower for small matrices, because the compiler then arranges it differently.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double[]? ChooseScales(ReadOnlySpan<double> values, int order, int stride)
    {
        double[]? scales = null;
        for (var i = 0; i < order; i++)
        {
            var diagonal = values[i * stride];
            if (diagonal is > 0 and < MinUnscaledDiagonal)
            {
                if (scales is null)
                {
                    scales = new double[order];
                    Array.Fill(scales, 1);
                }

                scales[i] = Math.ScaleB(1, -(Math.ILogB(diagonal) >> 1));
            }
        }

        return scales;
    }

    // Scales the rows and columns of a symmetric matrix. No product rounds. For a positive definite A, Aᵢⱼ² < Aᵢᵢ Aⱼⱼ,
    // so none overflows either. If one does, the factorization rejects the matrix.
    private static void ScaleMatrix(double[] matrix, int order, double[] scales,
        CancellationToken cancellationToken = default)
    {
        for (var i = 0; i < order; i++)
        {
            if (i % ScaledRows == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var scale = scales[i];
            if (scale != 1)
            {
                for (var j = 0; j < order; j++)
                {
                    matrix[i * order + j] *= scale;
                    matrix[j * order + i] *= scale;
                }
            }
        }
    }

    // Undoes the scaling in L and its mirror image. For a diagonal matrix S of scales, S A S has the factor S L, so only
    // the rows of L change.
    private static void RestoreFactor(double[] factor, int order, double[] scales,
        CancellationToken cancellationToken = default)
    {
        for (var i = 0; i < order; i++)
        {
            if (i % ScaledRows == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (scales[i] != 1)
            {
                var scale = 1 / scales[i];
                for (var j = 0; j < i; j++)
                {
                    factor[i * order + j] = factor[j * order + i] *= scale;
                }

                factor[i * (order + 1)] *= scale;
            }
        }
    }
}
