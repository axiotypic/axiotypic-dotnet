// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Regression;

internal sealed partial class MixedModelSolver
{
    // The error of a central difference falls with the square of the step, and rounding grows as the step shrinks. The steps
    // are relative to a standard error or to the size of a factor, so one value suits all units.
    private const double DifferenceStep = 1e-4;

    // The least share of the information about a parameter that the others may leave.
    private const double SmallestShare = 1e-6;

    // A matrix B with B B' = the block for the coefficients in the inverse of H. H has the second derivatives of the negative
    // log likelihood for the group factors and the coefficients together, from central differences of the exact gradient, as
    // in section 3.3 of Stringer (2024), https://doi.org/10.48550/arXiv.2310.01589. The root is that of PopulationRoot, with
    // the group factors as known. This is null if H gives no usable covariance.
    //
    // At a maximum, the block does not depend on the coordinates of the group factors. Use the principal axes of each
    // covariance S, and hold an axis without variance at zero. The likelihood is the same for both signs of its factor, so
    // its cross derivatives are zero, and its own can be too small to divide by. The other axes can still turn toward it.
    // This covers all S of the same rank, so the result does not depend on the order or the origin of the local columns.
    //
    // This changes the design and the modes, so call it last.
    private double[]? CurvatureRoot(ReadOnlySpan<double> parameters, double[] root)
    {
        var point = parameters.ToArray();
        var units = _design.Diagonalize(point);
        var free = Enumerable.Range(0, units.Length).Where(t => units[t] > 0).ToArray();

        // One unit of a coefficient coordinate is one standard error, given the group factors. The coordinates are
        // uncorrelated, so their part of H is close to the identity matrix.
        var axes = _population.RotatedInverseRoot();
        var first = _design.ParameterCount;
        var size = free.Length + _p;
        var matrix = new double[size * size];
        var trial = new double[point.Length];
        var gradient = new double[point.Length];
        for (var row = 0; row < size; row++)
        {
            foreach (var step in (ReadOnlySpan<double>)[DifferenceStep, -DifferenceStep])
            {
                _cancellation.Start(FitTrial.Objective);
                point.CopyTo(trial, 0);
                if (row < free.Length)
                {
                    trial[free[row]] += step * units[free[row]];
                }
                else
                {
                    var axis = row - free.Length;
                    for (var i = 0; i <= axis; i++)
                    {
                        trial[first + i] += step * axes[i * _p + axis];
                    }
                }

                if (!double.IsFinite(Evaluate(trial, gradient)))
                {
                    return null;
                }

                for (var column = 0; column < size; column++)
                {
                    var slope = 0.0;
                    if (column < free.Length)
                    {
                        slope = gradient[free[column]] * units[free[column]];
                    }
                    else
                    {
                        var axis = column - free.Length;
                        for (var i = 0; i <= axis; i++)
                        {
                            slope += gradient[first + i] * axes[i * _p + axis];
                        }
                    }

                    matrix[row * size + column] += slope / (2 * step);
                }
            }
        }

        return ScaleRoot(root, matrix, size);
    }

    // The coordinates of H are the group factors, then those of the coefficients in which B B' is the identity matrix.
    private double[]? ScaleRoot(double[] root, double[] matrix, int size)
    {
        var lengths = new double[size];
        for (var i = 0; i < size; i++)
        {
            lengths[i] = Math.Sqrt(matrix[i * size + i]);
        }

        // Each pair comes from two separate differences, so their disagreement measures the error of both.
        var error = 0.0;
        for (var i = 0; i < size; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var (lower, upper) = (matrix[i * size + j] / lengths[i] / lengths[j], matrix[j * size + i] / lengths[i] / lengths[j]);
                error = Math.Max(error, Math.Abs(lower - upper));
                matrix[i * size + j] = matrix[j * size + i] = 0.5 * (lower + upper);
            }
        }

        if (!VectorKernels.AllFinite(matrix)
            || !CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(matrix, [size, size]), out var factorization))
        {
            return null;
        }

        // The square of a pivot is the share of the information that the earlier coordinates leave.
        var factor = factorization.CopyL();
        var known = size - _p;
        var upperFactor = new double[_p * _p];
        for (var i = 0; i < size; i++)
        {
            var pivot = factor[i * size + i];
            if (!(pivot * pivot > Math.Max(100 * error, SmallestShare)))
            {
                return null;
            }

            for (var j = known; j <= i; j++)
            {
                upperFactor[(j - known) * _p + i - known] = factor[i * size + j] * lengths[i];
            }
        }

        // The last block of the inverse of H = L L' has the root L^-T for the last block of L.
        var result = new double[root.Length];
        var column = new double[_p];
        for (var j = 0; j < _p; j++)
        {
            Array.Clear(column);
            column[j] = 1;
            PopulationColumns.Solve(upperFactor, _p, column);
            for (var i = 0; i <= j; i++)
            {
                for (var k = i; k <= j; k++)
                {
                    result[i * _p + j] += root[i * _p + k] * column[k];
                }
            }
        }

        return VectorKernels.AllFinite(result) ? result : null;
    }
}
