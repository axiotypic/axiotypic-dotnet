// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.LinearAlgebra;

public sealed partial class CholeskyFactorization
{
    /// <summary>
    /// Estimates how close the original matrix is to a singular one, as 1 / (‖A‖₁ ‖A⁻¹‖₁). The result is between 0
    /// and 1.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The 1-norm ‖A‖₁ is the largest sum of the absolute values in a column. A small result is a warning. To judge
    /// roughly how far a small change in the matrix or in the right-hand side can change the solution, divide its
    /// relative size by the result. At 2⁻⁵² (2.2e-16) or less, rounding alone can change every digit of a solution.
    /// </para>
    /// <para>
    /// A large result does not show that a solution is accurate. The method tries a few directions, and can miss one in
    /// which the matrix is nearly singular. In exact arithmetic the result is an upper bound on the true value. In
    /// practice it is seldom more than three times as large.
    /// </para>
    /// <para>
    /// The result depends on the units of the rows and columns, so a system with very different units can have a small
    /// value and an accurate solution. <see cref="Solve(ReadOnlySpan{double})"/> therefore does not check it.
    /// </para>
    /// <para>
    /// The result is zero if the estimated condition number exceeds the range of double precision. If ‖A‖₁ is below
    /// 1e-270, it can also be zero for a condition number above 1e250.
    /// </para>
    /// <para>The method takes as long as several solves with one right-hand side, and does not keep the result.</para>
    /// <para>
    /// See <see href="https://doi.org/10.1137/0911047">Higham (1990)</see> for the method and
    /// <see href="https://doi.org/10.1137/S0895479899356080">Higham and Tisseur (2000)</see> for its accuracy.
    /// </para>
    /// </remarks>
    public double EstimateReciprocalConditionNumber() =>
        ConditionEstimate.GetReciprocal(_factor, Order, _norm, isSymmetric: true);
}
