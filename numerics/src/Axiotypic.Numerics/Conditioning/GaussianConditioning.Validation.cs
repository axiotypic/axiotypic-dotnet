// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using MatrixView = System.Numerics.Tensors.ReadOnlyTensorSpan<double>;
using Status = Axiotypic.Numerics.Conditioning.ConditioningStatus;

namespace Axiotypic.Numerics.Conditioning;

internal static partial class GaussianConditioning
{
    // The scaled rank bound in docs/bayesian-compendium-plan.md uses 64 times binary64 unit roundoff.
    private static readonly double s_roundoff = Math.ScaleB(64, -53);

    private static bool ValidShapes(in MatrixView prior, in MatrixView relation, in MatrixView variance, bool linear)
    {
        if (prior.Rank != 2 || variance.Rank != 2 || relation.Rank != 2)
        {
            return false;
        }

        var n = prior.Lengths[0];
        var d = variance.Lengths[0];
        if (n <= 0 || d <= 0 || prior.Lengths[1] != n || variance.Lengths[1] != d
            || n > Array.MaxLength / n || d > Array.MaxLength / d)
        {
            return false;
        }

        return linear
            ? relation.Lengths[0] == d && relation.Lengths[1] == n
            : relation.Lengths[0] == n && relation.Lengths[1] == d && n + d <= Array.MaxLength / (n + d);
    }

    private static bool ValidEntries(in MatrixView values, bool symmetric)
    {
        for (var i = 0; i < values.Lengths[0]; i++)
        {
            for (var j = 0; j < values.Lengths[1]; j++)
            {
                if (!double.IsFinite(values[i, j]) || (symmetric && j < i && values[i, j] != values[j, i]))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool Finite(ReadOnlySpan<double> values)
    {
        foreach (var value in values)
        {
            if (!double.IsFinite(value))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Finite(NumericMatrix<double> matrix)
    {
        for (var i = 0; i < matrix.RowCount; i++)
        {
            if (!Finite(matrix.RowSpan(i)))
            {
                return false;
            }
        }

        return true;
    }

    // Divide by the smaller standard deviation first. The product of the two variances can overflow or underflow.
    private static double Scale(double value, double left, double right) => left == right
        ? value / left
        : value / Math.Sqrt(Math.Min(left, right)) / Math.Sqrt(Math.Max(left, right));

    private static Status CheckCovariance(in MatrixView matrix, bool requirePositive = false)
    {
        var n = (int)matrix.Lengths[0];
        if (n == 1)
        {
            if (matrix[0, 0] < 0)
            {
                return Status.InvalidCovariance;
            }

            return requirePositive && matrix[0, 0] == 0 ? Status.SingularInnovation : Status.Success;
        }

        var scaled = new NumericMatrix<double>(n, n);
        var norm = 0.0;
        for (var i = 0; i < n; i++)
        {
            var diagonal = matrix[i, i];
            if (diagonal < 0)
            {
                return Status.InvalidCovariance;
            }

            var sum = 0.0;
            for (var j = 0; j < n; j++)
            {
                var value = matrix[i, j];
                if (value == 0)
                {
                    continue;
                }

                if (diagonal == 0 || matrix[j, j] <= 0)
                {
                    return Status.InvalidCovariance;
                }

                var entry = Scale(value, diagonal, matrix[j, j]);
                // A correlation of magnitude above two already has a negative two-by-two principal minor.
                // Exclude gross violations before summing so that even a wildly invalid input has a finite bound.
                if (Math.Abs(entry) > 2)
                {
                    return Status.InvalidCovariance;
                }

                scaled[i, j] = entry;
                sum += Math.Abs(entry);
            }

            norm = Math.Max(norm, sum);
        }

        double minimum;
        try
        {
            minimum = SymmetricEigenDecomposition.ComputeEigenvalues<double>(scaled.AsTensorSpan())[0];
        }
        catch (InvalidOperationException)
        {
            // The eigenvalue iteration did not converge.
            return Status.LossOfPrecision;
        }
        catch (OverflowException)
        {
            return Status.LossOfPrecision;
        }

        var tolerance = s_roundoff * n * Math.Max(1, norm);
        if (minimum < -tolerance)
        {
            return Status.InvalidCovariance;
        }

        if (requirePositive && minimum <= tolerance)
        {
            // A rounded square root can hide a positive determinant or make an exact
            // dependence appear positive. Test the two-by-two minor in the input units.
            if (n == 2)
            {
                var determinant = new ExactProductSum();
                determinant.AddProduct(matrix[0, 0], matrix[1, 1]);
                determinant.AddProduct(-matrix[0, 1], matrix[1, 0]);
                return determinant.Sign == 0 ? Status.SingularInnovation : Status.LossOfPrecision;
            }

            // No solve follows this check, so the innovation is still factored at most once.
            return !CholeskyFactorization.TryCreate<double>(matrix, out _)
                ? Status.SingularInnovation
                : Status.LossOfPrecision;
        }

        return Status.Success;
    }

    // Inputs must be exactly symmetric. Only reconcile triangles computed independently by matrix products.
    private static bool Symmetrize(NumericMatrix<double> matrix)
    {
        if (!Finite(matrix))
        {
            return false;
        }

        for (var i = 0; i < matrix.RowCount; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var left = matrix[i, j];
                var right = matrix[j, i];
                if (left == right)
                {
                    continue;
                }

                if (matrix[i, i] <= 0 || matrix[j, j] <= 0
                    || Math.Abs(Scale(left - right, matrix[i, i], matrix[j, j])) > s_roundoff * matrix.RowCount)
                {
                    return false;
                }

                matrix[i, j] = matrix[j, i] = left + (right - left) / 2;
            }
        }

        return true;
    }
}
