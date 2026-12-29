// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Functions of observed counts, with the covariance that the sampling plan gives them.</summary>
/// <remarks>
/// <para>
/// No model is involved. The observed counts take the place of their means in the variances, so a count of zero adds nothing
/// to a variance. If the plan fixes a total, the counts within it have a multinomial covariance. Counts within different
/// fixed totals are independent.
/// </para>
/// <para>
/// Within a fixed total, a constant added to every score does not change a variance. A function that is constant there has a
/// variance of exactly zero. A spread below 1e-14 of the size of the scores is not distinguished from that.
/// </para>
/// <para>
/// Pass the result to <see cref="CategoricalWls.Fit(TableEstimate, Modeling.DesignMatrix)"/> to fit a linear model. See
/// <see href="https://doi.org/10.2307/2528901">Grizzle, Starmer and Koch (1969)</see>.
/// </para>
/// </remarks>
public static class GskTransform
{
    // The largest standard error that counts as rounding, as a share of the one for independent cells. A constant slope leaves
    // no more than a few units in the last place.
    private const double Rounding = 1e-14;

    /// <summary>Forms weighted sums of the logs of observed counts, such as log odds.</summary>
    /// <param name="sample">The table under its sampling plan, from <see cref="SamplingPlan.Apply"/>.</param>
    /// <param name="cells">Positions in the full table, with the last axis varying fastest. A position can repeat.</param>
    /// <param name="weights">One weight for each position. For more than one sum, give all the weights of the first sum, then
    /// all the weights of the second, and so on.</param>
    /// <exception cref="ArgumentOutOfRangeException">A position is outside the table.</exception>
    /// <exception cref="ArgumentException">
    /// There are no positions, a cell has a count of zero, or the weights are not finite or have the wrong length.
    /// </exception>
    /// <exception cref="OverflowException">A sum or a variance is outside the range of a double.</exception>
    public static TableEstimate LogCounts(TableSample sample, ReadOnlySpan<int> cells, ReadOnlySpan<double> weights)
    {
        CheckCells(sample, cells, MeanScale.Log);
        CheckWeights(cells, weights, nameof(weights));
        var values = new double[weights.Length / cells.Length];
        for (var i = 0; i < weights.Length; i++)
            values[i / cells.Length] += weights[i] * Math.Log(sample.Table.Counts[cells[i % cells.Length]]);

        return Combine(sample, cells, values, weights, MeanScale.Log);
    }

    /// <summary>Forms weighted sums of observed proportions, such as a mean score. Each count is divided by the fixed total to
    /// which it belongs.</summary>
    /// <param name="sample">The table under a plan that fixes at least one total, from <see cref="SamplingPlan.Apply"/>.</param>
    /// <param name="cells">Positions in the full table, with the last axis varying fastest. A position can repeat.</param>
    /// <param name="weights">One weight for each position. For more than one sum, give all the weights of the first sum, then
    /// all the weights of the second, and so on.</param>
    /// <remarks>A cell can have a count of zero, and an impossible cell has a proportion of zero. A sum over cells that are all
    /// empty has a variance of zero.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">A position is outside the table.</exception>
    /// <exception cref="ArgumentException">
    /// The plan fixes no total. Or there are no positions, a cell belongs to a total of zero, or the weights are not finite or
    /// have the wrong length.
    /// </exception>
    /// <exception cref="OverflowException">A variance is outside the range of a double.</exception>
    public static TableEstimate Proportions(TableSample sample, ReadOnlySpan<int> cells, ReadOnlySpan<double> weights)
    {
        CheckCells(sample, cells, MeanScale.Count);
        if (sample.Kind == SamplingKind.Poisson)
            throw new ArgumentException("A Poisson plan fixes no total, so a count has no proportion.", nameof(sample));
        CheckWeights(cells, weights, nameof(weights));

        var values = new double[weights.Length / cells.Length];
        for (var i = 0; i < weights.Length; i++)
        {
            var cell = cells[i % cells.Length];
            var stratum = sample.StratumByCell[cell];
            if (stratum < 0)
                continue;

            var total = sample.FixedTotals[stratum];
            if (total == 0)
                throw new ArgumentException($"Cell {cell} belongs to a total of zero, so it has no proportion.", nameof(cells));

            values[i / cells.Length] += weights[i] / total * sample.Table.Counts[cell];
        }

        return Combine(sample, cells, values, weights, MeanScale.Count, shares: true);
    }

    /// <summary>Gives the covariance of smooth functions of the observed counts, from their values and their derivatives.</summary>
    /// <param name="sample">The table under its sampling plan, from <see cref="SamplingPlan.Apply"/>.</param>
    /// <param name="cells">Positions in the full table, with the last axis varying fastest.</param>
    /// <param name="values">The value of each function at the observed counts.</param>
    /// <param name="derivatives">The derivative of the first function by the count of each position, then those of the second
    /// function, and so on. Take them at the observed counts.</param>
    /// <param name="scale">The scale of the counts by which the derivatives were taken.</param>
    /// <remarks>
    /// This is the delta method. It treats each function as a straight line near the observed counts. The caller supplies the
    /// values and the derivatives, and this method cannot check that they belong together.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A position is outside the table, or the scale is not defined.</exception>
    /// <exception cref="ArgumentException">
    /// There are no positions or values, a number is not finite, the number of derivatives is wrong, or the scale is
    /// <see cref="MeanScale.Log"/> and a cell has a count of zero.
    /// </exception>
    /// <exception cref="OverflowException">A variance is outside the range of a double.</exception>
    public static TableEstimate Delta(TableSample sample, ReadOnlySpan<int> cells, ReadOnlySpan<double> values,
        ReadOnlySpan<double> derivatives, MeanScale scale = MeanScale.Count)
    {
        CheckCells(sample, cells, scale);
        if (values.IsEmpty)
            throw new ArgumentException("Expected at least one value.", nameof(values));
        if (derivatives.Length != (long)values.Length * cells.Length)
            throw new ArgumentException($"Expected {cells.Length} derivatives for each value.", nameof(derivatives));
        if (!TensorPrimitives.IsFiniteAll(values))
            throw new ArgumentException("Expected only finite numbers.", nameof(values));
        if (!TensorPrimitives.IsFiniteAll(derivatives))
            throw new ArgumentException("Expected only finite numbers.", nameof(derivatives));

        return Combine(sample, cells, values.ToArray(), derivatives, scale);
    }

    // Let h be the derivative of a function by each count n, and N a fixed total. The variance is Σ n (h − m)², where
    // m = Σ n h / N is the mean of h over the observations. So the rows of a square root of the covariance have the entries
    // √n (h − m), with one more entry for the cells that the caller left out, whose h is zero. For shares, the caller gives N h.
    private static TableEstimate Combine(TableSample sample, ReadOnlySpan<int> cells, double[] values,
        ReadOnlySpan<double> derivatives, MeanScale scale, bool shares = false)
    {
        // Give each distinct cell with a positive count one place, and put the cells of one fixed total together.
        var places = new List<int>();
        foreach (var cell in cells)
        {
            if (sample.Table.Counts[cell] > 0)
                places.Add(cell);
        }

        var distinct = places.Distinct().OrderBy(cell => Stratum(sample, cell)).ThenBy(cell => cell).ToArray();
        var positions = distinct.Index().ToDictionary(pair => pair.Item, pair => pair.Index);
        var groups = sample.Kind == SamplingKind.Poisson ? []
            : distinct.Index().GroupBy(pair => Stratum(sample, pair.Item), pair => pair.Index)
                .Select(group => (Total: sample.FixedTotals[group.Key], First: group.First(), Count: group.Count())).ToArray();

        var width = distinct.Length + groups.Length;
        var directions = new double[checked(values.Length * width)];
        var sizes = new double[values.Length];
        var slopes = new double[distinct.Length];
        for (var i = 0; i < values.Length; i++)
        {
            Array.Clear(slopes);
            for (var j = 0; j < cells.Length; j++)
            {
                if (positions.TryGetValue(cells[j], out var position))
                    slopes[position] += derivatives[(i * cells.Length) + j];
            }

            for (var j = 0; j < distinct.Length && scale == MeanScale.Log; j++)
                slopes[j] /= sample.Table.Counts[distinct[j]];

            var row = directions.AsSpan(i * width, width);
            for (var j = 0; j < distinct.Length; j++)
                row[j] = Math.Sqrt(sample.Table.Counts[distinct[j]]) * slopes[j];

            for (var k = 0; k < groups.Length; k++)
            {
                var (total, first, count) = groups[k];
                var unit = shares ? total : 1.0;

                // The standard error for independent cells is the size of the terms that cancel. Rounding is a share of it.
                foreach (var value in row.Slice(first, count))
                    sizes[i] = double.Hypot(sizes[i], value / unit);

                // A large count needs all its digits here, because the other cells can hold a single observation.
                var outside = total;
                foreach (var cell in distinct.AsSpan(first, count))
                    outside -= sample.Table.Counts[cell];

                // The mean of large and nearly equal slopes would lose digits. Measure them from the one nearest zero, which
                // changes no variance. A cell that the caller left out has a slope of zero, so then that is the nearest.
                var origin = outside > 0 ? 0 : slopes[first];
                foreach (var slope in slopes.AsSpan(first, count))
                    origin = double.MinMagnitude(origin, slope);

                var mean = 0.0;
                for (var j = first; j < first + count; j++)
                    mean += (slopes[j] - origin) * (sample.Table.Counts[distinct[j]] / (double)total);
                for (var j = first; j < first + count; j++)
                    row[j] = Math.Sqrt(sample.Table.Counts[distinct[j]]) * (slopes[j] - origin - mean) / unit;
                row[distinct.Length + k] = -Math.Sqrt(outside) * mean / unit;
            }
        }

        return new TableEstimate(values, directions, sizes, Rounding);
    }

    private static int Stratum(TableSample sample, int cell) =>
        sample.Kind == SamplingKind.Poisson ? 0 : sample.StratumByCell[cell];

    private static void CheckCells(TableSample sample, ReadOnlySpan<int> cells, MeanScale scale)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if (!Enum.IsDefined(scale))
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "Expected a defined scale.");
        if (cells.IsEmpty)
            throw new ArgumentException("Expected at least one position.", nameof(cells));

        var counts = sample.Table.Counts;
        foreach (var cell in cells)
        {
            if ((uint)cell >= (uint)counts.Length)
                throw new ArgumentOutOfRangeException(nameof(cells), cell, $"Expected a position from 0 to {counts.Length - 1}.");
            if (scale == MeanScale.Log && counts[cell] == 0)
                throw new ArgumentException($"Cell {cell} has a count of zero, so it has no log.", nameof(cells));
        }
    }

    private static void CheckWeights(ReadOnlySpan<int> cells, ReadOnlySpan<double> weights, string parameter)
    {
        if (weights.IsEmpty || weights.Length % cells.Length != 0)
            throw new ArgumentException($"Expected {cells.Length} weights for each sum.", parameter);
        if (!TensorPrimitives.IsFiniteAll(weights))
            throw new ArgumentException("Expected only finite numbers.", parameter);
    }
}
