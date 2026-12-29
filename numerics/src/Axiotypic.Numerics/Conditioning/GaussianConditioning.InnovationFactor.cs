// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Status = Axiotypic.Numerics.Conditioning.GaussianConditioningStatus;

namespace Axiotypic.Numerics.Conditioning;

public static partial class GaussianConditioning
{
    // The lower triangle holds S on entry, then the factors shared by all state rows and the residual.
    // As in ExactPositiveDefiniteSolve, Bareiss elimination keeps each pivot as a leading minor.
    // This lets us test exact dependence and retain the gain as a quotient for any block size.
    private sealed class InnovationFactor(ExactProductSum[][] rows)
    {
        internal ExactProductSum Determinant => rows[^1][^1];

        internal Status Factor()
        {
            // Only the eigenvalue test needs a binary64 matrix. Normalize the effective variances
            // before rounding, including when large terms in H cancel on the support of P.
            var scaled = new NumericMatrix<double>(rows.Length, rows.Length);
            var shifts = new int[rows.Length];
            for (var i = 0; i < rows.Length; i++)
            {
                var diagonal = rows[i][i];
                if (diagonal.Sign < 0 || !double.IsFinite(diagonal.GetSum()))
                {
                    return Status.LossOfPrecision;
                }

                shifts[i] = diagonal.Sign == 0 ? 0 : -(diagonal.MagnitudeExponent >> 1);
                for (var j = 0; j <= i; j++)
                {
                    var value = rows[i][j];
                    value.Multiply(1, shifts[i] + shifts[j]);
                    scaled[i, j] = scaled[j, i] = value.GetSum();
                }
            }

            if (!Finite(scaled))
            {
                return Status.LossOfPrecision;
            }

            var rank = CheckCovariance(scaled.AsTensorSpan(), requirePositive: true);
            if (rank == Status.InvalidCovariance)
            {
                return Status.LossOfPrecision;
            }

            // A rounded zero eigenvalue alone cannot distinguish singularity from a small positive
            // pivot. Factor in the original units even when the scaled test cannot resolve the rank.
            var previous = ExactProductSum.FromFixedPoint(1, 0);
            for (var i = 0; i < rows.Length; i++)
            {
                var pivot = rows[i][i];
                if (pivot.Sign <= 0)
                {
                    return pivot.Sign == 0 ? Status.SingularInnovation : Status.LossOfPrecision;
                }

                for (var j = i + 1; j < rows.Length; j++)
                {
                    for (var k = i + 1; k <= j; k++)
                    {
                        Eliminate(ref rows[j][k], pivot, rows[j][i], rows[k][i], previous);
                    }
                }

                previous = pivot;
            }

            return rank;
        }

        // (pivot × value − left × right) / previous is another minor, hence an exact binary fraction.
        private static void Eliminate(ref ExactProductSum value, in ExactProductSum pivot,
            ExactProductSum left, in ExactProductSum right, in ExactProductSum previous)
        {
            left.Multiply(right);
            left.Multiply(-1);
            value.Multiply(pivot);
            value.Add(left);
            value.DivideExact(previous);
        }

        // Overwrite the right-hand side b with det(S) × solve(S, b). The last forward
        // substitution already gives the last numerator. All divisions are exact.
        internal void Solve(Span<ExactProductSum> values)
        {
            var previous = ExactProductSum.FromFixedPoint(1, 0);
            for (var i = 0; i < rows.Length - 1; i++)
            {
                var pivot = rows[i][i];
                for (var j = i + 1; j < rows.Length; j++)
                {
                    Eliminate(ref values[j], pivot, rows[j][i], values[i], previous);
                }

                previous = pivot;
            }

            for (var i = rows.Length - 2; i >= 0; i--)
            {
                values[i].Multiply(Determinant);
                for (var j = i + 1; j < rows.Length; j++)
                {
                    var product = values[j];
                    product.Multiply(rows[j][i]);
                    product.Multiply(-1);
                    values[i].Add(product);
                }

                values[i].DivideExact(rows[i][i]);
            }
        }

        internal double LogDensity(ExactProductSum[] residual)
        {
            var solution = (ExactProductSum[])residual.Clone();
            Solve(solution);
            var quadratic = new ExactProductSum();
            for (var i = 0; i < rows.Length; i++)
            {
                var term = residual[i];
                term.Multiply(solution[i]);
                quadratic.Add(term);
            }

            // Neither the determinant nor the unhalved quadratic has to fit in a double.
            var (significand, exponent) = Determinant.GetNormalizedSum();
            var logDeterminant = Math.Log(significand) + exponent * Math.Log(2);
            quadratic.Multiply(0.5);
            return -0.5 * (rows.Length * Math.Log(2 * Math.PI) + logDeterminant) - quadratic.GetSum(Determinant);
        }
    }
}
