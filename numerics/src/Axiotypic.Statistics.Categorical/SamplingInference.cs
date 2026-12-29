// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using LinearFunction = Axiotypic.Statistics.Modeling.Contrast;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Large-sample inference for a table fit, in which each total that the sampling plan fixes has no variance.</summary>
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

    // The same directions for the fitted coefficients, with one row for each. Its rows have the coefficient covariance as
    // their products.
    private readonly double[] _coefficients;

    private SamplingInference(TableFit fit, double[] basis, double[] roots, double[] coefficients) =>
        (Fit, _basis, _roots, _coefficients) = (fit, basis, roots, coefficients);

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

        var factorization = QrFactorization.Create(new ReadOnlyTensorSpan<double>(weighted, [roots.Length, rank]));
        var columns = factorization.GetQ();
        cancellationToken.ThrowIfCancellationRequested();

        // Rotate the columns so that the first ones span the fixed totals. Keep the others.
        var totals = FindFixedDirections(fit.Spec.Sample, columns, roots, out var count);
        var rotation = count == 0 ? null : QrFactorization.Create(new ReadOnlyTensorSpan<double>(totals, [rank, count]));
        var width = rank - count;
        var basis = new double[roots.Length * width];
        for (var row = 0; row < roots.Length; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Rotate(columns.RowSpan(row), basis.AsSpan(row * width, width));
        }

        // The weighted design is Q R, so the coefficients that give the kept columns are R⁻¹ times the same rotation.
        var coefficients = new double[rank * width];
        if (width > 0)
        {
            var unit = new double[rank];
            for (var row = 0; row < rank; row++)
            {
                Array.Clear(unit);
                unit[row] = 1;
                Rotate(unit, coefficients.AsSpan(row * width, width));
            }

            var solution = new TensorSpan<double>(coefficients, [rank, width]);
            Triangular.SolveMany(factorization.GetR().AsReadOnlyTensorSpan(), solution, solution, Triangle.Upper);
        }

        return new SamplingInference(fit, basis, roots, coefficients);

        void Rotate(Span<double> values, Span<double> kept)
        {
            rotation?.ApplyQ(values, values, transpose: true);
            values[count..].CopyTo(kept);
        }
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
        CheckCells(cells, scale);
        var rows = Fit.Basis.Design.CellToRow;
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

    /// <summary>Estimates linear functions of the coefficients, such as one coefficient or the difference between two.</summary>
    /// <param name="contrast">A contrast on the schema of <see cref="TableBasis.ColumnRank"/>, which has every column of the
    /// design.</param>
    /// <remarks>
    /// The values do not include an offset. A coefficient depends on the coding. If a column repeats others, some coefficients
    /// have no unique value, and this method refuses them. <see cref="Contrast"/> states a question in terms of cells and
    /// avoids both.
    /// </remarks>
    /// <exception cref="ArgumentException">The contrast has another schema, or the table cannot determine one of its rows.
    /// </exception>
    /// <exception cref="OverflowException">An estimate or a variance is outside the range of a double.</exception>
    public TableEstimate Estimate(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        var decision = Fit.Basis.ColumnRank;

        // An estimable function has the same value for every solution. Take the one in which the repeated columns are zero.
        var candidates = Fit.Basis.BasisToCandidate;
        var reduced = new Contrast[contrast.RowCount];
        var weights = new double[candidates.Length];
        var width = _coefficients.Length / weights.Length;
        var directions = new double[checked(reduced.Length * width)];
        for (var i = 0; i < reduced.Length; i++)
        {
            if (!decision.IsEstimable(contrast, i))
                throw new ArgumentException($"The table cannot determine row {i} of the contrast.", nameof(contrast));

            var row = directions.AsSpan(i * width, width);
            for (var j = 0; j < weights.Length; j++)
            {
                weights[j] = contrast.RowSpan(i)[candidates[j]];
                TensorPrimitives.MultiplyAdd(_coefficients.AsSpan(j * width, width), weights[j], row, row);
            }

            reduced[i] = LinearFunction.Linear(Fit.Poisson.Schema, weights);
        }

        // The Poisson standard error includes the directions of the fixed totals, so it is the size of the terms that cancel.
        var poisson = Fit.Poisson.Estimate(LinearFunction.Stack(reduced));
        var sizes = new double[reduced.Length];
        for (var i = 0; i < sizes.Length; i++)
            sizes[i] = poisson[i].StandardError;

        return new TableEstimate(poisson.Values.ToArray(), directions, sizes);
    }

    /// <summary>Estimates weighted sums of the logs of fitted counts, such as a log odds ratio.</summary>
    /// <param name="cells">Positions in the full table, with the last axis varying fastest.</param>
    /// <param name="weights">One weight for each position. For more than one sum, give all the weights of the first sum, then
    /// all the weights of the second, and so on.</param>
    /// <remarks>
    /// The logs include any offset. If the weights add to zero within each fixed profile, the variance is the same as if the
    /// totals could vary.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A position is outside the table.</exception>
    /// <exception cref="ArgumentException">
    /// There are no positions, a cell has a fitted count of zero, or the weights are not finite or have the wrong length.
    /// </exception>
    /// <exception cref="OverflowException">An estimate or a variance is outside the range of a double.</exception>
    public TableEstimate Contrast(ReadOnlySpan<int> cells, ReadOnlySpan<double> weights)
    {
        CheckCells(cells, MeanScale.Log);
        if (cells.IsEmpty)
            throw new ArgumentException("Expected at least one position.", nameof(cells));
        if (weights.IsEmpty || weights.Length % cells.Length != 0)
            throw new ArgumentException($"Expected {cells.Length} weights for each sum.", nameof(weights));
        CheckFinite(weights, nameof(weights));

        var means = Fit.FittedCounts;
        var values = new double[weights.Length / cells.Length];
        for (var i = 0; i < weights.Length; i++)
            values[i / cells.Length] += weights[i] * Math.Log(means[cells[i % cells.Length]]);

        return Combine(cells, values, weights, MeanScale.Log);
    }

    /// <summary>Gives the covariance of smooth functions of the fitted means, from their values and their derivatives.</summary>
    /// <param name="cells">Positions in the full table, with the last axis varying fastest.</param>
    /// <param name="values">The value of each function at the fitted means.</param>
    /// <param name="derivatives">The derivative of the first function by the mean of each position, then those of the second
    /// function, and so on. Take them at the fitted means.</param>
    /// <param name="scale">The scale of the means by which the derivatives were taken.</param>
    /// <remarks>
    /// This is the delta method. It treats each function as a straight line near the fitted means, so it can be poor for a
    /// strongly curved function or for small counts. An interval can extend outside the range of a function, such as below
    /// zero for a probability. The caller supplies the values and the derivatives, and this method cannot check that they
    /// belong together. The derivative by a cell with a fitted count of zero has no effect.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A position is outside the table, or the scale is not defined.</exception>
    /// <exception cref="ArgumentException">
    /// There are no positions or values, a number is not finite, the number of derivatives is wrong, or the scale is
    /// <see cref="MeanScale.Log"/> and a cell has a fitted count of zero.
    /// </exception>
    /// <exception cref="OverflowException">A variance is outside the range of a double.</exception>
    public TableEstimate Delta(ReadOnlySpan<int> cells, ReadOnlySpan<double> values, ReadOnlySpan<double> derivatives,
        MeanScale scale = MeanScale.Count)
    {
        CheckCells(cells, scale);
        if (cells.IsEmpty)
            throw new ArgumentException("Expected at least one position.", nameof(cells));
        if (values.IsEmpty)
            throw new ArgumentException("Expected at least one value.", nameof(values));
        if (derivatives.Length != (long)values.Length * cells.Length)
            throw new ArgumentException($"Expected {cells.Length} derivatives for each value.", nameof(derivatives));
        CheckFinite(values, nameof(values));
        CheckFinite(derivatives, nameof(derivatives));
        return Combine(cells, values.ToArray(), derivatives, scale);
    }

    private TableEstimate Combine(ReadOnlySpan<int> cells, double[] values, ReadOnlySpan<double> weights, MeanScale scale)
    {
        var rows = Fit.Basis.Design.CellToRow;
        var width = _basis.Length / _roots.Length;
        var directions = new double[checked(values.Length * width)];
        var sizes = new double[values.Length];
        for (var i = 0; i < weights.Length; i++)
        {
            var row = rows[cells[i % cells.Length]];
            if (row < 0)
                continue;

            // The size is the standard error for independent cells. No direction can be longer.
            var weight = scale == MeanScale.Count ? weights[i] * _roots[row] : weights[i] / _roots[row];
            var function = i / cells.Length;
            sizes[function] = double.Hypot(sizes[function], weight);
            var target = directions.AsSpan(function * width, width);
            TensorPrimitives.MultiplyAdd(Directions(row), weight, target, target);
        }

        return new TableEstimate(values, directions, sizes);
    }

    private void CheckCells(ReadOnlySpan<int> cells, MeanScale scale)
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
    }

    private static void CheckFinite(ReadOnlySpan<double> values, string parameter)
    {
        if (!TensorPrimitives.IsFiniteAll(values))
            throw new ArgumentException("Expected only finite numbers.", parameter);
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
