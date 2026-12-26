// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public sealed partial class CholeskyFactorization
{
    /// <summary>Returns a new matrix with the inverse of A = L Lᵀ. It is exactly symmetric.</summary>
    /// <remarks>
    /// <para>
    /// Use this to read entries of the inverse, such as the variances in the inverse of an information matrix. To solve
    /// A x = b, use <see cref="Solve(ReadOnlySpan{double})"/>. It is faster, and leaves a smaller residual b − A x if A is
    /// nearly singular. <see cref="EstimateReciprocalConditionNumber"/> warns of most such matrices.
    /// </para>
    /// <para>
    /// The factor from <see cref="CreatePivoted{T}(in System.Numerics.Tensors.ReadOnlyTensorSpan{T}, double)"/> is that
    /// of A[p, p] for the permutation p, and so is the inverse. Its entry (i, j) is the entry (p[i], p[j]) of A⁻¹.
    /// </para>
    /// </remarks>
    /// <exception cref="OverflowException">An entry of the inverse exceeds the range of double precision.</exception>
    public NumericMatrix<double> GetInverse() => new(CopyInverse(), Order, Order);

    // For code in the libraries that reads the entries row by row from one array.
    internal double[] CopyInverse()
    {
        var inverse = new double[_factor.Length];
        using var buffer = new PooledBuffer<double>(Order * Math.Min(Order, SolvePanels.MaxWidth));
        for (int first = 0, width; first < Order; first += width)
        {
            // Without its first rows and columns, L gives the inverse without them. That holds the rest of these columns
            // from the diagonal down.
            width = Math.Min(Order - first, SolvePanels.MaxWidth);
            var factor = FactorView[first.., first..];
            var panel = buffer.Values[..((Order - first) * width)];
            panel.Clear();
            for (var j = 0; j < width; j++)
            {
                panel[j * width + j] = 1;
            }

            Triangular.SubstitutePanel(factor, panel, width, Triangle.Lower);
            Triangular.SubstitutePanel(factor, panel, width, Triangle.Upper);
            for (var i = first; i < Order; i++)
            {
                for (var j = first; j < Math.Min(first + width, i + 1); j++)
                {
                    inverse[i * Order + j] = inverse[j * Order + i] = panel[(i - first) * width + j - first];
                }
            }
        }

        return inverse;
    }
}
