// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public sealed partial class CholeskyFactorization
{
    /// <summary>
    /// Estimates how close the original matrix is to a singular one, as 1 / (‖A‖₁ ‖A⁻¹‖₁). The result is between 0
    /// and 1.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The 1-norm ‖A‖₁ is the largest sum of the absolute values in a column. A small change in the matrix or in the
    /// right-hand side, relative to its size, can change the solution by up to about that proportion divided by the
    /// result. At 2⁻⁵² (2.2e-16) or less, rounding alone can change every digit of a solution. The result is zero if
    /// the condition number exceeds the range of double precision.
    /// </para>
    /// <para>
    /// The estimate is not below the true value, except by rounding, and is seldom more than three times as large. It
    /// depends on the units of the rows and columns, so a system with very different units can have a small value and an
    /// accurate solution. <see cref="Solve(ReadOnlySpan{double})"/> therefore does not check it.
    /// </para>
    /// <para>The method takes about as long as a few solves with one right-hand side, and does not keep the result.</para>
    /// </remarks>
    public double EstimateReciprocalConditionNumber() =>
        ConditionEstimate.GetReciprocal(_factor, Order, _norm, isSymmetric: true);
}
