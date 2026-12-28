// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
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

    private static Status CheckJoint(in MatrixView prior, in MatrixView relation, in MatrixView variance)
    {
        var n = (int)prior.Lengths[0];
        var d = (int)variance.Lengths[0];
        var joint = new NumericMatrix<double>(n + d, n + d);
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                joint[i, j] = prior[i, j];
            }

            for (var j = 0; j < d; j++)
            {
                joint[i, n + j] = joint[n + j, i] = relation[i, j];
            }
        }

        for (var i = 0; i < d; i++)
        {
            for (var j = 0; j < d; j++)
            {
                joint[n + i, n + j] = variance[i, j];
            }
        }

        return CheckCovariance(joint.AsTensorSpan());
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

        return requirePositive && minimum <= tolerance ? Status.LossOfPrecision : Status.Success;
    }
}
