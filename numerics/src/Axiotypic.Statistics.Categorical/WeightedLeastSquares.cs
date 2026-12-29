// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Least squares with a known weight for each row, on independent columns of a design.</summary>
internal sealed class WeightedLeastSquares
{
    private readonly DesignMatrix _design;
    private readonly int[] _columns;

    // Orthonormal columns that span the design times the root weights.
    private readonly NumericMatrix<double> _basis;
    private readonly double[] _roots;

    // One row for each coefficient. The products of the rows are the covariance of the coefficients. The first columns are the
    // directions of the fixed totals, which have no variance.
    private readonly double[] _factor;
    private readonly int _fixedCount;

    /// <param name="design">The design.</param>
    /// <param name="columns">The positions of its independent columns.</param>
    /// <param name="response">One value for each row, less any offset.</param>
    /// <param name="weights">One positive weight for each row, the reciprocal of its variance.</param>
    /// <param name="sample">The table whose cells are the rows, or null if no total is fixed.</param>
    /// <param name="parameter">The parameter through which the caller of the public member gave the design.</param>
    /// <param name="cancellationToken">A token that can stop the calculation.</param>
    internal WeightedLeastSquares(DesignMatrix design, int[] columns, ReadOnlySpan<double> response, ReadOnlySpan<double> weights,
        TableSample? sample, string parameter, CancellationToken cancellationToken)
    {
        (_design, _columns) = (design, columns);
        var (rows, rank) = (response.Length, columns.Length);
        _roots = new double[rows];
        TensorPrimitives.Sqrt(weights, _roots);
        var weighted = new double[checked(rows * rank)];
        var scales = new double[rank];
        for (var j = 0; j < rank; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var row = 0; row < rows; row++)
            {
                weighted[(row * rank) + j] = _roots[row] * design[row, columns[j]];
                scales[j] = Math.Max(scales[j], Math.Abs(weighted[(row * rank) + j]));
            }

            // The units of a column must not affect the rank. Dividing by a power of two is exact.
            scales[j] = scales[j] > 0 ? Math.ScaleB(1, Math.ILogB(scales[j])) : 1;
            for (var row = 0; row < rows; row++)
                weighted[(row * rank) + j] /= scales[j];
        }

        var factors = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(weighted, [rows, rank]));
        cancellationToken.ThrowIfCancellationRequested();
        if (factors.Rank < rank)
            throw new ArgumentException("With these weights, rounding hides one of the columns.", parameter);

        var target = new double[rows];
        TensorPrimitives.Multiply(response, _roots, target);
        Coefficients = factors.Solve(target);
        TensorPrimitives.Divide(Coefficients, scales, Coefficients);
        Predictor = new double[rows];
        for (var row = 0; row < rows; row++)
        {
            for (var j = 0; j < rank; j++)
                Predictor[row] += design[row, columns[j]] * Coefficients[j];
        }

        // The scaled columns are U S Vᵀ, so the coefficients of the scaled columns have the covariance V S⁻² Vᵀ.
        _basis = factors.GetU();
        _factor = new double[rank * rank];
        var right = factors.GetVT();
        for (var j = 0; j < rank; j++)
        {
            for (var k = 0; k < rank; k++)
                _factor[(j * rank) + k] = right[k, j] / factors.SingularValues[k] / scales[j];
        }

        if (sample is null)
            return;

        var totals = SamplingInference.FindFixedDirections(sample, _basis, _roots, out _fixedCount);
        if (_fixedCount == 0)
            return;

        var rotation = QrFactorization.Create(new ReadOnlyTensorSpan<double>(totals, [rank, _fixedCount]));
        for (var j = 0; j < rank; j++)
        {
            var row = _factor.AsSpan(j * rank, rank);
            rotation.ApplyQ(row, row, transpose: true);
        }
    }

    /// <summary>Gets one coefficient for each independent column.</summary>
    internal double[] Coefficients { get; }

    /// <summary>Gets the fitted value of each row, less any offset.</summary>
    internal double[] Predictor { get; }

    /// <summary>Gets the root of each weight.</summary>
    internal ReadOnlySpan<double> Roots => _roots;

    /// <summary>Estimates linear functions of the coefficients, with one weight for each independent column.</summary>
    internal TableEstimate Estimate(ReadOnlySpan<double> weights, int count)
    {
        var rank = _columns.Length;
        var width = rank - _fixedCount;
        var values = new double[count];
        var sizes = new double[count];
        var directions = new double[checked(count * width)];
        var direction = new double[rank];
        for (var i = 0; i < count; i++)
        {
            Array.Clear(direction);
            for (var j = 0; j < rank; j++)
            {
                var weight = weights[(i * rank) + j];
                values[i] += weight * Coefficients[j];
                TensorPrimitives.MultiplyAdd(_factor.AsSpan(j * rank, rank), weight, direction, direction);
            }

            // The length with the directions of the fixed totals is the size of the terms that cancel.
            foreach (var value in direction)
                sizes[i] = double.Hypot(sizes[i], value);
            direction.AsSpan(_fixedCount).CopyTo(directions.AsSpan(i * width, width));
        }

        return new TableEstimate(values, directions, sizes);
    }

    /// <summary>Whether this design contains every column of another one that has the same weights.</summary>
    internal bool Contains(WeightedLeastSquares other) => ColumnSpace.Contains(_basis, _roots, other._design, other._columns);
}
