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
    // The part of a basis vector outside a larger model that rounding explains, for one unit of the ratio between the longest
    // singular values and that of the vector, and the most to allow. See Contains.
    private const double RoundingOutside = 1e-14;
    private const double MostOutside = 1e-3;

    // The columns were measured from these origins, divided by powers of two and multiplied by the root weights.
    private readonly ColumnOrigins _origins;
    private readonly double[] _coefficients;

    // Orthonormal columns that span the result, with its singular values.
    private readonly NumericMatrix<double> _basis;
    private readonly double[] _lengths;

    // One row for each coefficient. The products of the rows are the covariance of the coefficients. The first columns are the
    // directions of the fixed totals, which have no variance.
    private readonly double[] _factor;
    private readonly int _fixedCount;

    private WeightedLeastSquares(DesignMatrix design, int[] columns, double[] roots, double[] response, ColumnOrigins origins,
        double[] scales, SvdFactorization? factors, TableSample? sample)
    {
        var (rows, rank) = (roots.Length, columns.Length);
        (Roots, _origins) = (roots, origins);
        Predictor = new double[rows];
        _factor = new double[rank * rank];
        if (factors is null)
        {
            (_coefficients, _lengths, _basis) = ([], [], new NumericMatrix<double>(rows, 0));
            return;
        }

        var target = new double[rows];
        TensorPrimitives.Multiply(response, roots, target);
        _coefficients = factors.Solve(target);
        TensorPrimitives.Divide(_coefficients, scales, _coefficients);
        for (var row = 0; row < rows; row++)
        {
            for (var j = 0; j < rank; j++)
                Predictor[row] += origins.Subtract(j, design[row, columns[j]]) * _coefficients[j];
        }

        // The scaled columns are U S Vᵀ, so the coefficients of the scaled columns have the covariance V S⁻² Vᵀ.
        _basis = factors.GetU();
        _lengths = factors.SingularValues.ToArray();
        var right = factors.GetVT();
        for (var j = 0; j < rank; j++)
        {
            for (var k = 0; k < rank; k++)
                _factor[(j * rank) + k] = right[k, j] / _lengths[k] / scales[j];
        }

        if (sample is null)
            return;

        var totals = SamplingInference.FindFixedDirections(sample, _basis, roots, out _fixedCount);
        if (_fixedCount == 0)
            return;

        var rotation = QrFactorization.Create(new ReadOnlyTensorSpan<double>(totals, [rank, _fixedCount]));
        for (var j = 0; j < rank; j++)
        {
            var row = _factor.AsSpan(j * rank, rank);
            rotation.ApplyQ(row, row, transpose: true);
        }
    }

    /// <summary>Gets the fitted value of each row, less any offset.</summary>
    internal double[] Predictor { get; }

    /// <summary>Gets the root of each weight.</summary>
    internal double[] Roots { get; }

    /// <summary>Solves the equations, or returns null if the weights leave the columns dependent apart from rounding.</summary>
    /// <param name="design">The design.</param>
    /// <param name="columns">The positions of its independent columns. With none of them, every fitted value is zero.</param>
    /// <param name="response">One value for each row, less any offset.</param>
    /// <param name="weights">One positive weight for each row, the reciprocal of its variance.</param>
    /// <param name="sample">The table whose cells are the rows, or null if no total is fixed. The columns must contain every
    /// fixed total.</param>
    /// <param name="cancellationToken">A token that can stop the calculation.</param>
    internal static WeightedLeastSquares? Create(DesignMatrix design, int[] columns, double[] response, double[] weights,
        TableSample? sample, CancellationToken cancellationToken)
    {
        var (rows, rank) = (response.Length, columns.Length);
        var roots = new double[rows];
        TensorPrimitives.Sqrt(weights, roots);
        var origins = ColumnOrigins.Find(design, columns);
        if (rank == 0)
            return new WeightedLeastSquares(design, columns, roots, response, origins, [], null, sample);

        var weighted = new double[checked(rows * rank)];
        var scales = new double[rank];
        for (var j = 0; j < rank; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var row = 0; row < rows; row++)
            {
                weighted[(row * rank) + j] = roots[row] * origins.Subtract(j, design[row, columns[j]]);
                scales[j] = Math.Max(scales[j], Math.Abs(weighted[(row * rank) + j]));
            }

            // The units of a column must not affect the rank. Dividing by a power of two is exact.
            scales[j] = scales[j] > 0 ? Math.ScaleB(1, Math.ILogB(scales[j])) : 1;
            for (var row = 0; row < rows; row++)
                weighted[(row * rank) + j] /= scales[j];
        }

        var factors = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(weighted, [rows, rank]));
        cancellationToken.ThrowIfCancellationRequested();
        return factors.Rank < rank ? null
            : new WeightedLeastSquares(design, columns, roots, response, origins, scales, factors, sample);
    }

    /// <summary>Estimates linear functions of the coefficients, with one weight for each independent column.</summary>
    internal TableEstimate Estimate(ReadOnlySpan<double> weights, int count)
    {
        var rank = _coefficients.Length;
        var width = rank - _fixedCount;
        var values = new double[count];
        var sizes = new double[count];
        var directions = new double[checked(count * width)];
        var direction = new double[rank];
        var moved = new double[rank];
        for (var i = 0; i < count; i++)
        {
            Array.Clear(direction);
            _origins.Move(weights.Slice(i * rank, rank), moved);
            for (var j = 0; j < rank; j++)
            {
                values[i] += moved[j] * _coefficients[j];
                TensorPrimitives.MultiplyAdd(_factor.AsSpan(j * rank, rank), moved[j], direction, direction);
            }

            // The length with the directions of the fixed totals is the size of the terms that cancel.
            foreach (var value in direction)
                sizes[i] = double.Hypot(sizes[i], value);
            direction.AsSpan(_fixedCount).CopyTo(directions.AsSpan(i * width, width));
        }

        return new TableEstimate(values, directions, sizes);
    }

    /// <summary>Whether this model contains another one that has the same weights.</summary>
    /// <remarks>
    /// The columns of the other model are not the ones to check. If one of them nearly repeats the others, the part that it adds
    /// is small next to its length. The basis gives each direction the same length. Rounding moves a direction of the basis more
    /// if its singular value is small, so the limit allows for that.
    /// </remarks>
    internal bool Contains(WeightedLeastSquares other)
    {
        var vector = new double[Roots.Length];
        for (var j = 0; j < other._lengths.Length; j++)
        {
            for (var row = 0; row < vector.Length; row++)
                vector[row] = other._basis[row, j];
            var ratio = (_lengths[0] + other._lengths[0]) / other._lengths[j];
            var limit = Math.Clamp(RoundingOutside * ratio, ColumnSpace.LargestPartOutside, MostOutside);
            if (!(ColumnSpace.PartOutside(_basis, vector) <= limit))
                return false;
        }

        return true;
    }
}
