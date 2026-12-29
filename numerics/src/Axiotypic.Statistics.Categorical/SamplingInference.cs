// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Large-sample covariance for a table fit, in which each total that the sampling plan fixes has no variance.</summary>
/// <remarks>
/// <para>
/// <see cref="TableFit.Poisson"/> treats every total as random. This type removes the part of its covariance that comes
/// from the fixed totals. With a Poisson plan there is nothing to remove. The difference between two log means in the same
/// fixed profile keeps its Poisson variance.
/// </para>
/// <para>
/// A plan fixes one joint margin, and no other margin. If the design fixes margins that overlap, such as both the row
/// totals and the column totals of a table, the counts have a different distribution, and this covariance does not apply.
/// </para>
/// <para>
/// <see href="https://doi.org/10.1111/j.2517-6161.1996.tb02079.x">Lang (1996)</see> compares the large-sample distributions
/// of multinomial and Poisson log-linear models.
/// </para>
/// </remarks>
public sealed class SamplingInference
{
    // The most of a fixed direction that can lie outside the fitted columns, as a share of its squared length. Rounding
    // leaves about 1e-15 for each column.
    private const double LargestShareOutside = 1e-10;

    // One row for each active cell and one column for each parameter. The columns are orthonormal. They span the fitted
    // columns times the root means, without the directions of the fixed totals. For rows u and v of cells with means a and b,
    // the covariance is u·v √(ab) for the counts and u·v / √(ab) for their logs. Subtracting ab/N from the Poisson covariance
    // instead would lose most of the digits in a cell that holds nearly all of a large total.
    private readonly double[] _basis;
    private readonly double[] _roots;

    private SamplingInference(TableFit fit, double[] basis, double[] roots) => (Fit, _basis, _roots) = (fit, basis, roots);

    /// <summary>Gets the fit, with its likelihood, parameter count and residual degrees of freedom.</summary>
    public TableFit Fit { get; }

    /// <summary>Finds the directions in which the fitted means can vary under the sampling plan of a fit.</summary>
    /// <remarks>It needs less working storage than the fit did.</remarks>
    /// <exception cref="InvalidOperationException">
    /// The fitted columns do not contain the fixed totals, so the fit does not describe its sampling plan.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static SamplingInference From(TableFit fit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fit);
        cancellationToken.ThrowIfCancellationRequested();
        var design = fit.Basis.Matrix;
        var means = fit.Poisson.FittedValues;
        var rank = design.ColumnCount;
        var roots = new double[design.RowCount];
        var weighted = new double[checked(roots.Length * rank)];
        for (var row = 0; row < roots.Length; row++)
        {
            roots[row] = Math.Sqrt(means[row]);
            TensorPrimitives.Multiply(design.RowSpan(row), roots[row], weighted.AsSpan(row * rank, rank));
        }

        var columns = QrFactorization.Create(new ReadOnlyTensorSpan<double>(weighted, [roots.Length, rank])).GetQ();
        cancellationToken.ThrowIfCancellationRequested();
        var totals = FindFixedDirections(fit.Spec.Sample, columns, roots, out var count);
        if (count == 0)
        {
            for (var row = 0; row < roots.Length; row++)
                columns.RowSpan(row).CopyTo(weighted.AsSpan(row * rank));

            return new SamplingInference(fit, weighted, roots);
        }

        // Rotate the columns so that the first ones span the fixed totals. Keep the others.
        var rotation = QrFactorization.Create(new ReadOnlyTensorSpan<double>(totals, [rank, count]));
        var width = rank - count;
        var basis = new double[roots.Length * width];
        for (var row = 0; row < roots.Length; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = columns.RowSpan(row);
            rotation.ApplyQ(values, values, transpose: true);
            values[count..].CopyTo(basis.AsSpan(row * width, width));
        }

        return new SamplingInference(fit, basis, roots);
    }

    /// <summary>Gets the covariance of the fitted means of some cells, in the order in which they are given.</summary>
    /// <param name="cells">Positions in the full table, with the last axis varying fastest. A position can repeat.</param>
    /// <param name="scale">The scale of the means.</param>
    /// <returns>A new matrix with one row and one column for each position.</returns>
    /// <remarks>
    /// This is the covariance of the estimates and not of the observed counts. A cell that is impossible, or whose fixed total
    /// is zero, has a fitted count of exactly zero, so its variance is zero. It has no log mean.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A position is outside the table, or the scale is not defined.</exception>
    /// <exception cref="ArgumentException">The scale is <see cref="MeanScale.Log"/> and a cell has a fitted count of zero.</exception>
    public NumericMatrix<double> ExpectedCovariance(ReadOnlySpan<int> cells, MeanScale scale = MeanScale.Count)
    {
        if (!Enum.IsDefined(scale))
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "Expected a defined scale.");

        var rows = Fit.Basis.Design.CellToRow;
        foreach (var cell in cells)
        {
            if ((uint)cell >= (uint)rows.Length)
                throw new ArgumentOutOfRangeException(nameof(cells), cell, $"Expected a position from 0 to {rows.Length - 1}.");
            if (scale == MeanScale.Log && rows[cell] < 0)
                throw new ArgumentException($"Cell {cell} has a fitted count of zero, so it has no log mean.", nameof(cells));
        }

        var result = new NumericMatrix<double>(cells.Length, cells.Length);
        for (var i = 0; i < cells.Length; i++)
        {
            var first = rows[cells[i]];
            if (first < 0)
                continue;

            for (var j = 0; j <= i; j++)
            {
                var second = rows[cells[j]];
                if (second < 0)
                    continue;

                var value = TensorPrimitives.Dot(Directions(first), Directions(second));
                var size = _roots[first] * _roots[second];
                result[i, j] = result[j, i] = scale == MeanScale.Count ? value * size : value / size;
            }
        }

        return result;
    }

    private ReadOnlySpan<double> Directions(int row)
    {
        var width = _basis.Length / _roots.Length;
        return _basis.AsSpan(row * width, width);
    }

    // Writes the unit vector of each positive fixed total in the coordinates of the orthonormal columns, one in each column.
    internal static double[] FindFixedDirections(TableSample sample, NumericMatrix<double> columns, double[] roots,
        out int count)
    {
        var cells = sample.ActiveCells;
        var positions = new int[sample.FixedTotals.Length];
        count = 0;
        for (var i = 0; i < positions.Length; i++)
            positions[i] = sample.FixedTotals[i] > 0 ? count++ : -1;

        if (count == 0)
            return [];

        // The fitted sums differ slightly from the fixed totals if the fit stopped early. Use the lengths that the rows have.
        var lengths = new double[count];
        for (var row = 0; row < roots.Length; row++)
        {
            ref var length = ref lengths[positions[sample.StratumByCell[cells[row]]]];
            length = double.Hypot(length, roots[row]);
        }

        var rank = columns.ColumnCount;
        var directions = new double[checked(rank * count)];
        for (var row = 0; row < roots.Length; row++)
        {
            var k = positions[sample.StratumByCell[cells[row]]];
            var values = columns.RowSpan(row);
            for (var j = 0; j < rank; j++)
                directions[(j * count) + k] += values[j] * roots[row] / lengths[k];
        }

        for (var k = 0; k < count; k++)
        {
            var inside = 0.0;
            for (var j = 0; j < rank; j++)
                inside += directions[(j * count) + k] * directions[(j * count) + k];
            if (!(inside >= 1 - LargestShareOutside))
                throw new InvalidOperationException("The fitted columns do not contain the fixed totals.");
        }

        return directions;
    }
}
