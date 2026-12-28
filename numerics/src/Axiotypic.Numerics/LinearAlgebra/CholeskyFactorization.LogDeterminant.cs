// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.LinearAlgebra;

public sealed partial class CholeskyFactorization
{
    /// <summary>Returns the natural logarithm of the determinant of the original matrix.</summary>
    /// <remarks>
    /// Sums twice the logarithms of the diagonal entries of L without copying the
    /// factor or forming the determinant, which can overflow or underflow.
    /// </remarks>
    public double LogDeterminant()
    {
        var logs = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var exponent = 0;
        for (var i = 0; i < Order; i++)
        {
            // Split off powers of two exactly. For nearly reciprocal diagonals
            // log(2^k * (1 + ε)) can otherwise round to log(2^k) before summation.
            var diagonal = _factor[i * Order + i];
            var shift = Math.ILogB(diagonal);
            var fraction = Math.ScaleB(diagonal, -shift);
            if (fraction > Math.Sqrt(2))
            {
                fraction *= 0.5;
                shift++;
            }

            exponent += shift;
            logs.Add(Math.Log(fraction));
        }

        return 2 * Math.FusedMultiplyAdd(exponent, Math.Log(2), logs.GetSum());
    }
}
