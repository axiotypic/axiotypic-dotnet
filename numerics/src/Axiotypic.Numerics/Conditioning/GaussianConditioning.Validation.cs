// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Numerics.LinearAlgebra;
using MatrixView = System.Numerics.Tensors.ReadOnlyTensorSpan<double>;
using Status = Axiotypic.Numerics.Conditioning.GaussianConditioningStatus;

namespace Axiotypic.Numerics.Conditioning;

public static partial class GaussianConditioning
{
    // The scaled rank bound in docs/bayesian-compendium-plan.md uses 64 times binary64 unit roundoff.
    private static readonly double s_roundoff = Math.ScaleB(64, -53);

    // The names of the parameters here and in the public methods must match, because the exceptions give them.
    private static (int StateLength, int ObservationLength) CheckLinear(in MatrixView covariance, in MatrixView design,
        in MatrixView errorCovariance)
    {
        var n = CheckSquare(covariance);
        var d = CheckSquare(errorCovariance);
        if (TensorViews.Dimensions(design) != (d, n))
        {
            throw new NumericsArgumentException(
                "The design needs a row for each observed entry and a column for each entry of the vector.", nameof(design));
        }

        CheckSymmetric(covariance);
        CheckEntries(design);
        CheckSymmetric(errorCovariance);
        return (n, d);
    }

    // Whether a square matrix is finite, exactly symmetric and, within rounding, positive semidefinite.
    internal static bool IsCovariance(in MatrixView matrix)
    {
        for (var i = 0; i < matrix.Lengths[0]; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                if (!double.IsFinite(matrix[i, j]) || matrix[i, j] != matrix[j, i])
                {
                    return false;
                }
            }
        }

        return CheckCovariance(matrix) == Status.Success;
    }

    private static (int StateLength, int ObservationLength) CheckJoint(in MatrixView covariance,
        in MatrixView crossCovariance, in MatrixView observationCovariance)
    {
        var n = CheckSquare(covariance);
        var d = CheckSquare(observationCovariance);
        if (TensorViews.Dimensions(crossCovariance) != (n, d))
        {
            throw new NumericsArgumentException(
                "The cross-covariance needs a row for each entry of the vector and a column for each observed entry.",
                nameof(crossCovariance));
        }

        CheckOrder((long)n + d, nameof(observationCovariance));
        CheckSymmetric(covariance);
        CheckEntries(crossCovariance);
        CheckSymmetric(observationCovariance);
        return (n, d);
    }

    private static int CheckSquare(in MatrixView matrix, [CallerArgumentExpression(nameof(matrix))] string? name = null)
    {
        var (order, _) = DenseMatrix.Shape(matrix, square: true, name);
        CheckOrder(order, name);
        return order;
    }

    // A view can repeat an entry, so a matrix can have more entries than an array can hold.
    internal static void CheckOrder(long order, string? name)
    {
        if (order > Array.MaxLength / order)
        {
            throw new NumericsArgumentException("The matrix has too many entries.", name);
        }
    }

    private static void CheckSymmetric(in MatrixView matrix,
        [CallerArgumentExpression(nameof(matrix))] string? name = null)
    {
        CheckEntries(matrix, name);
        for (var i = 0; i < matrix.Lengths[0]; i++)
        {
            for (var j = 0; j < i; j++)
            {
                if (matrix[i, j] != matrix[j, i])
                {
                    throw new NumericsArgumentException("The matrix must be symmetric.", name);
                }
            }
        }
    }

    private static void CheckEntries(in MatrixView matrix,
        [CallerArgumentExpression(nameof(matrix))] string? name = null)
    {
        for (var i = 0; i < matrix.Lengths[0]; i++)
        {
            for (var j = 0; j < matrix.Lengths[1]; j++)
            {
                _ = DenseMatrix.Read(matrix[i, j], name);
            }
        }
    }

    private static void CheckVector(ReadOnlySpan<double> values, int length,
        [CallerArgumentExpression(nameof(values))] string? name = null)
    {
        if (values.Length != length)
        {
            throw new NumericsArgumentException(
                "The vector needs an entry for each row of the covariance that goes with it.", name);
        }

        DenseMatrix.CheckEntries(values, name);
    }

    private static bool Finite(NumericMatrix<double> matrix)
    {
        for (var i = 0; i < matrix.RowCount; i++)
        {
            if (!VectorKernels.AllFinite(matrix.RowSpan(i)))
            {
                return false;
            }
        }

        return true;
    }

    private static Status CheckJointCovariance(in MatrixView prior, in MatrixView relation, in MatrixView variance)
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
