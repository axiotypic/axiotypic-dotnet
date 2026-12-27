// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

// The scaled columns zᵢⱼ = (xᵢⱼ − cⱼ) kⱼ that LogisticSolver works with.
internal abstract class LogisticDesign
{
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
        ReadOnlySpan<double> units, ReadOnlySpan<double> squares, double penaltyRoot, double curvatureRoot)
    {
        // n rows cannot determine more than n slopes, and they determine fewer once some probabilities are close to 0 or 1.
        // The penalty alone determines the other directions. Factors that differ would separate those directions, and each
        // would take iterations of its own. So only the n / 2 columns that vary most get their own factor. The others share
        // the next one. The half comes from trials. If the columns were on different scales, it often took far fewer
        // iterations than n or no sharing. Otherwise the number was about the same or lower.
        var shared = 0.0;
        if (Columns > Rows / 2)
        {
            var spreads = new double[Columns];
            for (var j = 0; j < Columns; j++)
            {
                spreads[j] = Math.Min(Math.Sqrt(squares[j] / Rows) / units[j], double.MaxValue);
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
                // The limit keeps the factor above zero. Otherwise the error bound would leave out this column.
                var spread = Math.Max(Math.Sqrt(squares[j] / Rows), shared * units[j]);
                var size = double.Hypot(Math.Min(curvatureRoot * spread, double.MaxValue), weight);
                Factors[j] = 1 / size;
                Penalties[j] = weight / size * (weight / size);
                BoundFactors[j] = size / weight;
            }
        }
    }
}

internal sealed class DenseLogisticDesign : LogisticDesign
{
    // Row by row.
    private readonly double[] _values;

    internal DenseLogisticDesign(in ReadOnlyTensorSpan<double> features, double penaltyRoot, double curvatureRoot,
        CancellationToken cancellationToken) : base((int)features.Lengths[0], (int)features.Lengths[1])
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
            TensorPrimitives.Min(smallest, row, smallest);
            TensorPrimitives.Max(largest, row, largest);
        }

        var units = new double[Columns];
        for (var j = 0; j < Columns; j++)
        {
            units[j] = Unit(smallest[j], largest[j]);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var sums = new double[Columns];
        for (var i = 0; i < Rows; i++)
        {
            TensorPrimitives.MultiplyAdd(DenseData.ReadRow(features, i, ref buffer), units, sums, sums);
        }

        // Any center gives the same fit, so rounding does no harm here.
        var shifts = sums;
        for (var j = 0; j < Columns; j++)
        {
            Centers[j] = sums[j] / Rows / units[j];
            shifts[j] = -Centers[j] * units[j];
        }

        cancellationToken.ThrowIfCancellationRequested();
        var squares = new double[Columns];
        for (var i = 0; i < Rows; i++)
        {
            var row = _values.AsSpan(i * Columns, Columns);
            TensorPrimitives.MultiplyAdd(DenseData.ReadRow(features, i, ref buffer), units, shifts, row);
            TensorPrimitives.MultiplyAdd(row, row, squares, squares);
        }

        SetFactors(smallest, largest, units, squares, penaltyRoot, curvatureRoot);
        for (var i = 0; i < Rows; i++)
        {
            var row = _values.AsSpan(i * Columns, Columns);
            TensorPrimitives.Multiply(row, Factors, row);
        }

        // From here on, the factors turn a scaled slope into one for the original column.
        TensorPrimitives.Multiply(Factors, units, Factors);
    }

    internal override void Multiply(ReadOnlySpan<double> slopes, Span<double> destination) =>
        Matrix.MultiplyVector(new ReadOnlyTensorSpan<double>(_values, [Rows, Columns]), slopes, destination);

    internal override void MultiplyTransposed(ReadOnlySpan<double> residuals, Span<double> destination) =>
        Matrix.MultiplyVector(new ReadOnlyTensorSpan<double>(_values, [Rows, Columns]), residuals, destination, 1, 0,
            transpose: true);
}

// Most zᵢⱼ are −cⱼkⱼ, for a zero that the features do not store. A product with Z is therefore one with the scaled values
// less a multiple of these offsets, and nothing here fills in a zero.
//
// That subtraction could cost a column digits if its values are far from zero and close together. But a column with a zero
// has a mean of at most √(n − 1) standard deviations, so it loses few. A column with a value in every row can lose many,
// and it has no zeros to fill in. Its values lose their center at the start instead, and its offset is zero.
internal sealed class SparseLogisticDesign : LogisticDesign
{
    private readonly SparseMatrix<double> _values;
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
            var value = source[k] * units[j];
            var deviation = value - _offsets[j];
            squares[j] += deviation * deviation;
            values[k] = counts[j] == Rows ? deviation : value;
        }

        for (var j = 0; j < Columns; j++)
        {
            squares[j] += (Rows - counts[j]) * _offsets[j] * _offsets[j];
        }

        SetFactors(smallest, largest, units, squares, penaltyRoot, curvatureRoot);
        for (var j = 0; j < Columns; j++)
        {
            _offsets[j] = counts[j] == Rows ? 0 : _offsets[j] * Factors[j];
        }

        for (var k = 0; k < values.Length; k++)
        {
            values[k] *= Factors[columns[k]];
        }

        // From here on, the factors turn a scaled slope into one for the original column.
        TensorPrimitives.Multiply(Factors, units, Factors);
        _values = SparseMatrix.FromCompressedRows<double>(Rows, Columns, features.RowOffsets, columns, values);
    }

    internal override void Multiply(ReadOnlySpan<double> slopes, Span<double> destination)
    {
        Matrix.MultiplyVector(_values, slopes, destination);
        TensorPrimitives.Subtract(destination, TensorPrimitives.Dot(_offsets, slopes), destination);
    }

    internal override void MultiplyTransposed(ReadOnlySpan<double> residuals, Span<double> destination)
    {
        Matrix.MultiplyVector(_values, residuals, destination, 1, 0, transpose: true);
        TensorPrimitives.MultiplyAdd(_offsets, -TensorPrimitives.Sum(residuals), destination, destination);
    }
}
