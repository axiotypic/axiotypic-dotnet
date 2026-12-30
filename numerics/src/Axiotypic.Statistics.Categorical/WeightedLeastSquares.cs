// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Least squares with a known weight for each row, on independent columns of a design.</summary>
/// <remarks>
/// <para>
/// A column such as a time stamp nearly repeats an intercept, and a large count gives a small error in a fitted value many
/// standard errors. With 16 digits, rounding could then change a conclusion. So this type takes every number that it is given
/// as exact and keeps about 32 digits until the end.
/// </para>
/// <para>
/// It makes the weighted columns orthonormal by the method of Gram and Schmidt. A second pass removes what rounding in the
/// first one leaves, which is enough unless a column is dependent. See
/// <see href="https://doi.org/10.1007/s00211-005-0615-4">Giraud et al. (2005)</see>.
/// </para>
/// </remarks>
internal sealed class WeightedLeastSquares
{
    // Rounding hides a column if the others leave less than this share of it.
    private const double SmallestPart = 1e-24;

    // A standard error is rounding below this share of the one that the estimate would have without the fixed totals.
    private const double Rounding = 1e-20;

    // How far the fitted values of a smaller model can lie outside a larger one that contains it, in standard errors.
    private const double LargestDistanceOutside = 1e-6;

    private readonly double[] _weights;
    private readonly DoubleDouble[] _roots;

    // The columns times the root weights, divided by these powers of two, are the orthonormal columns times an upper triangle.
    private readonly int[] _exponents;
    private readonly DoubleDoubleColumns _basis;
    private readonly DoubleDouble[] _upper;

    // The response in the coordinates of the orthonormal columns.
    private readonly DoubleDouble[] _coordinates;

    // The position of the fixed total of each row, or null if there is none.
    private readonly int[]? _groups;

    private WeightedLeastSquares(double[] weights, int rank, TableSample? sample)
    {
        _weights = weights;
        _roots = Array.ConvertAll(weights, weight => DoubleDouble.Sqrt(weight));
        _exponents = new int[rank];
        _basis = new DoubleDoubleColumns(weights.Length, rank);
        _upper = new DoubleDouble[rank * rank];
        _coordinates = new DoubleDouble[rank];
        (Residuals, FittedValues) = (new double[weights.Length], new double[weights.Length]);
        if (sample is not null && !sample.FixedTotals.IsEmpty)
        {
            _groups = new int[weights.Length];
            for (var row = 0; row < weights.Length; row++)
                _groups[row] = sample.StratumByCell[sample.ActiveCells[row]];
        }
    }

    /// <summary>Gets the response less its fitted value, times the root of its weight.</summary>
    internal double[] Residuals { get; }

    /// <summary>Gets the fitted value of each row, with any offset.</summary>
    internal double[] FittedValues { get; }

    /// <summary>Solves the equations, or returns null if the weights leave the columns dependent apart from rounding.</summary>
    /// <param name="design">The design.</param>
    /// <param name="columns">The positions of its independent columns. With none of them, every fitted value is the offset.
    /// </param>
    /// <param name="rows">The response, offset and weight of each row.</param>
    /// <param name="sample">The table whose cells are the rows, or null if no total is fixed. The columns must contain every
    /// fixed total.</param>
    /// <param name="cancellationToken">A token that can stop the calculation.</param>
    internal static WeightedLeastSquares? Create(DesignMatrix design, int[] columns, WlsRows rows, TableSample? sample,
        CancellationToken cancellationToken)
    {
        var result = new WeightedLeastSquares(rows.Weights, columns.Length, sample);
        for (var j = 0; j < columns.Length; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!result.TryAdd(design, columns[j], j))
                return null;
        }

        result.Solve(rows.Response, rows.Offset);
        return result;
    }

    /// <summary>Estimates linear functions of the coefficients, with one weight for each independent column.</summary>
    internal TableEstimate Estimate(ReadOnlySpan<double> weights, int count)
    {
        var rank = _exponents.Length;
        var values = new double[count];
        var sizes = new double[count];
        var totals = _groups is null ? null : new FixedTotals([.. _weights], _groups);
        var width = totals?.Width ?? rank;
        var directions = new double[checked(count * width)];
        var direction = new DoubleDouble[rank];
        for (var i = 0; i < count; i++)
        {
            // The estimate is c'b, where the triangular factor times b is the response. So solve for c with its transpose.
            DoubleDouble value = 0;
            for (var j = 0; j < rank; j++)
            {
                DoubleDouble rest = Math.ScaleB(weights[(i * rank) + j], -_exponents[j]);
                for (var k = 0; k < j; k++)
                    rest -= _upper[(k * rank) + j] * direction[k];
                direction[j] = rest / _upper[(j * rank) + j];
                value += direction[j] * _coordinates[j];
                sizes[i] = double.Hypot(sizes[i], direction[j].High);
            }

            values[i] = value.High;
            var target = directions.AsSpan(i * width, width);
            if (totals is null)
            {
                for (var j = 0; j < rank; j++)
                    target[j] = direction[j].High;
            }
            else
            {
                totals.Write(FindSlopes(direction), target);
            }
        }

        return new TableEstimate(values, directions, sizes, Rounding);
    }

    /// <summary>Whether this model contains another one that has the same weights.</summary>
    /// <remarks>
    /// The columns of the other model are not the ones to check. If one of them nearly repeats the others, the part that it adds
    /// is small next to its length. The basis gives each direction the same length. A part outside that is small in every
    /// direction can still be many standard errors of a large response, so this also checks the fitted values of the other model.
    /// </remarks>
    internal bool Contains(WeightedLeastSquares other)
    {
        var vector = new DoubleDoubleColumns(_roots.Length, 1);
        var parts = new DoubleDouble[_exponents.Length];
        for (var j = 0; j < other._exponents.Length; j++)
        {
            other._basis.CopyTo(vector, j);
            Remove(vector, 0, parts);
            if (!(Length(vector, 0).High <= ColumnSpace.LargestPartOutside))
                return false;
        }

        var fitted = other.Combine(other._coordinates);
        Remove(fitted, 0, parts);
        return Length(fitted, 0).High <= LargestDistanceOutside;
    }

    // Adds an orthonormal column for one more column of the design. Returns false if the others leave only rounding of it.
    private bool TryAdd(DesignMatrix design, int column, int j)
    {
        var largest = 0.0;
        for (var row = 0; row < _roots.Length; row++)
            largest = Math.Max(largest, Math.Abs(design[row, column]));

        // The units of a column must not matter. Dividing by a power of two is exact.
        var first = Math.ILogB(largest);
        var weighted = new DoubleDouble[_roots.Length];
        largest = 0;
        for (var row = 0; row < weighted.Length; row++)
        {
            weighted[row] = _roots[row] * Math.ScaleB(design[row, column], -first);
            largest = Math.Max(largest, Math.Abs(weighted[row].High));
        }

        var second = Math.ILogB(largest);
        for (var row = 0; row < weighted.Length; row++)
            _basis[row, j] = weighted[row].Scale(-second);
        _exponents[j] = first + second;

        var length = Length(_basis, j).High;
        var parts = new DoubleDouble[j];
        Remove(_basis, j, parts);
        for (var k = 0; k < j; k++)
            _upper[(k * _exponents.Length) + j] = parts[k];
        var left = _upper[(j * _exponents.Length) + j] = Length(_basis, j);
        if (!(left.High > SmallestPart * length))
            return false;

        for (var row = 0; row < weighted.Length; row++)
            _basis[row, j] /= left;
        return true;
    }

    private void Solve(double[] response, double[] offset)
    {
        var target = new DoubleDoubleColumns(_roots.Length, 1);
        for (var row = 0; row < _roots.Length; row++)
            target[row, 0] = _roots[row] * ((DoubleDouble)response[row] - offset[row]);
        Remove(target, 0, _coordinates);
        for (var row = 0; row < _roots.Length; row++)
        {
            Residuals[row] = target[row, 0].High;
            FittedValues[row] = (response[row] - (target[row, 0] / _roots[row])).High;
        }
    }

    // Takes the part inside the first orthonormal columns out of a vector, and gives its coordinates.
    private void Remove(DoubleDoubleColumns vectors, int column, DoubleDouble[] coordinates)
    {
        Array.Clear(coordinates);
        for (var pass = 0; pass < 2; pass++)
        {
            for (var k = 0; k < coordinates.Length; k++)
            {
                var part = DoubleDoubleColumns.Dot(_basis, k, vectors, column);
                coordinates[k] += part;
                vectors.SubtractMultiple(column, part, _basis, k);
            }
        }
    }

    // Gets the change in an estimate for one more observation in each row.
    private DoubleDouble[] FindSlopes(DoubleDouble[] direction)
    {
        var sum = Combine(direction);
        var slopes = new DoubleDouble[_roots.Length];
        for (var row = 0; row < slopes.Length; row++)
            slopes[row] = sum[row, 0] / _roots[row];
        return slopes;
    }

    // Gets the vector that has the given coordinates.
    private DoubleDoubleColumns Combine(DoubleDouble[] coordinates)
    {
        var sum = new DoubleDoubleColumns(_roots.Length, 1);
        for (var j = 0; j < coordinates.Length; j++)
            sum.SubtractMultiple(0, -coordinates[j], _basis, j);
        return sum;
    }

    private static DoubleDouble Length(DoubleDoubleColumns vectors, int column) =>
        DoubleDouble.Sqrt(DoubleDoubleColumns.Dot(vectors, column, vectors, column));
}
