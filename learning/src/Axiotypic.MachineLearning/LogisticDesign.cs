// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

// The scaled columns zᵢⱼ = (xᵢⱼ − cⱼ) kⱼ that LogisticSolver works with.
internal abstract class LogisticDesign
{
    // How many times larger the factor of each column would be if it shared none. Null if no column shares one.
    private double[]? _ownRatios;

    private protected LogisticDesign(int rows, int columns)
    {
        (Rows, Columns) = (rows, columns);
        Centers = new double[columns];
        Factors = new double[columns];
        Penalties = new double[columns];
        BoundFactors = new double[columns];
    }

    internal int Rows { get; }

    internal int Columns { get; }

    // cⱼ, kⱼ, ρⱼ and 1 / √ρⱼ.
    internal double[] Centers { get; }

    internal double[] Factors { get; }

    internal double[] Penalties { get; }

    internal double[] BoundFactors { get; }

    // Writes Zv.
    internal abstract void Multiply(ReadOnlySpan<double> slopes, Span<double> destination);

    // Writes Zᵀr.
    internal abstract void MultiplyTransposed(ReadOnlySpan<double> residuals, Span<double> destination);

    // A power of two that brings the largest magnitude in a column close to 1. No sum or square can then overflow, and a
    // product with it is exact unless the value is negligible in its column.
    private protected static double Unit(double smallest, double largest)
    {
        var magnitude = Math.Max(Math.Abs(smallest), Math.Abs(largest));
        return magnitude == 0 ? 1 : Math.ScaleB(1, Math.Clamp(-Math.ILogB(magnitude), -1023, 1023));
    }

    // Sets kⱼ, ρⱼ and 1 / √ρⱼ. `squares` has the sum of the squared deviations in each column, after multiplying by its unit.
    private protected void SetFactors(ReadOnlySpan<double> smallest, ReadOnlySpan<double> largest,
        ReadOnlySpan<double> units, ReadOnlySpan<double> squares, double penaltyRoot, double curvatureRoot, double total)
    {
        // n rows cannot determine more than n slopes, and they determine fewer once some probabilities are close to 0 or 1.
        // The penalty alone determines the other directions. Factors that differ would separate those directions, and each
        // would take iterations of its own. So only the n / 2 columns that vary most get their own factor. The others share
        // the next one. The half comes from trials. If the columns were on different scales, it often took far fewer
        // iterations than n or no sharing. Otherwise the number was mostly about the same or lower.
        //
        // The exception is n / 2 large columns that are nearly multiples of one another. The rows then determine the slopes
        // of other columns too, and the shared factor is far too small for those. SeparateFactors is for such a fit.
        var shared = 0.0;
        if (Columns > Rows / 2)
        {
            var spreads = new double[Columns];
            for (var j = 0; j < Columns; j++)
            {
                // Rounding can leave a sum above zero for a constant column.
                spreads[j] = smallest[j] < largest[j]
                    ? Math.Min(Math.Sqrt(squares[j] / total) / units[j], double.MaxValue) : 0;
            }

            Array.Sort(spreads);
            shared = spreads[Columns - 1 - Rows / 2];
        }

        for (var j = 0; j < Columns; j++)
        {
            // With a factor of zero, the slope of a constant column stays zero. So does a slope whose penalty is too large
            // for a double. That takes features below about 1e-154, and the slope could not change a probability.
            var weight = penaltyRoot * units[j];
            Penalties[j] = 1;
            if (smallest[j] < largest[j] && double.IsFinite(weight))
            {
                // The limit keeps the scaled values and their squares far above the smallest double. If they rounded to
                // zero, the fit and its error bound would leave out this column.
                var own = Math.Sqrt(squares[j] / total);
                var spread = Math.Max(own, Math.Min(shared * units[j], own * 1e100));
                var size = double.Hypot(curvatureRoot * spread, weight);
                Factors[j] = 1 / size;
                Penalties[j] = weight / size * (weight / size);
                BoundFactors[j] = size / weight;
                if (spread > own)
                {
                    if (_ownRatios is null)
                    {
                        _ownRatios = new double[Columns];
                        Array.Fill(_ownRatios, 1);
                    }

                    _ownRatios[j] = size / double.Hypot(curvatureRoot * own, weight);
                }
            }
        }
    }

    // Gives each column its own factor, and changes the scaled slopes to match. Returns false if no column shares one.
    internal bool SeparateFactors(Span<double> slopes)
    {
        if (_ownRatios is not { } ratios)
        {
            return false;
        }

        _ownRatios = null;
        ScaleColumns(ratios);
        PinnedPrimitives.Divide(slopes, ratios, slopes);
        PinnedPrimitives.Multiply(Factors, ratios, Factors);
        PinnedPrimitives.Divide(BoundFactors, ratios, BoundFactors);
        PinnedPrimitives.Multiply(Penalties, ratios, Penalties);
        PinnedPrimitives.Multiply(Penalties, ratios, Penalties);
        return true;
    }

    // Multiplies each scaled column by its ratio.
    private protected abstract void ScaleColumns(ReadOnlySpan<double> ratios);
}

internal sealed class DenseLogisticDesign : LogisticDesign
{
    // Row by row.
    private readonly double[] _values;

    internal DenseLogisticDesign(in ReadOnlyTensorSpan<double> features, double penaltyRoot, double curvatureRoot,
        CancellationToken cancellationToken, ReadOnlySpan<double> weights = default)
        : base((int)features.Lengths[0], (int)features.Lengths[1])
    {
        if (features.FlattenedLength > Array.MaxLength)
        {
            throw new ArgumentException("The features exceed the maximum array length.", nameof(features));
        }

        _values = new double[Rows * Columns];
        double[]? buffer = null;
        var smallest = new double[Columns];
        var largest = new double[Columns];
        Array.Fill(smallest, double.PositiveInfinity);
        Array.Fill(largest, double.NegativeInfinity);
        for (var i = 0; i < Rows; i++)
        {
            var row = DenseData.ReadRow(features, i, ref buffer);
            PinnedPrimitives.Min(smallest, row, smallest);
            PinnedPrimitives.Max(largest, row, largest);
        }

        var units = new double[Columns];
        for (var j = 0; j < Columns; j++)
        {
            units[j] = Unit(smallest[j], largest[j]);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var total = weights.IsEmpty ? Rows : Stats.SumChecked(weights, SummationCompensation.KahanBabushkaNeumaier);
        var sums = new double[Columns];
        for (var i = 0; i < Rows; i++)
        {
            var row = DenseData.ReadRow(features, i, ref buffer);
            if (weights.IsEmpty)
            {
                PinnedPrimitives.MultiplyAdd(row, units, sums, sums);
            }
            else
            {
                // Apply the units before the weight so that even the largest feature remains in range.
                var scaled = _values.AsSpan(i * Columns, Columns);
                PinnedPrimitives.Multiply(row, units, scaled);
                PinnedPrimitives.MultiplyAdd(scaled, weights[i], sums, sums);
            }
        }

        // Any center gives the same fit, so rounding does no harm here.
        var shifts = sums;
        for (var j = 0; j < Columns; j++)
        {
            Centers[j] = Math.Clamp(sums[j] / total / units[j], smallest[j], largest[j]);
            shifts[j] = -Centers[j] * units[j];
        }

        cancellationToken.ThrowIfCancellationRequested();
        var squares = new double[Columns];
        var scratch = weights.IsEmpty ? [] : new double[Columns];
        for (var i = 0; i < Rows; i++)
        {
            var row = _values.AsSpan(i * Columns, Columns);
            if (weights.IsEmpty)
            {
                PinnedPrimitives.MultiplyAdd(DenseData.ReadRow(features, i, ref buffer), units, shifts, row);
                PinnedPrimitives.MultiplyAdd(row, row, squares, squares);
            }
            else
            {
                PinnedPrimitives.Add(row, shifts, row);
                PinnedPrimitives.Multiply(row, row, scratch);
                PinnedPrimitives.MultiplyAdd(scratch, weights[i], squares, squares);
            }
        }

        SetFactors(smallest, largest, units, squares, penaltyRoot, curvatureRoot, total);
        ScaleColumns(Factors);

        // From here on, the factors turn a scaled slope into one for the original column.
        PinnedPrimitives.Multiply(Factors, units, Factors);
    }

    internal override void Multiply(ReadOnlySpan<double> slopes, Span<double> destination) =>
        Matrix.MultiplyVector(new ReadOnlyTensorSpan<double>(_values, [Rows, Columns]), slopes, destination);

    internal override void MultiplyTransposed(ReadOnlySpan<double> residuals, Span<double> destination) =>
        Matrix.MultiplyVector(new ReadOnlyTensorSpan<double>(_values, [Rows, Columns]), residuals, destination, 1, 0,
            transpose: true);

    private protected override void ScaleColumns(ReadOnlySpan<double> ratios)
    {
        for (var i = 0; i < Rows; i++)
        {
            var row = _values.AsSpan(i * Columns, Columns);
            PinnedPrimitives.Multiply(row, ratios, row);
        }
    }
}

// Most zᵢⱼ are −cⱼkⱼ, for a zero that the features do not store. A product with Z is therefore one with the scaled values
// less a multiple of these offsets, and that fills in no zeros.
//
// The subtraction costs a column digits if its values are far from zero and close together. So if the mean of a column is
// more than two standard deviations from zero, its values lose their center at the start instead, and its offset is zero.
// This fills in the zeros of the column, but it has few. If a share q of the rows has a value, the mean is at most
// √(q / (1 − q)) standard deviations from zero. So more than 4/5 of the rows have a value here, and the matrix grows by less
// than a quarter.
internal sealed class SparseLogisticDesign : LogisticDesign
{
    private SparseMatrix<double> _values;
    private readonly double[] _offsets;

    internal SparseLogisticDesign(SparseMatrix<double> features, double penaltyRoot, double curvatureRoot,
        CancellationToken cancellationToken) : base(features.RowCount, features.ColumnCount)
    {
        var columns = features.ColumnIndices;
        var source = features.Values;
        var counts = new int[Columns];
        var smallest = new double[Columns];
        var largest = new double[Columns];
        Array.Fill(smallest, double.PositiveInfinity);
        Array.Fill(largest, double.NegativeInfinity);
        for (var k = 0; k < source.Length; k++)
        {
            var j = columns[k];
            counts[j]++;
            smallest[j] = Math.Min(smallest[j], source[k]);
            largest[j] = Math.Max(largest[j], source[k]);
        }

        var units = new double[Columns];
        for (var j = 0; j < Columns; j++)
        {
            if (counts[j] < Rows)
            {
                (smallest[j], largest[j]) = (Math.Min(smallest[j], 0), Math.Max(largest[j], 0));
            }

            units[j] = Unit(smallest[j], largest[j]);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var sums = new double[Columns];
        for (var k = 0; k < source.Length; k++)
        {
            sums[columns[k]] += source[k] * units[columns[k]];
        }

        // Any center gives the same fit, so rounding does no harm here.
        _offsets = sums;
        for (var j = 0; j < Columns; j++)
        {
            Centers[j] = sums[j] / Rows / units[j];
            _offsets[j] = Centers[j] * units[j];
        }

        cancellationToken.ThrowIfCancellationRequested();
        var values = new double[source.Length];
        var squares = new double[Columns];
        for (var k = 0; k < values.Length; k++)
        {
            var j = columns[k];
            values[k] = source[k] * units[j];
            var deviation = values[k] - _offsets[j];
            squares[j] += deviation * deviation;
        }

        for (var j = 0; j < Columns; j++)
        {
            squares[j] += (Rows - counts[j]) * _offsets[j] * _offsets[j];
        }

        SetFactors(smallest, largest, units, squares, penaltyRoot, curvatureRoot, Rows);

        // What the values of each column lose at the start, and the columns that get zeros filled in.
        var shifts = new double[Columns];
        var filled = new List<int>();
        var length = source.Length;
        for (var j = 0; j < Columns; j++)
        {
            var zeros = Rows - counts[j];
            if (zeros == 0)
            {
                (shifts[j], _offsets[j]) = (_offsets[j], 0);
            }
            else if (Math.Abs(_offsets[j]) > 2 * Math.Sqrt(squares[j] / Rows) && zeros <= Array.MaxLength - length)
            {
                (shifts[j], _offsets[j]) = (_offsets[j], 0);
                filled.Add(j);
                length += zeros;
            }
        }

        for (var k = 0; k < values.Length; k++)
        {
            values[k] = (values[k] - shifts[columns[k]]) * Factors[columns[k]];
        }

        PinnedPrimitives.Multiply(_offsets, Factors, _offsets);
        PinnedPrimitives.Multiply(shifts, Factors, shifts);
        _values = filled.Count == 0
            ? SparseMatrix.FromCompressedRows<double>(Rows, Columns, features.RowOffsets, columns, values)
            : Fill(features, values, filled, shifts, length);

        // From here on, the factors turn a scaled slope into one for the original column.
        PinnedPrimitives.Multiply(Factors, units, Factors);
    }

    // The values in the pattern of the features, with an entry in every row of the filled columns. Those are in order.
    private static SparseMatrix<double> Fill(SparseMatrix<double> features, ReadOnlySpan<double> values, List<int> filled,
        ReadOnlySpan<double> shifts, int length)
    {
        var offsets = new int[features.RowCount + 1];
        var columns = new int[length];
        var result = new double[length];
        var next = 0;
        for (var i = 0; i < features.RowCount; i++)
        {
            var row = features.RowColumns(i);
            var stored = values.Slice(features.RowOffsets[i], row.Length);
            var k = 0;
            foreach (var j in filled)
            {
                for (; k < row.Length && row[k] < j; k++)
                {
                    (columns[next], result[next++]) = (row[k], stored[k]);
                }

                if (k == row.Length || row[k] > j)
                {
                    (columns[next], result[next++]) = (j, -shifts[j]);
                }
            }

            row[k..].CopyTo(columns.AsSpan(next));
            stored[k..].CopyTo(result.AsSpan(next));
            next += row.Length - k;
            offsets[i + 1] = next;
        }

        return SparseMatrix.FromCompressedRows<double>(features.RowCount, features.ColumnCount, offsets, columns, result);
    }

    internal override void Multiply(ReadOnlySpan<double> slopes, Span<double> destination)
    {
        Matrix.MultiplyVector(_values, slopes, destination);
        PinnedPrimitives.Subtract(destination, PinnedPrimitives.Dot(_offsets, slopes), destination);
    }

    internal override void MultiplyTransposed(ReadOnlySpan<double> residuals, Span<double> destination)
    {
        Matrix.MultiplyVector(_values, residuals, destination, 1, 0, transpose: true);
        PinnedPrimitives.MultiplyAdd(_offsets, -PinnedPrimitives.Sum(residuals), destination, destination);
    }

    private protected override void ScaleColumns(ReadOnlySpan<double> ratios)
    {
        _values = _values.ScaleColumns(ratios);
        PinnedPrimitives.Multiply(_offsets, ratios, _offsets);
    }
}
